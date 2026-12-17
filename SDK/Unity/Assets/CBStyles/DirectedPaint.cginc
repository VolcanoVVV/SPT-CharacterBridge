// Paint-space response shared by both studio passes. All inputs are material
// semantics. An absent packed map must still give usable skin, fabric and hair.
half3 CBDirectedPaint(CBStudioData s,float2 uv,float3 n,float3 v,float3 l,float3 strand,float lines,out float tone){
 float face=_CBPart.x,hair=_CBPart.y,skin=_CBPart.w,eye=_CBPaintMode.y;
 bool cel=_CBPaintMode.x<1.5;
 float3 h=CBToneUnit(v+l);
 float nl=dot(n,l),nv=saturate(abs(dot(n,v)));
 float hasMap=step(.5,_CBMapOptions.x);
 float3 albedo=s.albedo;
 float ao=lerp(1,saturate(s.mask.g),hasMap*(1-face)*(cel?1:1-hair));
 float signal=nl+(ao-.60)*(cel?.62:.23)-_CBLightShape.y;
 float width=max(fwidth(signal)*.72,_CBLightShape.x);
 float band=smoothstep(-width,width,signal);
 float diffuse=saturate((nl+_CBLightShape.w)/(1+_CBLightShape.w));
 float lit=lerp(band,diffuse,_CBLightShape.z);
 if(face>.5){
  float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
  float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
  float side=dot(l,right),front=dot(l,cross(right,up));
  // Mirror the authored distance field about the vertical UV axis.
  float softFace=smoothstep(-.46,.34,nl*.48+front*.62+.09);
  if(_CBMapOptions.x>5.5 && _CBMapOptions.x<6.5){
   float2 q=float2(side<0?1-uv.x:uv.x,uv.y);
   float field=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,q).r;
   float edge=acos(clamp(front*rsqrt(max(.001,front*front+side*side)),-1,1))*.31831;
   softFace=lerp(softFace,smoothstep(edge-.045,edge+.045,field),.76);
  }
  #ifdef CB_GENERATION_TWO
  if(_CBMapOptions.x>8.5)softFace=CB2FaceMap(uv,side,front*rsqrt(max(.001,side*side+front*front)),softFace);
  #endif
  lit=lerp(.42+.58*softFace,.98,eye);
 }
 float3 shade=lerp(albedo,s.shade,_CBShadowColor.a)*lerp(_CBShadowColor.rgb,float3(.98,.77,.76),skin)*lerp(_Dark,1,.52);
 float3 c=lerp(shade,albedo,lit);
 if(_CBMapOptions.z>.5){
  float y=cel?(floor(saturate(s.mask.a)*4+.5)*.10+.05):.5;
  float3 ramp=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(.02+.96*lit,y)).rgb);
  c*=lerp(1,clamp(ramp,.45,1.14),cel?.34:.23);
 }
 c*=lerp(1,ao,cel?.24:.14);
 float spec=saturate(dot(n,h));
 float metal=max(_CBPart.z,hasMap*(1-skin)*(1-hair)*smoothstep(.65,.99,s.mask.r));
 float gloss=lerp(.42,cel?s.mask.b:s.mask.r,hasMap);
 float shine=pow(spec,max(4,_CBFinishShape.y*lerp(.55,2.4,gloss)));
 if(cel)shine=smoothstep(.46,.53,shine)*smoothstep(.12,.45,gloss);
 float tangent=dot(CBToneUnit(strand),h);
 float silk=exp2(-62*(tangent-.15)*(tangent-.15))*(.3+.7*spec);
 float ribbon=cel?smoothstep(.45,.58,silk)*(.25+.75*s.mask.b):silk*(.15+s.mask.g);
 float rim=pow(1-nv,3)*saturate(.45+.7*nl);
 float3 coat=lerp(float3(1,.96,.94),albedo,.6);
 c+=_CBFinishShape.x*lit*(coat*lerp(shine*(.14+metal),ribbon*_CBFinishShape.w,hair))*(1-.86*skin)*(1-eye);
 c+=rim*_CBFinishShape.z*lerp(float3(.78,.87,1),coat,skin)*(1-face);
 c=lerp(c,albedo*(.97+.07*spec),eye);
 c=lerp(dot(c,float3(.2126,.7152,.0722)).xxx,c,_CBChroma.x);
 c=max(0,(c-.5)*_CBChroma.y+.5)*_CBChroma.z*lines;
 tone=lerp(.7,1,lit)*lines;
 if(!cel){
  // Soft, cool bounce in the shadow band. Protect ink, eyebrows and iris detail.
  float y=dot(albedo,float3(.22,.69,.09));
  float dye=smoothstep(.12,.69,y);
  float flesh=skin*(1-eye)*dye;
  float facing=saturate(dot(n,v));
  float roll=1-smoothstep(.10,.91,lit);
  float3 pearl=albedo*lerp(float3(.86,.86,.965),float3(1.01,1.015,1.02),lit);
  float3 cooler=lerp(c,pearl*lines,.32*flesh);
  c=lerp(c,cooler+float3(-.012,.012,.025)*dye,skin*(1-eye));
  c+=float3(.009,.021,.038)*roll*(1-skin)*dye;
  // A broad secondary highlight follows the strand, with headroom for environment lighting.
  float secondary=exp2(-21.0*(tangent+.19)*(tangent+.19));
  float strandLight=(.014+.046*secondary)*(.4+.6*facing)*saturate(.18+s.mask.g);
  float3 hairBase=albedo*lerp(float3(.675,.73,.88),float3(.966,.985,1.015),lit);
  float3 hairColor=lerp(c,hairBase*lines,.48)+float3(.78,.89,1)*strandLight;
  c=lerp(c,hairColor,hair);
  // Translucent cloth keeps its alpha and silhouette, with a cooler glancing sheen.
  float film=step(2.5,_CBMmd.x)*(1-face);
  c+=film*float3(.012,.023,.041)*(.32+.68*rim);
  float3 excess=max(0,c-.825);
  c=min(c,.825)+excess/(1+excess*2.45);
 }else{
  float3 top=max(0,c-.87);
  c=min(c,.87)+top/(1+top*5);
 }
 return saturate(c+s.emission*_CBChroma.w);
}
