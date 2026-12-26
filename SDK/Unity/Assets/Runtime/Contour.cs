using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public sealed partial class Portrait {
 // The captured alpha is coverage, never an object mask to be expanded over scene geometry.
 static Shader contourShader;
 static Vector4 contourTint,contourParams;
 Material edge;
 Vector4 appliedTint,appliedParams;
 int appliedMask;
 int edgeRevision;
 static float foldMix,foldPixels;
 static Vector4 inkControl=new Vector4(.82f,.68f,0,0);
 Vector4 appliedInk;
 public static void SetInkResponse(float light,float smoothing){
  inkControl=new Vector4(Mathf.Clamp01(light),Mathf.Clamp01(smoothing),0,0);
 }
 static readonly int penId=Shader.PropertyToID("_CBPen"),penST=Shader.PropertyToID("_CBPenST"),
  penTint=Shader.PropertyToID("_CBPenTint");
 // Read material metadata once at registration. Per-frame drawing only binds the cached values.
 struct Pen {
  public Vector4 setup,st;
  public bool face;
  public Texture atlas;
  public Color tint;
  public static Pen Read(Material m,bool guided){
   var tex=m.HasProperty(mainAtlas)?m.GetTexture(mainAtlas):null;
   var tile=tex?m.GetTextureScale("_MainTex"):Vector2.one;
   var offset=tex?m.GetTextureOffset("_MainTex"):Vector2.zero;
   var part=m.HasProperty("_CBPart")?m.GetVector("_CBPart"):Vector4.zero;
   var kind=m.HasProperty("_CBKind")?m.GetVector("_CBKind"):Vector4.zero;
   var mm=m.HasProperty("_CBMmd")?m.GetVector("_CBMmd"):Vector4.zero;
   bool face=part.x>.5f||m.HasProperty("_Face")&&m.GetFloat("_Face")>.5f;
   bool eye=m.HasProperty("_CBEye")&&m.GetVector("_CBEye").x>.5f;
   bool skin=kind.x>.5f||part.w>.5f;
   int wet=m.HasProperty("_RainMaterial")?Mathf.RoundToInt(m.GetFloat("_RainMaterial")):0;
   var width=guided?1f:face?.48f:skin||wet==5?.65f:part.y>.5f?.93f:1;
   var strength=face?.36f:skin||wet==5?.58f:wet==3||part.z>.5f?1:.94f;
   if(eye||wet==6||mm.x>=3)strength=0;
   float cutoff=mm.x==2?(mm.w>.5f?mm.z/Mathf.Max(.001f,mm.y):0):mm.x==1?0:.33f;
   if(mm.x==2&&mm.y<mm.z)strength=0;
   return new Pen{atlas=tex?tex:Texture2D.whiteTexture,st=new Vector4(tile.x,tile.y,offset.x,offset.y),
    tint=m.HasProperty("_Color")?m.GetColor("_Color"):Color.white,setup=new Vector4(width,strength,tex?1:0,cutoff)};
  }
 }
 static readonly int socket=Shader.PropertyToID("_CBInkSocket");
 static readonly int strokeView=Shader.PropertyToID("_CBStrokeViewport"),strokeColor=Shader.PropertyToID("_CBStrokeColor"),
  strokeAtlas=Shader.PropertyToID("_CBStrokeAtlas"),mainAtlas=Shader.PropertyToID("_MainTex");
 public static void SetFoldStyle(float strength,float width,float contrast){
  foldMix=Mathf.Clamp01(strength);foldPixels=Mathf.Clamp(width,0,4);contourParams.w=Mathf.Clamp01(contrast);
 }
 static void Folds(CommandBuffer cmd,Surface draw,Material mat,int targetWidth,int targetHeight,float nativePixels){
  if(!mat||foldMix<=0||foldPixels<=0||draw.distance>=26||mat.passCount<2)return;
  float width=foldPixels*targetHeight/1080f*(1-CharacterDetail.Fade(draw.distance,14,26));
  Color dye=contourTint;
  if(QualitySettings.activeColorSpace==ColorSpace.Linear)dye=dye.linear;
  cmd.SetGlobalVector(strokeView,new Vector4(targetWidth,targetHeight,width,draw.guided?1:0));
  float amount=foldMix*contourParams.x*(1-.85f*Mathf.SmoothStep(0,1,Mathf.Clamp01(nativePixels/1.2f)));
  cmd.SetGlobalVector(strokeColor,new Vector4(dye.r,dye.g,dye.b,amount));
  VectorBinding eye=default,setup=default,transform=default,color=default;
  Texture atlas=null;
  for(int i=0;i<draw.paint.Length;i++){
   if(draw.protectEyes[i]||draw.glass!=null&&draw.glass[i])continue;
   if(draw.lines!=null&&draw.lines.Contains(i))continue;
   var pen=draw.pens[i];
   if(pen.setup.y<=0)continue;
   eye.Write(cmd,socket,pen.face?draw.socketBind:default);
   setup.Write(cmd,penId,pen.setup);transform.Write(cmd,penST,pen.st);
   var tint=pen.tint;
   tint.a=draw.scene.InkExposure;
   color.Write(cmd,penTint,tint);
   if(!ReferenceEquals(atlas,pen.atlas)){
    cmd.SetGlobalTexture(strokeAtlas,pen.atlas);
    atlas=pen.atlas;
   }
   cmd.DrawRenderer(draw.skin,mat,i,1);
  }
  cmd.SetGlobalTexture(strokeAtlas,Texture2D.whiteTexture);
  cmd.SetGlobalVector(socket,Vector4.zero);
  cmd.SetGlobalVector(strokeView,Vector4.zero);
  cmd.SetGlobalVector(strokeColor,Vector4.zero);
  cmd.SetGlobalVector(penId,Vector4.zero);cmd.SetGlobalVector(penST,Vector4.zero);cmd.SetGlobalVector(penTint,Vector4.zero);
 }
 public static void SetContour(Shader shader,Color dye,float opacity,float radius,bool solid){
  if(!shader||contourShader!=shader){
   HasLocalResolve=false;
   if(shader&&shader.isSupported){
    var probe=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
    try{HasLocalResolve=probe.FindPass("LocalPortrait")==4&&probe.FindPass("EdgeResolve")==0;}
    finally{Free(probe);}
   }
  }
  contourShader=shader;
  contourTint=new Vector4(Mathf.Clamp01(dye.r),Mathf.Clamp01(dye.g),Mathf.Clamp01(dye.b),1);
  contourParams=new Vector4(Mathf.Clamp01(opacity*dye.a),Mathf.Clamp(radius,0,3),solid?1:0,contourParams.w);
 }
 public static AssetBundle LoadContourBundle(){
  const string key="CharacterBridge.Edge.bundle";
  using var stream=typeof(Portrait).Assembly.GetManifestResourceStream(key)
   ??throw new System.IO.FileNotFoundException(key);
  using var bytes=new System.IO.MemoryStream();
  stream.CopyTo(bytes);
  return AssetBundle.LoadFromMemory(bytes.ToArray());
 }
 public bool ColoredContour=>edge;
 internal static bool HasLocalResolve {get;private set;}
 Material ResolvePaint(){
  bool on=contourShader&&contourShader.isSupported&&contourParams.x>0&&contourParams.y>0;
  if(edge&&(!on||edge.shader!=contourShader)){
   DetachAll();Free(edge);edge=null;
  }
  if(!on)return screen;
  int mask=contract==Composite.PremulRGB?14:15;
  int mode=contract==Composite.Private?-mask:mask;
  if(edge&&mode!=appliedMask)DetachAll();
  if(!edge){
   DetachAll();
   edge=new Material(contourShader){hideFlags=HideFlags.HideAndDontSave};appliedMask=0;
  }
  if(appliedMask!=mode||appliedTint!=contourTint||appliedParams!=contourParams||appliedInk!=inkControl){
   edge.SetVector("_CBInkControl",inkControl);appliedInk=inkControl;
   edge.SetFloat("_WriteMask",mask);
   edge.SetFloat("_Destination",mode<0?(float)BlendMode.Zero:(float)BlendMode.OneMinusSrcAlpha);
   edge.SetVector("_Dye",contourTint);
   edge.SetVector("_Settings",contourParams);
   appliedMask=mode;appliedTint=contourTint;appliedParams=contourParams;
   ++edgeRevision;
  }
  return mode<0?screen:edge;
 }
}
}
