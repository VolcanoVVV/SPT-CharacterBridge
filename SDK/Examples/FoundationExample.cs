using System;
using System.Collections.Generic;
using CharacterBridge.API;
// 从已有插件的主线程初始化。卸载时调用 Dispose，替换 Example 为真实的角色编号。
public sealed class FoundationExample:IDisposable {
 readonly List<IDisposable> registrations=new();
 float multiplier=1;
 bool active=true;
 public FoundationExample(string id="Example"){
  try{
   registrations.Add(Foundation.Slider(id,"Example.Frequency","物理试验","频率倍率",.5f,1.5f,1,x=>multiplier=x));
   registrations.Add(Foundation.Toggle(id,"Example.Enabled","物理试验","启用试验",true,x=>active=x));
   registrations.Add(Foundation.OnPhysics(id,(Actor actor,ref Dynamics state)=>{
    if(active&&!actor.Preview)state.FrequencyScale=multiplier;
   }));
  }catch{Dispose();throw;}
 }
 public void Dispose(){foreach(var item in registrations)item.Dispose();registrations.Clear();}
}
