// NTE 3.0. The shared head-space field owns face skin. Scene visibility,
// cast shadows, eye optics, ink and alpha compositing stay in the host.
#define CB2_FACE_CONTACT .44
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float energy=lerp(.78,.96,p.day);
 if(p.eye>.5){
  // Keep dark lashes intact and let authored highlights survive backlight.
  float f=.88+.12*smoothstep(-.68,.7,p.nl);
  float3 eye=s.albedo*lerp(f,1,smoothstep(.65,.99,s.albedo));
  tone=f*p.lines;
  return CB2Finish(eye,s,p,.96);
 }
 float3 keyColor=1;
 #ifdef CB_STUDIO_SCENE
 if(_CBEnvSky.w>0)keyColor=lerp(1,clamp(_CBEnvSun.rgb,.52,1.42),saturate(_CBEnvSun.w)*.72);
 #endif
 float specGain=_CBFinishShape.x;
 float edge=pow(1-p.nv,3);
 float rim=edge*smoothstep(-.65,.55,p.nl)*_CBFinishShape.z;
 float shade=p.nl-_CBLightShape.y;
 float width=max(.035,_CBLightShape.x);
 float lit=lerp(CB2Band(shade,width),saturate((shade+_CBLightShape.w)/(1+_CBLightShape.w)),_CBLightShape.z);
 float3 albedo=s.albedo;
 float3 c;
 if(p.skin>.5){
  lit=lerp(smoothstep(-.48,.57,shade),lit,.23);
  float3 shadow=lerp(float3(.79,.752,.82),float3(.84,.755,.744),p.day);
  c=albedo*lerp(shadow,1,lit)+(.36*rim+.032*specGain*pow(p.nh,16))*keyColor;
 }else if(p.hair>.5){
  // Two offset lobes follow the strand frame. Limit the lift on dark hair.
  float mask=_CBMapOptions.x>.5?s.mask.g:.68;
  float gloss=lerp(.26,1,saturate(mask));
  float ribbon=CB2Ribbon(p,.125,73)+.34*CB2Ribbon(p,-.21,19);
  float value=dot(albedo,float3(.23,.68,.09));
  float3 cool=lerp(float3(.54,.57,.74),_CBShadowColor.rgb,.32);
  c=lerp(s.shade,albedo,1-_CBShadowColor.a*(1-lit))*lerp(cool,1,lit);
  c+=keyColor*(.38+.62*value)*(ribbon*gloss*specGain*_CBFinishShape.w*(.36+.64*lit)+rim*1.6);
 }else{
  float metal=saturate(max(s.metal,p.metal));
  float film=step(2.5,_CBMmd.x);
  float ao=lerp(.84,1,s.ao);
  float3 dark=lerp(albedo,s.shade,_CBShadowColor.a)*_CBShadowColor.rgb*lerp(.75,1,saturate(_Dark));
  c=lerp(dark,albedo,lit)*ao;
  float spec=pow(p.nh,max(4,_CBFinishShape.y*lerp(.48,2.1,s.gloss)));
  float3 reflection=lerp(float3(.86,.95,1),albedo,metal*.84);
  c+=keyColor*reflection*(spec*specGain*(.2+.8*s.gloss+1.6*metal)*(.32+.68*lit)+rim);
  c+=film*float3(.47,.73,1)*(.025+.095*edge+.052*spec);
 }
 if(_CBMapOptions.z>.5){
  float3 ramp=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(.02+.96*lit,.5)).rgb);
  c*=lerp(1,clamp(ramp,.55,1.2),.32);
 }
 // Only bias local hue here. The environment compositor owns scene exposure.
 c*=lerp(float3(.95,.96,1.035),float3(1,1,1),energy);
 tone=lerp(.76,1,lit)*p.lines;
 return CB2Finish(c,s,p,.91);
}
