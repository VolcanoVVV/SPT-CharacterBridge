// Shared linear response. Legacy captures use the equivalent RGB-only
// blend over their existing coverage. A zero mix is an exact identity.
#ifndef CB_SCENE_RESPONSE_INCLUDED
#define CB_SCENE_RESPONSE_INCLUDED
float _CBSceneVisibility; // Minimum diffuse response, before display transfer and contact.
float4 _CBSceneSky, _CBSceneFloor, _CBSceneSun, _CBSceneAxis, _CBSceneState;
float4 _CBLampPos[4], _CBLampRGB[4], _CBLampAxis[4];
float4 _CBReceiver,_CBSceneLeft,_CBSceneRight;
float CBGroundFalloff(float3 wp,float4 foot){
 float3 d=(wp-foot.xyz)*float3(4.8,9.2,4.8);
 return foot.w*exp2(-dot(d,d));
}
float3 CBSafeUnit(float3 d){return d*rsqrt(max(dot(d,d),1e-8));}
// Linear RGB transmittance for the painted layer. The low-light path
// remains multiplicative. A lamp affects only pixels reached by its cone.
// Never interpolate toward white using the scene mix in the absence of light.
float4 CBResponseBands(float3 wp,float3 n,float3 v,float4 part,out float dim){
 dim=0;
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
 float3 local=0;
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
  float3 lamp=_CBLampRGB[j].rgb*power;
  sum+=lamp*amount;
  // Keep the shape of a flashlight on the receiver. A wrap term softens
  // terminators on painted faces without lifting the far side of the mesh.
  float diffuse=smoothstep(-.18,1.,dot(n,l));
  local+=lamp*(.31*diffuse+.075*facing+spec*shine*diffuse);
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
 float4 bright=lerp(float4(0,0,0,1),o,mix);
 // Only the available sky and the actual solar flux set the day curve.
 // Avoid treating a moon or torch as a daylight source. Retain the previous
 // daylight response at the overcast calibration point and above.
 float3 solar=max(0,sun)*saturate(_CBSceneSun.w);
 float field=dot(max(0,_CBSceneSky.rgb)+solar,float3(.23,.68,.09));
 float noon=max(saturate(_CBSceneAxis.w),open);
 dim=1-max(smoothstep(.14,.56,field),noon*smoothstep(.025,.112,field));
 UNITY_BRANCH if(dim<=0)return bright;
 float face=saturate(max(part.x,.56*part.w));
 float wrap=lerp(direct*direct,.34+.66*direct,face);
 float3 incident=max(0,ambient)*(.51+.065*face)+solar*(.094+.55*wrap);
 // Bounded highlight shoulder, independent of the diffuse sky.
 float hot=max(local.r,max(local.g,local.b));
 local*=1/(1+.84*hot);
 float ground=1-.32*_CBSceneFloor.w*max(CBGroundFalloff(wp,_CBSceneLeft),CBGroundFalloff(wp,_CBSceneRight));
 // A square-root display transfer on its own markedly overexposes tiny
 // inputs. Roll off weak ambient/directional signals before that transfer.
 // The beam is already attenuated by distance, angle and the surface normal.
 // Preserve authored black, face contrast and the direction of weak coloured
 // light. Only fill missing diffuse energy. Keep the solar/day blend untouched.
 float minimum=_CBSceneVisibility*(1-sensor)*(.91+.11*face+.09*n.y);
 float value=dot(incident,float3(.23,.68,.09));
 incident+=max(0,minimum-value)*float3(.97,1.,1.04);
 float3 night=(incident*incident+local)*ground*lerp(1.,.72,sensor);
 // Keep low-contrast dyes separable while leaving outlines, ink, and
 // authored black at zero. NV gain belongs to the host camera.
 night*=lerp(1.,1.18-.24*saturate(_CBSceneState.x),1-sensor);
 #if defined(UNITY_COLORSPACE_GAMMA)
  night=sqrt(max(0,night));
 #endif
 return lerp(bright,float4(night,0),dim);
}
float4 CBResponse(float3 wp,float3 n,float3 v,float4 part){
 float dim;
 return CBResponseBands(wp,n,v,part,dim);
}
// Outline, flyaway and contact paint are separate draws after body colour.
// Preserve their original opacity and daytime hue. They carry no emission.
half4 CBSceneInk(half4 ink,float3 wp,float3 n){
 if(_CBSceneState.x<=0)return ink;
 float dim;
 float4 r=CBResponseBands(wp,n,UnityWorldSpaceViewDir(wp),0,dim);
 ink.rgb*=lerp(1,saturate(r.a+r.rgb),dim);
 return ink;
}
#if defined(CB_EF26) && !defined(CB_SHARED_LIGHT_ONLY)
 #include "Gen2/EFSceneResponse.cginc"
#endif
half4 CBScenePixel(half4 rgba,float3 wp,float3 n){
 if(_CBSceneState.x<=0)return rgba;
 float dim;
 float4 r=CBResponseBands(wp,n,UnityWorldSpaceViewDir(wp),_CBReceiver,dim);
 // Rotate contrast around the painted midtone, never around an absolute
 // display pedestal. Do this on straight colour and preserve coverage.
 float3 paint=rgba.rgb/max(.0001,rgba.a);
 float tone=saturate(dot(paint,float3(.23,.68,.09)));
 #if !defined(UNITY_COLORSPACE_GAMMA)
  tone=sqrt(tone);
 #endif
 float skinWeight=saturate(max(_CBReceiver.x,.56*_CBReceiver.w));
 float shape=lerp(-.07,.09,skinWeight)+.10*(.46-tone);
 shape-=.065*saturate(_CBReceiver.y+.5*_CBReceiver.z)*smoothstep(.45,.95,tone);
 float ratio=1+shape*dim*(1-saturate(_CBSceneState.w));
 #if !defined(UNITY_COLORSPACE_GAMMA)
  ratio*=ratio;
 #endif
 rgba.rgb*=ratio;
 #if defined(CB_EF26) && !defined(CB_SHARED_LIGHT_ONLY)
 CBEndfieldResponse(rgba,r,n,dim);
 #else
 rgba.rgb*=r.a+r.rgb;
 #endif
 return rgba;
}
#endif

