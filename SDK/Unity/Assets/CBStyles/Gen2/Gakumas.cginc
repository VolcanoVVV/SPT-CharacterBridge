#define CB2_FACE_CONTACT 0.33
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.98,0.79,0.78),0.84,0.6,tone,lit);
 c+=CB2Sheen(s,p,lit,0.165,18);
 float stage=CB2Rim(p)*(.27+.73*lit);
 c+=lerp(float3(.05,.08,.17),float3(.13,.083,.088),p.day)*stage;
 c+=s.albedo*.043*(1-lit)*p.skin;
 return CB2Finish(c,s,p,0.78);
}
