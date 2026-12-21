half3 CBStudioFinish(half3 c,CBStudioData s,half3 n,half3 v,half3 key,half3 tangent){
 half3 h=normalize(v+key+half3(0,.0001,0));
 half spec=pow(saturate(dot(n,h)),max(3,_CBFinishShape.y*lerp(2,.32,s.roughness)));
 half nh=dot(tangent,h);
 half strand=pow(saturate(1-nh*nh),26)*smoothstep(.32,.90,dot(n,h));
 spec=lerp(spec,strand,_CBPart.y*_CBFinishShape.w);
 half rim=pow(1-saturate(abs(dot(n,v))),3);
 half3 f0=lerp(half3(.94,.97,1),s.albedo,s.metal);
 half gloss=s.gloss*(1-.8*s.roughness)*(1-.84*_CBPart.x);
 c+=f0*(spec*_CBFinishShape.x*(1+1.6*s.metal)*gloss+rim*_CBFinishShape.z);
 c+=half3(.05,.018,.012)*_CBPart.w*(1-saturate(dot(n,key)))*_CBLightShape.w;
 return c;
}
