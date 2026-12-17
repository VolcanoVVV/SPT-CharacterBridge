#ifndef CB_FEATURE_MASK
#define CB_FEATURE_MASK
// 0 off, 1 brow, 2 lash, 3 sclera, 4 iris, 5 glint, 6 front hair.
float _CBFeatureRole;
float4 _CBFeatureHair; // optical density, colour retention, edge feather, local strength
float4 _CBFeatureSize; // viewport width/height, mask valid, distance fade
#if defined(CB_SOFT_VEIL) || defined(CB_FEATURE_CONTOUR)
Texture2D<float4> _CBFeatureMask;
float CBFeatureSample(int2 xy){
 return _CBFeatureMask.Load(int3(clamp(xy,int2(0,0),int2(_CBFeatureSize.xy)-1),0)).r;
}
float CBFeatureRead(float4 pos){
 UNITY_BRANCH if(_CBFeatureSize.z<.5 || _CBFeatureRole<5.5)return 0;
 int2 xy=int2(pos.xy);
 float a=CBFeatureSample(xy);
 // Feather inward only. Do not spill onto the forehead or beyond a closed lid.
 UNITY_BRANCH if(a>.001 && _CBFeatureHair.z>.001){
  float neighbours=CBFeatureSample(xy+int2(1,0))+CBFeatureSample(xy-int2(1,0))
                  +CBFeatureSample(xy+int2(0,1))+CBFeatureSample(xy-int2(0,1));
  a=lerp(a,min(a,.36*a+.16*neighbours),saturate(_CBFeatureHair.z));
 }
 float master=lerp(.72,_CBStyleSwitch.y,_CBStyleSwitch.x);
 return saturate(a*_CBFeatureSize.w*master*_CBFeatureHair.w*(1-.36*saturate(_CBFeatureHair.y)));
}
#endif
#endif
