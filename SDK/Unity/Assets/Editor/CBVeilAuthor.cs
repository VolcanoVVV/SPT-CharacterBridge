using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using CharacterBridge;

[Serializable] public sealed class VeilSetup {
 [Serializable] public class Slot { public string name; public int kind; }
 public int version=2;
 public bool enabled;
 public Slot[] slots;
 // Persist by name. Resolve to the actual submesh order only when building.
 public Vector4 channels=new Vector4(.75f,.65f,.25f,.45f);
 public Vector4 options=new Vector4(.35f,.8f,0,0);
 public Vector4 hair=new Vector4(.6f,.7f,.15f,1);
 public static string PathFor(string id)=>"Assets/Recipes/"+id+"/Veil.json";
 public static VeilSetup Read(string id){
  string path=PathFor(id);
  if(!File.Exists(path))return null;
  var data=JsonUtility.FromJson<VeilSetup>(File.ReadAllText(path));
  if(data==null||data.version!=2||data.slots==null)throw new InvalidDataException("请检查透眉配方版本和材质列表 "+path);
  return data;
 }
 public static int Guess(string name){
  var n=Regex.Replace(name.ToLowerInvariant(),@"^m\d+[_ -]","").Replace("_","").Replace(" ","");
  if(n.Contains("+"))return 0; // PMX overlay layer, confirm manually.
  if(Regex.IsMatch(n,"眉|eyebrow|^brow|^mei[0-9]*$"))return 1;
  if(Regex.IsMatch(n,"まつ毛|睫|眼线|眼線|eyeliner|lash|^(jie|zhou)[0-9]*$"))return 2;
  if(Regex.IsMatch(n,"白目|眼白|sclera|eyewhite|^(eye[0-9]*-?)?bai[0-9]*$"))return 3;
  if(Regex.IsMatch(n,"瞳光|眼高光|目ハイライト|eyehighlight|eyeglint|catchlight"))return 5;
  if(Regex.IsMatch(n,"虹膜|瞳|iris|pupil|^(mi)?eye[0-9]*$"))return 4;
  if(Regex.IsMatch(n,"刘海|瀏海|前发|前髮|前髪|bangs|fringe|fronthair|hairfront"))return 6;
  return 0;
 }
 public static VeilSetup Suggest(string[] names)=>new VeilSetup{slots=names.Select(n=>new Slot{name=n,kind=Guess(n)}).ToArray()};
 public int[] Resolve(string[] names){
  if(slots==null||slots.Any(s=>s==null||string.IsNullOrWhiteSpace(s.name)||s.kind<0||s.kind>6)
     ||slots.Select(s=>s.name).Distinct().Count()!=slots.Length||names.Distinct().Count()!=names.Length)
   throw new InvalidDataException("材质名重复、缺失或透眉分区无效");
  var lookup=slots.ToDictionary(s=>s.name,s=>s.kind);
  foreach(var entry in slots)if(entry.kind!=0&&!names.Contains(entry.name))throw new InvalidDataException("透眉材质已失效，请重新指定 "+entry.name);
  var kinds=names.Select(n=>lookup.TryGetValue(n,out int k)?k:0).ToArray();
  if(!kinds.Contains(6)||!kinds.Any(i=>i>0&&i<6))throw new InvalidDataException("请至少指定一组前发和一组眉眼材质");
  if(kinds.Count(i=>i==6)>32)throw new InvalidDataException("前发材质最多 32 组");
  foreach(var c in Controls(kinds))if(!(c.value>=0&&c.value<=1))throw new InvalidDataException(c.name+" 超出范围");
  return kinds;
 }
 public RoleControl[] Controls(int[] kinds,bool showAll=false){
  var targets=Enumerable.Range(0,kinds.Length).Where(i=>kinds[i]==6).ToArray();
  RoleControl Slider(string id,string title,string hint,string field,int index,Vector4 values)=>new RoleControl{
   id="veil"+id,group="刘海透眉",name=title,description=hint,min=0,max=1,percent=true,value=values[index],
   target="vector",slot=targets.FirstOrDefault(),also=targets.Skip(1).ToArray(),property="_CBFeature"+field,channel="xyzw"[index].ToString()
  };
  return new[]{
   Slider("Strength","角色透眉强度","与通用刘海透眼强度相乘，零时刘海完全遮住眉眼","Hair",3,hair),
   Slider("Brow","眉毛透出","控制眉毛的透出比例","Channels",0,channels),
   Slider("Lash","睫毛透出","控制睫毛和眼线的透出比例","Channels",1,channels),
   Slider("White","眼白透出","降低可避免刘海下出现白块","Channels",2,channels),
   Slider("Iris","虹膜透出","控制瞳孔与虹膜的透出比例","Channels",3,channels),
   Slider("Glint","眼部高光透出","作用于独立高光和虹膜纹理中的亮白区域","Options",0,options),
   Slider("Angle","侧脸衰减","增大时侧脸透出更弱，远侧眼仍受遮挡保护","Options",1,options),
   Slider("Density","发束厚度","叠层与斜视发丝进一步减弱透出","Hair",0,hair),
   Slider("Retention","发色保留","减少眉眼对发色的覆盖","Hair",1,hair),
   Slider("Feather","边缘柔化","向眉眼轮廓内侧柔化一个像素","Hair",2,hair)
  }.Where(c=>showAll||c.id switch {
   "veilBrow"=>kinds.Contains(1),"veilLash"=>kinds.Contains(2),"veilWhite"=>kinds.Contains(3),
   "veilIris"=>kinds.Contains(4),"veilGlint"=>kinds.Contains(4)||kinds.Contains(5),_=>true
  }).ToArray();
 }
 public static bool Unsupported(Material m)=>
    (m.HasProperty("_CBMmd")&&m.GetVector("_CBMmd").x>=3)||
    (m.HasProperty("_RainMaterial")&&m.GetFloat("_RainMaterial")==6)||
    (m.HasProperty("_CBVeilUV")&&m.GetVector("_CBVeilUV").z>0);
 public void Apply(string[] names,Material[] mats,bool save){
  if(!enabled)return;
  var kinds=Resolve(names);
  if(mats.Length!=names.Length)throw new InvalidDataException("材质数量与配方不符");
  for(int j=0;j<mats.Length;j++){
   var m=mats[j];
   if(!m||!m.HasProperty("_CBFeatureRole")||!m.HasProperty("_CBFeatureHair"))throw new InvalidDataException("请重新构建新版独立渲染器 "+names[j]);
   if(kinds[j]!=0&&Unsupported(m))
    throw new InvalidDataException("透眉需要不透明或裁切材质，请拆分玻璃、薄纱或半透明区域 "+names[j]);
  }
  for(int j=0;j<mats.Length;j++){
   var m=mats[j];
   m.SetFloat("_CBFeatureRole",kinds[j]);
   if(kinds[j]==6){
    m.SetVector("_CBEyeWindow",Vector4.zero);
    m.SetVector("_CBFeatureChannels",channels);
    m.SetVector("_CBFeatureOptions",options);
    m.SetVector("_CBFeatureHair",hair);
   }
   if(save)EditorUtility.SetDirty(m);
  }
 }
 public string Settings(string id,string source,string folder,string[] names){
  if(!enabled)return source;
  var raw=File.Exists(source)?File.ReadAllText(source):"{\"version\":1,\"label\":\""+id+"\"}";
  var old=RoleSettings.Parse(raw);
  var sliders=Controls(Resolve(names));
  string fields=string.Join(",",sliders.Select(c=>JsonUtility.ToJson(c)));
  // Keep the author's other fields (including optional extension data) verbatim.
  var match=Regex.Match(raw,"\"controls\"\\s*:\\s*\\[");
  if(match.Success)raw=raw.Insert(match.Index+match.Length,fields+(old.controls.Length>0?",":""));
  else if(Regex.IsMatch(raw,"\"controls\"\\s*:"))throw new InvalidDataException("角色 controls 应为数组");
  else raw=raw.Insert(raw.IndexOf('{')+1,"\"controls\":["+fields+"],");
  var parsed=RoleSettings.Parse(raw);
  if(parsed.controls.Length!=old.controls.Length+sliders.Length)throw new InvalidDataException("透眉配置合并失败");
  var path=folder+"/VeilSettings.json";
  File.WriteAllText(path,raw);
  AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
  return path;
 }
}

public sealed class CBVeilAuthor:EditorWindow {
 static readonly string[] Labels={"不参与","眉毛","睫毛或眼线","眼白","虹膜与瞳孔","独立高光","前发"};
 CharacterRecipe recipe;
 VeilSetup data;
 Vector2 scroll;
 Texture2D image;
 float angle;
 string[] Names=>recipe.surfaces.Select(x=>x.slot).ToArray();
 [MenuItem("CharacterBridge/刘海透眉 2.0")]
 static void Open(){
  var w=GetWindow<CBVeilAuthor>("刘海透眉 2.0");
  w.minSize=new Vector2(440,490);
  if(Selection.activeObject is CharacterRecipe r)w.Load(r);
 }
 void OnDisable(){ClearView();}
 void ClearView(){if(image)DestroyImmediate(image);image=null;}
 VeilSetup Suggest(){
  var data=VeilSetup.Suggest(Names);
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+recipe.rig.id+"/Avatar.prefab");
  var skin=prefab?prefab.GetComponentInChildren<SkinnedMeshRenderer>(true):null;
  if(skin){
   var mats=skin.sharedMaterials;
   if(mats.Length==data.slots.Length)
    for(int i=0;i<mats.Length;i++)if(mats[i]&&VeilSetup.Unsupported(mats[i]))data.slots[i].kind=0;
  }
  return data;
 }
 void Load(CharacterRecipe r){
  ClearView();recipe=r;data=null;
  if(!r||r.rig==null||r.surfaces==null)return;
  var saved=VeilSetup.Read(r.rig.id);
  data=saved??Suggest();
  if(saved!=null){
   foreach(var entry in saved.slots)if(entry.kind!=0&&!Names.Contains(entry.name))
    Debug.LogWarning("已失去透眉材质 "+entry.name+"，请重新核对");
   data.slots=Names.Select(n=>saved.slots.FirstOrDefault(x=>x.name==n)??new VeilSetup.Slot{name=n}).ToArray();
  }
 }
 void OnGUI(){
  var selected=(CharacterRecipe)EditorGUILayout.ObjectField("角色配方",recipe,typeof(CharacterRecipe),false);
  if(selected!=recipe||(selected&&data==null&&selected.rig!=null&&selected.surfaces!=null))Load(selected);
  if(!recipe||data==null){EditorGUILayout.HelpBox("选择 Recipes 下的 Recipe.asset。先构建独立渲染器，再预览透眉。",MessageType.Info);return;}
  data.enabled=EditorGUILayout.Toggle("启用精确透眉",data.enabled);
  EditorGUILayout.HelpBox("建议分区仅供核对。只标记独立前发，混合脸部或后发的材质请先拆分。保存后重新构建角色包才会更新 F12。",MessageType.Info);
  using(new EditorGUILayout.HorizontalScope()){
   if(GUILayout.Button("重新识别"))data.slots=Suggest().slots;
   if(GUILayout.Button("恢复参数")){var defaults=new VeilSetup();data.options=defaults.options;data.hair=defaults.hair;data.channels=defaults.channels;}
   if(GUILayout.Button("重新读取"))Load(recipe);
   if(GUILayout.Button("保存配方")){
    if(data.enabled)data.Resolve(Names);
    var path=VeilSetup.PathFor(recipe.rig.id);
    File.WriteAllText(path,JsonUtility.ToJson(data,true));AssetDatabase.ImportAsset(path);
    ShowNotification(new GUIContent("已保存，请重新构建角色包"));
   }
  }
  angle=EditorGUILayout.Slider("预览角度",angle,-90,90);
  if(GUILayout.Button("刷新近景预览")){
   ClearView();image=ToonPreview.Render(recipe,angle,7,0,veil:data);
  }
  scroll=EditorGUILayout.BeginScrollView(scroll);
  if(image){
   float width=Mathf.Max(200,position.width-30);
   var rect=GUILayoutUtility.GetRect(width,width*image.height/image.width);
   GUI.DrawTexture(rect,image,ScaleMode.ScaleToFit);
  }
  foreach(var c in data.Controls(data.slots.Select(s=>s.kind).ToArray(),true)){
   float value=EditorGUILayout.Slider(new GUIContent(c.name,c.description),c.value,0,1);
   var i="xyzw".IndexOf(c.channel[0]);
   if(c.property=="_CBFeatureHair")data.hair[i]=value;
   else if(c.property=="_CBFeatureChannels")data.channels[i]=value;
   else data.options[i]=value;
  }
  foreach(var s in data.slots)s.kind=EditorGUILayout.Popup(s.name,s.kind,Labels);
  EditorGUILayout.EndScrollView();
 }
}
