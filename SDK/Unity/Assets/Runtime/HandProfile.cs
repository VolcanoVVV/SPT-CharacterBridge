using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace CharacterBridge {
// Shared between the full-body rig and the standalone first-person solver.
[Serializable] public class Palm {public string wrist,forward,left,right;public string[] fingers;}
[Serializable] public class Joint {public string source,driver;}
[Serializable] public class Limb {public string start,mid,end;public float tipLift;}
[Serializable] public partial class Profile {
 [NonSerialized] public HandProfile hands;
 [NonSerialized] public PackageContract package;
 public int renderApi;
 public string[] selectors;
 public string id,root,firstPerson;
 public Joint[] joints;
 public Limb[] chains;
 public Palm[] palms;
 public float scale,ik,viewMix,rootLift,studioGain;

 // Validate managed metadata before accessing any native objects.
 public void Validate(){
  if(string.IsNullOrEmpty(id)||selectors==null||selectors.Length==0)throw new InvalidDataException("Invalid profile selectors");
  foreach(char c in id)if(!char.IsLetterOrDigit(c))throw new InvalidDataException("Invalid profile ID");
  var names=new HashSet<string>(StringComparer.Ordinal);
  foreach(var key in selectors)if(string.IsNullOrEmpty(key)||!names.Add(key))throw new InvalidDataException("Invalid profile selectors");
  if(!(scale>.25f&&scale<4&&ik>=0&&ik<=1&&viewMix>=0&&viewMix<=1))throw new InvalidDataException("Invalid scale, IK or view mix");
  if(!(Math.Abs(rootLift)<.35f&&studioGain>=0&&studioGain<=1.5f))throw new InvalidDataException("Invalid offsets");
  if(joints==null||chains==null)throw new InvalidDataException("Missing rig");
  names.Clear();
  var drivers=new HashSet<string>(StringComparer.Ordinal);
  foreach(var joint in joints)
   if(joint==null||string.IsNullOrEmpty(joint.source)||string.IsNullOrEmpty(joint.driver)||
      !names.Add(joint.source)||!drivers.Add(joint.driver))
    throw new InvalidDataException("Invalid or duplicate joint");
  if(!names.Contains(root))throw new InvalidDataException("Missing root");
  foreach(var limb in chains)
   if(limb==null||!(Math.Abs(limb.tipLift)<.15f)||limb.start==limb.mid||limb.mid==limb.end||limb.start==limb.end||
      !names.Contains(limb.start)||!names.Contains(limb.mid)||!names.Contains(limb.end))
    throw new InvalidDataException("Invalid limb");
  if(palms!=null)foreach(var palm in palms){
   if(palm==null||!names.Contains(palm.wrist)||!names.Contains(palm.forward)||!names.Contains(palm.left)||
      !names.Contains(palm.right)||palm.fingers==null)throw new InvalidDataException("Invalid palm");
   foreach(var finger in palm.fingers)if(!names.Contains(finger))throw new InvalidDataException("Missing finger joint");
  }
 }
}
public sealed partial class MotionContacts {
 public enum Quality { Legacy, Low, Medium, High, Ultra }
}
public interface FirstPersonContacts {
 MotionContacts.Quality ContactQuality {set;}
}
public interface FirstPersonPose : IDisposable {
 bool Valid {get;}
 float Scale {get;}
 void Sample(float strength);
}

// Dimensions in metres after uniform author scale. Only anatomical data is serialized.
[Serializable] public sealed class HandProfile {
#if CB_IL2CPP
 [System.Text.Json.Serialization.JsonRequired]
#endif
 public int version=2,vertices;
 public string role;
 public float scale;
 [Serializable] public sealed class Side {
  public float width,reach;
  public float[] lengths;
  public bool Valid(){
   if(!(width>.009f&&width<.175f&&reach>.015f&&reach<.24f)||lengths==null||lengths.Length!=10)return false;
   foreach(float v in lengths)if(!(v>.001f&&v<.14f))return false;
   return true;
  }
 }
 public Side[] sides;
 internal const float PadExtension=.68f;
 internal static Vector3 ContactCenter(Vector3 forward,Vector3 across,int side,float depth)=>
  forward*.78f+PadFit.Normal(forward,across,side)*depth;
 internal static string Prefix(int h)=>h==0?"Base HumanL":"Base HumanR";
 public bool Valid(Profile p,int count)=>version==2&&p.id==role&&vertices==count&&Math.Abs(scale-p.scale)<1e-5f&&
  sides?.Length==2&&sides[0]!=null&&sides[1]!=null&&sides[0].Valid()&&sides[1].Valid();
 public static HandProfile Resolve(Profile p,SkinnedMeshRenderer skin){
  if(p.hands!=null&&p.hands.Valid(p,skin.sharedMesh.vertexCount))return p.hands;
  return p.hands=Measure(p,skin);
 }
 public static HandProfile Measure(Profile p,SkinnedMeshRenderer skin){
  var names=new Dictionary<string,int>();
  var bones=skin.bones;var bind=skin.sharedMesh.bindposes;
  if(bind.Length!=bones.Length)return null;
  for(int i=0;i<bones.Length;i++)if(bones[i])names[bones[i].name]=i;
  var points=new Dictionary<string,Vector3>();
  foreach(var j in p.joints)if(names.TryGetValue(j.source,out int k))
   points[j.driver]=(Vector3)bind[k].inverse.GetColumn(3)*p.scale;
  var result=new HandProfile{role=p.id,scale=p.scale,vertices=skin.sharedMesh.vertexCount,sides=new Side[2]};
  for(int h=0;h<2;h++){
   string key=Prefix(h);
   if(!points.TryGetValue(key+"Palm",out var wrist))return null;
   var side=result.sides[h]=new Side{lengths=new float[10]};
   for(int i=0;i<5;i++){
    var s=key+"Digit"+(i+1);
    if(!points.TryGetValue(s+"1",out var a)||!points.TryGetValue(s+"2",out var b)||!points.TryGetValue(s+"3",out var c))return null;
    side.lengths[2*i]=(b-a).magnitude;side.lengths[2*i+1]=(c-b).magnitude;
    if(i>0)side.reach+=(a-wrist).magnitude*.25f;
   }
   side.width=(points[key+"Digit21"]-points[key+"Digit51"]).magnitude;
   if(!side.Valid())return null;
  }
  return result;
 }
}
}
