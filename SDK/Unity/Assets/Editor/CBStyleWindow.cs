using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed class CBStyleWindow:EditorWindow {
 CBWave25Preview wavePreview=new CBWave25Preview();
 [SerializeField] CharacterRecipe recipe;
 [SerializeField] GameObject model;
 [SerializeField] DefaultAsset folder;
 [SerializeField] CBStyleProfile draft;
 [SerializeField] Vector2 scroll;
 [SerializeField] int slot;
 [SerializeField] float angle=12;
 [SerializeField] int lamp;
 static readonly string[] Lamps={"菜单原光","暖光 · 左侧","暖光 · 右侧","冷光 · 右侧","预览摄影棚","日间室外","室内漫反射","夜间弱光"};
 [SerializeField] bool face=true,wet,advanced;
 [SerializeField] int rainLevel=100,rainView;
 [SerializeField] float rainSeconds=2;
 static readonly string[] RainViews={"跟随面部特写开关","衣物","肩部","发丝","腿部","鞋面"};
 static readonly int[] RainCrops={0,2,6,9,4,5};
 Texture2D preview;
 string message,caption;
 bool error;
 static readonly string[] Choices=CBStyleProfile.Presets.Select(s=>s.name).ToArray();
 static readonly string[] Parts={"自动判断","布料","脸部","头发","眼睛","皮肤","金属"};
 static readonly string[] Layouts={"不解码","ORM · 遮蔽 / 粗糙 / 金属","RMA · 粗糙 / 金属 / 遮蔽","Mask · 金属 R / 遮蔽 G / 光滑 A","Toon · 高光 / 遮蔽 / 光滑","AO · 遮蔽 R","脸部 SDF","终末地 · 发束 P","卡通分区图集","脸部 SDF · 反向 U","双侧脸影 RG"};
 [MenuItem("CharacterBridge/材质工作室")]
 static void ShowWindow(){
  var w=GetWindow<CBStyleWindow>("材质工作室");
  if(Selection.activeObject is CharacterRecipe r)w.SelectSource(r,null);
  else if(Selection.activeObject is GameObject go)w.SelectSource(null,go);
 }
 public static void Open(CharacterRecipe r)=>GetWindow<CBStyleWindow>("材质工作室").SelectSource(r,null);
 void OnEnable(){minSize=new Vector2(780,580);}
 void ClearPreview(){if(preview)DestroyImmediate(preview);preview=null;caption=null;}
 void OnDisable(){ClearPreview();}
 void OnDestroy(){if(draft)DestroyImmediate(draft);}
 void SetDraft(CBStyleProfile value){
  if(draft)DestroyImmediate(draft);
  draft=value;slot=0;ClearPreview();
  if(draft){draft.hideFlags=HideFlags.HideAndDontSave;folder=draft.folder;}
 }
 void SelectSource(CharacterRecipe r,GameObject go){
  wavePreview=new CBWave25Preview();message=null;error=false;recipe=r;model=go;folder=null;SetDraft(null);
  if(r&&r.rig!=null&&!string.IsNullOrEmpty(r.rig.id)){
   var saved=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(CBStyleCompiler.ProfilePath(r.rig.id));
   if(saved)SetDraft(Instantiate(saved));
   else folder=AssetDatabase.LoadAssetAtPath<DefaultAsset>("Assets/Sources/"+r.rig.id);
  }
 }
 void Run(Func<string> action){
  try{message=action();error=false;}catch(Exception e){error=true;message=e.Message;Debug.LogException(e);}
 }
 static T Field<T>(string name,T value) where T:UnityEngine.Object=>(T)EditorGUILayout.ObjectField(name,value,typeof(T),false);
 static void Heading(string label){
  EditorGUILayout.Space(7);EditorGUILayout.LabelField(label,EditorStyles.boldLabel);
 }
 void Input(){
  Heading("01    角色与贴图");
  var r=Field("SDK 角色配方",recipe);
  if(r!=recipe)SelectSource(r,null);
  var go=Field("或模型 / 预制体",model);
  if(go!=model)SelectSource(null,go);
  folder=Field("贴图目录（可选）",folder);
  using(new EditorGUI.DisabledScope(!recipe&&!model)){
   if(GUILayout.Button(draft?"重新扫描贴图并重置槽位":"自动识别贴图",GUILayout.Height(27)))Run(()=>{
    wavePreview=new CBWave25Preview();
    var look=draft?draft.style:null;
    var next=CBStyleAssets.Scan(recipe,model,folder);
    if(look!=null)next.style=look;
    else {next.style=CBGameShader.Set(next.style,CBGameShader.Generation.Second);CBGameShader.SuggestSlots(next);}
    SetDraft(next);
    return "已识别 "+draft.slots.Length+" 个材质槽，"+draft.slots.Count(x=>!string.IsNullOrEmpty(x.note))+" 项提示。";
   });
  }
 }
 void Style(){
  Heading("02    渲染风格");
  int current=Array.IndexOf(Choices,draft.style.name);
  if(current<0){
   EditorGUILayout.HelpBox("原预设不在当前目录中。请选择新的游戏并核对材质，或停用风格。原文件仍保留。",MessageType.Warning);
   int replacement=EditorGUILayout.Popup("更换预设",-1,Choices);
   if(replacement>=0){
    draft.style=CBGameShader.Set(CBStyleProfile.Presets[replacement],draft.style.generation);
    ClearPreview();
   }
   return;
  }
  var gen=(CBGameShader.Generation)EditorGUILayout.EnumPopup("着色器版本",draft.style.generation);
  if(gen!=draft.style.generation){draft.style=CBGameShader.Set(draft.style,gen);ClearPreview();}
  int selected=EditorGUILayout.Popup("游戏参考",current,Choices);
  if(selected!=current)draft.style=CBGameShader.Set(CBStyleProfile.Presets[selected],gen);
  var transfer=Field<CBStyleProfile>("从其他预设复制参数",null);
  if(transfer&&transfer.style!=null){
   if(Array.IndexOf(Choices,transfer.style.name)<0){
    message="不支持该预设，请选择目录内的游戏。";error=true;
   }else{
    draft.style=transfer.style.Copy();
    selected=Array.IndexOf(Choices,draft.style.name);
    ClearPreview();
   }
  }
  var v=draft.style;
  var game=CBGameShader.Key(v);
  if(game!=null)EditorGUILayout.LabelField("独立二代模块",game);
  if(game!=null&&game!="Endfield"){
   EditorGUI.BeginChangeCheck();
   if(game=="Neverness")v.nte3=EditorGUILayout.Toggle("异环 3.0（含方向脸影）",v.nte3);
   bool ownFace=CBFacePriority.Owner(game)==CBFacePriority.Game;
   if(!v.nte3)v.faceShadow2=EditorGUILayout.Toggle(ownFace?"专属脸影场景适配":"缺少专属时用方向脸影 2.0",v.faceShadow2);
   if(v.nte3||v.faceShadow2){
    string route=ownFace?"保留游戏专属脸影。":game=="WutheringWaves"?"鸣潮优先。未启用鸣潮脸影或缺少眼线定位时使用下方参数。":"面部皮肤使用通用方向脸影。";
    EditorGUILayout.HelpBox(route+(v.sceneLight?" 场景联动提供 Lighting 3.0 与 FaceLighting V1。":" 场景联动已关闭。"),MessageType.Info);
   }
   if(!ownFace&&(v.nte3||v.faceShadow2)){
    v.faceContrast=EditorGUILayout.Slider("脸部暗面强度",v.faceContrast,0,.45f);
    v.faceSoftness=EditorGUILayout.Slider("阴影过渡宽度",v.faceSoftness,.008f,.12f);
    EditorGUILayout.HelpBox("使用头部坐标和方向光。主脸可选距离场或双侧 RG。无图时使用柔和法线。",MessageType.Info);
   }
   if(EditorGUI.EndChangeCheck())ClearPreview();
  }
  if(game=="Endfield"){
   EF25Studio.Inspect(v);
   EF50Studio.Inspect(v);
   if(v.ef25&&GUILayout.Button("生成终末地发束与调色表"))Run(()=>{EF25Studio.Tables(v);ClearPreview();return "已生成反光图和色表";});
  }
  if(game=="WutheringWaves"){
   if(GUILayout.Button("应用鸣潮 2.5 精修配色并生成色带"))Run(()=>{
    CBRenderModules.Wave25(v);CBWave25Studio.Palette(v);ClearPreview();
    return "已更新草稿，保留本模型的锚点与贴图。新模型请按槽烘焙控制图。";
   });
   CBWave25Studio.Draw(v);
   if(v.wave25&&GUILayout.Button("生成或更新五区色带和调色表"))Run(()=>{
    CBWave25Studio.Palette(v);ClearPreview();return "已更新草稿中的独立色带和调色表。";
   });
  }
  if(game==null||v.endfield)CBEndfield.Inspector(v);
  if(game!=null)v.endfield=game=="Endfield";
  v.waveFace=EditorGUILayout.Toggle("鸣潮风格面部光影",v.waveFace);
  if(v.waveFace){
    if(game!="WutheringWaves"&&(CBFacePriority.Owner(game)==CBFacePriority.Game||v.faceShadow2||v.nte3))
     EditorGUILayout.HelpBox("此预设已指定脸部皮肤的着色方式。鸣潮选项仅控制单独的眼白。",MessageType.Info);
   EditorGUILayout.HelpBox("只将脸部皮肤设为「脸部」。双眼中点与半眼距从绑定姿势读取，缺眼骨时请用下方四个数指定。",MessageType.Info);
   v.waveAnchor=EditorGUILayout.Vector4Field("双眼中点 XYZ 与半眼距（米）",v.waveAnchor);
   v.waveNose=EditorGUILayout.Slider("鼻尖相对高度",v.waveNose,-1.5f,-.1f);
   v.waveSoftness=EditorGUILayout.Slider("明暗交界柔度",v.waveSoftness,.015f,.32f);
   v.waveLobes=EditorGUILayout.Vector4Field("鼻光、颧光、发影和水光",v.waveLobes);
   v.waveKey.x=EditorGUILayout.Slider("演出光混合",v.waveKey.x,0,1);
   v.waveKey.y=EditorGUILayout.Slider("镜头相对方位",v.waveKey.y,-180,180);
   v.waveKey.z=EditorGUILayout.Slider("镜头相对仰角",v.waveKey.z,-85,90);
   v.waveKey.w=EditorGUILayout.Slider("明暗偏置",v.waveKey.w,-.65f,.65f);
  }
  v.waveTone.x=EditorGUILayout.Slider("鸣潮色调混合",v.waveTone.x,0,1);
  if(v.waveTone.x>0){
   v.waveTone.y=EditorGUILayout.Slider("蓝紫补光",v.waveTone.y,0,1.5f);
   v.waveTone.z=EditorGUILayout.Slider("中间调亮度",v.waveTone.z,.65f,1.15f);
   v.waveTone.w=EditorGUILayout.Slider("暗面层次",v.waveTone.w,0,1.5f);
  }
  if(v.ef42&&EF25Studio.Active(v))EditorGUILayout.LabelField("分区描线","强度由分区描边控制");else v.artInk=EditorGUILayout.Toggle("分区描线",v.artInk);
  v.sceneLight=EditorGUILayout.Toggle("场景光照联动",v.sceneLight);
  if(game!=null){
   if(v.sceneLight)v.lightModule=(CBRenderModules.Light)EditorGUILayout.EnumPopup("场景响应",v.lightModule);
   v.rainModule=(CBRenderModules.Rain)EditorGUILayout.EnumPopup("雨水实现",v.rainModule);
   try{
    var plan=CBRenderModules.Resolve(v);
    EditorGUILayout.LabelField("构建选择",plan.game+" / "+plan.light+" / "+plan.rain);
   }catch(System.IO.InvalidDataException ex){EditorGUILayout.HelpBox(ex.Message,MessageType.Error);}
  }
  advanced=EditorGUILayout.Foldout(advanced,"微调当前预设",true);
  if(advanced){
   v.light.x=EditorGUILayout.Slider("明暗过渡",v.light.x,.02f,.6f);
   v.light.y=EditorGUILayout.Slider("阴影阈值",v.light.y,-.4f,.4f);
   v.light.z=EditorGUILayout.Slider("连续光照",v.light.z,0,1);
   v.light.w=EditorGUILayout.Slider("漫射包裹",v.light.w,0,1);
   v.shadow=EditorGUILayout.ColorField("暗面颜色 / 混合量 A",v.shadow);
   v.finish.x=EditorGUILayout.Slider("高光强度",v.finish.x,0,1);
   v.finish.y=EditorGUILayout.Slider("高光指数",v.finish.y,3,96);
   v.finish.z=EditorGUILayout.Slider("边缘光",v.finish.z,0,.4f);
   v.finish.w=EditorGUILayout.Slider("发丝方向性",v.finish.w,0,1);
   v.chroma.x=EditorGUILayout.Slider("饱和度",v.chroma.x,0,1.6f);
   v.chroma.y=EditorGUILayout.Slider("对比度",v.chroma.y,.4f,1.6f);
   v.chroma.z=EditorGUILayout.Slider("曝光",v.chroma.z,.4f,1.6f);
   v.chroma.w=EditorGUILayout.Slider("自发光",v.chroma.w,0,3);
   v.edge=EditorGUILayout.Slider("内轮廓",v.edge,0,1.7f);
   if(GUILayout.Button("恢复预设参数"))draft.style=CBGameShader.Set(CBStyleProfile.Presets[selected],gen);
  }
  Heading("03    逐槽确认");
  slot=EditorGUILayout.Popup("材质槽",slot,draft.slots.Select((s,i)=>(i+1)+"   "+s.name+(string.IsNullOrEmpty(s.note)?"":"   !")).ToArray());
  var item=draft.slots[slot];
  if(!string.IsNullOrEmpty(item.note))EditorGUILayout.HelpBox(item.note,MessageType.Warning);
  if(recipe)EditorGUILayout.HelpBox("空贴图槽继承构建材质。新底色未指定暗面时也用作暗面。",MessageType.None);
  item.part=(CBStyleProfile.Part)EditorGUILayout.Popup("部位", (int)item.part,Parts);
  if(v.endfield)item.endfieldRegion=(CBEndfield.Region)EditorGUILayout.EnumPopup("终末地分区",item.endfieldRegion);
  if((v.faceShadow2||v.nte3)&&CBFacePriority.Owner(game)!=CBFacePriority.Game&&item.part==CBStyleProfile.Part.Face)
   item.invertFaceField=EditorGUILayout.Toggle("反相脸影灰度",item.invertFaceField);
  if(v.waveFace&&item.part==CBStyleProfile.Part.Eye)
   item.separateSclera=EditorGUILayout.Toggle("独立眼白接收上睑投影",item.separateSclera);
  item.color=Field("底色 · sRGB",item.color);
  item.shade=Field("暗面 · sRGB",item.shade);
  item.normal=Field("法线 · 线性 RG",item.normal);
  item.positiveY=EditorGUILayout.Toggle("法线 Y 正向",item.positiveY);
  if(item.normal)item.normalScale=EditorGUILayout.Slider("法线强度",item.normalScale,0,2);
  item.ink=Field("内线 · 红通道",item.ink);
  if(recipe){
   if(draft.style.artInk||(draft.style.ef42&&EF25Studio.Active(draft.style))){
    item.inkZone=(CBArtInk.Zone)EditorGUILayout.EnumPopup("描线分区",item.inkZone);
    var zone=CBOutlineBake.ZoneFor(item);
    bool custom=EditorGUILayout.Toggle("自定线色与基准宽度",item.inkOverride);
    if(custom&&!item.inkOverride)item.inkTint=CBArtInk.Tint(zone);
    item.inkOverride=custom;
    if(custom){
     var tint=item.inkTint;
     var rgb=EditorGUILayout.ColorField("本色乘数",new Color(tint.x,tint.y,tint.z,1));
     item.inkTint=new Vector4(rgb.r,rgb.g,rgb.b,EditorGUILayout.Slider("1080p 线宽",tint.w,0,3));
    }
   }
   item.lineOffset=EditorGUILayout.Slider("几何线宽增减",item.lineOffset,-1,1);
   item.lineMap=Field("线宽图 · 红通道",item.lineMap);
   EditorGUILayout.HelpBox("0 沿用部位默认值，-1 关闭几何折线。线宽图按顶点采样，黑色收线、白色保留。请开启读写并关闭 sRGB。已有专属 UV5 的角色保留原始权重。",MessageType.None);
  }
  if(EF25Studio.Active(v)){
   EF25Studio.InspectSlot(item);
   if(v.ef50)EF50Studio.InspectSlot(item);
   if(recipe&&!item.efSkip){
    if(GUILayout.Button("烘焙终末地当前槽"))Run(()=>{
     EF25Studio.Bake(CBStyleAssets.Avatar(recipe).GetComponentInChildren<SkinnedMeshRenderer>(true),draft,slot);ClearPreview();return "已处理当前槽，请检查控制图。";
    });
    if(GUILayout.Button("终末地批量烘焙缺失控制图"))Run(()=>{
     var sm=CBStyleAssets.Avatar(recipe).GetComponentInChildren<SkinnedMeshRenderer>(true);
     var notes=new System.Collections.Generic.List<string>();
     EF25Studio.Tables(v);
     for(int j=0;j<draft.slots.Length;j++)if(!draft.slots[j].efChart&&!draft.slots[j].efSkip){
      try{EF25Studio.Bake(sm,draft,j);}catch(InvalidDataException e){notes.Add(draft.slots[j].name+" "+e.Message);}
     }
     ClearPreview();return "已处理缺失项。"+string.Join(" · ",notes);
    });
   }
  }
  if(game=="WutheringWaves"&&v.wave25){
   CBWave25Studio.Slot(item);
   if(recipe&&!item.waveExclude&&item.part!=CBStyleProfile.Part.Auto&&item.part!=CBStyleProfile.Part.Eye){
    if(GUILayout.Button("烘焙当前槽的鸣潮控制图"))Run(()=>{
     CBWave25Studio.Bake(recipe,draft,slot);ClearPreview();return "已生成控制图。请预览左右侧光后保存。";
    });
    if(GUILayout.Button("批量烘焙已明确分区的槽位"))Run(()=>{
     var messages=new System.Collections.Generic.List<string>();int baked=0;
     for(int j=0;j<draft.slots.Length;j++){
      var m=draft.slots[j];
      if(m.part==CBStyleProfile.Part.Auto||m.part==CBStyleProfile.Part.Eye||m.waveExclude)continue;
      if(m.part==CBStyleProfile.Part.Face&&m.packed&&!m.waveDetail||m.waveControl){messages.Add(m.name+" 保留已有图");continue;}
      try{CBWave25Studio.Bake(recipe,draft,j);baked++;}catch(InvalidDataException err){messages.Add(m.name+" "+err.Message);}
     }
     ClearPreview();return "已烘焙 "+baked+" 项。"+string.Join(" · ",messages);
    });
   }
  }
  item.ramp=Field("横向明暗色带",item.ramp);
  item.emission=Field("自发光 · sRGB",item.emission);
  item.packed=Field("通道贴图 · 线性",item.packed);
  item.layout=(CBStyleProfile.Layout)EditorGUILayout.Popup("解码方式",(int)item.layout,Layouts);
  if(recipe&&game!=null&&item.part==CBStyleProfile.Part.Face&&!item.packed&&GUILayout.Button("由当前脸部网格生成双侧脸影图"))Run(()=>{
   CBGameMaps.Assign(recipe,draft,slot);ClearPreview();return "已写入草稿。请检查两侧斜光后再保存。";
  });
  if(item.packed&&item.layout==CBStyleProfile.Layout.None)EditorGUILayout.HelpBox("未指定解码方式，该贴图不会生效。",MessageType.Warning);
 }
 void Output(){
  Heading("04    预览与输出");
  if(recipe&&recipe.rig!=null){
   var id=recipe.rig.id;
   var saved=AssetDatabase.LoadAssetAtPath<CBStyleProfile>(CBStyleCompiler.ProfilePath(id));
   EditorGUILayout.LabelField("下次构建",saved&&saved.enabledForBuild?saved.style.name+" · "+(Array.IndexOf(Choices,saved.style.name)<0?"需更换预设":CBGameShader.Key(saved.style)??"第一代"):"原渲染路径");
   if(File.Exists("Assets/Recipes/"+id+"/Private/Toon.shader"))
    EditorGUILayout.HelpBox("此角色有私有着色器。启用后改用通用渲染，私有效果可能不同。原文件保留。",MessageType.Warning);
   if(saved&&saved.enabledForBuild&&GUILayout.Button("停用风格 · 下次构建恢复原渲染"))Run(()=>{
    CBStyleAssets.Disable(recipe);return "已停用。重新构建后生效。";
   });
  }
  if(draft&&Array.IndexOf(Choices,draft.style.name)<0)return;
  if(!draft){
   EditorGUILayout.HelpBox("选择已构建过的 Recipe.asset，或直接选择导入 Unity 的模型。扫描只会生成草稿。",MessageType.Info);
   return;
  }
  if(recipe){
   using(new EditorGUILayout.HorizontalScope()){
    face=GUILayout.Toggle(face,"面部特写");wet=GUILayout.Toggle(wet,"淋雨");
   }
   bool rainPreview;
   try{rainPreview=CBRenderModules.Resolve(draft.style).Anchors;}catch(System.IO.InvalidDataException){return;}
   if(rainPreview){
    rainView=EditorGUILayout.Popup("雨水对照取景",rainView,RainViews);
    if(wet){
     rainLevel=EditorGUILayout.IntSlider("预览湿润度 (%)",rainLevel,0,100);
     rainSeconds=EditorGUILayout.Slider("流动时间 (秒)",rainSeconds,0,30);
    }
   }
   if(EF25Studio.Active(draft.style)||CBGameShader.Key(draft.style)=="WutheringWaves"&&draft.style.wave25){
    EditorGUILayout.LabelField("Bridge 参数回放",wavePreview.label);
    wavePreview.camera=EditorGUILayout.Toggle("主界面透视相机",wavePreview.camera);
    wavePreview.fov=EditorGUILayout.Slider("垂直视角",wavePreview.fov,8,65);
    wavePreview.headTurn=EditorGUILayout.Slider("头部水平偏转",wavePreview.headTurn,-55,55);
    if(GUILayout.Button("读取本机角色工坊配置"))Run(()=>{
     string file=EditorUtility.OpenFilePanel("选择 com.volcano.characterbridge.cfg",Environment.GetEnvironmentVariable("CB_GAME")??"","cfg");
     if(string.IsNullOrEmpty(file))return "取消读取";
     wavePreview=CBWave25Preview.Read(file,recipe.rig.id);ClearPreview();return wavePreview.label;
    });
    if(GUILayout.Button("恢复 SDK 试灯默认值")){wavePreview=new CBWave25Preview();ClearPreview();}
    EditorGUILayout.HelpBox("选择摄影棚、室外、室内或夜间。读取灯光与同名材质滑杆，仅用于试灯。没有游戏实时地图和后处理。",MessageType.Info);
   }
   if(draft.style.sceneLight)lamp=EditorGUILayout.Popup("试灯",lamp,Lamps);
   else lamp=EditorGUILayout.Toggle("预览摄影棚",lamp==4)?4:0;
   angle=EditorGUILayout.Slider("角度",angle,-180,180);
   if(GUILayout.Button("刷新当前草稿预览",GUILayout.Height(26)))Run(()=>{
    ClearPreview();
    CBStyleCompiler.Prepare("Preview",true,draft.style);
    bool wave=EF25Studio.Active(draft.style)||CBGameShader.Key(draft.style)=="WutheringWaves"&&draft.style.wave25;
    int crop=rainPreview&&rainView>0?RainCrops[rainView]:face?1:0;
    preview=ToonPreview.Render(recipe,angle,crop,wet?(rainPreview?rainLevel:100):0,
     clock:rainPreview?rainSeconds:2,studio:draft,testLight:lamp,
     path:wave?RenderingPath.DeferredShading:RenderingPath.Forward,wave:wave?wavePreview:null);
    caption=draft.style.name+" · "+(CBGameShader.Key(draft.style)??"第一代")+"   ·   "+angle.ToString("F0")+"°  "+Lamps[lamp];
    return "预览仅使用材质副本。修改参数后请刷新。";
   });
  }
  if(GUILayout.Button("生成新材质与预览预制体",GUILayout.Height(28)))Run(()=>{
   draft.folder=folder;
   var path=CBStyleAssets.Generate(recipe,model,draft);
   EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(path+"/Styled.prefab"));
   return path+"/Styled.prefab";
  });
  if(recipe){
   if(File.Exists(CBGameShader.ProfileBackup(recipe.rig.id)) && GUILayout.Button("恢复首次升级前的一代配方"))Run(()=>{
    CBGameShader.Restore(recipe);SelectSource(recipe,null);return "已还原一代，请重打包。";
   });
   if(GUILayout.Button("保存并为此角色启用风格",GUILayout.Height(26)))Run(()=>{
    draft.folder=folder;CBStyleAssets.Publish(recipe,draft);
    return "已保存 "+draft.style.name+"。关闭 Unity 后用「重打包」导出角色。";
   });
  }else EditorGUILayout.HelpBox("模型模式输出独立材质和预览预制体。导出 SPT 角色请先制作 SDK 配方。",MessageType.Info);
 }
 void OnGUI(){
  float old=EditorGUIUtility.labelWidth;
  EditorGUIUtility.labelWidth=135;
  using(new EditorGUILayout.HorizontalScope()){
   using(new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Min(470,position.width*.52f)))){
    scroll=EditorGUILayout.BeginScrollView(scroll);
    Input();
    if(draft&&draft.slots!=null&&draft.slots.Length>0)Style();
    EditorGUILayout.EndScrollView();
   }
   using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)){
    Output();
    if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,error?MessageType.Error:MessageType.Info);
    if(preview){
     EditorGUILayout.LabelField(caption,EditorStyles.centeredGreyMiniLabel);
     GUI.DrawTexture(GUILayoutUtility.GetRect(30,1000,30,1000,GUILayout.ExpandHeight(true)),preview,ScaleMode.ScaleToFit);
    }
   }
  }
  EditorGUIUtility.labelWidth=old;
 }
}
