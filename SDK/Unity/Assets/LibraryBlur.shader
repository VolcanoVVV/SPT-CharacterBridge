Shader "Hidden/CharacterBridge/LibraryBlur" {
Properties { _MainTex("Scene",2D)="black"{} }
SubShader {
 Cull Off ZWrite Off ZTest Always
 CGINCLUDE
 #include "UnityCG.cginc"
 sampler2D _MainTex;
 float4 _MainTex_TexelSize;
 float _Radius;
 half4 gaussian(float2 uv,float2 axis){
  half3 c=tex2D(_MainTex,uv).rgb*.227027;
  c+=(tex2D(_MainTex,uv-axis*1.384615).rgb+tex2D(_MainTex,uv+axis*1.384615).rgb)*.316216;
  c+=(tex2D(_MainTex,uv-axis*3.230769).rgb+tex2D(_MainTex,uv+axis*3.230769).rgb)*.070270;
  return half4(c,1);
 }
 half4 horizontal(v2f_img i):SV_Target{return gaussian(i.uv,float2(_Radius*_MainTex_TexelSize.w/_MainTex_TexelSize.z,0));}
 half4 vertical(v2f_img i):SV_Target{return gaussian(i.uv,float2(0,_Radius));}
 ENDCG
 Pass {
  CGPROGRAM
  #pragma vertex vert_img
  #pragma fragment horizontal
  ENDCG
 }
 Pass {
  CGPROGRAM
  #pragma vertex vert_img
  #pragma fragment vertical
  ENDCG
 }
}
Fallback Off
}