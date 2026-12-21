// A directional map is an explicit layout. A generated two-sided map
// or a model without a face texture keeps the chart / normal fallback.
float3 EF50Skin(EF12Input a,EFKey k,float vis,inout float3 n){
 float face=(_EFRegion.x==1);
 float nl=dot(n,k.dir);
 float2 light=a.headLight*rsqrt(max(dot(a.headLight,a.headLight),1e-5));
 float2 uv=a.uv;
 float4 mask=float4(1,.16,.5,.4);
 if(face>.5 && _EF50Input.z>.5)mask=UNITY_SAMPLE_TEX2D_SAMPLER(_EF50Mask,_Shade,uv);
 if(face>.5 && _EF50Input.y>.5){
  float side=light.x>=0?1:-1;
  float2 projected=float2(.5+side*(uv.x-.5),uv.y);
  float4 sdf=UNITY_SAMPLE_TEX2D_SAMPLER(_CBPacked,_Shade,projected);
  float threshold=.5*(sdf.x+sdf.y);
  float width=.045+.14*_EFLight.y+min(.08,fwidth(threshold));
  float edge=.5-.5*light.y+_EFSkin.w;
  float lit=smoothstep(edge-width,edge+width,threshold);
  float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
  float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
  float dx=side*(2*sdf.b-1);
  float3 drawn=E25U(dx*right+(1-abs(dx))*cross(right,up));
  n=E25U(lerp(n,drawn,.48*(1-mask.g)));
  nl=lerp(2*lit-1,nl,saturate(mask.g));
 }else if(face>.5&&_EFRegion.y==6){
  nl=1-2*EF12Field(a.packed.rgb,a.headLight,_EFSkin.w,.055);
 }else if(face>.5&&_EFRegion.y>8.5){
  nl=2*CB2FaceMap(uv,light.x,light.y,.5+.5*nl)-1;
 }else if(face>.5&&_EF25Layout.z>1.5&&_EF25Anchor.w>.001){
  float2 pos=(a.bindPos.xy-_EF25Anchor.xy)/_EF25Anchor.w;
  float2 pair=UNITY_SAMPLE_TEX2D(_EF25Chart,saturate(.5+pos/6)).rg;
  nl=lerp(nl,1-2*E30FaceField(pair,a.headLight,.065),smoothstep(.6,.94,pair.r+pair.g));
 }
 float4 ramp=EF50Ramp(nl);
 float lightMix=saturate(.72*ramp.a+.28*smoothstep(-.47,.72,nl));
 float3 shade=lerp(float3(.79,.64,.68),float3(.88,.745,.79),face);
 float3 col=a.base*lerp(shade,1,lightMix)*lerp(1,clamp(ramp.rgb,.75,1.25),.28);
 float fres=pow(1-saturate(abs(dot(n,a.view))),3);
 float pigment=smoothstep(.16,.58,E25Y(a.base));
 float spec=pow(saturate(dot(n,E25U(a.view+k.dir))),24);
 float3 scatter=float3(1,.54,.39)*fres*(1-lightMix)*_EF28Skin.w;
 col+=pigment*vis*(.114*mask.b*scatter+.032*spec*mask.a+.017*mask.r*fres);
 if(face>.5&&_EF25Anchor.w>.001){
  float2 pos=(a.bindPos.xy-_EF25Anchor.xy)/_EF25Anchor.w;
  float cheek=exp2(-dot(float2(abs(pos.x)-.92,pos.y+.48)*float2(4,9),float2(abs(pos.x)-.92,pos.y+.48)));
  float mouth=(1-smoothstep(.28,.6,abs(pos.x)))*smoothstep(.95,1.26,-pos.y)*(1-smoothstep(1.61,1.82,-pos.y));
  float lip=_EF40Flags.y>.5?UNITY_SAMPLE_TEX2D_SAMPLER(_EF40Detail,_Shade,uv).r:0;
  float3 blush=float3(.018,-.012,-.008)*cheek;
  col+=pigment*(blush+mouth*lip*float3(.095,.077,.066)*(.41+.59*k.daylight));
  col+=pigment*float3(.018,.021,.026)*lightMix;
 }
 if(_EF50Input.w>.5){
  float2 offset=float2(dot(a.view,CBWaveUnit(_CBFaceAxisX,float3(1,0,0))),dot(a.view,CBWaveUnit(_CBFaceAxisY,float3(0,1,0))));
  col+=.058*vis*lightMix*UNITY_SAMPLE_TEX2D_SAMPLER(_EF50Highlight,_Shade,saturate(uv+.013*offset)).rgb;
 }
 if(_EF40Flags.z>.5){
  float3 lut=E40Grade(saturate(col));
  col+=.25*clamp((lut-E25Y(lut))-(col-E25Y(col)),-.12,.12)*pigment;
 }
 return col;
}
