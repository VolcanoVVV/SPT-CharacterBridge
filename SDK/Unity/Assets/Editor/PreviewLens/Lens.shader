Shader "Hidden/PreviewLens/Continuous" {
 Properties {
  _MainTex ("Lens",2D)="white"{}
  _Color ("Tint",Color)=(1,1,1,1)
  _ReflectColor ("Reflection",Color)=(.25,.25,.25,1)
  _Cube ("Environment",Cube)=""{}
  _OpacityScale ("Opacity",Float)=1
  _Tinted ("Tinted",Float)=0
  _Cull ("Cull",Float)=2
 }
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent"}
  Pass {
   ZTest LEqual ZWrite Off Cull [_Cull]
   Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   samplerCUBE _Cube;
   float4 _MainTex_ST;
   half4 _Color, _ReflectColor;
   half _OpacityScale, _Tinted;
   struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 normal:TEXCOORD1;float3 view:TEXCOORD2;};
   V vert(appdata_base v){
    V o;
    o.pos=UnityObjectToClipPos(v.vertex);
    o.view=WorldSpaceViewDir(v.vertex);
    o.normal=UnityObjectToWorldNormal(v.normal);
    o.uv=TRANSFORM_TEX(v.texcoord,_MainTex);
    return o;
   }
   half4 frag(V i):SV_Target {
    half3 n=normalize(i.normal), v=normalize(i.view);
    half4 tex=tex2D(_MainTex,i.uv);
    half3 tint=tex.rgb*_Color.rgb;
    half3 refl=texCUBE(_Cube,reflect(-v,n)).rgb*_ReflectColor.rgb;
    half edge=pow(1-saturate(abs(dot(n,v))),3);
    half glint=pow(saturate(dot(n,normalize(v+half3(-.48,.64,.60)))),46);
    half density=lerp(.14,.46,saturate(_Tinted));
    half alpha=clamp(density+tex.a*saturate(_OpacityScale)*.23+edge*.19,.06,.88);
    half3 color=tint*lerp(.72,.44,saturate(_Tinted))+refl*(.55+edge)+half3(.26,.29,.33)*glint;
    return half4(color*alpha,alpha);
   }
   ENDCG
  }
  Pass {
   Cull Off ZWrite Off ZTest Always Blend One OneMinusSrcAlpha
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment resolve
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   half4 resolve(v2f_img i):SV_Target {return tex2D(_MainTex,i.uv);}
   ENDCG
  }
 }
 Fallback Off
}
