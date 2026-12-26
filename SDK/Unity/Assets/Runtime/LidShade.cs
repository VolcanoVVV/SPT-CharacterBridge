using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CharacterBridge {
public enum EyeShadowMode { Automatic, Native, Shader, Hybrid }

// Calibrate in the authored head's bind frame. The original skinned renderer
// supplies depth, animation, occlusion and per-vertex optical tags.
public sealed class LidMap {
 internal readonly int[] regions;
 internal readonly Vector4 left,right;
 internal readonly Matrix4x4 inverseBind;
 internal readonly int head;
 public bool Mixed {get;private set;}
 public bool White {get;private set;}
 public bool Iris {get;private set;}
 internal readonly bool swap;
 public bool Ready=>regions!=null;
 struct Box {
  Vector3 min,max;
  public int count;
  public void Add(Vector3 v){
   if(count++==0)min=max=v;
   else{min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
  }
  public Vector4 Rect(){
   var c=(min+max)*.5f;var size=max-min;
   return new Vector4(c.x,c.y,size.x*.5f,size.y*.5f);
  }
 }
 static int Tag(float value)=>Mathf.Abs(value-2)<.02f?2:Mathf.Abs(value-4)<.02f?1:0;
 internal LidMap(Profile profile,SkinnedMeshRenderer skin,EyePart[] slots){
  var mesh=skin.sharedMesh;
  if(!mesh||!mesh.isReadable||mesh.subMeshCount!=slots.Length)return;
  Transform[] bones=skin.bones;var bind=mesh.bindposes;
  head=Array.FindIndex(bones,x=>x&&(x.name=="head"||x.name=="Base HumanHead"||x.name==profile.art?.role?.gaze?.head));
  if(head<0||head>=bind.Length)return;
  inverseBind=bind[head].inverse;
  var center=inverseBind.m03;
  var position=mesh.vertices;
  var materials=skin.sharedMaterials;
#if CB_IL2CPP
  var ids=new Il2CppSystem.Collections.Generic.List<int>();
  var tags=new Il2CppSystem.Collections.Generic.List<Vector4>();
#else
  var ids=new List<int>();
  var tags=new List<Vector4>();
#endif
  int[] eligible=new int[slots.Length];
  var iris=new Box[2];var white=new Box[2];
  for(int j=0;j<slots.Length;j++){
   int plane=slots[j]==EyePart.White?1:slots[j]==EyePart.Iris?2:0;
   if(plane==0){
    var m=materials[j];
    if(!m.HasProperty("_CBEye")||Mathf.Abs(m.GetVector("_CBEye").x)<.5f)continue;
    if(tags.Count==0)mesh.GetUVs(4,tags);
    if(tags.Count!=position.Length)continue;
    plane=3;
   }
   mesh.GetIndices(ids,j);
   int accepted=0;
   for(int t=0,count=ids.Count;t<count;t++){
    int i=ids[t];
    int kind=plane==3?Tag(tags[i].w):plane;
    if(kind==0)continue;
    Iris|=kind==2;White|=kind==1;
    var v=position[i];int side=v.x<center?0:1;
    if(kind==2)iris[side].Add(v);else white[side].Add(v);
    accepted++;
   }
   if(accepted>0){eligible[j]=plane;Mixed|=plane==3;}
  }
  var source=iris[0].count>=6&&iris[1].count>=6?iris:white;
  if(source[0].count<6||source[1].count<6)return;
  left=source[0].Rect();right=source[1].Rect();
  float gap=right.x-left.x;
  if(!(gap*profile.scale>.012f&&gap*profile.scale<.22f))return;
  foreach(var rect in new[]{left,right})
   if(!(rect.z>gap*.05f&&rect.z<gap*.89f&&rect.w>gap*.04f&&rect.w<gap*.77f))return;
  if(Mathf.Abs(left.y-right.y)>gap*.35f)return;
  // The vertex side of a left wink is exporter-dependent. Resolve this once
  // from the displacement field, never from the viewing direction.
  int wink=mesh.GetBlendShapeIndex("L_blink_pose");
  if(wink>=0&&mesh.GetBlendShapeFrameCount(wink)>0){
#if CB_IL2CPP
   // Unity writes into this array. Never marshal an output argument through a temporary copy.
   var delta=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(mesh.vertexCount);
   mesh.GetBlendShapeFrameVertices(wink,mesh.GetBlendShapeFrameCount(wink)-1,delta,BlendShapeBuffers.Empty,BlendShapeBuffers.Empty);
#else
   var delta=new Vector3[mesh.vertexCount];
   mesh.GetBlendShapeFrameVertices(wink,mesh.GetBlendShapeFrameCount(wink)-1,delta,null,null);
#endif
   double moment=0;
   for(int j=0;j<position.Length;j++)moment+=(position[j].x-center)*delta[j].sqrMagnitude;
   swap=moment>0;
  }
  regions=eligible;
 }
}
public sealed class LidShade:IDisposable {
 readonly LidMap map;
 readonly EyeSettings settings;
 readonly Transform anchor;
 readonly Material pass;
 readonly bool native;
 readonly int leftId,rightId;
 float left,right,strength;
 public float NativeWeight {get;private set;}=1;
 public float ShaderOpacity=>strength;
 public bool Available=>pass&&anchor;
 static readonly int TransformId=Shader.PropertyToID("_CBLidToBind"),A=Shader.PropertyToID("_CBLidA"),B=Shader.PropertyToID("_CBLidB"),
  Shape=Shader.PropertyToID("_CBLidShape"),Tone=Shader.PropertyToID("_CBLidTone"),Blend=Shader.PropertyToID("_CBLidBlend"),
  Env=Shader.PropertyToID("_CBLidEnv"),Extra=Shader.PropertyToID("_CBLidExtra"),Region=Shader.PropertyToID("_CBLidRegion"),
  Atlas=Shader.PropertyToID("_CBLidAtlas");
 internal LidShade(EyeLayout layout,SkinnedMeshRenderer skin,EyeSettings values,bool attached){
  map=layout.lids;settings=values;native=layout.shadow>=0;
  if(native||!attached||map==null||!map.Ready||!EyeDriver.Filter||EyeDriver.Filter.passCount<2)return;
  var bones=skin.bones;
  if(map.head>=bones.Length||!bones[map.head])return;
  anchor=bones[map.head];
  int l=skin.sharedMesh.GetBlendShapeIndex("L_blink_pose"),r=skin.sharedMesh.GetBlendShapeIndex("R_blink_pose");
  leftId=map.swap?r:l;rightId=map.swap?l:r;
  pass=new Material(EyeDriver.Filter){hideFlags=HideFlags.HideAndDontSave};
  // Some combined corneas sit in front of the depth-writing sclera. Only
  // validated optical tags receive this pass. Foreground hair still occludes it.
  pass.SetInt("_CBLidDepth",(int)(map.Mixed?CompareFunction.LessEqual:CompareFunction.Equal));
 }
 public static float Fraction(EyeShadowMode mode,bool native,bool ready,float mix){
  // Keep the legacy mode values and API. A native slot owns the full opacity budget.
  return native||!ready||mode==EyeShadowMode.Native?0:1;
 }
 public void Begin(SkinnedMeshRenderer skin){
  float share=Fraction(settings.mode,native,Available,settings.hybrid);
  NativeWeight=1-share;
  if(share==0){strength=0;return;}
  strength=share*(settings.opacity<0?.32f:Mathf.Clamp01(settings.opacity));
  float Read(int index)=>index<0?0:Mathf.Clamp01(skin.GetBlendShapeWeight(index)*.01f);
  left=Read(leftId);right=Read(rightId);
 }
 public void FromNative(float alpha){strength=(1-NativeWeight)*Mathf.Clamp01(alpha);}
 internal bool CanRecord(float distance)=>settings.enabled&&strength>.0001f&&distance<28&&Available;
 internal void Record(CommandBuffer cmd,SkinnedMeshRenderer skin,Material mat,int slot,EyeLight light,float distance,bool night,ref bool bound){
  if(slot>=map.regions.Length)return;
  int kind=map.regions[slot];if(kind==0)return;
  var s=settings;
  if(!bound){
   float gain=strength*(1-CharacterDetail.Fade(distance,14,28));
   var color=s.shadowColor;
   float warmth=s.shadowTint;
   cmd.SetGlobalMatrix(TransformId,map.inverseBind*anchor.worldToLocalMatrix);
   cmd.SetGlobalVector(A,map.left);cmd.SetGlobalVector(B,map.right);
   cmd.SetGlobalVector(Shape,new Vector4(s.coverage,s.softness,s.curve,s.offset));
   cmd.SetGlobalVector(Tone,new Vector4(Mathf.Clamp01(color.r+.18f*warmth),Mathf.Clamp01(color.g),Mathf.Clamp01(color.b-.18f*warmth),gain));
   cmd.SetGlobalVector(Blend,new Vector4(s.irisShadow,s.whiteShadow,s.highlightGuard,s.shade));
   cmd.SetGlobalVector(Env,new Vector4(light.direction.x,light.direction.y,light.level,light.beam));
   cmd.SetGlobalVector(Extra,new Vector4(s.socket,s.sphere,s.lash,night?0:s.tear));
   bound=true;
  }
  cmd.SetGlobalVector(Region,new Vector4(kind,left,right,s.cornea));
  var tex=mat.HasProperty("_MainTex")?mat.GetTexture("_MainTex"):null;
  cmd.SetGlobalTexture(Atlas,tex?tex:Texture2D.grayTexture);
  cmd.DrawRenderer(skin,pass,slot,1);
  cmd.SetGlobalTexture(Atlas,Texture2D.grayTexture);
 }
 public void Dispose(){EyeDriver.Free(pass);}
}
public sealed partial class Portrait {
 public void BindLids(SkinnedMeshRenderer skin,LidShade value){
  if(skin&&tracked.TryGetValue(skin,out var draw))draw.lids=value;
 }
}
}
