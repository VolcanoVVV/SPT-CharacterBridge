using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace com.volcano.characterbridge {
public sealed class EyeDriver:IDisposable {
 public static Shader Filter {get;private set;}
 public static void Install(Shader shader,string table){
  Filter=shader&&shader.isSupported&&shader.name=="Hidden/CharacterBridge/EyeFilm"?shader:null;
  EyeLayout.LoadIndex(table);
 }
 internal static void Free(Object obj){
  if(!obj)return;
  if(Application.isPlaying)Object.Destroy(obj);else Object.DestroyImmediate(obj);
 }
 readonly SkinnedMeshRenderer skin;
 readonly PmxPlayer pmx;
 readonly Material[] original;
 readonly List<Surface> surfaces=new List<Surface>();
 readonly List<Shape> shapes=new List<Shape>();
 readonly EyeSettings settings;
 readonly Portrait owner;
 public readonly LidShade shade;
 public readonly EyeResponse state=new EyeResponse();
 public bool Enabled=>settings.enabled;
 public int Filtered=>surfaces.FindAll(x=>x.film!=null&&x.film.Focused).Count;
 bool applied;
 static readonly int ColorKey=Shader.PropertyToID("_Color"),Mmd=Shader.PropertyToID("_CBMmd"),Tex=Shader.PropertyToID("_MainTex");
 sealed class Shape {
  public int index; public float before,after; public string name;
 }
 sealed class Surface {
  public Material a,b,template;
  public EyePart part;
  public EyeFilm film;
  public Texture source;
  public bool own;
  public Vector4 originalA,originalB,baseA,baseB;
  public bool alpha,color;
  public void Save(){
   if(color){originalA=a.GetVector(ColorKey);if(b)originalB=b.GetVector(ColorKey);}
   if(alpha){baseA=a.GetVector(Mmd);if(b)baseB=b.GetVector(Mmd);}
  }
  public void Reset(){
   if(!a)return;
   if(color){a.SetVector(ColorKey,originalA);if(b)b.SetVector(ColorKey,originalB);}
   if(alpha){a.SetVector(Mmd,baseA);if(b)b.SetVector(Mmd,baseB);}
   if(film!=null){a.SetTexture(Tex,source);if(b)b.SetTexture(Tex,source);}
  }
  public void Scale(float gain,float tint){
   if(!color)return;
   Vector4 Adjust(Vector4 v){
    v.x*=gain;v.y*=gain;v.z*=gain;
    if(tint!=0){
     var t=Vector4.Lerp(new Vector4(.13f,.2f,.32f,0),new Vector4(.36f,.14f,.08f,0),.5f+.5f*tint);
     float w=v.w;v=Vector4.Lerp(v,t,Mathf.Abs(tint));v.w=w;
    }
    return v;
   }
   a.SetVector(ColorKey,Adjust(originalA));if(b)b.SetVector(ColorKey,Adjust(originalB));
  }
 }
 public EyeDriver(Profile profile,SkinnedMeshRenderer renderer,Portrait fx,PmxPlayer player,EyeSettings controls){
  skin=renderer;settings=controls;pmx=player;
  var layout=profile.optics??new EyeLayout(profile,skin);
  owner=fx;
  shade=new LidShade(layout,skin,settings,fx?.InstancePaint(skin)!=null);
  fx?.BindLids(skin,shade);
  var mesh=skin.sharedMesh;
  var toons=skin.sharedMaterials;var paint=fx?.InstancePaint(skin);
  if(pmx==null)original=(Material[])toons.Clone();
  try{
   for(int i=0;i<layout.slots.Length&&i<toons.Length;i++){
    var part=layout.slots[i];if(part==EyePart.None||!toons[i])continue;
    var m=toons[i];
    var s=new Surface{part=part,template=m,own=pmx==null,b=paint!=null&&i<paint.Length?paint[i]:null};
    surfaces.Add(s);
    if(s.own)toons[i]=new Material(m){hideFlags=HideFlags.HideAndDontSave};
    s.a=toons[i];
    s.alpha=part==EyePart.Shadow&&m.HasProperty(Mmd)&&(!s.b||s.b.HasProperty(Mmd));
    s.color=m.HasProperty(ColorKey)&&(!s.b||s.b.HasProperty(ColorKey));
    if((part==EyePart.Iris||part==EyePart.White)&&m.HasProperty(Tex)&&m.GetTexture(Tex)&&(!s.b||s.b.HasProperty(Tex))){
     s.source=m.GetTexture(Tex);
     s.film=new EyeFilm(s.source,mesh,i,part==EyePart.Iris);
    }
   }
   if(original!=null&&surfaces.Count!=0)skin.sharedMaterials=toons;
   void ShapeFor(string kind,string name){
    int index=mesh.GetBlendShapeIndex(name);
    if(index>=0&&!shapes.Exists(x=>x.index==index))shapes.Add(new Shape{index=index,name=kind});
   }
   ShapeFor("lid","L_blink_pose");ShapeFor("lid","R_blink_pose");
   if(shapes.Count==0)foreach(var name in profile.blinkKeys??Array.Empty<string>())if(!string.IsNullOrEmpty(name))ShapeFor("lid",name);
   var pose=new FacePose(mesh,profile.art?.role?.performance);
   foreach(var channel in pose.channels){
    if(channel.key=="browMad"||channel.key=="browDown"&&!shapes.Exists(x=>x.name=="brow")){
     shapes.RemoveAll(x=>x.name=="brow");shapes.Add(new Shape{index=channel.shape,name="brow"});
    }
    if(channel.key=="pupilSize"&&(pmx==null||!pmx.HasPupil))shapes.Add(new Shape{index=channel.shape,name="pupil"});
   }
   if(!shapes.Exists(x=>x.name=="brow")){
    ShapeFor("brow","L_brow_down_pose");ShapeFor("brow","R_brow_down_pose");
   }
   nativePupil=pmx!=null&&pmx.HasPupil||shapes.Exists(x=>x.name=="pupil");
   if(pmx!=null)pmx.ShadowSlot=layout.shadow;
  }catch{Dispose();throw;}
 }
 readonly bool nativePupil;
 public void Restore(){
  if(!applied)return;applied=false;
  foreach(var shape in shapes)if(skin&&skin.sharedMesh&&shape.index<skin.sharedMesh.blendShapeCount&&
   Mathf.Abs(skin.GetBlendShapeWeight(shape.index)-shape.after)<.001f)skin.SetBlendShapeWeight(shape.index,shape.before);
  foreach(var surface in surfaces)surface.Reset();
 }
 public void Prepare(float dt,EyeSignals actor,EyeLight light){
  Restore();
  if(Enabled)state.Tick(dt,settings,actor,light);
  if(pmx==null)return;
  pmx.FocusScale=Enabled?state.Motion:1;
  pmx.EyeContraction=Enabled?state.contraction*.46f:0;
  pmx.ShadowOpacity=Enabled?settings.opacity:-1;
  pmx.BlinkRate=Enabled?state.Speed:1;
 }
 public void Apply(float dt,EyeLight light,bool close,bool expression){
  Restore();
  if(!Enabled||!skin){ReleaseFilm();return;}
  applied=true;
  float lid=0;
  foreach(var shape in shapes){
   float old=shape.before=skin.GetBlendShapeWeight(shape.index);
   float v=shape.name=="brow"?state.hurt*.48f:shape.name=="pupil"?state.contraction*.46f:state.blink;
   if(expression&&shape.name!="pupil")v=0;
   // Do not double-close, reduce a wink or replace a stronger authored cue.
   shape.after=old<0?old:Mathf.Max(old,100*v);
   if(shape.after!=old)skin.SetBlendShapeWeight(shape.index,shape.after);
   if(shape.name=="lid")lid=Mathf.Max(lid,Mathf.Clamp01(shape.after*.01f));
  }
  var s=settings;
  shade.Begin(skin);
  foreach(var t in surfaces){
   if(!t.a)continue;
   if(t.own&&t.template){
    if(t.color)t.a.SetVector(ColorKey,t.template.GetVector(ColorKey));
    if(t.alpha)t.a.SetVector(Mmd,t.template.GetVector(Mmd));
   }
   t.Save();
   switch(t.part){
    case EyePart.Shadow:
     if(t.alpha){
      var a=t.baseA;
      if(pmx==null&&s.opacity>=0)a.y=s.opacity;
      float bias=Mathf.Clamp(light.direction.y,-1,1)*.24f*light.level-.34f*lid;
      // Split the same opacity after PMX material morphs. Both branches
      // share one budget, including lights and blink response.
      shade.FromNative(a.y);
      a.y=Mathf.Clamp01(a.y*(1+bias*s.shade))*shade.NativeWeight;
      t.a.SetVector(Mmd,a);if(t.b){var b=t.baseB;b.y=a.y;t.b.SetVector(Mmd,b);}
     }
     t.Scale(1,s.shadowTint);break;
    case EyePart.White:t.Scale(s.white,0);break;
    case EyePart.Iris:t.Scale(s.iris,0);break;
    case EyePart.Light:t.Scale(s.glint*Mathf.Lerp(1,.68f+.55f*state.flutter,Mathf.Clamp01(s.catchlight)),0);break;
    case EyePart.BrowShade:t.Scale(s.brow,0);break;
    case EyePart.Lash:t.Scale(s.liner,0);break;
   }
   if(t.film==null)continue;
   if(!close&&t.part==EyePart.Iris&&s.irisChroma==1){t.film.Dispose();continue;}
   bool iris=t.part==EyePart.Iris;
   float energy=close&&iris?state.flutter*(1-lid):0;
   var ray=Vector2.ClampMagnitude(light.direction,1);
   var spec=new Vector4(-.19f+.22f*ray.x,.21f+.16f*ray.y,energy*s.catchlight*.27f,energy*s.cornea*.18f);
   var tone=new Vector4(iris?s.irisChroma:s.whiteChroma,close&&iris&&!nativePupil?state.contraction*.23f:0,light.view.x,light.view.y);
   var lit=Color.Lerp(Color.white,light.color,.5f);
   var optics=close&&iris?new Vector4(s.depth,s.bend,0,0):Vector4.zero;
   var result=t.film.Update(dt,spec,tone,lit,optics);
   if(result&&result!=t.source){t.a.SetTexture(Tex,result);if(t.b)t.b.SetTexture(Tex,result);}
  }
 }
 public void ReleaseFilm(){foreach(var row in surfaces)row.film?.Dispose();}
 public void Dispose(){
  Restore();ReleaseFilm();
  if(skin)owner?.BindLids(skin,null);shade?.Dispose();
  if(pmx!=null){pmx.ShadowSlot=-1;pmx.ShadowOpacity=-1;pmx.FocusScale=pmx.BlinkRate=1;pmx.EyeContraction=0;}
  if(original!=null&&skin)skin.sharedMaterials=original;
  foreach(var row in surfaces)if(row.own)Free(row.a);
  surfaces.Clear();
 }
}
}
