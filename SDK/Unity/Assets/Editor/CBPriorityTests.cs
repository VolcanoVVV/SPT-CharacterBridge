using System;
using UnityEditor;
using UnityEngine;
public static class CBPriorityTests {
 public static void Run(){
  ShaderUtil.allowAsyncCompilation=false;
  EyeSystemTests.Signals();
  CBFaceSceneTests.Run();
  CBIsolationTests.Run();
  Debug.Log("PRIORITY COMPILER PASS");
 }
 public static void Ink(){
  EyeSystemTests.Signals();
  var eyes=AssetBundle.LoadFromFile(System.IO.Path.GetFullPath("../Client/Resources/characterbridge-eyes.bundle"));
  try{
   CharacterBridge.EyeDriver.Install(eyes.LoadAsset<Shader>("assets/eyefilm.shader"),eyes.LoadAsset<TextAsset>("assets/eyeindex.txt")?.text);
   GeneralInkTests.Run();
  }finally{CharacterBridge.EyeDriver.Install(null,null);eyes.Unload(true);}
  Debug.Log("PRIORITY INK PASS");
 }
}
