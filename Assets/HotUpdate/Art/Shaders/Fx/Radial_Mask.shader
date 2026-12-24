// Made with Amplify Shader Editor v1.9.9.4
// Available at the Unity Asset Store - http://u3d.as/y3X 
// 适配 URP 2D Renderer
Shader "FX/Radial_Mask"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode( "CullMode", Float ) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SRC( "SRC", Float ) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DST( "DST", Float ) = 1
        [Toggle] _DepthSet( "DepthSet", Float ) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _Depth( "Depth", Float ) = 0
        _MainTex( "主贴图", 2D ) = "white" {}
        [Toggle] _MainTex_Pass( "主贴图通道选择(R A )", Float ) = 1
        _MainTex_P( "主贴图对比度", Float ) = 3
        _MaskColor01( "MaskColor01", Color ) = ( 0, 0.8941321, 1, 0 )
        _MaskColor02( "MaskColor02", Color ) = ( 1, 0, 0, 0 )
        _RadialMap( "径向贴图", 2D ) = "white" {}
        _RadialSet( "径向度", Range( 0, 1 ) ) = 0
        [HideInInspector] _texcoord( "", 2D ) = "white" {}
    }

    SubShader
    {
        Tags 
        { 
            "RenderType"="Transparent" 
            "Queue"="Transparent" 
            "RenderPipeline"="UniversalPipeline"
            "IgnoreProjector"="True"
            "CanUseSpriteAtlas"="True"
        }

        LOD 0

        Blend [_SRC] [_DST]
        AlphaToMask Off
        Cull [_CullMode]
        ColorMask RGBA
        ZWrite [_DepthSet]
        ZTest [_Depth]

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="Universal2D" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _SRC;
                float _DST;
                float _CullMode;
                float _Depth;
                float _DepthSet;
                float4 _MaskColor01;
                float4 _MaskColor02;
                float _MainTex_Pass;
                float _MainTex_P;
                float _RadialSet;
                float4 _MainTex_ST;
                float4 _RadialMap_ST;
            CBUFFER_END

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_RadialMap);
            SAMPLER(sampler_RadialMap);

            Varyings vert ( Attributes v )
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                // 传递原始 UV，保证两张贴图各自使用正确的 Tiling/Offset
                o.uv = v.uv;

                // 保留 ASE 顶点偏移逻辑（目前为空，但结构保留）
                float3 vertexValue = float3( 0, 0, 0 );
                #if ASE_ABSOLUTE_VERTEX_POS
                    v.positionOS.xyz = vertexValue;
                #else
                    v.positionOS.xyz += vertexValue;
                #endif

                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag ( Varyings IN ) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // 主贴图采样
                float2 uv_MainTex = IN.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                float4 tex2DNode1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv_MainTex);
                float lerpResult25 = lerp(tex2DNode1.r, tex2DNode1.a, _MainTex_Pass);

                // 径向贴图采样
                float2 uv_RadialMap = IN.uv * _RadialMap_ST.xy + _RadialMap_ST.zw;
                float radialValue = SAMPLE_TEXTURE2D(_RadialMap, sampler_RadialMap, uv_RadialMap).r;
                float temp_output_14_0 = lerpResult25 * saturate(step(radialValue, _RadialSet));

                // 最终颜色混合
                float4 maskColor = _MaskColor01 * (1.0 - temp_output_14_0) * pow(lerpResult25, _MainTex_P);
                float4 finalColor = lerp(maskColor, _MaskColor02, temp_output_14_0);

                // 场景的相机开着 HDR：透明度超过 1 会把底下的颜色减成负的，混出花斑。先夹回来，和不开 HDR 时一样。
                return saturate(finalColor);
            }
            ENDHLSL
        }
    }
}