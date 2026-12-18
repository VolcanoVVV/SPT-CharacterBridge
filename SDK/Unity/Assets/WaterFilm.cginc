// Coordinates in bind-pose metres. Keep the original contact and impact inputs.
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

struct CBFinish {
 float4 bead; // adhesion, radius multiplier, highlight, runoff
 float4 film; // saturation, absorption, gloss, roughness multiplier
};
CBFinish CBMaterial(float2 uv,float weave,float profile){
 float3 k=0;
 UNITY_BRANCH if(profile<.5)
  k=lerp(_CBKind.rgb,tex2D(_CBZones,uv).rgb,_CBKind.a);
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
}
float3 CBUnit(float3 v){return v*rsqrt(max(dot(v,v),1e-30));}
float4 CBRand(float3 cell){
 float4 p=frac(cell.xyzx*float4(.1031,.1030,.0973,.1099));
 p+=dot(p,p.wzxy+33.33);
 return frac((p.xxyz+p.yzzw)*p.zywx);
}
struct CBWaterShape {
 float3 slope;
 float coverage,shine,height,edge,trail;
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
// Pull gravity back through the skin deformation, keeping the random
// origins in the bind pose. Only this sparse population advances in time.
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
 float phase=frac(t*(.105+.097*h.y)+h.x);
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
struct CBMoisture {
 float liquid,film;
 float3 gravity;
 CBFinish finish;
};
CBMoisture CBMoisten(VOut i,float weave,CBRegion region){
 CBMoisture m=(CBMoisture)0;
 float contact=CBContact(i);
 float rain=max(_Wet,_RainAmount);
 UNITY_BRANCH if(i.uv.z==0 && max(rain,contact)*_WetResponse>0){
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
  }
  m.gravity=dot(_FlowDirection.xyz,_FlowDirection.xyz)<1e-6?float3(0,-1,0):normalize(_FlowDirection.xyz);
  float2 map=tex2D(_RainExposureMap,uv).rg;
  map*=lerp(1,float2(.69+.31*region.sky,region.ao),region.mix);
  // The baked field is directional. Blend it out for horizontal/reverse rain.
  map*=1-saturate(i.shelter.xy)*float2(.48,.36)*saturate(-m.gravity.y);
  float up=-dot(normalize(i.normal),m.gravity);
  float facing=lerp(.12,.74,smoothstep(-.94,-.04,up))+.26*smoothstep(0,.94,up);
  float exposed=_SurfaceExposure*map.r*lerp(.32,1,map.g)*facing;
  float mask=tex2D(_WetZone,uv).r*_WetResponse;
  m.liquid=saturate(max(contact,rain*exposed)*mask);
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
float3 CBFilm(float3 paint,VOut i,float3 n,float3 v,CBMoisture m,float shadow,inout float opacity){
 float3 wpX=ddx(i.wp),wpY=ddy(i.wp);
 float2 uvX=ddx(i.uv.xy),uvY=ddy(i.uv.xy);
 // Legacy meshes without TEXCOORD4 use stable UVs (one metre per tile).
 float3 p=i.rest.w>.5?i.rest.xyz:float3(i.uv.xy,0);
 float3 dx=ddx(p),dy=ddy(p);
 float px=max(.000001,max(length(dx),length(dy)));
 float3 normal=normalize(i.normal);
 float3 crossWorld=cross(wpX,wpY);
 float3 inv=crossWorld/max(1e-30,dot(crossWorld,crossWorld));
 float3 dualX=cross(wpY,inv),dualY=cross(inv,wpX);
 float3 key=CBKey();
 float4 bead=m.finish.bead,film=m.finish.film;
 float3 waves=sin(p*float3(73,119,87)+p.yzx*41);
 float patchiness=dot(waves,float3(.38,.35,.27));
 float pools=smoothstep(.26,.8,patchiness+.23*sin(dot(p,float3(42,118,31))))*_SurfaceMix;
 float soak=saturate(m.film*(.94+.21*patchiness));
 float detail=1-smoothstep(.0017,.0052,px);
 CBWaterShape drop=(CBWaterShape)0;
 float2 impact=0;
 UNITY_BRANCH if(detail>0 && _CBWater.x+_CBWater.y>0){
  float clock=(_CBPlanes.z>=0?_CBPlanes.z:_Time.y)*_CBWater.w;
  float size=_DropletSize*bead.y*max(.4,_CBWater.z);
  float density=_DropletDensity*bead.x*saturate(m.liquid*1.44)*(1+.35*pools);
  float3 face=CBUnit(cross(dx,dy));
  UNITY_BRANCH if(_CBWater.x>0){
   CBDrop(drop,p,px,_SmallDroplets,.00285,size,density*(1.04+patchiness*.84));
   CBDrop(drop,p,px,_MediumDroplets,.0067,size,density*(1+.36*patchiness));
   CBDrop(drop,p,px,_LargeDroplets,.0147,size,density);
   drop.coverage=saturate(drop.coverage*_CBWater.x);
   UNITY_BRANCH if(_CBRainCap.x>.5){
    float3 weight=face*face;
    impact=CBImpactLayer(p,px,clock,normalize(key.xy+float2(.001,.001)),m.liquid,bead,weight,normal.y)*_CBWater.x;
   }
  }
  float3 down=dx*dot(dualX,m.gravity)+dy*dot(dualY,m.gravity);
  float fall=1-smoothstep(.6,.98,abs(dot(normal,m.gravity)));
  float stream=_StreakAmount*_CBWater.y*bead.w*fall*smoothstep(.06,.52,m.liquid);
  UNITY_BRANCH if(stream>0 && dot(down,down)>1e-8){
   CBStream(drop,p,CBUnit(down),face,px,clock*_FlowSpeed,stream,size);
   UNITY_BRANCH if(_SurfaceMix*_RunoffLength>0){
    float rate=stream*_RunoffLength*saturate(1.5*_SurfaceMix);
    float wake=CBRivulet(drop,p,CBUnit(down),face,px,clock*_FlowSpeed,rate,size);
    wake=max(wake,CBRivulet(drop,p+float3(.38,.347,.52),CBUnit(down),face,px,clock*_FlowSpeed,rate*.8,size*.76));
    soak=saturate(soak*(1+.64*wake*_SurfaceMix));
   }
  }
 }
 float cover=drop.coverage*detail*saturate(3*m.liquid);
 float3 slope=dualX*dot(dx,drop.slope)+dualY*dot(dy,drop.slope);
 slope-=normal*dot(normal,slope);
 float3 cap=CBUnit(n+slope*_DropletNormalStrength);
 float3 N=CBUnit(lerp(n,cap,cover));
 float rough=lerp(.74,clamp(_WetnessRoughness*film.w,.08,.86),sqrt(soak));
 rough=max(.11,rough-.12*pools*soak);
 rough=lerp(rough,.155,cover);
 float grazing;
 float3 reflected=CBLobe(N,v,key,rough,.02037,shadow,grazing);
 float3 rayOut=reflect(-v,N);
 float broad=dot(rayOut,CBUnit(float3(.39,.22,.9)));
 reflected+=_SurfaceMix*float3(.73,.87,1)*smoothstep(.72-.3*rough,1,broad)*.063*(1-shadow);
 float filmWeight=soak*film.z;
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
 return soak+cover+impact.x+impact.y<.00001?paint:lit;
}
