// 幕布、冰、雪的花纹：形状取图自己的透明度，花纹按世界坐标从一张大图上取，所以挨着的几格接得上。
// 一定要按世界坐标：同材质的格子会合批，合批以后拿不到自己的坐标。棋盘不旋转、不缩放，正中在世界原点，_FillWorld 就照这个写。
Shader "Match3/Sprite/BoardFill"
{
    Properties
    {
        [PerRendererData] _MainTex ("形状", 2D) = "white" {}
        _FillTex ("整关花纹大图", 2D) = "white" {}
        _FillWorld ("大图盖住的范围 (xy = 左下, zw = 宽高)", Vector) = (-5.5, -4.5, 11, 9)
        _Cutoff ("透明度到多少才算有", Range(0, 1)) = 0.2
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FillWorld;
                float _Cutoff;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_FillTex); SAMPLER(sampler_FillTex);

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float2 fillUv : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.color = v.color;
                o.uv = v.uv;
                o.fillUv = (world.xy - _FillWorld.xy) / _FillWorld.zw;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half shape = step(_Cutoff, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a);
                half4 c = SAMPLE_TEXTURE2D(_FillTex, sampler_FillTex, i.fillUv) * i.color;
                c.a *= shape;
                return c;
            }
            ENDHLSL
        }
    }
}
