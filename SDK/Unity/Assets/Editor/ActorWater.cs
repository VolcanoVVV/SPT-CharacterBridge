using System;
using System.IO;
using UnityEngine;

// Baked into Actor materials only. Keep the seven legacy _RainMaterial values
// intact: the host also uses that field for transparency and draw routing.
public static class ActorWater {
 public const string Properties=@"
  [HideInInspector] _CBRainTraits (""Absorption, beads, mobility, clarity"",Vector)=(0,0,0,0)
  [HideInInspector] _CBRainOptics (""Mode, refraction, glint, wet marks"",Vector)=(0,0,0,0)
  [HideInInspector] _CBRainSpawn (""Contacts per m2, radius, running fraction, speed"",Vector)=(0,0,0,0)
";
 public enum Finish {
  [InspectorName("自动 / 保留分区")] Auto=0,
  [InspectorName("关闭此槽")] Off=1,
  [InspectorName("脸 / 偶发单滴")] Face=2,
  [InspectorName("裸肤")] Skin=3,
  [InspectorName("头发")] Hair=4,
  [InspectorName("毛衣 / 针织")] Knit=5,
  [InspectorName("绒毛 / 羽绒")] Fur=6,
  [InspectorName("棉麻")] Cotton=7,
  [InspectorName("牛仔")] Denim=8,
  [InspectorName("帆布 / 织带")] Canvas=9,
  [InspectorName("天鹅绒")] Velvet=10,
  [InspectorName("翻毛皮")] Suede=11,
  [InspectorName("缎面 / 丝绸")] Satin=12,
  [InspectorName("丝袜 / 弹力布")] Hosiery=13,
  [InspectorName("尼龙 / 化纤")] Nylon=14,
  [InspectorName("防水涂层")] Shell=15,
  [InspectorName("皮革")] Leather=16,
  [InspectorName("漆皮")] Patent=17,
  [InspectorName("橡胶")] Rubber=18,
  [InspectorName("乳胶")] Latex=19,
  [InspectorName("硬塑料")] Plastic=20,
  [InspectorName("碳纤维")] Carbon=21,
  [InspectorName("金属")] Metal=22,
  [InspectorName("拉丝金属")] Brushed=23,
  [InspectorName("烤漆 / 陶瓷")] Enamel=24,
  [InspectorName("玻璃 / 透明树脂")] Glass=25,
  [InspectorName("镀膜镜片")] Visor=26,
  [InspectorName("木质")] Wood=27,
  [InspectorName("纸 / 吸水贴布")] Paper=28
 }
 // mode 0 is reserved for uninitialised / previous materials. Auto (4)
 // delegates the response to the existing per-pixel PBR and water maps.
 public readonly struct Response {
  public readonly Vector4 traits,optics,spawn;
  public Response(float absorption,float density,float mobility,float clarity,
                  float contacts,float size,float bend,float shine,float stain,int mode=1){
   traits=new Vector4(absorption,density,mobility,clarity);
   optics=new Vector4(mode,bend,shine,stain);
   spawn=new Vector4(contacts,size,Mathf.Clamp01(mobility*.46f),.42f+mobility);
  }
 }
 public static Response Preset(Finish f){
  // absorption, bead response, mobility, clarity | rate, radius | lens, light, marks
  switch(f){
   case Finish.Auto:   return new Response(0,0,.48f,0,        525,1,    1,1,1,4);
   case Finish.Off:    return new Response(0,0,0,0,             0,0,    0,0,0,3);
   case Finish.Face:   return new Response(0,.12f,1,1,          1,.81f,.39f,.90f,0,2);
   case Finish.Skin:   return new Response(0,.18f,.27f,1,     175,.87f,.52f,1.14f,0);
   case Finish.Hair:   return new Response(.05f,.59f,.28f,.85f,1330,1,.67f,1,1);
   case Finish.Knit:   return new Response(1,0,0,0,            0,0,    0,0,1.12f);
   case Finish.Fur:    return new Response(.91f,0,0,0,         0,0,    0,0,.69f);
   case Finish.Cotton: return new Response(.98f,0,0,0,         0,0,    0,0,1);
   case Finish.Denim:  return new Response(.93f,0,0,0,         0,0,    0,0,1.06f);
   case Finish.Canvas: return new Response(.81f,0,0,0,         0,0,    0,0,.94f);
   case Finish.Velvet: return new Response(.85f,0,0,0,         0,0,    0,0,.77f);
   case Finish.Suede:  return new Response(.77f,0,0,0,         0,0,    0,0,1);
   case Finish.Satin:  return new Response(.49f,.29f,.24f,.16f,96,.72f,.39f,.70f,.75f);
   case Finish.Hosiery:return new Response(.30f,.54f,.56f,.21f,240,.84f,.73f,.81f,.62f);
   case Finish.Nylon:  return new Response(.39f,.48f,.33f,.08f,205,.79f,.67f,.74f,.88f);
   case Finish.Shell:  return new Response(.09f,1,.81f,0,     485,1,    1,1,.51f);
   case Finish.Leather:return new Response(.21f,.75f,.44f,0,  355,.95f,.86f,.89f,.85f);
   case Finish.Patent: return new Response(.03f,1,.86f,0,     536,1.04f,1.19f,1.08f,.37f);
   case Finish.Rubber: return new Response(.13f,.78f,.39f,0,  385,.92f,.81f,.79f,.61f);
   case Finish.Latex:  return new Response(.04f,.92f,.83f,0,  436,.98f,1.08f,1,.44f);
   case Finish.Plastic:return new Response(.04f,.96f,.66f,0,  503,1,    1.09f,.95f,.38f);
   case Finish.Carbon: return new Response(.08f,.88f,.52f,0,  460,.91f,1.13f,1.04f,.49f);
   case Finish.Metal:  return new Response(0,1.12f,.94f,0,    655,1.06f,1.27f,1.16f,.26f);
   case Finish.Brushed:return new Response(.03f,.96f,.57f,0,  511,.90f,1.06f,.93f,.43f);
   case Finish.Enamel: return new Response(.02f,1,.88f,0,     584,1,    1.20f,1.04f,.29f);
   case Finish.Glass:  return new Response(0,.96f,.98f,.26f,  558,1,    1.34f,1.12f,.17f);
   case Finish.Visor:  return new Response(0,1.08f,.89f,.18f, 608,1.08f,1.56f,1.23f,.21f);
   case Finish.Wood:   return new Response(.69f,.16f,.12f,0,   57,.73f,.37f,.61f,.90f);
   case Finish.Paper:  return new Response(1,0,0,0,            0,0,    0,0,1.25f);
   default:throw new InvalidDataException("未知独立雨水材质 "+f);
  }
 }
 static Vector4 Get(Material m,string key)=>m.HasProperty(key)?m.GetVector(key):Vector4.zero;
 public static Finish Resolve(Material m,string slot,Finish requested){
  bool native=m.GetTag("CBEndfieldVersion",false)=="4.3";
  var layout=Get(m,"_EF25Layout");
  var part=Get(m,"_CBPart");
  float region=Get(m,"_EFRegion").x;
  if(native?(region==4||region==5||region==9||layout.y==10):Get(m,"_CBPaintMode").y>.5f)return Finish.Off;
  if(requested!=Finish.Auto)return requested;
  if(native?layout.x==1:part.x>.5f)return Finish.Face;
  var kind=Get(m,"_CBKind");
  if(kind.w>.5f||(m.HasProperty("_HMode")&&m.GetFloat("_HMode")>0))return Finish.Auto;
  if(native?layout.x==2:part.w>.5f)return Finish.Skin;
  // PMX transparency alone does not imply glass. For example, hair
  // tips and pile cards often use the same pass as a transparent lens.
  var name=(slot??"").ToLowerInvariant();
  bool Has(params string[] keys)=>Array.Exists(keys,k=>name.Contains(k));
  if(layout.x==8||layout.y==8||Has("fur","fleece","plush","绒毛","绒球","毛绒","玩偶"))return Finish.Fur;
  if(native?layout.x==3:part.y>.5f)return Finish.Hair;
  if(Has("knit","sweater","wool","毛衣","针织","羊毛"))return Finish.Knit;
  if(Has("visor","goggle","护目","镀膜"))return Finish.Visor;
  if(Has("suede","翻毛","麂皮"))return Finish.Suede;
  if(Has("denim","jeans","牛仔"))return Finish.Denim;
  if(Has("velvet","天鹅绒"))return Finish.Velvet;
  if(Has("canvas","webbing","帆布","织带"))return Finish.Canvas;
  if(Has("cotton","linen","棉布","亚麻"))return Finish.Cotton;
  if(Has("carbon","碳纤"))return Finish.Carbon;
  if(Has("patent","漆皮"))return Finish.Patent;
  if(Has("latex","乳胶"))return Finish.Latex;
  if(Has("nylon","尼龙"))return Finish.Nylon;
  if(Has("waterproof","防水","冲锋衣"))return Finish.Shell;
  if(Has("brushed","拉丝"))return Finish.Brushed;
  if(Has("ceramic","enamel","陶瓷","烤漆"))return Finish.Enamel;
  if(Has("wood","木质"))return Finish.Wood;
  if(Has("paper","纸张"))return Finish.Paper;
  if(layout.x==7||layout.y==3||part.z>.5f||Has("metal","steel","金属"))return Finish.Metal;
  if(layout.y==2||Has("leather","皮革"))return Finish.Leather;
  if(layout.y==4||Has("plastic","polymer","塑料"))return Finish.Plastic;
  if(layout.y==5||Has("hosiery","stocking","丝袜"))return Finish.Hosiery;
  if(layout.y==6||Has("silk","satin","丝绸"))return Finish.Satin;
  if(layout.y==7||Has("rubber","橡胶"))return Finish.Rubber;
  if(Has("glass","lens","玻璃","镜片"))return Finish.Glass;
  if(layout.y==1)return Finish.Cotton;
  int profile=(int)m.GetFloat("_RainMaterial");
  if(profile==1)return Finish.Cotton;
  if(profile==2)return Finish.Leather;
  if(profile==3)return Finish.Metal;
  if(profile==4)return Finish.Plastic;
  if(profile==5||kind.x>.5f)return Finish.Skin;
  if(profile==6)return Finish.Glass;
  if(kind.y>.5f)return Finish.Shell;
  if(kind.z>.5f)return Finish.Hosiery;
  return Finish.Auto;
 }
 public static void Apply(Material m,string slot,Finish requested,bool noBend=false){
  if(m.GetTag("CBRainModule",false)!="Actor")return;
  if(m.shader.FindPropertyIndex("_CBRainOptics")<0||m.shader.FindPropertyIndex("_CBRainSpawn")<0||m.shader.FindPropertyIndex("_CBRainTraits")<0)
   throw new InvalidDataException("请重新生成独立雨滴着色器 "+m.name);
  var p=Preset(Resolve(m,slot,requested));
  var optics=p.optics;
  if(noBend)optics.y=0;
  m.SetVector("_CBRainTraits",p.traits);
  m.SetVector("_CBRainOptics",optics);
  m.SetVector("_CBRainSpawn",p.spawn);
 }
}
