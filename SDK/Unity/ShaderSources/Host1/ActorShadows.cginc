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
 #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
 float nearWeight=0,nearShadow=0,blocker=0;
 #endif
 #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
 // A body receiver needs the smooth normal at the light terminator. Keep
 // full cast silhouettes on the lit side and the authored face filter.
 float farCover=0;
 float body=_EF25Layout.x==2?E28Weight()*saturate(_EF28Skin.x)*saturate(_EFGrade.x):0;
 float litSkin=smoothstep(-.14,.52,dot(normal,_CBSelfLight));
 spread=lerp(spread,.011*_CBSelfOrigin.w,body);
 #endif
 [unroll]for(int b=0;b<4;b++){
  [unroll]for(int a=0;a<4;a++){
   float2 tap=start+float2(a,b);
   float2 offset=tap-pixel;
   float2 w=max(0,1-abs(offset)/radius);
   w=lerp(w*w*w,w,lerp(soft,.72+.28*soft,focus));
   float depth=tex2Dlod(_CBSelfMap,float4((tap+.5)/size,0,0)).r;
   float delta=p.z+dot(offset,slope)/size-depth;
   float weight=w.x*w.y;
   float shadowTap=smoothstep(bias,bias+spread,delta);
   darkness+=weight*shadowTap;
   #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
    float2 kernel=saturate(1-abs(offset));
    float compact=kernel.x*kernel.y;
    nearShadow+=compact*shadowTap;nearWeight+=compact;
    blocker+=weight*shadowTap*saturate((delta-bias)/max(.0001,.09*_CBSelfOrigin.w));
   #endif
   #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
   // Use only the central four existing taps for the separate-caster estimate.
   if(a>0&&a<3&&b>0&&b<3)farCover+=.25*smoothstep(.025*_CBSelfOrigin.w,.073*_CBSelfOrigin.w,delta);
   #endif
   weights+=weight;
  }
 }
 // Face curves already carry toon shading. Taper self-occlusion at the terminator.
 float facing=smoothstep(-.32,.42,dot(normal,_CBSelfLight));
 float coverage=darkness/max(weights,.001);
 #if defined(CB_EF30) && defined(CB_PAINT_CAPTURE)
 float separation=blocker/max(.0001,darkness);
 float amount=(_EF25Layout.x>0&&_EF25Layout.y!=9)?saturate(_EF30Material.y*_EF25Tune.x*_EFGrade.x):0;
 float sharp=(1-smoothstep(.035,.83,separation))*(1-.64*soft);
 float resolved=lerp(coverage,nearShadow/max(.001,nearWeight),sharp);
 coverage=lerp(coverage,resolved,amount*(1-.55*focus));
 #endif
 #if defined(CB_EF28) && defined(CB_PAINT_CAPTURE)
 float source=farCover*smoothstep(.055,.44,dot(normal,_CBSelfLight));
 #ifdef CB_EF31
 // Keep close contact and the shadow terminator. A detached caster should
 // receive a diffuse floor rather than compounding two dark multipliers.
 float remote=saturate(_EF31Detail.z*_EF30Material.y)*smoothstep(.055,.46,separation);
 coverage*=lerp(1,.045+.955*litSkin+(1.62-.154*remote)*source,body);
 #else
 coverage*=lerp(1,.045+.955*litSkin+1.62*source,body);
 #endif
 #endif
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

