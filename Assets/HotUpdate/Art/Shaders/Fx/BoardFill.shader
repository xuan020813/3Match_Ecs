// 幕布 / 冰 / 雪的格子花纹：形状取精灵自身（原遮罩图）的透明度，花纹按世界坐标从整关大图上取。
// 取代原来「每格 SpriteMask + 整关一张大图」的做法（遮罩每个要写一遍、擦一遍模板，且互不合批）。
//
// 花纹必须按世界坐标取：同材质的格子会被动态合批，合批后顶点已在世界空间，拿不到物体空间。
// 所以棋盘根节点的世界位置由 PieceViewManager 写进全局变量 _Match3BoardOrigin（默认 0），这里先减掉它换回棋盘坐标。
// 前提：根节点不旋转、不缩放（游戏 ViewRoot 在原点；老关卡编辑器在 (-4, -3.5)）。
// _FillWorld 是棋盘坐标下的范围，与原大图 prefab 的摆法一致
// （大图挂在根节点下 (5, 4)，300 PPU，3300×2700 = 11×9 格，所以覆盖 (-0.5, -0.5) ~ (10.5, 8.5)）。
// 材质：28_Curtain/_Deps/Mat/CurtainFill.mat、40_IceAndSnow/Mat/IceFill.mat、SnowFill.mat（一次性迁移脚本已删，见提交 eaf9fb61）。
// 大图已改为普通贴图（不再是精灵、不进 PieceAtlas），材质直接引用贴图。
Shader "Match3/Sprite/BoardFill"
{
    Properties
    {
        [PerRendererData] _MainTex ("形状（原遮罩图）", 2D) = "white" {}
        _FillTex ("整关花纹大图", 2D) = "white" {}
        _FillWorld ("大图覆盖的棋盘范围 (xy = 左下, zw = 宽高)", Vector) = (-0.5, -0.5, 11, 9)
        _Cutoff ("形状透明度阈值（与原 SpriteMask 一致）", Range(0, 1)) = 0.2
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

            float4 _Match3BoardOrigin;   // 全局：棋盘根节点的世界位置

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
                o.fillUv = (world.xy - _Match3BoardOrigin.xy - _FillWorld.xy) / _FillWorld.zw;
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
