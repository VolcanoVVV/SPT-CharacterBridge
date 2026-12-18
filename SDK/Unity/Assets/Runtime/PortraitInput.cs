using UnityEngine;
using UnityEngine.Rendering;
namespace com.volcano.characterbridge {
 // Pure Unity input boundary. External sizes describe a caller-owned resolve.
 internal readonly struct PortraitInput {
  public readonly int width,height,samples,mask;
  public readonly bool valid,external,local;
  readonly Matrix4x4 clip;
  readonly float near;
  public Rect Full=>new Rect(0,0,width,height);
  public PortraitInput(Camera cam,int w,int h,bool crop){
   external=w>0&&h>0;
   width=external?w:cam.scaledPixelWidth;
   height=external?h:cam.scaledPixelHeight;
   mask=cam.cullingMask;
   samples=external?1:Samples(cam);
   var rect=cam.rect;
   bool full=rect==new Rect(0,0,1,1);
   bool corner=external&&rect.x==0f&&rect.y==0f&&rect.width>0f&&rect.width<1f&&Mathf.Approximately(rect.width,rect.height);
   bool supported=cam.cameraType==CameraType.Game||(cam.cameraType==CameraType.Preview&&cam.targetTexture);
   valid=supported&&!cam.stereoEnabled&&(full||corner)&&width>0&&height>0;
   local=valid&&crop&&!external&&full&&samples==1&&!cam.orthographic&&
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
  if(output && (!cam.allowHDR || UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsHDRFormat(output.graphicsFormat)))return output.antiAliasing;
  return cam.allowMSAA&&path==RenderingPath.Forward?Mathf.Max(1,QualitySettings.antiAliasing):1;
 }

 }
}
