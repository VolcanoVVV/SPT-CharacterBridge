// Endfield / 13. Independent paint-space kernel. No actor names, rig indices,
// camera buffers, local mesh bounds or fixed atlas coordinates are required.
// kind: 1 face, 2 skin, 3 hair, 4 iris, 5 detail, 6 cloth, 7 metal, 8 fur, 9 glint.
#ifndef CB_EF12
#define CB_EF12
float4 _EFRegion; // kind, explicit packed layout, normal present, emission present
#ifdef CB_EF31
// Match the directional sign convention of EF12Field, but reconstruct
// the broad cheek from the rest frame. Do not treat painted local SDF
// islands as a second nose on top of the separately baked nose channel.
float EF31Field(float original,float3 rest,float2 light,float bias,float soft){
 if(_EF25Layout.z<1.5||_EF25Anchor.w<.0001)return original;
 float3 p=(rest-_EF25Anchor.xyz)/_EF25Anchor.w;
 float weight=(1-smoothstep(1.14,1.92,abs(p.x)))*(1-smoothstep(.73,1.52,abs(p.y+.43)));
 float noseLine=1-smoothstep(.06,.29,abs(p.x));
 float ridge=exp2(-6.7*(p.y-_EF31NoseHeight)*(p.y-_EF31NoseHeight));
 float projected=p.x*(.171+.045*ridge*noseLine);
 float travel=atan2(abs(light.x),light.y+.00001)*.31830989;
 float side=2*smoothstep(-.11,.11,light.x)-1;
 float w=max(.04,.47*soft)+min(.08,fwidth(projected));
 float field=smoothstep(-w,w,travel-.5-side*projected+bias);
 return lerp(original,field,weight*_EF31Detail.x*saturate(_EF25Tune.x));
}
#endif
float4 _EFGrade, _EFLight, _EFSkin, _EFHair, _EFLocks, _EFEye, _EFPbr;
struct EF12Input {
 #ifdef CB_EF25
 float3 bindPos;
 float beam;
 #ifdef CB_EF27
 float4 contact;
 #endif
 #endif
 float3 base, shaded, n, view, light, strand, emission;
 float2 headLight, uv, normalRG;
 float4 packed;
 float3 surface; // metallic, roughness, occlusion
 float daylight,scene,sky,rigLift;
 float inkVisibility; // visibility of painted fine outlines
};
float3 EF12Unit(float3 v) {return v*rsqrt(max(dot(v,v),1.e-7));}
float EF12Y(float3 c) {return dot(c,float3(.238,.675,.087));}
float3 EF12Peak(float3 c) {
 // Separate the white point from the diffuse midtones. A soft shoulder
 // keeps specular transitions smooth without hard clipping saturated paint.
 float3 h=max(0,c-.765);
 return min(c,.765)+h/(1+5.40*h);
}
float EF12Field(float3 field,float2 ray,float bias,float soft){
 // Left-to-right threshold texture. Blend through noon without flipping UVs.
 float travel=atan2(abs(ray.x),ray.y+.00001)*.31830989;
 float f=dot(field,float3(.175,.175,.65));
 float threshold=lerp(1-f,f,smoothstep(-.105,.105,ray.x));
 float width=max(.004,soft)+min(.09,.75*fwidth(threshold));
 return smoothstep(-width,width,travel-threshold+bias);
}
float3 EF12Paint(EF12Input a){
 float k=_EFRegion.x;
 float3 n=a.n, l=a.light, v=a.view, base=a.base;
 float3 h=EF12Unit(l+v);
 float nl=dot(n,l),nv=saturate(abs(dot(n,v))),nh=saturate(dot(n,h));
 float edge=1-nv;
 float rim=edge*edge*(.23+.77*edge)*_EFLight.z;
 float soft=max(.005,_EFLight.y);
 float sun=smoothstep(-soft,soft,nl+.10);
 float wrap=saturate(.57+.43*nl);
 float light=lerp(sun,wrap,.49);
 float shade=(1-light)*_EFLight.x;
 float y=EF12Y(base);
 float3 c=lerp(a.shaded,base,.48);
 // Preview uses the calibrated neutral key. Under an actual sky, reserve
 // the brightest response for surfaces facing the dominant light.
 float daylight=a.daylight;
 float openSky=a.sky;
 float energy=lerp(.78,saturate(.19+.72*daylight+.40*openSky),a.scene);
 float direct=energy*light;
 float3 warm=float3(.092,.029,-.048);
 float3 shadeTint=float3(.246,.308,.365);
 float inkVisibility=a.inkVisibility;
 UNITY_BRANCH if(k==1 || k==2){
  float face=k==1?1:0;
  float field=1-smoothstep(-soft,soft,nl+.27-_EFSkin.w);
  if(face>.5 && _EFRegion.y==6)field=EF12Field(a.packed.rgb,a.headLight,_EFSkin.w,soft*.48);
  #ifdef CB_GENERATION_TWO
  if(face>.5 && _EFRegion.y>8.5){
   float front=a.headLight.y*rsqrt(max(.001,dot(a.headLight,a.headLight)));
   field=1-CB2FaceMap(a.uv,a.headLight.x,front,1-field);
  }
  #endif
  #ifdef CB_EF25
  // Existing authored angle maps always win. The bake is a directional threshold fallback.
  if(face>.5&&_EF25Layout.x==1&&_EFRegion.y!=6&&_EFRegion.y<8.5&&_EF25Layout.z>1.5&&_EF25Anchor.w>.0001){
   float2 pos=(a.bindPos.xy-_EF25Anchor.xy)/_EF25Anchor.w;
   float2 pair=UNITY_SAMPLE_TEX2D(_EF25Chart,saturate(.5+pos/6)).rg;
   float travel=atan2(abs(a.headLight.x),a.headLight.y+.00001)*.31830989;
   float threshold=lerp(pair.g,pair.r,smoothstep(-.11,.11,a.headLight.x));
   float w=max(.018,soft*.55)+min(.06,.55*fwidth(threshold));
   float valid=(1-smoothstep(2.5,2.95,max(abs(pos.x),abs(pos.y))))*smoothstep(.75,.95,pair.x+pair.y);
   field=lerp(field,smoothstep(-w,w,travel-threshold+_EFSkin.w),saturate(_EF25Tune.x)*valid);
  }
  #endif
  #ifdef CB_EF31
  if(face>.5&&_EFRegion.y==6)field=EF31Field(field,a.bindPos,a.headLight,_EFSkin.w,soft);
  else if(face<.5){
   // At the legacy neutral value preserve the established skin ramp.
   float t=saturate((soft-.18)/.82);
   float extended=smoothstep(-1.32,1.32,nl+.16);
   wrap=lerp(wrap,extended,.62*t);
  }
  #endif
  float mask=smoothstep(.20,.61,base.r);
  float3 smoothPaint=lerp(a.shaded,base,saturate(_EFSkin.z));
  smoothPaint*=lerp(float3(.968,.994,1.006),float3(.949,.959,.948),1-face);
  float shadow=lerp(1-wrap,field,face*.86)*_EFLight.x*_EFSkin.y;
  // Compress chroma on the lit plane while preserving blush, lip and lash detail.
  float pigment=1-smoothstep(.10,.39,max(base.r,base.b)-base.g);
  float porcelain=saturate(.42+.42*pigment+.16*face);
  float3 skin=smoothPaint*float3(1.04,1.035,1.098);
  float scatter=porcelain*(.34+.66*energy)*saturate(1-.58*shadow);
  skin+=float3(.070,.102,.128)*scatter;
  skin+=float3(.017,.013,.018)*face*porcelain;
  skin*=1+_EFSkin.x*float3(.045,.016,-.027);
  skin*=max(.015,1-float3(.184,.326,.364)*shadow);
  skin+=float3(.056,.020,.009)*wrap*(1-face)*_EFSkin.x;
  skin+=float3(.066,.043,.032)*rim;
  c=lerp(a.shaded,skin,mask);
  inkVisibility=lerp(inkVisibility,1,.72*mask);
 }else if(k==3 || k==8){
  float coat=k==8?1:0;
  float useData=(_EFRegion.y==7)?1:0;
  float4 p=lerp(float4(0,.11,.5,.2),a.packed,useData);
  float2 split=a.normalRG*_EFRegion.z;
  float3 t=EF12Unit(a.strand+n*.11*split.y);
  float shift=dot(t,h)+_EFLocks.y+(p.b-.5)*.097+.045*split.x;
  float width=max(.003,.068*_EFHair.w);
  float aa=min(.20,fwidth(shift)*.58);
  float core=(1-smoothstep(.35*width,width*1.55+aa,abs(shift)))*width/(width+aa*.6);
  float silk=exp2(-7*shift*shift);
  float area=smoothstep(.17,.84,nh)*smoothstep(-.25,.72,nl)*smoothstep(.03,.58,nv);
  float strand=saturate(.46+.44*p.b+.18*split.x-.23*p.g);
  float wave=a.uv.x*1170+split.x*2.8+sin(a.uv.y*27);
  float fibre=sin(wave)*(1-smoothstep(.4,2.74,fwidth(wave)));
  float groove=(.026*fibre+.065*split.x-.069*p.g)*_EFLocks.x;
  float valley=saturate(.68*p.g+.32*(1-wrap))*_EFLocks.w;
  float3 dye=base*exp2(_EFHair.x);
  float broad=smoothstep(.23,.82,y);
  dye=lerp(dye,dye*float3(.954,.948,.947),broad);
  dye*=1+.038*(1-broad);
  dye*=1+_EFHair.y*float3(.069,-.009,-.104);
  c=lerp(a.shaded,dye,.82)*max(.02,1+groove-shade*shadeTint-valley*float3(.24,.285,.33));
  // The broad reflection rides on the existing fibre direction. Clear
  // pigments receive sky bounce, deep roots retain the painted separation.
  float clear=smoothstep(.19,.74,y);
  float mask=clear*(1-.64*saturate(valley))*(1-.51*coat);
  float bounce=mask*(.37+.63*light)*(.30+.70*energy);
  c+=bounce*(float3(.072,.139,.215)+.038*silk);
  // Sky reflection on the side planes without bleaching the root groove.
  c+=float3(.020,.024,.031)*clear*(1-light)*energy*(1-.67*saturate(valley));
  float flare=area*strand*(.060*silk+.174*core)*_EFHair.z*(1-.64*coat)*(.42+.78*energy);
  c+=lerp(float3(1,.946,.831),base,.24)*flare;
  c+=rim*(.023+.078*wrap+.043*energy)*lerp(float3(1,.88,.66),base,.40);
  inkVisibility=1-(1-inkVisibility)*_EFLocks.z;
 }else if(k==4){
  // Pigment is driven by authored iris colour, independent of island positions.
  float vivid=saturate((max(base.r,max(base.g,base.b))-min(base.r,min(base.g,base.b)))*3);
  float3 iris=lerp(y.xxx,base,_EFEye.y)*exp2(_EFEye.x);
  float irisLight=lerp(1,.76+.24*smoothstep(-.50,.36,a.headLight.y),a.scene*daylight);
  float glint=smoothstep(.60,.94,y)+pow(nh,38)*.20;
  c=iris+vivid*base*smoothstep(.19,.51,y)*_EFEye.w*.29;
  float pink=smoothstep(.045,.42,base.r-base.g)*smoothstep(.035,.32,base.r-base.b);
  c+=pink*float3(.066,.003,.013)*smoothstep(.12,.52,y);
  c+=vivid*float3(.022,.011,.038)*_EFEye.w*energy;
  c*=lerp(.83,1,saturate(.30+.70*energy+.21*nl))*irisLight;
  c+=glint*_EFEye.z*float3(1,.955,.898);
  inkVisibility=1;
 }else if(k==9){
  float white=smoothstep(.34,.81,y);
  c=base*lerp(.68,1.08,white)*_EFEye.z;
  c+=white*max(_EFEye.z-1,0)*float3(.17,.125,.095);
  inkVisibility=1;
 }else if(k==5){
  c=lerp(a.shaded,base,.73);
  inkVisibility=1;
 }else{
  float metal=saturate(a.surface.x);
  float rough=saturate(a.surface.y);
  float ao=saturate(a.surface.z);
  float spec=pow(nh,lerp(105,12,rough));
  float satin=pow(nh,22)*.106+.036*edge*edge;
  float gloss=spec*(.13+.38*(1-rough))+.129*edge*edge;
  c=lerp(a.shaded,base,.61)*max(.05,1-shade*shadeTint);
  c*=1-.21*metal*(1-smoothstep(.14,.64,y));
  c*=lerp(.62,1,ao);
  // Separate dark neutral equipment from chromatic cloth by pigment,
  // then let metal and satin reflect the same sky at different widths.
  float neutral=1-smoothstep(.026,.19,max(base.r,max(base.g,base.b))-min(base.r,min(base.g,base.b)));
  float dark=1-smoothstep(.17,.52,y);
  float graphite=dark*neutral;
  c*=lerp(float3(1,1,1),float3(.584,.665,.806),graphite);
  c+=float3(.003,.007,.030)*graphite*(.55+energy);
  float3 specTint=lerp(float3(1,.965,.895),float3(.78,.88,1),graphite);
  float spark=lerp(satin*_EFPbr.x,gloss*_EFPbr.y,metal)*(.18+.82*wrap);
  c+=spark*specTint*(.44+.76*energy)*(1-.38*graphite);
  c+=float3(.036,.039,.048)*rim*(.42+.66*energy);
  c+=base*(1-dark)*(.03+.065*direct);
  c+=float3(.032,.018,.012)*(1-neutral)*direct;
 }
 float protect=k==4?.18:(k==5?.5:1);
 float warmth=_EFGrade.z*protect*(1-.5*saturate(a.scene-daylight));
 // The dark side still picks up cool ambient light. In open air avoid
 // painting the same bright key on the blocked side of a silhouette.
 float cool=a.scene*(1-daylight)*(.6+.4*openSky);
 c*=1+float3(-.048,-.009,.043)*cool;
 c*=1-a.scene*(1-energy)*.068;
 c*=1+warm*warmth;
 c+=float3(.018,.009,.001)*warmth*smoothstep(.015,.14,y);
 float mid=EF12Y(c);
 // At very high saturation a negative channel otherwise collapses to zero
 // even under intense illumination. Compress overshoot around luminance.
 float3 chroma=(c-mid)*_EFGrade.w;
 float excursion=max(0,-min(chroma.r,min(chroma.g,chroma.b)));
 float room=max(.0001,mid);
 float knee=max(0,excursion/room-.88);
 float comp=(.88+.12*knee/(.12+knee))/max(.88,excursion/room);
 c=max(0,mid+chroma*comp)*max(0,inkVisibility)*exp2(_EFGrade.y);
 // Keep local diffuse contrast when the host adds a second studio key.
 // Reserve some of the additional exposure for the final rig pass. The
 // response is neutral without that pass and never offsets a negative EV.
 float reserve=lerp(.24,.48,smoothstep(.11,.60,EF12Y(c)));
 c*=1-reserve*a.rigLift;
 c=EF12Peak(c);
 return saturate(c+a.emission*_EFPbr.z);
}
float3 EF12Contact(float3 paint,float occ){
 float k=_EFRegion.x;
 float amount=(k==1?.45:k==4?.15:k==5?.35:k==9?.08:k==2?.75:1);
 float3 tint=k<=2?float3(.62,1,1.17):float3(.79,.95,1.09);
 return paint*saturate(1-amount*occ*_EFLight.x*tint);
}
#endif
