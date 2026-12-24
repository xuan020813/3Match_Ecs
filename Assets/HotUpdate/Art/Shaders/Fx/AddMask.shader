// Made with Amplify Shader Editor
// Available at the Unity Asset Store - http://u3d.as/y3X 
Shader "effect/AddMask"
{
    Properties
    {
        [HideInInspector] __dirty( "", Int ) = 1
        _Color("Color", Color) = (1,1,1,1)
        _Power("Power", Float) = 1
        _MainTex("MainTex", 2D) = "white" {}
        _Alpha("Alpha", 2D) = "white" {}
    }

    SubShader
    {
        Tags{ "RenderType" = "Transparent"  "Queue" = "Overlay" }

        Cull Off
        Blend One One
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0

            #include "UnityCG.cginc"

            #pragma skip_variants FOG_EXP FOG_EXP2

            struct VertexInput
            {
                float4 vertex	: POSITION;
                fixed4 color    : COLOR;
                float2 uv0		: TEXCOORD0;
            };

            struct v2f
            {
                float4 pos	    : SV_POSITION;
                fixed4 color    : COLOR;

                float4 uv		: TEXCOORD0;

                UNITY_FOG_COORDS(7)
            };

            uniform float4 _Color;
            uniform sampler2D _MainTex;
            uniform float4 _MainTex_ST;
            uniform float _Power;
            uniform sampler2D _Alpha;
            uniform float4 _Alpha_ST;

            v2f vert(VertexInput v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.pos = UnityObjectToClipPos(v.vertex);

                o.uv.xy = TRANSFORM_TEX(v.uv0, _MainTex);
                o.uv.zw = TRANSFORM_TEX(v.uv0, _Alpha);

                o.color = v.color;

                UNITY_TRANSFER_FOG(o, o.pos);

                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, i.uv.xy);
                fixed alpha = color.a * tex2D(_Alpha, i.uv.zw).a;
                fixed3 final = (_Color * color * _Power * alpha * i.color * i.color.a).rgb;
                UNITY_APPLY_FOG(i.fogCoord, final);
                return fixed4(final, 1.0);
            }

            ENDCG
        }
    }
}