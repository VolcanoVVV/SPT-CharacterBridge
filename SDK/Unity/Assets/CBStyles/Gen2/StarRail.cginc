// Star Rail / Light04. The common light rig already supplies the key in
// world space. Project it into the head frame once, without camera bias.
#define CB2_FACE_CONTACT .25
float CBRailFace(CB2Pixel p,float3 rest,float3 wp,out float brow,out float warmth){
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 forward=CBWaveUnit(cross(right,up),UnityObjectToWorldDir(float3(0,0,1)));
 float2 ray=float2(dot(p.l,right),dot(p.l,forward));
 float radius=length(ray);
 float front=clamp(ray.y/max(.001,radius),-1,1);
 float angle=acos(front)*.318309886;
 float valid=step(.0001,_CBWaveAnchor.w);
 float2 d=clamp((rest.xy-_CBWaveAnchor.xy)/max(.0001,_CBWaveAnchor.w),-5,5);
 // Symmetric substitute for missing face maps. At 90 degrees the divider is
 // at the nose. At small angles the whole cheek stays on the lit side.
 float x=d.x*ray.x*rsqrt(ray.x*ray.x+.001);
 float field=.5+.124*x*rsqrt(1+.14*x*x);
 float soft=clamp(.013+.08*_CBLightShape.x,.016,.04);
 float plane=CB2Band(field-angle,soft);
 plane=lerp(smoothstep(-.42,.27,.76*front+.24*p.nl),plane,valid);
 if(abs(_CBMapOptions.x-6)<.5||_CBMapOptions.x>8.5)
  plane=CB2FaceMap(p.uv,ray.x,front,plane);
 float elevation=dot(p.l,up);
 float power=1;
 #ifdef CB_STUDIO_SCENE
 if(_CBEnvSky.w>0){
  float direct=saturate(_CBEnvSun.w);
  if(_CBEnvColor.w>.0001){
   float3 local;
   direct=max(direct,saturate(CBLocalRay(wp,local)*dot(_CBEnvColor.rgb,float3(.3,.59,.11))));
  }
  power=smoothstep(.035,.80,direct);
 }else if(_CBRigAxis.w>.5){
  power=smoothstep(0,.085,_CBRigCurve.z);
 }
 #endif
 float incidence=smoothstep(.08,.52,radius);
 float strength=incidence*lerp(.25,1,power);
 float flank=smoothstep(.22,.49,angle);
 warmth=flank*(1-smoothstep(.52,.76,angle))*smoothstep(.52,.96,dot(forward,p.v))*strength;
 brow=valid*smoothstep(-.10,.33,d.y)*(1-smoothstep(.33,1.56,d.y))*smoothstep(-.29,.54,elevation);
 float shade=(1-plane)*smoothstep(.07,.27,angle)*lerp(.54,1,flank);
 return saturate(1-strength*shade);
}

float3 CB2Game(CBStudioData s,CB2Pixel p,float3 rest,float3 wp,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(.98,.80,.78),.7,.92,tone,lit);
 float3 cool=lerp(float3(.74,.80,1),float3(.86,.91,1),p.day);
 float gloss=saturate(s.gloss*(1.16-.63*s.roughness));
 float3 spec=0;
 float y=dot(s.albedo,float3(.24,.67,.09));
 float shoulder=.775;
 if(p.eye>.5){
  c=s.albedo*lerp(.811,.892,lit);
  tone=.95*p.lines;
 }else if(p.face>.5){
  float brow,broad;
  lit=CBRailFace(p,rest,wp,brow,broad);
  float3 base=lerp(s.albedo,s.shade,_CBShadowColor.a*(1-lit));
  float3 direct=base*float3(1.126,.923,.875);
  float3 shade=lerp(float3(.81,.806,.824),float3(.832,.751,.768),broad);
  c=direct*lerp(shade,1,lit)*lerp(.91,1,s.ao);
  float2 rel=clamp((rest.xy-_CBWaveAnchor.xy)/max(.0001,_CBWaveAnchor.w),-5,5);
  float2 grad=float2((abs(rel.x)-1.04)*1.36,(rel.y+.37)*2.27);
  float blush=exp2(-dot(grad,grad))*lit*step(.0001,_CBWaveAnchor.w);
  c*=1-float3(.052,.095,.088)*brow-float3(0,.049,.038)*blush;
  if(_CBMapOptions.z>.5)c*=lerp(1,toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(clamp(lit,.01,.99),.5)).rgb),.72);
  tone=lerp(.78,1,lit)*p.lines;
  shoulder=.921;
 }else if(p.hair>.5){
  float silver=smoothstep(.66,.90,y);
  float primary=CB2Ribbon(p,.078,39);
  float secondary=CB2Ribbon(p,-.236,68);
  float stripe=.82*CB2Band(primary-.61,.045)+.18*primary;
  stripe+=.13*CB2Band(secondary-.64,.05);
  stripe=lerp(pow(p.nh,max(4,_CBFinishShape.y)),stripe,_CBFinishShape.w);
  float pigment=saturate((max(s.albedo.r,max(s.albedo.g,s.albedo.b))-min(s.albedo.r,min(s.albedo.g,s.albedo.b)))*2.75);
  // The silver band is painted into the diffuse map. Recover its local contrast
  // before the highlight rolloff. Retain the authored silhouette and red locks.
  float highlight=smoothstep(.898,.941,y)*(1-pigment*.81);
  float3 lightDye=lerp(float3(.794,.795,.855),float3(.843,.84,.864),silver);
  float band=CB2Band(p.nl-.22-(1-s.ao)*.4,.050);
  float3 painted=s.albedo*lightDye*lerp(float3(.765,.723,.768),1,band);
  c=lerp(c*lightDye,painted,.82);
  c*=lerp(1,float3(1.02,.785,.768),pigment);
  c+=highlight*float3(.114,.16,.18)*lerp(.15,1,band);
  c*=1-.074*CB2Band(.105-p.nv,.046);
  spec=lerp(cool,float3(.98,.99,1),lit)*stripe*gloss*lit*_CBFinishShape.x*.30;
  spec+=cool*CB2Rim(p)*_CBFinishShape.z*.74;
  shoulder=lerp(.74,.821,silver);
 }else if(p.skin>.5){
  float skinBand=CB2Band(p.nl-.30-(1-s.ao)*.39,.047);
  float3 skin=s.albedo*lerp(float3(.865,.661,.63),float3(.987,.844,.792),skinBand);
  c=lerp(c,skin,.912);
  spec+=cool*CB2Rim(p)*_CBFinishShape.z*.23;
  shoulder=.873;
 }else{
  float metal=saturate(p.metal);
  float h=pow(p.nh,max(3,_CBFinishShape.y*lerp(.92,1.54,metal)));
  float hard=CB2Band(h-.405,.062);
  float3 reflection=reflect(-p.v,p.n);
  float belt=CB2Band(.118-abs(reflection.y-.34),.039);
  float3 dye=lerp(cool,lerp(s.albedo,float3(1,.944,.836),.67),metal);
  float shine=lerp(.07*h+.066*hard,2.04*hard+1.45*belt+.84*h,metal);
  spec=dye*shine*gloss*_CBFinishShape.x*(.36+.64*lit);
  float edge=CB2Band(.145-p.nv,.034)*smoothstep(-.28,.60,p.nl);
  spec+=cool*edge*_CBFinishShape.z*(.34+1.34*metal);
  float dark=1-smoothstep(.225,.615,y);
  float crimson=smoothstep(.07,.38,s.albedo.r-max(s.albedo.g,s.albedo.b));
  float3 cloth=lerp(float3(.977,.95,.969),float3(.495,.419,.443),dark);
  cloth=lerp(cloth,float3(.946,.759,.652),crimson);
  float fold=CB2Band(p.nl-.195,.089);
  // Prevent steep pattern edges from turning into extra dark creases.
  float dyeMask=crimson*(1-metal);
  c=lerp(c,s.albedo*lerp(float3(.872,.675,.793),1,smoothstep(-.45,.47,p.nl)),.79*dyeMask);
  c*=lerp(cloth*lerp(lerp(.724,.95,crimson),1.02,fold),float3(1.014,1,.97)*(.918+.12*belt),metal);
 }
 return CB2Finish(c+spec,s,p,shoulder);
}
