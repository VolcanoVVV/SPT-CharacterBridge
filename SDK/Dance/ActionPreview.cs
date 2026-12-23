using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace CharacterBridge {
// Isolated, inactive skeleton. No camera, gameplay layers, audio, secondary motion or network events.
internal sealed class ActionPreview : IDisposable {
 const int Capacity=64;
 readonly RenderTexture[] cards=new RenderTexture[Capacity];
 readonly Emote[] owners=new Emote[Capacity];
 readonly int[] ages=new int[Capacity];
 int serial;
 readonly Dictionary<string,Transform> bones=new Dictionary<string,Transform>();
 readonly CommandBuffer buffer=new CommandBuffer{name="CharacterBridge action card"};
 GameObject holder;
 SkinnedMeshRenderer skin;
 Transform[] joints;
 Quaternion[] rest;
 Vector3 origin;
 Mesh mesh;
 ComputeBuffer weights,palette;
 Matrix4x4[] bind;
#if CB_IL2CPP
 Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Matrix4x4> pose;
 Il2CppSystem.Array upload;
#else
 Matrix4x4[] pose;
#endif
 Vector4 framing;
 Material paint;
 MaterialPropertyBlock[] blocks;
 RenderTexture live;
 PlayerTrack track,hoverTrack;
 Emote bound,hover;
 float since,nextFrame,nextCard,settle,slowUntil;
 int first=-1;
 Emote top;
 public Texture Live{get;private set;}
 public Emote Playing=>Live?hover:null;
 public ActionPreview(GameObject prefab,Shader shader){
  try{
   if(!prefab||!shader||!shader.isSupported)throw new InvalidOperationException("Preview assets unavailable");
   holder=new GameObject("CB.ActionPreview"){hideFlags=HideFlags.HideAndDontSave};
   holder.SetActive(false);
   var model=Object.Instantiate(prefab,holder.transform,false);
   skin=model.GetComponentInChildren<SkinnedMeshRenderer>(true);
   if(!skin||!skin.sharedMesh)throw new InvalidOperationException("Missing preview mesh");
   skin.enabled=false;
   origin=skin.transform.localPosition;
   joints=skin.bones;
   rest=new Quaternion[joints.Length];
   for(int i=0;i<joints.Length;i++){
    var joint=joints[i];
    bones.Add(joint.name,joint);
    rest[i]=joint.localRotation;
   }
   mesh=skin.sharedMesh;
   bind=mesh.bindposes;pose=new Matrix4x4[bind.Length];
   if(!SystemInfo.supportsComputeShaders||!mesh.isReadable||bind.Length!=joints.Length)throw new NotSupportedException("Preview skinning unavailable");
   var influence=mesh.boneWeights;
   if(influence.Length!=mesh.vertexCount)throw new NotSupportedException("Preview weights unavailable");
   weights=new ComputeBuffer(influence.Length,32);
#if CB_IL2CPP
   weights.SetData(new Il2CppSystem.Array(influence.Pointer));
   upload=new Il2CppSystem.Array(pose.Pointer);
#else
   weights.SetData(influence);
#endif
   palette=new ComputeBuffer(bind.Length,64);
   var b=mesh.bounds;
   framing=new Vector4(b.center.x,b.center.y,b.center.z, .91f/Mathf.Max(b.extents.x,b.extents.y));
   paint=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
   paint.SetBuffer("_Weights",weights);
   paint.SetBuffer("_Bones",palette);
   var sources=skin.sharedMaterials;
   blocks=new MaterialPropertyBlock[Math.Min(skin.sharedMesh.subMeshCount,sources.Length)];
   for(int i=0;i<blocks.Length;i++){
    var source=sources[i];
    var props=blocks[i]=new MaterialPropertyBlock();
    var texture=source&&source.HasProperty("_MainTex")?source.GetTexture("_MainTex"):null;
    props.SetTexture("_MainTex",texture?texture:Texture2D.whiteTexture);
    props.SetColor("_Tint",source&&source.HasProperty("_Color")?source.GetColor("_Color"):Color.white);
   }
  }catch{Dispose();throw;}
 }
 static RenderTexture Target(int size){
  var rt=new RenderTexture(size,size,16,RenderTextureFormat.ARGB32){
   hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
  };
  if(!rt.Create()){Free(rt);throw new InvalidOperationException("Could not create preview texture");}
  return rt;
 }
 static readonly int Frame=Shader.PropertyToID("_Frame"),White=Shader.PropertyToID("_White");
 void Render(Emote move,float seconds,bool card,RenderTexture dest){
  if(bound!=move){
   track?.ClearFace();
   for(int i=0;i<joints.Length;i++)joints[i].localRotation=rest[i];
   track=!card&&hoverTrack!=null?hoverTrack:new PlayerTrack(move.data,bones,skin);
   if(!card)hoverTrack=track;
   bound=move;
  }
  skin.transform.localPosition=origin;
  track.Sample(track.Phase(seconds));
  var inverse=skin.transform.worldToLocalMatrix;
  // Reserve room for raised arms and acrobatic poses without moving the camera on every step.
  float radius=1/framing.w;
  float reach=0;
  for(int i=0;i<pose.Length;i++){
   var local=inverse*joints[i].localToWorldMatrix;
   pose[i]=local*bind[i];
   float x=Mathf.Abs(local.m03-framing.x),y=Mathf.Abs(local.m13-framing.y);
   reach=Mathf.Max(reach,Mathf.Max(x,y));
  }
#if CB_IL2CPP
  palette.SetData(upload);
#else
  palette.SetData(pose);
#endif
  var frame=framing;
  frame.w=1/Mathf.Max(radius,reach+radius*.18f);
  buffer.Clear();
  buffer.SetRenderTarget(dest);
  buffer.ClearRenderTarget(true,true,Color.clear);
  for(int i=0;i<blocks.Length;i++){
   var props=blocks[i];
   props.SetVector(Frame,frame);props.SetFloat(White,card?1:0);
   buffer.DrawMesh(mesh,Matrix4x4.identity,paint,i,0,props);
  }
  Graphics.ExecuteCommandBuffer(buffer);
 }
 public Texture Card(Emote a){
  if(a==null)return null;
  for(int i=0;i<Capacity;i++)if(owners[i]==a&&cards[i]&&cards[i].IsCreated()){
   ages[i]=++serial;return cards[i];
  }
  return null;
 }
 internal void Capture(Emote a){
  int slot=0;
  for(int i=0;i<Capacity;i++){
   if(owners[i]==a||owners[i]==null){slot=i;break;}
   if(ages[i]<ages[slot])slot=i;
  }
  if(!cards[slot])cards[slot]=Target(96);
  if(!cards[slot].IsCreated())cards[slot].Create();
  Render(a,2f,true,cards[slot]);
  owners[slot]=a;ages[slot]=++serial;
 }
 public void Hide(){
  hover=top=null;Live=null;first=-1;hoverTrack=null;
 }
 public void Step(WheelState s,float now,bool animate,bool thumbnails,float frameSeconds){
  var head=s.shown.Count>s.first?s.shown[s.first]:null;
  if(first!=s.first||top!=head){first=s.first;top=head;settle=now+.17f;}
  var a=animate?s.PreviewMove:null;
  if(a!=hover){hover=a;hoverTrack=null;since=now;Live=null;nextFrame=now+.32f;}
  if(s.Manipulating||now<settle||now<slowUntil||frameSeconds>.05f)return;
  bool playing=hover!=null&&now>=nextFrame;
  // Fill one visible cell between preview frames, never draw two poses in the same frame.
  if(!playing&&(!thumbnails||now<nextCard))return;
  var start=System.Diagnostics.Stopwatch.GetTimestamp();
  if(playing){
   if(!live)live=Target(320);
   if(!live.IsCreated())live.Create();
   Render(hover,Mathf.Max(0,now-since-.32f),false,live);
   Live=live;
   nextFrame=now+(frameSeconds>.026f?.125f:1f/15);
  }else{
   int end=Math.Min(s.shown.Count,s.first+s.Rows*s.Columns);
   nextCard=now+(frameSeconds>.026f?.2f:hover!=null?.12f:.075f);
   for(int j=s.first;j<end;j++){
    var move=s.shown[j];
    if(move.data==null||Card(move))continue;
    Capture(move);break;
   }
  }
  double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
  if(ms>3)slowUntil=now+(ms>8?.6f:.2f);
 }
 static void Free(Object o){
  if(!o)return;
  if(Application.isPlaying)Object.Destroy(o);else Object.DestroyImmediate(o);
 }
 public void Dispose(){
  Hide();buffer.Release();
  foreach(var rt in cards)Free(rt);
  weights?.Release();palette?.Release();Free(live);Free(paint);Free(holder);
 }
}
}
