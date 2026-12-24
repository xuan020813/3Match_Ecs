Shader "Tropicats/VFX/Alpha/mask + colorable + overexposure"
{
  Properties
  {
    _MainTex ("Texture Mask (RGB)", 2D) = "white" {}
    _Multiply ("Overexposure", float) = 1
  }
  SubShader
  {
    Tags
    { 
      "IGNOREPROJECTOR" = "true"
      "QUEUE" = "Transparent"
      "RenderType" = "Transparent"
    }
    Pass // ind: 1, name: 
    {
      Tags
      { 
        "IGNOREPROJECTOR" = "true"
        "QUEUE" = "Transparent"
        "RenderType" = "Transparent"
      }
      ZWrite Off
      Cull Off
      Fog
      { 
        Mode  Off
      } 
      Blend SrcAlpha OneMinusSrcAlpha
      // m_ProgramMask = 6
      CGPROGRAM
      //#pragma target 4.0
      
      #pragma vertex vert
      #pragma fragment frag
      
      #include "UnityCG.cginc"
      
      
      #define CODE_BLOCK_VERTEX
      //uniform float4x4 unity_ObjectToWorld;
      //uniform float4x4 unity_MatrixVP;
      uniform float _Multiply;
      uniform sampler2D _MainTex;
      struct appdata_t
      {
          float4 vertex :POSITION0;
          float4 color :COLOR0;
          float3 texcoord :TEXCOORD0;
      };
      
      struct OUT_Data_Vert
      {
          float4 color :COLOR0;
          float3 texcoord :TEXCOORD0;
          float4 vertex :SV_POSITION;
      };
      
      struct v2f
      {
          float4 color :COLOR0;
          float3 texcoord :TEXCOORD0;
      };
      
      struct OUT_Data_Frag
      {
          float4 color :SV_Target0;
      };
      
      float4 u_xlat0;
      float4 u_xlat1;
      OUT_Data_Vert vert(appdata_t in_v)
      {
          OUT_Data_Vert out_v;
          out_v.vertex = UnityObjectToClipPos(in_v.vertex);
          out_v.color = in_v.color;
          out_v.texcoord.xyz = float3(in_v.texcoord.xyz);
          return out_v;
      }
      
      #define CODE_BLOCK_FRAGMENT
      float u_colorScale;
      float3 u_textureSampleRGB;
      float4 u_finalColorWithAlpha;
      float u_mixedDepthValue;
      OUT_Data_Frag frag(v2f in_f)
      {
          OUT_Data_Frag out_f;
          u_textureSampleRGB.xyz = tex2D(_MainTex, in_f.texcoord.xy).xyz;

          // in_f.texcoord.z的值为0-1，随时间变化，通过粒子系统中的CustomData传入
          // 蓝色通道+in_f.texcoord.z 得到一个数值，向下取整后不是0，就是1
          u_mixedDepthValue = u_textureSampleRGB.z + in_f.texcoord.z;
          u_mixedDepthValue = floor(u_mixedDepthValue);
          
          // 绿色通道控制透明度，如果绿色为0，则透明度为0，如果绿色为1，则取in_f.color.w(其值在粒子系统中设置的，表示透明度),
          // 因为u_mixedDepthValue不是0就是1，所以随着时间变化，u_mixedDepthValue会越来越大，图片会逐渐消失，哪里先消失由蓝色通道控制
          u_finalColorWithAlpha.w = in_f.color.w * u_textureSampleRGB.y - u_mixedDepthValue;
          u_finalColorWithAlpha.w = clamp(u_finalColorWithAlpha.w, 0, 1);

          // in_f.color.xyz表示颜色，是粒子系统中的StartColor控制的
          // 红色通道控制颜色，越接近1，就越接近StartColor，反之越接近黑色
          u_colorScale = u_textureSampleRGB.x * _Multiply;  // _Multiply: 一个乘数，用来调整颜色深浅
          u_finalColorWithAlpha.xyz = float3(float3(u_colorScale, u_colorScale, u_colorScale) * in_f.color.xyz);
          out_f.color = u_finalColorWithAlpha;
          return out_f;
      }
      
      
      ENDCG
      
    } // end phase
  }
  FallBack Off
}
