// Coordinates in bind-pose metres. Keep the original contact and impact inputs.
#ifdef CB_ACTOR_RAIN
// Baked per slot by ActorWater. Zero keeps the original material path.
float4 _CBRainTraits,_CBRainOptics;
#endif
float4 _CBPlanes,_CBLeft,_CBRight,_CBWater,_CBKind;
sampler2D _CBZones,_RainExposureMap;
UNITY_DECLARE_TEX2D(_MetalMap);
float _SurfaceMix;
float _CBMmdWeather;
float _RainMaterial,_RainAmount,_Wetness,_SurfaceExposure;
float _DropletDensity,_DropletSize,_DropletSizeVariation,_DropletNormalStrength,_DropletSpecular;
float _WetnessRoughness,_FlowSpeed,_StreakAmount,_Metallic,_Roughness,_GlassOpacity;
float4 _SmallDroplets,_MediumDroplets,_LargeDroplets,_FlowDirection;
float CBLine(float y,float limit){
 return 1-smoothstep(limit-.008,limit+.016,y);
}
float CBContact(VOut i){
 float side=smoothstep(-.012,.012,i.rest.x);
 float4 m=lerp(_CBLeft,_CBRight,side);
 float live=lerp(CBLine(i.wp.y,_CBPlanes.x),CBLine(i.wp.y,_CBPlanes.y),side);
 float2 fringe=m.xz+.045*smoothstep(.34,.54,m.xz);
 float past=max(m.y*CBLine(i.rest.y,fringe.x),m.w*CBLine(i.rest.y,fringe.y));
 return max(live,past)*step(.5,i.rest.w);
}
float3 CBHash(float2 cell){
 float3 p=frac(cell.xyx*float3(.1031,.1030,.0973));
 p+=dot(p,p.yzx+33.33);
 return frac((p.xxy+p.yzz)*p.zyx);
}
#include "EndfieldRain.cginc"

#ifdef CB_MATERIAL_RAIN
 #include "RainSurfaceModel.hlsl"
 #include "RainWeather.cginc"
 #ifdef CB_RAIN_SHARED
  #include "RainSharedV2.cginc"
 #elif defined(CB_EF43)
  #include "CBStyles/Gen2/EF43Rain.cginc"
 #endif
#endif
struct CBFinish {
 #ifdef CB_MATERIAL_RAIN
 float4 traits;
 #endif
 float4 bead; // adhesion, radius multiplier, highlight, runoff
 float4 film; // saturation, absorption, gloss, roughness multiplier
};
CBFinish CBMaterial(float2 uv,float weave,float profile){
 float3 k=0;
 UNITY_BRANCH if(profile<.5)
  k=lerp(_CBKind.rgb,tex2D(_CBZones,uv).rgb,_CBKind.a);
 #ifdef CB_MATERIAL_RAIN
 float4 t=CBRainTraits(k,weave);
 if(profile==1)t=RainCloth;
 if(profile==2)t=RainCoating;
 if(profile==3)t=RainMetal;
 if(profile==4)t=lerp(RainCoating,RainGlass,.22);
 if(profile==5)t=RainSkin;
 if(profile==6)t=RainGlass;
 CBFinish m;
 m.traits=t;
 RainResponse(t,m.bead,m.film);
 if(profile==3||profile==6)m.film.y=.08;
 return m;
 #else
 float skin=profile==5?1:k.r;
 float leather=profile==2?1:k.g;
 float nylon=profile<.5?saturate(max(weave,k.b)):0;
 CBFinish m;
 m.bead=float4(.50,.79,.68,.14);
 m.film=float4(1,1.36,.42,1.55);
 m.bead=lerp(m.bead,float4(.82,.93,.94,.45),skin);
 m.film=lerp(m.film,float4(.62,.38,.78,1.09),skin);
 m.bead=lerp(m.bead,float4(1.10,1.08,1.13,.88),leather);
 m.film=lerp(m.film,float4(.84,.92,1,.94),leather);
 m.bead=lerp(m.bead,float4(.84,.92,.96,.65),nylon);
 m.film=lerp(m.film,float4(.82,.83,.86,1.12),nylon);
 if(profile==3){m.bead=float4(1.25,1.16,1.23,1);m.film=float4(.71,.15,.86,.81);}
 if(profile==4){m.bead=float4(.98,1.03,1.06,.82);m.film=float4(.76,.56,1.1,.86);}
 if(profile==6){m.bead=float4(1.34,.98,1.32,1.12);m.film=float4(.56,.07,1.14,.6);}
 return m;
 #endif
}
float3 CBUnit(float3 v){return v*rsqrt(max(dot(v,v),1e-30));}
float4 CBRand(float3 cell){
 float4 p=frac(cell.xyzx*float4(.1031,.1030,.0973,.1099));
 p+=dot(p,p.wzxy+33.33);
 return frac((p.xxyz+p.yzzw)*p.zywx);
}
struct CBWaterShape {
 #ifdef CB_ACTOR_RAIN
 float contour,lensRadius;
 #endif
 float3 slope;
 float coverage,shine,height,edge,trail;
 #ifdef CB_MATERIAL_RAIN
 RainPrint stamp;
 float strongest;
 #ifdef CB_RAIN_V2
 float front;
 #endif
 #endif
};
void CBAccumulate(inout CBWaterShape d,float3 slope,float cover,float shine,float height,float edge){
 // Overlapping beads coalesce without doubling the reflection.
 float w=cover/max(.0001,cover+d.coverage*(1-cover));
 d.slope=lerp(d.slope,slope,w);
 d.shine=lerp(d.shine,shine,w);
 d.height=lerp(d.height,height,w);
 d.edge=lerp(d.edge,edge,w);
 d.coverage+=cover*(1-d.coverage);
}
#ifdef CB_MATERIAL_RAIN
// Sparse table of actual surface points. Bucket overlaps include the largest
// allowed footprint. A collision only costs a rejected candidate, never a hit.
#ifndef CB_ACTOR_RAIN
Texture2D<float4> _CBSurfacePoints;
float4 _CBSurfaceGrid;
#endif
float4 CBSurfaceRead(uint n){
 return _CBSurfacePoints.Load(int3(n&1023u,n>>10,0));
}
uint CBSurfaceHash(int3 c,uint sheet){
 return ((uint)c.x*73856093u ^ (uint)c.y*19349663u ^ (uint)c.z*83492791u ^ sheet*265443577u)&(uint)_CBSurfaceGrid.x;
}
bool CBHasSurface(float sheet){return sheet>.5 && _CBSurfaceGrid.w>0 && _CBSurfaceGrid.w<3 && _CBSurfaceGrid.x>=1023;}
// Coarse cells hold a sparse subset of the exact same surface samples as
// the beads. Wet fronts travel around the sites only as moisture changes.
float CBSurfaceWick(float3 p,uint sheet,float moisture){
 int3 c=(int3)floor(p*9);
 float2 row=CBSurfaceRead(CBSurfaceHash(c,sheet)).zw;
 uint end=min((uint)(row.x+row.y),(uint)_CBSurfaceGrid.z);
 float wet=saturate(moisture*1.5);
 float field=0;
 [loop]for(uint j=(uint)row.x;j<end;j++){
  float4 site=CBSurfaceRead(j);
  uint code=(uint)site.w;
  if((code>>10)!=sheet)continue;
  float3 v=p-site.xyz;
  float xz=dot(v.xz,v.xz);
  if(xz>=.073*.073||abs(v.y)>=.139)continue;
  float seed=(code&255u)/255.;
  float radius=lerp(.027,.065,seed)*lerp(.59,1,wet);
  float y=v.y*lerp(.51,.84+.74*seed,smoothstep(-.047,.022,v.y));
  float r2=(xz*lerp(1.12,1.78,seed)+y*y)/(radius*radius);
  field=max(field,1-smoothstep(.00,1.13,r2));
 }
 return field;
}
void CBSurfaceBeads(inout CBWaterShape d,float3 p,float sheet,float px,float size,float density,
                    float3 down,float3 face,float lens,float patchiness,float clock,bool yarn){
 uint group=(uint)round(sheet);
 float2 row=CBSurfaceRead(CBSurfaceHash((int3)floor(p*_CBSurfaceGrid.y),group)).xy;
 uint end=min((uint)(row.x+row.y),(uint)_CBSurfaceGrid.z);
 [loop] for(uint j=(uint)row.x;j<end;j++){
  float4 pointData=CBSurfaceRead(j);
  uint code=(uint)pointData.w;
  if((code>>10)!=group)continue;
  float3 delta=p-pointData.xyz;
  float rr=dot(delta,delta);
  uint level=(code>>8)&3u;
  float reach=level==0u?.00225:(level==1u?.00520:.00980);
  if(rr>=reach*reach)continue;
  float4 band=level==0u?_SmallDroplets:(level==1u?_MediumDroplets:_LargeDroplets);
  float chance=level==0u?(.69+.55*patchiness)*(1-.84*lens):(level==1u?.94+.47*patchiness:1.28+.83*lens);
  if(yarn){band=float4(level==2u?.94:.77,1,1,13);chance=1;}
  float4 h=RainSeed(floor(pointData.xyz*1536)+float3(band.w,code&255u,level));
  #ifdef CB_RAIN_V2
  RainEvent evt=RainSchedule(clock,h,level);
  if(evt.visibility<=0)continue;
  // Keep the scarce fine spray near the camera. Larger drops stay readable in motion.
  chance*=level==0u?.36:(level==1u?1.52:1.84);
  float sampleRate=saturate(density*band.y*chance);
  float gate=frac(h.w+evt.shape.x*.397);
  float occupancy=smoothstep(gate*.96,gate*.96+.04,sampleRate)*evt.visibility;
  #else
  float occupancy=smoothstep(h.w*.96,h.w*.96+.04,saturate(density*band.y*chance));
  #endif
  if(occupancy<=0)continue;
  float limit=level==0u?.00118:(level==1u?.00278:.00610);
  float r=clamp(band.x*.001*size*lerp(1,.53+1.01*h.x*h.x,_DropletSizeVariation),1e-6,limit);
  #ifdef CB_RAIN_V2
  r=min(limit,r*lerp(1.14,1.03,lens));
  #endif
  float filter=1-smoothstep(.55,1.65,px/r);
  if(filter<=0)continue;
  // The centre remains exactly at the sampled barycentric location. A
  // local, thin tangent section keeps the outline on the receiving sheet.
  float3 q=delta/r;
  float depth=dot(q,face);
  #ifdef CB_RAIN_V2
  // Project a thin section of the footprint on this sheet. No animated UV offset.
  float2 local=float2(dot(q,cross(face,down)),dot(q,down));
  float aa=clamp(.55*px/r,.035,.8);
  float weight=occupancy*filter*(1-smoothstep(.38,.84,abs(depth)));
  weight*=1-smoothstep(.90*reach,reach,sqrt(rr));
  weight*=lerp(.30,1,smoothstep(.00055,.0022,band.x*.001*size));
  if(weight<=0 || dot(local,local)>(1.44+aa)*(1.44+aa))continue;
  RainHit hit=RainContactV2(local,aa,evt.shape,lens,evt.age,weight);
  if(hit.mask<=0)continue;
  if(hit.mask>d.strongest){
   d.stamp=hit.stamp;
   d.strongest=hit.mask;
  }
  d.front=max(d.front,hit.front);
  CBAccumulate(d,0,hit.mask,band.z,0,0);
  #else
  float3 slope;
  float dist=RainCap(q,down,h.y,lens,slope);
  float aa=clamp(.55*px/r,.055,.82);
  float mask=(1-smoothstep(1-aa,1+aa,dist))*occupancy*filter;
  mask*=1-smoothstep(.38,.84,abs(depth));
  mask*=1-smoothstep(.90*reach,reach,sqrt(rr));
  mask*=lerp(.32,1,smoothstep(.00055,.0022,band.x*.001*size));
  if(mask<=0)continue;
  if(_CBRainCap.x>.5 && !yarn){
   float speed=.24+.13*h.y;
   float age=frac(clock*speed-h.z)/speed;
   float hit=1-smoothstep(.05,max(.06,_CBRainCap.z),age);
   mask=saturate(mask*(1+.22*hit*lerp(saturate(face.y),1,_CBRainCap.w)));
  }
  if(mask>d.strongest){
   d.stamp.uv=float2(dot(q,cross(face,down)),dot(q,down));
   d.stamp.seed=h.z;
   d.stamp.aa=clamp(.55*px/r,.035,.8);
   d.strongest=mask;
  }
  CBAccumulate(d,0,mask,band.z,0,0);
  #endif
 }
}
#ifdef CB_RAIN_V2
// A contact field evaluated directly in bind metres. No point texture,
// per-frame hit/miss test, camera position or world-space projection.
// Each layer has its own orthogonal grid. Centres stay inside their cell
// even at maximum spread. A sheet seed distinguishes coincident layers and mirrored UVs.
void CBEmbeddedBand(inout CBWaterShape d,float3 p,float px,float3 down,float3 face,
                    float lens,float clock,float4 band,float pitch,float size,
                    float density,float level){
 float nominal=band.x*.001*size;
 if(nominal<=0 || band.y<=0 || density<=0 || px>=pitch*.65)return;
 float3 axis=CBUnit(float3(.37+band.w*.013,.78,1));
 float3 cell=(p-2*axis*dot(axis,p))/pitch+band.w*float3(.131,.271,.393);
 float4 h=RainSeed(floor(cell));
 float r=min(.37,nominal/pitch*lerp(1,.66+.76*h.x*h.x,_DropletSizeVariation));
 if(r<.0001)return;
 float3 offset=frac(cell)-.5-(h.yzw-.5)*(.98-2.5*r);
 // Reject distant centres before evaluating the time-dependent profile.
 float distSq=dot(offset,offset);
 if(distSq>2.56*r*r)return;
 float3 delta=(offset-2*axis*dot(axis,offset))/r;
 float depth=abs(dot(face,delta));
 if(depth>=.94)return;
 RainEvent evt=RainSchedule(clock,h,level);
 float gate=frac(h.x*.381+h.z*7.17+evt.shape.x*.47);
 float rate=saturate(band.y*density);
 float weight=evt.visibility*smoothstep(gate*.95,gate*.95+.05,rate);
 weight*=1-smoothstep(.43,.94,depth);
 weight*=1-smoothstep(.54,1.65,px/(pitch*r));
 // Feather the spatial boundary only, with no clock-dependent translation.
 float3 edge=abs(frac(cell)-.5);
 float border=max(edge.x,max(edge.y,edge.z));
 weight*=1-smoothstep(.45,.5,border);
 weight*=1-smoothstep(1.74*r*r,2.56*r*r,distSq);
 if(weight<.001)return;
 float section=sqrt(max(.28,1-depth*depth));
 float2 local=float2(dot(delta,cross(face,down)),dot(delta,down))/section;
 float aa=clamp(.52*px/(pitch*r*section),.035,.8);
 RainHit hit=RainContactV2(local,aa,evt.shape,lens,evt.age,weight);
 if(hit.mask<=0)return;
 if(hit.mask>d.strongest){d.stamp=hit.stamp;d.strongest=hit.mask;}
 d.front=max(d.front,hit.front);
 CBAccumulate(d,0,hit.mask,band.z,0,0);
}
void CBEmbeddedContacts(inout CBWaterShape d,float3 p,float sheet,float px,float size,float density,
                        float3 down,float3 face,float lens,float patchiness,float clock){
 float3 anchor=p+.53*CBRand(round(sheet)*float3(1,.13,.79)).xyz;
 float rate=density*max(.22,1+.38*patchiness);
 CBEmbeddedBand(d,anchor,px,down,face,lens,clock,_LargeDroplets,.0133,size,rate*(2.90+1.9*lens),2);
 CBEmbeddedBand(d,anchor,px,down,face,lens,clock,_MediumDroplets,.0071,size,rate*1.94,1);
 if(px<.0019)CBEmbeddedBand(d,anchor,px,down,face,lens,clock,_SmallDroplets,.0048,size,rate*.22*(1-.84*lens),0);
}
// Fibre transport is continuous across the stochastic contact cells.
float CBEmbeddedWick(float3 p,float moisture){
 float m=RainNoise(p*float3(17,8,17)+float3(1,21,7));
 float strand=RainNoise(p*float3(61,11,61)+.78*m);
 return smoothstep(.43,.81,.67*m+.33*strand)*smoothstep(.04,.68,moisture);
}
#endif
void CBPinned(inout CBWaterShape d,float3 p,float px,float4 band,float pitch,float size,float density,
              float3 down,float3 face,float clearLens){
 RainDrop bead=RainPinned(p,down,px,band,pitch,size,density,_DropletSizeVariation,_SurfaceMix,clearLens);
 // Let the smallest spray fade into the film instead of reading as grain.
 float weight=lerp(.32,1,smoothstep(.00055,.0022,band.x*.001*size));
 float mask=bead.imprint*weight;
 if(mask>d.strongest){
  d.stamp=RainSection(bead,down,face,px);
  d.strongest=mask;
 }
 CBAccumulate(d,0,mask,band.z,0,0);
}
#endif
// Each cell encloses a randomly offset sphere. Its intersection with the
// animated surface is continuous across UV islands and all projection axes.
void CBDrop(inout CBWaterShape d,float3 p,float px,float4 band,float pitch,float size,float density){
 float radius=band.x*.001*size;
 float fade=1-smoothstep(.55,1.65,px/max(radius,1e-6));
 UNITY_BRANCH if(fade>0 && band.y>0 && density>0){
  // Independent orthogonal frames avoid aligned layers. Bound the jitter
  // by the actual radius, so no sphere is cut off at a cell wall.
  float3 axis=CBUnit(float3(.37+band.w*.013,.78,1));
  float3 grid=(p-2*axis*dot(axis,p))/pitch+band.w*float3(2.31,1.71,3.93);
  float4 h=CBRand(floor(grid));
  float2 rnd=frac(h.xy*17.31+h.zw*13.47);
  float r=min(.415,radius/pitch*lerp(1,.52+1.02*rnd.x*rnd.x,_DropletSizeVariation));
  float3 warp=1+_SurfaceMix*(h.zxy-.5)*.28;
  float3 extent=r/warp;
  float3 q=(frac(grid)-.5-(h.xyz-.5)*max(0,.96-2*extent))/max(.0001,r);
  float3 shape=q*warp;
  float dist=length(shape);
  dist+=_SurfaceMix*.057*shape.x*shape.y*shape.z;
  float aa=clamp(.5*px/max(1e-6,pitch*r),.025,.78);
  float active=smoothstep(h.w*.96,h.w*.96+.04,saturate(density*band.y));
  float cover=(1-smoothstep(1-aa,1+aa,dist))*active*fade;
  float z=sqrt(saturate(1-dist*dist));
  float3 gradient=shape*warp;
  float3 slope=(gradient-2*axis*dot(axis,gradient))*(.90/max(.53,z));
  CBAccumulate(d,slope,cover,band.z,z*r*pitch,smoothstep(.64,1,dist));
 }
}
// Only the sparse runoff population advances with the weather clock.
void CBStream(inout CBWaterShape d,float3 p,float3 down,float3 face,float px,float t,float amount,float size){
 const float pitch=.076;
 float3 grid=p/pitch+float3(.53,.27,.47);
 float4 h=CBRand(floor(grid)+19);
 float3 local=frac(grid)-.5;
 float3 delta=(local-(h.xyz-.5)*.45)*pitch;
 float3 side=CBUnit(cross(face,down));
 float along=dot(delta,down);
 float across=dot(delta,side);
 float depth=abs(dot(delta,face));
 #ifdef CB_RAIN_V2
 float phase=frac(RainDriftPhase(t,.105+.097*h.y,h));
 #else
 float phase=frac(t*(.105+.097*h.y)+h.x);
 #endif
 float life=smoothstep(0,.12,phase)*(1-smoothstep(.82,1,phase));
 float probability=smoothstep(h.w*.94,h.w*.94+.06,saturate(amount));
 float border=max(abs(local.x),max(abs(local.y),abs(local.z)));
 float gate=probability*life*(1-smoothstep(.012,.025,depth))*(1-smoothstep(.41,.495,border));
 float radius=clamp(_LargeDroplets.x*.001*size*(.75+.46*h.z),.0004,.0045);
 float y=along-(phase-.5)*.048;
 float x=across+radius*(.24*sin(320*along+h.z*32)+.095*sin(837*along+h.y*8));
 float tail=smoothstep(.0001,.004,-y)*(1-smoothstep(.016,.046,-y));
 float width=radius*(.34+.088*sin(along*543+19*h.y))*tail;
 float trail=tail*(1-smoothstep(max(0,width-px*.5),width+px*.5,abs(x)));
 float u=clamp(x/max(.0001,width),-1,1);
 CBAccumulate(d,side*u*.76,trail*gate*.86,.82,width*.45,abs(u));
 d.trail=trail*gate;
 float2 q=float2(x,y*.75)/radius;
 float r=length(q),aa=clamp(px*.5/radius,.02,.82);
 float z=sqrt(saturate(1-r*r));
 #ifdef CB_MATERIAL_RAIN
 float head=gate*(1-smoothstep(1-aa,1+aa,r));
 if(head>d.strongest){
  d.strongest=head;
  d.stamp.uv=q;
  d.stamp.aa=aa;
  d.stamp.seed=h.z;
 }
 #endif
 CBAccumulate(d,(side*q.x+down*q.y*.75)/max(.6,z),gate*(1-smoothstep(1-aa,1+aa,r)),_LargeDroplets.z,z*radius,smoothstep(.62,1,r));
}
float CBPower5(float x){float xx=x*x;return xx*xx*x;}
float3 CBEnvironment(float3 r,float rough,float3 key){
 half4 hdr=UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,r,rough*(1.7-.7*rough)*6);
 float3 env=DecodeHDR(hdr,unity_SpecCube0_HDR);
 #ifdef UNITY_COLORSPACE_GAMMA
  env=GammaToLinearSpace(max(0,env));
 #endif
 // Command-buffer portraits may have no reflection probe. A broad sky
 // and a narrow reflected strip keep the same studio key as the character.
 float sky=smoothstep(-.13-rough,.24+rough,r.y);
 float strip=pow(saturate(dot(r,CBUnit(float3(-key.x,.72,-key.z)))),lerp(75,5,rough));
 return max(env,float3(.64,.81,1)*(.016+.24*sky+.95*strip));
}
float3 CBKey(){
 if(_CBSelfOptions.x>0)return _CBSelfLight;
 if(dot(_WorldSpaceLightPos0.xyz,_WorldSpaceLightPos0.xyz)>.01 && _WorldSpaceLightPos0.w==0)
  return CBUnit(_WorldSpaceLightPos0.xyz);
 return CBUnit(float3(.26,.40,1));
}
// Correlated Smith visibility and GGX, with a finite-width light source.
float3 CBLobe(float3 n,float3 v,float3 l,float rough,float3 f0,float shadow,out float grazing){
 float3 h=CBUnit(l+v);
 float nv=max(.025,saturate(dot(n,v))),nl=saturate(dot(n,l));
 float nh=saturate(dot(n,h)),lh=saturate(dot(l,h));
 float a=max(.079,rough*rough),a2=a*a;
 float denom=nh*nh*(a2-1)+1;
 float D=a2/(UNITY_PI*denom*denom);
 float visibility=.5/max(.001,nl*sqrt(nv*nv*(1-a2)+a2)+nv*sqrt(nl*nl*(1-a2)+a2));
 float3 F=f0+(1-f0)*CBPower5(1-lh);
 grazing=CBPower5(1-nv);
 float3 probe=CBEnvironment(reflect(-v,n),rough,l);
 float3 light=max(float3(.82,.87,.95),_LightColor0.rgb);
 return probe*lerp(f0,max(f0,1-rough),grazing)/(1+a2)+light*D*visibility*F*nl*(1-shadow);
}
#include "HybridSurface.cginc"
#ifdef CB_MATERIAL_RAIN
// Compatibility for meshes without baked normals. Orient the rest plane
// deterministically even if the camera crosses a double-sided sheet.
float3 CBRainFace(float3 anchor,float3 dx,float3 dy){
 if(dot(anchor,anchor)>.0001)return CBUnit(anchor);
 float3 f=CBUnit(cross(dx,dy)),a=abs(f);
 if(max(a.x,max(a.y,a.z))<.1)return float3(0,0,1);
 float pivot=a.x>=max(a.y,a.z)?f.x:(a.y>=a.z?f.y:f.z);
 return pivot<0?-f:f;
}
float CBRainFacing(float up){
 return lerp(.12,.74,smoothstep(-.94,-.04,up))+.26*smoothstep(0,.94,up);
}
#endif
struct CBMoisture {
 float liquid,film;
 float3 gravity;
 CBFinish finish;
};
CBMoisture CBMoisten(VOut i,float weave,CBRegion region){
 CBMoisture m=(CBMoisture)0;
 #ifdef CB_RAIN_OFF
 return m;
 #endif
 float contact=CBContact(i);
 #ifdef CB_MATERIAL_RAIN
 float rain=max(CBActiveRain(_Wet),_RainAmount);
 #else
 float rain=max(_Wet,_RainAmount);
 #endif
 bool receive=i.uv.z==0 && max(rain,contact)*_WetResponse>0;
 #ifdef CB_MATERIAL_RAIN
 receive=receive&&!CBRainDryDetail();
 #ifdef CB_ACTOR_RAIN
 receive=receive&&_CBRainOptics.x!=3;
 #endif
 #endif
 UNITY_BRANCH if(receive){
  float2 uv=i.uv.xy;
  float weather=_CBMmd.x>0?_CBMmdWeather:_RainMaterial;
  m.finish=CBMaterial(uv,weave,weather);
  UNITY_BRANCH if(region.mix>0 && weather==0){
   CBFinish mapped=CBMaterial(uv,0,region.rain.x);
   mapped.bead.x*=region.rain.y;
   mapped.bead.w*=region.rain.z;
   mapped.film.x*=region.rain.w;
   m.finish.bead=lerp(m.finish.bead,mapped.bead,_SurfaceMix);
   m.finish.film=lerp(m.finish.film,mapped.film,_SurfaceMix);
   #ifdef CB_MATERIAL_RAIN
   m.finish.traits=lerp(m.finish.traits,mapped.traits,_SurfaceMix);
   #endif
  }
  #ifdef CB_ACTOR_RAIN
  // The explicit finish replaces only the rain response. PMX alpha,
  // cutout, skin shading and the physical material remain untouched.
  if(_CBRainOptics.x==1||_CBRainOptics.x==2){
   m.finish.traits=_CBRainTraits;
   RainResponse(_CBRainTraits,m.finish.bead,m.finish.film);
  }
  #endif
  m.gravity=dot(_FlowDirection.xyz,_FlowDirection.xyz)<1e-6?float3(0,-1,0):normalize(_FlowDirection.xyz);
  float2 map=tex2D(_RainExposureMap,uv).rg;
  map*=lerp(1,float2(.69+.31*region.sky,region.ao),region.mix);
  // The baked field is directional. Blend it out for horizontal/reverse rain.
  map*=1-saturate(i.shelter.xy)*float2(.48,.36)*saturate(-m.gravity.y);
  float up=-dot(normalize(i.normal),m.gravity);
  float exposure=_SurfaceExposure*map.r*lerp(.32,1,map.g);
  #ifdef CB_MATERIAL_RAIN
  // Wetting and its threshold use the same bind normal as the droplets.
  // Lighting still uses the deformed normal later, after coverage is fixed.
  float retained=exposure*CBRainFacing(-dot(CBUnit(i.rainNormal.xyz),m.gravity));
  float exposed=(_CBSurfaceGrid.w==3||CBHasSurface(i.rainNormal.w))?retained:exposure*CBRainFacing(up);
  #else
  float exposed=exposure*(lerp(.12,.74,smoothstep(-.94,-.04,up))+.26*smoothstep(0,.94,up));
  float retained=exposed;
  #endif
  #ifdef CB_MATERIAL_RAIN
  // Compress only the slot coefficient. Authored masks, weather and exposure stay linear.
  float mask=tex2D(_WetZone,uv).r*_WetResponse/(.18+.82*_WetResponse);
  #else
  float mask=tex2D(_WetZone,uv).r*_WetResponse;
  #endif
  m.liquid=saturate(max(contact,rain*retained)*mask);
  m.film=saturate(max(contact,rain*exposed*(1+.6*(1-map.g)))*mask*_Wetness*m.finish.film.x);
 }
 return m;
}
// The metal substrate has its own F0 and roughness even when fully wet.
// The dielectric layer above it never changes metallic.
float3 CBSubstrate(float3 paint,VOut i,float3 n,float3 v,float shadow,out float opacity){
 opacity=1;
 if(_CBMmd.x==3 || _CBMmd.x==6)return paint;
 UNITY_BRANCH if(_RainMaterial==3 || _RainMaterial==6){
  bool glass=_RainMaterial==6;
  float2 map=UNITY_SAMPLE_TEX2D(_MetalMap,i.uv.xy).rg;
  float metal=glass?0:saturate(_Metallic*map.r);
  float rough=glass?(_CBMmd.x==4?.19:.095):max(.04,_Roughness*map.g);
  float3 base=GammaToLinearSpace(saturate(paint));
  float grazing;
  float3 conductor=lerp(base,GammaToLinearSpace(saturate(tex2D(_MainTex,i.uv.xy).rgb*_Color.rgb)),.46);
  float3 bounce=CBLobe(n,v,CBKey(),rough,lerp(.04,conductor,metal),shadow,grazing);
  // The SDK shade/lit pair already contains painted metal reflections.
  bounce+=base*metal*.63*(1-grazing);
  if(glass)opacity=lerp(_CBMmd.x>=3?_CBMmd.y:_GlassOpacity,1,.04+.96*grazing);
  paint=LinearToGammaSpace(base*(1-metal)+bounce/max(.04,opacity));
 }
 return paint;
}
#ifdef CB_ACTOR_RAIN
Texture2D<float4> _CBRainDrops;
float4 _CBRainState;
float4 CBRecord(uint index){
 return _CBRainDrops.Load(int3(index&1023u,index>>10,0));
}
// The live texture carries a compact per-instance list, no screen or world projection.
// Each entry belongs to a material, a connected sheet and an explicit surface point.
void CBReadRain(inout CBWaterShape d,float3 p,float px,float3 face,float3 down,
                float sheet,float lens,float size,inout float wake){
 if(_CBRainState.z<.5||sheet<.5||size<=0)return;
 uint key=(uint)round(sheet)+16384u*(uint)_CBSurfaceGrid.z;
 int3 c=(int3)floor(p*40);
 uint bucket=((uint)c.x*73856093u^(uint)c.y*19349663u^(uint)c.z*83492791u^key*265443577u)&8191u;
 float2 row=CBRecord(bucket).xy;
 uint end=min((uint)(row.x+row.y),(uint)_CBRainState.w);
 [loop] for(uint k=(uint)row.x;k<end;k++){
  uint id=(uint)CBRecord(k).x;
  float4 a=CBRecord(id);
  if((uint)a.w!=key)continue;
  float4 b=CBRecord(id+1u);
  float4 state=CBRecord(id+2u);
  float t=saturate(_CBRainState.y);
  float3 offset=p-lerp(a.xyz,b.xyz,t);
  float radius=state.x;
  float dist2=dot(offset,offset);
  if(dist2>radius*radius*2.56 || radius<.00001)continue;
  float3 q=offset/radius;
  float depth=abs(dot(face,q));
  if(depth>.89)continue;
  float2 plane=float2(dot(q,cross(face,down)),dot(q,down));
  float aa=clamp(.48*px/radius,.034,.8);
  float visibility=(1-smoothstep(.55,1.58,px/radius))*(1-smoothstep(.32,.89,depth));
  float age=max(0,state.y+_CBRainState.x);
  float fade=smoothstep(0,.85,state.z-_CBRainState.x);
  float4 seed=RainSeed(float3(state.w,17,53));
  RainHit hit=RainContactV2(plane,aa,seed,lens,age,visibility*fade);
  if(hit.mask<=0)continue;
  if(hit.mask>d.strongest){
   d.stamp=hit.stamp;
   d.contour=hit.contour;
   // Keep the dominant radius separate from the blended film height.
   d.lensRadius=radius;
   d.strongest=hit.mask;
  }
  d.front=max(d.front,hit.front);
  CBAccumulate(d,0,hit.mask,b.w,0,0);
  wake=max(wake,hit.mask*.18);
 }
}
// Map a material-space drop axis through the deformed triangle Jacobian.
// Relative positions omit world translation to avoid jitter far from the origin.
float3 CBAdvectAxis(float3 tangent,float3 dx,float3 dy,float3 wx,float3 wy,float3 face){
 float orientation=dot(cross(dx,dy),face)<0?-1:1;
 return CBUnit((wx*dot(cross(dy,face),tangent)+wy*dot(cross(face,dx),tangent))*orientation);
}
// Older receivers keep a nonzero diffuse floor at night. Only light
// actually reaching this fragment may feed the lens or its impact wave.
float CBLensEnergy(float3 wp){
 float response=1;
 #ifdef CB_SCENE_RESPONSE_INCLUDED
 if(_CBSceneState.x>0){
  float3 incident=max(_CBSceneSky.rgb,_CBSceneFloor.rgb)+_CBSceneSun.rgb*saturate(_CBSceneSun.w);
  float energy=max(incident.r,max(incident.g,incident.b));
  // Most outdoor pixels need no local-light traversal.
  UNITY_BRANCH if(energy<.055 && _CBSceneState.z>0){
   [unroll] for(int k=0;k<4;k++){
    if(k>=_CBSceneState.z)break;
    float3 ray=_CBLampPos[k].xyz-wp;
    float dist2=dot(ray,ray)*_CBLampPos[k].w;
    float4 axis=_CBLampAxis[k];
    float cone=axis.w<0?1:smoothstep(axis.w,lerp(axis.w,1,.6),dot(-CBUnit(ray),axis.xyz));
    float fall=saturate(1-dist2);
    float4 lamp=_CBLampRGB[k];
    energy+=max(lamp.r,max(lamp.g,lamp.b))*lamp.a*cone*fall*fall/(1+6*dist2);
   }
  }
  response=smoothstep(0,.055,energy);
 }
 #endif
 return response;
}
// Reflect a finite patch of the sky in a shallow, asymmetric lens. All
// distances are in drop radii. The same footprint filters the two short
// edges, including on subpixel beads. No derivatives inside the hit branch.
float CBCatchlight(float2 delta,float2 span,float aa){
 float w=max(.028,aa);
 float2 f=1-smoothstep(max(0,span-w),span+w,abs(delta));
 float2 coverage=min(1,span/w);
 return f.x*f.y*coverage.x*coverage.y;
}

// Differential transmission into the painted substrate. Subtract the
// planar ray so that a flat interface never translates the texture.
// Invert the skinned pixel basis, avoiding absolute-world ddx precision.
struct CBLensChart {
 float2 uv,du,dv;
 float3 wx,wy;
 float radius;
};
float3 CBThroughPaint(float3 wet,CBLensChart c,float3 N,float3 eye,float3 ray,
                      float contour,float aa,float strength){
 float3 area=cross(c.wx,c.wy);
 float3 dual=area/max(dot(area,area),1e-28);
 float3 plane=refract(-eye,N,.7502);
 float3 bend=ray/max(.42,-dot(ray,N))-plane/max(.42,-dot(plane,N));
 float body=saturate(-contour*1.55);
 float3 shift=bend*(c.radius*.86*body*strength);
 float2 delta=float2(dot(cross(c.wy,dual),shift),dot(cross(dual,c.wx),shift));
 // Clamp near silhouettes and tiny UV islands. Stop at UV borders,
 // reject cutout transitions and never resample a neighbouring frame.
 delta*=min(1,2.6/max(.0001,length(delta)));
 float2 uvShift=c.du*delta.x+c.dv*delta.y;
 uvShift*=min(1,.0023/max(.000001,length(uvShift)));
 float2 edge=min(frac(c.uv),1-frac(c.uv));
 float2 allow=saturate(edge/(abs(uvShift)+.000001));
 uvShift*=min(allow.x,allow.y);
 float4 here=tex2Dgrad(_MainTex,c.uv,c.du,c.dv);
 float4 there=tex2Dgrad(_MainTex,c.uv+uvShift,c.du,c.dv);
 float amount=(1-smoothstep(.11,.32,aa))*(1-smoothstep(.045,.23,abs(here.a-there.a)));
 float3 tint=clamp((there.rgb+.055)/(here.rgb+.055),.63,1.52);
 return wet*lerp(1,tint*tint,.73*amount);
}

float3 CBThinLens(float3 wet,float3 normal,float3 eye,float3 key,float3 tx,float3 ty,
                  float shade,float shine,float4 traits,RainPrint stamp,float contour,CBLensChart chart){
 // Re-orthogonalise after skinning. Retain the chart's downhill and
 // handedness even on back faces and mirrored islands.
 float3 N=dot(eye,normal)<0?-normal:normal;
 float3 Y=CBUnit(ty-N*dot(N,ty));
 float3 X=CBUnit(cross(N,Y));
 X*=dot(X,tx)<0?-1:1;
 float2 q=stamp.uv;
 float a=stamp.aa;
 float3 variation=frac(stamp.seed*float3(13.71,21.53,7.31));
 float cloth=smoothstep(.24,.95,traits.x);
 float clear=smoothstep(.34,.80,traits.w);
 float hair=clear*smoothstep(.20,.57,traits.y);
 float hard=(1-clear)*(1-cloth);
 float nv=saturate(dot(N,eye));
 float nl=dot(N,key);
 float sunlit=smoothstep(-.17,.66,nl)*(1-saturate(shade));
 float facing=smoothstep(.04,.83,nv);
 float3 R=reflect(-eye,N);
 float2 E=float2(dot(X,eye),dot(Y,eye));
 float2 L=float2(dot(X,key),dot(Y,key));
 float2 h=(L+E)*rsqrt(max(.06,2+2*dot(eye,key)));
 float2 radial=q*float2(1,.83);
 float2 steep=radial*.87*rsqrt(max(.22,1.28-.92*dot(radial,radial)));
 float2 slope=lerp(q*float2(1.16,.82)*(.29+.17*saturate(dot(q,q))),steep,.22+.78*hard);
 slope*=lerp(.74,1.17,variation.z)*_DropletNormalStrength;
 float3 cap=CBUnit(N+X*slope.x+Y*slope.y);
 float3 reflected=reflect(-eye,cap);
 float3 transmitted=refract(-eye,cap,.7502);
 UNITY_BRANCH if(_CBRainOptics.y>0&&a<.32)
  wet=CBThroughPaint(wet,chart,N,eye,transmitted,contour,a,_CBRainOptics.y);
 float fresnel=.0204+.9796*pow(1-saturate(dot(eye,cap)),5);
 float sky=smoothstep(-.19,.85,reflected.y);
 float skyView=smoothstep(-.68,.69,R.y+.31*N.y);
 float alignment=smoothstep(-.54,.88,dot(R,key));

 // Damp hair has a nearly transparent upper surface. Compress the
 // projected half vector to represent the angular extent of the sky.
 float2 center=float2(.56*h.x+.17*E.x,-.286+.29*h.y+.15*E.y);
 center+=float2(.49,.39)*(variation.yz-.5);
 float2 z=q-center;
 z.y+=z.x*(.46*h.x+.62*(variation.y-.5)-.85*z.x);
 float2 span=float2(.122+.146*variation.x,.071+.039*variation.z);
 float patch=CBCatchlight(z,span,a);
 float visibility=smoothstep(-.82,.55,nl);
 float window=saturate(.30*skyView+.48*alignment+.26*sunlit+.16*facing+.20*visibility);
 float open=smoothstep(.122,.81,window+.42*(variation.y-.5));
 // A finite sky opening in the lateral direction. Crossing its
 // penumbra changes the return even on a front-facing lock where
 // the broad elevation term is already saturated.
 float azimuth=abs(E.x+.68*L.x+.34*(variation.z-.5));
 float aperture=1-smoothstep(.17,.965,azimuth);
 float spark=patch*open*(.022+.978*aperture*aperture)*lerp(.31,1,smoothstep(.09,.88,variation.z))*(.18+.82*facing);
 // Narrow solar return independent of the broad overcast reflection.
 float sun=pow(saturate(dot(reflected,key)),lerp(188,42,saturate(3*a)))*sunlit*saturate(.079/a);

 // The contact line follows the same distorted boundary as the impact
 // and stays open at the uphill end. Transmission favours the low edge.
 float inner=smoothstep(-.53,.22,q.y);
 float lip=smoothstep(-.178-a,-.024+.35*a,contour)*inner;
 float low=smoothstep(-.50,.90,q.y+.22*dot(transmitted,Y)-.23*q.x*L.x);
 float focus=low*low*(1-lip)*(1-.55*smoothstep(.19,.80,abs(q.x)));
 float soft=(.31+.38*skyView+.31*sunlit)*(.61+.39*facing);
 float pale=smoothstep(.028,.48,dot(wet,float3(.213,.715,.072)));
 float3 base=wet*(1-lerp(.033,(.57-.37*pale),hair)*lip-lerp(.006,.041,hair)*(1-low));
 float3 scatter=float3(.54,.87,1)*focus*(.064+.029*sky+.12*fresnel)*soft*(.59+.41*smoothstep(.002,.035,wet.g));
 float3 glint=float3(.62,.91,1)*(2.28*spark+1.12*sun);
 float3 clearLight=scatter*lerp(.20,1,hair)+glint*lerp(.66,1,hair);
 // Keep the narrow sky return on coated materials too. On dark fibres
 // the lower meniscus needs a little more transmitted light to read.
 float darkFibre=hair*(1-smoothstep(.008,.125,dot(wet,float3(.213,.715,.072))));
 clearLight+=darkFibre*(.08*scatter+.052*glint);
 // Resolve the two light paths on every contact. Absorption damps
 // specular contrast, clarity preserves the pigment on skin and hair.
 float polish=saturate((1-traits.x)*(.25+.71*traits.y+.06*traits.z));
 float bodyWeight=lerp(polish,.045+.058*hair,clear);
 float response=lerp(.34,1,bodyWeight);
 float detail=1-smoothstep(.045,.23,a);
 float grain=(RainNoise(float3(q*5.6,stamp.seed*17))-.5)*detail*bodyWeight;
 float3 bounced=reflect(transmitted,N);
 float3 outward=refract(bounced,cap,1.333);
 float escapes=step(.25,dot(outward,outward));
 float3 backRay=lerp(N,outward,escapes);
 float roughness=lerp(.44,.105,polish);
 float3 dome=CBEnvironment(reflected,roughness,key);
 float3 back=CBEnvironment(backRay,max(.15,roughness),key)*escapes;
 float3 skylight=CBUnit(key*.55+float3(-.18,.79,.26));
 float solar=sun;
 float skySpot=pow(saturate(dot(reflected,skylight)),lerp(100,18,saturate(a*3)));
 float angular=smoothstep(-.21,.66,dot(R,key)+.22*R.y+.24*(variation.y-.5));
 float gate=(.25+.75*visibility)*(.36+.64*skyView)*(1-.76*saturate(shade));
 float direct=lerp(.18,1,angular);
 float3 flash=float3(.78,.94,1)*(solar*(1.02+1.8*direct)+skySpot*gate*direct*1.15*saturate(.135/a));
 float horizon=reflected.y+.12*dot(reflected,key)+grain*.28;
 float skyBand=smoothstep(-.09,.21,horizon);
 // Break up the boundary of reflected sky; keep the highlight attached
 // to a world direction instead of painting a cross through the lens.
 float windowEdge=reflected.x+.34*reflected.z+.28*grain-.32;
 float opening=1-smoothstep(.014,.102+1.18*a,abs(windowEdge));
 opening*=smoothstep(-.42,.58,reflected.y+.48*grain);
 float ground=1-smoothstep(.022,.22+a,abs(horizon+.23));
 ground*=smoothstep(.04,.86,-reflected.x+.26*grain);
 float3 rimLight=(float3(.71,.88,1)*opening*.29+float3(.84,.80,.49)*ground*.19)*(1-.52*lip);
 float3 returned=fresnel*(1.10+.86*facing)*dome+.17*back*(1-fresnel);
 float3 hue=lerp(float3(.44,.38,.16),float3(.27,.61,1),skyBand);
 float3 bounceTint=hue*(.012+.04*skyBand+.039*focus)*gate;
 float3 tint=wet*(.128+.33*roughness+.083*focus)*(1-.27*lip);
 float transmission=lerp(.87,.38,smoothstep(.08,.86,dot(R,key)+.19*R.y));
 tint=lerp(tint,wet,transmission*(.27+.16*grain));
 float3 curved=lerp(base,tint,bodyWeight*(.56+.44*polish));
 float3 light=lerp(clearLight,flash,response)+
              bodyWeight*(bounceTint+gate*(returned+rimLight*detail)*(.36+.64*direct));
 float nearWeight=1-smoothstep(.19,.63,a);
 return RainAddLight(lerp(base,curved,nearWeight),shine*lerp(clearLight,light,nearWeight));
}
#endif

float3 CBFilm(float3 paint,VOut i,float3 n,float3 v,CBMoisture m,float shadow,inout float opacity){
 float3 wpX=ddx(i.wp),wpY=ddy(i.wp);
 float2 uvX=ddx(i.uv.xy),uvY=ddy(i.uv.xy);
 // Legacy meshes without TEXCOORD4 use stable UVs (one metre per tile).
 #ifdef CB_ACTOR_RAIN
 float3 p=i.rainPin.xyz;
 float3 wx=ddx(i.rainLocal),wy=ddy(i.rainLocal);
 #else
 float3 p=i.rest.w>.5?i.rest.xyz:float3(i.uv.xy,0);
 #endif
 float3 dx=ddx(p),dy=ddy(p);
 float px=max(.000001,max(length(dx),length(dy)));
 #ifdef CB_RAIN_V2
 // Long, oblique triangles have a large major derivative even though
 // several pixels still span a bead across the short axis.
 float area=length(cross(dx,dy));
 px=max(.000001,max(.40*px,sqrt(area)));
 #endif
 float3 normal=normalize(i.normal);
 float3 crossWorld=cross(wpX,wpY);
 float3 inv=crossWorld/max(1e-30,dot(crossWorld,crossWorld));
 float3 dualX=cross(wpY,inv),dualY=cross(inv,wpX);
 float3 key=CBKey();
 #if defined(CB_ACTOR_RAIN) && (defined(CB_EF43) || defined(CB_RAIN_SHARED))
 if(CBHasSky() && TOD_SunDirection.y>0)key=CBUnit(TOD_SunDirection);
 #endif
 #if defined(CB_MATERIAL_RAIN) && defined(CB_STUDIO_SCENE) && defined(CB_EF25)
 // A droplet retains its rest-frame imprint, but its reflected source
 // follows the actual cone at this fragment (including a moving torch).
 float rainBeam=0;
 if(_CBSceneState.x>0 && _CBRigAxis.w<.5 && _CBSceneState.z>.5)
  key=E25Incident(key,i.wp,rainBeam);
 #endif
 float4 bead=m.finish.bead,film=m.finish.film;
 float3 waves=sin(p*float3(73,119,87)+p.yzx*41);
 float patchiness=dot(waves,float3(.38,.35,.27));
 float pools=smoothstep(.26,.8,patchiness+.23*sin(dot(p,float3(42,118,31))))*_SurfaceMix;
 float soak=saturate(m.film*(.94+.21*patchiness));
 float detail=1-smoothstep(.0017,.0052,px);
 CBWaterShape drop=(CBWaterShape)0;
 float2 impact=0;
 #ifdef CB_MATERIAL_RAIN
 float4 traits=m.finish.traits;
 float wakeStain=0;
 #endif
 UNITY_BRANCH if(detail>0 && _CBWater.x+_CBWater.y>0){
  float clock=(_CBPlanes.z>=0?_CBPlanes.z:_Time.y)*_CBWater.w;
  float size=_DropletSize*bead.y*max(.4,_CBWater.z);
  float density=_DropletDensity*bead.x*saturate(m.liquid*1.44)*(1+.35*pools);
  #ifdef CB_RAIN_V2
  // At low rain rates prefer fewer readable contacts over faint dust.
  // Keep all authored zeroes. Absorbent cloth admits only a sparse spray.
  float wetRate=saturate(m.liquid*1.56);
  float cotton=smoothstep(.56,.97,traits.x);
  density=_DropletDensity*bead.x*(1+.35*pools)*sqrt(wetRate)*(1.12+.96*cotton);
  #endif
  #ifdef CB_MATERIAL_RAIN
  float3 face=CBRainFace(i.rainNormal.xyz,dx,dy);
  float3 down=RainBindDown(face,m.gravity);
  float3 incidence=face;
  #else
  float3 face=CBUnit(cross(dx,dy));
  float3 down=dx*dot(dualX,m.gravity)+dy*dot(dualY,m.gravity);
  float3 incidence=normal;
  #endif
  UNITY_BRANCH if(_CBWater.x>0){
   #ifdef CB_MATERIAL_RAIN
   #ifdef CB_ACTOR_RAIN
   // Auto atlases can contain wool, coated trim and buckles in one draw.
   // Reject the absorbent pixels before walking the live contact list.
   float beads=1-smoothstep(.52,.84,traits.x);
   if(_CBRainOptics.x>0 && traits.y<=0)beads=0;
   UNITY_BRANCH if(beads>0)CBReadRain(drop,p,px,face,down,i.rainPin.w,traits.w,size,wakeStain);
   drop.coverage*=beads;
   drop.front*=beads;
   wakeStain*=beads;
   UNITY_BRANCH if(drop.coverage>0){
    float energy=CBLensEnergy(i.wp);
    drop.coverage*=energy;
    drop.front*=energy;
    wakeStain*=energy;
   }
   #elif defined(CB_RAIN_V2)
   // The primary population never depends on a successful sparse lookup.
   // A fixed subset of the baked contacts adds fine samples on thin parts.
   CBEmbeddedContacts(drop,p,i.rainNormal.w,px,size,density,down,face,traits.w,patchiness,clock);
   UNITY_BRANCH if(CBHasSurface(i.rainNormal.w)){
    CBSurfaceBeads(drop,p,i.rainNormal.w,px,size,density*.20,down,face,traits.w,patchiness,clock,false);
   }
   #else
   UNITY_BRANCH if(CBHasSurface(i.rainNormal.w)){
    CBSurfaceBeads(drop,p,i.rainNormal.w,px,size,density,down,face,traits.w,patchiness,clock,false);
   }else{
   CBPinned(drop,p,px,_SmallDroplets,.00285,size,density*(.69+.55*patchiness)*(1-.84*traits.w),down,face,traits.w);
   CBPinned(drop,p,px,_MediumDroplets,.0067,size,density*(.94+.47*patchiness),down,face,traits.w);
   CBPinned(drop,p,px,_LargeDroplets,.0147,size,density*(1.28+.83*traits.w),down,face,traits.w);
   }
   #endif
   #else
   CBDrop(drop,p,px,_SmallDroplets,.00285,size,density*(1.04+patchiness*.84));
   CBDrop(drop,p,px,_MediumDroplets,.0067,size,density*(1+.36*patchiness));
   CBDrop(drop,p,px,_LargeDroplets,.0147,size,density);
   #endif
   drop.coverage=saturate(drop.coverage*_CBWater.x);
   #ifdef CB_MATERIAL_RAIN
   drop.strongest=saturate(drop.strongest*_CBWater.x);
   #endif
   bool planarImpact=_CBRainCap.x>.5;
   #ifdef CB_ACTOR_RAIN
   planarImpact=false;
   #endif
   #ifdef CB_MATERIAL_RAIN
   planarImpact=planarImpact&&!CBHasSurface(i.rainNormal.w);
   #endif
   UNITY_BRANCH if(planarImpact){
    float3 weight=face*face;
    impact=CBImpactLayer(p,px,clock,normalize(key.xy+float2(.001,.001)),m.liquid,bead,weight,incidence.y)*_CBWater.x;
   }
  }
  float fall=1-smoothstep(.6,.98,abs(dot(incidence,m.gravity)));
  #ifdef CB_ACTOR_RAIN
  float stream=0;
  #else
  float stream=_StreakAmount*_CBWater.y*bead.w*fall*smoothstep(.06,.52,m.liquid);
  #endif
  UNITY_BRANCH if(stream>0 && dot(down,down)>1e-8){
   float3 path=p;
   #ifdef CB_MATERIAL_RAIN
   // Keep sliding and stationary populations separate. Adjacent clothing
   // layers must not inherit one continuous projected track.
   if(CBHasSurface(i.rainNormal.w))path+=.53*CBRand(round(i.rainNormal.w)*float3(1,.13,.79)).xyz;
   #endif
   CBStream(drop,path,CBUnit(down),face,px,clock*_FlowSpeed,stream,size);
   #ifdef CB_MATERIAL_RAIN
   // A hybrid table can still explicitly suppress long runoff.
   float lengthScale=lerp(1,_RunoffLength,saturate(_SurfaceMix));
   float rate=saturate(stream*lengthScale*2.08);
   UNITY_BRANCH if(rate>0){
    float3 origin=path+float3(.147,.111,.125);
    RainRun ribbon=RainRunoff(origin,down,face,px,clock*_FlowSpeed,rate,size);
    float flow=max(ribbon.head,ribbon.trail);
    if(ribbon.head>drop.strongest){
     drop.strongest=ribbon.head;
     drop.stamp=ribbon.leading;
    }
    CBAccumulate(drop,ribbon.slope,flow,lerp(.85,1.23,ribbon.head),ribbon.radius,saturate(length(ribbon.slope)*.7));
    drop.trail=max(drop.trail,ribbon.trail);
    wakeStain=ribbon.wake*detail;
   }
   #else
   UNITY_BRANCH if(_SurfaceMix*_RunoffLength>0){
    float rate=stream*_RunoffLength*saturate(1.5*_SurfaceMix);
    float wake=CBRivulet(drop,p,CBUnit(down),face,px,clock*_FlowSpeed,rate,size);
    wake=max(wake,CBRivulet(drop,p+float3(.38,.347,.52),CBUnit(down),face,px,clock*_FlowSpeed,rate*.8,size*.76));
    soak=saturate(soak*(1+.64*wake*_SurfaceMix));
   }
   #endif
  }
 }
 #ifdef CB_MATERIAL_RAIN
 UNITY_BRANCH if(traits.x>.01){
  #ifdef CB_RAIN_V2
  #ifdef CB_ACTOR_RAIN
  uint sheet=(uint)round(i.rainPin.w);
  #else
  uint sheet=(uint)round(i.rainNormal.w);
  #endif
  float3 origin=p+.53*CBRand(sheet*float3(1,.13,.79)).xyz;
  #ifdef CB_ACTOR_RAIN
  // Independent wicking sites for fibre-only materials. Keep both the
  // skirt and the narrow wet cores pinned even when the bead pool is empty.
  float field=RainNoise(origin*float3(172,88,172));
  // Expand contours around fixed fibre centres. Rescaling the coordinates
  // would translate every mark when the weather changes.
  float intensity=saturate(max(_RainAmount,_CBPlanes.w>=1?_CBPlanes.w-1:_Wet));
  float spread=smoothstep(.015,1,intensity);
  float threshold=lerp(.676,.385,spread);
  float sites=lerp(.59,.84,spread)*smoothstep(threshold,threshold+lerp(.254,.432,spread),field)
              *(1-smoothstep(.0018,.006,px));
  sites=max(sites,saturate(wakeStain*3));
  #else
  float sites=CBEmbeddedWick(origin,m.film);
  UNITY_BRANCH if(_CBSurfaceGrid.w>=2 && CBHasSurface(i.rainNormal.w) && px<.04)
   sites=max(sites,.62*CBSurfaceWick(p,sheet,m.film));
  #endif
  soak=RainWick(origin,i.uv.xy,px,m.film,traits.x,sites,wakeStain);
  #ifdef CB_ACTOR_RAIN
  soak=lerp(soak,.83*m.film,.51*smoothstep(.34,.90,traits.x));
  #endif
  #else
  UNITY_BRANCH if(_CBSurfaceGrid.w>=2 && CBHasSurface(i.rainNormal.w) && px<.04){
   uint sheet=(uint)round(i.rainNormal.w);
   float sites=CBSurfaceWick(p,sheet,m.film);
   float3 origin=p+.53*CBRand(sheet*float3(1,.13,.79)).xyz;
   soak=RainWick(origin,i.uv.xy,px,m.film,traits.x,sites,wakeStain);
  }else soak=RainStain(p,px,m.film,traits.x,wakeStain);
  #endif
 }
 #ifdef CB_RAIN_V2
 soak=saturate(soak+m.film*wakeStain*(1-smoothstep(.05,.45,traits.x)));
 #else
 soak=saturate(soak+m.film*wakeStain*(1-traits.x));
 #endif
 #ifdef CB_RAIN_V2
 #ifdef CB_ACTOR_RAIN
 // A clear skin zone admits the lens but no diffuse film or wake.
 float skinZone=smoothstep(.83,.99,traits.w)*(1-smoothstep(.2,.47,traits.y));
 float marks=(_CBRainOptics.x>0?_CBRainOptics.w:1)*(1-skinZone);
 soak=saturate(soak*marks);
 #endif
 float cover=drop.coverage*detail*smoothstep(.001,.115,m.liquid);
 #else
 float cover=drop.coverage*detail*saturate(4*m.liquid);
 #endif
 #else
 float cover=drop.coverage*detail*saturate(3*m.liquid);
 #endif
 #ifdef CB_MATERIAL_RAIN
 // The wet mark and its tail lie on the existing material normal.
 float3 N=n;
 #else
 float3 slope=dualX*dot(dx,drop.slope)+dualY*dot(dy,drop.slope);
 slope-=normal*dot(normal,slope);
 float3 cap=CBUnit(n+slope*_DropletNormalStrength);
 float3 N=CBUnit(lerp(n,cap,cover));
 #endif
 float rough=lerp(.74,clamp(_WetnessRoughness*film.w,.08,.86),sqrt(soak));
 rough=max(.11,rough-.12*pools*soak);
 #ifndef CB_MATERIAL_RAIN
 rough=lerp(rough,.155,cover);
 #endif
 float grazing;
 float3 reflected=CBLobe(N,v,key,rough,.02037,shadow,grazing);
 float3 rayOut=reflect(-v,N);
 float broad=dot(rayOut,CBUnit(float3(.39,.22,.9)));
 reflected+=_SurfaceMix*float3(.73,.87,1)*smoothstep(.72-.3*rough,1,broad)*.063*(1-shadow);
 float filmWeight=soak*film.z;
 #ifdef CB_RAIN_V2
 // Separate the dark, woven substrate from the reflection that travels
 // over it. Keep the reflection response on coated surfaces and hardware.
 float absorbent=smoothstep(.42,.96,traits.x);
 filmWeight*=1-.72*absorbent;
 #endif
 #ifdef CB_MATERIAL_RAIN
 float spec=filmWeight*(_RainSpec*4+grazing*_RainRim*4);
 float3 base=GammaToLinearSpace(saturate(paint));
 base*=(1-filmWeight*(.02037+.97963*grazing))*max(.25,1-2*_RainTint*soak*film.y);
 float3 wetColor=base+reflected*spec/max(.08,opacity);
 wetColor=RainFinishColor(base,wetColor,traits,m.liquid,soak,_RainTint,_RainSpec,
                          saturate(dot(n,CBUnit(v+key))),saturate(dot(n,v)),shadow);
 float mark=saturate(cover+detail*(impact.x+.15*impact.y));
 float shine=drop.shine*_DropletSpecular*bead.z;
 #ifdef CB_ACTOR_RAIN
 shine*=_CBRainOptics.x>0?_CBRainOptics.z:1;
 float3 result=wetColor;
 UNITY_BRANCH if(mark>.001){
  float3 f=CBRainFace(i.rainNormal.xyz,dx,dy);
  float3 d=RainBindDown(f,m.gravity);
  float3 X=CBAdvectAxis(cross(f,d),dx,dy,wx,wy,f);
  float3 Y=CBAdvectAxis(d,dx,dy,wx,wy,f);
  CBLensChart chart;
  chart.uv=i.uv.xy;chart.du=uvX;chart.dv=uvY;
  chart.wx=wx;chart.wy=wy;chart.radius=drop.lensRadius;
  result=lerp(wetColor,CBThinLens(wetColor,CBUnit(lerp(normal,n,.3)),v,key,X,Y,shadow,shine,traits,drop.stamp,drop.contour,chart),mark);
 }
 #else
 float3 result=RainFlat(wetColor,reflected,mark,drop.trail,traits.w,shine);
 UNITY_BRANCH if(mark>.001){
  float3 side=CBUnit(cross(n,m.gravity));
  // Keep the glint footprint tied to the print. Lighting still changes
  // its brightness, but a moving normal cannot drag it across the surface.
  float keyX=CBHasSurface(i.rainNormal.w)?(drop.stamp.seed-.5)*.63:dot(side,key+v*.52);
  #ifdef CB_RAIN_V2
  float movingKey=clamp(.40*keyX+.58*dot(side,key+.52*v),-1,1);
  keyX=lerp(movingKey,keyX,absorbent);
  #endif
  float illumination=lerp(.28,1,smoothstep(-.15,.64,dot(n,key)))*(1-.72*shadow)*(.11+.89*smoothstep(.58,.93,dot(n,v)));
  #ifdef CB_RAIN_V2
  // The broad overcast sky is reflected even opposite the key. This
  // goes through scene extinction together with the underlying paint.
  float skyView=smoothstep(.04,.86,abs(dot(normal,v)));
  float diffuse=(.36+.20*saturate(normal.y))*(.50+.50*skyView)*(1-.42*shadow);
  illumination=max(illumination,diffuse);
  #endif
  float clearWeight=smoothstep(.4,.74,traits.w);
  float hard=saturate((1-traits.x)*1.22);
  float textile=smoothstep(.19,.79,traits.y)*smoothstep(.19,.77,traits.x);
  #ifdef CB_RAIN_V2
  // Cotton can hold a shallow fresh drop above an absorbed stain.
  textile=max(textile,.82*smoothstep(.68,.99,traits.x));
  #endif
  UNITY_BRANCH if(clearWeight>0 && drop.strongest>0){
   float3 printColor=RainClearPrint(wetColor,drop.stamp,traits.w,keyX,illumination,shine);
   result=lerp(result,printColor,min(mark,drop.strongest)*clearWeight);
  }
  UNITY_BRANCH if(clearWeight<1 && hard>0 && textile<1){
   float3 printColor=RainBrokenPrint(wetColor,reflected,p,px,drop.stamp,keyX,illumination,shine,drop.trail,hard);
   result=lerp(result,printColor,mark*hard*(1-clearWeight)*(1-textile));
  }
  UNITY_BRANCH if(textile>0){
   float3 ink=RainTextilePrint(wetColor,drop.stamp,drop.trail,keyX,illumination,shine);
   result=lerp(result,ink,mark*textile);
  }
 }
 #endif
 #ifdef CB_RAIN_V2
 result=RainAddLight(result,float3(.11,.15,.18)*drop.front*shine*detail*saturate(4*m.liquid)*(1-shadow));
 #endif
 float3 lit=LinearToGammaSpace(result);
 #else
 float spec=lerp(filmWeight*(_RainSpec*4+grazing*_RainRim*4),drop.shine*_DropletSpecular*bead.z,cover);
 float3 base=GammaToLinearSpace(saturate(paint));
 UNITY_BRANCH if(cover>.001){
  // Snell refraction through the cap into the original painted texture.
  // Convert the displacement to UV space via the surface Jacobian.
  float3 ray=refract(-v,cap,.7502);
  float3 shift=(ray-normal*dot(normal,ray))*drop.height;
  float2 offset=uvX*dot(dualX,shift)+uvY*dot(dualY,shift);
  offset*=min(1,.003/max(1e-6,length(offset)));
  float3 through=tex2Dgrad(_MainTex,i.uv.xy+offset,uvX,uvY).rgb;
  float3 here=tex2Dgrad(_MainTex,i.uv.xy,uvX,uvY).rgb;
  base*=lerp(1,clamp((through+.04)/(here+.04),.42,1.75),.74*cover);
  float3 bent=cap-n;
  float opposite=saturate(-dot(bent,CBUnit(key-n*dot(n,key))));
  base+=float3(.74,.87,1)*opposite*drop.edge*cover*.18*(1-shadow)*spec;
  // Finite studio lights reflected on the curved air-water interface.
  // A wide, dimmer strip and a compact key leave a clear dark centre.
  float3 R=reflect(-v,cap);
  float3 area=CBUnit(key+float3(-.64,.58,0));
  float spot=saturate(dot(R,area));
  float strip=saturate(dot(R,CBUnit(float3(.82,.72,.16))));
  float blur=saturate(px/max(.0001,drop.height));
  float glint=pow(spot,lerp(46,9,blur))*(1-.76*blur);
  glint+=pow(strip,22)*.27;
  reflected+=float3(.9,.96,1)*glint*cover*(1-shadow)*lerp(.84,.37,_SurfaceMix);
  reflected+=float3(.74,.85,1)*drop.trail*cover*(.012+.075*abs(dot(bent,key)));
 }
 float strength=lerp(filmWeight,1,cover);
 float transmission=1-strength*(.02037+.97963*grazing);
 base*=transmission*(1-.23*drop.edge*cover)*max(.25,1-2*_RainTint*soak*film.y);
 base*=1-_SurfaceMix*cover*(.24+.22*drop.trail)*(1-saturate(dot(cap-n,key)));
 if(_RainMaterial==6)opacity=lerp(opacity,1,saturate(cover*(.24+.76*grazing)));
 float3 water=reflected*spec*(1+.52*drop.edge*cover);
 float3 result=LinearToGammaSpace(base+water/max(.08,opacity));
 float3 lit=result*(1-impact.x*detail)+float3(.88,.95,1)*impact.y*detail;
 #endif
 return soak+cover+impact.x+impact.y<.00001?paint:lit;
}
