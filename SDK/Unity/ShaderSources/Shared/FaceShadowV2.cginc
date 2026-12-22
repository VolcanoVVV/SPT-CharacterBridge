// Head-space directional face lighting. Called before contact shadows and exposure.
// A single threshold preserves the artist's cheek cut-outs and isolated nose.
// Field semantics: last lit azimuth / pi, optionally reversed or paired.
#ifdef CB_FACE_SCENE
static float cbFaceContact=0;
#endif
float CBFaceCoverage(CB2Pixel p){
 float3 x=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 y=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 z=CBToneUnit(cross(x,y));
 float2 ray=float2(dot(p.l,x),dot(p.l,z));
 float horizontal=length(ray);
 ray/=max(horizontal,.0001);
 float plane=smoothstep(-.44,.51,ray.y*.72+p.nl*.28);
 float coverage=plane;
 float mode=_CBMapOptions.x;
 if(abs(mode-6)<.5||mode>8.5){
  float2 uv=p.uv;
  if(mode<9.5 && ((ray.x<0)!=(mode>8.5)))uv.x=1-uv.x;
  float2 field=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,uv).rg;
  float value=mode>9.5&&ray.x<0?field.g:field.r;
  if(_CBPaintMode.w<0)value=1-value;
  float angle=acos(clamp(ray.y,-1,1))*.318309886;
  float width=max(abs(_CBPaintMode.w),min(.085,.66*fwidth(value)));
  float lit=smoothstep(angle-width,angle+width,value);
  // Mirror only outside a neutral axis. Avoid a popping nose at both poles.
  coverage=lerp(smoothstep(-.1,.1,ray.y),lit,smoothstep(.008,.105,abs(ray.x)));
 }
 // The azimuth of an overhead light is undefined.
 return lerp(smoothstep(-.62,.55,p.nl*.4+.14),coverage,smoothstep(.035,.24,horizontal));
}
float3 CBFaceShadowV2(CBStudioData s,CB2Pixel p,out float tone){
 #ifdef CB_FACE_SCENE
 if(_CBFaceKeyV1.w>.5){
  p.l=CBFaceDirection(p.l);
  float3 forward=CBToneUnit(cross(_CBFaceAxisX,_CBFaceAxisY));
  p.nl=dot(forward,p.l);
 }
 #endif
 float lit=CBFaceCoverage(p);
 #ifdef CB_FACE_SCENE
 // A dim room has no reliable azimuth. Keep a soft ambient tint, and
 // combine the mapped nose and bangs by maximum, never by multiplication.
 if(_CBFaceKeyV1.w>.5){
  float key=smoothstep(.015,.43,_CBFaceEnergyV1.w);
  lit=1-max(lerp(.13,1-lit,key),cbFaceContact);
 }
 #endif
 float pigment=smoothstep(.12,.64,dot(s.albedo,float3(.22,.69,.09)));
 float strength=_CBPaintMode.z*(1-lit)*lerp(.24,1,pigment);
 float3 dye=lerp(float3(.9,1.05,.77),float3(.82,1.07,.87),p.day);
 float3 base=lerp(s.albedo,s.shade,_CBShadowColor.a*.26*strength);
 float3 c=base*(1-strength*dye);
 if(_CBMapOptions.z>.5){
  float3 ramp=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(.02+.96*lit,.5)).rgb);
  c*=lerp(1,clamp(ramp,.65,1.1),.24*pigment);
 }
 tone=(1-strength)*p.lines;
 return CB2Finish(c,s,p,.953);
}
