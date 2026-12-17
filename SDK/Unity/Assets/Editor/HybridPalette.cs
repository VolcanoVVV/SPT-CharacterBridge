using System;
using System.IO;
using UnityEngine;
using UnityEditor;

// Each atlas value selects one row of user settings. Only a tiny native texture
// travels with the material. No editor ScriptableObject is needed by the player.
[CreateAssetMenu(menuName="CharacterBridge/混合材质分区表")]
public sealed class HybridPalette:ScriptableObject {
 [Serializable] public class Finish {
  public string name;
  [Range(0,1)] public float roughness,metal,coat,pearl,mix;
  [Range(-.85f,.85f)] public float anisotropy;
  [Range(0,1)] public float grain,wear;
  public RainSurface.Profile rain;
  [Range(0,2)] public float beads,flow,film;
  public Finish(string title,float r,float m,float c,float p,float w,float a,float g,float edge,
                RainSurface.Profile material,float density,float streak,float wet){
   name=title;roughness=r;metal=m;coat=c;pearl=p;mix=w;anisotropy=a;grain=g;wear=edge;
   rain=material;beads=density;flow=streak;film=wet;
  }
 }
 public Texture2D atlas,orm,detail;
 [Range(1,200)] public float tiling=56;
 [Range(0,1)] public float detailStrength=.25f;
 [HideInInspector] public Texture2D table;
 public Finish[] regions=Defaults();
 static Finish[] Defaults(){
  const RainSurface.Profile fabric=RainSurface.Profile.Fabric,skin=RainSurface.Profile.Skin,
   metal=RainSurface.Profile.Metal,plastic=RainSurface.Profile.Plastic,leather=RainSurface.Profile.Leather;
  return new[]{
   new Finish("00 细布",.78f,0,0,0,.36f,.22f,.35f,0,fabric,.86f,.68f,1),
   new Finish("01 防水外套",.52f,0,.18f,0,.56f,.32f,.29f,.04f,fabric,1.25f,1.5f,1),
   new Finish("02 哑光皮革",.49f,0,.17f,0,.65f,.19f,.36f,.14f,leather,.79f,.85f,1),
   new Finish("03 光面皮革",.34f,0,.37f,0,.76f,.15f,.14f,.15f,leather,.91f,1.15f,1),
   new Finish("04 橡胶",.53f,0,.06f,0,.64f,0,.22f,.08f,leather,.78f,.8f,.92f),
   new Finish("05 金属",.31f,.89f,.09f,0,.81f,.12f,.08f,.62f,metal,1,1,1),
   new Finish("06 拉丝金属",.33f,.94f,.13f,0,.86f,.68f,.34f,.49f,metal,.96f,1,1),
   new Finish("07 镀铬",.15f,1,.12f,0,.95f,0,.05f,.11f,metal,.96f,1,1),
   new Finish("08 塑料",.39f,0,.29f,0,.68f,0,.11f,.18f,plastic,.85f,.86f,1),
   new Finish("09 碳纤维",.41f,.22f,.35f,0,.82f,.62f,.56f,.1f,plastic,.87f,.98f,1),
   new Finish("10 皮肤",.63f,0,.028f,0,.18f,0,.025f,0,skin,.47f,.63f,.78f),
   new Finish("11 丝质织物",.49f,0,.09f,0,.36f,-.48f,.16f,0,skin,.48f,1.65f,.96f),
   new Finish("12 釉面",.25f,0,.69f,0,.84f,0,.02f,.02f,plastic,1.1f,1,1),
   new Finish("13 清漆",.32f,.08f,.83f,0,.78f,.05f,.16f,.05f,leather,.9f,1.1f,1),
   new Finish("14 夜光饰片",.4f,.1f,.12f,0,.65f,0,.03f,0,plastic,.71f,.8f,.8f),
   new Finish("15 幻彩覆膜",.29f,.18f,.48f,.84f,.9f,.22f,.08f,.03f,plastic,.89f,.9f,.9f)
  };
 }
 public void Bake(){
  if(regions==null||regions.Length!=16)throw new InvalidDataException("需要 16 个材质分区编号");
  if(!AssetDatabase.Contains(this))throw new InvalidOperationException("请先将分区表保存为资源");
  if(!table||AssetDatabase.GetAssetPath(table)!=AssetDatabase.GetAssetPath(this)){
   table=new Texture2D(16,3,TextureFormat.RGBAHalf,false,true){
    name="Hybrid response",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
   AssetDatabase.AddObjectToAsset(table,this);
  }
  if(atlas!=null&&atlas.isDataSRGB)throw new InvalidDataException("请关闭分区图的 sRGB");
  for(int id=0;id<16;id++){
   var f=regions[id];
   table.SetPixel(id,0,new Color(f.roughness,f.metal,f.coat,f.pearl));
   table.SetPixel(id,1,new Color(f.mix,f.anisotropy,f.grain,f.wear));
   table.SetPixel(id,2,new Color((int)f.rain,f.beads,f.flow,f.film));
  }
  table.Apply(false,false);
  EditorUtility.SetDirty(table);EditorUtility.SetDirty(this);
  AssetDatabase.SaveAssetIfDirty(this);
 }
 public void Apply(Material m,float mix,int id,float streaks){
  if(!m.HasProperty("_SurfaceMix"))throw new InvalidDataException("请同时更新 Toon 和 Portrait 着色器");
  if(!table||regions.Length!=16)throw new InvalidDataException("请先烘焙材质响应表");
  if(id<0&&!atlas)throw new InvalidDataException("缺少材质编号分区图");
  if(atlas&&(atlas.isDataSRGB||atlas.filterMode!=FilterMode.Point||atlas.mipmapCount!=1))
   throw new InvalidDataException("分区图需关闭 sRGB 和多级渐远纹理，使用点采样");
  if((orm&&orm.isDataSRGB)||(detail&&detail.isDataSRGB))throw new InvalidDataException("ORM 和 RG 细节贴图需要关闭 sRGB");
  m.SetTexture("_SurfaceAtlas",atlas);
  m.SetTexture("_SurfaceTable",table);
  m.SetTexture("_SurfaceORM",orm);
  m.SetTexture("_SurfaceDetail",detail);
  m.SetVector("_SurfaceOptions",new Vector4(id,orm?1:0,detail?detailStrength:0,tiling));
  m.SetFloat("_SurfaceMix",mix);
  m.SetFloat("_RunoffLength",streaks);
 }
}

[CustomEditor(typeof(HybridPalette))]
public sealed class HybridPaletteInspector:Editor {
 public override void OnInspectorGUI(){
  EditorGUILayout.HelpBox("分区图 RGBA = ID × 17、环境可见度、曲率、天空可见度。修改响应后点击烘焙。透明玻璃单独分槽。",MessageType.Info);
  CBLabels.DrawAll(serializedObject);
  var p=(HybridPalette)target;
  if(GUILayout.Button("烘焙材质响应表"))p.Bake();
  if(p.table&&p.atlas&&GUILayout.Button("在当前角色上试穿（临时配方）"))ToonPreview.TryHybrid(p);
 }
}
