// Shared v2 is independent of proprietary texture layouts. Authored water
// zones and physical finish overrides are resolved once in CBMaterial.
#ifndef CB_RAIN_SHARED_V2
#define CB_RAIN_SHARED_V2
bool CBRainDryDetail(){return _CBPaintMode.y>.5;}
float4 CBRainTraits(float3 zones,float weave){
 float4 t=RainCloth;
 if(_CBPart.x>.5)t=RainSkin*float4(1,.24,0,1);
 else if(_CBPart.w>.5)t=RainSkin;
 else if(_CBPart.y>.5)t=RainHair;
 else if(_CBPart.z>.5)t=RainMetal;
 #ifdef CB_RAIN_DECODED
 else if(_CBMapOptions.x>=1&&_CBMapOptions.x<=4){
  float coat=1-smoothstep(.36,.70,cbRainSurface.y);
  t=lerp(lerp(RainCloth,RainCoating,coat),RainMetal,smoothstep(.2,.76,cbRainSurface.x));
 }
 #endif
 if(_CBKind.a>.5)t=RainCloth;
 t=lerp(t,RainSkin,zones.r);
 t=lerp(t,RainCoating,zones.g);
 return lerp(t,RainSilk,saturate(max(zones.b,weave)));
}
#endif
