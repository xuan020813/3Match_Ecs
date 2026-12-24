Shader "FX/BlendTex_Alpha"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("CullMode", Float) = 0
        _MainTexColor("MainTexColor", Color) = (1,1,1,1)
        _MainTex("MainTex", 2D) = "white" {}
        _MaskTex("MaskTex", 2D) = "white" {}
        _MaskTex_Upos("MaskTex_Upos", Float) = 0
        _MaskTex_Vpos("MaskTex_Vpos", Float) = 0
        _DotTexColor("DotTexColor", Color) = (1,0.9030215,0.2971698,1)
        _DotTex("DotTex", 2D) = "white" {}
        _DotTex_U_Speed("DotTex_U_Speed", Float) = 0.2
        _DotTex_V_Speed("DotTex_V_Speed", Float) = -0.5
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        LOD 100

        Blend SrcAlpha OneMinusSrcAlpha
        AlphaToMask Off
        Cull [_CullMode]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual

        /* ================= URP 2D Renderer ================= */
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float  _CullMode;
                float4 _MainTexColor;
                float4 _MainTex_ST;
                float4 _MaskTex_ST;
                float  _MaskTex_Upos;
                float  _MaskTex_Vpos;
                float4 _DotTexColor;
                float4 _DotTex_ST;
                float  _DotTex_U_Speed;
                float  _DotTex_V_Speed;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
            TEXTURE2D(_DotTex);  SAMPLER(sampler_DotTex);

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.color = v.color;
                o.uv = v.uv;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 uvRaw = i.uv;

                // MainTex
                float4 tex2DNode2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex,
                                        uvRaw * _MainTex_ST.xy + _MainTex_ST.zw);

                // MaskTex (+U/V offset)
                float4 tex2DNode3 = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex,
                                        uvRaw * _MaskTex_ST.xy + _MaskTex_ST.zw
                                      + float2(_MaskTex_Upos, _MaskTex_Vpos));

                // DotTex (panner)
                float2 uvDot = uvRaw * _DotTex_ST.xy + _DotTex_ST.zw;
                float2 panner = float2(_DotTex_U_Speed, _DotTex_V_Speed) * _Time.y + uvDot;
                float4 tex2DNode4 = SAMPLE_TEXTURE2D(_DotTex, sampler_DotTex, panner);

                // —— 与原 Shader 完全一致的混合公式 ——
                float4 inner = _MainTexColor * tex2DNode2
                             + ((tex2DNode3.r * tex2DNode3.a) * (tex2DNode4.r * tex2DNode4.a)) * _DotTexColor;

                float scalar = i.color.a * tex2DNode2.a * (_MainTexColor.a * _DotTexColor.a);
                float4 finalColor = (i.color * inner) * scalar;

                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(finalColor);
            }
            ENDHLSL
        }

        /* ================= 普通 URP Forward Renderer 兼容 ================= */
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float  _CullMode;
                float4 _MainTexColor;
                float4 _MainTex_ST;
                float4 _MaskTex_ST;
                float  _MaskTex_Upos;
                float  _MaskTex_Vpos;
                float4 _DotTexColor;
                float4 _DotTex_ST;
                float  _DotTex_U_Speed;
                float  _DotTex_V_Speed;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
            TEXTURE2D(_DotTex);  SAMPLER(sampler_DotTex);

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.color = v.color;
                o.uv = v.uv;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 uvRaw = i.uv;
                float4 tex2DNode2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvRaw * _MainTex_ST.xy + _MainTex_ST.zw);
                float4 tex2DNode3 = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uvRaw * _MaskTex_ST.xy + _MaskTex_ST.zw + float2(_MaskTex_Upos, _MaskTex_Vpos));
                float4 tex2DNode4 = SAMPLE_TEXTURE2D(_DotTex,  sampler_DotTex,  uvRaw * _DotTex_ST.xy  + _DotTex_ST.zw  + float2(_DotTex_U_Speed, _DotTex_V_Speed) * _Time.y);

                float4 inner  = _MainTexColor * tex2DNode2 + ((tex2DNode3.r * tex2DNode3.a) * (tex2DNode4.r * tex2DNode4.a)) * _DotTexColor;
                float  scalar = i.color.a * tex2DNode2.a * (_MainTexColor.a * _DotTexColor.a);
                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate((i.color * inner) * scalar);
            }
            ENDHLSL
        }
    }
}