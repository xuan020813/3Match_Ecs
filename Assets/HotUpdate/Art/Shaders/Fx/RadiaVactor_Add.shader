Shader "FX/RadialVactor_Add"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode1("CullMode", Float) = 0
        _AlphaScale("AlphaScale", Float) = 1
        [Space(20)]_MainTexColor("MainTexColor", Color) = (1,1,1,1)
        _MainTexScale("MainTexScale", Float) = 1
        _MainTex("MainTex", 2D) = "white" {}
        _MainTex_U_Tiling("MainTex_U_Tiling", Float) = 1
        _MainTex_V_Tiling("MainTex_V_Tiling", Float) = 1
        _MainTex_U_Speed("MainTex_U_Speed", Float) = 0
        _MainTex_V_Speed("MainTex_V_Speed", Float) = -0.3
        [Space(20)]_NoiseTex("NoiseTex", 2D) = "white" {}
        _Noise_U_Tiling("Noise_U_Tiling", Float) = 1
        _Noise_V_Tiling("Noise_V_Tiling", Float) = 1
        _NoiseScale("NoiseScale", Float) = 0.2
        [Space(20)]_ReflectionTex("ReflectionTex", 2D) = "white" {}
        _ReflectionScale("ReflectionScale", Float) = 0.5
        _ReflectionNoiseScale("ReflectionNoiseScale", Float) = 1
        [Space(20)]_HueTex("HueTex", 2D) = "white" {}
        _HueTexScale("HueTexScale", Float) = 0.5
        _HueNoiseScale("HueNoiseScale", Float) = 1
        _HueTex_U_Tiling("HueTex_U_Tiling", Float) = 2
        _HueTex_V_Tiling("HueTex_V_Tiling", Float) = 2
        [Space(20)]_MaskColor("MaskColor", Color) = (1,1,1,1)
        _MaskTex("MaskTex", 2D) = "white" {}
    }

    // 关键：RenderQueue 明确指定 Transparent，2D Renderer 依赖它排序 [4,9](@ref)
    SubShader
    {
        Tags
        {
            "RenderType"   = "Transparent"
            "Queue"        = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType"  = "Plane"
            "CanUseSpriteAtlas" = "True"
        }
        LOD 100

        Blend One One
        AlphaToMask Off
        Cull [_CullMode1]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual

        // ===== Pass 1：2D Renderer 走这里（Universal2D）=====
        Pass
        {
            Name "Unlit2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // URP 标准纹理声明
            TEXTURE2D(_MaskTex);       SAMPLER(sampler_MaskTex);
            TEXTURE2D(_MainTex);       SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);      SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            TEXTURE2D(_HueTex);        SAMPLER(sampler_HueTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskColor;
                float4 _MaskTex_ST;
                float4 _MainTexColor;
                float _AlphaScale;
                float _MainTexScale;
                float _MainTex_U_Tiling;
                float _MainTex_V_Tiling;
                float _MainTex_U_Speed;
                float _MainTex_V_Speed;
                float _Noise_U_Tiling;
                float _Noise_V_Tiling;
                float _NoiseScale;
                float _ReflectionScale;
                float _ReflectionNoiseScale;
                float _HueTexScale;
                float _HueNoiseScale;
                float _HueTex_U_Tiling;
                float _HueTex_V_Tiling;
                float _CullMode1;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD0;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz).xyz;
                // SpriteRenderer 需要乘 unity_SpriteColor 
                output.color = input.color * unity_SpriteColor;
                output.uv.xy = input.uv.xy;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv.xy;

                // 遮罩
                float4 maskCol = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex,
                    uv * _MaskTex_ST.xy + _MaskTex_ST.zw);
                float mask = maskCol.r * maskCol.a;

                // 噪声扰动
                float2 noiseUV = uv * float2(_Noise_U_Tiling, _Noise_V_Tiling);
                float2 noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).rg * _NoiseScale;

                // 径向 UV（极坐标）
                float2 radial = uv * 2.0 - 1.0;
                float2 polar = float2(frac(atan2(radial.x, radial.y) / 6.28318548202515), length(radial));
                float2 scroll = float2(_MainTex_U_Speed, _MainTex_V_Speed) * _Time.y;
                float2 mainUV = noise + float2(_MainTex_U_Tiling, _MainTex_V_Tiling) * (polar + scroll);
                float4 mainCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);

                // 反射 / 色调
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceViewDir(input.positionWS);
                viewDirWS = normalize(viewDirWS);
                float3 reflectDir = reflect(-viewDirWS, normalWS);

                float2 hueRadial = uv * 2.0 - 1.0;
                float2 huePolar = float2(frac(atan2(hueRadial.x, hueRadial.y) / 6.28318548202515), length(hueRadial));
                float2 hueScroll = float2(0, -0.3) * _Time.y;
                float2 hueNoise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv).rg * _HueNoiseScale;
                float2 hueUV = hueNoise + float2(_HueTex_U_Tiling, _HueTex_V_Tiling) * (huePolar + hueScroll);

                float4 reflectCol = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex,
                    mainUV * _ReflectionNoiseScale + reflectDir.xy) * _ReflectionScale;
                float4 hueCol = SAMPLE_TEXTURE2D(_HueTex, sampler_HueTex, hueUV) * _HueTexScale;
                float4 secondary = lerp(reflectCol, hueCol, mainCol.r);

                // 最终混合（保持原逻辑）
                float4 unlit = _MainTexColor * mainCol * _MainTexScale + secondary;
                float4 finalCol = lerp(_MaskColor * mask, unlit, mask);
                finalCol *= input.color * (input.color.a * _MaskColor.a * _AlphaScale);
                return finalCol;
            }
            ENDHLSL
        }

        // ===== Pass 2：Forward Renderer 兜底（UniversalForward）=====
        Pass
        {
            Name "UnlitForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MaskTex);       SAMPLER(sampler_MaskTex);
            TEXTURE2D(_MainTex);       SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);      SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            TEXTURE2D(_HueTex);        SAMPLER(sampler_HueTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskColor; float4 _MaskTex_ST; float4 _MainTexColor;
                float _AlphaScale; float _MainTexScale;
                float _MainTex_U_Tiling; float _MainTex_V_Tiling;
                float _MainTex_U_Speed; float _MainTex_V_Speed;
                float _Noise_U_Tiling; float _Noise_V_Tiling; float _NoiseScale;
                float _ReflectionScale; float _ReflectionNoiseScale;
                float _HueTexScale; float _HueNoiseScale;
                float _HueTex_U_Tiling; float _HueTex_V_Tiling; float _CullMode1;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD0;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz).xyz;
                output.color = input.color * unity_SpriteColor;
                output.uv.xy = input.uv.xy;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv.xy;

                float4 maskCol = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex,
                    uv * _MaskTex_ST.xy + _MaskTex_ST.zw);
                float mask = maskCol.r * maskCol.a;

                float2 noiseUV = uv * float2(_Noise_U_Tiling, _Noise_V_Tiling);
                float2 noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).rg * _NoiseScale;

                float2 radial = uv * 2.0 - 1.0;
                float2 polar = float2(frac(atan2(radial.x, radial.y) / 6.28318548202515), length(radial));
                float2 scroll = float2(_MainTex_U_Speed, _MainTex_V_Speed) * _Time.y;
                float2 mainUV = noise + float2(_MainTex_U_Tiling, _MainTex_V_Tiling) * (polar + scroll);
                float4 mainCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceViewDir(input.positionWS);
                viewDirWS = normalize(viewDirWS);
                float3 reflectDir = reflect(-viewDirWS, normalWS);

                float2 hueRadial = uv * 2.0 - 1.0;
                float2 huePolar = float2(frac(atan2(hueRadial.x, hueRadial.y) / 6.28318548202515), length(hueRadial));
                float2 hueScroll = float2(0, -0.3) * _Time.y;
                float2 hueNoise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv).rg * _HueNoiseScale;
                float2 hueUV = hueNoise + float2(_HueTex_U_Tiling, _HueTex_V_Tiling) * (huePolar + hueScroll);

                float4 reflectCol = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex,
                    mainUV * _ReflectionNoiseScale + reflectDir.xy) * _ReflectionScale;
                float4 hueCol = SAMPLE_TEXTURE2D(_HueTex, sampler_HueTex, hueUV) * _HueTexScale;
                float4 secondary = lerp(reflectCol, hueCol, mainCol.r);

                float4 unlit = _MainTexColor * mainCol * _MainTexScale + secondary;
                float4 finalCol = lerp(_MaskColor * mask, unlit, mask);
                finalCol *= input.color * (input.color.a * _MaskColor.a * _AlphaScale);
                return finalCol;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}