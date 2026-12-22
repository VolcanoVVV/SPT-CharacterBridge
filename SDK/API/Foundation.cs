using System;
using System.Collections.Generic;
namespace CharacterBridge.API {
 // Main-thread API. All data belongs to a presentation clone, never the native player.
 public readonly struct Actor {
  public readonly string Id;
  public readonly int Instance;
  public readonly bool Preview;
  public Actor(string id,int instance,bool preview){Id=id;Instance=instance;Preview=preview;}
 }
 public struct BonePose {
  public readonly string Bone;
  public float X,Y,Z;
  internal BonePose(string bone){Bone=bone;X=Y=Z=0;}
 }
 public struct LimbGoal {
  public readonly string End;
  public readonly bool Arm;
  public float X,Y,Z,Weight;
  internal LimbGoal(string end,bool arm,float weight){End=end;Arm=arm;Weight=weight;X=Y=Z=0;}
 }
 public delegate void Adjust<T>(Actor actor,ref T value) where T:struct;
 public static partial class Foundation {
  public const int Version=1;
  public static int Failures {get;private set;}
  internal static void Fault(string error){
   Failures++;
   try{Workshop.Report?.Invoke(error);}catch(Exception){/* logging cannot break the frame */}
  }
  sealed class Channel<T> where T:struct {
   readonly Dictionary<string,Entry[]> roles=new Dictionary<string,Entry[]>(StringComparer.OrdinalIgnoreCase);
   readonly Func<T,bool> valid;
   internal Channel(Func<T,bool> check){valid=check;}
   internal sealed class Entry:IDisposable {
    internal Channel<T> owner;
    internal string id;
    internal Adjust<T> callback;
    public void Dispose(){if(owner==null)return;owner.Remove(this);owner=null;}
   }
   internal IDisposable Add(string id,Adjust<T> action){
    if(string.IsNullOrWhiteSpace(id)||action==null)throw new ArgumentException("缺少角色编号或回调");
    if(!roles.TryGetValue(id,out var list))list=Array.Empty<Entry>();
    if(list.Length>=32)throw new InvalidOperationException("同一扩展点最多注册 32 个回调");
    var entry=new Entry{owner=this,id=id,callback=action};
    Array.Resize(ref list,list.Length+1);list[list.Length-1]=entry;roles[id]=list;return entry;
   }
   void Remove(Entry e){
    if(!roles.TryGetValue(e.id,out var list))return;
    int n=Array.IndexOf(list,e);
    if(n<0)return;
    if(list.Length==1){roles.Remove(e.id);return;}
    var next=new Entry[list.Length-1];
    Array.Copy(list,next,n);Array.Copy(list,n+1,next,n,next.Length-n);roles[e.id]=next;
   }
   internal bool Has(string id)=>roles.Count!=0&&roles.ContainsKey(id);
   bool invoking;
   internal bool Apply(Actor actor,ref T value){
    if(invoking||roles.Count==0||!roles.TryGetValue(actor.Id,out var list))return false;
    invoking=true;bool ok=false;
    try{
     foreach(var e in list){
      if(e.owner==null)continue;
      var candidate=value;
      try{
       e.callback(actor,ref candidate);
       if(!valid(candidate))throw new ArgumentOutOfRangeException();
       value=candidate;ok=true;
      }catch(Exception ex){
       e.Dispose();
       Fault("CB801 "+actor.Id+" "+typeof(T).Name+" 回调已隔离 "+ex.GetType().Name);
      }
     }
    }finally{invoking=false;}
    return ok;
   }
  }
  static bool In(float x,float max)=>x>=0&&x<=max;
  static readonly Channel<BonePose> Bones=new Channel<BonePose>(v=>v.X*v.X+v.Y*v.Y+v.Z*v.Z<=900);
  static readonly Channel<LimbGoal> Limbs=new Channel<LimbGoal>(v=>In(v.Weight,1)&&v.X*v.X+v.Y*v.Y+v.Z*v.Z<=.01f);
  public static IDisposable OnBone(string id,Adjust<BonePose> callback)=>Bones.Add(id,callback);
  public static IDisposable OnIK(string id,Adjust<LimbGoal> callback)=>Limbs.Add(id,callback);
  internal static bool HasBones(string id)=>Bones.Has(id);
  internal static bool HasIK(string id)=>Limbs.Has(id);
  internal static bool Pose(Actor actor,ref BonePose value)=>Bones.Apply(actor,ref value);
  internal static bool IK(Actor actor,ref LimbGoal value)=>Limbs.Apply(actor,ref value);
 }
}
