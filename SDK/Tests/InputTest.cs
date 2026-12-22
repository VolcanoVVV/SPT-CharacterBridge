using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.InputSystem;
using UnityEngine.EventSystems;
using System.Linq;
public static class InputTest {
 const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static MethodInfo DeclaredMethod(Type type,string name)=>type.GetMethods(Flags|BindingFlags.DeclaredOnly).FirstOrDefault(m=>m.Name==name);
 static FieldInfo Field(Type type,string name)=>type.GetField(name,Flags);
 public static void Main(){
  var image=DeclaredMethod(typeof(SSAAImpl),"OnRenderImage");
  var prop=Field(typeof(SSAAImpl),"_ssaaPropagator");
  var prefix=DeclaredMethod(typeof(CharacterBridge.Plugin),"Resolved").GetParameters();
  if(image==null||image.GetParameters()[0].ParameterType!=typeof(UnityEngine.RenderTexture)||prefix[1].Name!="__0"||prefix[1].ParameterType!=image.GetParameters()[0].ParameterType||prefix[2].Name!="___"+prop.Name||prop.FieldType!=prefix[2].ParameterType)throw new Exception("SSAA mismatch");
  Console.WriteLine("PORTRAIT SIGNATURE PASS "+image+" "+prop.Name);
  Type t=typeof(EFT.InputSystem.InputManager);
  var dispatch=DeclaredMethod(t,"DispatchInput");
  var proc=DeclaredMethod(typeof(StandaloneInputModule),"Process");
  var cursor=Field(t,"_shouldLockCursor");
  var pp=dispatch.GetParameters();
  if(pp.Length!=2||pp[0].ParameterType!=typeof(List<ECommand>)||pp[1].ParameterType!=typeof(float[])||cursor.FieldType!=typeof(ECursorResult)||proc==null||proc.IsStatic)throw new Exception("Input signatures");
  var axes=new float[7];axes[2]=3;axes[3]=-2;
  var commands=new List<ECommand>();
  var look=CharacterBridge.DanceInput.Look(axes);
  if(look.x!=3||look.y!=-2||CharacterBridge.DanceInput.Interrupt(commands,axes))throw new Exception("orbit");
  // Movement axes and scroll belong to the orbit. Only translated stance edges cancel playback.
  foreach(int i in new[]{0,1,6}){
   axes[i]=1;if(CharacterBridge.DanceInput.Interrupt(commands,axes))throw new Exception("motion");axes[i]=0;
  }
  foreach(ECommand c in Enum.GetValues(typeof(ECommand))){
   commands.Clear();commands.Add(c);
   bool stop=c==ECommand.Jump||c==ECommand.ToggleDuck||c==ECommand.ToggleProne;
   if(CharacterBridge.DanceInput.Interrupt(commands,axes)!=stop)throw new Exception(c.ToString());
  }
  commands.Clear();commands.Add(ECommand.ScrollNext);commands.Add(ECommand.ScrollPrevious);
  if(CharacterBridge.DanceInput.Interrupt(commands,axes,true))throw new Exception("wheel interrupted camera");
  commands.Add(ECommand.Jump);
  if(!CharacterBridge.DanceInput.Interrupt(commands,axes,true))throw new Exception("simultaneous interrupt ignored");
  if(DeclaredMethod(typeof(EFT.PlayerBody),"SetSkin")==null||DeclaredMethod(typeof(EFT.PlayerBody),"UpdatePlayerRenders")==null)throw new Exception("body hooks");
  Console.WriteLine("ORBIT INPUT PASS wheel, simultaneous interrupt and body hooks");
  Console.WriteLine("DANCE COMMAND PASS "+Enum.GetValues(typeof(ECommand)).Length+" EFT commands and movement axes");
  Console.WriteLine("INPUT SIGNATURE PASS "+dispatch+" "+cursor.FieldType+" "+proc);
 }
}
