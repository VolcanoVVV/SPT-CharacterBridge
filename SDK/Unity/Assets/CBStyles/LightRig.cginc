#ifndef CB_LIGHT_RIG_INCLUDED
#define CB_LIGHT_RIG_INCLUDED
// Command-buffer state, never stored on role materials. Axis.w identifies studio.
float4 _CBRigAxis;
float4 _CBRigCurve; // exposure scale, reflected fill, modelling light, rim
float3 CBRigPaint(float3 c,float3 normal,float3 view,float gain){
 UNITY_BRANCH if(_CBRigCurve.x>0){
  float3 n=normalize(normal+float3(0,.00001,0));
  float3 v=normalize(view+float3(0,.00001,0));
  float diffuse=smoothstep(-.45,.97,dot(n,_CBRigAxis.xyz));
  float edge=pow(1-saturate(abs(dot(n,v))),3);
  float y=saturate(dot(c,float3(.24,.67,.09))*gain);
  // Soft boxes favour midtones. Keep the original dye, ink and black point.
  float3 soft=_CBRigCurve.y*(1-y)*lerp(1.26,.76,diffuse);
  float3 boost=soft+_CBRigCurve.z*(diffuse-.52)+_CBRigCurve.w*edge*(.4+.6*diffuse);
  float3 delta=c*(_CBRigCurve.x-1+boost);
  float3 room=max(0,rcp(max(gain,.001))-c);
  float3 lift=max(0,delta);
  c+=min(0,delta)+lift*room/max(room+lift,.0001);
 }
 return c;
}
#endif
