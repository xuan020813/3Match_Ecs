Shader "FX/Particle_AlphaBlend"
{
    Properties
    {
        _Color("Color", Color) = (1,1,1,1)
        _ColorScale("ColorScale", Float) = 1
        _AlphaScale("AlphaScale", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode("CullMode", Float) = 0
        _MainTex("MainTex", 2D) = "white" {}
        [KeywordEnum(R,G,B,A)] _MainTexAlphaPass("MainTexAlphaPass", Float) = 3
        [HideInInspector] _texcoord("", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Unlit" }
        LOD 100
        Blend SrcAlpha OneMinusSrcAlpha
        AlphaToMask Off
        Cull [_CullMode]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _MAINTEXALPHAPASS_R _MAINTEXALPHAPASS_G _MAINTEXALPHAPASS_B _MAINTEXALPHAPASS_A
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _ColorScale;
                float _AlphaScale;
                float4 _MainTex_ST;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.uv = v.uv;
                o.color = v.color;
                o.vertex = TransformObjectToHClip(v.vertex.xyz);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv_MainTex = i.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv_MainTex);
                float staticSwitch44;
                #if defined(_MAINTEXALPHAPASS_R)
                    staticSwitch44 = tex2DNode1.r;
                #elif defined(_MAINTEXALPHAPASS_G)
                    staticSwitch44 = tex2DNode1.g;
                #elif defined(_MAINTEXALPHAPASS_B)
                    staticSwitch44 = tex2DNode1.b;
                #elif defined(_MAINTEXALPHAPASS_A)
                    staticSwitch44 = tex2DNode1.a;
                #else
                    staticSwitch44 = tex2DNode1.a;
                #endif

                float4 finalColor = (_Color * tex2DNode1 * _ColorScale) * i.color * (i.color.a * staticSwitch44 * _Color.a * _AlphaScale);
                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(finalColor);
            }
            ENDHLSL
        }
    }
}