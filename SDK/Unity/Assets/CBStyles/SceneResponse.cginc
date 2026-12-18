// Shared linear response. Legacy captures use the equivalent RGB-only
// blend over their existing coverage. A zero mix is an exact identity.
#ifndef CB_SCENE_RESPONSE_INCLUDED
#define CB_SCENE_RESPONSE_INCLUDED
float4 _CBSceneSky, _CBSceneFloor, _CBSceneSun, _CBSceneAxis, _CBSceneState;
float4 _CBLampPos[4], _CBLampRGB[4], _CBLampAxis[4];
float4 _CBReceiver,_CBSceneLeft,_CBSceneRight;
float CBGroundFalloff(float3 wp,float4 foot){
 float3 d=(wp-foot.xyz)*float3(4.8,9.2,4.8);
 return foot.w*exp2(-dot(d,d));
}
float3 CBSafeUnit(float3 d){return d*rsqrt(max(dot(d,d),1e-8));}
float4 CBResponse(float3 wp,float3 n,float3 v,float4 part){
 float mix=_CBSceneState.x;
 if(mix<=0)return float4(0,0,0,1);
 n=CBSafeUnit(n);v=CBSafeUnit(v);
 float3 ambient=lerp(_CBSceneFloor.rgb,_CBSceneSky.rgb,saturate(.48+.46*n.y));
 float lum=dot(ambient,float3(.23,.68,.09));
 float direct=saturate(.5+.5*dot(n,_CBSceneAxis.xyz));
 float exposure=saturate(.67*lum+_CBSceneSun.a*(.28+.61*direct));
 float rim=pow(1-saturate(abs(dot(n,v))),3);
 float open=_CBSceneState.y;
 float base=lerp(.07,.63,open)+lerp(.47,.38,open)*exposure;
 float3 sun=_CBSceneSun.rgb;
 float warm=saturate(max(sun.r,max(sun.g,sun.b))-min(sun.r,min(sun.g,sun.b)));
 float3 hue=saturate(ambient-lum+.012)*.30;
 float key=_CBSceneSun.w*direct;
 // Chromatic light replaces part of the neutral illumination, leaving
 // contrast for black textiles, skin and saturated signal lamps.
 base*=1-.38*warm*key;
 float3 add=hue+sun*(.46*warm*key+.086*rim*key);
 float3 sum=0;
 [unroll] for(int j=0;j<4;j++){
  if(j>=_CBSceneState.z)break;
  float3 ray=_CBLampPos[j].xyz-wp;
  float d=dot(ray,ray);
  float3 l=CBSafeUnit(ray);
  float fall=saturate(1-d*_CBLampPos[j].w);
  float4 axis=_CBLampAxis[j];
  float cone=axis.w<0?1:smoothstep(axis.w,lerp(axis.w,1,.60),dot(-l,axis.xyz));
  float power=_CBLampRGB[j].a*fall*fall*cone/(1+6*d*_CBLampPos[j].w);
  float facing=saturate(.27+.73*dot(n,l));
  float shine=pow(saturate(dot(n,CBSafeUnit(l+v))),lerp(24,63,part.z));
  float spec=lerp(.135,.49,part.z)*(1-.65*part.x);
  float amount=(.024+.255*facing+.086*rim*facing+spec*shine);
  sum+=_CBLampRGB[j].rgb*amount*power;
 }
 float peak=max(sum.r,max(sum.g,sum.b));
 float response=peak/(1+peak);
 add+=sum/(1+peak)*1.43;
 base*=1-.38*response;
 base*=1-.32*_CBSceneFloor.w*max(CBGroundFalloff(wp,_CBSceneLeft),CBGroundFalloff(wp,_CBSceneRight));
 // NV is still a visible-light input. The game applies gain, noise,
 // mask, phosphor and sensor coloration on its camera afterwards.
 float sensor=_CBSceneState.w;
 float nv=lerp(1.,lerp(.26,.74,open),sensor);
 base*=nv;
 add*=lerp(1.,.72,sensor);
 float4 o=float4(add,clamp(base,.022,1));
 #if defined(UNITY_COLORSPACE_GAMMA)
  o.rgb=sqrt(max(o.rgb+o.a,0))-sqrt(o.a);
  o.a=sqrt(o.a);
 #endif
 // Retain bright stylised colours outdoors. Dark adaptation is stronger
 // when the environment is black, without crushing minor ambient colours.
 mix=lerp(mix,1-(1-mix)*(1-mix),.59*(1-open)*(1-exposure));
 return lerp(float4(0,0,0,1),o,mix);
}
half4 CBScenePixel(half4 rgba,float3 wp,float3 n){
 if(_CBSceneState.x<=0)return rgba;
 float4 r=CBResponse(wp,n,UnityWorldSpaceViewDir(wp),_CBReceiver);
 #ifdef CB_EF26
 // Compress the extinction of reflected light in dim scenes. The operation
 // is multiplicative, vanishes without scene input, and leaves NVG alone.
 float3 transmission=max(0,r.a+r.rgb);
 float peak=max(transmission.r,max(transmission.g,transmission.b));
 #if defined(UNITY_COLORSPACE_GAMMA)
  float photopic=peak*peak;
 #else
  float photopic=peak;
 #endif
 float adapt=saturate(_CBSceneState.x)*(1-saturate(_CBSceneState.w))*smoothstep(.022,.14,photopic);
 // Monotone shoulder in display space. No offset or inversion at twilight.
 float lift=1+.74*adapt*(1-sqrt(saturate(photopic)));
 #if !defined(UNITY_COLORSPACE_GAMMA)
  lift*=lift;
 #endif
 rgba.rgb*=transmission*lift;
 #else
 rgba.rgb*=r.a+r.rgb;
 #endif
 return rgba;
}
#endif
