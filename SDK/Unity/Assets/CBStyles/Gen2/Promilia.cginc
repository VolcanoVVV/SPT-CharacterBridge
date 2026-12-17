#define CB2_FACE_CONTACT 0.25
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.98,0.81,0.79),0.63,0.65,tone,lit);
 c+=CB2Sheen(s,p,lit,0.125,35);
 float bounce=saturate(-p.n.y)*(.4+.6*p.day);
 c+=s.albedo*float3(.031,.061,.047)*bounce;
 c+=float3(.047,.065,.093)*CB2Rim(p)*p.hair;
 return CB2Finish(c,s,p,0.78);
}
