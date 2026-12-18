using System;
using System.Collections.Generic;
using UnityEngine;

namespace com.volcano.characterbridge {
// A role owns its controls. Only the per-instance layer below touches a renderer.
public sealed class FacePose {
 public enum Policy { Blend, DefaultOnly, AnimationOnly }
 public sealed class Channel {
  public string key,title,group;
  public int shape,lids,morph;
  public float value;
 }
 public readonly List<Channel> channels=new List<Channel>();
 public Policy mode;
 public float animation=.5f;
 public bool enabled=true;
 public bool selected;
 public float micro=1f,shortest=3,longest=5;
 public FacePose(Mesh mesh,PmxPerformance data){
  if(!mesh)return;
  var used=new HashSet<int>();
  void Add(string key,string group,string title,int lids,string name,string aliases){
   int morph=-1,id=-1;
   if(data!=null&&name.Length>0){
    foreach(string candidate in name.Split('|')){
     morph=Array.FindIndex(data.morphs,m=>m.name==candidate&&!string.IsNullOrEmpty(m.shape));
     if(morph>=0)break;
    }
    if(morph>=0)id=mesh.GetBlendShapeIndex(data.morphs[morph].shape);
   }
   if(id<0&&aliases.Length>0)foreach(string candidate in aliases.Split('|')){
    id=mesh.GetBlendShapeIndex(candidate);
    if(id>=0){morph=-1;break;}
   }
   if(id>=0&&used.Add(id))channels.Add(new Channel{key=key,group=group,title=title,lids=lids,shape=id,morph=morph});
  }
  // Semantic MMD names and standard SDK aliases only. Never expose arbitrary
  // non-facial morphs as facial controls.
  void Mouth(string k,string label,string source,string alias="")=>Add(k,"嘴部",label,0,source,alias);
  Mouth("open","张嘴 · 啊","あ|あ２","jaw_open_pose");
  Mouth("i","横向开口 · 咿","い","mouth_i");
  Mouth("u","嘟嘴 · 呜","う","mouth_u|phoneme_oo_pose");
  Mouth("e","扁口 · 诶","え","mouth_e");
  Mouth("o","圆口 · 哦","お","mouth_o");
  Mouth("wide","嘴唇拉宽","口横広げ","lip_corner_wide_pose");
  Mouth("narrow","嘴唇收窄","口横狭め","lip_corner_narrow_pose");
  Mouth("lift","嘴角上扬","口角上げ|にっこり","grin|smile_pose");
  Mouth("lower","嘴角下压","口角下げ|∧","frown|frown_pose");
  Mouth("grin","咧嘴笑","ワ|にやり");
  Mouth("cat","弯嘴","ω");Mouth("tongue","吐舌","ぺろっ|てへぺろ","tongue");
  void Brow(string k,string label,string source,string alias="")=>Add(k,"眉毛",label,0,source,alias);
  Brow("browUp","抬眉","上","brow_up|brow_up_pose");
  Brow("browDown","压眉","下|+下","brow_down|brow_down_pose");
  Brow("browSad","八字眉","困る");Brow("browMad","皱眉","怒り");
  Brow("browFirm","认真眉","真面目");Brow("browJoy","笑眉","にこり");
  foreach(string side in new[]{"L","R"}){
   string s=side=="L"?"左":"右";
   int mask=side=="L"?1:2;
   Brow("raise"+side,s+"侧抬眉",s+"上",side+"_brow_up_pose");
   Brow("lower"+side,s+"侧压眉",s+"下",side+"_brow_down_pose");
   Add("upper"+side,"眼睑",s+"上眼睑下压",mask,"",side+"_upper_lid_pose");
   Add("lowerLid"+side,"眼睑",s+"下眼睑上提",mask,"",side+"_lower_lid_pose");
   Add("close"+side,"眼睑",s+"眼闭合",mask,"",side+"_blink_pose");
  }
  Add("wideEye","眼部","睁大双眼",3,"びっくり","surprise|wide_pose");
  Add("halfEye","眼部","半睁眼",3,"じと目","");
  Add("softEye","眼部","笑眼",3,"笑い|笑い++","");
  Add("sharpEye","眼部","锐利眼神",3,"ｷﾘｯ","");
  Add("pupilSize","眼部","缩小瞳孔",0,"瞳小","");
  Add("catchlight","眼部","减弱眼部高光",0,"ハイライト消","");
 }
 public struct Mix {
  public float manual,clip;
  public static Mix Normal=>new Mix{manual=1,clip=1};
 }
 public Mix Resolve(bool preview,bool dancing,bool authored,float weight){
  if(!enabled&&!preview)return new Mix{clip=1};
  if(!dancing||(!selected&&mode!=Policy.DefaultOnly))return Mix.Normal;
  if(mode==Policy.Blend&&!authored)return Mix.Normal;
  float a=mode==Policy.DefaultOnly?0:mode==Policy.AnimationOnly?1:Mathf.Clamp01(animation);
  return new Mix{manual=Mathf.Lerp(1,1-a,weight),clip=a};
 }
}

// Native channels are restored before the next clip sample. PMX channels join
// the morph graph in PmxPlayer, which already provides easing and restoration.
internal sealed class NativeFace {
 readonly SkinnedMeshRenderer skin;
 readonly int left,right;
 readonly List<(int index,float weight)> restore=new List<(int,float)>();
 public NativeFace(SkinnedMeshRenderer s){
  skin=s;left=s.sharedMesh.GetBlendShapeIndex("L_blink_pose");right=s.sharedMesh.GetBlendShapeIndex("R_blink_pose");
 }
 public void Clear(){
  if(skin)foreach(var pair in restore)skin.SetBlendShapeWeight(pair.index,pair.weight);
  restore.Clear();
 }
 public void Apply(FacePose pose,float gain){
  if(pose==null||gain<=0)return;
  float Lid(int i)=>i<0?0:Mathf.Clamp01(skin.GetBlendShapeWeight(i)*.01f);
  // Combine a manual close with the existing blink first. Suppress the
  // corresponding partial lid deltas as the full blink takes over.
  for(int pass=0;pass<2;pass++)foreach(var c in pose.channels){
   if(c.morph>=0||c.value<=0)continue;
   bool closing=c.shape==left||c.shape==right;
   if(closing!=(pass==0))continue;
   float before=skin.GetBlendShapeWeight(c.shape);
   float closed=Mathf.Max((c.lids&1)!=0?Lid(left):0,(c.lids&2)!=0?Lid(right):0);
   float value=before+100*c.value*gain*(1-closed);
   restore.Add((c.shape,before));skin.SetBlendShapeWeight(c.shape,Mathf.Clamp(value,0,100));
  }
 }
}
}
