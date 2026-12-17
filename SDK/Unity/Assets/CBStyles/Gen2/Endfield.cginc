#define CB2_FACE_CONTACT .78
// Preserve the region-specific v13 material response and embedded controls.
float3 CB2Endfield(EF12Input a,float3 c){
 float k=_EFRegion.x;
 float skin=(k==1||k==2)?1:0;
 float lit=saturate(dot(a.n,a.light)*.5+.5);
 float day=lerp(.78,a.daylight,a.scene);
 float3 sky=lerp(float3(.042,.061,.105),float3(.083,.042,.031),skin);
 float bounce=lerp(.28,1,saturate(a.n.y*.5+.5))*(1-lit);
 float3 reflected=a.base*sky*bounce*(.30+.70*day)*a.surface.z;
 if(k==4||k==5||k==9)return c;
 if(k==8){
  float tip=smoothstep(-.38,.78,dot(a.n,a.light)*.68+a.n.y*.48);
  c*=lerp(float3(.76,.82,.93),float3(1.03,1.02,1),tip);
 }
 if(k==3){
  float3 h=CBToneUnit(a.light+a.view);
  float fibre=dot(CBToneUnit(a.strand),h)-.15;
  c+=float3(.044,.051,.068)*pow(saturate(1-fibre*fibre),42)*lit*_EFHair.w;
 }
 if(k==7)c+=float3(.052,.056,.06)*CB2Band(dot(a.n,CBToneUnit(a.view+a.light))-.88,.042)*_EFPbr.y;
 float bright=smoothstep(.63,.96,EF12Y(c));
 float reserve=lerp(.024,.072,skin);
 if(k==3)reserve=.064;
 return saturate((c+reflected*a.inkVisibility)*(1-reserve*bright*(.52+.48*day)));
}
