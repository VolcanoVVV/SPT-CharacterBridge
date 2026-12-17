struct CB2Pixel {
 float3 n,v,l,h,strand;
 float2 uv;
 float nl,nv,nh,skin,eye,face,hair,metal,lines,day;
};
float CB2Band(float d,float w){
 float width=max(.009,max(w,min(.18,fwidth(d)*.65)));
 return smoothstep(-width,width,d);
}
float CB2Head(CB2Pixel p,float baseLight){
 float3 right=CBWaveUnit(_CBFaceAxisX,UnityObjectToWorldDir(float3(1,0,0)));
 float3 up=CBWaveUnit(_CBFaceAxisY,UnityObjectToWorldDir(float3(0,1,0)));
 float2 a=float2(dot(right,p.l),dot(CBToneUnit(cross(right,up)),p.l));
 float len=length(a);
 a/=max(.0001,len);
 float lit=smoothstep(-.72,.57,a.y*.78+p.nl*.22);
 if(abs(_CBMapOptions.x-6)<.5||_CBMapOptions.x>8.5)lit=CB2FaceMap(p.uv,a.x,a.y,lit);
 return lerp(baseLight,lit,smoothstep(.04,.24,len));
}
float CB2Ribbon(CB2Pixel p,float offset,float tightness){
 float d=dot(p.strand,p.h)+offset;
 return pow(saturate(1-d*d),tightness)*smoothstep(.2,.87,p.nh);
}
float CB2Rim(CB2Pixel p){
 float edge=1-p.nv;
 return edge*edge*edge*smoothstep(-.62,.55,p.nl);
}
float3 CB2Finish(float3 c,CBStudioData s,CB2Pixel p,float shoulder){
 float y=dot(c,float3(.2126,.7152,.0722));
 c=lerp(y.xxx,c,_CBChroma.x);
 c=max(0,(c-.5)*_CBChroma.y+.5)*_CBChroma.z*p.lines;
 float3 high=max(0,c-shoulder);
 c=min(c,shoulder)+high/(1+high/max(.045,1-shoulder));
 return saturate(c+s.emission*_CBChroma.w);
}
// Artist controls retain the same units as generation one. Colour stays in
// paint space until the common exposure, atmosphere and premultiplied passes.
float3 CB2Diffuse(CBStudioData s,CB2Pixel p,float3 shadeDye,float steps,float faceRelief,out float tone,out float lit){
 float d=p.nl-_CBLightShape.y-(1-s.ao)*.56;
 float w=_CBLightShape.x;
 float bands=CB2Band(d,w);
 bands=lerp(bands,.28*CB2Band(d+.38,w*.72)+.72*CB2Band(d-.025,w*.8),steps);
 float diffuse=saturate((d+_CBLightShape.w)/(1+_CBLightShape.w));
 lit=lerp(bands,diffuse,_CBLightShape.z);
 if(p.face>.5)lit=lerp(.78,CB2Head(p,lit),faceRelief);
 lit=lerp(lit,.93,p.eye);
 float ao=lerp(.62,1,s.ao);
 float3 tint=lerp(_CBShadowColor.rgb,shadeDye,p.skin);
 float3 shade=lerp(s.albedo,s.shade,_CBShadowColor.a)*tint*_Dark;
 float3 c=lerp(shade,s.albedo,lit)*ao;
 if(_CBMapOptions.z>.5){
  float3 tintMap=toPaint(UNITY_SAMPLE_TEX2D_SAMPLER(_CBRamp,_Shade,float2(clamp(lit,.01,.99),.5)).rgb);
  c*=lerp(1,tintMap,.72);
 }
 tone=lerp(.66*_Dark,1,lit)*ao*p.lines;
 return c;
}
float3 CB2Sheen(CBStudioData s,CB2Pixel p,float lit,float shift,float sharpness){
 float gloss=lerp(.18,1,1-s.roughness)*s.gloss;
 float power=max(3,_CBFinishShape.y*lerp(.5,2,gloss));
 float shine=pow(p.nh,power);
 if(p.hair>.5)shine=lerp(shine,CB2Ribbon(p,shift,sharpness),_CBFinishShape.w);
 float3 spec=lerp(float3(.94,.97,1),s.albedo,p.metal)*shine*gloss*(.38+.62*lit);
 return spec*_CBFinishShape.x*(1+1.8*p.metal)*(1-.83*p.skin)
  +CB2Rim(p)*_CBFinishShape.z*(1-.78*p.skin);
}
