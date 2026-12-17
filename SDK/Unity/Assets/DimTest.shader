Shader "Hidden/BridgeTest/Darken" {
 SubShader {
  Pass {
   Cull Off ZWrite Off ZTest Always Blend DstColor Zero ColorMask RGB
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #include "UnityCG.cginc"
   half4 frag(v2f_img i):SV_Target{return half4(.58,.58,.58,1);}
   ENDCG
  }
 }
}
