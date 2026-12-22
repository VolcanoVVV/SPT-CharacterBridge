using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
namespace CharacterBridge {
public sealed partial class Plugin {
 sealed partial class RoleBindings {
  public void BindUpperContact(ConfigFile file,Profile p,Mesh mesh){
   var c=p.upperContact;if(c==null||!c.Valid(mesh))return;
   // An older installed module may already own both controls and its solver.
   // Never bind a second solver to the same pair.
   if(moduleSlots.Any(s=>s.id=="compression"||s.id=="deflect")){
    c.disabled=true;return;
   }
   int order=20;
   void Slider(string key,string label,string hint,float min,float max,Action<float> apply){
    var attr=new ConfigurationManagerAttributes{Category=p.art.role?.label??p.id,DispName="上身接触●"+label,Order=order--,ShowRangeAsPercent=true};
    var slot=file.Bind("Physics."+p.id,key,1f,new ConfigDescription(hint,new AcceptableValueRange<float>(min,max),attr));
    void SyncValue(){
     var value=slot.Value;apply(float.IsInfinity(value)||float.IsNaN(value)?1:Mathf.Clamp(value,min,max));
    }
    slot.SettingChanged+=(_,__)=>SyncValue();SyncValue();
   }
   Slider("compression","受压形变","手掌、指尖和前臂接触时让身体和衣料同步形变。零关闭形变。",0,1.25f,x=>c.pressure=x);
   if(owner?.stage!=null)Slider("deflect","舞蹈手臂避让","仅修正表演时的手臂旋转。零保留原动作，可与受压形变独立调节。",0,1,x=>c.correction=x);
   Slider("pressSpeed","受压速度","接触后局部形变跟随手臂的速度。",.2f,3,x=>c.response=x);
   Slider("releaseSpeed","回弹速度","手臂移开后恢复中性形状的速度。",.2f,3,x=>c.recovery=x);
  }
 }
}
}
