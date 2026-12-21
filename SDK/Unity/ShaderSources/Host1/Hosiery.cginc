// Surface-space compositing. No shell, depth bias, glass blending or discard.
// Uniform layout mirrors HosieryPreset.Apply. All lengths are bind-pose metres.
float _HMode;
float4 _HStyle,_HDye,_HCover,_HFinish,_HFiber,_HKnit,_HDetail,_HTrim;
float4 _HPrint,_HTiles,_HPrintUV,_HRain,_HWater,_HLeg,_HThigh,_HLevels,_HUnder,_HMaskUV;
UNITY_DECLARE_TEX2D(_HLace);
UNITY_DECLARE_TEX2D_NOSAMPLER(_HPattern);
UNITY_DECLARE_TEX2D_NOSAMPLER(_HFoot);
UNITY_DECLARE_TEX2D_NOSAMPLER(_HTop);
#define H_TAU 6.28318531

float HLine(float x,float radius,float aa){
 return 1-smoothstep(radius-aa,radius+aa,abs(x));
}
float HPeriod(float x){return abs(frac(x+.5)-.5);}
float HFade(float footprint){return 1-smoothstep(.20,.55,footprint);}
float HFlower(float2 p){
 float2 q=frac(p)-.5;
 float a=atan2(q.y,q.x+1e-7);
 return length(q)-(.265+.093*cos(6*a));
}
struct HFrame {
 float2 uv;
 float y,back,around,px;
};
HFrame HCoords(VOut i){
 HFrame f;
 float3 p=i.rest.w>.5?i.rest.xyz:float3(i.uv.xy,0);
 float2 lower=lerp(_HLeg.xy,_HLeg.zw,saturate((p.y-_HLevels.x)/(_HLevels.y-_HLevels.x)));
 float2 center=lerp(lower,_HThigh.xy,saturate((p.y-_HLevels.y)/(_HLevels.z-_HLevels.y)));
 float2 q=float2(abs(p.x),p.z)-center;
 f.around=atan2(q.x,q.y+1e-7)/H_TAU;
 f.back=(.5-abs(f.around))*_HThigh.z;
 f.y=p.y;
 f.px=max(1e-6,max(length(ddx(p)),length(ddy(p))));
 f.uv=_HThigh.w>.5 && i.rest.w>.5?float2(f.around*_HThigh.z,p.y):i.uv.xy;
 return f;
}
// Cut, reinforced panels and trim. Explicit atlas masks override procedural panels.
float3 HTailor(VOut i,HFrame f){
 float cut=_HStyle.z;
 float a=max(.00045,f.px*.65);
 float ankle=_HLevels.x,knee=_HLevels.y,thigh=_HLevels.z;
 float limit=thigh+1;
 if(cut==1)limit=thigh-.024;
 if(cut==2)limit=thigh-.07;
 if(cut==3)limit=thigh-.041;
 if(cut==4)limit=knee-.04;
 if(cut==5)limit=knee+.086;
 if(cut==12)limit=thigh-.09;
 float y=f.y;
 float panel=1-smoothstep(limit-a,limit+a,y);
 float band=smoothstep(limit-_HDetail.z-a,limit-_HDetail.z+a,y)*panel;
 float toe=smoothstep(.086,.095,i.rest.z-_HLeg.y)*(1-smoothstep(.06,.11,y));
 float heel=HLine(f.back,.022,a)*(1-smoothstep(ankle+.044,ankle+.049,y));
 float2 st=i.uv.xy*_HMaskUV.xy+_HMaskUV.zw;
 if(_HTiles.z>.5){
  float2 zones=UNITY_SAMPLE_TEX2D_SAMPLER(_HFoot,_HLace,st).rg;
  heel=zones.r;toe=zones.g;
 }
 if(_HTiles.w>.5)band=UNITY_SAMPLE_TEX2D_SAMPLER(_HTop,_HLace,st).r;
 if(cut==6 || cut==7)panel=smoothstep(ankle-a,ankle+a,y);
 if(cut==7)panel=max(panel,HLine(i.rest.z-_HLeg.y-.058,.022,a));
 if(cut==8 && _HDetail.w>.5)panel*=1-HLine(i.rest.z-_HLeg.y-.063,.028,a)*(1-smoothstep(.025,.039,y));
 if(cut==9)panel*=1-toe;
 if(cut==10)band=max(band,smoothstep(thigh,thigh+.01,y));
 if(cut==12)panel=max(panel,max(HLine(abs(f.around)-.14,.022,a/_HThigh.z),smoothstep(thigh+.10,thigh+.11,y)));
 float seam=(_HTrim.x>0 && cut!=11)?HLine(f.back,.5*_HTrim.x,a):0;
 float trim=max(seam,max(heel*_HTrim.y,toe*_HTrim.z));
 float elastic=cut==3?.9+.1*cos(720*y)*HFade(f.px*115):.73;
 return float3(panel,max(trim,band*elastic),band);
}

// x = yarn area, y = relief, z = knots retaining moisture, w = colourwork.
float4 HWeave(HFrame f){
 float stitch=_HStyle.y;
 float rate=_HKnit.x;
 bool net=stitch>=1 && stitch<=3;
 if(net)rate*=(stitch==1?1.65:stitch==3?.48:1)/_HKnit.z;
 if(stitch==6)rate=_HDetail.x;
 float2 p=f.uv*rate;
 // Complete repeats close the tube at the rear seam.
 if(_HThigh.w>.5)p.x=f.around*max(1,round(rate*_HThigh.z));
 float footprint=max(f.px*rate,max(length(ddx(p)),length(ddy(p))));
 float aa=clamp(.6*footprint,.008,.35);
 float fade=HFade(footprint);
 float4 w=float4(1,0,.35,0);
 UNITY_BRANCH if(net){
  float2 g=p.x+float2(1,-1)*p.y*.68;
  float2 d=abs(frac(g+.5)-.5);
  float width=_HKnit.w*.5;
  float2 yarn=1-smoothstep(width-aa,width+aa,d);
  float2 tube=sqrt(saturate(1-d*d/(width*width)));
  float mean=1-(1-_HKnit.w)*(1-_HKnit.w);
  w.x=lerp(mean,1-(1-yarn.x)*(1-yarn.y),fade);
  w.y=fade*(max(tube.x,tube.y)+.32*min(tube.x,tube.y));
  w.z=lerp(.21,yarn.x*yarn.y,fade);
 }else if(stitch==4){
  float2 q=frac(p)-.5;
  float petals=HFlower(p);
  float flower=HLine(petals,.042,aa);
  float crown=sqrt(saturate(1-petals*petals/.001764));
  float ring=HLine(length(q)-.097,.032,aa);
  float vine=HLine(HPeriod(p.x+.079*sin(H_TAU*p.y)),.026,aa);
  float2 lattice=abs(frac(5*(p.x+float2(1,-1)*p.y)+.5)-.5);
  float mesh=HLine(min(lattice.x,lattice.y),.044,5*aa)*HFade(5*footprint);
  float leaf=HLine(length((abs(q)-float2(.36,.36))*float2(1,1.7))-.085,.024,aa);
  float lace=UNITY_SAMPLE_TEX2D(_HLace,p).r;
  w.x=lace*lerp(.43,saturate(flower+ring+vine+leaf+.56*mesh),fade);
  w.y=fade*lace*(.95*crown+.62*leaf+ring+.53*vine+.22*mesh);
  w.z=saturate(w.y);
 }else if(stitch==5){
  float2 q=frac(p)-.5;
  float hole=HLine(length(q*float2(1.8,1)),.28,aa);
  w.x=lerp(.86,1-hole,fade);
  w.y=fade*HLine(length(q*float2(1.8,1))-.31,.075,aa);
 }else if(stitch==6){
  w.y=fade*(.62*cos(H_TAU*p.x)+.14*cos(2*H_TAU*p.x)*HFade(2*footprint));
  w.x=.91+.09*w.y;w.z=.5-.47*w.y;
 }else if(stitch==7){
  float phase=sin(H_TAU*p.y);
  float2 strand=cos(H_TAU*(p.x+float2(.21,-.21)*phase));
  w.y=fade*max(strand.x+.32*cos(H_TAU*p.y),strand.y-.32*cos(H_TAU*p.y));
  w.x=.92+.08*saturate(w.y);
 }else if(stitch==8){
  float2 q=abs(frac(p)-.5);
  w.w=fade*HLine(q.x+q.y-.35,.11,aa);
  w.y=w.w+.18*fade*cos(H_TAU*p.x);w.x=.9+.1*w.w;
 }else{
  fade=1-smoothstep(.08,.26,footprint);
  float loop=cos(H_TAU*(p.y+.23*cos(H_TAU*p.x)));
  w.y=fade*(.44*loop+.35*cos(H_TAU*p.x));
  w.x=.96+.04*w.y;
 }
 return w;
}
float HPattern(float2 uv,float px){
 float kind=_HTrim.w;
 float2 p=uv*_HTiles.x*_HPrintUV.xy+_HPrintUV.zw;
 float footprint=px*_HTiles.x*max(abs(_HPrintUV.x),abs(_HPrintUV.y));
 float aa=max(.003,.55*footprint);
 float mask=0;
 if(kind==1)mask=HLine(length(frac(p)-.5),.21,aa);
 if(kind==2)mask=HLine(HPeriod(p.y),.18,aa);
 if(kind==3)mask=HLine(HFlower(p),.06,aa);
 if(kind==4)mask=HLine(HPeriod(p.x+abs(frac(p.y)-.5)),.1,aa);
 if(kind==5)mask=_HTiles.y;
 if(kind==6)mask=saturate(p.y);
 if(kind>=1 && kind<=4)mask*=HFade(footprint);
 if(_HTiles.y>.5)mask*=UNITY_SAMPLE_TEX2D_SAMPLER(_HPattern,_HLace,p).r;
 return mask;
}

// Dedicated sub-millimetre beads. Contact, shelter, exposure and gravity come
// from WaterFilm. Only the sparse second population can travel down the yarn.
float2 HBeads(VOut i,HFrame f,CBMoisture water,float wet,float knot,float3 h,float3 n){
 #ifdef CB_ACTOR_RAIN
 return 0; // Single population, lit in CBFilm.
 #endif
 float2 result=0;
 UNITY_BRANCH if(wet>0 && _HRain.z>0 && f.px<.0018 && _CBWater.x>0){
  float3 p=i.rest.w>.5?i.rest.xyz:float3(i.uv.xy,0);
  #ifdef CB_MATERIAL_RAIN
  float3 face=CBRainFace(i.rainNormal.xyz,ddx(p),ddy(p));
  float3 down=RainBindDown(face,water.gravity);
  float fall=saturate(1-abs(dot(face,water.gravity)));
  #else
  float3 a=ddx(i.wp),b=ddy(i.wp);
  float3 c=cross(a,b);
  c/=max(1e-24,dot(c,c));
  float3 dx=cross(b,c),dy=cross(c,a);
  float3 u=ddx(p),v=ddy(p);
  float3 down=u*dot(dx,water.gravity)+v*dot(dy,water.gravity);
  float fall=saturate(1-abs(dot(n,water.gravity)));
  #endif
  float density=saturate(wet*2)*_HRain.z*(.48+.84*knot);
  CBWaterShape bead=(CBWaterShape)0;
  #ifdef CB_MATERIAL_RAIN
   #ifdef CB_RAIN_V2
   float beadTime=(_CBPlanes.z>=0?_CBPlanes.z:_Time.y)*_CBWater.w;
   #else
   float beadTime=0;
   #endif
   if(CBHasSurface(i.rainNormal.w))
    CBSurfaceBeads(bead,p,i.rainNormal.w,f.px,_HRain.w,density,down,face,0,0,beadTime,true);
  else
  #endif
   CBDrop(bead,p,f.px,float4(.77,1,1,13),.00235,_HRain.w,density);
  float t=(_CBPlanes.z>=0?_CBPlanes.z:_Time.y)*_CBWater.w*_HWater.y;

  #ifdef CB_RAIN_V2
  float phase=frac(RainDriftPhase(t,.24,RainSeed(float3(round(i.rainNormal.w),17,53))));
  #else
  float phase=frac(.24*t);
  #endif
  float life=smoothstep(0,.1,phase)*(1-smoothstep(.87,1,phase));
  float3 move=CBUnit(down)*.022*phase;
  #ifdef CB_MATERIAL_RAIN
  if(CBHasSurface(i.rainNormal.w))
   p+=.19*CBRand(round(i.rainNormal.w)*float3(.51,.21,1)).xyz;
  #endif
  CBDrop(bead,p-move,f.px,float4(.94,1,1,47),.0047,_HRain.w,density*.28*fall*life*_CBWater.y);
  #ifdef CB_MATERIAL_RAIN
  result.x=saturate(bead.coverage*_CBWater.x)*.52;
  result.y=result.x*.08*saturate(dot(n,h));
  #else
  float3 slope=dx*dot(u,bead.slope)+dy*dot(v,bead.slope);
  float3 cap=CBUnit(n+slope*.74);
  result.x=saturate(bead.coverage*_CBWater.x);
  result.y=result.x*(pow(saturate(dot(cap,h)),48)+.24*bead.edge);
  #endif
 }
 return result;
}

half3 CBHosiery(half3 paint,VOut i,float3 normal,float3 view,float tone,float shadow,float mask,inout CBMoisture water){
 HFrame f=HCoords(i);
 float3 cut=HTailor(i,f);
 float region=saturate(mask)*cut.x;
 // Compute the knit height before the mask branch so quad derivatives at
 // garment edges cannot include a divergent neighbour's height.
 float4 yarn=HWeave(f);
 float relief=yarn.y*_HKnit.y;
 float2 dh=float2(ddx(relief),ddy(relief))/max(.08,f.px*_HKnit.x);
 float strain=CBSilkStretch(i)*_HCover.w;
 float2 dx=ddx(f.uv),dy=ddy(f.uv);
 float3 wx=ddx(i.wp),wy=ddy(i.wp);
 float3 n=CBUnit(i.normal);
 float3 t=CBUnit((wx*dy.y-wy*dx.y)*sign(dx.x*dy.y-dy.x*dx.y));
 // The derivative frame is flat per triangle. Reproject onto the smooth
 // tangent plane before evaluating the anisotropic lobe.
 if(dot(t,t)<.1 || _HThigh.w<.5)t=CBUnit(i.t);
 t=CBUnit(t-n*dot(t,n));
 float3 b=CBUnit(cross(n,t));
 float3 geom=cross(wx,wy);
 float3 dual=geom/max(1e-24,dot(geom,geom));
 float3 ridge=f.px*(cross(wy,dual)*dh.x+cross(dual,wx)*dh.y);
 ridge*=(_HStyle.y==0?.16:.66)/max(1,length(ridge)*.4);

 float finish=_HStyle.x,blend=_HStyle.w;
 float fuzzy=(_HMode>=7 || blend>=4)?1:0;
 float nap=blend==4?1:blend==5?.52:blend==6?.72:blend==7?1.24:fuzzy*.86;
 float micro=(finish==5?1.52:1)*lerp(1.1,.86,saturate((_HMode-1)/7));
 float sn,cs;sincos(_HFiber.z,sn,cs);
 float2 uv=float2(cs*f.uv.x+sn*f.uv.y,cs*f.uv.y-sn*f.uv.x);
 float rate=_HFiber.x*micro*(1-.32*fuzzy);
 float2 thread=uv*rate*float2(1,.67);
 float2 resolved=1-smoothstep(.12,.35,fwidth(thread));
 float printMask=max(yarn.w,HPattern(f.uv,f.px))*_HPrint.a;
 half3 result=paint;
 UNITY_BRANCH if(mask>0){
 float2 filaments=cos(H_TAU*thread)*resolved;
 float noise=(CBHash(floor(thread*1.7)).z-.5)*HFade(rate*f.px*1.7);
 float weave=dot(filaments,float2(.64,.36))+noise*(.48+nap);
 float3 along=t*cs+b*sn;
 float3 across=b*cs-t*sn;
 float3 tuft=along*filaments.x+across*(filaments.y+noise*nap);
 float3 N=CBUnit(lerp(n,normal,.12)-ridge*.088+tuft*_HFiber.w*.115);
 float3 key=CBKey();
 float3 h=CBUnit(key+view);
 float nv=saturate(abs(dot(n,view)));
 #ifdef CB_RAIN_OFF
 float wet=0;
 #else
 float wet=saturate(max(_HRain.x,water.liquid)*_HRain.y);
 #endif
 float2 drops=HBeads(i,f,water,wet,yarn.z,h,N);
 float trim=cut.y;
 float3 dye=lerp(_HDye.rgb,_HPrint.rgb,printMask)*(1-.26*trim);
 float density=_HCover.z*_HFiber.y;
 if(blend==1 || blend==2)density*=1+(blend==1?.45:.7)*(1-smoothstep(_HLevels.x,_HLevels.z,f.y));
 if(blend==3)density*=1+.36*HLine(abs(f.around)-.25,.05,.006);
 // Optical path length across a bundle of dyed filaments. The open area
 // is separate from transmission through a covered strand.
 bool open=_HStyle.y>=1 && _HStyle.y<=5;
 float depth=_HCover.x*.035*density*(.78+.115*_HMode)*(1-.34*strain);
 depth*=1+.105*weave+.075*relief+.14*wet;
 depth*=rsqrt(.19+.81*nv*nv);
 float transmit=_HMode>=5?0:_HCover.y*exp2(-1.443*depth);
 float area=open?yarn.x:(_HMode>=5?1:yarn.x);
 area=lerp(area,1,trim);
 float coverage=area*_HDye.a*(1-transmit*(1-trim)*(1-.54*printMask));
 float softness=_HFinish.x;
 float width=max(.042,_HDetail.y*(.8+.6*softness)*(1-.28*wet)*(.96+.016*_HMode));
 float aniso=finish==2?.88:finish==3?.65:finish==6?.76:.16;
 float3 delta=h-N*dot(h,N);
 float2 slope=float2(dot(delta,along),dot(delta,across))*exp2(float2(aniso,-aniso))/width;
 float lobe=exp2(-dot(slope,slope)*(1.1+_HFinish.y*1.5))*saturate(dot(N,h)*4);
 float fuzz=pow(1-nv,1.4+softness)*(1+.48*nap)+.24*saturate(dot(N,key));
 float sparkle=smoothstep(.31,.495,noise)*(.27+.73*lobe);
 float spec=lobe*_HFinish.z*(1+.19*weave);
 if(finish==0)spec*=.36;
 if(finish==3)spec+=lobe*lobe*.38*_HFinish.z;
 if(finish==4)spec+=.37*pow(saturate(dot(N,h)),85)*_HFinish.z+.1*fuzz;
 if(finish==5)spec*=.64+.17*weave;
 if(finish==6 || finish==7)spec+=sparkle*(finish==7?.91:.53)*_HFinish.z;
 float3 tint=finish==6?lerp(dye,1,.39):float3(.94,.94,1);
 float3 shade=(1-shadow*float3(.94,1,.90));
 float light=tone*(.94+.085*dot(N,key));
 float textureGain=1+weave*(.105+.12*nap)+relief*.29-.12*dot(ridge,key);
 float3 cloth=dye*light*clamp(textureGain,.48,1.7);
 float3 skin=_HUnder.rgb*tone;
 #ifdef CB_H_PORTRAIT
  cloth=CBStyle(cloth,normal,view,i.uv.xy);
  if(_HUnder.a>0)skin=CBStyle(skin,normal,view,i.uv.xy);
 #endif
 float patch=.86+.14*sin(117*f.y+sin(91*f.uv.x));
 cloth*=1-wet*patch*(.21+.14*nap)-.17*drops.x;
 float3 gloss=tint*spec+_HFinish.w*fuzz*(.66+.34*weave);
 gloss+=_HWater.x*(wet*lobe*patch*.56+drops.y);
 cloth+=min(.81,gloss)*(1-.32*softness)*saturate(tone*1.2);
 // Restore the optional underpaint also above the cuff and in openwork.
 float3 base=_HUnder.a>0?skin*shade:paint;
 water.liquid*=1-region;
 water.film*=1-region;
 float alpha=coverage*cut.x;
 float3 dressed=alpha>=1?cloth*shade:lerp(base,cloth*shade,alpha);
 result=lerp(paint,dressed,saturate(mask));
 }
 return result;
}
