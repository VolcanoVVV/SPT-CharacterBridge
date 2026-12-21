#include "UnityCG.cginc"
#include "Assets/CBStyles/SceneResponse.cginc"
sampler2D _MainTex;
float4 _CBStyleSwitch,_CBLineColor,_CBEyeWindow,_CBVeilUV;
#define CB_FEATURE_CONTOUR 1
#include "Assets/FeatureMask.cginc"
float _CBPortraitFade;
float4 _CBMmd,_CBTint,_CBEdge;
struct LineIn {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;float4 rest:TEXCOORD4;};
struct LineOut {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 rest:TEXCOORD1;float3 wp:TEXCOORD2;float3 wn:TEXCOORD3;};
LineOut lineVert(LineIn v){
 LineOut o;
 o.pos=UnityObjectToClipPos(v.vertex);
 float3 n=mul((float3x3)UNITY_MATRIX_V,UnityObjectToWorldNormal(v.normal));
 float2 dir=n.xy*rsqrt(max(dot(n.xy,n.xy),.004));
 float width=_CBEdge.w*_CBLineColor.w*lerp(1,_CBStyleSwitch.z,_CBStyleSwitch.x);
 o.pos.xy+=dir*(2*width*o.pos.w)/_ScreenParams.xy;
 o.wp=mul(unity_ObjectToWorld,v.vertex).xyz;o.wn=UnityObjectToWorldNormal(v.normal);
 o.uv=v.uv;o.rest=v.rest.xyz;
 return o;
}
half4 lineFrag(LineOut i):SV_Target{
 half4 tex=tex2D(_MainTex,i.uv);
 if(_CBMmd.x>=3)discard;
 if(_CBMmd.x==2)clip((_CBMmd.w>.5?tex.a:1)*_CBMmd.y-_CBMmd.z);
 else if(_CBMmd.x==0)clip(tex.a-.35);
 if(_CBVeilUV.z>_CBVeilUV.x&&all(i.uv>=_CBVeilUV.xy)&&all(i.uv<=_CBVeilUV.zw))discard;
 half alpha=saturate(_CBTint.a)*.87*(1-_CBPortraitFade);
 if(_CBFeatureRole>5.5)alpha*=1-CBFeatureRead(i.pos);
 else if(_CBEyeWindow.w>0){
  float2 v=float2((abs(i.rest.x)-_CBEyeWindow.x)*.38,i.rest.y-_CBEyeWindow.y);
  alpha*=1-(1-smoothstep(.48,1.13,length(v)/_CBEyeWindow.w))*lerp(.72,_CBStyleSwitch.y,_CBStyleSwitch.x);
 }
 half3 dye=_CBLineColor.rgb*_CBEdge.rgb;
 #ifndef UNITY_COLORSPACE_GAMMA
 dye=GammaToLinearSpace(dye);
 #endif
 return CBSceneInk(half4(tex.rgb*dye*alpha,alpha),i.wp,i.wn);
}
