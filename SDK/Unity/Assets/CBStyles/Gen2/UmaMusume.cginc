#define CB2_FACE_CONTACT 0.4
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.99,0.81,0.77),0.7,0.68,tone,lit);
 c+=CB2Sheen(s,p,lit,0.15,25);
 float back=saturate(-p.nl)*(1-p.nv);
 c+=s.albedo*float3(.19,.083,.056)*back*(p.hair+.32*p.skin);
 c+=CB2Ribbon(p,-.25,16)*p.hair*lit*.045;
 return CB2Finish(c,s,p,0.81);
}
