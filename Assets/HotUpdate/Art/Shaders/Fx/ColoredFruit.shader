Shader "FX/ColoredFruit"
{
    Properties
    {
        _MainTex("轮廓图", 2D) = "white" {}
        _MainTexPower("轮廓图对比度", Float) = 1

        _ColorTex("色彩底图", 2D) = "white" {}
        _Float1("色彩底图强度", Float) = 1.2          // 原3太爆→改1.2
        _AlphaSacale("轮廓与色彩底图Alpha混合", Range(0,1)) = 0.5

        _bandian("点缀图", 2D) = "white" {}
        _Float3("点缀图对比度", Float) = 1.5
        _Float2("点缀图强度", Float) = 20             // 内部×0.05防爆白

        _caihongse("彩虹图", 2D) = "white" {}
        _Float0("彩虹图_置换强度", Float) = 0.3

        _noise01("噪波图A", 2D) = "white" {}
        _Vector0("噪波图A_UV和速度", Vector) = (0.5,0.5,-0.1,-0.2)
        _noise02("噪波图B", 2D) = "white" {}
        _Vector1("噪波图B_UV和速度", Vector) = (1.5,1.5,0.2,-0.1)

        _ReflectTex("反射图", 2D) = "white" {}
        _Reflect("反射强度", Float) = 0.1
        _ReflectColor1("反射颜色", Color) = (1,1,1,1)

        _RGBScale("色彩总强度·防过曝粉(0.6舒适/1.6赛璐璐)", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "UniversalPipeline"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        ColorMask RGBA

        HLSLINCLUDE
        // ✅ 只留这一行：_Time / TransformObjectToHClip / SAMPLE_TEXTURE2D 全在里面
        // ❌ 删掉 com.unity.render-pipelines.core/ShaderLibrary/UnityShaderVariables.hlsl（你工程里没这文件）
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;   float _MainTexPower;
            float4 _ColorTex_ST;  float _Float1;   float _AlphaSacale;
            float4 _bandian_ST;   float _Float3;   float _Float2;
            float4 _caihongse_ST; float _Float0;
            float4 _noise01_ST;   float4 _Vector0;
            float4 _noise02_ST;   float4 _Vector1;
            float4 _ReflectTex_ST; float _Reflect;  float4 _ReflectColor1;
            float _RGBScale;
        CBUFFER_END

        TEXTURE2D(_MainTex);    SAMPLER(sampler_MainTex);
        TEXTURE2D(_ColorTex);   SAMPLER(sampler_ColorTex);
        TEXTURE2D(_bandian);    SAMPLER(sampler_bandian);
        TEXTURE2D(_caihongse); SAMPLER(sampler_caihongse);
        TEXTURE2D(_noise01);    SAMPLER(sampler_noise01);
        TEXTURE2D(_noise02);    SAMPLER(sampler_noise02);
        TEXTURE2D(_ReflectTex); SAMPLER(sampler_ReflectTex);

        // —— 原 surf 结构移植｜去粉修正 ——
        float MaskAlpha(float2 uv)
        {
            float2 uvMT = uv * _MainTex_ST.xy + _MainTex_ST.zw;
            return pow(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvMT).a, _MainTexPower);
        }

        float4 FruitColor(float2 uv)
        {
            float mask = MaskAlpha(uv);

            // 色彩底图
            float2 uvCT = uv * _ColorTex_ST.xy + _ColorTex_ST.zw;
            float4 colTex = SAMPLE_TEXTURE2D(_ColorTex, sampler_ColorTex, uvCT);

            // 噪波A
            float2 p16 = uv * float2(_Vector0.x, _Vector0.y) + _Time.y * float2(_Vector0.z, _Vector0.w);
            float n1 = SAMPLE_TEXTURE2D(_noise01, sampler_noise01, p16).r;

            // 噪波B
            float2 p29 = uv * float2(_Vector1.x, _Vector1.y) + _Time.y * float2(_Vector1.z, _Vector1.w);
            float n2 = SAMPLE_TEXTURE2D(_noise02, sampler_noise02, p29).r;

            // 点缀
            float2 uvBd = uv * _bandian_ST.xy + _bandian_ST.zw;
            float4 band = SAMPLE_TEXTURE2D(_bandian, sampler_bandian, uvBd);

            // 彩虹 UV 置换（保留原 panner63 + disp*_Float0）
            float2 uvRain = uv + _Time.y * float2(0.0, 0.2) + float2(n1, n2) * _Float0;
            float3 rainbow = SAMPLE_TEXTURE2D(_caihongse, sampler_caihongse, uvRain).rgb * colTex.rgb * _Float1;

            // 点缀高光（原 _Float2=20 直接糊白 → 折算 0.05，保留一闪一闪）
            float3 dots = pow(saturate(n1 * n2 * band.a), _Float3) * band.rgb * (_Float2 * 0.05);

            // 假反射（原 reflect(0,0,0)恒零 → 就是 _Time 滚动）
            float2 uvRefl = _Time.y * float2(0.2, 0.1);
            float3 refl = SAMPLE_TEXTURE2D(_ReflectTex, sampler_ReflectTex, uvRefl).rgb * _Reflect * _ReflectColor1.rgb;

            /* ★去粉关键：
               不再 + mask.xxx（Built-in 里 mask 是 Albedo灰、靠光照才隐约可见；
               2D 直出时加它等于往彩虹上糊白→发粉发灰）
               想要“边缘被轮廓收住、中心更透”，把下一行换成：
               float3 rgb = (rainbow + dots + refl) * _RGBScale * mask;
            */
            float3 rgb = (rainbow + dots + refl) * _RGBScale;

            // Alpha 照旧靠轮廓控形
            float alpha = lerp(mask, colTex.a, _AlphaSacale);
            return float4(saturate(rgb), alpha);
        }
        ENDHLSL

        /* ============ ① URP 2D Renderer 必需要（没它依然不画） ============ */
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode"="Universal2D" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            struct Attr { float4 posOS : POSITION; float2 uv : TEXCOORD0; };
            struct Vary  { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Vary vert(Attr v)
            {
                Vary o;
                o.posCS = TransformObjectToHClip(v.posOS.xyz);
                o.uv = v.uv;
                return o;
            }
            float4 frag(Vary i) : SV_Target { return FruitColor(i.uv); }
            ENDHLSL
        }

        /* ============ ② 万一切 URP ForwardRenderer 也能显示 ============ */
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            struct Attr { float4 posOS : POSITION; float2 uv : TEXCOORD0; };
            struct Vary  { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Vary vert(Attr v){ Vary o; o.posCS = TransformObjectToHClip(v.posOS.xyz); o.uv=v.uv; return o; }
            float4 frag(Vary i) : SV_Target { return FruitColor(i.uv); }
            ENDHLSL
        }

        /* ============ ③ 简化 URP ShadowCaster（2D一般走不到，留着不报错） ============ */
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            struct Attr { float4 posOS : POSITION; float2 uv : TEXCOORD0; };
            struct Vary  { float4 posCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Vary vert(Attr v){ Vary o; o.posCS = TransformObjectToHClip(v.posOS.xyz); o.uv=v.uv; return o; }
            float4 frag(Vary i) : SV_Target
            {
                float2 uvCT = i.uv * _ColorTex_ST.xy + _ColorTex_ST.zw;
                float a = lerp(MaskAlpha(i.uv),
                               SAMPLE_TEXTURE2D(_ColorTex, sampler_ColorTex, uvCT).a,
                               _AlphaSacale);
                clip(a - 0.01);
                return 0;
            }
            ENDHLSL
        }
    }
}