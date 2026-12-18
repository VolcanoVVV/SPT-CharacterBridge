using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Pure authoring checks. No active recipe, scene or output directory required.
public static class CBVeilTests {
 [MenuItem("CharacterBridge/检查/透眉分区与参数")]
 public static void Run(){
  void Require(bool ok,string message){if(!ok)throw new InvalidDataException("透眉检查失败 "+message);}
  void Reject(Action action,string message){
   try{action();}catch(InvalidDataException){return;}
   throw new InvalidDataException("未拦截 "+message);
  }
  var names=new[]{"Bangs","前髪","まつ毛","眉","Sclera","虹膜","EyeGlint","HairBack","前发+","Face"};
  var setup=VeilSetup.Suggest(names);
  Require(!setup.enabled,"新配方应默认关闭");
  setup.enabled=true;
  var copy=JsonUtility.FromJson<VeilSetup>(JsonUtility.ToJson(setup));
  var kinds=copy.Resolve(names);
  Require(kinds.SequenceEqual(new[]{6,6,2,1,3,4,5,0,0,0}),"材质识别");
  var sliders=copy.Controls(kinds);
  Require(sliders.Length==10&&sliders.All(c=>c.Matches(0)&&c.Matches(1)&&!c.Matches(2)),"多前发绑定");
  Require(copy.Resolve(names.Reverse().ToArray()).SequenceEqual(kinds.Reverse()),"材质顺序");
  Reject(()=>copy.Resolve(names.Skip(1).ToArray()),"旧材质");
  Reject(()=>copy.Resolve(names.Concat(new[]{"眉"}).ToArray()),"重名材质");
  Reject(()=>VeilSetup.Suggest(new[]{"眉"}).Resolve(new[]{"眉"}),"没有前发");
  Reject(()=>VeilSetup.Suggest(new[]{"前发"}).Resolve(new[]{"前发"}),"没有眉眼");
  copy.hair.x=-1;
  Reject(()=>copy.Resolve(names),"参数范围");
  var minimal=VeilSetup.Suggest(new[]{"前发","眉"});
  Require(minimal.Controls(new[]{6,1}).Length==6,"无关的眼睛参数");
  Func<int,bool> all=i=>true;
  var combined=new[]{"M003_头发","M004_眉毛","M005_虹膜","M006_眼白","M007_目影","M008_眉影"};
  var auto=VeilSetup.Auto(combined,all,out _);
  Require(auto!=null&&auto.enabled&&auto.Resolve(combined).SequenceEqual(new[]{6,1,4,3,0,0}),"合并头发");
  Require(VeilSetup.Auto(new[]{"Hair","Hair2","Iris"},all,out _)==null,"拒绝多义头发");
  Require(VeilSetup.Auto(new[]{"HairBack","Iris"},all,out _)==null,"拒绝后发");
  Require(VeilSetup.Auto(combined,i=>i!=2,out _)==null,"拒绝透明虹膜");
  Require(VeilSetup.Auto(new[]{"Hair","Bangs","Iris"},all,out _).slots[0].kind==0,"优先前发");
  Debug.Log("VEIL authoring PASS");
 }
}
