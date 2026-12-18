#define CB2_FACE_CONTACT .34
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float lit;
 #ifdef CB_WAVE25
 float4 data=CB25Data(p.uv);
 s.ao*=lerp(1,data.g,saturate(_CB25Art.x)*.38);
 s.gloss*=data.b;
 #endif
 // WaveFace will draw the moving facial planes. Keep their underlying skin
 // close to the neck under the same light, without a second nose shadow.
 float3 c=CB2Diffuse(s,p,float3(.945,.777,.764),.65,0,tone,lit);
 float skin=p.skin*(1-p.eye);
 c*=lerp(1,float3(1.013,.989,.954),skin*(.42+.58*p.day));
 c+=s.albedo*float3(.028,.006,.002)*skin*(1-lit);
 if(p.hair>.5){
  float silk=CB2Ribbon(p,-.19,58)*.52+CB2Ribbon(p,.08,19)*.48;
  float3 keyDye=lerp(float3(.84,.89,1),float3(1,.966,.955),p.day);
  c+=keyDye*silk*_CBFinishShape.x*_CBFinishShape.w*(.155+.246*lit)*s.gloss;
  float edge=CB2Rim(p)*_CBFinishShape.z;
  #ifdef CB_WAVE25
  edge*=data.a;
  #endif
  c+=float3(.85,.94,1)*edge;
 }else c+=CB2Sheen(s,p,lit,0,24);
 if(p.metal>.5){
  float band=CB2Band(abs(dot(reflect(-p.v,p.n),p.l))-.74,.05);
  c+=s.albedo*band*p.metal*_CBFinishShape.x*.41;
 }
 #ifdef CB_WAVE25
 c=CB25Bands(c,lit,p.day,data);
 #endif
 // Keep artwork in the iris, including dark pupils, out of the skin grade.
 if(_CBWaveTone.x>0)c=CBWaveGrade(c,p.n,p.l,_CBPart,p.eye,1-p.day);
 c=lerp(c,s.albedo*(.94+.06*p.day),p.eye);
 // Reserve headroom for the capture light on high-key hair/skin.
 float peak=max(c.x,max(c.y,c.z));
 float hot=smoothstep(.55,1.12,peak)*(.45+.55*p.day)*(1-p.eye);
 c*=1-hot*(.069+.054*p.hair+.009*skin);
 return CB2Finish(c,s,p,.747);
}
