#define CB2_FACE_CONTACT 0.5
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.92,0.78,0.77),0.85,0.58,tone,lit);
 c+=CB2Sheen(s,p,lit,0.15,32);
 float brushed=CB2Band(p.nh-.82,.12)*pow(1-p.nv,2);
 c+=float3(.17,.18,.20)*brushed*p.metal*s.ao;
 c*=1-.061*(1-lit)*(1-p.skin)*(1-p.hair);
 return CB2Finish(c,s,p,0.75);
}
