Shader "Hidden/BridgeTest/Occluder" {
 SubShader {
  Tags {"RenderType"="Opaque" "Queue"="Geometry"}
  Pass {
   Tags {"LightMode"="ForwardBase"}
   Cull Off ZWrite On ZTest LEqual
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   float4 vert(appdata_base v):SV_POSITION{return UnityObjectToClipPos(v.vertex);}
   half4 frag():SV_Target{return half4(.04,.91,.07,1);}
   ENDCG
  }
 }
}
