// Endfield 5.0 surface classification over the 4.3 water contract.
#ifndef CB_EF43_RAIN
#define CB_EF43_RAIN
bool CBRainDryDetail(){
 float region=_EFRegion.x;
 return region==4||region==5||region==9||_EF50Flags.x==7||(_EF50Flags.x==0&&_EF25Layout.y==10);
}
float4 CBRainTraits(float3 zones,float weave){
 float region=_EF25Layout.x,finish=_EF25Layout.y;
 float4 t=RainCloth;
 if(region==1)t=RainSkin*float4(1,.24,0,1);
 else if(region==2)t=RainSkin;
 else if(region==3)t=RainHair;
 else if(region==8)t=RainCloth*float4(.72,.18,.12,1);
 else if(finish==3||region==7)t=RainMetal;
 else if(finish==2||finish==4)t=RainCoating;
 else if(finish==5)t=RainSilk;
 else if(finish==6)t=lerp(RainSilk,RainCloth,.35);
 else if(finish==7)t=lerp(RainCoating,RainCloth,.26);
 else if(finish==9)t=RainGlass;
 else if(finish==0 && _CBMapOptions.x>=1 && _CBMapOptions.x<=4){
  // Reuse the decoded ORM, RMA, mask or toon channels. Matte regions wick
  // water while a smooth dielectric beads, even within the same draw.
  float coat=1-smoothstep(.36,.70,cbRainSurface.y);
  t=lerp(lerp(RainCloth,RainCoating,coat),RainMetal,smoothstep(.18,.76,cbRainSurface.x));
  // On low-value, partially glossy paint give surface water more contrast.
  // Don't change the fibre absorption or classify by base colour alone.
  float gloss=smoothstep(.085,.34,1-cbRainSurface.y);
  float contrast=gloss*(1-smoothstep(.20,.57,cbRainSurface.z));
  t.yz=max(t.yz,float2(.91,.87)*contrast);
 }
 float layer=_EF50Flags.x;
 if(layer==1)t=RainCloth;
 else if(layer==2)t=RainMetal;
 else if(layer==3)t=RainSilk;
 else if(layer==4)t=RainCoating;
 else if(layer==5)t=RainCloth*float4(.72,.18,.12,1);
 else if(layer==6)t=RainGlass;
 // An authored RGB water map has a meaningful black (fabric) background.
 if(_CBKind.a>.5)t=RainCloth;
 t=lerp(t,RainSkin,zones.r);
 t=lerp(t,RainCoating,zones.g);
 return lerp(t,RainSilk,saturate(max(zones.b,weave)));
}
#endif
