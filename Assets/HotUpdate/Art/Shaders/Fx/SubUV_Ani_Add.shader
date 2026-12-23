Shader "FX/SubUV_Ani_Add_URP"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode1("CullMode", Float) = 0
        _DesaturateValue1("DesaturateValue", Float) = 0
        _MainTexColor("MainTexColor", Color) = (1,1,1,1)
        _MainTexColorScale("MainTexColorScale", Float) = 1
        _AlphaScale("AlphaScale", Float) = 1
        _MainTex("MainTex", 2D) = "white" {}
        _Sub_U("Sub_U", Float) = 3
        _Sub_V("Sub_V", Float) = 3
        _Speed("Speed", Float) = 2
        _SpeedTime("SpeedTime", Float) = 1
    }
    
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        LOD 100

        // Pass 1：适配 URP 2D Renderer
        Pass
        {
            Name "Unlit2D"
            Tags { "LightMode"="Universal2D" }
            
            Blend One One
            AlphaToMask Off
            Cull [_CullMode1]
            ColorMask RGBA
            ZWrite Off
            ZTest LEqual
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            
            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float4 ase_texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 ase_color : COLOR;
                float4 ase_texcoord1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTexColor;
                float _Sub_U;
                float _Sub_V;
                float _Speed;
                float _SpeedTime;
                float _DesaturateValue1;
                float _MainTexColorScale;
                float _AlphaScale;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            v2f vert ( appdata v )
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.ase_color = v.color;
                o.ase_texcoord1.xyz = v.ase_texcoord.xyz;
                o.ase_texcoord1.w = 0;
                
                o.vertex = TransformObjectToHClip(v.vertex.xyz);
                return o;
            }
            
            half4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                
                float2 texCoord3 = i.ase_texcoord1.xy * float2(1,1) + float2(0,0);
                float2 appendResult4 = float2(texCoord3.x, texCoord3.y);
                
                float3 texCoord8 = i.ase_texcoord1.xyz;
                texCoord8.xy = i.ase_texcoord1.xy * float2(1,1) + float2(0,0);
                
                // Flipbook UV 动画
                float fbtotaltiles2 = _Sub_U * _Sub_V;
                float fbcolsoffset2 = 1.0f / _Sub_U;
                float fbrowsoffset2 = 1.0f / _Sub_V;
                float fbspeed2 = (_Time.y * _SpeedTime) * _Speed;
                float2 fbtiling2 = float2(fbcolsoffset2, fbrowsoffset2);
                
                float fbcurrenttileindex2 = round(fmod(fbspeed2 + texCoord8.z, fbtotaltiles2));
                fbcurrenttileindex2 += (fbcurrenttileindex2 < 0) ? fbtotaltiles2 : 0;
                float fblinearindextox2 = round(fmod(fbcurrenttileindex2, _Sub_U));
                float fboffsetx2 = fblinearindextox2 * fbcolsoffset2;
                float fblinearindextoy2 = round(fmod((fbcurrenttileindex2 - fblinearindextox2) / _Sub_U, _Sub_V));
                fblinearindextoy2 = (int)(_Sub_V-1) - fblinearindextoy2;
                float fboffsety2 = fblinearindextoy2 * fbrowsoffset2;
                float2 fboffset2 = float2(fboffsetx2, fboffsety2);
                half2 fbuv2 = appendResult4 * fbtiling2 + fboffset2;
                
                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, fbuv2);
                
                float3 desaturateInitialColor26 = tex2DNode1.rgb;
                float desaturateDot26 = dot(desaturateInitialColor26, float3(0.299, 0.587, 0.114));
                float3 desaturateVar26 = lerp(desaturateInitialColor26, desaturateDot26.xxx, _DesaturateValue1);
                
                float4 finalColor = (i.ase_color * (_MainTexColor * float4(desaturateVar26, 0.0) * _MainTexColorScale) * (i.ase_color.a * tex2DNode1.a * _AlphaScale));
                return finalColor;
            }
            ENDHLSL
        }

        // Pass 2：兼容 SRP 默认 Unlit 渲染，避免某些情况下完全不显示
        Pass
        {
            Name "UnlitSRPDefault"
            Tags { "LightMode"="SRPDefaultUnlit" }
            
            Blend One One
            AlphaToMask Off
            Cull [_CullMode1]
            ColorMask RGBA
            ZWrite Off
            ZTest LEqual
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            
            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float4 ase_texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            
            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 ase_color : COLOR;
                float4 ase_texcoord1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTexColor;
                float _Sub_U;
                float _Sub_V;
                float _Speed;
                float _SpeedTime;
                float _DesaturateValue1;
                float _MainTexColorScale;
                float _AlphaScale;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            v2f vert ( appdata v )
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.ase_color = v.color;
                o.ase_texcoord1.xyz = v.ase_texcoord.xyz;
                o.ase_texcoord1.w = 0;
                
                o.vertex = TransformObjectToHClip(v.vertex.xyz);
                return o;
            }
            
            half4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                
                float2 texCoord3 = i.ase_texcoord1.xy * float2(1,1) + float2(0,0);
                float2 appendResult4 = float2(texCoord3.x, texCoord3.y);
                
                float3 texCoord8 = i.ase_texcoord1.xyz;
                texCoord8.xy = i.ase_texcoord1.xy * float2(1,1) + float2(0,0);
                
                // Flipbook UV 动画
                float fbtotaltiles2 = _Sub_U * _Sub_V;
                float fbcolsoffset2 = 1.0f / _Sub_U;
                float fbrowsoffset2 = 1.0f / _Sub_V;
                float fbspeed2 = (_Time.y * _SpeedTime) * _Speed;
                float2 fbtiling2 = float2(fbcolsoffset2, fbrowsoffset2);
                
                float fbcurrenttileindex2 = round(fmod(fbspeed2 + texCoord8.z, fbtotaltiles2));
                fbcurrenttileindex2 += (fbcurrenttileindex2 < 0) ? fbtotaltiles2 : 0;
                float fblinearindextox2 = round(fmod(fbcurrenttileindex2, _Sub_U));
                float fboffsetx2 = fblinearindextox2 * fbcolsoffset2;
                float fblinearindextoy2 = round(fmod((fbcurrenttileindex2 - fblinearindextox2) / _Sub_U, _Sub_V));
                fblinearindextoy2 = (int)(_Sub_V-1) - fblinearindextoy2;
                float fboffsety2 = fblinearindextoy2 * fbrowsoffset2;
                float2 fboffset2 = float2(fboffsetx2, fboffsety2);
                half2 fbuv2 = appendResult4 * fbtiling2 + fboffset2;
                
                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, fbuv2);
                
                float3 desaturateInitialColor26 = tex2DNode1.rgb;
                float desaturateDot26 = dot(desaturateInitialColor26, float3(0.299, 0.587, 0.114));
                float3 desaturateVar26 = lerp(desaturateInitialColor26, desaturateDot26.xxx, _DesaturateValue1);
                
                float4 finalColor = (i.ase_color * (_MainTexColor * float4(desaturateVar26, 0.0) * _MainTexColorScale) * (i.ase_color.a * tex2DNode1.a * _AlphaScale));
                return finalColor;
            }
            ENDHLSL
        }
    }
    
    FallBack "Universal Render Pipeline/Unlit"
}