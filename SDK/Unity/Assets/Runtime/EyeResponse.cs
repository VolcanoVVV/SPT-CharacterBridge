using UnityEngine;
namespace com.volcano.characterbridge {
public struct EyeLight {
 public float level,beam;
 public Vector2 direction,view;
 public Color color;
 public static EyeLight Studio=>new EyeLight{level=.48f,color=Color.white,direction=new Vector2(-.3f,.6f)};
}
public struct EyeSignals {
 public bool aiming,sprinting,exhausted,preview;
 public float water,energy,stamina,damage;
 public static EyeSignals Rest=>new EyeSignals{water=1,energy=1,stamina=1};
}
public sealed class EyeSettings {
 public bool enabled=true;
 public EyeShadowMode mode=EyeShadowMode.Shader;
 public Color shadowColor=new Color(.32f,.23f,.36f,1);
 public float coverage=.35f,softness=.25f,curve=.19f,offset,hybrid=.4f;
 public float irisShadow=1,whiteShadow=.8f,highlightGuard=.92f;
 public float socket=.45f,sphere=.48f,lash=.52f,tear=.52f,depth=.42f,bend=.28f;
 public float opacity=-1,shadowTint,white=1,whiteChroma=1,iris=1,irisChroma=1,glint=1,liner=1,brow=1;
 public float reaction=1,catchlight=.6f,cornea=.5f,shade=.55f,focus=1,flinch=1,tired=1,breath=1;
}
// Every actor owns its adaptation history. Blendshape values are never used
// as feedback. Manual sliders and animation remain the base of the expression.
public sealed class EyeResponse {
 public float adaptation,flash,hurt,fatigue,run,aim,blink,contraction,flutter;
 public float Speed=>Mathf.Clamp(1+.45f*run+.28f*fatigue-.15f*aim,.65f,2);
 public float Motion=>1-.87f*aim;
 float refractory;
 static float Ease(float a,float b,float dt,float seconds)=>Mathf.Lerp(a,b,1-Mathf.Exp(-dt/seconds));
 public void Tick(float dt,EyeSettings s,EyeSignals actor,EyeLight light){
  dt=Mathf.Clamp(dt,0,.15f);
  float level=Mathf.Clamp01(light.level);
  float shock=Mathf.Clamp01(light.beam);
  bool live=!actor.preview;
  float tired=live?Mathf.Max(Mathf.InverseLerp(.24f,0,actor.water),Mathf.InverseLerp(.19f,0,actor.energy),
   actor.exhausted?1:Mathf.InverseLerp(.16f,0,actor.stamina)):0;
  aim=Ease(aim,live&&actor.aiming?s.focus:0,dt,.09f);
  run=Ease(run,live&&actor.sprinting?s.breath:0,dt,.65f);
  fatigue=Ease(fatigue,tired*s.tired,dt,1.15f);
  refractory=Mathf.Max(0,refractory-dt);
  if(actor.damage>0&&live&&refractory<=0){hurt=s.flinch*Mathf.Lerp(.46f,1,Mathf.Clamp01(actor.damage/36));refractory=.27f;}
  else hurt*=Mathf.Exp(-dt/.125f);
  flash=Ease(flash,shock*s.reaction,dt,shock>flash?.067f:.31f);
  adaptation=Ease(adaptation,Mathf.Clamp01(.76f*level+.48f*shock),dt,level>adaptation?.16f:.77f);
  contraction=Mathf.Clamp01((adaptation-.26f)*1.36f*s.reaction);
  blink=Mathf.Clamp01((.22f*flash+.12f*fatigue+.035f*run)*(1-.65f*aim)+hurt*.77f);
  flutter=TimeIndependentGlint(light);
 }
 static float TimeIndependentGlint(EyeLight light)=>Mathf.Clamp01(light.level*.83f+light.beam*.63f);
}
}
