float3 EF50Material(EF12Input a,EFKey k,float vis,float kind){
 float3 n=a.n;
 float3 v=a.view;
 float3 h=E25U(v+k.dir);
 float nl=dot(n,k.dir);
 float nh=saturate(dot(n,h));
 float nv=saturate(abs(dot(n,v)));
 float facing=saturate(nl*.67+.33);
 float4 ramp=EF50Ramp(nl);
 float layer=_EF50Flags.x;
 float f=_EF25Layout.y;
 if(layer<.5){
  if(kind==8||f==8)layer=5;
  else if(f==5||f==6)layer=3;
  else if(f==2||f==4||f==7)layer=4;
  else if(f==10)layer=7;
  else if(kind==7||f==3)layer=2;
  else layer=1;
 }
 if(layer==7)return a.base;
 float metal=layer==2?max(.75,a.surface.x):a.surface.x;
 float rough=clamp(a.surface.y,.09,.93);
 float specLevel=.4;
 if(_EF40Flags.x>.5&&_CBMapOptions.x==3){
  metal=a.packed.r;specLevel=a.packed.g;rough=clamp(1-a.packed.a,.09,.93);
  vis*=lerp(.48,1,a.packed.b);
 }
 float edge=pow(1-nv,4);
 float3 diffuse=a.base*lerp(.61,1.04,.57*ramp.a+.43*facing)*lerp(1,clamp(ramp.rgb,.6,1.34),.28);
 float a2=max(.008,rough*rough*rough*rough);
 float d=1-nh*nh*(1-a2);
 float lobe=min(2.1,.14*a2/(d*d+.0005))*facing;
 float3 f0=lerp(.012+.055*specLevel,a.base,metal);
 float3 reflected=lerp(float3(.24,.18,.17),float3(.83,.91,1),saturate(.5+.5*reflect(-v,n).y));
 float3 env=reflected*E40Env(nv,rough,f0)*(.17+.25*k.daylight);
 float3 band=1;
 if(_EF50Flags.z>.5)band=lerp(1,E40Spec(float2(saturate(lobe),nv)),.66);
 float3 highlight=env+band*f0*lobe;
 float toe=1-smoothstep(.14,.56,E25Y(a.base));
 float3 body=diffuse*(1-.74*metal)*(1-.28*toe)*lerp(.67,1,vis);
 if(_EF40Flags.x>.5&&_EF50Flags.y>.5&&_EF50Flags.z>.5){
  // Use the artist's card reflection as a second, view-dependent source
  // only where both ramps and the industrial layout have been verified.
  E40Material(a,reflected,a.base,rough,metal,nv,vis,vis,body,highlight);
 }
 float tangent=dot(E25U(a.strand),h);
 if(layer==3){
  float thread=exp2(-47*tangent*tangent)*(.18+.82*facing);
  highlight+=thread*(.073+.116*edge)*(.7+.3*a.base);
 }else if(layer==4||layer==6){
  float fres=.04+.96*edge;
  float coat=layer==6?1:.57;
  body*=1-fres*coat*.68;
  highlight+=coat*(.47*pow(nh,112)*facing+reflected*fres*.62);
  if(layer==6)body=lerp(body,reflected*(.32+.27*edge),.33);
 }else if(layer==5){
  float nap=_EF40Flags.w>.5?E40Pile(a.bindPos):.52;
  float fibre=exp2(-17*tangent*tangent);
  body*=.90+.15*nap;
  highlight=.18*highlight+(.04+.13*edge)*(.37+.63*fibre)*(.49+.51*nap)*(.52+.48*a.base);
 }else if(layer==1)highlight+=edge*(.054-.04*metal)*a.base;
 return body+highlight*vis*_EF50Mix.z*_EF25Tune.w*_EFPbr.y;
}
