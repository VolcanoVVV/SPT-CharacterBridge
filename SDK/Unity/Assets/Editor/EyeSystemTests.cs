using System;
using System.Linq;
using UnityEngine;
using CharacterBridge;

// Executed with a fresh display instance. All changes are instance-local.
public static class EyeSystemTests {
 static void Must(bool value,string label){if(!value)throw new Exception("Eye QA "+label);}
 public static void Signals(){
  Must(new EyeSettings().mode==EyeShadowMode.Automatic,"native-first default");
  Must(EyeLayout.Encode(new[]{"M018_目影","M008_目光2","发影","眉睫影","Face","睫","Sclera","Iris"})=="43060512","material roles");
  for(int i=0;i<=100;i++){
   float x=i/100f;
   Must(LidShade.Fraction(EyeShadowMode.Native,false,true,x)==0,"native without a layer");
   Must(LidShade.Fraction(EyeShadowMode.Automatic,false,true,x)==1,"automatic without a layer");
   Must(LidShade.Fraction(EyeShadowMode.Automatic,true,true,x)==0,"automatic with a layer");
   Must(LidShade.Fraction(EyeShadowMode.Hybrid,false,true,x)==1,"hybrid fallback");
   Must(LidShade.Fraction(EyeShadowMode.Shader,true,false,x)==0,"unavailable receiver");
   foreach(EyeShadowMode mode in Enum.GetValues(typeof(EyeShadowMode))){
    Must(LidShade.Fraction(mode,true,true,x)==0,"duplicate native "+mode);
    Must(LidShade.Fraction(mode,false,false,x)==0,"no receiver "+mode);
   }
   float fraction=LidShade.Fraction(EyeShadowMode.Hybrid,true,true,x);
   for(int j=0;j<=100;j++){
    float opacity=j/100f;
    float combined=1-(1-opacity*(1-fraction))*(1-opacity*fraction);
    Must(combined<=opacity+.00001f,"double application");
   }
  }
  Debug.Log("EYE_MODES 10201 alpha samples");
  foreach(int fps in new[]{30,60,120}){
   var actor=EyeSignals.Rest;var s=new EyeSettings();var r=new EyeResponse();
   var beam=new EyeLight{level=1,beam=1,color=Color.white};
   void Advance(float time,EyeLight l){
    for(int i=0;i<Mathf.RoundToInt(time*fps);i++)r.Tick(1f/fps,s,actor,l);
   }
   Advance(.7f,beam);Must(r.contraction>.8f&&r.blink>.2f,"glare");
   actor.aiming=true;Advance(.8f,beam);Must(r.Motion<.15f&&r.blink<.1f,"focus");
   actor.aiming=false;actor.sprinting=true;Advance(2,default);
   Must(r.Speed>1.37f&&r.contraction<.01f,"running");
   actor.sprinting=false;actor.water=.01f;Advance(3,default);
   Must(r.fatigue>.84f&&r.blink>.09f,"water");
   actor.damage=40;Advance(1f/fps,default);Must(r.hurt>.99f&&r.blink>.7f,"hit");
   actor=EyeSignals.Rest;Advance(6,default);
   Must(r.blink<.002f&&Mathf.Abs(r.Speed-1)<.003f,"settling");
   Debug.Log("EYE_SIGNALS "+fps);
  }
 }
 public static void Verify(Profile p,SkinnedMeshRenderer skin,Portrait fx){
  var data=p.art.role?.performance;
  var layout=p.optics??new EyeLayout(p,skin);
  var originals=skin.sharedMaterials;
  var baseM=originals.Select(m=>m.HasProperty("_CBMmd")?m.GetVector("_CBMmd"):Vector4.zero).ToArray();
  var mesh=skin.sharedMesh;
  var settings=new EyeSettings{mode=EyeShadowMode.Native,shade=0,catchlight=0,cornea=0,reaction=0};
  var pose=EyeSignals.Rest;var lighting=EyeLight.Studio;
  var lids=new[]{"L_blink_pose","R_blink_pose"}.Select(mesh.GetBlendShapeIndex).ToArray();
  var baseWeights=Enumerable.Range(0,mesh.blendShapeCount).Select(skin.GetBlendShapeWeight).ToArray();
  try{
   using var pmx=data==null?null:new PmxPlayer(data,skin,fx);
   using var eyes=new EyeDriver(p,skin,fx,pmx,settings);
   var toon=skin.sharedMaterials;
   if(layout.shadow>=0){
    foreach(var v in new[]{0f,.73f,1f,layout.opacity}){
     settings.opacity=v;
     for(int j=0;j<30;j++){
      eyes.Restore();pmx?.Restore();
      foreach(int lid in lids)if(lid>=0)skin.SetBlendShapeWeight(lid,j>=10&&j<20?100:0);
      eyes.Prepare(.016f,pose,lighting);pmx?.Step(.016f);eyes.Apply(.016f,lighting,true,false);
      for(int i=0;i<toon.Length;i++){
       var expected=baseM[i];if(i==layout.shadow)expected.y=v;
       if(!toon[i].HasProperty("_CBMmd"))continue;
       Must(toon[i].GetVector("_CBMmd")==expected&&fx.ReadSurface(skin,i)==expected,"shadow or neighbor "+p.id+" slot="+i+" alpha="+v);
       Must(originals[i].GetVector("_CBMmd")==baseM[i],"shared template changed");
      }
     }
    }
   }
   if(layout.shadow>=0)Must(!eyes.shade.Available,"duplicate native receiver "+p.id);
   if(eyes.shade.Available||layout.shadow>=0){
    foreach(var mode in new[]{EyeShadowMode.Native,EyeShadowMode.Shader,EyeShadowMode.Hybrid,EyeShadowMode.Automatic}){
     settings.mode=mode;settings.opacity=.43f;settings.hybrid=.42f;
     eyes.Prepare(.016f,pose,lighting);pmx?.Step(.016f);
     eyes.Apply(.016f,lighting,true,false);
     float f=LidShade.Fraction(mode,layout.shadow>=0,true,.42f);
     Must(Mathf.Abs(eyes.shade.ShaderOpacity-.43f*f)<.001f,p.id+" opacity budget "+mode);
     if(layout.shadow>=0){
      float native=fx.ReadSurface(skin,layout.shadow).y;
      Must(Mathf.Abs(native+eyes.shade.ShaderOpacity-.43f)<.001f,"native mix "+mode);
      Must(Mathf.Abs(toon[layout.shadow].GetVector("_CBMmd").y-native)<.001f,"dual material");
     }
     eyes.Restore();
    }
    settings.mode=EyeShadowMode.Automatic;
   }
   var smile=data?.emotions.FirstOrDefault(x=>x.id=="joy");
   float prior=smile!=null?data.Get(smile.id):0;
   try{
    if(smile!=null)data.Set(smile.id,.65f);
    foreach(int fps in new[]{30,60,120}){
     float dt=1f/fps;
     for(int j=0;j<fps;j++){
      eyes.Restore();pmx?.Restore();
      bool wink=j>=fps/4&&j<fps/2;
      for(int h=0;h<2;h++)if(lids[h]>=0)skin.SetBlendShapeWeight(lids[h],h==0&&wink?100:0);
      pose.damage=j==fps/3?30:0;
      eyes.Prepare(dt,pose,lighting);pmx?.Step(dt);
      var values=Enumerable.Range(0,mesh.blendShapeCount).Select(skin.GetBlendShapeWeight).ToArray();
      eyes.Apply(dt,lighting,false,true);
      for(int i=0;i<values.Length;i++)Must(Mathf.Abs(values[i]-skin.GetBlendShapeWeight(i))<.001f,"authored override");
      if(wink&&lids[0]>=0)Must(skin.GetBlendShapeWeight(lids[0])>99,"wink");
      eyes.Restore();eyes.Apply(dt,lighting,false,false);
      foreach(int i in lids)if(i>=0)Must(skin.GetBlendShapeWeight(i)>=values[i],"weakened blink");
      eyes.Restore();
      for(int i=0;i<values.Length;i++)Must(Mathf.Abs(values[i]-skin.GetBlendShapeWeight(i))<.001f,"drift");
     }
    }
   }finally{if(smile!=null)data.Set(smile.id,prior);}
   settings.enabled=false;eyes.Prepare(0,pose,lighting);pmx?.Step(0);eyes.Apply(0,lighting,true,false);
   for(int i=0;i<toon.Length;i++)Must(toon[i].mainTexture==originals[i].mainTexture,"texture leak");
  }finally{
   for(int i=0;i<baseWeights.Length;i++)skin.SetBlendShapeWeight(i,baseWeights[i]);
  }
  Must(skin.sharedMaterials.SequenceEqual(originals),"ownership");
  Debug.Log($"EYE_PASS {p.id} shadow={layout.shadow} opacity={layout.opacity} blink={lids.Count(x=>x>=0)}");
 }
}
