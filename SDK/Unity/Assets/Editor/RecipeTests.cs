using UnityEngine;
using System;
using System.Linq;
using com.volcano.characterbridge;
public static class RecipeTests {
 public static void Run(Rig r,AssetBundle b,AssetBundle core){
  var clips=ClipData.Load(b);
  var lib=AssetBundle.LoadFromFile(System.IO.Path.GetFullPath(PackExporter.ActionsPath(r.P.id)));
  var list=Library.Load(lib,r.P,clips);lib.Unload(true);
  if(list.Length!=2||list[1].data.frames!=437)throw new Exception("Action catalog");
  var map=r.Skin.bones.ToDictionary(t=>t.name);
  var p=r.P;
  var mesh=r.Skin.sharedMesh;
  var eye=mesh.GetBlendShapeIndex(p.blinkKeys[0]);
  var arm=map["upperarm_l"];var ear=map["dyn_Hair_L_Ear_01"];
  var baseEar=ear.localRotation;
  var origin=r.Anchor.parent.position;
  var shader=core.LoadAsset<Shader>("assets/portrait.shader");
  using(var fx=new Portrait(r,shader)){fx.Weather(100,0);fx.Weather(0,0);}
  void Check(bool v,string message){if(!v)throw new Exception(message);}
  Check(p.renderApi==2&&p.art!=null&&b.LoadAllAssets<Shader>().Length==0,"separate renderer");
  p.art.Validate();float wet=0;for(int i=0;i<100;i++)wet=p.art.Advance(wet,1,p.art.soakSeconds/100);
  Check(wet>.999f,"saturation");for(int i=0;i<100;i++)wet=p.art.Advance(wet,0,p.art.drySeconds/100);
  Check(wet<.001f,"dry");Debug.Log("PF ART exposure="+p.art.gain+" hair="+p.art.hair+" cloth="+p.art.cloth+" tissue="+p.art.tissue);
  foreach(int hz in new[]{30,60,120}){
   using var layer=new Presentation(r,clips,7);
   var motion=new SecondaryMotion(r,7);
   float maxBlink=0,maxEar=0,dance=0,body=0,bend=0;
   int ticks=hz*17;float dt=1f/hz;
   var skirt=map["dyn_Cloth_volume_l_C02"];var pos=skirt.localPosition;
   var id=mesh.GetBlendShapeIndex("Thigh_l+");
   var sw=System.Diagnostics.Stopwatch.StartNew();
   for(int i=0;i<ticks;i++){
    float time=i*dt;
    r.Anchor.parent.position=origin+new Vector3(.07f*Mathf.Sin(6*time),.025f*Mathf.Cos(14*time),0);
    r.UpdatePose();var rest=arm.localRotation;
    layer.Animate(dt,true,true,i<ticks/2?1:0,time);
    float diff=Quaternion.Angle(rest,arm.localRotation);
    dance=Mathf.Max(dance,diff);
    if(i>ticks/2+hz*.2f)Check(diff<.1f,"action restore");
    layer.Physics(dt,p.art.cloth,p.art.tissue,true);
    motion.Step(dt,p.art.hair,p.art.cloth,p.art.ornaments,true,true);
    maxEar=Mathf.Max(maxEar,Quaternion.Angle(baseEar,ear.localRotation));
    maxBlink=Mathf.Max(maxBlink,r.Skin.GetBlendShapeWeight(eye));
    body=Mathf.Max(body,r.Skin.GetBlendShapeWeight(id));
    bend=Mathf.Max(bend,(skirt.localPosition-pos).magnitude);
   }
   sw.Stop();
   Debug.Log($"PF SDK hz={hz} meanCPU={sw.Elapsed.TotalMilliseconds/ticks:F3}ms blink={maxBlink:F1} ear={maxEar:F1} dance={dance:F1} thigh={body:F2} skirt={bend:F4}");
   Check(maxBlink>85&&maxEar>8&&dance>10&&body>1&&bend>.0001f&&bend<.25f&&layer.ClothReady,"motion check");
   r.Anchor.parent.position=origin;r.UpdatePose();motion.Stop();layer.Animate(dt,false,false,0,0);layer.Physics(.2f,0,0,false);
   Check(r.Skin.GetBlendShapeWeight(id)==0&&r.Skin.GetBlendShapeWeight(eye)==0,"reset");
  }
 }
}