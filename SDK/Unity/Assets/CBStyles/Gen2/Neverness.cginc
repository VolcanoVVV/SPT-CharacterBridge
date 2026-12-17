#define CB2_FACE_CONTACT .55
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 float3 c=CBDirectedPaint(s,p.uv,p.n,p.v,p.l,p.strand,p.lines,tone);
 float fabric=(1-p.skin)*(1-p.hair)*(1-p.metal);
 float silk=CB2Ribbon(p,.16,48)*(.22+.78*CB2Rim(p));
 return saturate(c+float3(.84,.91,1)*_CBFinishShape.x*silk*fabric*s.gloss*.45);
}
