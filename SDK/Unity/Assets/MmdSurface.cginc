#ifndef CB_MMD_INCLUDED
#define CB_MMD_INCLUDED
// x: surface kind, y: opacity, z: cutoff, w: sample texture alpha
float4 _CBMmd,_CBTint;
half CBMmdMask(float2 uv){
 return _CBMmd.w>.5 ? tex2D(_MainTex,uv).a : 1;
}
void CBMmdClip(float2 uv){
 if(_CBMmd.x<3)clip(_CBTint.a-.005);
 else if(_CBMmd.y<=0)discard;
 UNITY_BRANCH if(_CBMmd.x==2)clip(CBMmdMask(uv)*_CBMmd.y-_CBMmd.z);
}
half CBMmdSheer(half a,half rim){
 return lerp(a,1,rim*.32);
}
half CBMmdOpacity(float2 uv,half3 n,half3 view,half original){
 half result=original;
 UNITY_BRANCH if(_CBMmd.x>=3){
  half mask=CBMmdMask(uv);
  half a=_CBMmd.y;
  half visible=a>0?1:0;
  half rim=1-saturate(abs(dot(n,view)));
  if(_CBMmd.x==4 || _CBMmd.x==5)
   a=lerp(a,1,rim*rim*rim*(_CBMmd.x==4?.75:1));
  if(_CBMmd.x==6)a=CBMmdSheer(a,rim);
  result=visible*saturate(a*mask);
 }
 return result*saturate(_CBTint.a);
}
#endif
