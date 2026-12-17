#define CB2_FACE_CONTACT 0.42
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.99,0.84,0.82),0.83,0.53,tone,lit);
 c+=CB2Sheen(s,p,lit,-0.12,23);
 float satin=CB2Ribbon(p,.32,12)*CB2Rim(p);
 c+=float3(.22,.163,.195)*satin*(1-p.skin);
 c+=float3(.067,.046,.043)*s.albedo*(1-lit)*p.hair;
 return CB2Finish(c,s,p,0.8);
}
