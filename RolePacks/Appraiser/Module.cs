using System;
using System.Collections.Generic;
using CharacterBridge;
using UnityEngine;

namespace LocalRoles {
#if CB_CLIENT
 [BepInEx.BepInPlugin("local.characterbridge.appraiser","鉴定师 · 夏日澄空","1.1.0")]
 [BepInEx.BepInDependency("com.volcano.characterbridge","0.9.0")]
 [BepInEx.BepInProcess("EscapeFromTarkov.exe")]
 public sealed class AppraiserEntry:BepInEx.Unity.IL2CPP.BasePlugin {
  readonly AppraiserModule module=new AppraiserModule();
  public override void Load()=>RoleModule.Register("Appraiser",module);
  public override bool Unload(){RoleModule.Unregister("Appraiser",module);return true;}
 }
#endif
 public sealed class AppraiserModule:RoleModule {
  internal bool visor=true;
  readonly HashSet<string> skirt=new HashSet<string>();
  public AppraiserModule(){foreach(var column in HemBones.Columns)foreach(var key in column)skirt.Add(key);}
  public override string LocalParameters=>@"{""version"":1,""controls"":[
   {""id"":""showVisor"",""group"":""原模配件"",""name"":""显示遮阳帽"",""description"":""0 隐藏，1 显示。控制原模帽框与透明帽檐，不改变穿戴装备。"",""min"":0,""max"":1,""value"":1}]}";
  public override void SetParameter(string key,float value){
   if(key=="showVisor"&&!float.IsNaN(value))visor=value>=.5f;
  }
  public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> map){
   if(!map.TryGetValue("SunVisor",out var hat)||hat.parent!=map["head"])return null;
   return new SummerHem(this,rig,map,hat);
  }
  public override void Tune(MotionNode node,JointSettings joint){
   if(HoodCords.Tune(node.bone,joint))return;
   if(!skirt.Contains(node.bone))return;
   joint.Tune(5.6f,.86f,5.5f,.23f);joint.limitChain=true;joint.cone=9f;
  }
 }

 // Project each pleat out of the moving thigh, then couple adjacent pleats around the whole ring.
 // Only rotate the original joints. Never move the pelvis, the host or the leg targets.
 internal sealed class SummerHem:RoleMotion {
  const int N=20,Rows=10;
  readonly AppraiserModule options;
  readonly Transform hat,hip;
  readonly HoodCords cords;
  readonly Transform[][] chain=new Transform[N][];
  readonly Quaternion[] saved=new Quaternion[N];
  readonly Vector3[] axis=new Vector3[N],offsets=new Vector3[Rows];
  readonly float[] angle=new float[N],limit=new float[N*Rows*2];
  readonly Leg[] legs=new Leg[2];
  readonly Transform[] bows;
  readonly Quaternion[] bowSaved=new Quaternion[3];
  readonly int[] bowColumn={0,3,17};
  bool applied;
  float dt;
  struct Leg {
   public Transform top,knee;
   public Vector3 origin,dir;
   public void Read(){dir=(knee.position-top.position).normalized;origin=top.position+dir*.070f;}
   public float Distance2(Vector3 p){
    var d=p-origin;return (d-dir*Mathf.Clamp(Vector3.Dot(dir,d),0,.29f)).sqrMagnitude;
   }
  }
  public SummerHem(AppraiserModule settings,Rig rig,Dictionary<string,Transform> map,Transform visor){
   options=settings;hat=visor;hip=map["pelvis"];
   bows=new[]{map["pmx_b496"],map["pmx_b501"],map["pmx_b516"]};
   Contacts=new MotionContacts(rig);
   cords=HoodCords.Create(rig,map);
   var bp=rig.Skin.sharedMesh.bindposes;
   var basis=bp[Array.IndexOf(rig.Skin.bones,hip)].rotation;
   for(int j=0;j<2;j++){
    string side=j==0?"l":"r";
    legs[j]=new Leg{top=map["thigh_"+side],knee=map["calf_"+side]};
    var a=Contacts.Rest(legs[j].top);var dir=(Contacts.Rest(legs[j].knee)-a).normalized;
    legs[j].origin=a+.070f*dir;legs[j].dir=dir;
    Contacts.Capsule(1,legs[j].top,legs[j].origin,legs[j].top,a+.325f*dir,.080f);
   }
   var ids=new int[N];
   for(int c=0;c<N;c++){
    var strip=chain[c]=Array.ConvertAll(HemBones.Columns[c],key=>map[key]);
    var radial=Contacts.Rest(strip[8])-Contacts.Rest(hip); radial.x*=.49f;
    radial.y=0;radial.z+=.024f;
    axis[c]=basis*Vector3.Cross(Vector3.down,radial.normalized);
    ids[c]=Contacts.Strand("pleat",1,strip,.009f,18,1);
    for(int i=1;i<Rows;i++)for(int j=0;j<2;j++){
     var gap=legs[j].Distance2(Contacts.Rest(strip[i]));
     limit[(c*Rows+i)*2+j]=Mathf.Min(.105f*.105f,gap*.995f);
    }
   }
   for(int c=0;c<N;c++){
    var next=(c+1)%N;
    for(int i=2;i<Rows;i+=2){
     float width=Vector3.Distance(Contacts.Rest(chain[c][i]),Contacts.Rest(chain[next][i]));
     Contacts.Pair(ids[c],i,ids[next],i,width*.68f,width*1.26f,2,1,.008f);
    }
   }
   BeforePose();
  }
  void Undo(){
   cords?.Undo();
   if(!applied)return;
   for(int c=0;c<N;c++)if(chain[c][0])chain[c][0].localRotation=saved[c];
   for(int j=0;j<bows.Length;j++)if(bows[j])bows[j].localRotation=bowSaved[j];
   applied=false;
  }
  public override void BeforePose(){
   Undo();
   var scale=options.visor?Vector3.one:Vector3.zero;
   if(hat&&hat.localScale!=scale)hat.localScale=scale;
  }
  public override void Restore(){Undo();cords?.Reset();if(hat)hat.localScale=Vector3.one;Array.Clear(angle,0,N);}
  public override void BeforeSprings(float delta,float strength,bool reset){
   Undo();dt=delta;
   if(reset){Array.Clear(angle,0,N);cords?.Reset();}
  }
  bool Clear(int c,Vector3 root,Quaternion q){
   for(int i=Rows-1;i>=3;i--){
    Vector3 p=root+q*offsets[i];
    int k=2*(c*Rows+i);

    if(legs[0].Distance2(p)<limit[k]||legs[1].Distance2(p)<limit[k+1])return false;
   }
   return true;
  }
  public override void AfterSprings(bool active){
   Undo();
   if(Contacts.Active)cords?.Solve(dt);
   else cords?.Reset();
   for(int j=0;j<2;j++)legs[j].Read();
   var frame=hip.rotation;
   for(int c=0;c<N;c++){
    var col=chain[c];var root=col[0].position;var normal=frame*axis[c];
    saved[c]=col[0].localRotation;
    for(int i=1;i<Rows;i++)offsets[i]=col[i].position-root;
    float needed=0;
    if(!Clear(c,root,Quaternion.identity)){
     // Search on the outside of the leg even after a large discontinuous pose change.
     float hi=6;
     while(hi<66&&!Clear(c,root,Quaternion.AngleAxis(hi,normal)))hi+=6;
     float lo=hi-6;
     for(int s=0;s<4;s++){
      float mid=(hi+lo)*.5f;
      if(Clear(c,root,Quaternion.AngleAxis(mid,normal)))hi=mid;else lo=mid;
     }
     needed=Mathf.Min(64,hi);
    }
    angle[c]=Mathf.Max(needed,dt>0?angle[c]*Mathf.Exp(-dt*23):0);
   }
   // Bound the change between adjacent pleats, including the back-to-front seam.
   for(int pass=0;pass<2;pass++)for(int i=0;i<N;i++){
    int c=pass==0?i:N-1-i;
    angle[c]=Mathf.Max(angle[c],Mathf.Max(angle[(c+1)%N],angle[(c+N-1)%N])-10);
   }
   for(int c=0;c<N;c++)if(angle[c]>.01f)
    chain[c][0].localRotation=Quaternion.AngleAxis(angle[c],axis[c])*saved[c];
   // Waist ties sit above the same pleats. Retain their own spring response at the knot.
   for(int j=0;j<bows.Length;j++){
    var bow=bows[j];int c=bowColumn[j];
    bowSaved[j]=bow.localRotation;
    float lift=Mathf.Max(angle[c],angle[j==1?2:j==2?18:0]);
    bow.localRotation=Quaternion.AngleAxis(lift*1.04f,axis[c])*bowSaved[j];
   }
   applied=true;
  }
 }
}
