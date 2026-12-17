Shader "Hidden/PreviewLens/Skip" {
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent" "ForceNoShadowCasting"="True"}
  Pass {
   ColorMask 0 ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   float4 vert(float4 vertex:POSITION):SV_POSITION {return float4(2,2,2,1);}
   half4 frag():SV_Target {return 0;}
   ENDCG
  }
 }
 Fallback Off
}
