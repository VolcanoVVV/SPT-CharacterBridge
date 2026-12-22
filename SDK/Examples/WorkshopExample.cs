using System;
using CharacterBridge.API;

// Call on the Unity main thread. Hold this instance and dispose it in OnDestroy.
public sealed class WorkshopExample : IDisposable {
 readonly Action<string> log;
 public WorkshopExample(Action<string> log){
  this.log=log;
  Workshop.Loaded+=Show;
  foreach(var role in Workshop.ListRoles())Show(role);
 }
 void Show(RoleInfo info){
  log(info.Id+" / "+info.Version);
  foreach(string key in info.Controls)
   if(Workshop.TryRead(info.Id,key,out float value))log(key+" = "+value);
 }
 public void Dispose(){Workshop.Loaded-=Show;}
}
