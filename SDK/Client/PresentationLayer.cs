using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
namespace CharacterBridge {
public sealed partial class Plugin {
 sealed class Layer {
  public readonly GearInventory gearItems=new GearInventory();
  public Talking talk;
  public int extensionAction;
  public EyeDriver eyes;public EyeLight light;
  public readonly EyeEvents events=new EyeEvents();
  public EFT.PlayerBody wearBody;public Wardrobe wear;public float retryWear;public int lastWear=-1;
  public Pack pack;
  public PmxPlayer performance;
  public readonly RenderOffset itemOffset=new RenderOffset(),leftOffset=new RenderOffset();
  public Transform leftVisual;
  public MenuPlayerPoser poser;public Transform scaledItem;
  public EFT.Player.AbstractHandsController heldController;
  public readonly MagazineVisual magazine=new MagazineVisual();
  public Transform previewItem;public float nextItemCheck;public bool previewDance;
  public readonly HeldVisuals remoteHeld=new HeldVisuals();
  public uint previewRun;
  public readonly VisualTarget target=new VisualTarget();
  public EFT.UI.PlayerModelView ownerView;
  public EFT.UI.CameraImage ownerImage;
  public int lensProbe,missingLens;
  public bool reported,reportedDance;
  public uint reportedRun;
  public EFT.Player actor;public Presentation view;public bool sleeping;
  public readonly CharacterDetail detail=new CharacterDetail();
  public WalkState walk;
  public float performanceTime;public CameraGaze gaze;public float lastSupport=-1;public float supportY;
  public WaterContact water;public Portrait portrait;public float sampled,nextProbe;
 }
 readonly Dictionary<Rig,Layer> layers=new Dictionary<Rig,Layer>();
 ConfigEntry<KeyboardShortcut> danceKey;
 ConfigEntry<bool> cull,terrainFeet,distanceLod,rainWind,rainMotion;
 Vector3 rainDrift;
 ConfigEntry<float> faceFocus;
 int terrainMask;
 ConfigEntry<string> shadowQuality,collisionQuality;
 ConfigEntry<float> selfShadow,shadowSoftness;
 float weatherAt,previousWeather;
 WaterSource waterSource;
 WaterContact.Sample sample;
 MotionContacts.Quality SelectedContacts=>collisionQuality.Value switch{
  "原有"=>MotionContacts.Quality.Legacy,"低"=>MotionContacts.Quality.Low,
  "中"=>MotionContacts.Quality.Medium,"极高"=>MotionContacts.Quality.Ultra,_=>MotionContacts.Quality.High};
 ConfigEntry<float> inertiaStrength,hairAir,blinkRecoil;
 void SetupLayers(){
  SetupSpeech();
  var range=new AcceptableValueRange<float>(0,1.5f);
  inertiaStrength=General("动作","身体惯性",1f,new ConfigDescription("跑跳时大腿后侧和支持的上身区域轻微回弹。零关闭附加形变，保留已有物理。",range));
  hairAir=General("动作","发丝迎风",1f,new ConfigDescription("移动时发束顺着相对气流偏转。零保留原有发束弹簧。",range));
  blinkRecoil=General("动作","眨眼回弹",1f,new ConfigDescription("双眼重新睁开时视线轻微回弹。零关闭。",range));
  SetupWearables();
  var bangs=General("渲染","刘海透眼强度",.72f,new ConfigDescription("仅影响标记了眼周范围的前发材质，0 为不透明。",new AcceptableValueRange<float>(0,1)));
  var line=General("渲染","分材质描边宽度",1f,new ConfigDescription("按角色材质指定的乘色线宽缩放。0 关闭，1 使用原设定。",new AcceptableValueRange<float>(0,2)));
  void ApplyStyle()=>Portrait.SetIllustration(bangs.Value,line.Value);
  bangs.SettingChanged+=(_,__)=>ApplyStyle();
  line.SettingChanged+=(_,__)=>ApplyStyle();
  ApplyStyle();
  var adaptive=General("渲染","描边随距离变化",true,new ConfigDescription("按每台相机的实际取景调节。关闭后沿用原线宽和远距裁剪。"));
  var close=General("渲染","近景描边倍率",1.22f,new ConfigDescription("与分材质线宽相乘。到渐细起点恢复原宽。",new AcceptableValueRange<float>(1,2)));
  var start=General("渲染","描边渐细起点",2f,new ConfigDescription("等效 60 度垂直视角下的米数。四分之一距离内使用近景倍率。",new AcceptableValueRange<float>(.4f,6)));
  var end=General("渲染","描边渐细终点",12f,new ConfigDescription("到此距离达到远景倍率。至少晚于起点 0.5 米，原有最远裁剪仍有效。",new AcceptableValueRange<float>(1,28)));
  var far=General("渲染","远景描边倍率",0f,new ConfigDescription("0 为远处停止绘制轮廓。1 为保留原宽。",new AcceptableValueRange<float>(0,1)));
  void ApplyDistance()=>Portrait.SetInkDistance(adaptive.Value,close.Value,start.Value,end.Value,far.Value);
  adaptive.SettingChanged+=(_,__)=>ApplyDistance();
  close.SettingChanged+=(_,__)=>ApplyDistance();
  start.SettingChanged+=(_,__)=>ApplyDistance();
  end.SettingChanged+=(_,__)=>ApplyDistance();
  far.SettingChanged+=(_,__)=>ApplyDistance();
  ApplyDistance();
  SetupParty();SetupView();
  gunScale=General("动作","第三人称枪模缩放",1f,new ConfigDescription("第三人称和角色预览的手持与背负模型按同一比例缩小，双手间距同步调整。0 关闭，1 按臂展自动适配，2 为两倍缩小幅度。实际尺寸最低保留 50%。",new AcceptableValueRange<float>(0,ArmSize.MaxStrength)));
  armScale=General("动作","第一人称手臂放大",1f,new ConfigDescription("仅影响第一人称显示。0 为原尺寸，1 自动适配，继续增大可加强效果。内置手部驱动和成功恢复原模的旧包以掌心为基准等比调整。0 可恢复原尺寸。无法恢复时通用驱动沿骨轴增粗。最大 160%，不修改第三人称模型。",new AcceptableValueRange<float>(0,ArmSize.MaxStrength)));
  handHeight=General("动作","手部高度适配",1f,new ConfigDescription("第三人称和预览按实时肩线、臂长和可达范围同步调整双手与手持物。1 自动，0 关闭。",new AcceptableValueRange<float>(0,1.5f)));
  collisionQuality=General("优化","角色碰撞精度","高",new ConfigDescription("支持分区碰撞的角色包生效。原有保留旧版。低优先主要挂件与身体，中增加裙摆和袖围，高增加骨链互撞，极高增加局部自碰撞与高速穿越检查。启用距离分级后，中距离最高使用中档。",new AcceptableValueList<string>("原有","低","中","高","极高")));
  distanceLod=General("优化","角色距离分级",true,"中距离降低发束和挂件的更新频率，远处暂停次级物理并逐渐过渡到基础渲染。预览保留完整效果。");
  shadowQuality=General("渲染","自阴影精度","清晰",new ConfigDescription("原有使用全身投影。清晰增加近景头部专用投影。超清提高近景头部和全身分辨率，增加显存和绘制开销。",new AcceptableValueList<string>("原有","清晰","超清")));
  faceFocus=General("渲染","刘海阴影清晰度",1f,new ConfigDescription("只收窄双眼附近的自阴影过渡。0 恢复原过滤，1 最清晰。",new AcceptableValueRange<float>(0,1)));
  rainWind=General("渲染","雨滴随风偏转",true,"随战局风向偏转流动水滴。关闭后忽略风，静止水珠保持附着。");
  rainMotion=General("渲染","雨滴随移动偏转",true,"按角色的水平移动速度向相对来风方向偏转。两项都关闭时沿材质设定的下坡方向流动。");
  terrainFeet=General("动作","双脚地形适配",true,"站立和动作时分别探测两脚下的台阶、坡面。只调整展示模型。");
  terrainMask=LayerMask.GetMask("HighPolyCollider","Terrain","LowPolyCollider","Default","StaticObject");
  selfShadow=General("渲染","角色自阴影",.31f,new ConfigDescription("刘海、下巴与服装投影，设为 0 关闭。",new AcceptableValueRange<float>(0,.7f)));
  shadowSoftness=General("渲染","自阴影柔和度",.56f,new ConfigDescription("投影边缘的柔和程度。",new AcceptableValueRange<float>(0,1)));
  waterSource=new WaterSource();sample=waterSource.Sample;
  danceKey=General("动作","切换舞步",new KeyboardShortcut(KeyCode.N),"长按打开动作转盘，滚轮换页，R 编辑，再选当前动作停止。");
  cull=General("优化","暂停不可见模型的二次运动",true,"保留主骨架与动作时钟。");
 }
 int lastSkyState=-1;
 float nextSkyLog;
 void EnvironmentStep(){
  if(Time.unscaledTime<weatherAt)return;weatherAt=Time.unscaledTime+.25f;
  var sky=TOD_Sky.Instantiated?TOD_Sky.Instance:null;
  var scatter=Color.black;
  bool validSky=sky&&sky.isActiveAndEnabled&&sky.Initialized;
  if(validSky){
   // TOD retains atmospheric colour after weather has dimmed its directional
   // light. Share the daylight sample across cameras, actors and wet/dry states.
   if(LightingRig.SolarWindow(sky.SunZenith)>0&&sky.Components!=null&&sky.Components.DomeTransform)
    scatter=sky.SampleSkyColor();
   Portrait.SetDaySky(sky.SunZenith,sky.AmbientColor,scatter);
  }else Portrait.SetSunZenith(sky&&sky.isActiveAndEnabled?sky.SunZenith:-1);
  var weather=EFT.Weather.WeatherController.Instance;
  var curve=weather?weather.WeatherCurve:null;
  float target=curve!=null?Climate.Unit(curve.Rain):0;
  var season=Seasons.Controller;
  var precipState=weather&&weather.RainController?weather.RainController.State:null;
  bool winter=precipState is RainController.AbstractStateWinter||
   (precipState==null&&season!=null&&season.Season==ESeason.Winter);
  Vector2 direction=curve!=null?curve.Wind:Vector2.zero;
  Portrait.WeatherSample=Climate.Sample(curve!=null,season!=null,winter,target,curve?.Fog??0,
   season?.SnowLevelOnTerrain??0,curve?.Temperature??10,direction.x,direction.y,
   validSky?LightingRig.SolarWindow(sky.SunZenith):-1,weather?weather.GetInstanceID():0);
  // Use the same horizontal velocity and XZ mapping as ControlRain.
  var wind=curve!=null&&weather.WindController!=null?curve.Wind*weather.WindController.RainWindMultiplier:Vector2.zero;
  rainDrift=new Vector3(wind.x,0,wind.y);
  // One diagnostic on a weather/light transition, not a per-frame trace.
  if(weather&&validSky){
   float power=sky.Components!=null&&sky.Components.LightSource?sky.LightIntensity:0;
   int state=(target>.01f?1:0)|(power<.1f?2:0)|(LightingRig.SolarWindow(sky.SunZenith)<=0?4:0);
   if(state!=lastSkyState&&Time.unscaledTime>=nextSkyLog){
    nextSkyLog=Time.unscaledTime+2;lastSkyState=state;
    PortraitLog($"sky rain={Portrait.WeatherSample.Rain:F3} snow={Portrait.WeatherSample.Snow:F3} fog={Portrait.WeatherSample.Fog:F4} zenith={sky.SunZenith:F1} sun={power:F3} unity={RenderSettings.ambientSkyColor.grayscale:F3} ambient={sky.AmbientColor.grayscale:F3} scatter={scatter.grayscale:F3}");
   }
  }else lastSkyState=-1;
  float dt=Mathf.Clamp(Time.unscaledTime-previousWeather,0,.5f);previousWeather=Time.unscaledTime;
  foreach(var pack in packs){
   float rain=pack.receivesWeather?Portrait.WeatherSample.Rain:target;
   pack.wet=weather?pack.p.art.Advance(pack.wet,rain,dt):0;
   pack.fx?.Weather(-1,pack.wet,rain);
  }
 }
 static EFT.Player FindActor(Rig r){
  var player=r.Anchor.GetComponentInParent<EFT.Player>();
  if(!player)player=r.Drivers[0].GetComponentInParent<EFT.Player>();
  if(!player&&!r.Preview){
   var local=Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer;
   if(local&&(r.Anchor.IsChildOf(local.Transform.Original)||r.Anchor==local.PlayerBones?.Pelvis?.Original))player=local;
  }
  return player;
 }
 void Attach(Rig r,Pack pack){
  if(r.P.outfit==null)return;
  var layer=new Layer{pack=pack,actor=FindActor(r),view=new Presentation(r,pack.clips,r.Model.GetInstanceID())};
  layer.gaze=new CameraGaze(r.Skin,r.P.art?.role?.gaze,r.P.art?.role?.performance?.eyes);
  layers.Add(r,layer);
  layer.portrait=pack.fx;r.GearPortrait=pack.fx;
  var data=r.P.art?.role?.performance;
  if(!r.Preview)layer.talk=new Talking(r.Skin,data){extensionRig=r};
  if(data!=null)layer.performance=new PmxPlayer(data,r.Skin,pack.fx){ExtensionRig=r};
  try{layer.eyes=new EyeDriver(r.P,r.Skin,pack.fx,layer.performance,pack.bindings.eyes);}catch(Exception ex){Note(ex);}
  layer.water=new WaterContact(r.Skin,r.P);
  if(!layer.water.Ready)Once("No two foot chains for water contact: "+r.P.id);
  Once("SDK ready "+r.P.id+" clips="+pack.clips.Count+" linkedSkirt="+layer.view.ClothReady+" actionSeconds="+layer.view.Duration);
 }
 void ReleaseLayer(Rig r){
  RemoveBody(r);
  if(layers.TryGetValue(r,out var e)){
   API.Foundation.Advance(r.ExtensionActor,ref e.extensionAction,0,0);
   StopSpeech(e);StopEyes(e);e.gaze.Restore();e.gaze.recoil?.Reset();ClearWear(e);e.performance?.Dispose();layers.Remove(r);e.magazine.Restore();e.itemOffset.Restore();e.leftOffset.Restore();e.remoteHeld.Restore();try{e.view.Dispose();}catch(Exception ex){Note(ex);}
  }
 }
 void Frame(Rig r){
  var art=r.P.art;
  float dt=CharacterDetail.PresentationDelta(r.Preview,r.Preview?Time.unscaledDeltaTime:Time.deltaTime);
  var visible=r.Preview||!cull.Value||r.Skin.isVisible;
  float springDt=dt;bool far=false;
  if(layers.TryGetValue(r,out var layer)){
   float distance=0;
   if(distanceLod.Value&&!r.Preview&&(!layer.actor||!layer.actor.IsYourPlayer)){
    var camera=EFT.CameraControl.CameraManager.Instance?.Camera;
    distance=CharacterDetail.Distance(camera,r.Anchor.position);
   }
   springDt=layer.detail.Advance(distance,dt);
   far=layer.detail.Tier==CharacterDetail.Level.Far;
   if(layer.water!=null&&layer.water.Ready&&layer.portrait!=null&&Time.time>=layer.nextProbe){
    float now=Time.time;
    layer.nextProbe=now+(!visible||far ? .3f : .08f);
    try{
     if(r.Preview)layer.water.Clear();
     else layer.water.Update(sample,(now-layer.sampled)/Mathf.Max(.25f,art.drySeconds));
     layer.portrait.Contact(r.Skin,layer.water.left,layer.water.right);
    }catch(Exception error){layer.water=null;Note(error);}
    layer.sampled=now;
   }
   var state=ActionBus.Read(layer.actor,r.Preview);
   var move=Match(layer.pack,state.id,state.key);
   int id=move!=null?state.id:0;
   float elapsed=id>0?(float)(ActionBus.Now-state.start):0;
   if(!r.Preview&&layer.actor&&!layer.actor.IsYourPlayer&&id>0&&layer.view.Supports(id)&&Alive(layer.actor))
    layer.remoteHeld.Set(layer.actor.HandsController?.ControllerGameObject);
   else layer.remoteHeld.Restore();
   // Partial clips inherit the current pelvis yaw, which can differ from
   // the input yaw in third person. Apply only the remaining difference.
   float yaw=r.BodyHeading??(layer.actor?layer.actor.Rotation.x:0);
   if(!r.Preview&&layer.portrait!=null){
    bool moving=rainMotion.Value&&layer.actor&&!far;
    layer.portrait.RainMotion(r.Skin,moving?layer.actor.Position:Vector3.zero,
     yaw,rainWind.Value?rainDrift:Vector3.zero,moving);
   }
   float? heading=r.Preview?r.BodyHeading:state.facing??yaw;
   if(r.Preview&&id>0&&elapsed>=0&&facingMode.Value==CameraFacing)
    heading=layer.target.Heading(state.run,r.BodyHeading,r.Skin,r.RootTarget,
     PreviewRotationRoot(r.Anchor,layer.poser,layer.ownerView));
   layer.pack.bindings.ApplyIdle(layer.view);
   layer.pack.bindings.PrepareFace(layer.view,r.Preview&&panelCursor&&panel!=null&&panel.EditingRole(r.P.art.role?.label));
   layer.performanceTime=Math.Max(0,elapsed);
   API.Foundation.Advance(r.ExtensionActor,ref layer.extensionAction,elapsed>=0?id:0,layer.performanceTime);
   if(layer.performance!=null)layer.view.BlinkGain=r.P.art.role.performance.Get("blink",1);
   layer.view.EyeMotionStrength=far?0:layer.pack.bindings.EyeMotion;
   PrepareEyes(r,layer,dt,visible&&!far);
   layer.view.Animate(dt,art.blink&&!far&&(layer.performance==null||r.P.art.role.performance.Get("blink",1)>.01f),art.ambient&&!far,id,elapsed,heading,yaw);
   if(layer.performance!=null){
    layer.performance.Face=layer.view.Face;
    layer.performance.Mix=layer.view.FaceMix;
   }
   if(r.Preview&&ActionBus.Preview&&elapsed>=0&&state.id>0&&layer.previewRun!=state.run){
    layer.previewRun=state.run;
    Logger.LogInfo($"Emote preview apply role={r.P.id} run={state.run} requested={state.id} matched={id} playing={layer.view.ActionId} mode={facingMode.Value} body={yaw:F1} heading={heading:F1}");
   }
   // Only the matched rig that actually started a body clip stows its preview prop.
   layer.previewDance=RenderOffset.PreviewDance(r.Preview,id,layer.view.ActionId,
     elapsed,move?.data.bone.Length??0,layer.previewDance);
   var actor=layer.actor;
   bool plant=terrainFeet.Value&&!far&&visible&&!r.Preview&&actor&&Alive(actor)&&actor.MovementContext!=null;
   if(plant){
    if(actor.MovementContext.IsGrounded){layer.lastSupport=Time.time;layer.supportY=actor.Position.y;}
    else plant=Time.time-layer.lastSupport<.055f&&Mathf.Abs(actor.Position.y-layer.supportY)<.025f;
   }else layer.lastSupport=-1;
   layer.view.PlantFeet(dt,terrainMask,plant?actor.Transform.Original:null,plant,plant&&actor.IsSprintEnabled);
   layer.view.Physics(dt,art.cloth,art.tissue,visible&&!far);
  }
  if(motion.TryGetValue(r,out var action)){
   var quality=SelectedContacts;
   if(layer!=null&&layer.detail.Tier==CharacterDetail.Level.Medium&&quality>MotionContacts.Quality.Medium)
    quality=MotionContacts.Quality.Medium;
   action.CollisionQuality=quality;
   action.BodyGain=inertiaStrength.Value;action.HairDrag=hairAir.Value;
   bool sleep=!visible||far;
   bool wake=layer!=null&&layer.sleeping&&!sleep;
   if(layer!=null)layer.sleeping=sleep;
   if(sleep||(!wake&&springDt<=0)){
    action.ReducedPose(sleep,visible&&dt>0);
    if(!sleep)layer?.performance?.Step(dt,layer.view.ActionId,layer.performanceTime);
    return;
   }
   action.Step(wake ? .15f : springDt,art.hair,art.cloth,art.ornaments,art.blink,art.ambient);
  }
  if(visible&&!far&&layer?.performance!=null)layer.performance.Step(dt,layer.view.ActionId,layer.performanceTime);
 }
}
}
