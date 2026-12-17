// Shared world-to-light projection. Smaller Z means closer to the light.
float4 _CBSelfOrigin,_CBSelfOptions;
float3 _CBSelfX,_CBSelfY;
#ifndef CB_CAPTURE_KEY
float3 _CBSelfLight;
#endif
float3 CBProject(float3 world){
 float3 p=world-_CBSelfOrigin.xyz;
 return .5+float3(dot(p,_CBSelfX),dot(p,_CBSelfY),-dot(p,_CBSelfLight))*_CBSelfOrigin.w;
}
#ifdef CB_DEPTH_PASS
float _RainMaterial;
sampler2D _MainTex;
#include "MmdSurface.cginc"
struct CBDepthVertex {float4 pos:SV_POSITION; float depth:TEXCOORD0;float2 uv:TEXCOORD1;};
CBDepthVertex CBDepth(float4 vertex:POSITION,float2 uv:TEXCOORD0,float4 rest:TEXCOORD4){
 CBDepthVertex o;
 float3 p=CBProject(mul(unity_ObjectToWorld,vertex).xyz);
 o.pos=float4(p.xy*2-1,.5,1);
 #if UNITY_UV_STARTS_AT_TOP
  o.pos.y=-o.pos.y;
 #endif
 // Neither a painted eye sparkle nor a pupil is an occluding shell.
 if(rest.w>1.5 || _RainMaterial==6)o.pos=float4(2,2,2,1);
 o.uv=uv;o.depth=p.z;
 return o;
}
float CBClosest(CBDepthVertex i):SV_Target{CBMmdClip(i.uv);return saturate(i.depth);}
#else
sampler2D _CBSelfMap;
float4 _CBFaceFocus;
half CBFilterShadow(float3 world,float3 p,float3 normal,float face){
 // Continuous face normals avoid exposing the individual cheek triangles.
 float3 geom=cross(ddx(world),ddy(world));
 float3 g=lerp(geom,normal,face);
 float nl=dot(g,_CBSelfLight);
 float cosTheta=abs(nl)*rsqrt(max(1e-24,dot(g,g)));
 // Compare each tap against the receiver plane to prevent slope acne.
 float2 slope=float2(dot(g,_CBSelfX),dot(g,_CBSelfY))*sign(nl)/max(abs(nl),1e-16);
 slope=clamp(slope,-2,2);
 float size=_CBSelfOptions.z;
 float2 pixel=p.xy*size-.5;
 float2 start=floor(pixel)-1;
 float bias=lerp(.0016,.004,face)*_CBSelfOrigin.w+lerp(1.8,.32,smoothstep(.02,.52,cosTheta))/size;
 float spread=lerp(.002,.011,face)*_CBSelfOrigin.w;
 // Limit depth feathering separately from the texel footprint. The full-body
 // filter used to smear short fringe shadows across the entire brow.
 float3 eyeDelta=world-_CBFaceFocus.xyz;
 float focus=saturate(_CBFaceFocus.w)*face*(1-smoothstep(.002025,.0064,dot(eyeDelta,eyeDelta)));
 float soft=saturate(_CBSelfOptions.y);
 spread=lerp(spread,lerp(.0011,.0036,soft)*_CBSelfOrigin.w,focus);
 float radius=lerp(2.,1.+.32*soft,focus);
 float darkness=0,weights=0;
 [unroll]for(int b=0;b<4;b++){
  [unroll]for(int a=0;a<4;a++){
   float2 tap=start+float2(a,b);
   float2 offset=tap-pixel;
   float2 w=max(0,1-abs(offset)/radius);
   w=lerp(w*w*w,w,lerp(soft,.72+.28*soft,focus));
   float depth=tex2Dlod(_CBSelfMap,float4((tap+.5)/size,0,0)).r;
   float delta=p.z+dot(offset,slope)/size-depth;
   float weight=w.x*w.y;
   darkness+=weight*smoothstep(bias,bias+spread,delta);
   weights+=weight;
  }
 }
 // Face curves already carry toon shading. Taper self-occlusion at the terminator.
 float facing=smoothstep(-.32,.42,dot(normal,_CBSelfLight));
 float coverage=darkness/max(weights,.001);
 coverage=lerp(coverage,smoothstep(.12,.88,coverage),focus*(1.-.38*soft));
 return _CBSelfOptions.x*coverage*lerp(1,.28+.72*facing,face);
}
half CBShadow(float3 world,float tag,float3 normal,float face){
 half result=0;
 float3 p=CBProject(world);
 UNITY_BRANCH if(_CBSelfOptions.x>0 && tag<1.5 && all(abs(p-.5)<.49)){
  result=CBFilterShadow(world,p,normal,face);
 }
 return result;
}
#endif

