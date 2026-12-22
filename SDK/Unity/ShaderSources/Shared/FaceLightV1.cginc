// V1. Diffuse exposure only. The opt-in game owns all artistic boundaries.
#ifndef CB_FACE_LIGHT_V1
#define CB_FACE_LIGHT_V1
float4 _CBFaceKeyV1, _CBFaceEnergyV1;
float3 CBFaceDirection(float3 fallback){
 float3 d=_CBFaceKeyV1.w>.5?_CBFaceKeyV1.xyz:fallback;
 return dot(d,d)>.0001?normalize(d):float3(0,1,0);
}
float3 CBFaceReceiverNormal(float3 fallback){
 float3 axis=CBFaceDirection(fallback);
 return normalize(axis+.23*cross(_CBFaceAxisX,_CBFaceAxisY));
}
float3 CBFaceExposure(float3 response,float dim,float sensor,float gain){
 // Limit head/body separation without a second additive light or emission.
 // Only diffuse area fill can span the face. No floor for a spot outside its cone.
 float3 field=max(0,_CBFaceEnergyV1.rgb);
 float peak=max(field.x,max(field.y,field.z));
 float3 fill=.27*field/(1+.45*peak);
 #if defined(UNITY_COLORSPACE_GAMMA)
  fill=sqrt(fill);
 #endif
 float dark=dim*(1-saturate(sensor));
 float3 diffuse=lerp(response,max(response,fill),dark);
 return diffuse*lerp(1,gain*(1+.14*dim),1-saturate(sensor));
}
#endif
