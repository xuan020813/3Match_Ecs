Shader "FX/Trail_Add_URP"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode1("CullMode", Float) = 0
        _MainTexColor("MainTexColor", Color) = (0.5500739,1,0.25,1)
        _MainTexColorPower("MainTexColorPower", Float) = 1
        _MainTexContrast("MainTexContrast", Float) = 1
        _MainTex("MainTex", 2D) = "white" {}
        _MainTex_U_Speed("MainTex_U_Speed", Float) = 0.8
        _MainTex_V_Speed("MainTex_V_Speed", Float) = 0
        _MaskTex("MaskTex", 2D) = "white" {}
        _MaskPower("MaskPower", Float) = 1
        _MaskScale("MaskScale", Float) = 1
        _NoiseTex("NoiseTex", 2D) = "white" {}
        _NoiseTex_U_Speed("NoiseTex_U_Speed", Float) = 0
        _NoiseTex_V_Speed("NoiseTex_V_Speed", Float) = 0
        _Displacement("Displacement", Float) = 0.02
        _HueTex("HueTex", 2D) = "white" {}
        [HideInInspector] _texcoord("", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "PreviewType"="Plane"}
        LOD 100

        Blend One One
        AlphaToMask Off
        Cull [_CullMode1]
        ColorMask RGBA
        ZWrite On
        ZTest LEqual
        Offset 0 , 0

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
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
                float4 ase_color : COLOR;
                float4 ase_texcoord1 : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _CullMode1;
                float4 _MainTexColor;
                float _MainTex_U_Speed;
                float _MainTex_V_Speed;
                float4 _MainTex_ST;
                float _NoiseTex_U_Speed;
                float _NoiseTex_V_Speed;
                float4 _NoiseTex_ST;
                float _Displacement;
                float _MainTexColorPower;
                float4 _HueTex_ST;
                float _MainTexContrast;
                float4 _MaskTex_ST;
                float _MaskPower;
                float _MaskScale;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_HueTex); SAMPLER(sampler_HueTex);
            TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.ase_color = v.color;
                o.ase_texcoord1.xy = v.ase_texcoord.xy;
                o.ase_texcoord1.zw = 0;

                float3 vertexValue = float3(0,0,0);
                v.vertex.xyz += vertexValue;

                o.vertex = TransformObjectToHClip(v.vertex.xyz);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half4 finalColor;

                float2 appendResult6 = float2(_MainTex_U_Speed, _MainTex_V_Speed);
                float2 uv_MainTex = i.ase_texcoord1.xy * _MainTex_ST.xy + _MainTex_ST.zw;
                float2 panner2 = _Time.y * appendResult6 + uv_MainTex;

                float2 appendResult18 = float2(_NoiseTex_U_Speed, _NoiseTex_V_Speed);
                float2 uv_NoiseTex = i.ase_texcoord1.xy * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
                float2 panner19 = _Time.y * appendResult18 + uv_NoiseTex;

                float4 tex2DNode14 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, panner19);
                float2 appendResult15 = float2(tex2DNode14.r, tex2DNode14.g);

                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, panner2 + (appendResult15 * _Displacement));

                float2 uv_HueTex = i.ase_texcoord1.xy * _HueTex_ST.xy + _HueTex_ST.zw;
                float4 hueColor = SAMPLE_TEXTURE2D(_HueTex, sampler_HueTex, uv_HueTex);

                float2 uv_MaskTex = i.ase_texcoord1.xy * _MaskTex_ST.xy + _MaskTex_ST.zw;
                float4 tex2DNode11 = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uv_MaskTex);

                float4 colorPart = i.ase_color * (_MainTexColor * tex2DNode1 * _MainTexColorPower * hueColor);
                // 指数可以是 0，而 0 的 0 次方在显卡上不是数，会画出黑点，所以底数不能到 0。
                float alphaPart = i.ase_color.a * (pow(max(tex2DNode1.r, 0.0001), _MainTexContrast) * (pow(max(tex2DNode11.r * tex2DNode11.a, 0.0001), _MaskPower) * _MaskScale));

                finalColor = colorPart * alphaPart;

                return finalColor;
            }
            ENDHLSL
        }
    }
    FallBack Off
}