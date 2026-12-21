// Game-specific exposure and skin bounce. Incoming RGB is the common host transmission.
void CBEndfieldResponse(inout half4 rgba,float4 r,float3 n,float dim){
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
 float lift=1+.74*(1-dim)*adapt*(1-sqrt(saturate(photopic)));
 #if !defined(UNITY_COLORSPACE_GAMMA)
  lift*=lift;
 #endif
 rgba.rgb*=transmission*lift;
 #if defined(CB_EF43) && defined(CB_STUDIO_SCENE)
 // The painted face already contains directional shadow. Recover some
 // diffuse sky return before compositing, without lifting the black point.
 // Do not let a dim daytime key select the same extinction as midnight.
 float skin=saturate(max(_CBReceiver.x,.55*_CBReceiver.w));
 UNITY_BRANCH if(skin>0 && _CBSceneState.w<.5){
  float3 sky=CBHasSky()?TOD_SunDirection:_CBSceneAxis.xyz;
  float day=CBHasSky()?smoothstep(-.05,.27,sky.y):saturate(_CBSceneState.y);
  float energy=dot(_CBSceneSky.rgb,float3(.23,.68,.09));
  float access=max(_CBSceneState.y,smoothstep(.018,.14,_CBSceneSun.w+energy*.55));
  float back=smoothstep(.04,.81,-dot(CBSafeUnit(n),sky));
  float strength=(1-dim)*day*access*back*skin*saturate(_CBSceneState.x*1.39);
  float bounce=.91+.17*saturate(.52+dot(CBSafeUnit(n),float3(-.17,.46,.23)));
  float gain=1+strength*bounce*lerp(1.04,.18,smoothstep(.09,.61,photopic));
  float3 tint=lerp(1,float3(.99,1.015,1.043),strength);
  float3 fill=gain*tint;
  #if !defined(UNITY_COLORSPACE_GAMMA)
   fill*=fill;
  #endif
  float3 room=max(0,rgba.a-rgba.rgb);
  float3 extra=rgba.rgb*(fill-1);
  rgba.rgb+=extra*room/max(room+extra,.00001);
 }
 #endif
}
