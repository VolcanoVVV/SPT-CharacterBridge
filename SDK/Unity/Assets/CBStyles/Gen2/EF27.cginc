// Endfield 2.7. Reflection radiance is evaluated before the shared scene exposure.
// Contact is bind-pose, posture-independent at runtime, not a second shadow map.
float4 _EF27Response;
float3 E27Reflection(float3 studio,float3 R,float rough,float metal,float nv,float3 key){
 float blur=rough*rough;
 float facing=saturate(dot(R,key));
 float broad=exp2((facing-1)*lerp(72,5,rough));
 float fres=pow(1-nv,4);
 float3 env=studio*(.87+.09*rough)+(.22-.12*rough)*broad;
 #ifdef CB_STUDIO_SCENE
 float mix=saturate(_CBSceneState.x)*(1-saturate(_CBRigAxis.w));
 UNITY_BRANCH if(mix>.001){
  float horizon=smoothstep(-.38-.53*blur,.42+.53*blur,R.y);
  float3 sky=max(0,lerp(_CBSceneFloor.rgb,_CBSceneSky.rgb,horizon));
  float3 ambient=sqrt(saturate(sky))*(.46+.24*horizon);
  // DrawMesh / command buffer captures can have no bound probe. When present,
  // use one prefiltered mip only for reflective surfaces. Bound HDR outliers.
  UNITY_BRANCH if(rough<.72&&unity_SpecCube0_HDR.x>0){
   float mip=6*rough*(1.7-.7*rough);
   half4 raw=UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0,R,mip);
   float3 probe=max(0,DecodeHDR(raw,unity_SpecCube0_HDR));
   float confidence=smoothstep(.003,.09,E25Y(probe))*(1-smoothstep(.54,.72,rough));
   ambient=lerp(ambient,sqrt(saturate(probe/(1+probe))),confidence*(.32+.35*metal));
  }
  float3 sun=max(0,_CBSceneSun.rgb)*saturate(_CBSceneSun.w);
  float3 highlight=sun*exp2((saturate(dot(R,_CBSceneAxis.xyz))-1)*lerp(110,6,rough));
  float3 outdoor=ambient*(.62+.24*(1-rough))+.46*highlight+.14*broad;
  env=lerp(env,clamp(outdoor,.012,1.22),mix);
 }
 #endif
 env*=1+.26*fres*(1-rough);
 return max(0,lerp(studio,env,_EF27Response.x));
}
float E27Cover(float nearHit){
 return smoothstep(.012,.74,nearHit)*_EF27Response.y;
}
float3 E27Skin(EF12Input a,float3 c,float4 pm){
 float face=_EF25Layout.x==1?1:0;
 float gain=saturate(_EF25Tune.x*_EF25Tune.y)*smoothstep(.19,.58,a.base.r);
 float nl=dot(a.n,a.light);
 float nv=saturate(abs(dot(a.n,a.view)));
 float edge=1-nv;
 float wrap=smoothstep(-.64,.56,nl);
 float grazing=1-smoothstep(.06,.75,abs(nl));
 float thin=(1-smoothstep(.002,.034,pm.y))*step(.0001,pm.y);
 float scatter=saturate(-dot(a.light,a.view))*edge*edge*thin;
 float oc=E27Cover(pm.z);
 // Restrained warm red falloff at the terminator, cool returned light in shade.
 float3 t=c*lerp(float3(.941,.902,.895),float3(1.015,1.009,1.006),wrap);
 float energy=.36+.64*E25Day();
 t+=float3(.038,.014,.008)*(grazing*.68+scatter*1.14)*energy*_EF25Look.z;
 float gloss=pow(saturate(dot(a.n,E25U(a.light+a.view))),31)*wrap;
 t+=float3(1,.93,.88)*(.023*gloss+.015*edge*edge)*energy*(1-.48*face);
 t*=1-.046*smoothstep(.79,.97,E25Y(t));
 float side=saturate(edge*1.44);
 float reduction=(.027+.07*side)*(1-.39*wrap);
 t*=1-float3(.64,.93,1.13)*reduction;
 if(face>.5&&_EF25Anchor.w>.0001){
  float3 p=(a.bindPos-_EF25Anchor.xyz)/_EF25Anchor.w;
  float temple=smoothstep(.78,1.94,abs(p.x));
  float upper=smoothstep(-.77,.73,p.y);
  float turn=saturate(.5-.43*p.x*a.headLight.x);
  float shadow=(.36+.64*turn)*(.061*temple+.066*upper);
  // Warm, broad colour falloff on the round of the cheek. Fade into the neck.
  float cheek=saturate(1-abs(p.y+.58)*1.37)*smoothstep(.22,.92,abs(p.x))*(1-temple);
  t*=1-float3(.59,.96,1.17)*shadow;
  t+=float3(.017,-.005,-.011)*cheek*energy;
  t+=float3(.010,.008,.006)*wrap*(1-upper)*(1-temple);
 }
 float3 shade=lerp(c,t,_EF27Response.w);
 // With face-only hair ray hits, a closed eye or a removable accessory cannot
 // paint a dark patch on the underlying skin.
 float amount=lerp(.23,.19*_EF25Look.w,face)*oc*(1-.30*wrap);
 shade*=max(.56,1-amount*float3(.79,1,1.07));
 return max(0,lerp(c,shade,gain));
}
float3 E27Fibre(float3 c,EF12Input a,float4 pm,float breakup,float valley,float power,float fur){
 float occ=E27Cover(pm.z);
 float open=1-saturate(occ*.83+.26*valley);
 float end=smoothstep(.43,.99,pm.w);
 float edge=1-saturate(abs(dot(a.n,a.view)));
 float back=smoothstep(-.12,.88,-dot(a.view,a.light));
 float through=smoothstep(-.08,.74,-dot(a.n,a.light));
 float light=(.18+.66*back+.42*through)*(.68+.32*edge);
 // Front-lit tips return a soft bounce from the face. Stay opaque to avoid
 // changing depth, outlines or eye compositing. Fade independently of hue.
 float3 p=(a.bindPos-_EF25Anchor.xyz)/max(.0001,_EF25Anchor.w);
 float fringe=step(.001,_EF25Anchor.w)*smoothstep(.06,.67,p.z)*
    (1-smoothstep(1.5,2.25,abs(p.x)))*(1-smoothstep(.4,1.75,abs(p.y)));
 float fibre=saturate(.61+.45*a.normalRG.x+.23*(a.packed.b-.5));
 light+=fringe*(.23+.41*fibre)*(1-.6*fur);
 float3 scatter=lerp(float3(1,.83,.69),float3(.96,.95,1),smoothstep(.34,.71,E25Y(a.base)));
 c*=max(.58,1-occ*(.154+.10*valley)*(1-.36*end));
 c+=scatter*(.10+.135*E25Y(a.base))*end*open*light*power*breakup*_EF27Response.z*_EF25Look.z*(1-.56*fur);
 return c;
}
