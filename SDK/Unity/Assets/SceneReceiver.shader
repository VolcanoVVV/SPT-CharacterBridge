Shader "Hidden/CharacterBridge/SceneReceiver" {
 SubShader {
  Cull Off ZWrite Off ZTest Equal ColorMask RGB
  CGINCLUDE
  #include "UnityCG.cginc"
  #include "CBStyles/SceneResponse.cginc"
  struct O { float4 pos:SV_POSITION;float3 wp:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2; };
  O vert(float4 vertex:POSITION,float3 normal:NORMAL,float2 uv:TEXCOORD0){
   O o;o.pos=UnityObjectToClipPos(vertex);
   o.wp=mul(unity_ObjectToWorld,vertex).xyz;
   o.n=UnityObjectToWorldNormal(normal);o.uv=uv;
   return o;
  }
  ENDCG
  Pass {
   Name "Relight"
   Blend DstColor SrcAlpha
   CGPROGRAM
   #pragma target 3.5
   #pragma vertex vert
   #pragma fragment frag
   half4 frag(O i):SV_Target{
    return CBResponse(i.wp,i.n,UnityWorldSpaceViewDir(i.wp),_CBReceiver);
   }
   ENDCG
  }
  Pass {
   Name "Heat"
   Blend Off
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment heat
   sampler2D _CBThermalAtlas;
   float4 _CBThermalST;
   half4 heat(O i):SV_Target{
    // Camera-local input to EFT's own thermal palette. Never write depth,
    // specular, normals, ambient occlusion or anything behind an occluder.
    float nv=saturate(abs(dot(CBSafeUnit(i.n),CBSafeUnit(UnityWorldSpaceViewDir(i.wp)))));
    float temp=lerp(.19,.345,max(_CBReceiver.x,_CBReceiver.w));
    temp=lerp(temp,.158,_CBReceiver.y);
    temp=lerp(temp,.106,_CBReceiver.z);
    // A subtle emissivity variation, independent of the visible light or hue.
    float3 base=tex2D(_CBThermalAtlas,i.uv*_CBThermalST.xy+_CBThermalST.zw).rgb;
    float grain=saturate(dot(base,float3(.27,.63,.1)));
    temp*=(.84+.16*nv)*(.955+.09*grain);
    return float4(temp,temp,temp,1);
   }
   ENDCG
  }
 }
 Fallback Off
}
