Shader "FX/RadialVactor_AlphaBlend"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode1("CullMode", Float) = 0
        _AlphaScale("AlphaScale", Float) = 1
        [Space (20)]_MainTexColor("MainTexColor", Color) = (1,1,1,1)
        _MainTexScale("MainTexScale", Float) = 1
        _MainTex("MainTex", 2D) = "white" {}
        _MainTex_U_Tiling("MainTex_U_Tiling", Float) = 1
        _MainTex_V_Tiling("MainTex_V_Tiling", Float) = 1
        _MainTex_U_Speed("MainTex_U_Speed", Float) = 0
        _MainTex_V_Speed("MainTex_V_Speed", Float) = -0.3
        [Space (20)]_NoiseTex("NoiseTex", 2D) = "white" {}
        _Noise_U_Tiling("Noise_U_Tiling", Float) = 1
        _Noise_V_Tiling("Noise_V_Tiling", Float) = 1
        _NoiseScale("NoiseScale", Float) = 0.2
        [Space (20)]_ReflectionTex("ReflectionTex", 2D) = "white" {}
        _ReflectionScale("ReflectionScale", Float) = 0.5
        _ReflectionNoiseScale("ReflectionNoiseScale", Float) = 1
        [Space (20)]_HueTex("HueTex", 2D) = "white" {}
        _HueTexScale("HueTexScale", Float) = 0.5
        _HueNoiseScale("HueNoiseScale", Float) = 1
        _HueTex_U_Tiling("HueTex_U_Tiling", Float) = 2
        _HueTex_V_Tiling("HueTex_V_Tiling", Float) = 2
        [Space (20)]_MaskColor("MaskColor", Color) = (1,1,1,1)
        _MaskTex("MaskTex", 2D) = "white" {}
        [HideInInspector] _texcoord( "", 2D ) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "CanUseSpriteAtlas"="True"
            "IgnoreProjector"="True"
            "PreviewType"="Plane"
        }
        LOD 100

        Blend SrcAlpha OneMinusSrcAlpha
        AlphaToMask Off
        Cull [_CullMode1]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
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
                float3 worldPos : TEXCOORD0;
                float4 ase_color : COLOR;
                float4 ase_texcoord1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _CullMode1;
                float4 _MaskColor;
                float4 _MaskTex_ST;
                float4 _MainTexColor;
                float _Noise_U_Tiling;
                float _Noise_V_Tiling;
                float _NoiseScale;
                float _MainTex_U_Tiling;
                float _MainTex_V_Tiling;
                float _MainTex_U_Speed;
                float _MainTex_V_Speed;
                float _MainTexScale;
                float _ReflectionNoiseScale;
                float _ReflectionScale;
                float _HueNoiseScale;
                float _HueTex_U_Tiling;
                float _HueTex_V_Tiling;
                float _HueTexScale;
                float _AlphaScale;
            CBUFFER_END

            TEXTURE2D(_MaskTex);      SAMPLER(sampler_MaskTex);
            TEXTURE2D(_MainTex);      SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex);     SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_ReflectionTex);SAMPLER(sampler_ReflectionTex);
            TEXTURE2D(_HueTex);       SAMPLER(sampler_HueTex);

            v2f vert ( appdata v )
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.vertex = TransformObjectToHClip(v.vertex.xyz);
                o.worldPos = TransformObjectToWorld(v.vertex.xyz).xyz;

                o.ase_color = v.color;
                o.ase_texcoord1.xy = v.ase_texcoord.xy;
                o.ase_texcoord1.zw = 0;

                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 WorldPosition = i.worldPos;

                // Mask 纹理
                float2 uv_MaskTex = i.ase_texcoord1.xy * _MaskTex_ST.xy + _MaskTex_ST.zw;
                float4 tex2DNode51 = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uv_MaskTex);
                float maskValue = tex2DNode51.r * tex2DNode51.a;

                // 噪声纹理 UV（第一组）
                float2 noiseTiling1 = float2(_Noise_U_Tiling, _Noise_V_Tiling);
                float2 uvBase = i.ase_texcoord1.xy;
                float2 noiseUV1 = float2(noiseTiling1.x * uvBase.x, uvBase.y * noiseTiling1.y);
                noiseUV1 += uvBase; // 等效原逻辑中的 appendResult24（速度为0）

                // 主纹理极坐标 UV
                float2 mainTiling = float2(_MainTex_U_Tiling, _MainTex_V_Tiling);
                float2 speed = float2(_MainTex_U_Speed, _MainTex_V_Speed);

                float2 centeredUV = i.ase_texcoord1.xy * 2.0 - float2(1, 1);
                float2 polarUV = float2(
                    frac(atan2(centeredUV.x, centeredUV.y) / 6.28318548202515),
                    length(centeredUV)
                );

                float2 pannerX = speed.x * _Time.y * float2(1, 0) + polarUV;
                float2 pannerY = _Time.y * speed.y * float2(0, 1) + polarUV;
                float2 pannedUV = float2(pannerX.x, pannerY.y);

                float2 noiseSample1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV1).rg;
                float2 mainUV = noiseSample1 * _NoiseScale + mainTiling * pannedUV;

                float4 mainTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);

                // 2D 平面法线固定为 (0,0,1)
                float3 worldNormal = float3(0, 0, 1);
                float3 viewDir = normalize(_WorldSpaceCameraPos - WorldPosition);
                float3 worldReflection = reflect(-viewDir, worldNormal);

                // Hue 纹理 UV（第二组噪声）
                float2 hueTiling = float2(_HueTex_U_Tiling, _HueTex_V_Tiling);
                float2 centeredUV2 = i.ase_texcoord1.xy * 2.0 - float2(1, 1);
                float2 polarUV2 = float2(
                    frac(atan2(centeredUV2.x, centeredUV2.y) / 6.28318548202515),
                    length(centeredUV2)
                );

                float2 hueSpeed = float2(0, -0.3);
                float2 pannerX2 = hueSpeed.x * _Time.y * float2(1, 0) + polarUV2;
                float2 pannerY2 = _Time.y * hueSpeed.y * float2(0, 1) + polarUV2;
                float2 pannedUV2 = float2(pannerX2.x, pannerY2.y);

                float2 noiseUV2 = uvBase; // 简化：第二组噪声平移动量为0
                float2 noiseSample2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV2).rg;

                // 反射采样（使用 ReflectionTex 的原始 UV 功能）
                float2 reflectionUV = mainUV * _ReflectionNoiseScale + worldReflection.xy;
                float4 reflectionSample = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, reflectionUV) * _ReflectionScale;

                // Hue 采样
                float2 hueUV = noiseSample2 * _HueNoiseScale + hueTiling * pannedUV2;
                float4 hueSample = SAMPLE_TEXTURE2D(_HueTex, sampler_HueTex, hueUV) * _HueTexScale;

                // 混合计算（与原逻辑一致）
                float4 lerpResult41 = lerp(reflectionSample, hueSample, mainTex.r);
                float4 lerpResult57 = lerp(
                    _MaskColor * maskValue,
                    (_MainTexColor * mainTex * _MainTexScale) + lerpResult41,
                    maskValue
                );

                half4 finalColor = i.ase_color * lerpResult57 * (i.ase_color.a * _MaskColor.a * _AlphaScale);
                finalColor.a = saturate(finalColor.a);

                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(finalColor);
            }
            ENDHLSL
        }
    }
}