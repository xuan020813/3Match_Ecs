Shader "FX/DirectionDissolve"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)]_CullMode("开启双面", Float) = 0
        [Space(20)]_MainColor("主贴图颜色", Color) = (1,1,1,1)
        _MainTex("主贴图", 2D) = "white" {}
        [KeywordEnum(R,G,B,A)] _MainTexPass("主贴图通道选择", Float) = 3
        [KeywordEnum(UV01,UV02)] _MainTexUVOffset("主贴图UV选择", Float) = 0
        [Space(20)]_MaskTex("遮罩图", 2D) = "white" {}
        [KeywordEnum(R,G,B,A)] _MaskTexPass("遮罩图通道选择", Float) = 0
        _MaskTexRotator("遮罩图旋转方向", Float) = 1.57
        [KeywordEnum(UV01,UV02)] _MaskTexUVOffset("遮罩图UV选择", Float) = 0
        [Space(20)]_LineColor("溶解边缘颜色", Color) = (1,0.6119033,0,1)
        _LineScale("溶解边缘范围", Float) = 0.02
        _LineNoiseScale("溶解边缘颗粒密集度", Float) = 20
        _NoiseTex_UTiling("溶解边缘噪波图U平铺", Float) = 1
        _NoiseTex_VTiling("溶解边缘噪波图V平铺", Float) = 1
        _Dissolve("溶解", Range(0, 1)) = 0.5624726
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
        }
        LOD 100

        Blend SrcAlpha OneMinusSrcAlpha
        AlphaToMask Off
        Cull [_CullMode]
        ColorMask RGBA
        ZWrite Off
        ZTest LEqual

        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainColor;
                float4 _MainTex_ST;
                float4 _MaskTex_ST;
                float _MaskTexRotator;
                float _Dissolve;
                float _LineScale;
                float _LineNoiseScale;
                float _NoiseTex_UTiling;
                float _NoiseTex_VTiling;
                float4 _LineColor;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float4 uv0 : TEXCOORD0;
                float4 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float2 voronoihash48(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float voronoi48(float2 v, float time, inout float2 id, inout float2 mr, float smoothness)
            {
                float2 n = floor(v);
                float2 f = frac(v);
                float F1 = 8.0;
                float F2 = 8.0;
                float2 mg = 0;
                for (int j = -1; j <= 1; j++)
                {
                    for (int i = -1; i <= 1; i++)
                    {
                        float2 g = float2(i, j);
                        float2 o = voronoihash48(n + g);
                        o = (sin(time + o * 6.2831) * 0.5 + 0.5);
                        float2 r = f - g - o;
                        float d = 0.5 * dot(r, r);
                        if (d < F1)
                        {
                            F2 = F1;
                            F1 = d;
                            mg = g;
                            mr = r;
                            id = o;
                        }
                        else if (d < F2)
                        {
                            F2 = d;
                        }
                    }
                }
                return F1;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                output.uv.xy = input.uv0.xy;
                output.uv.zw = input.uv1.xy;

                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = vertexInput.positionCS;

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 主贴图采样
                float2 uv_MainTex = input.uv.xy * _MainTex_ST.xy + _MainTex_ST.zw;
                float2 uv2_MainTex = input.uv.zw * _MainTex_ST.xy + _MainTex_ST.zw;
                #if defined(_MAINTEXUVOFFSET_UV01)
                float2 staticSwitch60 = uv_MainTex;
                #elif defined(_MAINTEXUVOFFSET_UV02)
                float2 staticSwitch60 = uv2_MainTex;
                #else
                float2 staticSwitch60 = uv_MainTex;
                #endif
                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, staticSwitch60);

                // 遮罩图采样与旋转
                float2 uv_MaskTex = input.uv.xy * _MaskTex_ST.xy + _MaskTex_ST.zw;
                float2 uv2_MaskTex = input.uv.zw * _MaskTex_ST.xy + _MaskTex_ST.zw;
                #if defined(_MASKTEXUVOFFSET_UV01)
                float2 staticSwitch62 = uv_MaskTex;
                #elif defined(_MASKTEXUVOFFSET_UV02)
                float2 staticSwitch62 = uv2_MaskTex;
                #else
                float2 staticSwitch62 = uv_MaskTex;
                #endif

                float cos3 = cos(_MaskTexRotator);
                float sin3 = sin(_MaskTexRotator);
                float2x2 rotMatrix = float2x2(cos3, -sin3, sin3, cos3);
                float2 rotator3 = mul(staticSwitch62 - float2(0.5, 0.5), rotMatrix) + float2(0.5, 0.5);
                float4 tex2DNode2 = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, rotator3);

                // 遮罩通道选择
                #if defined(_MASKTEXPASS_R)
                float staticSwitch76 = tex2DNode2.r;
                #elif defined(_MASKTEXPASS_G)
                float staticSwitch76 = tex2DNode2.g;
                #elif defined(_MASKTEXPASS_B)
                float staticSwitch76 = tex2DNode2.b;
                #elif defined(_MASKTEXPASS_A)
                float staticSwitch76 = tex2DNode2.a;
                #else
                float staticSwitch76 = tex2DNode2.r;
                #endif

                float temp_output_45_0 = step(saturate((staticSwitch76 - _Dissolve)), 0.0);

                // 主贴图通道选择
                #if defined(_MAINTEXPASS_R)
                float staticSwitch68 = tex2DNode1.r;
                #elif defined(_MAINTEXPASS_G)
                float staticSwitch68 = tex2DNode1.g;
                #elif defined(_MAINTEXPASS_B)
                float staticSwitch68 = tex2DNode1.b;
                #elif defined(_MAINTEXPASS_A)
                float staticSwitch68 = tex2DNode1.a;
                #else
                float staticSwitch68 = tex2DNode1.a;
                #endif

                // Voronoi 噪波
                float time48 = _Time.y;
                float2 texCoord50 = input.uv.xy * float2(1, 1) + float2(0, 0);
                float2 appendResult75 = float2((texCoord50.x * _NoiseTex_UTiling), (texCoord50.y * _NoiseTex_VTiling));
                float2 coords48 = appendResult75 * _LineNoiseScale;
                float2 id48 = 0;
                float2 uv48 = 0;
                float voroi48 = voronoi48(coords48, time48, id48, uv48, 0);

                // 最终颜色计算
                half4 finalColor = ((_MainColor * tex2DNode1 * _MainColor.a) * saturate(temp_output_45_0)) +
                                    (((staticSwitch68 * ((1.0 - temp_output_45_0) * step(saturate((staticSwitch76 - (_Dissolve + _LineScale))), 0.0))) *
                                      (pow(voroi48, 1.0) * 5.0)) * _LineColor * _LineColor.a);

                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(finalColor);
            }
        ENDHLSL

        // 2D Renderer 专用 Pass
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _MAINTEXUVOFFSET_UV01 _MAINTEXUVOFFSET_UV02
            #pragma shader_feature_local _MASKTEXPASS_R _MASKTEXPASS_G _MASKTEXPASS_B _MASKTEXPASS_A
            #pragma shader_feature_local _MASKTEXUVOFFSET_UV01 _MASKTEXUVOFFSET_UV02
            #pragma shader_feature_local _MAINTEXPASS_R _MAINTEXPASS_G _MAINTEXPASS_B _MAINTEXPASS_A
            ENDHLSL
        }

        // 3D 通用 Pass
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _MAINTEXUVOFFSET_UV01 _MAINTEXUVOFFSET_UV02
            #pragma shader_feature_local _MASKTEXPASS_R _MASKTEXPASS_G _MASKTEXPASS_B _MASKTEXPASS_A
            #pragma shader_feature_local _MASKTEXUVOFFSET_UV01 _MASKTEXUVOFFSET_UV02
            #pragma shader_feature_local _MAINTEXPASS_R _MAINTEXPASS_G _MAINTEXPASS_B _MAINTEXPASS_A
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}