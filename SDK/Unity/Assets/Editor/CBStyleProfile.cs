using System;
using UnityEngine;
using UnityEditor;

public sealed class CBStyleProfile : ScriptableObject {
 public enum Part { [UnityEngine.InspectorName("自动")] Auto, [UnityEngine.InspectorName("布料")] Cloth, [UnityEngine.InspectorName("脸部")] Face, [UnityEngine.InspectorName("头发")] Hair, [UnityEngine.InspectorName("眼睛")] Eye, [UnityEngine.InspectorName("皮肤")] Skin, [UnityEngine.InspectorName("金属")] Metal }
 public enum Layout { [UnityEngine.InspectorName("无")] None, [UnityEngine.InspectorName("ORM")] ORM, [UnityEngine.InspectorName("RMA")] RMA, [UnityEngine.InspectorName("遮罩")] Mask, [UnityEngine.InspectorName("卡通RGB")] ToonRGB, [UnityEngine.InspectorName("环境遮蔽")] AO, [InspectorName("脸部距离场")] FaceSDF, [InspectorName("发束遮罩")] HairP, [InspectorName("卡通分区图集")] ToonAtlas, [InspectorName("脸部距离场反向 U")] FaceSDFReverse, [InspectorName("双侧脸影 RG")] FacePair }
 [Serializable] public sealed class Slot {
  public string name;
  public Part part;
  public CBArtInk.Zone inkZone;
  public bool inkOverride;
  public Vector4 inkTint;
  public bool separateSclera;
  public bool invertFaceField;
  public Layout layout;
  public CBEndfield.Region endfieldRegion;
  public Texture2D color,shade,normal,ink,packed,emission,ramp;
  [Range(-1,1)] public float lineOffset;
  public Texture2D lineMap;
  public bool positiveY;
  [Range(0,2)] public float normalScale=1;
  public Vector4 efChartST=new Vector4(1,1,0,0);
  public EF25Studio.Finish efFinish;
  public Texture2D efChart,efCast;
  public bool efProjected,efBangs,efSkip;
  public bool ef50Split,ef50Sdf;
  public Texture2D ef50Mask,ef50Highlight;
  public EF50Studio.Layer ef50Layer;
  public bool waveDetail,waveBangs,waveExclude;
  public Texture2D waveControl,waveShadow;
  public string note;
 }
 [Serializable] public sealed class Look {
  public string name;
  public Vector4 light,finish,chroma;
  public Color shadow;
  public float edge;
  public bool artInk;
  public CBGameShader.Generation generation;
  public bool faceShadow2,nte3;
  public float faceContrast=.205f,faceSoftness=.027f;
  public enum Technique { [UnityEngine.InspectorName("标准")] Standard, [InspectorName("原神")] Genshin, [InspectorName("异环")] NTE }
  [InspectorName("着色模型")] public Technique technique;
  public bool ef25,ef26,ef27,ef28,ef30,ef31,ef40,ef41,ef42,ef43;
  public bool efLegacyRain;
  public bool ef50;
  public Vector4 ef50Mix=Vector4.one;
  public CBRenderModules.Rain rainModule;
  public CBRenderModules.Light lightModule;
  public Vector4 ef43Hair=new Vector4(.84f,.82f,.77f,.58f);
  public Vector4 ef42Mix=Vector4.one;
  public Vector4 ef41Mix=Vector4.one;
  public Vector4 ef40Mix=Vector4.one;
  public Vector4 ef31Detail=Vector4.one;
  public Vector4 ef30Light=Vector4.one,ef30Material=Vector4.one;
  public Vector4 ef28Skin=Vector4.one;
  public Vector4 ef27Response=Vector4.one;
  public Vector4 ef26Light=Vector4.one;
  public Vector4 efTune=new Vector4(1,.87f,.84f,.82f),efLook=new Vector4(.82f,.56f,.9f,.86f),efAnchor;
  public float efNose=-.735f;
  public Vector3 efLutTuning=new Vector3(1.035f,.012f,1.025f);
  public Texture2D efSilk,efColor;
  public bool wave25;
  public Texture2D waveRamp,waveLut;
  public Color[] waveDay,waveNight;
  public Vector3 waveLutTune=new Vector3(1.04f,.035f,1.035f);
  public Vector4 waveMix25=new Vector4(.31f,.42f,.46f,.55f);
  public Vector4 waveArt25=new Vector4(.39f,.32f,0,1);
  public bool waveFace;
  public bool endfield,efControls;
  public Vector4 efGrade=new Vector4(1,-.15f,.31f,1.04f);
  public Vector4 efLight=new Vector4(.91f,.18f,1,.87f);
  public Vector4 efSkin=new Vector4(.8f,1,.86f,0);
  public Vector4 efHair=new Vector4(.10f,.08f,1.07f,1);
  public Vector4 efLocks=new Vector4(.84f,0,.56f,.91f);
  public Vector4 efEye=new Vector4(.16f,1.07f,1,.7f);
  public Vector4 efPbr=new Vector4(.84f,1.13f,1,1);
  public Vector4 waveTone=new Vector4(0,1,.96f,.8f);
  public Vector4 waveAnchor;
  public Vector4 waveKey=new Vector4(0,84,21,0);
  public Vector4 waveLobes=new Vector4(1,1,.6f,.85f);
  public float waveSoftness=.079f,waveNose=-.735f;
  [InspectorName("场景光照联动")] public bool sceneLight=true;
  public Look(string name,Vector4 light,Vector4 finish,Vector4 chroma,Color shadow,float edge){
   this.name=name;this.light=light;this.finish=finish;this.chroma=chroma;this.shadow=shadow;this.edge=edge;
  }
  public Look Copy(){
   var v=(Look)MemberwiseClone();
   if(waveDay!=null)v.waveDay=(Color[])waveDay.Clone();
   if(waveNight!=null)v.waveNight=(Color[])waveNight.Clone();
   return v;
  }
 }
 public bool enabledForBuild;
 public string role;
 public Look style;
 public Slot[] slots;
 public DefaultAsset folder;
 // Art-direction references, not original game shaders or proprietary channel layouts.
 public static readonly Look[] Presets={
  new Look("经典卡通/原神",new Vector4(.058f,-.085f,.09f,.35f),new Vector4(.26f,34,.058f,.79f),new Vector4(1.045f,1.014f,1.023f,.86f),new Color(.77f,.752f,.875f,.18f),.56f){technique=Look.Technique.Genshin,sceneLight=true,artInk=true},
  new Look("经典卡通/崩坏3",new Vector4(.045f,.06f,.06f,.20f),new Vector4(.25f,37,.08f,.45f),new Vector4(1.13f,1.08f,1.03f,1),new Color(.71f,.70f,.84f,.50f),1.22f),
  new Look("精细卡通/崩坏：星穹铁道",new Vector4(.135f,.025f,.22f,.38f),new Vector4(.19f,42,.088f,.66f),new Vector4(1.04f,1.035f,1.02f,1),new Color(.76f,.72f,.87f,.64f),.82f),
  new Look("风格化卡通/绝区零",new Vector4(.036f,.10f,.08f,.14f),new Vector4(.36f,24,.125f,.35f),new Vector4(1.16f,1.16f,1.025f,1.1f),new Color(.66f,.64f,.75f,.52f),1.42f),
  new Look("混合光照/鸣潮",new Vector4(.24f,.03f,.58f,.28f),new Vector4(.31f,54,.107f,.86f),new Vector4(.91f,1.07f,1.01f,.96f),new Color(.70f,.72f,.84f,.41f),.50f){waveFace=true,artInk=true,sceneLight=true,waveTone=new Vector4(.92f,1,.96f,.8f)},
  new Look("混合光照/明日方舟：终末地",new Vector4(.15f,.04f,.48f,.35f),new Vector4(.27f,39,.07f,.50f),new Vector4(.87f,1.10f,1,.86f),new Color(.72f,.76f,.78f,.42f),.78f){sceneLight=true,endfield=true},
  new Look("混合光照/异环",new Vector4(.135f,-.045f,.38f,.46f),new Vector4(.255f,51,.105f,.48f),new Vector4(.978f,1.012f,1.025f,.96f),new Color(.77f,.793f,.924f,.35f),.55f){technique=Look.Technique.NTE,sceneLight=true,artInk=true},
 };
}
