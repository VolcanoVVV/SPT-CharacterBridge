using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
internal static class FaceLightingTests {
 static void Check(bool ok,string key){if(!ok)throw new InvalidDataException(key);}
 [MenuItem("CharacterBridge/检查工具/面部光照隔离")]
 public static void Run(){
  foreach(var pass in new[]{"Toon","Portrait"}){
   string Probe(bool face,string changed){
    var graph=new CBShaderIsolation("Zenless",(file,body)=>Z30Compiler.Adapt(file,file==changed?body+"\n//changed":body),zen30:true,zen40:face);
    return graph.Bind(graph.Template(pass),false);
   }
   foreach(var key in new[]{"Zenless40.cginc","Shared/FaceLightV1.cginc"}){
    Check(Probe(false,key)==Probe(false,""),"leak into 3.0");
    Check(Probe(true,key)!=Probe(true,""),"missing 4.0 "+key);
   }
  }
  var cfg=new Z40Recipe{role="Test"};
  cfg.Validate("Test");
  var c=new Color[128*128];cfg.Bake(c,128);
  for(int i=0;i<c.Length;i++)Check(Mathf.Abs(c[i].r-c[(i/128)*128+127-i%128].g)<1e-5f,"mirror");
  var bad=new Z40Recipe{role="Test",pitch=float.NaN};
  bool failed=false;try{bad.Validate("Test");}catch(InvalidDataException){failed=true;}
  Check(failed,"invalid recipe");
  var type=typeof(Portrait).GetNestedType("FaceLighting",System.Reflection.BindingFlags.NonPublic);
  foreach(int hz in new[]{30,60,120}){
   var p=Activator.CreateInstance(type);
   object Call(string method,params object[] values)=>type.GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).Invoke(p,values);
   Call("Begin",Vector3.forward,Vector3.one);Call("Step",0f,true,.12f,false);
   for(int i=0;i<hz/2;i++){
    Call("Begin",Vector3.right,Vector3.one);Call("Step",1f/hz,false,.12f,false);
   }
   Vector3 direction=(Vector3)Call("get_Direction");
   Check(Mathf.Abs(Vector3.Angle(direction,Vector3.right)-90*Mathf.Exp(-.5f/.12f))<.08f,"response "+hz);
   Call("Begin",Vector3.left,Vector3.one);Call("Step",0f,true,.12f,false);
   Check((Vector3)Call("get_Direction")==Vector3.left,"reset");
  }
  Debug.Log("FACE V1 PASS 30 60 120 Hz, mirror, isolated PMX 3/4");
 }
}
