using System;
using System.IO;
using UnityEngine;
using Look=CBStyleProfile.Look;

// Zero is deliberate: Unity deserialises older plans without this field.
// One provider is selected before code generation and mesh authoring.
public static class CBRenderModules {
 public enum Rain {
  [InspectorName("沿用原配方")] Recipe=0,
  [InspectorName("关闭雨水与浸湿")] Off=1,
  [InspectorName("通用 · 经典水膜")] Classic=2,
  [InspectorName("终末地 4.3 · 附着 v1")] EndfieldV1=3,
  [InspectorName("终末地 4.3 · 动态水滴 v2")] EndfieldV2=4,
  [InspectorName("共享 · 动态水滴 v2")] SharedV2=5,
  [InspectorName("独立表面雨滴 · 角色实例")] Actor=6
 }
 public enum Light {
  [InspectorName("专用风格 + 塔科夫 v2")] StyleV2=0,
  [InspectorName("仅塔科夫响应 v2")] SharedV2=1,
  [InspectorName("鸣潮 · 历史光照与描线 v1")] WaveV1=2
 }
 internal readonly struct Selection {
  public readonly string game,light;
  public readonly Rain rain;
  public bool Actor=>rain==Rain.Actor;
  readonly bool actorShared;
  public bool Dynamic=>rain==Rain.EndfieldV2||rain==Rain.SharedV2||Actor;
  public bool Anchors=>rain==Rain.EndfieldV1||Dynamic;
  public Selection(Look v){
   game=CBGameShader.Key(v)??"Classic";
   if(game=="Endfield")EF25Studio.Require43(v);
   if(v?.ef50==true&&game!="Endfield")throw new InvalidDataException("5.0 仅适用于二代终末地");
   if(game!="Endfield"&&game!="Classic"&&(v.ef25||v.ef43))
    throw new InvalidDataException("非终末地配方含有终末地着色开关");
   bool native=EF25Studio.Active(v)&&v.ef43;
   rain=v?.rainModule??Rain.Recipe;
   actorShared=rain==Rain.Actor&&!native;
   if(rain==Rain.Recipe)rain=native&&!v.efLegacyRain?Rain.EndfieldV1:Rain.Classic;
   if(!Enum.IsDefined(typeof(Rain),rain)||v!=null&&!Enum.IsDefined(typeof(Light),v.lightModule))
    throw new InvalidDataException("不支持的光照或雨水版本，请检查配方或升级 SDK。");
   if((rain==Rain.EndfieldV1||rain==Rain.EndfieldV2)&&!native)throw new InvalidDataException("终末地专用雨水需要二代终末地 4.3。");
   if(game=="Classic"&&v!=null&&(v.rainModule!=Rain.Recipe||v.lightModule!=Light.StyleV2))
    throw new InvalidDataException("显式选择效果版本需要二代着色器。");
   if(v!=null&&v.lightModule==Light.WaveV1&&game!="WutheringWaves")
    throw new InvalidDataException("历史光照与描线只适用于二代鸣潮。");
   light=v==null||!v.sceneLight?"Off":v.lightModule.ToString();
  }
  public string Defines(){
   string result=light=="SharedV2"?"#define CB_SHARED_LIGHT_ONLY 1\n":"";
   if(light=="WaveV1")result+="#define CB_HOST_WAVE_V1 1\n";
   if(Anchors)result+="#define CB_MATERIAL_RAIN 1\n";
   if(Actor)result+="#define CB_ACTOR_RAIN 1\n";
   if(rain==Rain.SharedV2||actorShared)result+="#define CB_RAIN_SHARED 1\n";
   if(Dynamic)result+="#define CB_RAIN_V2 1\n";
   if(rain==Rain.Off)result+="#define CB_RAIN_OFF 1\n";
   return result;
  }
  public string Tags()=>" \"CBRainModule\"=\""+rain+"\" \"CBLightModule\"=\""+light+"\" ";
 }
 internal static Selection Resolve(Look v)=>new Selection(v);
 [Serializable] sealed class Receipt {
  public int schema=1;
  public string game,light,rain,shader;
  public bool anchors,wave25;
  public Vector4 tone,finish;
 }
 public static string ReceiptJson(Look v){
  var p=Resolve(v);
  return JsonUtility.ToJson(new Receipt{game=p.game,shader=p.game=="Endfield"?(v.ef50?"5.0":"4.3"):p.game,light=p.light,rain=p.rain.ToString(),anchors=p.Anchors,
   wave25=p.game=="WutheringWaves"&&v.wave25,tone=v?.waveTone??Vector4.zero,finish=v?.finish??Vector4.zero},true);
 }

 // Reusable art direction. No UVs, head dimensions, control maps, mesh references or role IDs.
 public static void Wave25(Look v){
  if(CBGameShader.Key(v)!="WutheringWaves")throw new InvalidDataException("该配色需要二代鸣潮。");
  v.wave25=v.waveFace=v.artInk=true;
  v.light=new Vector4(.24f,.03f,.58f,.28f);
  v.finish=new Vector4(.23f,54,.074f,.79f);
  v.chroma=new Vector4(.914f,1.024f,.976f,.96f);
  v.shadow=new Color(.86f,.79f,.825f,.36f);
  v.edge=.5f;
  v.waveTone=new Vector4(.69f,.60f,.987f,.61f);
  v.waveMix25=new Vector4(.36f,.33f,.42f,.53f);
  v.waveArt25=new Vector4(.36f,.32f,0,1);
  v.waveLutTune=new Vector3(1.024f,.018f,1.012f);
  v.waveSoftness=.098f;
  v.waveLobes=new Vector4(.59f,.82f,.77f,.58f);
  v.waveDay=new[]{new Color(1,.87f,.83f),new Color(1,.89f,.84f),new Color(.955f,.845f,.89f),
                  new Color(.79f,.86f,.985f),new Color(.75f,.79f,.92f)};
  v.waveNight=new[]{new Color(.92f,.85f,.94f),new Color(.91f,.86f,.98f),new Color(.76f,.80f,1),
                    new Color(.77f,.83f,1),new Color(.71f,.78f,1)};
 }
}
