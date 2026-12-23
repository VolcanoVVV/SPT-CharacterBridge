using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace CharacterBridge {


// The normal Toon draw owns depth and is always available as the fallback.
// Only the second draw is restricted by depth and composited after effects.
public sealed partial class Portrait : IDisposable {
 // 0: normal Toon outside a capture. 1: legacy or host. 2: verified float COLOR.
 static readonly int RestMode=Shader.PropertyToID("_CBRestMode");
 static readonly int FaceX=Shader.PropertyToID("_CBFaceAxisX");
 static readonly int FaceY=Shader.PropertyToID("_CBFaceAxisY");
 static readonly int FaceEyes=Shader.PropertyToID("_CBFaceEyes");
 sealed class View : IDisposable {
  readonly Camera camera;
  SceneMeter meter;
  Surface metered;
  float reading=-1;
  void Meter(List<Surface> draws){
   Surface nearest=null;
   if(!early&&!CompareV2&&environmentMix>0&&lighting!=null&&lighting.screenMeter&&lighting.adaptive&&lighting.adaptation>0&&lighting.sceneResponse&&lighting.indirect>0)
    foreach(var draw in draws)
     if(!draw.preview&&!draw.performanceLight&&draw.scene.CanMeter&&draw.distance<18&&(nearest==null||nearest.distance>draw.distance))nearest=draw;
   if(nearest!=metered){meter?.Reset();metered=nearest;}
   reading=-1;
   if(nearest==null)return;
   meter??=new SceneMeter();
   reading=meter.Read(capture,camera,nearest.head?nearest.head.position:nearest.skin.bounds.center,Time.unscaledTime);
  }
  readonly CommandBuffer capture=new CommandBuffer{name="CharacterBridge Visible"};
  readonly CommandBuffer glass=new CommandBuffer{name="CharacterBridge Glass"};
  static readonly int GlassId=Shader.PropertyToID("_CBPortraitGlass");
  bool hasGlass,hasVeil;
  readonly CommandBuffer veil=new CommandBuffer{name="CharacterBridge Veil"};
  static readonly int VeilId=Shader.PropertyToID("_CBVeilCamera");
  void VeilMode(bool enabled){
   if(hasVeil==enabled)return;
   hasVeil=enabled;
   foreach(var phase in new[]{CameraEvent.BeforeGBuffer,CameraEvent.BeforeForwardOpaque}){
    if(enabled)camera.AddCommandBuffer(phase,veil);
    else camera.RemoveCommandBuffer(phase,veil);
   }
  }
  readonly CommandBuffer composite=new CommandBuffer{name="CharacterBridge Composite"};
  RenderTexture visible;
  readonly int sampleCount;
  public int lastFrame;
  static int serial;
  int bufferCount;
  float verifyAt;
  bool Ensure(CameraEvent phase,CommandBuffer buffer){
   foreach(var current in camera.GetCommandBuffers(phase))
    if(current.name==buffer.name)return false;
   camera.AddCommandBuffer(phase,buffer);
   return true;
  }
  public bool Repair(){
   if(Time.unscaledTime<verifyAt&&(!PortraitPlatform.BufferCount||camera.commandBufferCount==bufferCount))return false;
   bool changed=Ensure(CameraEvent.AfterForwardAlpha,capture);
   if(hasVeil){
    changed|=Ensure(CameraEvent.BeforeGBuffer,veil);
    changed|=Ensure(CameraEvent.BeforeForwardOpaque,veil);
   }
   if(hasGlass)changed|=Ensure(CameraEvent.BeforeForwardAlpha,glass);
   if(!external&&!early)changed|=Ensure(CameraEvent.AfterImageEffects,composite);
   if(PortraitPlatform.BufferCount)bufferCount=camera.commandBufferCount;
   verifyAt=Time.unscaledTime+.5f;
   return changed;
  }
  public readonly bool external,early;
  readonly Material resolveMaterial;
  readonly int resolvePass;
  readonly Material prefilter;
  // Optional contrast accents are a screen-space effect. Keep their exclusions
  // on this view, including appended actors, never on a shared/global material.
  readonly Material edgeSource,viewEdge;
  static readonly int EyeDiscs=Shader.PropertyToID("_CBInkEyeDiscs"),EyeCount=Shader.PropertyToID("_CBInkEyeCount");
#if CB_IL2CPP
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4> discs=new(16);
#else
  readonly Vector4[] discs=new Vector4[16];
#endif
  int discCount;
  void ProtectDetail(List<Surface> actors,bool append){
   if(!viewEdge)return;
   if(!append){
    viewEdge.CopyPropertiesFromMaterial(edgeSource);
    discCount=0;
   }
   if(contourParams.w<=0)return;
   foreach(var s in actors){
    if(s.host||!s.head||s.socketBind.w<=0)continue;
    var l=s.head.TransformPoint(s.leftOrbit);var r=s.head.TransformPoint(s.rightOrbit);
    float radius=Vector3.Distance(l,r)*.58f;
    if(radius<=0)continue;
    // Overflow disables only optional inner accents for this composite.
    if(discCount==discs.Length){discCount=-1;break;}
    if(discCount<0)break;
    for(int i=0;i<2;i++){
     var pos=camera.WorldToViewportPoint(i==0?l:r);
     float d=camera.orthographic?1:Mathf.Max(.001f,pos.z);
     var p=camera.projectionMatrix;
     var sx=viewport.width/visible.width;
     var sy=viewport.height/visible.height;
     discs[discCount++]=new Vector4(viewport.x/visible.width+pos.x*sx,viewport.y/visible.height+pos.y*sy,
      2*d/Mathf.Max(1e-6f,Mathf.Abs(p.m00)*radius*sx),2*d/Mathf.Max(1e-6f,Mathf.Abs(p.m11)*radius*sy));
    }
   }
   viewEdge.SetFloat(EyeCount,discCount);
   if(discCount>0)viewEdge.SetVectorArray(EyeDiscs,discs);
  }
  static readonly int edgeTarget=Shader.PropertyToID("_CBContourTemporary");
  // Unknown composites keep their custom pass. Only these views need a transient copy.
  void Blit(){
   if(!prefilter){composite.Blit(visible,BuiltinRenderTextureType.CameraTarget,resolveMaterial,resolvePass);return;}
   composite.GetTemporaryRT(edgeTarget,visible.width,visible.height,0,FilterMode.Bilinear,RenderTextureFormat.ARGB32);
   composite.Blit(visible,edgeTarget,prefilter,0);
   composite.Blit(edgeTarget,BuiltinRenderTextureType.CameraTarget,resolveMaterial,resolvePass);
   composite.ReleaseTemporaryRT(edgeTarget);
  }
  Rect region,recorded,viewport;
  bool clipped;
  public int Pixels=>clipped?(int)(recorded.width*recorded.height):visible.width*visible.height*(prefilter?2:1);
  public long Bytes=>(long)visible.width*visible.height*4*(sampleCount+(prefilter?1:0));
  public void Region(Rect area,bool append){
   if(external||early)return;
   region=append?PortraitInput.Union(region,area):area;
   bool local=region.width*region.height<visible.width*visible.height*.8f;
   if(local==clipped&&(!local||region==recorded))return;
   clipped=local;recorded=region;
   composite.Clear();
   if(local)composite.EnableScissorRect(region);
   Blit();
   if(local)composite.DisableScissorRect();
  }
  public void Full()=>Region(new Rect(0,0,visible.width,visible.height),false);
  public View(Camera cam,int width,int height,int samples,Material screen,bool scaled,int pass,Material filter,bool sensor){
   sampleCount=samples;
   early=sensor;
   camera=cam;external=scaled;resolvePass=pass;
   edgeSource=filter?filter:pass==0?screen:null;
   if(edgeSource)viewEdge=new Material(edgeSource){hideFlags=HideFlags.HideAndDontSave};
   resolveMaterial=filter||!viewEdge?screen:viewEdge;prefilter=filter?viewEdge:null;
   int id=++serial;
   capture.name+=" "+id;composite.name+=" "+id;
   glass.name+=" "+id;
   veil.name+=" "+id;featureFormat=MaskFormat(samples);veil.SetGlobalFloat(VeilId,2);
   glass.SetGlobalFloat(GlassId,1);
   try{
    visible=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32){
     antiAliasing=samples,name="CharacterBridge visible pixels",filterMode=FilterMode.Bilinear,
     wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave
    };
    if(!visible.Create()||PortraitPlatform.Samples(visible)!=samples)throw new Exception("Portrait target unavailable");
    // Record while the scene depth is still valid, before the game's
    // BeforeImageEffects stack resolves HDR / post processing.
    camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha,capture);
    if(!scaled&&!early){
     Blit();
     camera.AddCommandBuffer(CameraEvent.AfterImageEffects,composite);
    }
    if(PortraitPlatform.BufferCount)bufferCount=camera.commandBufferCount;
   }catch{Dispose();throw;}
  }
  void BindVisible(){
   capture.SetRenderTarget(new RenderTargetIdentifier(visible),BuiltinRenderTextureType.CameraTarget);
   capture.SetViewport(viewport);
  }
  static readonly int FadeId=Shader.PropertyToID("_CBPortraitFade");
  static readonly int InkViewport=Shader.PropertyToID("_CBInkViewport");
  void Ink(Surface draw,int pass,float width,float opacity,float height){
   capture.SetGlobalVector(InkViewport,new Vector4(viewport.width,viewport.height,width*viewport.height/height,opacity));
   for(int i=0;i<draw.paint.Length;i++)if(!draw.protectEyes[i])capture.DrawRenderer(draw.skin,draw.paint[i],i,pass);
  }
  public RenderTexture SurfaceTexture=>visible;
  static readonly int Mask=Shader.PropertyToID("_CBFeatureMask");
  static readonly int MaskSize=Shader.PropertyToID("_CBFeatureSize");
  static readonly int Weights=Shader.PropertyToID("_CBFeatureWeights");
  static readonly int Detail=Shader.PropertyToID("_CBFeatureDetail");
  static readonly int ViewAxis=Shader.PropertyToID("_CBFeatureView");
  static readonly int Hair=Shader.PropertyToID("_CBFeatureHair");
  static readonly int Channels=Shader.PropertyToID("_CBFeatureChannels");
  static readonly int Options=Shader.PropertyToID("_CBFeatureOptions");
  RenderTextureFormat featureFormat;
  static RenderTextureFormat MaskFormat(int samples){
   if(PortraitPlatform.BlendFormats&&SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8)&&SystemInfo.SupportsBlendingOnRenderTextureFormat(RenderTextureFormat.R8)){
    var desc=new RenderTextureDescriptor(64,64,RenderTextureFormat.R8,0){msaaSamples=samples,sRGB=false};
    if(samples==1||PortraitPlatform.CheckSamples&&SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc)==samples)return RenderTextureFormat.R8;
   }
   return RenderTextureFormat.ARGB32;
  }
  bool BeginFeatures(Surface draw){
   if(draw.features==null||draw.fringe==null||draw.host||draw.distance>=25)return false;
   var material=draw.paint[draw.fringe[0]];
   var hair=material.GetVector(Hair);
   if(hair.w<=0||Transmission<=0)return false;
   var from=draw.head?draw.head.position:draw.skin.bounds.center;
   var eye=camera.orthographic?-camera.transform.forward:(camera.transform.position-from).normalized;
   var x=draw.head?draw.head.TransformDirection(draw.headRight).normalized:draw.skin.transform.right;
   var up=draw.head?draw.head.TransformDirection(draw.headUp).normalized:draw.skin.transform.up;
   var z=Vector3.Cross(x,up).normalized;
   float facing=Vector3.Dot(eye,z);
   if(facing<=.025f)return false;
   int w=visible.width,h=visible.height;
   capture.GetTemporaryRT(Mask,w,h,0,FilterMode.Point,featureFormat,RenderTextureReadWrite.Linear,sampleCount);
   capture.SetRenderTarget(new RenderTargetIdentifier(Mask),BuiltinRenderTextureType.CameraTarget);
   capture.ClearRenderTarget(false,true,Color.clear);
   capture.SetViewport(viewport);
   capture.SetGlobalVector(Weights,material.GetVector(Channels));
   capture.SetGlobalVector(Detail,material.GetVector(Options));
   capture.SetGlobalVector(ViewAxis,new Vector4(Vector3.Dot(eye,x),facing,draw.restEyes.x,0));
   foreach(int i in draw.features)capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.featurePass);
   if(hair.x>.001f)foreach(int i in draw.fringe)capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.layerPass);
   BindVisible();
   capture.SetGlobalTexture(Mask,new RenderTargetIdentifier(Mask));
   capture.SetGlobalVector(MaskSize,new Vector4(w,h,1,1-CharacterDetail.Fade(draw.distance,18,25)));
   return true;
  }
  void EndFeatures(){
   capture.SetGlobalVector(MaskSize,Vector4.zero);
   capture.SetGlobalTexture(Mask,Texture2D.blackTexture);
   capture.ReleaseTemporaryRT(Mask);
  }

  public bool artOnly;
  static readonly int InkBuffer=Shader.PropertyToID("_CBInkBuffer");
  static readonly int InkFrame=Shader.PropertyToID("_CBInkFrame");
  static readonly int InkScale=Shader.PropertyToID("_CBInkScale");
  static readonly int InkFixed=Shader.PropertyToID("_CBInkFixed");
  static readonly int InkIndex=Shader.PropertyToID("_CBInkIndex");
  public static bool SupportsArt(int samples){
   if(!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf))return false;
   if(samples==1)return true;
   var desc=new RenderTextureDescriptor(64,64,RenderTextureFormat.RGHalf,0){msaaSamples=samples,sRGB=false};
   return PortraitPlatform.CheckSamples&&SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc)==samples;
  }
  void ArtInk(Surface draw,float gain,Material general){
   if(gain<=0||LineStrength<=0||draw.distance>=28)return;
   int w=visible.width,h=visible.height;
   float fade=1-CharacterDetail.Fade(draw.distance,18,28);
   bool styled=contourParams.x>0&&contourParams.y>0;
   float width=gain*LineStrength*viewport.height/1080f*(styled?contourParams.y/1.15f:1);
   float mix=fade*Mathf.Min(1,gain)*(styled?contourParams.x/.9f:1);
   var origin=draw.head?draw.head.position:draw.skin.bounds.center;
   float depth=Vector3.Dot(origin-camera.transform.position,camera.transform.forward);
   capture.SetGlobalVector(InkFrame,new Vector4(w,h,depth,draw.guided?1:0));
   capture.SetGlobalVector(InkScale,new Vector4(width,mix,inkControl.x,inkControl.y));
   capture.SetGlobalVector(InkFixed,new Vector4(contourTint.x,contourTint.y,contourTint.z,styled?contourParams.z:0));
   // Never clear the shared scene depth. Bind a separate guide for each actor.
   capture.GetTemporaryRT(InkBuffer,w,h,0,FilterMode.Point,RenderTextureFormat.RGHalf,RenderTextureReadWrite.Linear,sampleCount);
   capture.SetRenderTarget(new RenderTargetIdentifier(InkBuffer),BuiltinRenderTextureType.CameraTarget);
   capture.ClearRenderTarget(false,true,Color.clear);
   capture.SetViewport(viewport);
   if(general)GeneralBrush.Begin(capture,draw);
   for(int i=0;i<draw.paint.Length;i++){
    if(draw.glass!=null&&draw.glass[i])continue;
    // Negative IDs suppress both the eye and seams requested by its neighbours.
    float index=general?draw.brushes[i].GuideIndex(i):i+1;
    capture.SetGlobalFloat(InkIndex,draw.protectEyes[i]?-4096:index);
    if(general)draw.brushes[i].Draw(capture,draw,general,i,false);
    else capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.artGuide);
   }
   BindVisible();
   capture.SetGlobalTexture(InkBuffer,new RenderTargetIdentifier(InkBuffer));
   if(general){
    for(int i=0;i<draw.paint.Length;i++){
     if(draw.brushes[i].Protected||draw.glass!=null&&draw.glass[i])continue;
     capture.SetGlobalFloat(InkIndex,draw.brushes[i].GuideIndex(i));
     draw.brushes[i].Draw(capture,draw,general,i,true);
    }
    GeneralBrush.End(capture);
   }else foreach(int i in draw.artSlots){
    if(draw.protectEyes[i])continue;
    capture.SetGlobalFloat(InkIndex,i+1);
    capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.artTrace);
   }
   capture.SetGlobalTexture(InkBuffer,Texture2D.blackTexture);
   capture.ReleaseTemporaryRT(InkBuffer);
   capture.SetGlobalFloat(InkIndex,0);
   capture.SetGlobalVector(InkFrame,Vector4.zero);
   capture.SetGlobalVector(InkScale,Vector4.zero);
   capture.SetGlobalVector(InkFixed,Vector4.zero);
  }

  public int detailMaps;
  public int Record(List<Surface> draws,ActorShadows shadows,int inkPass,float inkPixels,RoleSettings.Outline style,bool append,Material folds,Rect viewport){
   this.viewport=viewport;
   int maps=0;detailMaps=0;
   ProtectDetail(draws,append);
   if(!append)capture.Clear();
   // Suppress the fallback during this camera's transparent phase only.
   bool nextVeil=false;
   foreach(var draw in draws)nextVeil|=draw.veils!=null;
   VeilMode(nextVeil);
   if(hasVeil){capture.SetGlobalFloat(VeilId,0);capture.SetGlobalVector(MaskSize,Vector4.zero);}
   bool nextGlass=false;
   foreach(var draw in draws)nextGlass|=draw.glass!=null;
   if(nextGlass!=hasGlass){
    hasGlass=nextGlass;
    if(hasGlass)camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,glass);
    else camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,glass);
   }
   if(hasGlass)capture.SetGlobalFloat(GlassId,0);
   bool weatherWritten=false;
   if(!append)Meter(draws);
   capture.SetRenderTarget(new RenderTargetIdentifier(visible),BuiltinRenderTextureType.CameraTarget);
   if(!append)capture.ClearRenderTarget(false,true,Color.clear);
   capture.SetViewport(viewport);
   ActorShadows.Reset(capture);
   foreach(var draw in draws){
    capture.SetGlobalFloat(RestMode,draw.stableRest?2:1);
    draw.scene.Write(capture,draw,shadows,camera,early,draw==metered?reading:-1);
    BindWeather(draw,camera,early);
    if(draw.receivesWeather){draw.weather.Write(capture);weatherWritten=true;}
    draw.BindFace(capture);
    bool mapped=shadows.Record(capture,camera,draw.skin,draw.anchor,draw.preview,draw.paint,draw.eyeL,draw.eyeR,draw.head,draw.headUp,draw.headWidth,visible.height,draw.scene.ShadowWeight,draw.scene.Studio,draw.scene.SkyAxis);
    if(mapped){maps++;if(shadows.Detailed)detailMaps++;BindVisible();}
    float gain=inkCurve.y>0?InkFactor(camera,draw.head?draw.head.position:draw.skin.bounds.center):1;
    float width=gain*inkPixels*(1-CharacterDetail.Fade(draw.distance,18,28));
    bool outline=draw.stroke==Stroke.Named && width>0;
    capture.SetGlobalFloat(FadeId,CharacterDetail.Fade(draw.distance,55,80));
    if(outline)Ink(draw,inkPass,width*style.outerScale,style.outerOpacity,style.referenceHeight);
    for(int i=0;i<draw.paint.Length;i++){
     if(draw.glass!=null&&draw.glass[i])continue;
     if(mapped&&shadows.Detailed)shadows.Select(capture,draw.headSlots[i]);
     if(draw.scene.Inline)capture.SetGlobalVector(Receiver,draw.regions[i]);
     bool soften=draw.faceLight!=null&&draw.faceLight[i]&&draw.scene.SoftFace;
     if(soften)draw.scene.FacePass(capture,true);
     capture.DrawRenderer(draw.skin,draw.paint[i],i,0);
     if(soften)draw.scene.FacePass(capture,false);
     draw.lids?.Record(capture,draw.skin,draw.paint[i],i,draw.scene.optic,draw.distance,early);
    }
    bool general=draw.stroke==Stroke.General;
    bool art=general||draw.stroke==Stroke.Art;
    if(draw.stroke==Stroke.Screen||draw.stroke==Stroke.Tinted)Folds(capture,draw,folds,visible,0);
    bool masked=BeginFeatures(draw);
    if(draw.veils!=null)foreach(int i in draw.veils)capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.veilDepth);
    if(draw.stroke==Stroke.Tinted && draw.distance<28 && LineStrength>0&&gain>0){
     if(gain!=1)capture.SetGlobalVector(StyleId,new Vector4(1,Transmission,LineStrength*gain,0));
     foreach(int i in draw.lines)if(!draw.protectEyes[i])capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.linePass);
     if(gain!=1)capture.SetGlobalVector(StyleId,new Vector4(1,Transmission,LineStrength,0));
    }
    if(draw.veils!=null)foreach(int i in draw.veils){
     if(mapped&&shadows.Detailed)shadows.Select(capture,draw.headSlots[i]);
     if(draw.scene.Inline)capture.SetGlobalVector(Receiver,draw.regions[i]);
     capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.veilPass);
    }
    if(!early&&draw.fleece!=null&&draw.distance<12){
     foreach(int i in draw.fleece){
      if(mapped&&shadows.Detailed)shadows.Select(capture,draw.headSlots[i]);
      if(draw.scene.Inline)capture.SetGlobalVector(Receiver,draw.regions[i]);
      capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.fleecePass);
     }
    }
    if(draw.scene.Relight)DrawResponse(capture,draw,0);
    if(art)ArtInk(draw,gain,general?folds:null);
    if(masked)EndFeatures();
    if(mapped)shadows.Release(capture);
    if(outline){
     Ink(draw,inkPass,width*style.innerScale,style.innerOpacity,style.referenceHeight);
     capture.SetGlobalVector(InkViewport,Vector4.zero);
    }
   }
   if(hasGlass)foreach(var draw in draws){
    if(draw.glass==null)continue;
    capture.SetGlobalFloat(RestMode,draw.stableRest?2:1);
    draw.scene.Write(capture,draw,shadows,camera,early,draw==metered?reading:-1);
    if(draw.receivesWeather){draw.weather.Write(capture);weatherWritten=true;}
    draw.BindFace(capture);
    capture.SetGlobalFloat(FadeId,CharacterDetail.Fade(draw.distance,55,80));
    for(int i=0;i<draw.paint.Length;i++)
     if(draw.glass[i]){
      if(draw.scene.Inline)capture.SetGlobalVector(Receiver,draw.regions[i]);
     // Back wall first for tinted closed shells. Existing single-pane materials skip it.
      if(draw.glassBack>=0)capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.glassBack);
      capture.DrawRenderer(draw.skin,draw.paint[i],i,draw.glassPass);
     }
   }
   capture.SetGlobalFloat(RestMode,0);
   Surroundings.Clear(capture);
   if(weatherWritten)default(WeatherVectors).Write(capture);
   capture.SetGlobalFloat(FadeId,0);
   capture.SetGlobalVector(FaceX,Vector4.zero);
   capture.SetGlobalVector(FaceY,Vector4.zero);
   capture.SetGlobalVector(FaceEyes,Vector4.zero);
   FaceLighting.Clear(capture);
   ActorShadows.ClearKey(capture);
   capture.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
   if(external||viewport.width!=visible.width||viewport.height!=visible.height)capture.SetViewport(viewport);
   // In NV mode hand the visible pixels to EFT before its native image effects.
   if(early)capture.Blit(visible,BuiltinRenderTextureType.CameraTarget,resolveMaterial,resolvePass);
   lastFrame=Time.frameCount;return maps;
  }
  public void Resolve(RenderTexture dst){
   var prev=RenderTexture.active;
   RenderTexture temp=null;
   try{
    if(prefilter){
     temp=RenderTexture.GetTemporary(visible.width,visible.height,0,RenderTextureFormat.ARGB32);
     temp.filterMode=FilterMode.Bilinear;temp.wrapMode=TextureWrapMode.Clamp;
     Graphics.Blit(visible,temp,prefilter,0);
    }
    Graphics.Blit(temp?temp:visible,dst,resolveMaterial,resolvePass);
   }finally{RenderTexture.active=prev;if(temp)RenderTexture.ReleaseTemporary(temp);}
  }
  public bool Fits(int w,int h,int samples)=>visible&&visible.IsCreated()&&visible.width==w&&visible.height==h&&sampleCount==samples;
  public void Dispose(){
   meter?.Dispose();metered=null;
   if(camera){camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,capture);if(!external&&!early)camera.RemoveCommandBuffer(CameraEvent.AfterImageEffects,composite);}
   if(camera&&hasGlass)camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,glass);
   if(camera)VeilMode(false);veil.Release();
   glass.Release();capture.Release();composite.Release();
   Free(viewEdge);
   if(visible){visible.Release();Free(visible);}
  }
 }

 // Character speed is measured once per actor, never from the camera,
 // animated hair, or preview spin. Skip teleports and gaps in presentation.
 internal struct RainAir {
  Vector3 previous,velocity;
  float sampled;
  bool seen;
  public Vector3 Sample(Vector3 position,float clock,float yaw,Vector3 wind,bool motion){
   float dt=clock-sampled;
   if(!motion||!seen||dt<0||dt>.25f)velocity=Vector3.zero;
   else if(dt>.0001f){
    var v=(position-previous)/dt;
    v.y=0;
    velocity=v.sqrMagnitude<225?Vector3.Lerp(velocity,v,1-Mathf.Exp(-9*dt)):Vector3.zero;
   }
   if(!seen||dt!=0||!motion){previous=position;sampled=clock;}
   seen=motion;
   // Horizontal rain drift relative to the actor. Preserve the authored
   // downhill vector and limit deflection during sprint / gusts.
   var flow=wind-velocity;
   flow.y=0;
   if(!(flow.sqrMagnitude>0&&flow.sqrMagnitude<1e6f&&Mathf.Abs(yaw)<1e5f))return Vector3.zero;
   return Quaternion.AngleAxis(-yaw,Vector3.up)*Vector3.ClampMagnitude(flow*.105f,.93f);
  }
 }
 internal enum Stroke { Screen,Named,Art,Tinted,General }
 // Choose by the actual mesh and available passes. A zero width is an
 // intentional off state, not a reason to resurrect the global filter.
 internal static Stroke ChooseStroke(bool named,bool art,bool tinted,bool compatible,bool supportsArt,bool hasBrush){
  if(named)return Stroke.Named;
  if(art&&supportsArt)return Stroke.Art;
  if(tinted)return Stroke.Tinted;
  return compatible&&supportsArt&&hasBrush?Stroke.General:Stroke.Screen;
 }
 sealed class Surface {
  public Stroke stroke;
  public bool receivesWeather;
  public SnowHistory history;
  public WeatherVectors weather;
  public RainAir air;
  public Vector3 drift;
  public ActorRain rain;
  bool attempted;
  public void Rain(){
   float intensity=planes.w>=1?planes.w-1:wet;
   if(!attempted&&intensity>0){
    attempted=true;
#if UNITY_6000_5_OR_NEWER || CB_IL2CPP
    rain=ActorRain.Create(paint,skin.GetEntityId().GetHashCode());
#else
    rain=ActorRain.Create(paint,skin.GetInstanceID());
#endif
   }
   rain?.Air(drift);
   rain?.Tick(intensity,planes.z>=0?planes.z:Time.time);
  }
  public SkinnedMeshRenderer skin;public Transform anchor,eyeL,eyeR,head;public Vector3 headUp,headRight;
  public Vector4 restEyes;
  public bool[] faceLight;
  public FaceLighting face;
  // Recover the animated face basis from bind pose. Do not infer left and right
  // from a deforming tangent, the camera, or a particular rig naming convention.
  public void BindFace(CommandBuffer buffer){
   Vector3 up=head?head.TransformDirection(headUp).normalized:skin.transform.up;
   Vector3 right=head?head.TransformDirection(headRight).normalized:skin.transform.right;
   buffer.SetGlobalVector(FaceX,right);
   buffer.SetGlobalVector(FaceY,up);
   buffer.SetGlobalVector(FaceEyes,restEyes);
  }
  public float distance;
  public Surroundings scene;
  public LidShade lids;
  public float gain;
  public bool host,preview,ink,performanceLight;public float wet=-1;public Mesh mesh;
  // XY contact planes, Z clock override, W live precipitation (0 = legacy, 1..2 = dry..rain).
  public Vector4 planes=new Vector4(WetFoot.Dry,WetFoot.Dry,-1,0);
  public Material[] paint;public Vector4[] regions;
  public Pen[] pens;public bool guided;
  public GeneralBrush[] brushes;
  public bool[] protectEyes;
  public Vector4 socketBind;
  public Vector3 leftOrbit,rightOrbit;
  public void BindSockets(Transform[] bones,EyePart[] parts){
   if(host||!head)return;
   // Do not alter gaze or shadow bindings. Some PMX rigs encode the eye pair
   // only in the bind-space face anchor, with no independent gaze contract.
   socketBind=restEyes;
   // Orbital pivots often sit behind and inward of the visible sclera.
   // Prefer its authored submesh bounds (including split left/right slots).
   Bounds whites=default;bool any=false;
   if(parts!=null)for(int i=0;i<sourceSlots.Length;i++){
    int slot=sourceSlots[i];
    if(slot<0||slot>=parts.Length||parts[slot]!=EyePart.White)continue;
    var b=SlotBounds(i);
    if(b.size.x<=0||b.size.y<=0)continue;
    if(any)whites.Encapsulate(b);else whites=b;
    any=true;
   }
   if(any&&whites.extents.x>whites.extents.y&&whites.min.x<0&&whites.max.x>0){
    socketBind=whites.center;
    socketBind.w=whites.extents.x*.5f;
   }
   if(socketBind.w<=.001f)foreach(var m in paint){
    if(!m.HasProperty("_CBWaveAnchor"))continue;
    var anchor=m.GetVector("_CBWaveAnchor");
    if(anchor.w>.001f){socketBind=anchor;break;}
   }
   if(socketBind.w<=.001f)return;
   var bind=mesh.bindposes;
   int h=Array.IndexOf(bones,head);
   if(h<0||h>=bind.Length){socketBind=Vector4.zero;return;}
   leftOrbit=bind[h].MultiplyPoint3x4((Vector3)socketBind-Vector3.right*socketBind.w);
   rightOrbit=bind[h].MultiplyPoint3x4((Vector3)socketBind+Vector3.right*socketBind.w);
  }
  public List<int> features,fringe;public int featurePass,layerPass;
  public int artGuide,artTrace;
  public List<int> artSlots;
  public List<int> fleece;public int fleecePass;
  public List<int> lines,veils;public int linePass,veilPass,veilDepth;
  public bool[] glass;public int glassPass,glassBack=-1;
  public int[] sourceSlots;
  public bool[] headSlots;
  public float headWidth;
  Bounds[] slotBounds;
  Bounds SlotBounds(int slot){
   if(PortraitPlatform.Submesh)return mesh.GetSubMesh(slot).bounds;
   if(slotBounds==null)slotBounds=MeasureSlots(mesh);
   return slotBounds[slot];
  }
  public void FitHead(Transform[] bones){
   if(host||!anchor||!eyeL||!eyeR||!head)return;
   var bind=mesh.bindposes;
   int l=Array.IndexOf(bones,eyeL),r=Array.IndexOf(bones,eyeR);
   if(l<0||r<0||l>=bind.Length||r>=bind.Length)return;
   Vector3 center=((Vector3)bind[l].inverse.GetColumn(3)+(Vector3)bind[r].inverse.GetColumn(3))*.5f;
   headSlots=new bool[paint.Length];
   // Only receivers contained in the head volume use it. Combined
   // face/body materials retain the full projection to avoid a neck seam.
   for(int k=0;k<paint.Length;k++){
    var b=SlotBounds(k);
    var v=b.center-center;
    float radius=(b.extents+new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z))).magnitude;
    if(b.size.sqrMagnitude<.00001f||!(radius<.29f))continue;
    headSlots[k]=true;
    headWidth=Mathf.Max(headWidth,Mathf.Max(.46f,2.35f*radius));
   }
  }
  public bool stableRest;
  // Portrait owners can overlap while preview cameras or equipment change.
  // Only the final owner may restore the original renderer setting.
  sealed class LegacyState {public int users;public bool original;}
  static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SkinnedMeshRenderer,LegacyState> legacy=
   new System.Runtime.CompilerServices.ConditionalWeakTable<SkinnedMeshRenderer,LegacyState>();
  LegacyState lease;
  void ReleaseMotion(){
   if(lease==null)return;
   if(--lease.users==0){
    legacy.Remove(skin);
    if(skin&&lease.original&&!skin.skinnedMotionVectors)skin.skinnedMotionVectors=true;
   }
   lease=null;
  }
  public void BindRest(bool stable){
   stableRest=stable&&!host&&mesh&&mesh.HasVertexAttribute(VertexAttribute.Color)
    &&mesh.GetVertexAttributeFormat(VertexAttribute.Color)==VertexAttributeFormat.Float32
    &&mesh.GetVertexAttributeDimension(VertexAttribute.Color)==4;
   if(!PortraitPlatform.Motion||stableRest||!mesh||!mesh.HasVertexAttribute(VertexAttribute.TexCoord4)){
    ReleaseMotion();return;
   }
   if(lease==null){
    lease=legacy.GetValue(skin,s=>new LegacyState{original=s.skinnedMotionVectors});
    lease.users++;
   }
   if(skin.skinnedMotionVectors)skin.skinnedMotionVectors=false;
  }
  public void Release(){
   ReleaseMotion();rain?.Dispose();foreach(var m in paint)Free(m);}
 }
 readonly Dictionary<SkinnedMeshRenderer,Surface> tracked=new Dictionary<SkinnedMeshRenderer,Surface>();
 readonly List<SkinnedMeshRenderer> removed=new List<SkinnedMeshRenderer>();
 readonly List<Surface> draws=new List<Surface>();
 readonly Material screen;
 readonly ActorShadows shadows;
 readonly Profile environmentProfile;
 readonly bool nativeLights,legacyZenless,faceV1;
 readonly Profile sceneProfile;
 readonly PmxPerformance.Layer[] paintLayers;
 readonly string sceneVersion;
 readonly bool lighting3,hasStableRest;
 readonly bool useDaySky;
 readonly string anchorName;
 readonly int inkPass;
 readonly bool bakedGuide;
 readonly RoleSettings.Gaze gaze;
 readonly RoleSettings.Outline outlineStyle;
 readonly bool supportsFade;
 public bool DistanceLod {get;set;}=true;
 public float FaceFocus {get=>shadows.faceFocus;set=>shadows.faceFocus=Mathf.Clamp01(value);}
 public static float LineStrength{get;private set;}=1;
 // The preview LOD distance may be forced to zero. Derive ink size
 // independently from projected metres and the actual rendering matrix.
 static Vector4 inkCurve; // x=near gain, y=start (zero disables), z=end, w=far gain
 static readonly int StyleId=Shader.PropertyToID("_CBStyleSwitch");
 public static void SetInkDistance(bool enabled,float close=1.22f,float start=2,float end=12,float far=0){
  float Safe(float v,float d,float lo,float hi)=>float.IsNaN(v)||float.IsInfinity(v)?d:Mathf.Clamp(v,lo,hi);
  start=Safe(start,2,.4f,6);
  inkCurve=enabled?new Vector4(Safe(close,1.22f,1,2),start,Mathf.Max(start+.5f,Safe(end,12,1,28)),Safe(far,0,0,1)):Vector4.zero;
 }
 public static float InkFactor(Camera cam,Vector3 centre){
  var c=inkCurve;
  if(c.y<=0||!cam)return 1;
  float projection=Mathf.Abs(cam.projectionMatrix.m11);
  if(!(projection>.0001f)||float.IsInfinity(projection))return 1;
  float z=cam.orthographic?1:Mathf.Abs(cam.worldToCameraMatrix.MultiplyPoint3x4(centre).z);
  if(float.IsNaN(z)||float.IsInfinity(z))return 1;
  float d=z*1.7320508f/projection;
  // Keep zoom responsive through close portraits. The square root gives
  // the first metre more travel, while smoothing both ends of the ramp.
  return d<c.y?Mathf.SmoothStep(c.x,1,Mathf.Sqrt(Mathf.InverseLerp(c.y*.045f,c.y,d))):
   Mathf.SmoothStep(1,c.w,Mathf.InverseLerp(c.y,c.z,d));
 }
 static float Transmission=.72f;
 public static void SetIllustration(float transmission,float lineScale){
  Transmission=Mathf.Clamp01(transmission);
  LineStrength=Mathf.Clamp(lineScale,0,2);
  Shader.SetGlobalVector("_CBStyleSwitch",new Vector4(1,Mathf.Clamp01(transmission),LineStrength,0));
 }
 public float InkPixels { get;set; }
 public void SetShadows(float strength,float softness,Vector3 light=default){
  shadows.strength=Mathf.Clamp(strength,0,.7f);
  shadows.softness=Mathf.Clamp01(softness);
  shadows.overrideLight=light;
 }
 readonly float baseGain;
 readonly Dictionary<Camera,View> views=new Dictionary<Camera,View>();
 readonly List<Camera> stale=new List<Camera>();
 // A managed Plane[] passed to interop would be copied on input and lose
 // the six output planes. Reuse the same native array for both calls.
 internal sealed class PlaneBuffer {
#if CB_IL2CPP
  readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Plane> data=new(6);
#else
  readonly Plane[] data=new Plane[6];
#endif
  internal void Calculate(Camera camera)=>GeometryUtility.CalculateFrustumPlanes(camera,data);
  internal bool Intersects(Bounds bounds)=>GeometryUtility.TestPlanesAABB(data,bounds);
 }
 readonly PlaneBuffer planes=new PlaneBuffer();
 internal static Bounds[] MeasureSlots(Mesh mesh){
  var result=new Bounds[mesh.subMeshCount];
  if(!mesh.isReadable)return result;
  Vector3[] vertices=mesh.vertices;
  for(int slot=0;slot<result.Length;slot++){
   int[] indices=mesh.GetTriangles(slot);
   if(indices.Length==0)continue;
   var bounds=new Bounds(vertices[indices[0]],Vector3.zero);
   for(int k=1;k<indices.Length;k++)bounds.Encapsulate(vertices[indices[k]]);
   result[slot]=bounds;
  }
  return result;
 }
 bool disposed;

 float lastGain=1,lastFabric=.85f;
 public int Count=>views.Count;
 public int Targets=>tracked.Count;
 public int Repairs{get;private set;}
 public int LastHosts{get;private set;}
 public int LastMaps{get;private set;}
 public int LastSamples{get;private set;}
 public int LastHeadMaps{get;private set;}
 public int ShadowQuality {get=>shadows.quality;set=>shadows.quality=Mathf.Clamp(value,0,2);}
 public bool LastShared {get;private set;}
 public int LastDraws=>draws.Count;
 public bool CanShadow=>shadows.Available;
 public string Status{get;private set;}
 public Portrait(Rig r,Shader s):this(r.P,s){
  try{Track(r.Skin,null);}catch{Dispose();throw;}
 }
 public Portrait(Profile profile,Shader s){
  if(!s||!s.isSupported)throw new Exception("Portrait shader unavailable");
  baseGain=profile.studioGain>0?profile.studioGain:1.04f;
  screen=new Material(s){hideFlags=HideFlags.HideAndDontSave};
  bakedGuide=profile.bakedContour;
  gaze=profile.art?.role?.gaze;
  outlineStyle=profile.art?.role?.outline;
  supportsFade=screen.HasProperty("_CBLodSupport");
  inkPass=outlineStyle==null?-1:screen.FindPass(outlineStyle.pass);
  InkPixels=outlineStyle?.width??0;
  sceneProfile=profile;paintLayers=profile.art?.role?.performance?.surfaces;
  sceneVersion=screen.GetTag("CBSceneResponse",false,"");
  // Both historic and current receivers have sceneVersion 2. Only the
  // providers with extinction to zero opt into the host diffuse sky.
  var provider=screen.GetTag("CBLightModule",false,"");
  useDaySky=provider=="StyleV2"||provider=="SharedV2";
  hasStableRest=screen.GetTag("CBRest",false,"")=="Color32F";
  ReceivesWeather=screen.GetTag("CBWeather",false,"")=="1";
  lighting3=sceneVersion=="2"&&screen.GetTag("CBLighting",false,"")=="3";
  faceV1=sceneVersion=="2"&&screen.GetTag("CBFaceLighting",false,"")=="1";
  legacyZenless=!faceV1&&sceneVersion=="2"&&screen.GetTag("CBZenlessShader",false,"")=="3.0"&&
   screen.GetTag("CBGameShader",false,"")=="Zenless"&&screen.GetTag("CBVisibility",false,"")!="1";
  nativeLights=screen.GetTag("CBLightRig",false,"")=="1";
  if(screen.GetTag("CBEnvironment",false,"")=="1")environmentProfile=profile;
  anchorName=profile.root;shadows=new ActorShadows(screen);
  Debug.Log($"CharacterBridge renderer {profile.id} shader={screen.shader.name} game={screen.GetTag("CBGameShader",false,"unspecified")} zenless={screen.GetTag("CBZenlessShader",false,"-")} scene={sceneVersion} faceLight={legacyZenless} faceV1={faceV1} lighting3={lighting3} stableRest={hasStableRest}");
  if(screen.FindPass("VisiblePortrait")!=0||screen.FindPass("CompositePortrait")!=1||!screen.HasProperty("_Fabric")){
   Dispose();throw new Exception("Portrait pass mismatch");
  }
 }
 // Keep the dancer in the world for depth, weather, distance and contacts.
 internal void SetPerformanceLight(SkinnedMeshRenderer skin,bool state){
  if(skin&&tracked.TryGetValue(skin,out var found))found.performanceLight=state;
 }
 public void SetPreview(SkinnedMeshRenderer skin,bool state){if(tracked.TryGetValue(skin,out var found))found.preview=state;}
 // Existing Portrait copies need the same updates as the source Toon materials.
#if UNITY_EDITOR
 public Vector4 ReadSurface(SkinnedMeshRenderer skin,int slot)=>InstancePaint(skin)[slot].GetVector("_CBMmd");
#endif
 internal Material[] InstancePaint(SkinnedMeshRenderer skin)=>tracked.TryGetValue(skin,out var entry)?entry.paint:null;
 internal void Untrack(SkinnedMeshRenderer skin){
  if(ReferenceEquals(skin,null)||!tracked.TryGetValue(skin,out var surface))return;
  tracked.Remove(skin);
  // Commands may still reference the old paint even when a pooled renderer
  // retains its native identity. Rebuild on the next camera traversal.
  try{DetachAll();}finally{surface.Release();}
 }
 internal void UpdateInstanceMesh(SkinnedMeshRenderer skin){
  if(tracked.TryGetValue(skin,out var entry)){entry.mesh=skin.sharedMesh;entry.BindRest(hasStableRest);}
 }
 public void SetControl(RoleControl control,float value){
  foreach(var surface in tracked.Values)
   for(int i=0;i<surface.paint.Length;i++)
    if(control.Matches(surface.sourceSlots[i]))control.Apply(surface.paint[i],value);
 }
 public void Track(SkinnedMeshRenderer skin,Material[] templates){
  if(disposed||!skin||!skin.sharedMesh)return;
  if(tracked.TryGetValue(skin,out var prior)){
   if(prior.mesh==skin.sharedMesh&&prior.host==(templates!=null)){prior.BindRest(hasStableRest);return;}
   prior.Release();tracked.Remove(skin);
  }
  var mats=skin.sharedMaterials;
  if(mats.Length!=skin.sharedMesh.subMeshCount||mats.Length==0)throw new Exception("Material slot count");
  var surface=new Surface{receivesWeather=ReceivesWeather,host=templates!=null,preview=Rig.IsPreview(skin.transform),skin=skin,mesh=skin.sharedMesh,sourceSlots=new int[mats.Length],paint=new Material[mats.Length]};
  try{
   for(int k=0;k<mats.Length;k++){
    surface.sourceSlots[k]=k;
    var src=mats[k];
    if(!src)throw new Exception("Empty surface");
    if(templates!=null){
     if(!src.HasProperty("_Region"))throw new Exception("Unknown host material "+src.name);
     int slot=Mathf.RoundToInt(src.GetFloat("_Region"));
     if(slot<0||slot>=templates.Length)throw new Exception("Unknown region "+slot);
     surface.sourceSlots[k]=slot;
     src=templates[slot];
    }
    var mat=surface.paint[k]=new Material(screen.shader){hideFlags=HideFlags.HideAndDontSave};
    mat.CopyPropertiesFromMaterial(src);
    // Resolve once per binding. No searches or allocations during camera traversal.
    if(templates==null&&mat.HasProperty("_EF31Detail")&&(mat.GetVector("_EF25Layout").x==8||mat.GetFloat("_EF31Fibre")>.5f)&&
       mat.GetVector("_EF31Detail").w>0&&mat.GetVector("_EF30Material").z>0&&
       (surface.fleecePass=mat.FindPass("FibreShell"))>=0)
     (surface.fleece??=new List<int>()).Add(k);
    if(templates==null&&inkPass<0&&mat.HasProperty("_CBStrokeStyle")){
     var zone=mat.GetVector("_CBStrokeStyle").x;
     if(zone>.5f&&zone<7.5f&&(surface.artGuide=mat.FindPass("ArtInkGuide"))>=0&&
        (surface.artTrace=mat.FindPass("ArtInkTrace"))>=0)
      (surface.artSlots??=new List<int>()).Add(k);
    }
    if(mat.HasProperty("_CBLineColor")&&mat.GetVector("_CBLineColor").w>0&&(surface.linePass=mat.FindPass("TintedContour"))>=0)
     (surface.lines??=new List<int>()).Add(k);
    bool front=false;
    if(templates==null&&mat.HasProperty("_CBFeatureRole")){
     int region=Mathf.RoundToInt(mat.GetFloat("_CBFeatureRole"));
     if(region>=1&&region<=6&&(surface.featurePass=mat.FindPass("BrowFeatures"))>=0
         &&(surface.layerPass=mat.FindPass("BrowLayers"))>=0){
      front=region==6;
      if(front)(surface.fringe??=new List<int>()).Add(k);
      else (surface.features??=new List<int>()).Add(k);
     }
    }
    if(mat.HasProperty("_CBEyeWindow")&&(front||mat.GetVector("_CBEyeWindow").w>0||mat.GetVector("_CBVeilUV").z>0)
       &&(surface.veilPass=mat.FindPass("SoftVeil"))>=0&&(surface.veilDepth=mat.FindPass("VeilDepth"))>=0)
     (surface.veils??=new List<int>()).Add(k);
    if(mat.HasProperty("_RainMaterial")&&mat.GetFloat("_RainMaterial")==6&&mat.FindPass("GlassPortrait")>=0){
     if(surface.glass==null)surface.glass=new bool[mats.Length];
     surface.glass[k]=true;
     surface.glassPass=mat.FindPass("GlassPortrait");
     surface.glassBack=mat.FindPass("GlassPortraitBack");
    }
    if(!mat.GetTexture("_View"))throw new Exception("Missing palette");
    mat.SetFloat("_StudioGain",baseGain*lastGain);
    mat.SetFloat("_Fabric",lastFabric);
   }
   var binding=templates==null?gaze:null;
   var bones=skin.bones;
   for(int i=0;i<bones.Length;i++){
    var bone=bones[i];
    if(!bone)continue;
    string name=bone.name;
    if(binding!=null?name==binding.head:name=="head"||name=="Base HumanHead"){
     var binds=skin.sharedMesh.bindposes;
     if(i<binds.Length){surface.head=bone;surface.headRight=binds[i].MultiplyVector(Vector3.right).normalized;surface.headUp=binds[i].MultiplyVector(Vector3.up).normalized;}
    }
    if(templates==null&&name==anchorName)surface.anchor=bone;
    if(binding!=null?name==binding.left:name=="L_eye"||name=="eye_l"||name=="LeftEye"||name=="Eye.L")surface.eyeL=bone;
    if(binding!=null?name==binding.right:name=="R_eye"||name=="eye_r"||name=="RightEye"||name=="Eye.R")surface.eyeR=bone;
   }
   surface.gain=baseGain*lastGain;
   surface.regions=new Vector4[surface.paint.Length];
   if(faceV1&&templates==null)surface.face=new FaceLighting();
   if(legacyZenless&&templates==null)surface.faceLight=new bool[surface.paint.Length];
   surface.protectEyes=new bool[surface.paint.Length];
   var optics=sceneProfile.optics?.slots;
   for(int i=0;i<surface.regions.Length;i++){
    int slot=surface.sourceSlots[i],kind=-1;
    if(paintLayers!=null)foreach(var layer in paintLayers)if(layer.slot==slot){kind=layer.kind;break;}
    var material=surface.paint[i];
    surface.regions[i]=RegionOf(material,kind);
    if(surface.faceLight!=null)surface.faceLight[i]=surface.regions[i].x>.5f||
     (material.HasProperty("_CBZenEye")&&material.GetFloat("_CBZenEye")>.5f);
    surface.protectEyes[i]=(optics!=null&&slot>=0&&slot<optics.Length&&optics[slot]!=EyePart.None)
     ||(material.HasProperty("_CBEye")&&material.GetVector("_CBEye").x>.5f);
   }
   surface.scene=new Surroundings(sceneProfile,skin,surface.host,nativeLights,environmentProfile!=null,surface.paint.Length>0&&surface.paint[0].HasProperty("_EF30Light")){V3=lighting3,Role=sceneProfile.id,Inline=sceneVersion=="2",OptOut=sceneVersion=="0",DaySky=useDaySky,NativeVisibility=screen.GetTag("CBVisibility",false,"")=="1"};
   if(surface.eyeL&&surface.eyeR){
    var inverse=skin.sharedMesh.bindposes;
    int l=Array.IndexOf(bones,surface.eyeL),r=Array.IndexOf(bones,surface.eyeR);
    if(l>=0&&r>=0&&l<inverse.Length&&r<inverse.Length){
     Vector3 a=inverse[l].inverse.MultiplyPoint3x4(Vector3.zero),b=inverse[r].inverse.MultiplyPoint3x4(Vector3.zero);
     surface.restEyes=(a+b)*.5f;surface.restEyes.w=Vector3.Distance(a,b)*.5f;
    }
   }
   surface.FitHead(bones);
   surface.ink=inkPass>=0 && templates==null && skin.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord5);
   surface.guided=surface.ink||bakedGuide&&templates==null&&skin.sharedMesh.GetVertexAttributeDimension(VertexAttribute.TexCoord5)==4;
   surface.pens=Array.ConvertAll(surface.paint,m=>Pen.Read(m,surface.guided));
   // A socket rim may be modelled into the face itself. Only use authored bind positions.
   surface.BindSockets(bones,optics);
   if(GeneralBrush.Eligible(surface,screen,outlineStyle!=null))
    surface.brushes=GeneralBrush.Create(surface,paintLayers);
   if(!surface.host&&surface.socketBind.w>.001f&&surface.mesh.HasVertexAttribute(VertexAttribute.TexCoord4))
    for(int i=0;i<surface.pens.Length;i++)surface.pens[i].face=surface.regions[i].x>.5f;
   surface.BindRest(hasStableRest);
   tracked.Add(skin,surface);
  }catch{surface.Release();throw;}
 }
 static void Free(Object v){if(!v)return;if(Application.isPlaying)Object.Destroy(v);else Object.DestroyImmediate(v);}
 public void Configure(float gain,float fabric=1f){
  if(disposed)return;
  if(lastGain!=gain||lastFabric!=fabric){
   lastGain=Mathf.Clamp(gain,.5f,1.5f);lastFabric=Mathf.Clamp01(fabric);
   foreach(var item in tracked.Values){
    item.gain=baseGain*lastGain;
    foreach(var mat in item.paint){
     mat.SetFloat("_StudioGain",item.gain*item.scene.Gain);
     mat.SetFloat("_Fabric",lastFabric);
    }
   }
  }
 }
 public void Weather(int manual,float rain)=>Weather(manual,rain,-1);
 public void Weather(int manual,float rain,float precipitation){
  foreach(var s in tracked.Values){
   float wet=manual>=0?manual*.01f:(s.preview?0:rain);
   float signal=precipitation>=0&&manual<0&&!s.preview?1+Mathf.Clamp01(precipitation):0;
   bool refresh=s.planes.w!=signal;
   if(!refresh&&Mathf.Abs(s.wet-wet)<.001f)continue;
   s.wet=wet;
   s.planes.w=signal;
   foreach(var mat in s.paint)if(mat.HasProperty("_Wet")){
    mat.SetFloat("_Wet",wet);
    if(refresh&&mat.HasProperty("_CBPlanes"))mat.SetVector("_CBPlanes",s.planes);
   }
  }
 }
 internal WaterContact Soles(SkinnedMeshRenderer skin)=>tracked.TryGetValue(skin,out var s)?s.scene.Soles:null;
 internal void RainMotion(SkinnedMeshRenderer skin,Vector3 origin,float yaw,Vector3 wind,bool motion){
  if(!tracked.TryGetValue(skin,out var s)||s.preview)return;
  s.drift=s.air.Sample(origin,Time.time,yaw,wind,motion);
 }
 public void Contact(SkinnedMeshRenderer skin,WetFoot a,WetFoot b,float clock=-1){
  if(!tracked.TryGetValue(skin,out var s))return;
  s.planes=new Vector4(a.plane,b.plane,clock,s.planes.w);
  foreach(var mat in s.paint){
   mat.SetVector("_CBPlanes",s.planes);
   mat.SetVector("_CBLeft",a.Marks);
   mat.SetVector("_CBRight",b.Marks);
  }
 }
 public void Tick(){
  stale.Clear();
  foreach(var pair in thermal)if(!pair.Key||Time.frameCount-pair.Value.frame>3)stale.Add(pair.Key);
  foreach(var pair in views)if(!pair.Key||Time.frameCount-pair.Value.lastFrame>3)stale.Add(pair.Key);
  foreach(var key in stale)Detach(key);
  removed.Clear();
  foreach(var pair in tracked){
   var s=pair.Key;
   if(!s||s.sharedMesh!=pair.Value.mesh||(pair.Value.host&&!s.gameObject.activeInHierarchy))removed.Add(s);
  }
  foreach(var key in removed){tracked[key].Release();tracked.Remove(key);}
  if(tracked.Count==0&&(views.Count>0||thermal.Count>0))DetachAll();
 }
 // Composite contracts are opt-in. A custom final filter cannot be run over
 // pixels belonging to a different shader. Older bundles predate the tag.
 enum Composite { Private, PremulRGB, PremulRGBA, Endfield30 }
 Composite contract;
 public void SetCompositeContract(uint bundleCrc){
  string tag=screen.GetTag("CBComposite",false,"");
  if(tag=="PremulRGB")contract=Composite.PremulRGB;
  else if(tag=="EF30")contract=Composite.Endfield30;
  else if(tag=="PremulRGBA")contract=Composite.PremulRGBA;
  else if(tag==""){
   switch(bundleCrc){
    // Audited SPT bundle revisions with an unfiltered RGB source-over pass.
    case 0x3bb343c2: case 0x1c108666: case 0x5f1731f5: case 0x6dfd0c35:
     contract=Composite.PremulRGB;break;
    case 0x28dd5a80:contract=Composite.PremulRGBA;break;
    default:contract=Composite.Private;break;
   }
  }else contract=Composite.Private;
 }
 // One batch per camera traversal. A follower owns no render target or resolve.
 // Share only adjacent compatible passes to preserve the order of other filters.
 public sealed class Batch {
  internal Portrait leader;
  public bool LocalComposite=true;
  readonly PlaneBuffer frustum=new PlaneBuffer();
  internal PortraitInput input;
  Camera camera;
  bool menu,scene;
  internal PlaneBuffer Frustum(Camera cam,int width,int height,bool overview,bool player=false){
   if(camera!=cam||menu!=overview||scene!=player){
    Reset();
    menu=overview;
    scene=player;
    input=new PortraitInput(cam,width,height,LocalComposite,overview,player);
    frustum.Calculate(cam);
    camera=cam;
   }
   return frustum;
  }
  public int Groups {get;internal set;}
  public int Active {get;internal set;}
  public void Reset(){leader=null;camera=null;Groups=Active=0;}
 }
 public bool ReadWork(Camera cam,out long bytes,out int pixels){
  bytes=0;pixels=0;
  if(!views.TryGetValue(cam,out var view)||view.lastFrame!=Time.frameCount)return false;
  bytes=view.Bytes;pixels=view.Pixels;return true;
 }
 public bool HasView(Camera cam)=>views.ContainsKey(cam);
 internal bool HasCapture(Camera cam)=>views.ContainsKey(cam)||thermal.ContainsKey(cam);
 // Borrow only the current camera's completed capture. No ownership transfer,
 // and no inference from buffer size about how many pixels were actually drawn.
 internal RenderTexture PreviewCapture(Camera cam)=>
  !disposed && cam && views.TryGetValue(cam,out var view) && !view.external && !view.early &&
  view.lastFrame==Time.frameCount ? view.SurfaceTexture : null;
 public RenderTexture LensTarget(Camera cam){
  if(disposed||(contract!=Composite.PremulRGBA&&contract!=Composite.Endfield30)||!views.TryGetValue(cam,out var view)||
     view.early||view.external||view.lastFrame!=Time.frameCount||!view.Fits(cam.pixelWidth,cam.pixelHeight,1))return null;
  // The fitted eyewear can extend outside the skinned character bounds.
  view.Full();
  return view.SurfaceTexture;
 }
 public void Prepare(Camera cam){Prepare(cam,0,0);}
 public bool Prepare(Camera cam,int inputWidth,int inputHeight)=>PrepareBatched(cam,inputWidth,inputHeight,null);
 public bool PrepareBatched(Camera cam,int inputWidth,int inputHeight,Batch batch){
  return PrepareCamera(cam,inputWidth,inputHeight,batch,Vision.Visible);
 }
 public int LastLocalLights{get;private set;}
 public bool PrepareCamera(Camera cam,int inputWidth,int inputHeight,Batch batch,Vision mode)=>
  PrepareCamera(cam,inputWidth,inputHeight,batch,mode,false);
 internal bool PrepareOverview(Camera cam,Batch batch=null)=>PrepareCamera(cam,0,0,batch,Vision.Visible,true);
 internal bool PreparePlayer(Camera cam,Batch batch,Vision mode)=>PrepareCamera(cam,0,0,batch,mode,false,true);
 bool PrepareCamera(Camera cam,int inputWidth,int inputHeight,Batch batch,Vision mode,bool overview,bool player=false){
  LastLocalLights=0;
  LastShared=false;LastHeadMaps=LastMaps=LastHosts=0;draws.Clear();Status="unsupported camera";
  if(disposed||!cam)return false;
  var boundsPlanes=batch?.Frustum(cam,inputWidth,inputHeight,overview,player)??planes;
  var input=batch==null?new PortraitInput(cam,inputWidth,inputHeight,false,overview,player):batch.input;
  if(!input.valid){Status=input.rejection;Detach(cam);return false;}
  int w=input.width,h=input.height,samples=input.samples;
  bool external=input.external;
  if(batch==null)planes.Calculate(cam);
  foreach(var item in tracked.Values){
   var s=item.skin;
   if(!s||!s.enabled||!s.gameObject.activeInHierarchy||s.sharedMesh!=item.mesh||s.forceRenderingOff||s.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
   if((input.mask&(1<<s.gameObject.layer))==0||!boundsPlanes.Intersects(s.bounds))continue;
   item.distance=DistanceLod&&!item.preview&&item.anchor?CharacterDetail.Distance(cam,item.anchor.position):0;
   // Toon remains in the scene, including its depth and shadow-caster passes.
   if(supportsFade&&item.distance>=80)continue;
   if(item.host)LastHosts++;
   else if(mode!=Vision.Thermal)item.Rain();
   draws.Add(item);
  }
  if(w<=0||h<=0||draws.Count==0){Status=draws.Count==0?"no visible target":"empty input";Detach(cam);return false;}
  if(mode==Vision.Thermal)return RecordHeat(cam);
  ClearHeat(cam);
  bool early=mode==Vision.Night;
  // Screen-space resolve has no ownership mask. Never run it over a
  // private silhouette. Mixed draws keep their own per-surface passes.
  bool supportsArt=View.SupportsArt(samples);
  bool needEdge=false;
  foreach(var draw in draws)
   if(!draw.ink&&(!supportsArt||draw.artSlots==null)){needEdge=true;break;}
  var paint=needEdge?ResolvePaint():screen;
  bool artOnly=false;
#if UNITY_EDITOR
  LastGeneralInk=false;
#endif
  foreach(var draw in draws){
   draw.stroke=ChooseStroke(draw.ink,draw.artSlots!=null,draw.lines!=null,draw.brushes!=null,
    supportsArt,needEdge&&edge&&edge.passCount>=4);
   artOnly|=draw.stroke!=Stroke.Screen;
#if UNITY_EDITOR
   LastGeneralInk|=draw.stroke==Stroke.General;
#endif
  }
  if(artOnly)paint=screen;
#if UNITY_EDITOR
  LastStroke=draws[0].stroke;
#endif
  bool share=!early&&!artOnly&&batch!=null&&contract!=Composite.Private&&samples==1;
  if(share)foreach(var draw in draws)
   if(draw.glass!=null||draw.veils!=null||draw.distance>55){share=false;break;}
  View current=null;
  var leader=batch?.leader;
  bool append=share&&leader!=null&&leader!=this&&leader.contract==contract&&
   leader.views.TryGetValue(cam,out current)&&current.lastFrame==Time.frameCount&&
   current.external==external&&current.Fits(w,h,samples);
  if(append)Detach(cam);
  else{
   if(views.TryGetValue(cam,out current)&&(!current.Fits(w,h,samples)||current.external!=external||current.early!=early||current.artOnly!=artOnly)){Detach(cam);current=null;}
   if(current==null)views.Add(cam,current=new View(cam,w,h,samples,paint,external,paint==screen?1:0,!artOnly&&contract==Composite.Private?edge:null,early){artOnly=artOnly});
   else if(current.Repair())Repairs++;
  }
  var area=input.Full;
  if(input.local&&contract!=Composite.Private){
   for(int i=0;i<draws.Count;i++){
    var bounds=draws[i].skin.bounds;
    var rect=input.Project(bounds);
    area=i==0?rect:PortraitInput.Union(area,rect);
    if(area.width*area.height>=w*h*.8f)break;
   }
  }
  current.Region(area,append);
  LastMaps=current.Record(draws,shadows,inkPass,Mathf.Clamp(InkPixels,0,outlineStyle?.maximum??0),outlineStyle,append,edge,input.viewport);
  foreach(var draw in draws)LastLocalLights=Mathf.Max(LastLocalLights,draw.scene.Selected);
  LastHeadMaps=current.detailMaps;LastSamples=samples;
  if(batch!=null){
   batch.Active++;
   if(!append){batch.Groups++;batch.leader=share?this:null;}
  }
  LastShared=append;
  Status=early?"night input":append?(external?"shared external":"shared native"):(external?"external":"native");
  return true;
 }
 public bool CompositeTo(Camera cam,RenderTexture dst,int w,int h){
  if(disposed||!cam||!dst||!dst.IsCreated()||!views.TryGetValue(cam,out var v)||v.early||!v.external||v.lastFrame!=Time.frameCount||!v.Fits(w,h,1))return false;
  v.Resolve(dst);return true;
 }
#if UNITY_EDITOR
 public bool LastGeneralInk{get;private set;}
 public string LastStrokeName=>LastStroke.ToString();
 Stroke LastStroke;
#endif
 public void Detach(Camera cam){ClearHeat(cam);ClearView(cam);}
 void ClearView(Camera cam){if(views.TryGetValue(cam,out var v)){v.Dispose();views.Remove(cam);}}
 void DetachAll(){stale.Clear();foreach(var k in thermal.Keys)stale.Add(k);foreach(var k in stale)ClearHeat(k);foreach(var v in views.Values)v.Dispose();views.Clear();}
 public void Dispose(){
  if(disposed)return;disposed=true;
  DetachAll();foreach(var item in tracked.Values)item.Release();tracked.Clear();Free(edge);edge=null;Free(screen);
 }
}
}
