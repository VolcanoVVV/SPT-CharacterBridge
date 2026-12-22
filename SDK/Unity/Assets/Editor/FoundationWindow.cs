using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

public sealed class FoundationWindow:EditorWindow {
 [MenuItem("CharacterBridge/基础工具/实时预览与独立着色模块")]
 static void Open()=>GetWindow<FoundationWindow>("实时预览");
 string id="Example",message;
 string[] modules;
 int index,shape,slot;
 float angle=25,height=25,power=1,yaw,zoom=1,weight;
 PreviewRenderUtility preview;
 SkinnedMeshRenderer skin;
 Material[] mats;
 Bounds bounds;
 Vector2 scroll;
 bool rotate,simulate;
 readonly string[] climates={"晴天","室内","纯黑夜间","降雨","降雪","浓雾","远景"};
 int preset;
 float fog,rain,snow,ground,degrees=18,roof,enclosure,seconds=40,meters=6;
 Color fogTint=new Color(.40f,.48f,.56f);
 MaterialPropertyBlock weatherBlock;
 void Preset(int value){
  preset=value;
  fog=value==5?.012f:value==4?.004f:value==3?.002f:0;
  rain=value==3?.8f:0;snow=value==4?.85f:0;ground=value==4?.66f:0;
  degrees=value==4?-8:18;roof=enclosure=value==1?1:0;
  power=value==2?0:value==1?.4f:1;
  meters=value==6?70:value==5?52:6;
  seconds=40;
 }
 void WeatherEditor(){
  if(Current.GetTag("CBWeather",false,"")!="1"){
   EditorGUILayout.HelpBox("当前材质未接入环境接口。独立模块可添加 EnvironmentV1.enabled 后重新构建。",MessageType.Info);
   return;
  }
  EditorGUI.BeginChangeCheck();
  simulate=EditorGUILayout.Toggle("模拟战局环境",simulate);
  if(EditorGUI.EndChangeCheck()&&simulate)Preset(preset);
  if(!simulate)return;
  int selected=EditorGUILayout.Popup("环境预设",preset,climates);
  if(selected!=preset)Preset(selected);
  if(GUILayout.Button("恢复当前环境预设"))Preset(preset);
  meters=EditorGUILayout.Slider("模拟距离（米）",meters,0,120);
  fog=EditorGUILayout.Slider("雾密度",fog,0,.025f);
  fogTint=EditorGUILayout.ColorField("雾色",fogTint);
  if((rain=EditorGUILayout.Slider("雨量",rain,0,1))>0)snow=0;
  if((snow=EditorGUILayout.Slider("降雪强度",snow,0,1))>0)rain=0;
  ground=EditorGUILayout.Slider("地面积雪信号",ground,0,1);
  seconds=EditorGUILayout.Slider("持续时间（秒）",seconds,0,120);
  degrees=EditorGUILayout.Slider("温度（摄氏度）",degrees,-40,45);
  roof=EditorGUILayout.Slider("屋顶遮挡",roof,0,1);
  enclosure=EditorGUILayout.Slider("室内封闭程度",enclosure,0,1);
  EditorGUILayout.HelpBox("距离仅驱动材质，方便在同一画幅比较。地面积雪供自定义模块读取。角色积雪按当前条件从干燥状态估算。",MessageType.Info);
 }
 void OnEnable(){modules=FoundationShader.Installed();EditorApplication.update+=Animate;}
 void Animate(){if(rotate&&preview!=null){angle=Mathf.Repeat((float)(EditorApplication.timeSinceStartup*36)+180,360)-180;Repaint();}}
 void OnDisable(){EditorApplication.update-=Animate;Clear();}
 void Clear(){
  preview?.Cleanup();preview=null;
  if(mats!=null)foreach(var m in mats)if(m)DestroyImmediate(m);
  mats=null;skin=null;slot=shape=0;weight=0;simulate=false;power=1;
 }
 internal void Load(GameObject prefab){
  Clear();
  if(!prefab)throw new InvalidDataException("请先构建角色，在输出目录生成 Avatar.prefab");
  preview=new PreviewRenderUtility();
  try{
   var actor=Instantiate(prefab);
   preview.AddSingleGO(actor);
   skin=actor.GetComponentInChildren<SkinnedMeshRenderer>(true);
   if(!skin||!skin.sharedMesh||skin.sharedMaterials.Length==0)throw new InvalidDataException("未找到蒙皮网格或材质");
   mats=skin.sharedMaterials;
   if(mats.Any(x=>!x||!x.shader||!x.shader.isSupported||ShaderUtil.ShaderHasError(x.shader))){
    mats=null;throw new InvalidDataException("材质或着色器不可用，检查编译日志");
   }
   var sources=mats;mats=new Material[sources.Length];
   for(int i=0;i<mats.Length;i++)mats[i]=new Material(sources[i]){hideFlags=HideFlags.HideAndDontSave};
   skin.sharedMaterials=mats;actor.SetActive(true);skin.updateWhenOffscreen=true;
   bounds=skin.bounds;
   if(!(bounds.extents.magnitude>.001f))throw new InvalidDataException("模型包围盒无效");
   message=$"校验通过，共 {mats.Length} 个材质，{skin.sharedMesh.blendShapeCount} 个表情";
  }catch{Clear();throw;}
 }
 internal Material Current=>mats[slot];
 internal void Render(Rect area){
  var cam=preview.camera;
  float size=bounds.extents.magnitude;
  float distance=4.6f*size/zoom;
  cam.fieldOfView=28;cam.nearClipPlane=.005f;cam.farClipPlane=distance+4*size;
  var look=Quaternion.Euler(0,yaw,0);
  cam.transform.SetPositionAndRotation(bounds.center-look*Vector3.forward*distance,look);
  cam.clearFlags=CameraClearFlags.Color;cam.backgroundColor=new Color(.13f,.15f,.19f);
  preview.lights[0].transform.rotation=Quaternion.Euler(height,angle,0);
  bool active=simulate&&Current.GetTag("CBWeather",false,"")=="1";
  float ambient=active?Mathf.Clamp01(power):1;
  cam.renderingPath=RenderingPath.Forward;
  preview.lights[0].intensity=power;preview.lights[1].intensity=.15f*ambient;
  preview.ambientColor=Color.gray*(.45f*ambient);
  if(active){
   if(weatherBlock==null)weatherBlock=new MaterialPropertyBlock();
   weatherBlock.Clear();
   CharacterBridge.Portrait.PreviewClimate(weatherBlock,meters,fog,rain,snow,ground,degrees,roof,enclosure,seconds,ambient,fogTint*ambient);
   for(int i=0;i<mats.Length;i++){
    CharacterBridge.Portrait.PreviewMaterial(weatherBlock,mats[i]);
    skin.SetPropertyBlock(weatherBlock,i);
   }
  }else if(weatherBlock!=null){
   for(int i=0;i<mats.Length;i++)skin.SetPropertyBlock(null,i);
   weatherBlock=null;
  }
  preview.BeginPreview(area,GUIStyle.none);
  try{preview.Render();}finally{preview.EndAndDrawPreview(area);}
 }
 void Run(Action action){try{action();}catch(Exception ex){message="操作失败，"+ex.Message;Debug.LogException(ex);}}
 void OnGUI(){
  EditorGUILayout.HelpBox("使用已构建角色的卡通材质副本，改动仅在本窗口有效。最终合成、场景光照与物理请在客户端验证。",MessageType.Info);
  EditorGUI.BeginChangeCheck();
  id=EditorGUILayout.TextField("角色编号",id);
  if(EditorGUI.EndChangeCheck()){Clear();message=null;}
  if(!System.Text.RegularExpressions.Regex.IsMatch(id??"",@"\A[A-Za-z][A-Za-z0-9]{1,29}\z")){GUILayout.Label("请填写有效角色编号");return;}
  using(new EditorGUILayout.HorizontalScope()){
   if(GUILayout.Button("载入或重置预览"))Run(()=>Load(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+id+"/Avatar.prefab")));
   if(GUILayout.Button("刷新模块列表")){modules=FoundationShader.Installed();index=0;}
  }
  if(FoundationShader.Active(id)){
   if(GUILayout.Button("校验已选模块并编译全部通道"))Run(()=>{FoundationShader.Prepare(id);message="全部着色通道校验通过，请重新构建以应用";});
  }else if(modules.Length>0){
   index=EditorGUILayout.Popup("独立着色模块",index,modules);
   if(GUILayout.Button("为该角色新建模块配置"))Run(()=>{
    var file=FoundationShader.Recipe(id);
    if(!Directory.Exists(Path.GetDirectoryName(file)))throw new InvalidDataException("请先创建角色配方");
    if(!EditorUtility.DisplayDialog("确认使用独立模块","将新建 "+file+"。不会覆盖已有配置。","创建","取消"))return;
    FoundationShader.Validate(id,modules[index]);
    using(var stream=new FileStream(file,FileMode.CreateNew))
    using(var writer=new StreamWriter(stream))writer.Write(JsonUtility.ToJson(new FoundationShader.Choice{module=modules[index]},true));
    AssetDatabase.Refresh();message="已新建配置，请重新构建";
   });
  }else EditorGUILayout.LabelField("尚无独立模块，可用「新建着色模块」工具生成");
  if(!string.IsNullOrEmpty(message))EditorGUILayout.HelpBox(message,MessageType.Info);
  if(!skin)return;
  var area=GUILayoutUtility.GetRect(64,Mathf.Clamp(position.height*.45f,100,600),GUILayout.ExpandWidth(true));
  if(Event.current.type==EventType.Repaint)Render(area);
  scroll=EditorGUILayout.BeginScrollView(scroll);
  WeatherEditor();
  yaw=EditorGUILayout.Slider("观察角度",yaw,-180,180);
  zoom=EditorGUILayout.Slider("缩放",zoom,.5f,3);
  rotate=EditorGUILayout.Toggle("自动环绕光照",rotate);
  angle=EditorGUILayout.Slider("光源方位",angle,-180,180);
  height=EditorGUILayout.Slider("光源仰角",height,-90,90);
  power=EditorGUILayout.Slider("光照强度",power,0,4);
  var mesh=skin.sharedMesh;
  if(mesh.blendShapeCount>0){
   var next=EditorGUILayout.IntSlider("表情序号",shape,0,mesh.blendShapeCount-1);
   if(next!=shape){skin.SetBlendShapeWeight(shape,0);shape=next;weight=0;}
   weight=EditorGUILayout.Slider("表情强度",weight,0,100);
   skin.SetBlendShapeWeight(shape,weight);GUILayout.Label(mesh.GetBlendShapeName(shape));
  }
  slot=EditorGUILayout.IntSlider("材质序号",slot,0,mats.Length-1);
  var mat=Current;var shader=mat.shader;
  GUILayout.Label(mat.name+" / "+shader.name);
  for(int i=0;i<ShaderUtil.GetPropertyCount(shader);i++){
   if(ShaderUtil.IsShaderPropertyHidden(shader,i))continue;
   string key=ShaderUtil.GetPropertyName(shader,i);
   var label=new GUIContent(CBLabels.Local(ShaderUtil.GetPropertyDescription(shader,i),"材质参数 "+(i+1)),key);
   switch(ShaderUtil.GetPropertyType(shader,i)){
    case ShaderUtil.ShaderPropertyType.Range:
     mat.SetFloat(key,EditorGUILayout.Slider(label,mat.GetFloat(key),ShaderUtil.GetRangeLimits(shader,i,1),ShaderUtil.GetRangeLimits(shader,i,2)));break;
    case ShaderUtil.ShaderPropertyType.Float:mat.SetFloat(key,EditorGUILayout.FloatField(label,mat.GetFloat(key)));break;
    case ShaderUtil.ShaderPropertyType.Color:mat.SetColor(key,EditorGUILayout.ColorField(label,mat.GetColor(key)));break;
    case ShaderUtil.ShaderPropertyType.Vector:mat.SetVector(key,EditorGUILayout.Vector4Field(label,mat.GetVector(key)));break;
   }
  }
  EditorGUILayout.EndScrollView();
 }
}
