// Included after Palette, scene response and actor shadows in Portrait only.
bool CBFaceActive(){
 return _CBPart.x>.5 && _CBSceneState.x>0 && _CBFaceKeyV1.w>.5;
}
// Keep contact on the native path when a game's painter owns the face.
bool CBSharedContact(){
 #if defined(CB_NATIVE_FACE)
 return false;
 #elif defined(CB_WAVE_FACE_PRIORITY)
 return CBFaceActive() && !CBWaveOwnsFace();
 #else
 return CBFaceActive();
 #endif
}
void CBPrepareFaceContact(VOut i){
 #ifndef CB_NATIVE_FACE
 cbFaceContact=0;
 UNITY_BRANCH if(CBSharedContact() && _CBPaintMode.y<.5 && _CBWaveAnchor.w>.0001){
  float h=(i.rest.y-_CBWaveAnchor.y)/_CBWaveAnchor.w;
  float fringe=smoothstep(-.18,.51,h);
  float aligned=smoothstep(-.08,.72,dot(_CBSelfLight,CBFaceDirection(_CBSelfLight)));
  cbFaceContact=saturate(CBShadow(i.wp,i.rest.w,normalize(i.normal),_Face)*1.65)
     *fringe*aligned;
 }
 #endif
}
half4 CBFaceScenePixel(half4 color,float3 wp,float3 normal){
 half4 result=color;
 UNITY_BRANCH if(CBFaceActive()){
  // Apply a single diffuse response to skin and eyes without letting
  // nose geometry or the iris normal draw a second shadow boundary.
  float3 proxy=CBFaceReceiverNormal(_CBSceneAxis.xyz);
  float dim=0;
  float4 bands=CBResponseBands(wp,proxy,proxy,float4(1,0,0,1),dim);
  float gain=1;
  #ifdef CB_GAME_Neverness
   gain=1+.035*dim;
  #endif
  result.rgb*=CBFaceExposure(bands.rgb+bands.a,dim,_CBSceneState.w,gain);
 }else{
  result=CBScenePixel(color,wp,normal);
 }
 return result;
}
