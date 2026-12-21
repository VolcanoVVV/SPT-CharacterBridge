// Display-space cel lighting. Only the authoring preview compiles both paint models.
float CBGenshinFace(float2 uv,float3 key,float nl) {
 float3 x=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 y=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float2 dir=float2(dot(key,x),dot(key,CBToneUnit(cross(x,y))));
 float radius=length(dir);
 float front=dir.y/max(.001,radius);
 float light=smoothstep(-.58,.25,.67*front+.33*nl);
 #ifdef CB_GENERATION_TWO
 if(_CBMapOptions.x>9.5)light=CB2FaceMap(uv,dir.x,front,light);
 #endif
 bool inverse=abs(_CBMapOptions.x-9)<.5;
 if(abs(_CBMapOptions.x-6)<.5 || inverse){
  float2 q=float2((dir.x<0)!=inverse ? 1-uv.x : uv.x,uv.y);
  float field=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,q).r;
  float edge=acos(clamp(front,-1,1))*.31830989;
  float w=max(.021,min(.067,fwidth(field)*.8));
  // At either pole both mirrored reads converge, even on charts with empty margins.
  float region=smoothstep(edge-w,edge+w,field);
  light=lerp(1,region,smoothstep(.04,.21,edge))*(1-smoothstep(.79,.97,edge));
 }
 return lerp(.72,light,smoothstep(.04,.24,radius));
}
float3 CBGenshinRamp(float row,float energy,float day){
 // The two-texel bands in a 256x20 lookup must not bleed into adjacent materials.
 float2 p=float2(.035+.93*saturate(energy),.05+.10*row);
 float3 night=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CBRamp,_Shade,p,0).rgb;
 float3 noon=UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_CBRamp,_Shade,p+float2(0,.5),0).rgb;
 return lerp(toPaint(night),toPaint(noon),day);
}
half3 CBGenshinPaint(CBStudioData s,float2 uv,float3 n,float3 v,float3 key,float3 strand,float lines,out float tone){
 float face=_CBPart.x,hair=_CBPart.y,eye=_CBPaintMode.y;
 bool atlas=abs(_CBMapOptions.x-8)<.5;
 bool toon=abs(_CBMapOptions.x-4)<.5 || atlas;
 float skin=max(_CBPart.w,atlas?smoothstep(.83,.94,s.mask.a):0);
 float3 base=s.albedo;
 float nl=dot(n,key),nv=saturate(abs(dot(n,v)));
 float occlusion=toon?saturate(1-2.24*s.mask.g):1-s.ao;
 float d=nl-_CBLightShape.y-.82*occlusion;
 float w=max(_CBLightShape.x,min(.22,.74*fwidth(d)));
 float lit=lerp(smoothstep(-w,w,d),saturate((d+_CBLightShape.w)/(1+_CBLightShape.w)),_CBLightShape.z);
 lit*=1-.82*occlusion;
 if(face>.5)lit=lerp(CBGenshinFace(uv,key,nl),1,eye);
 float day=1;
 float skyEnergy=0;
 #ifdef CB_STUDIO_SCENE
  if(_CBEnvSky.w>0){
   skyEnergy=.81*_CBEnvSun.w+dot(_CBEnvSky.rgb,float3(.24,.67,.09));
   day=smoothstep(.08,.63,skyEnergy);
  }
 #endif
 float3 tint=lerp(_CBShadowColor.rgb,float3(.992,.795,.744),skin);
 if(_CBMapOptions.z>.5){
  float row=floor(4*saturate(s.mask.a)+.5);
  if(atlas)row=lerp(s.mask.a<.25?4:2,3,skin);
  if(hair>.5)row=4;
  float3 ramp=CBGenshinRamp(row,.5+.5*nl,day);
  tint=lerp(tint,ramp,.88*(1-smoothstep(.95,.999,min(ramp.r,min(ramp.g,ramp.b)))));
 }
 float3 shade=lerp(base,s.shade,_CBShadowColor.a)*tint*lerp(1,_Dark,.17);
 float3 color=lerp(shade,base,lit);
 float value=dot(base,float3(.2126,.7152,.0722));
 float dye=smoothstep(.15,.67,value);
 color+=dye*skin*(1-eye)*float3(.038,.014,.019);
 float3 h=CBToneUnit(v+key);
 float nh=saturate(dot(n,h));
 float grazing=pow(1-nv,3)*saturate(.46+.72*nl);
 if(hair>.5){
  float tangent=dot(CBToneUnit(strand),h);
  float silk=exp2(-25*(tangent-.13)*(tangent-.13));
  float ribbon=toon?saturate(s.mask.b*1.21):smoothstep(.52,.77,silk)*.31;
  float shine=_CBFinishShape.x*_CBFinishShape.w;
  color+=dye*lit*shine*(.123+.165*silk)*base;
  color=lerp(color,float3(1.04,1.035,1.02),saturate(shine*4.2*ribbon*(.40+.60*lit)*(.8+.2*nh)));
 }else{
  float metal=max(_CBPart.z,toon?smoothstep(.72,.97,s.mask.r):s.metal);
  float gloss=toon?s.mask.b:1-s.roughness;
  float spec=pow(nh,max(4,_CBFinishShape.y*lerp(.58,2,gloss)));
  float sheen=lerp(spec*.21,smoothstep(.36,.55,spec),metal)*max(gloss,.62*metal);
  color+=_CBFinishShape.x*lit*sheen*(1-skin)*float3(.85,.93,1);
 }
 color+=grazing*_CBFinishShape.z*lerp(float3(.76,.88,1),float3(1,.96,.89),skin)*(1-face);
 color=lerp(color,base*(1+.025*nh),eye);
 color=lerp(dot(color,float3(.2126,.7152,.0722)).xxx,color,_CBChroma.x);
 float ink=lerp(lines,1,.46+.42*face);
 color=max(0,(color-.5)*_CBChroma.y+.5)*_CBChroma.z*ink;
 // The portrait rig adds fill after paint. Reserve headroom for the diffuse
 // colour, without dimming the painted glints or applying a second exposure at night.
 #ifdef CB_STUDIO_SCENE
  float lift=clamp(_CBRigCurve.x-1,0,.28)*saturate(_CBRigAxis.w);
  float diffuse=dye*(1-eye)*(1-smoothstep(.90,1.04,min(color.r,min(color.g,color.b))));
  color*=1-lift*diffuse*lerp(.24,.33,hair);
  // Leave space for sky irradiance and the separate grazing light in the scene pass.
  // Keep the hue of the diffuse even when the sky is much brighter than the key.
  float outdoor=smoothstep(.61,1.38,skyEnergy)*saturate(_CBEnvSky.w);
  float compensation=outdoor*diffuse*(1-.54*skin)*(.041+.053*hair+.038*grazing);
  color*=1-compensation*float3(.76,.95,1.13);
  float ambient=(1-day)*saturate(_CBEnvSky.w)*dye*(1-eye);
  color*=1+ambient*lerp(float3(.002,.008,.021),float3(.048,.003,-.043),max(hair,skin));
 #endif
 float3 excess=max(0,color-.92);
 color=min(.92,color)+excess/(1+excess*6);
 tone=lerp(.76,1,lit)*ink;
 return saturate(color+s.emission*_CBChroma.w);
}
