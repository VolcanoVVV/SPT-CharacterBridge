// Display-space material response. The host supplies visibility, linear
// scene energy and local lights. Radiometric attenuation is applied once
// by CBScenePixel, never baked into the colour at the surface.
float4 _EF50Mix, _EF50Input, _EF50Flags;
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF50Mask);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF50Highlight);

struct EFKey {
 float3 dir, tint;
 float strength, daylight, beam;
};
EFKey EFKeyAt(float3 wp){
 EFKey k;
 k.dir=E25U(float3(-.42,.74,.56));k.tint=1;k.strength=1;k.daylight=.8;k.beam=0;
 #ifdef CB_STUDIO_SCENE
 k.dir=E25U(mul(float3(.42,.74,.56),(float3x3)UNITY_MATRIX_V));
 if(_CBRigAxis.w>.5&&dot(_CBRigAxis.xyz,_CBRigAxis.xyz)>.001)k.dir=E25U(_CBRigAxis.xyz);
 else if(_CBSceneState.x>0){
  k.dir=E25Incident(k.dir,wp,k.beam);
  k.daylight=E25Day();
  float3 sun=max(0,_CBSceneSun.rgb);
  float peak=max(sun.r,max(sun.g,sun.b));
  float3 hue=sun/max(.001,peak);
  float chroma=1-min(hue.r,min(hue.g,hue.b));
  float energy=max(0,_CBSceneSun.w)+.42*E25Y(max(_CBSceneSky.rgb,0));
  float knee=energy/(.54+energy);
  float weight=saturate(_EF50Mix.x*_CBSceneState.x)*(1-saturate(_CBSceneState.w));
  k.tint=lerp(1,clamp(hue/max(.12,E25Y(hue)),.76,1.2),weight*knee*saturate(peak*4)/(1+2*chroma));
  k.strength=lerp(1,.88+.24*knee,weight);
 }else if(_CBEnvSky.w>0){
  k.dir=CBLocalKey(E25U(lerp(k.dir,_CBEnvDirection.xyz,saturate(_CBEnvSun.w))),wp,.86);
  k.daylight=E25Day();
 }
 #endif
 return k;
}
float4 EF50Ramp(float nl){
 float t=smoothstep(-.23,.35,nl);
 float4 response=float4(lerp(float3(.70,.67,.77),float3(1,1,1),t),t);
 if(_EF50Flags.y>.5){
  float4 ramp=E40Ramp(clamp(nl,-1,1));
  response=lerp(response,float4(ramp.rgb/max(.35,E25Y(ramp.rgb)),ramp.a),.64);
 }
 return response;
}
float3 EF50Finish(float3 color){
 float3 c=max(0,color);
 float peak=max(c.r,max(c.g,c.b));
 float d=max(0,peak-.79);
 float ratio=(.79+d/(1+3.8*d))/max(.79,peak);
 return saturate(c*lerp(1,ratio,_EF50Mix.w));
}
float3 EF50Eye(float3 color,VOut i,float3 n){
 EFKey k=EFKeyAt(i.wp);
 float3 view=E25U(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 refr=E25Refract(color,i,view,right,up);
 float facing=saturate(dot(view,n));
 float lit=smoothstep(-.55,.64,dot(n,k.dir));
 float weight=saturate(_EF25Look.x*_EF25Tune.x);
 float3 iris=E25Eye(refr,i.rest.xyz,view,n,k.dir,right,up);
 float3 h=E25U(k.dir+view);
 if(_EF40Flags.y>.5)iris=E40Iris(iris,i.rest.xyz,view,h,right,up,k.dir);
 else iris=E30Eye(iris,i.rest.xyz,view,k.dir,right,up);
 float glint=pow(saturate(dot(n,h)),72)*facing*lit;
 float3 response=iris*(.94+.12*lit)+(.045*glint+.022*lit*(1-facing))*k.tint;
 return EF50Finish(lerp(color,response,weight)*k.strength);
}
