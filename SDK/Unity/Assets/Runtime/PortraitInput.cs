using UnityEngine;
using UnityEngine.Rendering;
namespace CharacterBridge {
 // Interop generates wrappers even for engine calls stripped from the player.
 // Resolve optional capabilities once, never by throwing from a camera callback.
 internal static class PortraitPlatform {
#if CB_IL2CPP
  static bool Has(string method)=>Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall("UnityEngine."+method)!=System.IntPtr.Zero;
  internal static readonly bool Scaled=Has("Camera::get_scaledPixelWidth_Injected")&&Has("Camera::get_scaledPixelHeight_Injected");
  internal static readonly bool Stereo=Has("Camera::get_stereoEnabled_Injected");
  static readonly bool xrActive=Has("XR.XRSettings::get_isDeviceActive");
  internal static bool DeviceActive=>xrActive&&UnityEngine.XR.XRSettings.isDeviceActive;
  internal static readonly bool CameraAA=Has("Camera::get_allowMSAA_Injected");
  internal static readonly bool BufferCount=Has("Camera::get_commandBufferCount_Injected");
  // Unity can generate both managed wrappers even when the player strips
  // either native call. Only record a scissor if we can also reset it.
  internal static readonly bool Scissor=Has("Rendering.CommandBuffer::EnableScissorRect_Injected")&&
   Has("Rendering.CommandBuffer::DisableScissorRect_Injected");
  internal static readonly bool Submesh=Has("Mesh::GetSubMesh_Injected");
  internal static readonly bool Motion=Has("SkinnedMeshRenderer::get_skinnedMotionVectors_Injected")&&Has("SkinnedMeshRenderer::set_skinnedMotionVectors_Injected");
  internal static readonly bool CheckSamples=Has("SystemInfo::GetRenderTextureSupportedMSAASampleCount_Injected");
  internal static readonly bool BlendFormats=Has("SystemInfo::SupportsBlendingOnRenderTextureFormatNative");
  internal static readonly bool Hdr=Has("Experimental.Rendering.GraphicsFormatUtility::IsHDRFormat");
#else
#if UNITY_EDITOR
  internal static bool Scissor=true; // Exercise stripped-player fallback in the camera tests.
#else
  internal static readonly bool Scissor=true;
#endif
  internal static bool DeviceActive=>false;
  internal static readonly bool Scaled=true,Stereo=true,CameraAA=true,BufferCount=true,Submesh=true,Motion=true,CheckSamples=true,BlendFormats=true,Hdr=true;
#endif
  internal static int Samples(RenderTexture target){
#if CB_IL2CPP
   return target.descriptor.msaaSamples;
#else
   return target.antiAliasing;
#endif
  }
 }
 // Pure Unity input boundary. External sizes describe a caller-owned resolve.
 internal readonly struct PortraitInput {
  public readonly int width,height,samples,mask;
  public readonly bool valid,external,local;
  public readonly Rect viewport;
  public readonly string rejection;
  readonly Matrix4x4 clip;
  readonly float near;
  public Rect Full=>new Rect(0,0,width,height);
  // EFT 5 can report stereoEnabled on both Camera_inventory and the
  // RenderStack game camera. Only a game camera routed by the player
  // adapter may accept a mono backbuffer. Preview always requires a texture.
  internal static bool MonoPreview(RenderTextureDescriptor target,Camera.MonoOrStereoscopicEye eye)=>
   eye==Camera.MonoOrStereoscopicEye.Mono&&target.dimension==TextureDimension.Tex2D&&
   target.volumeDepth==1&&target.vrUsage==VRTextureUsage.None;
  internal static bool AcceptEye(bool stereo,bool overview,RenderTexture target,Camera.MonoOrStereoscopicEye eye,
                                 bool player=false,bool deviceActive=false){
   if(player){
    if(overview||deviceActive||eye!=Camera.MonoOrStereoscopicEye.Mono)return false;
    return !target||MonoPreview(target.descriptor,eye);
   }
   return overview&&target?MonoPreview(target.descriptor,eye):!stereo;
  }
  internal static bool PlayerEye(Camera camera)=>camera&&camera.cameraType==CameraType.Game&&
   AcceptEye(StereoFlag(camera),false,camera.targetTexture,camera.stereoActiveEye,true,PortraitPlatform.DeviceActive);
  static bool StereoFlag(Camera camera)=>PortraitPlatform.Stereo&&camera.stereoEnabled;
  public PortraitInput(Camera cam,int w,int h,bool crop):this(cam,w,h,crop,false){}
  internal PortraitInput(Camera cam,int w,int h,bool crop,bool overview,bool player=false){
   external=w>0&&h>0;
   width=external?w:PortraitPlatform.Scaled?cam.scaledPixelWidth:cam.pixelWidth;
   height=external?h:PortraitPlatform.Scaled?cam.scaledPixelHeight:cam.pixelHeight;
   mask=cam.cullingMask;
   samples=external?1:Samples(cam);
   var rect=cam.rect;
   bool full=rect.x==0f&&rect.y==0f&&rect.width==1f&&rect.height==1f;
   var target=(overview||player)&&!external?cam.targetTexture:null;
   // A deferred model camera can use just part of its UI texture. Its depth
   // attachment still spans the whole texture. Restrict geometry to pixelRect,
   // keeping SV_Position, mask textures and the final resolve in target space.
   bool layout=!full&&target;
   if(target&&(layout||width<=0||height<=0)){
    width=target.width;height=target.height;
   }
   // FPS Camera RS uses an origin-aligned rect as the input resolution of
   // RenderStack. With no explicit texture, CameraTarget's depth is local:
   // 2560x1440 for a 2/3 view on a 3840x2160 display. Keep the camera's
   // (scaled) pixel size, never expand it to the presentation resolution.
   bool playerInput=player&&!external&&!target&&rect.x==0f&&rect.y==0f&&
    rect.width>0f&&rect.height>0f&&rect.width<=1f&&rect.height<=1f;
   viewport=layout?cam.pixelRect:new Rect(0,0,width,height);
   bool corner=external&&rect.x==0f&&rect.y==0f&&rect.width>0f&&rect.width<1f&&Mathf.Approximately(rect.width,rect.height);
   bool supported=cam.cameraType==CameraType.Game||(cam.cameraType==CameraType.Preview&&cam.targetTexture);
   bool invalidEye=player?!PlayerEye(cam):
    !AcceptEye(StereoFlag(cam),overview,target,target?cam.stereoActiveEye:Camera.MonoOrStereoscopicEye.Mono);
   rejection=!supported?"camera type":
    invalidEye?"stereo or layered target":
    !full&&!corner&&!layout&&!playerInput?"partial backbuffer":
    width<=0||height<=0?"empty target":
    layout&&!(viewport.width>0&&viewport.height>0&&viewport.x>=0&&viewport.y>=0&&
     viewport.xMax<=width+.01f&&viewport.yMax<=height+.01f)?"invalid viewport":null;
   valid=rejection==null;
   local=valid&&crop&&PortraitPlatform.Scissor&&!external&&full&&samples==1&&!cam.orthographic&&
    SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11&&
    cam.pixelWidth==width&&cam.pixelHeight==height&&!cam.allowDynamicResolution;
   clip=local?cam.projectionMatrix*cam.worldToCameraMatrix:Matrix4x4.identity;
   near=cam.nearClipPlane;
  }
  public static Rect Union(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin),Mathf.Min(a.yMin,b.yMin),Mathf.Max(a.xMax,b.xMax),Mathf.Max(a.yMax,b.yMax));
  // Restrict the last source-over draw only. The camera depth, color buffer,
  // projection, UVs, alpha and shadow passes retain their native resolution.
  public Rect Project(Bounds b){
   Vector3 min=b.min,max=b.max;
   float l=1,r=-1,t=-1,d=1;
   if(!local||!(b.extents.sqrMagnitude>0))return Full;
   for(int k=0;k<8;k++){
    Vector4 q=clip*new Vector4((k&1)==0?min.x:max.x,(k&2)==0?min.y:max.y,(k&4)==0?min.z:max.z,1);
    if(!(q.w>near))return Full;
    float x=q.x/q.w,y=q.y/q.w;
    if(!(Mathf.Abs(x)<10000&&Mathf.Abs(y)<10000))return Full;
    l=Mathf.Min(l,x);r=Mathf.Max(r,x);t=Mathf.Max(t,y);d=Mathf.Min(d,y);
   }
   if(r<=l||t<=d||r<=-1||l>=1||d>=1||t<=-1)return Full;
   // Leave a margin for outlines and animation. Round out to reduce re-recording.
   float pad=Mathf.Max(32,height*.025f);
   int Low(float v,int size)=>Mathf.Max(0,32*Mathf.FloorToInt(((v+1)*.5f*size-pad)/32));
   int High(float v,int size)=>Mathf.Min(size,32*Mathf.CeilToInt(((v+1)*.5f*size+pad)/32));
   return Rect.MinMaxRect(Low(l,width),Low(d,height),High(r,width),High(t,height));
  }
 static int Samples(Camera cam){
  // BindVisible pairs our color with the scene depth at AfterForwardAlpha.
  // A deferred camera can resolve into a multisampled UI texture even
  // though the G-buffer and its depth are single-sampled.
  var path=cam.actualRenderingPath;
  if(path==RenderingPath.DeferredShading)return 1;
  var output=cam.targetTexture;
  if(output && (!cam.allowHDR || !PortraitPlatform.Hdr || UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsHDRFormat(output.graphicsFormat)))return PortraitPlatform.Samples(output);
  return PortraitPlatform.CameraAA&&cam.allowMSAA&&path==RenderingPath.Forward?Mathf.Max(1,QualitySettings.antiAliasing):1;
 }

 }
}
