// Endfield 4.1. Analytic masks use bind coordinates in half-eye spans.
// x/y are fringe and temple. The remainder stays under the 4.0 rear-hair path.
float2 E41Zone(float3 p){
 float front=smoothstep(.04,.53,p.z);
 float vertical=(1-smoothstep(.54,1.73,p.y))*smoothstep(-1.18,-.38,p.y);
 float fringe=front*vertical*(1-smoothstep(1.40,1.99,abs(p.x)))*_EF41Source.z;
 float temple=smoothstep(-1.96,.18,p.z)*smoothstep(1.05,1.88,abs(p.x));
 return float2(fringe,temple*(1-fringe));
}
float E41Near(float3 wp){
 float zoom=min(1,1.73205/max(.01,abs(UNITY_MATRIX_P._m11)));
 float3 d=(wp-_WorldSpaceCameraPos)*zoom;
 return lerp(1-smoothstep(9,100,dot(d,d)),1,unity_OrthoParams.w);
}
// Adjust the existing lobe as a single bounded return rather than adding
// another independent highlight. No transparent object or second lighting pass.
float3 E41Hair(EF12Input a,float3 c,float2 shelter,float nearWeight){
 float3 p=(a.bindPos-_EF25Anchor.xyz)/max(.001,_EF25Anchor.w);
 float2 zone=E41Zone(p);
 float tip=smoothstep(.5,.99,a.contact.w);
 float f=zone.x;
 float side=zone.y;
 float3 h=E25U(a.view+a.light);
 float3 strand=E25U(a.strand);
 float along=dot(strand,h)+.065*a.normalRG.x;
 float footprint=min(.5,fwidth(along));
 float aa=saturate(footprint*4);
 float valley=saturate(.62*a.contact.z+.38*a.packed.g);
 float nl=dot(a.n,a.light);
 float facing=saturate(abs(dot(a.n,a.view)));
 float sky=smoothstep(-.36,.89,nl);
 float lobe=exp2(-along*along*lerp(40,11,aa))*(1-.46*aa);
 float pale=smoothstep(.26,.66,E25Y(a.base));
 float3 dye=a.base*exp2(_EFHair.x+_EFGrade.y)*(1+float3(.072,-.008,-.088)*_EFHair.y);
 float3 neutral=dye*lerp(.78,1.11,sky)*lerp(.65,1,pale);
 float3 polished=neutral*(1-.17*valley)+float3(.068,.066,.075)*lobe*sky*facing*_EFHair.z*_EF26Light.y;
 float weight=(.20+.51*pale)*f+.14*side;
 float3 modified=lerp(c,polished,saturate(weight*_EF41Mix.z));
 #ifdef CB_EF42
 // Compress specular band contrast in paint space. Keep scene response downstream.
 float3 base42=max(0,dye);
 float y42=E25Y(base42);
 float chroma=max(base42.r,max(base42.g,base42.b))-min(base42.r,min(base42.g,base42.b));
 float silver=pale*(1-smoothstep(.22,.41,chroma));
 float3 fibreBase=lerp(base42,y42*float3(.982,1.004,1.064),.61*silver);
 float broad=exp2(-along*along*lerp(14,6,aa))*(1-.25*aa);
 float across=dot(a.n,h);
 float sheen=lerp(.54*broad+.46*lobe,broad,.62*pale)*smoothstep(.02,.82,across);
 float lineSeed=a.uv.x*593.+a.normalRG.y*2.1+a.uv.y*4;
 float fineAA=1-smoothstep(.17,.7,fwidth(lineSeed));
 float thread=(sin(lineSeed*6.283185)+.52*sin(lineSeed*3.45575))*fineAA;
 float threadInk=clamp(a.normalRG.x,-1,1)*.021+thread*.009;
 float3 mass=fibreBase*lerp(.803,1.073,sky)*lerp(.69,1.09,pale);
 mass*=1-.083*valley+.69*threadInk;
 mass+=float3(.067,.070,.074)*sheen*(1+threadInk*6)*_EFHair.z*_EF26Light.y*(.42+.58*sky);
 float shape=saturate(.24+.56*f+.29*side);
 float amount42=saturate(shape*(.39+.61*pale)*_EF42Mix.y*_EF41Mix.z);
 modified=lerp(modified,mass,amount42);
 #endif
 #ifdef CB_EF43
 // Diffuse response from fibre tangents. Faceted normals steer only part
 // of the light; preserve the artist's darker fibres and the scene later.
 float neutral43=(1-smoothstep(.125,.31,chroma))*smoothstep(.39,.755,y42);
 float white43=neutral43*_EF43Hair.x;
 float soft43=_EF43Hair.y*_EF41Mix.z;
 float tLight=dot(strand,a.light);
 float cylinder=sqrt(saturate(1-tLight*tLight));
 float diffuse43=.755+.145*sky+.119*cylinder;
 float wrap43=saturate(.48+.52*nl);
 float ambient43=lerp(.86,1.0,E25Day());
 float density43=saturate(.69*valley+.31*(1-facing));
 float3 fibre43=fibreBase*lerp(.79,1.03,pale)*diffuse43*ambient43;
 float shade43=1-.09*density43-.06*(1-wrap43);
 float wide43=exp2(-along*along*lerp(8.,4.,aa));
 float glint43=(.72*wide43+.28*lobe)*(.31+.69*sky)*(1-.64*aa);
 float relief43=thread*.012+clamp(a.normalRG.x,-1.,1.)*.010;
 float3 spec43=float3(.061,.065,.075)*glint43*_EFHair.z*_EF26Light.y;
 float3 silk43=fibre43*(shade43+relief43)+spec43;
 float weight43=saturate(soft43*(.31+.54*pale)*(.90+.10*f));
 modified=lerp(modified,silk43,weight43);
 // Pale low-chroma fibre only. Retain shade and keep the bright end below
 // clipping; a coloured dye and near-black hair bypass silver correction.
 float yNow=E25Y(modified);
 float yMilk=lerp(yNow,.94,.55+.13*sky)*ambient43;
 float3 silver43=lerp(modified,yMilk*float3(.977,1.006,1.047),.78);
 silver43+=relief43+spec43*.25;
 modified=lerp(modified,silver43,white43);
 // Restore the scatter response lost when replacing the old diffuse lobes.
 float open43=tip*(1-.74*valley)*(1-.62*saturate(shelter.x));
 float bounce43=(.33+.24*f+.43*saturate(-dot(a.view,a.light)))*open43;
 modified+=float3(.062,.061,.067)*bounce43*_EF27Response.z*_EF25Look.z*saturate(white43+weight43);
 #endif
 float root=saturate(shelter.y);
 float accessory=saturate(shelter.x);
 float beneath=accessory*(.25+.75*smoothstep(-.83,1.4,p.y));
 float occ=(.055*root+.205*beneath+.071*valley*(.47+.53*(1-tip)))*_EF41Mix.w;
 modified*=1-saturate(occ*_EFLocks.w*_EF25Look.w)*float3(.99,1.01,.94);
 float edge=1-facing;
 float thin=tip*(.19+.81*saturate(-dot(a.view,a.light)))*(1-valley);
 modified+=float3(.058,.053,.049)*thin*(.32+.68*edge)*(.45+.55*E25Day())*_EF41Mix.y*_EF25Look.z;
 float amount=nearWeight*saturate(_EF25Tune.x*_EF25Tune.z*_EF30Light.z);
 #ifdef CB_EF43
 // Preserve low-frequency dye at portrait and medium distances.
 amount=lerp(amount,saturate(_EF25Tune.x*_EF25Tune.z*_EF30Light.z),.68*white43);
 #endif
 return lerp(c,max(0,modified),amount*step(0,a.contact.y));
}
#ifdef CB_SOFT_VEIL
UNITY_DECLARE_TEX2D_NOSAMPLER(_EF41Mask);
// Only this camera pass has a resolved face under the frontmost hair depth.
// Never alter the depth, clip threshold, eye geometry, or an opaque rear lock.
float E41Veil(VOut i,float3 p,float legacy,float feature,float tipNoise,float tipWidth
 #ifdef CB_EF43
 ,float luminance43
 #endif
 ){
 float nearWeight=E41Near(i.wp);
 float fringe=E41Zone(p).x*step(0,i.pm.y);
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float3 eye=E25U(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
 float front=smoothstep(.16,.82,dot(eye,E25U(cross(right,up))));
 float coverage=nearWeight*fringe*front*saturate(_EF25Tune.x*_EF25Tune.z*_EF30Light.z*_EF31Detail.y);
 float2 dx=ddx(i.uv.xy),dy=ddy(i.uv.xy);
 float distanceToEnd=max(0,i.pm.y);
 float taper=1-smoothstep(.0002,.015+tipWidth+.004*tipNoise,distanceToEnd);
 float result=legacy;
 UNITY_BRANCH if(coverage>.001&&_EF41Source.w>.5){
  // SampleGrad is valid even on quads straddling the head-space guard.
  float2 mask=_EF41Mask.SampleGrad(sampler_Shade,i.uv.xy,dx,dy).rg;
  float st=_EF40Detail.SampleGrad(sampler_Shade,i.uv.xy,dx,dy).r;
  float factor=_EF41Source.x>0?1-mask.r:1-mask.g;
  float sw=_EF41Source.y>0?1-mask.g:factor;
  // D.a and sw often describe the same strand. Do not stack their opacity.
  float fine=lerp(factor,sw,.19);
  float boundary=lerp(fine,1-st,_EF40Flags.y);
  float edge=1-smoothstep(.075,.54,fine);
  float eyeArea=smoothstep(.009,.122,feature);
  float density=saturate(_CBFeatureHair.x);
  float strand=saturate(fine*(.72-.20*density)+.108*boundary);
  float window=saturate(feature+eyeArea*(.072+.16*fine)*(1-density));
  float fibre=taper*(.064+.13*tipNoise)*(.4+.6*boundary);
  float alpha=saturate(strand+fibre*_EF41Mix.y)*(1-.31*edge);
  #ifdef CB_EF42
  // Keep the local mask on the eyes; retain terminal dye on exposed skin.
  float endBand=smoothstep(.48,.94,i.pm.w);
  float density42=lerp(.59,.38,endBand);
  float pass42=lerp(density42,.91,eyeArea);
  alpha=lerp(alpha,alpha*pass42,_EF42Mix.y);
  window=lerp(window,window*(.91+.09*eyeArea),_EF42Mix.y);
  #endif
  float transmission=window+(1-window)*alpha;
  float keep=saturate(_CBFeatureHair.w*1.25)*lerp(.72,1,saturate(_CBStyleSwitch.y));
  float weight=coverage*smoothstep(.015,.29,fine+.18*boundary)*keep;
  result=lerp(legacy,transmission,saturate(weight*_EF41Mix.x));
 }
 #ifdef CB_EF43
 // Interpolate transmittance toward one. Transmission and eye visibility
 // cannot decrease as the taper increases. Screen derivatives suppress
 // filament aliasing at small projected sizes.
 float loss=E43OpacityLoss(i.pm.y,i.pm.w);
 float pixelFade=1-smoothstep(.0011,.0048,fwidth(max(0,i.pm.y)));
 float fibre43=lerp(.916,1.,saturate(.48+tipNoise*pixelFade));
 float support=saturate(_EF25Tune.x*_EF25Tune.z*_EF30Light.z*_EF31Detail.y);
 float tip43=loss*fibre43*nearWeight*support*lerp(.68,1.,smoothstep(.22,.68,luminance43));
 result+=max(0,1-result)*tip43;
 #endif
 return saturate(result);
}
#endif
