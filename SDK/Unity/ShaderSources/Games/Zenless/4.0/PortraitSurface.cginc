   #define CB_PAINT_CAPTURE 1
   #include "Palette.cginc"
   #include "Assets/CBStyles/SceneResponse.cginc"
   #include "LilLayers.cginc"
   #include "Assets/CBStyles/LightRig.cginc"
   half _StudioGain,_Fabric,_WetResponse,_Wet,_Latex,_Weave;
   sampler2D _GlossZone,_WetZone;
   half _RainTint,_RainSpec,_RainRim,_Glint,_FilmSpec,_FiberContour,_FiberPower,_FiberShine;
   sampler2D _FabricMask;
   #include "ActorShadows.cginc"
   #include "WaterFilm.cginc"
   #include "SilkFiber.cginc"
   #define CB_H_PORTRAIT
   #include "Hosiery.cginc"
   float _CBPortraitFade;
   half4 CBOutput(half3 paint){
    #ifdef CB_WAVE25
    paint=CB25Grade(paint,_StudioGain);
    #endif
    half opacity=1-saturate(_CBPortraitFade);
    #ifdef CB_ZENLESS_STYLE
     float3 outputColor=CBZenExpose(paint*_StudioGain);
     return half4(fromPaint(saturate(outputColor))*opacity,opacity);
    #else
     #ifdef CB_EF30
     return half4(fromPaint(saturate(E30Tone(paint*_StudioGain)))*opacity,opacity);
    #else
     return half4(fromPaint(saturate(paint*_StudioGain))*opacity,opacity);
    #endif
    #endif
   }
   half4 preview(VOut i):SV_Target{
    #ifdef CB_BACK_WALL
     if(_CBMmd.x<3 || _CBRainCull!=0)discard;
    #endif
    #ifdef CB_SOFT_VEIL
     half transmission=_CBFeatureRole>5.5?CBFeatureRead(i.pos):CBTransparency(i);
     if(_CBFeatureRole<5.5)clip(transmission-.00401);
     else if(!CBFeatureLate(i))discard;
    #endif
    half3 n;
    float tone;
    #ifdef CB_EF40
    half occlusion=0;
    if(i.uv.z<=.5||_CBMmd.x>=3)occlusion=CBShadow(i.wp,i.rest.w,normalize(i.normal),_Face);
    half3 palette=surfaceLook(i,n,tone,saturate(1-occlusion));
    #else
    half3 palette=surfaceLook(i,n,tone);
    #endif
    // Facial coverage and fade remain premultiplied. Evaluate the scene once.
    UNITY_BRANCH if(Z40Receiver()){
     half4 outputFace=CBOutput(palette);
     if(_CBSceneState.x>0){
      float dim;
      float3 proxy=CBFaceReceiverNormal(_CBSceneAxis.xyz);
      float4 transfer=CBResponseBands(i.wp,proxy,proxy,float4(1,0,0,1),dim);
      outputFace.rgb*=CBFaceExposure(transfer.rgb+transfer.a,dim,_CBSceneState.w,_Z40Shape.w);
     }
     return outputFace;
    }
    // No rain beads, skin shading or hosiery on the cornea.
    UNITY_BRANCH if(i.uv.z>.5 && _CBMmd.x<3){
     #ifdef CB_STUDIO_SCENE
      palette=CBEnvironment(palette,i.wp,n,normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w)),1);
     #endif
     return CBScenePixel(CBOutput(CBRigPaint(palette,n,lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w),_StudioGain)),i.wp,n);
    }
    // Optical thickness increases at grazing angles. Preserve the original depth and coverage.
    half mask=tex2D(_FabricMask,i.uv.xy).r*_Fabric;
    half3 view=normalize(lerp(UnityWorldSpaceViewDir(i.wp),UNITY_MATRIX_V[2].xyz,unity_OrthoParams.w));
    palette=CBStyle(palette,n,view,i.uv.xy);
    half facing=saturate(abs(dot(normalize(i.normal),view)));
    // A steep first-person view grazes the entire shin. Keep the lateral contour legible.
    half lateral=dot(normalize(i.normal),UNITY_MATRIX_V[0].xyz);
    half across=sqrt(saturate(1-lateral*lateral));
    facing=lerp(facing,max(facing,across*.975),.90*smoothstep(.55,.97,abs(view.y)));
    half broad=smoothstep(.38,.995,facing);
    half soft=pow(facing,_FiberPower);
    half3 fiber=palette*lerp(saturate(_FiberContour*half3(1,.9444,1.5556)),half3(1.12,1.04,1.04),broad);
    fiber+=half3(.139,.111,.124)*soft*_FiberShine*smoothstep(.018,.155,palette.r);
    CBRegion region=CBResolve(i);
    if(_SurfaceDebug>.5 && region.mix>0)return CBOutput(CBIDColor(region.id));
    CBMoisture water=CBMoisten(i,mask,region);
    half wet=water.film;
    #if defined(CB_EF25) && !defined(CB_MATERIAL_RAIN)
     palette=E25Water(palette,n,view,E25Light(float3(.2,.72,.64),i.wp),wet);
    #endif
    UNITY_BRANCH if(_HMode==0 && _CBSilk.x>0 && _Fabric>0 && _Weave>0)
     fiber=CBSilkLayer(i,palette,fiber,view,facing,wet);
    if(_HMode==0)palette=lerp(palette,fiber,saturate(mask*_Weave));
    #ifndef CB_EF40
    half occlusion=CBShadow(i.wp,i.rest.w,normalize(i.normal),_Face);
    #endif
    #ifdef CB_ZENLESS_STYLE
     // The PMX eye already has an upper lid shadow decal.
     if(_CBZenEye>.5)occlusion*=lerp(1.,_CBZenEye<1.5?.14:.23,saturate(_CBPlay.y));
     else if(_CBPlay.x==1)occlusion*=lerp(1.,CBZenFaceContact(i.rest.xyz),saturate(_CBPlay.y));
    #endif
    #ifdef CB_DIRECTED_PAINT
     // Keep the soft contact under the fringe without a dark band across the eyes.
     if(_CBPaintMode.x>1.5)occlusion*=lerp(.83,lerp(.23,.075,_CBPaintMode.y),_CBPart.x);
     else if(_CBPaintMode.x>.5)occlusion*=lerp(lerp(.48,.32,_CBPart.y),lerp(.085,.025,_CBPaintMode.y),_CBPart.x);
    #endif
    // A cooler cloth shade and a softer rose tint on skin, before specular.
    #ifdef CB_GENERATION_TWO
     occlusion=CB2Contact(occlusion,i);
    #endif
    #ifdef CB_EF40
    // Some direct energy has already been occluded in E40Material.
    occlusion*=1-.29*_EF40Mix.x*saturate(_EF25Tune.x*_EF25Tune.w*_EFGrade.x);
    #endif
    palette=CBWaveFace(i,palette,_CBSelfLight,occlusion);
    if(_CBWaveShape.x<.5){
     half3 shadowed=palette*(1-occlusion*lerp(half3(.94,1,.90),half3(.72,1,.96),_Face));
     #ifdef CB_EF_STYLE
      shadowed=lerp(shadowed,EF12Contact(palette,occlusion),saturate(_EFGrade.x));
     #endif
     #ifdef CB_EF28
      // Soft, channel-dependent absorption for an external blocker. Avoid
      // driving blue to zero at high settings on already warm complexions.
      if(_EF25Layout.x==2&&occlusion>.11){
       float amount=saturate(occlusion*_EFLight.x);
       float strong=smoothstep(.11,.39,amount);
       float weight=E28Weight()*saturate(_EF28Skin.x)*saturate(_EFGrade.x);
       float3 covered=palette*exp2(-amount*float3(1.82,2.52,2.92));
       #ifdef CB_EF31
       float pigment=smoothstep(.018,.085,palette.r-palette.b);
       float softCast=saturate(_EF31Detail.z*_EF30Material.y)*pigment;
       float penumbra=4*amount*(1-amount);
       float3 returnLight=float3(.009,.014,.025)+float3(.006,.005,.007)*penumbra;
       covered+=palette*returnLight*softCast*smoothstep(.07,.32,amount);
       #endif
       shadowed=lerp(shadowed,covered,strong*weight);
      }
     #endif
     palette=shadowed;
    }
    half film=_Latex;
    UNITY_BRANCH if(film>0)film*=tex2D(_GlossZone,i.uv.xy).r;
    UNITY_BRANCH if(film>.001){
     half3 N=normalize(i.normal);
     half3 H=normalize(view+UNITY_MATRIX_V[1].xyz*.54-UNITY_MATRIX_V[0].xyz*.33);
     half nh=saturate(abs(dot(N,H)));
     half rim=1-facing;rim= rim*rim*rim;
     half lobe=pow(nh,_Glint);
     half shine=film*(lobe*lobe*_FilmSpec+rim*.18);
     palette=palette*(1-.07*film)+half3(.91,.96,1)*shine;
    }
    float opacity;
    opacity=1;
    if(region.mix>0)palette=CBHybrid(palette,i,n,view,occlusion,region);
    else palette=CBSubstrate(palette,i,n,view,occlusion,opacity);
    UNITY_BRANCH if(_HMode>0 && i.uv.z==0)
     palette=CBHosiery(palette,i,n,view,tone,occlusion,mask*_Weave,water);
    UNITY_BRANCH if(water.liquid>.0001)
     palette=CBFilm(palette,i,n,view,water,occlusion,opacity);
    #ifdef CB_SOFT_VEIL
     #ifdef CB_EF30
      // Restrict transmission to the existing late hair pass and the
      // feature mask. No depth holes on opaque hair or on unrelated layers.
      if(_EF25Layout.x==3&&_CBFeatureRole>5.5){
       float tip=smoothstep(.63,1,i.pm.w);
       float narrow=1-smoothstep(.12,.46,fwidth(i.uv.x)*270);
       transmission=saturate(transmission*(1+.28*tip*narrow*_EF30Light.z*_EF25Tune.x));
       #ifdef CB_EF31
       // Only the existing late bangs pass has valid skin underneath.
       // Keep its depth. Fade the terminal region per lock, never the scalp.
       float3 p=(i.rest.xyz-_EF25Anchor.xyz)/max(.0001,_EF25Anchor.w);
       float front=step(.0001,_EF25Anchor.w)*smoothstep(.16,.62,p.z)*(1-smoothstep(1.55,2.26,abs(p.x)));
       front*=1-smoothstep(.34,1.26,abs(p.y));
       float2 q=float2(211*i.uv.x+1.1*i.uv.y,9*i.uv.y);
       float detail=1-smoothstep(.29,1.32,fwidth(q.x));
       float fibre=E30Grain(q)*detail;
       float endDistance=max(0,i.pm.y);
       float tipWidth=max(.00035,min(.002,fwidth(endDistance)));
       float taper=(1-smoothstep(.0001,.009+tipWidth+.004*fibre,endDistance))*smoothstep(.34,.91,i.pm.w);
       front*=step(0,i.pm.y);
       float hairY=E25Y(palette);
       float tint=lerp(.66,1,smoothstep(.20,.73,hairY));
       float amount=front*taper*tint*(.64+.43*fibre)*saturate(_EF31Detail.y*_EF30Light.z*_EF25Tune.x*_EF25Tune.z);
       #ifdef CB_EF41
       transmission=E41Veil(i,p,transmission+amount*(1-transmission),transmission,fibre,tipWidth
       #ifdef CB_EF43
       ,hairY
       #endif
       );
       #else
       transmission+=amount*(1-transmission);
       #endif
       #endif
      }
     #endif
     opacity*=1-transmission;
    #endif
    half a=CBMmdOpacity(i.uv.xy,normalize(i.normal),view,opacity);
    #ifdef CB_EF31
     if(_EF31Fibre<-.5){
      float edge=smoothstep(.00025,.0075,max(0,i.pm.y));
      a*=lerp(1,lerp(.028,.34,edge),saturate(_EF31Detail.y*_EF30Light.z));
     }
    #endif
    #ifdef CB_BACK_WALL
     if(_CBMmd.x==4)a*=.5;
    #endif
    #ifdef CB_STUDIO_SCENE
     float faceSkin=step(.5,_CBWaveShape.x)*(1-step(1.5,_CBWaveShape.x));
     float preserve=_CBPart.x*(1-faceSkin);
     #ifdef CB_EF_STYLE
      preserve=lerp(preserve,_EFLight.w,saturate(_EFGrade.x));
     #endif
     palette=CBReceiveEnvironment(palette,i.wp,n,view,_CBPart.x,preserve);
    #endif
    #ifdef CB_EF43
    E43EyeLayers(i,view,palette,a);
    #endif
    return CBScenePixel(CBOutput(CBRigPaint(palette,n,view,_StudioGain)),i.wp,n)*a;
   }
