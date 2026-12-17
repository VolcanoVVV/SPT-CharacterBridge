#define CB2_FACE_CONTACT 0.54
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.96,0.775,0.72),1,0.54,tone,lit);
 c+=CB2Sheen(s,p,lit,0.2,22);
 float scatter=saturate(.36-p.nl)*(1-p.nv);
 c+=float3(.145,.048,.029)*scatter*s.albedo*p.skin;
 c+=pow(p.nh,65)*float3(.048,.039,.037)*p.skin*(1-p.eye);
 return CB2Finish(c,s,p,0.74);
}
