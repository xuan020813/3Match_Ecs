Shader "FX/Particle_Add"
{
    Properties
    {
        _DesaturateValue("DesaturateValue", Float) = 0
        _Color("Color", Color) = (1,1,1,1)
        _MainTex("MainTex", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode("CullMode", Float) = 0
        [KeywordEnum(R,G,B,A)] _MainTexAlphaPass1("MainTexAlphaPass", Float) = 3
        [HideInInspector] _texcoord( "", 2D ) = "white" {}
    }
    
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Transparent" }
        LOD 100

        Blend One One
        AlphaToMask Off
        Cull [_CullMode]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual
        
        Pass
        {
            Name "Unlit"
            // 关键修改：使用 URP 2D Renderer 专用的 LightMode 标签
            Tags { "LightMode"="Universal2D" }
            
            // 关键修改：URP 必须使用 HLSLPROGRAM 而不是 CGPROGRAM
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _MAINTEXALPHAPASS1_R _MAINTEXALPHAPASS1_G _MAINTEXALPHAPASS1_B _MAINTEXALPHAPASS1_A

            // 关键修改：引入 URP 核心库
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define ASE_ABSOLUTE_VERTEX_POS 1
            #define ASE_NEEDS_FRAG_COLOR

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
                #ifdef ASE_NEEDS_FRAG_WORLD_POSITION
                float3 worldPos : TEXCOORD0;
                #endif
                float4 ase_texcoord1 : TEXCOORD1;
                float4 ase_color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            uniform half _CullMode;
            uniform half4 _Color;
            uniform sampler2D _MainTex;
            uniform half4 _MainTex_ST;
            uniform half _DesaturateValue;

            
            v2f vert ( appdata v )
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.ase_texcoord1.xy = v.ase_texcoord.xy;
                o.ase_color = v.color;
                
                // 设置未使用的插值器通道，避免初始化警告
                o.ase_texcoord1.zw = 0;
                float3 vertexValue = float3(0, 0, 0);
                #if ASE_ABSOLUTE_VERTEX_POS
                vertexValue = v.vertex.xyz;
                #endif
                vertexValue = vertexValue;
                #if ASE_ABSOLUTE_VERTEX_POS
                v.vertex.xyz = vertexValue;
                #else
                v.vertex.xyz += vertexValue;
                #endif
                
                // 关键修改：使用 URP 提供的顶点变换函数
                o.vertex = TransformObjectToHClip(v.vertex.xyz);

                #ifdef ASE_NEEDS_FRAG_WORLD_POSITION
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                #endif
                return o;
            }
            
            half4 frag (v2f i ) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 finalColor;
                #ifdef ASE_NEEDS_FRAG_WORLD_POSITION
                float3 WorldPosition = i.worldPos;
                #endif
                float2 uv_MainTex = i.ase_texcoord1.xy * _MainTex_ST.xy + _MainTex_ST.zw;
                half4 tex2DNode1 = tex2D( _MainTex, uv_MainTex );
                half3 desaturateInitialColor4 = (tex2DNode1).rgb;
                half desaturateDot4 = dot( desaturateInitialColor4, half3( 0.299, 0.587, 0.114 ));
                half3 desaturateVar4 = lerp( desaturateInitialColor4, desaturateDot4.xxx, _DesaturateValue );
                
                #if defined(_MAINTEXALPHAPASS1_R)
                half staticSwitch29 = tex2DNode1.r;
                #elif defined(_MAINTEXALPHAPASS1_G)
                half staticSwitch29 = tex2DNode1.g;
                #elif defined(_MAINTEXALPHAPASS1_B)
                half staticSwitch29 = tex2DNode1.b;
                #elif defined(_MAINTEXALPHAPASS1_A)
                half staticSwitch29 = tex2DNode1.a;
                #else
                half staticSwitch29 = tex2DNode1.a;
                #endif
                
                finalColor = ( ( ( _Color * half4( desaturateVar4 , 0.0 ) * _Color.a ) * i.ase_color ) * ( i.ase_color.a * staticSwitch29 ) );
                return finalColor;
            }
            // 关键修改：使用 ENDHLSL 结束
            ENDHLSL
        }
    }
}