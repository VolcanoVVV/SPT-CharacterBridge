#define CB2_FACE_CONTACT 0.25
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 float3 c=CB2Diffuse(s,p,float3(0.99,0.73,0.69),0.25,0.8,tone,lit);
 c+=CB2Sheen(s,p,lit,-0.06,65);
 // Graphic highlight steps, enamel edges, two-band hair glints.
 float hard=CB2Band(p.nh-lerp(.964,.88,p.metal),.025);
 float3 dye=lerp(float3(.78,.88,1),float3(1,.86,.73),p.metal);
 c+=hard*dye*s.gloss*lit*(1-p.skin)*_CBFinishShape.x*.68;
 if(p.hair>.5)c+=CB2Band(CB2Ribbon(p,.20,41)-.49,.06)*_CBFinishShape.x*.24*lit;
 float edge=CB2Band(.215-p.nv,.035)*smoothstep(-.2,.5,p.nl);
 c+=edge*_CBFinishShape.z*float3(.89,.94,1)*(1-p.face);
 float bright=smoothstep(.54,1.03,dot(c,float3(.24,.67,.09)));
 c*=1-bright*(.082+.054*p.hair)*(1-p.eye);
 return CB2Finish(c,s,p,.74);
}
