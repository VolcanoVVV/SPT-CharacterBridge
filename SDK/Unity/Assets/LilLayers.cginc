// Adapted from lilToon lilTooningNoSaturateScale and rim logic (MIT).
// Copyright (c) 2020-2024 lilxyzw. See lilToon-LICENSE.txt.
// Use the studio-normal light field, not the camera's post-processed scene colour.
sampler2D _CBLayerMask;
float4 _CBShadeA, _CBShadeB, _CBRimColor;
float4 _CBSteps, _CBLine, _CBEnable;
float CBStep(float x,float border,float blur) {
 float lo=saturate(border-blur*.5),hi=saturate(border+blur*.5);
 float spread=max(1e-4,saturate(hi-lo+fwidth(x)));
 return saturate((x-lo)/spread);
}
half3 CBStyle(half3 color,half3 normal,half3 view,float2 uv){
 UNITY_BRANCH if(_CBEnable.x+_CBEnable.y>0){
  half3 masks=1;
  UNITY_BRANCH if(_CBEnable.z>.5)masks=tex2D(_CBLayerMask,uv).rgb;
  half3 n=normalize(normal);
  float light=saturate(dot(n,normalize(half3(-.36,.76,.54)))*.5+.5);
  float primary=(1-CBStep(light,_CBSteps.x,_CBSteps.y))*masks.r;
  float secondary=(1-CBStep(light,_CBSteps.z,_CBSteps.w))*masks.g;
  half3 shade=lerp(half3(1,1,1),_CBShadeA.rgb,primary*_CBShadeA.a);
  shade=lerp(shade,_CBShadeB.rgb,secondary*_CBShadeB.a);
  color*=lerp(half3(1,1,1),shade,_CBEnable.x);
  float edge=pow(saturate(1-abs(dot(view,n))),max(.01,_CBLine.x));
  float rim=CBStep(edge,_CBLine.y,_CBLine.z)*masks.b*_CBEnable.y*_CBRimColor.a;
  color+=_CBRimColor.rgb*(1-saturate(color))*rim;
 }
 return color;
}