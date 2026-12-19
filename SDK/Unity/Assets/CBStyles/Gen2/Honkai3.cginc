// Honkai Impact 3rd. All arithmetic is in the SDK paint space. Keep the
// runtime exposure, scene response, contact shadows and emission downstream.
#define CB2_FACE_CONTACT .32

float HI3Face(CB2Pixel p, float3 rest, out float brow){
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float2 light=float2(dot(right,p.l),dot(CBToneUnit(cross(right,up)),p.l));
 float planar=length(light);
 light/=max(.001,planar);
 float valid=step(.0001,_CBWaveAnchor.w);
 float2 xy=clamp((rest.xy-_CBWaveAnchor.xy)/max(.0001,_CBWaveAnchor.w),-5,5);
 // A shallow cheek plane in rest space keeps the divider steady through blinks.
 // Ramp out at the poles where a horizontal light heading is undefined.
 float cheek=xy.x*light.x*rsqrt(3.1+xy.x*xy.x);
 float arch=1-smoothstep(.08,1.48,abs(xy.y+.64));
 float key=light.y+cheek*.78-_CBLightShape.y+.115*arch*light.x*light.x;
 float base=lerp(smoothstep(-.5,.38,.84*light.y+.16*p.nl),
                 CB2Band(key,max(.055,_CBLightShape.x*1.4)),valid);
 if(abs(_CBMapOptions.x-6)<.5||_CBMapOptions.x>8.5)
  base=CB2FaceMap(p.uv,light.x,light.y,base);
 float elevation=dot(up,p.l);
 brow=valid*smoothstep(-.18,.42,xy.y)*(1-smoothstep(.62,1.9,xy.y))*smoothstep(-.25,.68,elevation);
 return lerp(.77,base,smoothstep(.09,.42,planar));
}

float3 CB2Game(CBStudioData s,CB2Pixel p,float3 rest,out float tone){
 float occlusion=1-s.ao;
 float d=p.nl-_CBLightShape.y-.45*occlusion;
 float width=max(.016,_CBLightShape.x);
 float mainBand=CB2Band(d,width);
 float fill=CB2Band(d+.41,width*1.4);
 float wrap=saturate((d+_CBLightShape.w)/max(.01,1+_CBLightShape.w));
 float lit=lerp(.79*mainBand+.21*fill,wrap,_CBLightShape.z);
 float y=dot(s.albedo,float3(.24,.67,.09));
 float gloss=saturate(s.gloss*(1-.82*s.roughness));
 float rim=CB2Rim(p)*_CBFinishShape.z;
 float3 cool=lerp(float3(.62,.74,1),float3(.88,.94,1),p.day);
 float3 dye=_CBShadowColor.rgb;
 float brow=0;
 float ao=1-.31*occlusion;
 float3 shine=0;
 float3 gain=1;
 if(p.eye>.5){
  // PMX already contains the iris, eyelash and catchlight artwork.
  lit=1;
  gain=float3(.946,.953,.973);
  ao=1-.05*occlusion;
 }else if(p.skin>.5){
  if(p.face>.5)lit=HI3Face(p,rest,brow);
  else lit=lerp(lit,CB2Band(d-.095,width*1.22),.66);
  dye=lerp(dye,float3(.957,.815,.862),.78);
  dye=lerp(dye,1,.16+p.face*.14);
  // Roll off the upper green/blue range so that a nearly white base texture
  // retains its warm hue after the paint shoulder. Avoid whitening the lips.
  float pale=smoothstep(.78,.946,y);
  gain=lerp(float3(.943,.966,.984),float3(.898,.873,.878),pale);
  gain*=1-brow*float3(.018,.062,.053);
  ao=1-.14*occlusion;
  shine=cool*rim*.21*(1-p.face);
 }else if(p.hair>.5){
  dye=lerp(dye,float3(.822,.815,.931),.62);
  float silver=smoothstep(.60,.87,y);
  gain=lerp(float3(.997,.977,1),float3(.944,.946,.969),silver);
  float ribbon=CB2Ribbon(p,.06,max(4,_CBFinishShape.y));
  float streak=CB2Band(ribbon-.52,.068)*.79+.21*ribbon;
  float spec=lerp(pow(p.nh,max(3,_CBFinishShape.y)),streak,_CBFinishShape.w);
  shine=cool*(spec*gloss*_CBFinishShape.x*lit*.72+rim*.58);
 }else{
  float metal=saturate(p.metal);
  float spec=pow(p.nh,max(3,_CBFinishShape.y*(.6+gloss)));
  float plate=CB2Band(spec-.48,.056);
  float band=CB2Band(.105-abs(reflect(-p.v,p.n).y-.32),.035);
  float3 reflection=lerp(cool,lerp(s.albedo,1,.44),metal);
  // Hard plate, narrow reflected horizon and restrained woven-fabric sheen.
  shine=reflection*lerp(.125*spec,plate*1.32+band*.64+spec*.51,metal)
        *gloss*_CBFinishShape.x*(.35+.65*lit)+cool*rim*(.34+.53*metal);
  gain=lerp(1.026,.965,smoothstep(.68,.96,y))+.045*metal;
 }
 float dark=lerp(_Dark,1,.36+.4*p.face);
 float3 shadow=lerp(s.albedo,s.shade,_CBShadowColor.a)*dye*dark;
 float3 pigment=lerp(shadow,s.albedo,lit)*gain*ao;
 if(_CBMapOptions.z>.5 && p.eye<.5){
  float3 ramp=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(clamp(lit,.01,.99),.5)).rgb);
  pigment*=lerp(1,ramp,.72);
 }
 tone=lerp(.72*dark,1,lit)*ao*p.lines;
 return CB2Finish(pigment+shine,s,p,lerp(.785,.857,p.skin));
}
