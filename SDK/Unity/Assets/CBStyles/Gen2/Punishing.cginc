#define CB2_FACE_CONTACT 0.35
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.94,0.78,0.75),0.31,0.85,tone,lit);
 c+=CB2Sheen(s,p,lit,0.1,53);
 float armor=CB2Band(p.nh-.89,.027)*p.metal;
 c+=float3(.10,.12,.18)*armor*s.ao;
 c+=float3(.024,.046,.083)*CB2Rim(p)*(1-p.skin);
 return CB2Finish(c,s,p,0.79);
}
