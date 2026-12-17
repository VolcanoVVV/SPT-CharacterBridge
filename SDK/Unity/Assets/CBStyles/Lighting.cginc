// Shared by the forward, deferred and portrait routes. Preserve the role's
// baked directional lobes. Blend a studio key with them for readable folds.
half3 CBStudioLight(CBStudioData s,half3 n,half3 key,out float tone){
 half3 sky=lerp(_SkyNeg.xyz,_SkyPos.xyz,step(0,n));
 half response=dot(n*n,sky)-.37;
 half nl=dot(n,key);
 half wrap=_CBLightShape.w;
 half diffuse=saturate((nl+wrap)/(1+wrap));
 half signal=lerp(response,nl*.52,.58)-_CBLightShape.y;
 half band=max(.01,_CBLightShape.x);
 half stripe=smoothstep(-band,band,signal);
 half energy=lerp(stripe,diffuse,_CBLightShape.z);
 energy=lerp(energy,.70+.30*diffuse,_CBPart.x*.92);
 half3 shade=lerp(s.albedo,s.shade,_CBShadowColor.a)*_CBShadowColor.rgb*_Dark;
 half3 c=lerp(shade,s.albedo,energy);
 if(_CBMapOptions.z>.5){
  half3 ramp=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(clamp(energy,.01,.99),.5)).rgb);
  c*=lerp(1,ramp,.76);
 }
 half ao=lerp(.55,1,s.ao);
 tone=lerp(.66*_Dark,1,energy)*ao;
 return c*ao;
}
