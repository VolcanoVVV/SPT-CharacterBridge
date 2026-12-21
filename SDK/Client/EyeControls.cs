using System;
using UnityEngine;
using BepInEx.Configuration;
using EFT;
using EFT.HealthSystem;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 AssetBundle eyesBundle;
 void LoadEyes(){
  try{
   using var s=typeof(Plugin).Assembly.GetManifestResourceStream("CharacterBridge.Eyes.bundle");
   using var data=new System.IO.MemoryStream();s.CopyTo(data);
   eyesBundle=AssetBundle.LoadFromMemory(data.ToArray());
   if(!eyesBundle)throw new InvalidOperationException("missing eye bundle");
   EyeDriver.Install(eyesBundle.LoadAsset<Shader>("assets/eyefilm.shader"),eyesBundle.LoadAsset<TextAsset>("assets/eyeindex.txt")?.text);
   Logger.LogInfo("Eye system / optical filter="+(EyeDriver.Filter!=null));
  }catch(Exception e){Logger.LogWarning("Eye material filter unavailable. Using authored textures. "+e.Message);}
 }
 void UnloadEyes(){
  EyeDriver.Install(null,null);if(eyesBundle)eyesBundle.Unload(true);eyesBundle=null;
 }
 sealed partial class RoleBindings {
  public readonly EyeSettings eyes=new EyeSettings();
  public void BindOptics(ConfigFile cfg,Profile profile){
   var layout=profile.optics;
   string key="Optics."+profile.id,title=profile.art.role?.label??profile.id;
   int order=210;
   ConfigurationManagerAttributes Row(string label,string group="眼部渲染",bool percent=false)=>
    new ConfigurationManagerAttributes{Category=title,DispName=group+"●"+label,Order=order--,ShowRangeAsPercent=percent};
   var enabled=cfg.Bind(key,"enabled",true,new ConfigDescription("关闭后还原原有材质和动画，保留角色自身表情与灯光。",null,Row("启用眼部系统")));
   eyes.enabled=enabled.Value;enabled.SettingChanged+=(_,__)=>eyes.enabled=enabled.Value;
   void Slider(string id,string label,float value,float max,Action<float> apply,string help,bool dynamicGroup=false,float min=0){
    var item=cfg.Bind(key,id,value,new ConfigDescription(help,new AcceptableValueRange<float>(min,max),
     Row(label,dynamicGroup?"动态眼神":"眼部渲染",min==0&&max==1)));
    void Read()=>apply(item.Value>=min&&item.Value<=max?item.Value:value);
    item.SettingChanged+=(_,__)=>Read();Read();
   }
   void Lid(string id,string label,float initial,Action<float> set,string help,float min=0){
    var item=cfg.Bind(key,id,initial,new ConfigDescription(help,new AcceptableValueRange<float>(min,1),Row(label,"目影 2.0",min==0)));
    void Read()=>set(item.Value>=min&&item.Value<=1?item.Value:initial);
    Read();item.SettingChanged+=(_,__)=>Read();
   }
   if(layout!=null){
    bool receiver=layout.lids?.Ready==true;
    if(receiver){
     const string auto="自动",original="原生目影",shader="Shader 目影",blend="混合目影";
     var mode=cfg.Bind(key,"shadowMode",shader,new ConfigDescription(
      "默认使用 Shader。自动优先使用原生层，没有原生层时使用 Shader。原生模式在无独立层时保留原画。混合按比例分配同一浓度，缺少原生层时等同 Shader。",
      new AcceptableValueList<string>(auto,original,shader,blend),Row("目影模式","目影 2.0")));
     void SelectMode()=>eyes.mode=mode.Value==shader?EyeShadowMode.Shader:mode.Value==blend?EyeShadowMode.Hybrid:mode.Value==original?EyeShadowMode.Native:EyeShadowMode.Automatic;
     SelectMode();mode.SettingChanged+=(_,__)=>SelectMode();
     var color=cfg.Bind(key,"shadowColor",eyes.shadowColor,new ConfigDescription("程序目影的透光颜色。白色不压暗，黑色吸收较多。不使用透明通道。",null,Row("目影颜色","目影 2.0")));
     void ReadColor(){
      float Safe(float n)=>n>=0&&n<=1?n:1;
      var v=color.Value;eyes.shadowColor=new Color(Safe(v.r),Safe(v.g),Safe(v.b),1);
     }
     ReadColor();color.SettingChanged+=(_,__)=>ReadColor();
     if(layout.shadow>=0)Lid("hybrid","混合中 Shader 比例",.4f,x=>eyes.hybrid=x,"仅在混合模式下生效。0 为原生，1 为程序目影。");
     Lid("cover","覆盖高度",.35f,x=>eyes.coverage=x,"控制从上眼睑向下覆盖的范围。");
     Lid("blur","边缘柔和度",.25f,x=>eyes.softness=x,"越小越接近硬边。");
     Lid("arc","眼睑弧度",.19f,x=>eyes.curve=x,"根据两侧眼角调整弧线。");
     Lid("offset","纵向偏移",0,x=>eyes.offset=x,"以虹膜半高为单位。正值向上，负值向下。",-1);
     if(layout.lids.Iris)Lid("irisShade","虹膜受影",1,x=>eyes.irisShadow=x,"只作用于已识别的虹膜区域。");
     if(layout.lids.White)Lid("whiteShade","眼白受影",.8f,x=>eyes.whiteShadow=x,"独立眼白或混合材质内的眼白标记。");
     Lid("guard","高光保护",.92f,x=>eyes.highlightGuard=x,"减少程序阴影对原画高亮像素的影响。");
     Lid("socket","眼窝遮蔽",.45f,x=>eyes.socket=x,"眼角和上眼睑内部的柔和遮蔽。");
     Lid("sphere","眼球球面明暗",.48f,x=>eyes.sphere=x,"模拟眼球边缘的明暗过渡。");
     Lid("lash","睫毛投影",.52f,x=>eyes.lash=x,"沿眼睑弧线加强投影，跟随眨眼。");
     Lid("tear","下睑湿润高光",.52f,x=>eyes.tear=x,"低照度下减弱，夜视输入关闭。");
     if(layout.Has(EyePart.Iris)){
      Lid("depth","虹膜视差深度",.42f,x=>eyes.depth=x,"独立虹膜随视角产生浅层视差。");
      Lid("bend","角膜折射",.28f,x=>eyes.bend=x,"在可靠的虹膜贴图区域内进行局部折射近似。");
     }
    }
    if(layout.OwnsOpacity(profile)||receiver&&layout.shadow<0)
     Slider("eyeShadowOpacity","目影不透明度",layout.shadow<0?.32f:layout.opacity,1,x=>eyes.opacity=x,"原生和程序层共用基础浓度。0 去除可控目影，不移除贴图烘焙的阴影。");
    if(layout.shadow>=0||receiver){
     Slider("shadowTint","目影色调",0,1,x=>eyes.shadowTint=x,"负值偏冷，正值偏暖。零使用原色。",false,-1);
     Slider("shade","动态目影",.55f,1,x=>eyes.shade=x,"按光线方向和闭眼程度微调阴影，零锁定基础浓度。",true);
    }
    if(layout.Has(EyePart.White)){
     Slider("whiteGain","眼白亮度",1,1.6f,x=>eyes.white=x,"只校正独立眼白材质的基础色。1 保持原值。");
     Slider("whiteChroma","眼白饱和度",1,2,x=>eyes.whiteChroma=x,"0 灰阶，1 原色。");
    }
    if(layout.Has(EyePart.Iris)){
     Slider("irisGain","虹膜亮度",1,1.8f,x=>eyes.iris=x,"独立虹膜的基础色倍率。");
     Slider("irisChroma","虹膜饱和度",1,2,x=>eyes.irisChroma=x,"保留贴图透明度，1 使用原色。");
     Slider("cornea","角膜反光",.5f,1,x=>eyes.cornea=x,"近距离角膜柔和反光，需要有效的虹膜贴图范围。");
    }
    if(layout.Has(EyePart.Light))Slider("glint","原画高光亮度",1,2,x=>eyes.glint=x,"控制独立的眼睛亮点，不影响发丝高光。");
    if(layout.Has(EyePart.Light)||layout.Has(EyePart.Iris))Slider("catchlight","动态高光",.6f,1,x=>eyes.catchlight=x,"让已有高光响应明暗，并在有效虹膜区域加入随光向变化的反射。",true);
    if(layout.Has(EyePart.Lash))Slider("liner","睫毛与眼线明度",1,2,x=>eyes.liner=x,"独立睫毛的颜色倍率。纯黑部分仍为黑色。");
    if(layout.Has(EyePart.BrowShade))Slider("brow","眉睫阴影明度",1,2,x=>eyes.brow=x,"仅作用于单独的眉睫阴影材质。");
   }
   Slider("reaction","强光反应",1,1,x=>eyes.reaction=x,"直射强光时眯眼。有瞳孔形态或独立虹膜的角色还会收缩瞳孔。",true);
   Slider("focus","开镜专注",1,1,x=>eyes.focus=x,"开镜时降低随机眼动和镜头注视，保留动作视线。",true);
   Slider("sprint","奔跑反应",1,1,x=>eyes.breath=x,"冲刺时缩短自动眨眼的等待间隔。",true);
   Slider("hit","受击反应",1,1,x=>eyes.flinch=x,"受伤时短暂闭眼，存在对应眉形时皱眉。",true);
   Slider("fatigue","疲劳与脱水",1,1,x=>eyes.tired=x,"体力、能量或水分不足时眼睑略微下垂。",true);
  }
 }
 sealed class EyeEvents:IDisposable {
  IHealthController owner;
  float impulse;
  bool limited;
  void Hit(EBodyPart _,float amount,EFT.Ballistics.DamageInfo info){
   if(amount>0&&amount<10000)impulse=Mathf.Max(impulse,amount);
  }
  public EyeSignals Read(Player actor,bool preview){
   var input=EyeSignals.Rest;input.preview=preview;
   var health=!preview&&Alive(actor)?actor.HealthController:null;
   if(!ReferenceEquals(health,owner)){
    Dispose();owner=health;
    if(owner!=null)owner.ApplyDamageEvent+=Hit;
   }
   if(health==null)return input;
   input.aiming=actor.HandsController?.IsAiming==true||actor.ProceduralWeaponAnimation?.IsAiming==true;
   input.sprinting=actor.IsSprintEnabled;
   input.damage=impulse;impulse=0;
   var body=actor.Physical;
   if(!limited)try{
   if(body!=null){
    input.exhausted=body.Exhausted;
    if(body.Stamina!=null&&body.StaminaCapacity>0)input.stamina=Mathf.Clamp01(body.Stamina.NormalValue);
   }
   var water=health.Hydration;var energy=health.Energy;
   if(water.Maximum>0)input.water=Mathf.Clamp01(water.Normalized);
   if(energy.Maximum>0)input.energy=Mathf.Clamp01(energy.Normalized);
   }catch(NotImplementedException){limited=true;}catch(NotSupportedException){limited=true;}
   return input;
  }
  public void Dispose(){
   if(owner!=null)owner.ApplyDamageEvent-=Hit;
   owner=null;impulse=0;limited=false;
  }
 }
 void PrepareEyes(Rig r,Layer layer,float dt,bool active){
  if(layer.eyes==null)return;
  try{
   var driver=layer.eyes;
   var source=layer.events.Read(layer.actor,r.Preview||!active||!driver.Enabled);
   layer.light=layer.portrait.EyeSample(r.Skin);
   driver.Prepare(dt,source,layer.light);
   layer.view.BlinkRate=driver.Enabled?driver.state.Speed:1;
   if(driver.Enabled)layer.view.EyeMotionStrength*=driver.state.Motion;
   if(!active)driver.ReleaseFilm();
  }catch(Exception e){StopEyes(layer);Note(e);}
 }
 void ApplyEyes(Rig r,Layer layer,bool close){
  if(layer.eyes==null||layer.sleeping||layer.detail.Tier==CharacterDetail.Level.Far)return;
  try{
   bool expression=layer.view.ActionId!=0||layer.view.PreviewFace||layer.view.Face?.selected==true;
   layer.eyes.Apply(CharacterDetail.PresentationDelta(r.Preview,r.Preview?Time.unscaledDeltaTime:Time.deltaTime),layer.light,close,expression);
  }catch(Exception e){StopEyes(layer);Note(e);}
 }
 void StopEyes(Layer l){
  try{l.events.Dispose();}catch(Exception ex){Note(ex);}
  try{l.eyes?.Dispose();}catch(Exception ex){Note(ex);}
  l.eyes=null;l.view.BlinkRate=1;
 }
}
}
