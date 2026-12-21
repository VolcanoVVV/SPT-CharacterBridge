// CharacterBridge, Built-in. xyzw: mix, signed anisotropy, weave, stretch response.
float4 _CBSilk;
float CBSilkStretch(VOut i) {
 // Compare the two tangent-plane metrics. The singular value ratio ignores
 // uniform model scale, perspective foreshortening and rigid bone rotations.
 float3 a=ddx(i.rest.xyz)*1000, b=ddy(i.rest.xyz)*1000;
 float3 c=ddx(i.wp)*1000, d=ddy(i.wp)*1000;
 float3 ab=cross(a,b), cd=cross(c,d);
 float area=sqrt(dot(ab,ab)*dot(cd,cd));
 float tr=dot(a,a)*dot(d,d)+dot(b,b)*dot(c,c)-2*dot(a,b)*dot(c,d);
 float ratio=tr/max(2*area,1e-7);
 return smoothstep(1.002,1.052,ratio)*step(1e-5,area)*step(.5,i.rest.w);
}
half3 CBSilkLayer(VOut i,half3 baseColor,half3 oldFiber,float3 view,float facing,float wet){
 float3 n=normalize(i.normal);
 float3 t=i.t-n*dot(i.t,n);
 float t2=dot(t,t);
 t*=rsqrt(max(t2,1e-6));
 float3 b=cross(n,t);
 // Match the portrait key. In this pass Unity does not guarantee a main light.
 float3 key=normalize(UNITY_MATRIX_V[2].xyz+UNITY_MATRIX_V[1].xyz*.78-UNITY_MATRIX_V[0].xyz*.57);
 float3 h=view+key;
 h*=rsqrt(max(dot(h,h),1e-5));
 float2 slope=float2(dot(t,h),dot(b,h));
 float aniso=clamp(_CBSilk.y,-1,1);
 float2 width=float2(.36,.36)*exp2(float2(-aniso,aniso)*1.25);
 float2 uv=i.uv.xy*480;
 float2 filter=1-smoothstep(.18,.48,fwidth(uv));
 float2 threads=cos(6.283185*uv)*filter;
 float weave=dot(threads,float2(.65,.35))*_CBSilk.z;
 float strain=CBSilkStretch(i)*_CBSilk.w;
 float lobe=exp2(-2.4*dot(slope/width,slope/width))*saturate(dot(n,h)*4);
 float3 fabric=oldFiber*(1+.055*weave);
 // Keep the opaque depth and tint. Tension only softens the dyed layer.
 fabric=lerp(fabric,baseColor*float3(1.16,1.07,1.025),.36*strain*facing);
 float gloss=lobe*(1+.18*weave)*(1-.65*wet)*smoothstep(.02,.13,baseColor.r);
 return lerp(oldFiber,fabric+float3(.115,.110,.134)*gloss*_FiberShine,
             saturate(_CBSilk.x)*step(.0001,t2));
}
