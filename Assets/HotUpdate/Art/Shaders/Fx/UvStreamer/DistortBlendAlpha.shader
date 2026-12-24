Shader "FX/UVStreamer/DistortBlendAlpha"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _ColorVal ("ColorVal", Float) = 1
        _AlphaVal ("AlphaVal", Float) = 1
        _MainTex ("MainTex", 2D) = "white" {}
        _TexNoise01 ("TexNoise01", 2D) = "white" {}
        _TexNoise02 ("TexNoise02", 2D) = "white" {}
        [MaterialToggle] _U ("U", Float) = 0
        [MaterialToggle] _V ("V", Float) = 0
        _raodongqiangdu ("raodongqiangdu", Float) = 0.2
        _TexNoise01Val ("TexNoise01Val", Float) = 0.2
        _TexNoise02Val ("TexNoise02Val", Float) = 0.5
        [HideInInspector] _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest ("DepthTest", Float) = 0
    }
    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderPipeline"="UniversalPipeline"
        }
        LOD 100
        Pass
        {
            Name "FORWARD_URP"
            Tags { "LightMode"="Universal2D" } // for 2D Renderer
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest [_DepthTest]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_ST;
            TEXTURE2D(_TexNoise01);
            SAMPLER(sampler_TexNoise01);
            float4 _TexNoise01_ST;
            TEXTURE2D(_TexNoise02);
            SAMPLER(sampler_TexNoise02);
            float4 _TexNoise02_ST;

            float4 _Color;
            float _raodongqiangdu;
            float _TexNoise02Val;
            float _TexNoise01Val;
            float _U;
            float _V;
            float _ColorVal;
            float _AlphaVal;
            float _Cutoff; // maybe declare to avoid unused? Not needed? Could declare to silence? HLSL no warnings perhaps.

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                output.uv0 = input.uv0;
                output.color = input.color;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float4 timeVal = _Time;
                float2 uvNoise01X = input.uv0 + (float2(_TexNoise01Val * timeVal.y * 2.0 - 1.0, 0.0));
                float4 noise01X = SAMPLE_TEXTURE2D(_TexNoise01, sampler_TexNoise01, TRANSFORM_TEX(uvNoise01X, _TexNoise01));
                float2 uvNoise02X = input.uv0 + (float2(_TexNoise02Val * timeVal.y * 2.0 - 1.0, 0.0));
                float4 noise02X = SAMPLE_TEXTURE2D(_TexNoise02, sampler_TexNoise02, TRANSFORM_TEX(uvNoise02X, _TexNoise02));
                float2 uvNoise01Y = input.uv0 + (float2(0.0, _TexNoise01Val * timeVal.y * 2.0 - 1.0));
                float4 noise01Y = SAMPLE_TEXTURE2D(_TexNoise01, sampler_TexNoise01, TRANSFORM_TEX(uvNoise01Y, _TexNoise01));
                float2 uvNoise02Y = input.uv0 + (float2(0.0, _TexNoise02Val * timeVal.y * 2.0 - 1.0));
                float4 noise02Y = SAMPLE_TEXTURE2D(_TexNoise02, sampler_TexNoise02, TRANSFORM_TEX(uvNoise02Y, _TexNoise02));

                float noiseValue = (noise01X.r * noise02X.r) * _U + _V * (noise01Y.r * noise02Y.r);
                float2 finalUV = input.uv0 + _raodongqiangdu * noiseValue;
                float4 mainTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(finalUV, _MainTex));

                float3 emissive = _Color.rgb * mainTex.rgb * input.color.rgb * _ColorVal;
                float alpha = mainTex.a * noiseValue * input.color.a * _Color.a * _AlphaVal;

                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(float4(emissive, alpha));
            }
            ENDHLSL
        }
    }
}