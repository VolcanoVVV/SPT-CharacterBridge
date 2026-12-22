using System.Collections.Generic;
using UnityEngine;
namespace CharacterBridge {
public sealed class DaniyaModule : RoleModule {
#if CB_CLIENT
 public override string LocalParameters {
  get{
   var assembly=typeof(DaniyaModule).Assembly;
   var path=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(assembly.Location),"Physics.json");
   if(System.IO.File.Exists(path))return System.IO.File.ReadAllText(path);
   using var stream=assembly.GetManifestResourceStream("Physics.json");
   using var reader=new System.IO.StreamReader(stream);
   return reader.ReadToEnd();
  }
 }
#endif
 public override void SetParameter(string key,float value){
  switch(key){
   case "gem":DaniyaPendant.GemGrams=value;break;
   case "wind":DaniyaDrape.WindGain=value;break;
   case "link":DaniyaPendant.LinkGrams=value;break;
   case "flex":DaniyaPendant.Flex=value;break;
   case "drag":DaniyaPendant.Drag=value;break;
   case "swing":DaniyaPendant.Swing=value;break;
  }
 }
 public override void Configure(Profile p){
  // The PMX bow wings and tuft have skin weights but no children.
  // Give the spring a virtual tip without changing the hierarchy or bind pose.
  if(p.secondary!=null&&System.Array.Exists(p.secondary,x=>x.bone=="aux_175")){
   var all=new List<MotionNode>(p.secondary);
   void Tip(string name,string group,float x,float y,float z){
    if(!all.Exists(t=>t.bone==name))all.Add(new MotionNode{bone=name,group=group,tip=new[]{x,y,z}});
   }
   Tip("aux_173","Ribbon",.032f,.014f,-.009f);
   Tip("aux_174","Ribbon",-.032f,.014f,-.009f);
   Tip("aux_505","Hair",-.035f,.029f,-.022f);
   p.secondary=all.ToArray();
  }
  var gaze=p.art?.role?.gaze;
  if(gaze!=null)gaze.excursion=new Vector4(8.41f,8.41f,10.69f,9.10f);
 }
 public override RoleMotion CreateMotion(Rig rig,Dictionary<string,Transform> map)
  =>map.ContainsKey("aux_185")?new DaniyaDrape(rig,map):null;
 public override void Tune(MotionNode node,JointSettings j){
    if(!node.bone.StartsWith("aux_")||!int.TryParse(node.bone.Substring(4),out int id))return;
    j.limitChain=true;
    // Delayed, low-amplitude wind torque per link. Angular contributions
    // accumulate from root to tip, so long chains use much smaller values.
    j.windDelay=(id%7)*.057f;
    j.windDegrees=node.group switch {
     "Fringe"=>1.85f, "Side"=>.57f, "Hair"=>.12f, "Coat"=>.038f,
     "Sleeve"=>1.35f, "Strap"=>id<140?5.4f:1.28f,
     "Ribbon"=>id<185?2.45f:id==501||id==503?6.4f:id<520?1.48f:.46f,
     "Metal"=>id<114?3.5f:id>=402?1.8f:0, _=>0
    };
    j.cone=16;
    if(id==173||id==174||id==505){
     j.Tune(3.9f,.78f,6,.24f);j.windDegrees=id==505?3.5f:5.6f;j.cone=7;
    }
    if(id>=130&&id<140){j.Tune(3.6f,.71f,10,.46f);j.cone=15;}
    if(id>=513&&id<=519||id>=628&&id<=641||id>=698&&id<=711){
     j.Tune(3.1f,.79f,7,.44f);j.cone=19;j.gravity=.26f;
    }else if(id>=469&&id<=484){
     j.Tune(3.35f,.72f,8,.46f);j.cone=16;
    }else if(id>=391&&id<=401){
     j.Tune(2.7f,.63f,16,.85f);j.cone=23;
    }else if(id>=377&&id<=390){
     j.Tune(3.1f,.69f,6,.46f);j.cone=12;
    }else if(node.group=="Sleeve"){
     j.Tune(3.7f,.7f,9,.54f);j.cone=14;
    }else if(node.group=="Coat"){
     // Sixteen links inherit the hem rotation. Dampen propagation
     // through short sections so the end tassels do not whip at idle.
     j.Tune(3.6f,.82f,10,.17f);j.cone=20;
    }

 }
 public override FirstPersonPose CreateFirstPerson(Profile p,SkinnedMeshRenderer avatar,SkinnedMeshRenderer host){
  if(!host.sharedMesh||host.sharedMesh.GetBlendShapeIndex("PMX_Rest")<0)return null;
  return new DaniyaHands.Binding(host,avatar,p);
 }
 public override float FitScale(Profile p,Dictionary<string,Vector3> model,Dictionary<string,Vector3> host,
   Dictionary<string,string> names,float standard){
  if(!model.ContainsKey("aux_185")||p.palms==null)return standard;
   float measure=0;int samples=0;
   foreach(var palm in p.palms){
    void Sample(string x,string y){
     if(!model.TryGetValue(x,out var a)||!model.TryGetValue(y,out var b)||
        !host.TryGetValue(names[x],out var u)||!host.TryGetValue(names[y],out var v))return;
     float span=Vector3.Distance(u,v);
     if(span<.001f)return;
     measure+=Vector3.Distance(a,b)*p.scale/span;samples++;
    }
    Sample(palm.wrist,palm.forward);Sample(palm.left,palm.right);
   }
   if(samples==4){
    float palmRatio=measure/samples;
    return Mathf.Clamp(Mathf.Lerp(palmRatio,standard,.25f),.72f,1);
   }

  return standard;
 }
}
}
