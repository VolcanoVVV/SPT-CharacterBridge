#define CB2_FACE_CONTACT 0.18
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.96,0.78,0.765),1,0.93,tone,lit);
 c+=CB2Sheen(s,p,lit,0.1,46);
 // Constrain the secondary fringe glint to the lit side.
 if(p.hair>.5){
  float ribbon=CB2Band(CB2Ribbon(p,-.18,38)-.50,.085);
  c+=float3(.94,.95,1)*ribbon*lit*_CBFinishShape.x*.42;
 }
 float rimBand=1-CB2Band(p.nv-.22,.06);
 c+=lerp(float3(.46,.54,.87),float3(1,.85,.72),p.day)*rimBand*lit*_CBFinishShape.z*(1-p.skin);
 c=lerp(c,s.albedo*(.91+.09*lit),p.eye);
 float bright=smoothstep(.48,.99,dot(c,float3(.24,.67,.09)));
 c*=1-bright*(.075+.038*p.skin+.025*p.hair)*(1-p.eye);
 return CB2Finish(c,s,p,.72);
}
