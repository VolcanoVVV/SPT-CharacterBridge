#define CB2_FACE_CONTACT 0.39
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.965,0.79,0.77),0.76,0,tone,lit);
 c+=CB2Sheen(s,p,lit,0.08,41);
 float coat=pow(p.nh,52)*s.gloss*(1-p.skin);
 c+=float3(.073,.088,.116)*coat*(.4+.6*lit);
 c+=s.albedo*float3(.044,.022,.014)*(1-lit)*p.skin;
 return CB2Finish(c,s,p,0.78);
}
