#define CB2_FACE_CONTACT 0.28
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.94,0.74,0.7),0.22,0.82,tone,lit);
 c+=CB2Sheen(s,p,lit,0.08,56);
 float plate=CB2Band(p.nh-.92,.02)*s.gloss;
 c+=plate*lit*float3(.16,.19,.25)*(p.metal+.25*p.hair);
 c*=lerp(float3(.96,.97,1),float3(1,1,1),lit);
 return CB2Finish(c,s,p,0.82);
}
