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
    half opacity=1-saturate(_CBPortraitFade);
    #ifdef CB_ZENLESS_STYLE
     float3 outputColor=CBZenExpose(paint*_StudioGain);
     return half4(fromPaint(saturate(outputColor))*opacity,opacity);
    #else
     return half4(fromPaint(saturate(paint*_StudioGain))*opacity,opacity);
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
    half3 palette=surfaceLook(i,n,tone);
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
    UNITY_BRANCH if(_HMode==0 && _CBSilk.x>0 && _Fabric>0 && _Weave>0)
     fiber=CBSilkLayer(i,palette,fiber,view,facing,wet);
    if(_HMode==0)palette=lerp(palette,fiber,saturate(mask*_Weave));
    half occlusion=CBShadow(i.wp,i.rest.w,normalize(i.normal),_Face);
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
    palette=CBWaveFace(i,palette,_CBSelfLight,occlusion);
    if(_CBWaveShape.x<.5){
     half3 shadowed=palette*(1-occlusion*lerp(half3(.94,1,.90),half3(.72,1,.96),_Face));
     #ifdef CB_EF_STYLE
      shadowed=lerp(shadowed,EF12Contact(palette,occlusion),saturate(_EFGrade.x));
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
     opacity*=1-transmission;
    #endif
    half a=CBMmdOpacity(i.uv.xy,normalize(i.normal),view,opacity);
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
    return CBScenePixel(CBOutput(CBRigPaint(palette,n,view,_StudioGain)),i.wp,n)*a;
   }
