#define CB2_FACE_CONTACT .62
float3 CB2Game(CBStudioData s,CB2Pixel p,out float tone){
 // Keep authored 10-row ramp addressing and face SDF. Filter secondary
 // reflected light by hemisphere and local material identity.
 float3 c=CBGenshinPaint(s,p.uv,p.n,p.v,p.l,p.strand,p.lines,tone);
 float shade=1-CB2Band(p.nl-_CBLightShape.y,.13);
 float3 fill=lerp(float3(.028,.041,.078),float3(.072,.042,.024),p.skin);
 c+=s.albedo*fill*shade*(.3+.7*p.day)*s.ao*(1-p.eye);
 float gleam=CB2Band(p.nh-.90,.024)*p.metal;
 return saturate(c+_CBFinishShape.x*gleam*float3(.20,.19,.16));
}
