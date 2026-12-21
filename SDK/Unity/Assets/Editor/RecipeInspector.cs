using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using com.volcano.characterbridge;

[CustomEditor(typeof(CharacterRecipe))]
public sealed class RecipeInspector:Editor {
 int page,slot;Material sourceMaterial;bool showLil=true;
 static readonly string[] Tabs={"材质","动态","动画","天气","绑定"};
 SerializedProperty P(string key)=>serializedObject.FindProperty(key);
 void Field(string key,string label,bool children=true){
  var p=P(key);
  if(p!=null)CBLabels.Draw(p,label,children);
 }
 void Slider(string path,string label,float min,float max){
  var p=P(path);
  if(p!=null)EditorGUILayout.Slider(p,min,max,label);
 }
 void Title(string label){EditorGUILayout.Space(6);EditorGUILayout.LabelField(label,EditorStyles.boldLabel);}
 void Surface(CharacterRecipe recipe){
  var array=P("surfaces");
  if(array.arraySize==0){EditorGUILayout.HelpBox("请先导入角色并构建一次。",MessageType.Info);return;}
  var labels=new string[array.arraySize];
  for(int j=0;j<labels.Length;j++)labels[j]=j+"   "+array.GetArrayElementAtIndex(j).FindPropertyRelative("slot").stringValue;
  slot=EditorGUILayout.Popup("材质槽",Mathf.Clamp(slot,0,labels.Length-1),labels);
  string k="surfaces.Array.data["+slot+"].";
  Field("style.gain","角色总亮度");
  Field(k+"preset","共用材质预设");
  Title("NPR + PBR 混合材质");
  Field(k+"hybrid","表面分区与材质响应");
  if(P(k+"hybrid").objectReferenceValue){
   Field(k+"surfaceMix","物理材质混合");
   Field(k+"surfaceID","固定 ID（-1 读取分区）");
   Field(k+"longStreaks","长水痕强度");
   EditorGUILayout.HelpBox("双击分区资产编辑响应表。0 混合保留原版。玻璃沿用独立雨水预设。",MessageType.None);
  }
  if(recipe.surfaces[slot]!=null){
   Title("虹膜与角膜");
   Field(k+"eyeOptics","高清眼睛");
   if(P(k+"eyeOptics").boolValue){
    Field(k+"eyeDepth","虹膜与瞳孔纵深");
    Field(k+"eyeGloss","角膜反射");
    Field(k+"eyeFibers","虹膜纤维");
   }
  }
  Field(k+"wet","雨水响应");
  Field(k+"rainMask","雨水遮罩");
  Title("水珠与流痕");
  string rain=k+"rain.";
  Field(rain+"material","雨水材质预设");
  Field(rain+"actorFinish","独立雨水预设（仅 Actor）");
  Field(rain+"disableRainRefraction","禁用水滴纹理折射");
  EditorGUILayout.HelpBox("独立雨水为可选效果。二代风格选择「独立表面雨滴 · 角色实例」后生效。混合贴图保留自动，单一材质可逐槽指定。",MessageType.None);
  var profile=(RainSurface.Profile)P(rain+"material").enumValueIndex;
  if(profile==RainSurface.Profile.Metal){
   Field(rain+"metallic","底材金属度");Field(rain+"roughness","底材粗糙度");
   Field(rain+"metalMap","金属度 R / 粗糙度 G");
  }
  if(profile==RainSurface.Profile.Glass)Field(rain+"glassOpacity","玻璃不透明度");
  if(profile==RainSurface.Profile.Auto){
   Field(k+"finishType","表面类型");
   Field(k+"waterZones","材质分区 RGB");
   EditorGUILayout.HelpBox("自动模式按分区图选择。黑色为布料，R 皮肤，G 防水涂层，B 丝袜。无图时使用表面类型。",MessageType.None);
  }
  Field(rain+"rainAmount","RainAmount · 最低雨量");
  Field(rain+"wetness","Wetness · 水膜");
  Field(rain+"wetnessRoughness","WetnessRoughness · 水膜粗糙度");
  Field(rain+"surfaceExposure","SurfaceExposure · 暴露度");
  Field(rain+"exposureMap","天空可见度 R / 环境遮蔽 G");
  Field(rain+"dropletDensity","DropletDensity · 密度");
  Field(rain+"dropletSize","DropletSize · 大小");
  Field(rain+"dropletSizeVariation","DropletSizeVariation · 差异");
  Field(rain+"dropletNormalStrength","DropletNormalStrength · 法线");
  Field(rain+"dropletSpecular","DropletSpecular · 高光");
  Field(rain+"small","小水珠");Field(rain+"medium","中水珠");Field(rain+"large","大水珠");
  Field(rain+"streakAmount","StreakAmount · 水痕");
  Field(rain+"flowSpeed","FlowSpeed · 流速");
  Field(rain+"flowDirection","FlowDirection · 世界方向");
  EditorGUILayout.HelpBox("最低雨量为 0 时跟随天气。暴露图用线性 RG，白色完全暴露。每档可调半径（毫米）、密度、高光和随机种子。",MessageType.None);
  Field(k+"beads","凝珠强度");Field(k+"runoff","流痕强度");
  Field(k+"size","尺寸倍率");Field(k+"speed","速度倍率");
  Field(k+"latex","亮面涂层");
  Field(k+"glossMask","涂层遮罩");
  Title("丝袜层");
  Field(k+"stockings","丝袜预设");
  if(P(k+"stockings").objectReferenceValue){
   Field(k+"stockingFit","腿部坐标与局部遮罩");
   if(slot==recipe.baseFabricSlot && GUILayout.Button("使用绑定姿势圆柱坐标与底色校正")){
    serializedObject.ApplyModifiedProperties();
    Undo.RecordObject(recipe,"Fit hosiery");
    recipe.surfaces[slot].stockingFit=HosieryFit.BindCylinder();
    EditorUtility.SetDirty(recipe);serializedObject.Update();
   }
   EditorGUILayout.HelpBox("双击预设调整织法和光泽。Heel Toe Mask 的 R/G 分别控制后跟和脚尖，Top Band Mask 使用 R。清空预设恢复旧版。",MessageType.None);
  }
  Field(k+"hosiery","丝袜强度");
  Field(k+"hosieryMask","丝袜遮罩覆盖");
  EditorGUILayout.HelpBox("遮罩用线性灰度，关闭 sRGB。白色生效，黑色排除。未指定丝袜遮罩时使用原始布料区域。未指定雨水或涂层遮罩时作用于整个材质槽。",MessageType.None);
  showLil=EditorGUILayout.Foldout(showLil,"lilToon  ·  双层阴影与边缘光",true);
  if(showLil){
   string l=k+"layers.";
   Field(l+"useShadow","启用分层阴影");
   if(P(l+"useShadow").boolValue){
    Field(l+"strength","阴影总强度");Field(l+"first","第一层色调");Field(l+"border","第一层阈值");Field(l+"blur","第一层柔和度");
    Field(l+"second","第二层色调");Field(l+"secondBorder","第二层阈值");Field(l+"secondBlur","第二层柔和度");
   }
   Field(l+"useRim","启用边缘光");
   if(P(l+"useRim").boolValue){
    Field(l+"rimColor","轮廓光颜色");Field(l+"rimStrength","轮廓光强度");Field(l+"rimPower","菲涅耳指数");Field(l+"rimBorder","边缘阈值");Field(l+"rimBlur","边缘柔和度");
   }
   Field(k+"layerMask","RGB 分层遮罩");
   EditorGUILayout.HelpBox("R 第一层阴影，G 第二层阴影，B 边缘光。只复制 .mat 中的阴影和边缘光数值、颜色，贴图需另配。",MessageType.None);
   sourceMaterial=(Material)EditorGUILayout.ObjectField("lilToon 来源",sourceMaterial,typeof(Material),false);
   using(new EditorGUI.DisabledScope(!sourceMaterial)){
    if(GUILayout.Button("复制到当前材质槽")){
     try{
      var imported=LilStyle.Import(sourceMaterial);serializedObject.ApplyModifiedProperties();
      Undo.RecordObject(recipe,"Import lilToon settings");recipe.surfaces[slot].layers=imported;
      EditorUtility.SetDirty(recipe);serializedObject.Update();
     }catch(Exception e){EditorUtility.DisplayDialog("导入失败",e.Message,"返回");}
    }
   }
  }
  var preset=P(k+"preset");
  if(preset.objectReferenceValue){
   EditorGUILayout.HelpBox("下方参数由共用预设管理。点选预设可编辑所有引用它的材质。",MessageType.Info);
   if(GUILayout.Button("复制到当前槽并解除关联")){
    Undo.RecordObject(recipe,"Detach surface preset");serializedObject.ApplyModifiedProperties();
    var f=recipe.surfaces[slot];f.response=JsonUtility.FromJson<SurfaceResponse>(JsonUtility.ToJson(f.preset.values));f.preset=null;
    EditorUtility.SetDirty(recipe);serializedObject.Update();
   }
   return;
  }
  string v=k+"response.";
  Title("卡通明暗与线条");
  Field(v+"band","明暗交界柔和度"); Field(v+"edge","轮廓深度");Field(v+"ink","纹理线条强度");
  Title("丝袜与涂层");
  Field(v+"contour","袜面边缘透光");Field(v+"fiberPower","中央亮带收窄");Field(v+"sheen","纤维光泽");
  Field(v+"filmSpec","亮面高光");Field(v+"glint","高光集中度");
  Field(v+"silk","丝绸反射混合");
  if(P(v+"silk").floatValue>0){
   Field(v+"anisotropy","高光方向与强度");
   Field(v+"threadDetail","近景织纹");
   Field(v+"tension","拉伸透色");
   EditorGUILayout.HelpBox("使用丝袜遮罩。正负值切换高光方向。拉伸透色根据网格变形估算，保持不透明深度。",MessageType.Info);
  }
  Title("淋湿时的材质变化");
  Field(v+"impactDrops","雨滴冲击与残留湿痕");
  if(P(v+"impactDrops").boolValue){
   Field(v+"dropNormal","水珠法线强度");
   Field(v+"dropSeconds","水珠寿命（秒）");
   Field(v+"sideCoverage","侧面覆盖");
  }
  Field(v+"wetDark","颜色加深");Field(v+"wetSpec","湿润高光");Field(v+"wetRim","湿润边缘光");
  if(GUILayout.Button("将当前明暗和质感存为共用预设")){
   var path=EditorUtility.SaveFilePanelInProject("创建材质预设","ToonFinish","asset","保存在 Assets 内");
   if(!string.IsNullOrEmpty(path)){
    if(AssetDatabase.LoadMainAssetAtPath(path)){EditorUtility.DisplayDialog("请选择新文件","已存在的预设不会被覆盖。","返回");return;}
    serializedObject.ApplyModifiedProperties();
    var asset=CreateInstance<ToonSurfacePreset>();
    asset.values=JsonUtility.FromJson<SurfaceResponse>(JsonUtility.ToJson(recipe.surfaces[slot].response));
    AssetDatabase.CreateAsset(asset,path);preset.objectReferenceValue=asset;
   }
  }
 }
 void Motion(){
  Title("摆动强度");
  Field("style.hair","头发");Field("style.cloth","衣物");Field("style.ornaments","挂饰");Field("style.tissue","局部形变总强度");
  var z=P("rig.outfit.zones");
  Title("分区弹性");
  for(int i=0;i<z.arraySize;i++){
   var item=z.GetArrayElementAtIndex(i);var key=item.propertyPath+".";
   item.isExpanded=EditorGUILayout.Foldout(item.isExpanded,item.FindPropertyRelative("shape").stringValue,true);
   if(!item.isExpanded)continue;
   using(new EditorGUI.IndentLevelScope()){
    Field(key+"response","响应强度");Slider(key+"limitMM","最大位移 (mm)",.1f,8);
    Slider(key+"frequency","回弹频率 (Hz)",2,8);Slider(key+"damping","阻尼比",.35f,1);
    Field(key+"bone","驱动骨");Field(key+"weightBones","指定权重骨列表");
    if(P(key+"weightBones").arraySize==0)Field(key+"weightPrefix","自动匹配骨名片段");
    Field(key+"minY","局部高度下限");Field(key+"maxY","局部高度上限");
   }
  }
  EditorGUILayout.HelpBox("频率越高，回正越快。阻尼越大，余振越少。位移上限影响形态键，需要重新构建。新增区域在绑定页编辑。",MessageType.None);
  Title("闭环裙摆");
  Slider("rig.outfit.stiffness","回正强度",0,1);Slider("rig.outfit.damping","衰减",0,1);Slider("rig.outfit.slack","松弛度",0,1);
  Slider("rig.outfit.legRadius","腿部碰撞半径 (m)",0,.18f);
  Field("rig.outfit.springs","各组弹簧参数");
 }
 public override void OnInspectorGUI(){
  serializedObject.Update();
  var r=(CharacterRecipe)target;
  EditorGUILayout.LabelField("CharacterBridge   /   角色制作工具",EditorStyles.boldLabel);
  EditorGUILayout.LabelField(r.rig?.id??"新配方","角色渲染   ·   接口版本 2");
  if(r.schema==0){EditorGUILayout.HelpBox("请先通过 CharacterBridge 菜单构建匹配的导入数据。",MessageType.Warning);DrawDefaultInspector();return;}
  if(GUILayout.Button("渲染风格与贴图  /  材质工作室",GUILayout.Height(25)))CBStyleWindow.Open(r);
  page=GUILayout.Toolbar(page,Tabs);
  if(page==0)Surface(r);
  if(page==1)Motion();
  if(page==2){
   Title("自动动画");
   Field("style.blink","自然眨眼");Field("blink","眨眼曲线");
   Field("rig.outfit.blink.minDelay","最短间隔 (s)");Field("rig.outfit.blink.maxDelay","最长间隔 (s)");
   Field("style.ambient","附属待机动画");Field("ambient","动耳等附属曲线");
   Field("rig.outfit.ambient.minDelay","最短间隔 (s)");Field("rig.outfit.ambient.maxDelay","最长间隔 (s)");
   Title("主动动作");Field("action","舞步 01");
   Title("服务端循环音轨");
   var loops=P("danceLoops");
   loops.arraySize=EditorGUILayout.IntSlider("绑定数量",loops.arraySize,0,254);
   for(int i=0;i<loops.arraySize;i++){
    var row=loops.GetArrayElementAtIndex(i);
    var id=row.FindPropertyRelative("actionId");
    if(id.intValue==0)id.intValue=i+1;
    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
    id.intValue=Mathf.Clamp(EditorGUILayout.IntField("动作编号",id.intValue),1,254);
    var field=row.FindPropertyRelative("audio");
    EditorGUILayout.PropertyField(field,new GUIContent("循环音轨"));
    var clip=field.objectReferenceValue as AudioClip;
    if(clip)EditorGUILayout.LabelField(clip.length.ToString("F3")+" 秒   /   "+clip.frequency+" Hz");
    EditorGUILayout.EndVertical();
   }
   EditorGUILayout.HelpBox("编号对应 Emotes.json。拖入可以随模组分发的 WAV 或 OGG，时长应为完整动作周期的整数倍。配方优先于目录。没有绑定的动作沿用目录设置。",MessageType.Info);
  }
  if(page==3){
   Title("角色淋雨响应");
   Field("style.soakSeconds","完全浸湿 (s)");Field("style.drySeconds","完全干燥 (s)");
   Slider("style.rainThreshold","起效雨量",0,.95f);Field("style.rainPower","雨量响应指数");
   EditorGUILayout.HelpBox("超过起效雨量后开始变湿。指数大于 1 会减弱小雨的影响。各个部位的遮罩与反光请在材质页调节。",MessageType.Info);
  }
  if(page==4){
   Field("useSourceRig","从源 JSON 更新主骨架");
   EditorGUILayout.HelpBox("启用后下列主骨架字段在构建时从 Profiles 更新。衣摆、弹性区、弹簧和表情设置始终来自配方。",MessageType.None);
   using(new EditorGUI.DisabledScope(r.useSourceRig)){
    foreach(var key in new[]{"selectors","firstPerson","scale","rootLift","ik","studioGain","joints","chains","palms","secondary"})Field("rig."+key,CBLabels.Name(key));
   }
   Field("rig.outfit.anchors","碰撞锚点");Field("rig.outfit.skirtRoots","裙摆链环序");
   Field("rig.outfit.contactPairs","腿部碰撞线段");Field("rig.outfit.zones","权重区域");
  }
  serializedObject.ApplyModifiedProperties();
  EditorGUILayout.Space(10);
  if(GUILayout.Button("预览干湿效果",GUILayout.Height(26)))ToonPreview.Open(r);
  if(GUILayout.Button("仅导出模型与基础表情（不含轮盘动作）")){AssetDatabase.SaveAssets();EditorApplication.delayCall+=()=>PackExporter.Export(r,true);}
  if(GUILayout.Button("导出 WTT 服务端角色包")){AssetDatabase.SaveAssets();EditorApplication.delayCall+=()=>PackExporter.Export(r);}
  using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling)){
   if(GUILayout.Button("保存并构建全部角色包",GUILayout.Height(28))){
    AssetDatabase.SaveAssets();
    EditorApplication.delayCall+=()=>{try{BuildBridge.Run();Debug.Log("角色包已保存到 Stage");}catch(Exception ex){Debug.LogException(ex);}};
   }
  }
 }
}
