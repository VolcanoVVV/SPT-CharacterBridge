using System;
using UnityEngine;
using CharacterBridge;
using System.Reflection;

public static class Lighting3Tests {
 static void Check(bool ok,string name){if(!ok)throw new Exception("Lighting3 "+name);}
 public static void Run(){
  var shader=new CBShaderIsolation("Zenless",Z30Compiler.Adapt,zen30:true,zen40:true,light3:true);
  var old=new CBShaderIsolation("Zenless",Z30Compiler.Adapt,zen30:true,zen40:true);
  Check(shader.Bind(shader.Template("Portrait"),false).Contains("\"CBLighting\"=\"3\""),"tag");
  Check(!old.Bind(old.Template("Portrait"),false).Contains("CBLighting"),"fallback");
  var a=typeof(Portrait).GetNestedType("Adaptation",BindingFlags.NonPublic);
  var curve=a.GetMethod("Transfer",BindingFlags.Static|BindingFlags.NonPublic);
  float Eval(float x,float f)=>(float)curve.Invoke(null,new object[]{x,f});
  Check(Eval(0,0)==0&&Eval(0,.115f)>.12f&&Eval(0,.115f)<.22f,"floor");
  float last=0;
  for(int i=0;i<=200;i++){
   float v=Eval(.005f*i,.115f);
   Check(v>=last&&v<=.91f,"monotone");last=v;
  }
  foreach(int fps in new[]{30,60,120}){
   float current=0;
   for(int i=0;i<fps;i++)current=LightingRig.Approach(current,1,1f/fps,.38f);
   Check(Mathf.Abs(current-(1-Mathf.Exp(-1/.38f)))<.0001f,"smoothing "+fps);
  }
  Debug.Log("LIGHTING3 PASS isolation curve 30/60/120");
 }
}