Shader "FX/UVStreamer/DistortBlendAdd_URP2D" {
    Properties {
        [HDR]_Color ("Color", Color) = (1,1,1,1)
        _ColorVal ("ColorVal", Float) = 1
        _MainTex ("MainTex", 2D) = "white" {}
        _TexNoise01Color ("TexNoise01Color", Color) = (1,1,1,1)
        _TexNoise01ColorVal ("TexNoise01ColorVal", Float) = 1
        _TexNoise01RRGB ("TexNoise01R-RGB", Range(0, 1)) = 0
        _TexNoise01 ("TexNoise01", 2D) = "white" {}
        _TexNoise02Color ("TexNoise02Color", Color) = (1,1,1,1)
        _TexNoise02ColorVal ("TexNoise02ColorVal", Float) = 1
        _TexNoise02RRGB ("TexNoise02R-RGB", Range(0, 1)) = 0
        _TexNoise02 ("TexNoise02", 2D) = "white" {}
        [MaterialToggle] _U ("U", Float) = 0
        [MaterialToggle] _V ("V", Float) = 0
        _raodongqiangdu ("raodongqiangdu", Float) = 0.2
        _TexNoise01Val ("TexNoise01Val", Float) = 0.2
        _TexNoise02Val ("TexNoise02Val", Float) = 0.5
        _HueSeparation ("HueSeparation", Float) = 0

        [Space][Space]
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15

        [Space][Space]
        _ExpansionSize("顶点外扩尺寸", Range(0,1)) = 0.1
        _RingWide("模糊环宽度", Range(0,1.0)) = 0
        _BloomColor("模糊基础颜色", Color) = (0,0,0,1)
        _BloomIntensity("模糊区域亮度", Range(0,5)) = 0
        _RecessionFactor("模糊区域颜色衰减", Range(0.1,10)) = 0.1
    }
    
    SubShader {
        Tags { 
            "Queue" = "Transparent" 
            "IgnoreProjector" = "True" 
            "RenderType" = "Transparent" 
            "RenderPipeline" = "UniversalPipeline"
        }
        LOD 100

        Pass {
            Name "FORWARD"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            
            Stencil {
                Ref [_Stencil]
                Comp [_StencilComp]
                Pass [_StencilOp]
                ReadMask [_StencilReadMask]
                WriteMask [_StencilWriteMask]
            }
            ColorMask [_ColorMask]

            Blend One One
            Cull Off
            ZWrite Off
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ UNITY_UI_CLIP_RECT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _ColorVal;
                float4 _MainTex_ST;
                float4 _TexNoise01Color;
                float _TexNoise01ColorVal;
                float _TexNoise01RRGB;
                float4 _TexNoise01_ST;
                float4 _TexNoise02Color;
                float _TexNoise02ColorVal;
                float _TexNoise02RRGB;
                float4 _TexNoise02_ST;
                float _U;
                float _V;
                float _raodongqiangdu;
                float _TexNoise01Val;
                float _TexNoise02Val;
                float _HueSeparation;
                
                float _StencilComp;
                float _Stencil;
                float _StencilOp;
                float _StencilWriteMask;
                float _StencilReadMask;
                float _ColorMask;
                float _ExpansionSize;
                float _RingWide;
                float4 _BloomColor;
                float _BloomIntensity;
                float _RecessionFactor;
                
                float4 _ClipRect;
                float _UIMaskSoftnessX;
                float _UIMaskSoftnessY;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_TexNoise01); SAMPLER(sampler_TexNoise01);
            TEXTURE2D(_TexNoise02); SAMPLER(sampler_TexNoise02);

            struct VertexInput {
                float4 vertex : POSITION;
                float2 texcoord0 : TEXCOORD0;
                float4 vertexColor : COLOR;
            };

            struct VertexOutput {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float4 vertexColor : COLOR;
                float4 mask : TEXCOORD1;
            };

            VertexOutput vert(VertexInput v) {
                VertexOutput o;
                o.uv0 = v.texcoord0;
                o.vertexColor = v.vertexColor;
                o.pos = TransformObjectToHClip(v.vertex.xyz);

                #ifdef UNITY_UI_CLIP_RECT
                float2 pixelSize = o.pos.w;
                pixelSize /= float2(1, 1) * abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(
                    v.vertex.xy * 2 - clampedRect.xy - clampedRect.zw, 
                    0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize.xy))
                );
                #else
                o.mask = half4(0, 0, 0, 0);
                #endif

                return o;
            }

            half4 frag(VertexOutput i, float facing : VFACE) : SV_Target {
                float isFrontFace = (facing >= 0 ? 1 : 0);
                float faceSign = (facing >= 0 ? 1 : -1);

                float4 node_3042 = _Time;
                
                float2 node_1641 = (i.uv0 + ((_TexNoise01Val * node_3042.g) * 2.0 - 1.0) * float2(1, 0));
                float4 _node_4199 = SAMPLE_TEXTURE2D(_TexNoise01, sampler_TexNoise01, TRANSFORM_TEX(node_1641, _TexNoise01));
                
                float2 node_784 = (i.uv0 + ((_TexNoise02Val * node_3042.g) * 2.0 - 1.0) * float2(1, 0));
                float4 _node_3502 = SAMPLE_TEXTURE2D(_TexNoise02, sampler_TexNoise02, TRANSFORM_TEX(node_784, _TexNoise02));
                
                float node_2850 = (_node_4199.r * _node_3502.r);
                
                float2 node_3957 = (i.uv0 + ((_TexNoise01Val * node_3042.g) * 2.0 - 1.0) * float2(0, 1));
                float4 node_4577 = SAMPLE_TEXTURE2D(_TexNoise01, sampler_TexNoise01, TRANSFORM_TEX(node_3957, _TexNoise01));
                
                float2 node_867 = (i.uv0 + ((node_3042.g * _TexNoise02Val) * 2.0 - 1.0) * float2(0, 1));
                float4 node_5413 = SAMPLE_TEXTURE2D(_TexNoise02, sampler_TexNoise02, TRANSFORM_TEX(node_867, _TexNoise02));
                
                float node_1100 = (node_4577.r * node_5413.r);
                
                float3 node_8686 = (
                    (lerp(float3(node_2850, node_2850, node_2850), (_node_4199.rgb * _node_3502.rgb * _TexNoise01Color.rgb * _TexNoise01ColorVal), _TexNoise01RRGB) * _U) + 
                    (_V * lerp(float3(node_1100, node_1100, node_1100), (node_4577.rgb * node_5413.rgb * _TexNoise02Color.rgb * _TexNoise02ColorVal), _TexNoise02RRGB))
                );
                
                float3 node_1702 = (float3(i.uv0, 0.0) + (_raodongqiangdu * node_8686));
                float3 node_3482 = (node_1702 + _HueSeparation);
                
                float4 _node_7162 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(node_3482, _MainTex));
                float4 node_6282 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(node_1702, _MainTex));
                
                float3 node_5550 = (node_1702 - _HueSeparation);
                float4 node_7783 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(node_5550, _MainTex));
                
                float _a = _node_7162.a * node_8686.x * i.vertexColor.a;
                
                float3 emissive = (((_Color.rgb * float3(_node_7162.r, node_6282.g, node_7783.b) * i.vertexColor.rgb) * _ColorVal) * (_a));
                float3 finalColor = emissive;

                float _alpha = _a;

                #ifdef UNITY_UI_CLIP_RECT
                half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                _alpha *= m.x * m.y;
                #endif

                finalColor *= _alpha;

                clip(_a - 0.001);

                return half4(finalColor, _alpha);
            }
            ENDHLSL
        }
    }
}