// Endfield 4.0. Linear data textures, paint-space integration. No new scene query.
#ifndef CB_EF40_INCLUDED
#define CB_EF40_INCLUDED
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF40RD);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF40RS);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF40Detail);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF40LUT);
#ifdef CB_EF40_SHELL
 UNITY_DECLARE_TEX2D(_EF40Fur);
#else
 UNITY_DECLARE_TEX2D_NOSAMPLER(_EF40Fur);
#endif
float4 E40Ramp(float cosine){
 float u=(.5+255*saturate(.5+.5*cosine))/256;
 return UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF40RD,_EF25Chart,float2(u,.5),0);
}
float3 E40Spec(float2 coord){
 return UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF40RS,_EF25Chart,(.5+255*saturate(coord))/256,0).rgb;
}
// Scene key confidence. The existing Bridge provides local light and sky,
// no extra EFT world depth texture. Keep visibility from CBShadow separate.
float E40Sun(float beam){
 #ifdef CB_STUDIO_SCENE
 if(_CBSceneState.x>0&&_CBRigAxis.w<.5)
  return saturate(.82*_CBSceneSun.w+.18*_CBSceneState.y+.5*smoothstep(.015,1.4,beam));
 #endif
 return .84;
}
// Split-sum fit (scale and bias). Limit the multiple-scattering gain in paint space.
float3 E40Env(float nv,float rough,float3 f0){
 float4 r=float4(-1,-.0275,-.572,.022)*rough+float4(1,.0425,1.04,-.04);
 float a=min(r.x*r.x,exp2(-9.28*nv))*r.x+r.y;
 float2 ab=saturate(float2(-1.04,1.04)*a+r.zw);
 float ess=clamp(ab.x+ab.y,.36,1);
 return (f0*ab.x+ab.y)*(1+f0*(1/ess-1));
}
void E40Material(EF12Input a,float3 env,float3 dye,float r,float metal,float nv,float vis,float selfVis,
                 inout float3 diffuse,inout float3 gloss){
 float3 l=a.light,v=a.view,n=a.n;
 float nl=clamp(dot(n,l),-1,1);
 float opp=saturate(-dot(E25U(float3(v.x,0,v.z)),E25U(float3(l.x,0,l.z))));
 float bias=.5*opp*(1-nl*nl)*(1-abs(l.y));
 float4 ramp=E40Ramp(nl+bias);
 float3 fill=E25U(v+float3(0,.25,0));
 float lit=min(min(selfVis,vis),ramp.a);
 float viewLit=selfVis*vis*E40Ramp(dot(n,fill)).a;
 float scene=E40Sun(a.beam);
 float w=lerp(viewLit,lit,scene);
 float shaped=saturate(.62+(w-.62)*_EF26Light.w*_EFLight.x);
 float chroma=max(dye.r,max(dye.g,dye.b))-min(dye.r,min(dye.g,dye.b));
 float3 hue=lerp(1,ramp.rgb,saturate(.63*chroma+.09));
 hue/=max(.35,E25Y(hue));
 float3 lambert=dye*(1-.96*metal)*hue*lerp(float3(.60,.60,.64),float3(1.075,1.064,1.05),shaped);
 // Keep the established dark textile toe and signal paint response.
 diffuse=lerp(diffuse,lambert,.57*_EF40Mix.x);
 float3 card=E25U(float3(v.x,lerp(.5,l.y,scene),v.z));
 float3 h=E25U(scene*l+2*card+(2+scene)*v);
 float nh=saturate(abs(dot(n,h)));
 float alpha=max(.0078125,r*r),a2=alpha*alpha;
 float d=nh*nh*(a2-1)+1;
 float D=a2/max(d*d,1e-8);
 float V=rcp(max(.12,4*nv+2*alpha));
 float I=saturate((1-scene)*.57+r*.26);
 float3 tint=E40Spec(float2(lerp(saturate(D*a2),nv*nv,I),r*(1-metal)));
 float3 f0=lerp(.04*a.packed.g,a.base,metal);
 float3 direct=tint*f0*D*V*(.5+.5*w)*(.35+.65*w);
 direct=direct/(1+direct*1.26);
 float3 indirect=env*E40Env(nv,r,f0)*lerp(.36,1,vis);
 float3 response=(direct+indirect)*lerp(_EFPbr.x,_EFPbr.y,metal);
 gloss=lerp(gloss,response,.72*_EF40Mix.x);
}
float3 E40Grade(float3 c){
 float3 q=saturate(c)*31;
 float b=floor(q.b);
 float2 uv=(q.rg+.5+float2(b*32,0))/float2(1024,32);
 float3 lo=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF40LUT,_EF25Chart,uv,0).rgb;
 float3 hi=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF40LUT,_EF25Chart,uv+float2(b<31?.03125:0,0),0).rgb;
 return lerp(lo,hi,frac(q.b));
}
float3 E40Skin(EF12Input a,float3 c){
 float pigment=smoothstep(.009,.085,a.base.r-a.base.b)*smoothstep(.18,.54,a.base.r);
 float weight=saturate(_EF40Mix.y*E28Weight()*_EF30Light.w)*pigment;
 float nl=dot(a.n,a.light);
 float4 rd=E40Ramp(nl);
 float3 tint=clamp(rd.rgb-E25Y(rd.rgb),-.18,.18);
 float3 skin=c*(1+.105*tint+.078*(rd.a-.74)*_EFLight.x);
 // Preserve pink in the terminator but avoid accumulating saturated red from
 // the original paint, authored SDF and warm key when shadow depth is high.
 float excess=smoothstep(.115,.32,c.r-c.b);
 float3 neutral=E25Y(skin)+float3(.068,-.014,-.036);
 skin=lerp(skin,neutral,excess*(_EF25Layout.x==1?.76:.47));
 UNITY_BRANCH if(_EF40Flags.z>.5){
  float3 mapped=E40Grade(c);
  // Preserve the old exposure, take only a bounded chromatic correction.
  float3 delta=mapped-E25Y(mapped)-(c-E25Y(c));
  skin+=.29*clamp(delta,-.105,.105)*_EF28Skin.y;
 }
 if(_EF25Layout.x==1&&_EF25Anchor.w>.001){
  float2 p=(a.bindPos.xy-_EF25Anchor.xy)/_EF25Anchor.w;
  float side=a.headLight.x,front=a.headLight.y;
  float axis=abs(side);
  float key=smoothstep(.18,.86,axis)*smoothstep(-.72,.14,front);
  float aa=min(.10,length(fwidth(p)));
  float field=side*p.x+.57*front;
  float shade=1-smoothstep(-.19-aa,.19+aa,field);
  float back=1-smoothstep(-.82,.04,front);
  float plane=lerp(shade*key,1,back);
  float contrast=lerp(.47,1,E40Sun(a.beam))*saturate(_EF30Light.y*_EFLight.x);
  float3 target=skin*(1-float3(.105,.121,.127)*contrast);
  float prior=1-smoothstep(.52,.78,E25Y(c));
  target+=float3(.071,.082,.084)*prior*contrast;
  skin=lerp(skin,target,plane);
  // Small island on the unlit cheek. Project in eye spans, never in screen UV.
  float2 q=float2(-sign(side)*p.x-.705,p.y+.502);
  float tri=max(abs(q.x)*.89-.48*q.y-.118,q.y-.089);
  float island=1-smoothstep(-.046-aa,.047+aa,tri+1.44*dot(q,q));
  skin+=island*shade*key*contrast*float3(.127,.126,.115);
  float2 nose=float2(p.x/.14,(p.y-_EF31NoseHeight-.10)/.16);
  float tip=1-smoothstep(.21,1.21,length(nose));
  skin*=1-tip*float3(.029,.056,.062)*_EF31Detail.x*_EF30Light.y;
  float brow=smoothstep(.12,.71,p.y)*(1-smoothstep(.55,1.85,p.y));
  #ifndef CB_EF43
  skin*=1-brow*.068*_EF25Look.w;
  #else
  skin*=1-brow*.042*_EF25Look.w;
   // Coordinates in half eye spacings. Restrict pigment and diffuse
   // fill to bare facial paint. Preserve line art and the lip contour.
   float2 cheekXY=(float2(abs(p.x),p.y)-float2(1.02,-.52))*float2(1.55,2.46);
   float cheeks=exp2(-dot(cheekXY,cheekXY)*1.54);
   float2 underEye=float2((abs(p.x)-1)*1.82,(p.y+.285)*6.1);
   float orbital=exp2(-dot(underEye,underEye));
   float clean=smoothstep(.28,.66,E25Y(a.base))*smoothstep(.16,.68,E25Y(skin));
   float relief=saturate(_EF28Skin.y*_EF30Light.y)*clean;
   float3 fill=max(0,a.base*float3(1.028,.98,.974)-skin);
   skin+=fill*relief*(.19+.12*orbital)*(.52+.48*E25Day());
   float tintWeight=relief*(cheeks+.36*orbital)*(.65+.35*smoothstep(-.3,.64,front));
   skin+=float3(.02,-.013,-.006)*tintWeight;
   float2 bottomLip=float2(p.x*11,(p.y+1.48)*38);
   float lipCentre=exp2(-dot(bottomLip,bottomLip));
   skin+=saturate(1-skin)*lipCentre*float3(.38,.28,.24)*clean;
  #endif
  float mouth=(1-smoothstep(.26,.51,abs(p.x)))*smoothstep(.94,1.27,-p.y)*(1-smoothstep(1.61,1.87,-p.y));
  float lip=UNITY_SAMPLE_TEX2D_SAMPLER(_EF40Detail,_Shade,a.uv).r*_EF40Flags.y;
  skin+=mouth*lip*float3(.11,.09,.075)*(.45+.55*E25Day())*_EF30Light.y;
 }
 return max(0,lerp(c,skin,weight));
}
float E40Pile(float3 p){
 float2 uv=(p.xy+p.z*float2(.39,-.72))*float2(63,29);
 uv.x+=.14*uv.y;
 #ifdef CB_EF40_SHELL
 return UNITY_SAMPLE_TEX2D(_EF40Fur,abs(frac(uv*.5)*2-1)).r;
 #else
 return UNITY_SAMPLE_TEX2D_SAMPLER(_EF40Fur,_Shade,abs(frac(uv*.5)*2-1)).r;
 #endif
}
float3 E40Locks(EF12Input a,float3 c,float3 t,float3 h,float occ,float power,float fur){
 float nl=dot(a.n,a.light);
 float nv=saturate(abs(dot(a.n,a.view)));
 float strand=UNITY_SAMPLE_TEX2D_SAMPLER(_EF40Detail,_Shade,a.uv).r;
 float st=lerp(.5,strand,_EF40Flags.y);
 float longAxis=dot(t,h)+.09*(st-.5);
 float lobe=exp2(-47*longAxis*longAxis/(1+7*min(.4,fwidth(longAxis))));
 float footprint=length(fwidth(a.bindPos));
 float3 result=c;
 float pile=.5;
 UNITY_BRANCH if(_EF40Mix.w>0)pile=E40Pile(a.bindPos);
 if(fur>.5||(_EF31Fibre>.5&&a.contact.y<-.5)){
  float root=saturate(.53*occ+.47*(1-a.contact.x));
  float2 tuft=(a.bindPos.xy+a.bindPos.z*float2(-.52,.38))*float2(1190,405);
  float nap=(pile-.5)*(1-smoothstep(.0005,.003,footprint));
  nap+=.47*E30Grain(tuft)*(1-smoothstep(.0003,.00165,footprint));
  float border=smoothstep(-.14,.27,nl+.32*nap);
  float3 light=lerp(float3(.77,.75,.80),float3(1.007,1.00,1.00),border);
  float3 coat=c*light*(1+.096*nap-.18*root)+pow(1-nv,3)*power*.055;
  result=lerp(c,coat,saturate(_EF40Mix.w*_EF30Material.z*_EF31Detail.w));
 }else{
 float4 rd=E40Ramp(nl);
 float tip=smoothstep(.54,1,a.contact.w);
 float3 spec=E40Spec(float2(lobe,.31+.43*st));
 float through=tip*saturate(-dot(a.light,a.view))*(1-occ);
 float3 light=clamp(rd.rgb-E25Y(rd.rgb),-.12,.12);
 float3 lock=c*(1+.29*light+.131*(rd.a-.58)+.067*(st-.6)-.089*occ);
 lock+=spec*lobe*power*(1-occ)*(.072+.051*st)*_EFHair.z*_EF26Light.y;
 lock+=through*float3(.052,.044,.041)*_EF25Look.z*_EF31Detail.y;
 result=lerp(c,lock,saturate(_EF40Mix.z*_EF30Light.z));
 }
 return max(0,result);
}
float E40EyeLight(float3 v,float3 light){
 // A fill light is not a backlight. Gate by both irradiance and direction.
 return smoothstep(.12,.65,E25Day())*smoothstep(-.53,.20,dot(v,light));
}
float3 E40Iris(float3 c,float3 rest,float3 v,float3 h,float3 r,float3 u,float3 light){
 if(_EF25Anchor.w<.001||_EF40Mix.z<=0)return c;
 float2 p=(rest.xy-_EF25Anchor.xy)/_EF25Anchor.w;
 float2 q=float2(p.x-sign(p.x),p.y)*2.86;
 float inside=1-smoothstep(.7,1.13,length(q));
 float shade=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_EF40Detail,_EF25Chart,saturate(.5+.5*q),0).r;
 float2 pos=q-float2(dot(h,r),dot(h,u))*.25-float2(-.36,.04);
 float sparkle=1-smoothstep(.04,.12+min(.11,length(fwidth(q))),length(pos*float2(.75,1.64)));
 float3 pupil=c*(1-.12*shade*smoothstep(-.23,.67,q.y));
 pupil+=float3(.049,.076,.11)*(1-saturate(c))*smoothstep(.17,.44,c.b);
 pupil+=(1-saturate(c))*(sparkle*float3(.65,.34,.54)+float3(.08,.13,.17)*smoothstep(.03,.73,-q.y));
 #ifdef CB_EF43
 // Preserve authored glints, shade the upper iris and localise the
 // coloured return in the lower iris. Eye coordinates follow the rig.
 float irisInk=smoothstep(.06,.32,E25Y(c))*(1-smoothstep(.77,.97,min(c.r,min(c.g,c.b))));
 float upper=smoothstep(-.22,.61,q.y);
 float lower=exp2(-6.5*dot(q-float2(0,-.42),q-float2(0,-.42)));
 float3 hue=c/max(.17,max(c.r,max(c.g,c.b)));
 // Roll off broad highlights before adding the animated pin glint.
 float irisValue=E25Y(pupil);
 float strength=smoothstep(.07,.37,max(c.r,max(c.g,c.b))-min(c.r,min(c.g,c.b)));
 float3 irisDeep=lerp(irisValue.xxx,pupil,1.19);
 pupil=lerp(pupil,irisDeep,irisInk*strength);
 float lit=E40EyeLight(v,light);
 float3 oldUpper=pupil;
 pupil*=1-(.063+.195*upper)*irisInk;
 // Restore coloured light at the upper pole without lifting the pupil.
 float pigment=smoothstep(.105,.38,max(c.r,max(c.g,c.b)));
 float3 openEye=oldUpper*(1+.175*upper)+(.038+.04*upper)*hue;
 pupil=lerp(pupil,openEye,lit*irisInk*pigment);
 pupil-=max(0,pupil-.79)*.43*irisInk;
 pupil+=saturate(1-pupil)*(.093*hue*lower*irisInk+.25*sparkle);
 #endif
 return lerp(c,pupil,inside*saturate(_EF40Mix.z*_EF25Tune.x*_EF25Look.x*_EF30Light.y));
}
#endif
