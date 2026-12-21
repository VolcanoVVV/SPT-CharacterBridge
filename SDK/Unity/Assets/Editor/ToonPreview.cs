using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

public sealed class ToonPreview:EditorWindow {
 static CharacterRecipe ActiveRecipe(){
  if(Selection.activeObject is CharacterRecipe selected)return selected;
  var ids=AssetDatabase.FindAssets("t:CharacterRecipe");
  if(ids.Length!=1)throw new InvalidOperationException("请先选择角色配方 Recipe.asset。");
  return AssetDatabase.LoadAssetAtPath<CharacterRecipe>(AssetDatabase.GUIDToAssetPath(ids[0]));
 }
 CharacterRecipe recipe;
 Texture2D dry,rain;
 CharacterRecipe fitting;
 public static void TryHybrid(HybridPalette p){
  var w=GetWindow<ToonPreview>("角色预览");
  w.ReleaseFitting();
  w.recipe=w.fitting=Instantiate(ActiveRecipe());
  w.fitting.hideFlags=HideFlags.HideAndDontSave;
  var slot=w.recipe.surfaces[0];
  slot.hybrid=p;slot.surfaceMix=.78f;slot.surfaceID=-1;slot.longStreaks=1;
  w.crop=2;w.yaw=0;w.minSize=new Vector2(720,430);w.Show();w.RefreshPair();
 }
 public static void TryOn(HosieryPreset swatch){
  var source=ActiveRecipe();
  if(!source || source.baseFabricSlot<0)throw new InvalidOperationException("请先构建包含织物槽位的角色配方。");
  var w=GetWindow<ToonPreview>("角色预览");
  w.ReleaseFitting();
  w.recipe=w.fitting=Instantiate(source);
  w.fitting.hideFlags=HideFlags.HideAndDontSave;
  var body=w.recipe.surfaces[source.baseFabricSlot];
  body.stockings=swatch;
  body.stockingFit=HosieryFit.BindCylinder();
  w.crop=swatch.backSeam?3:4;
  w.yaw=swatch.backSeam?180:0;
  w.minSize=new Vector2(620,430);w.Show();w.RefreshPair();
 }
 void ReleaseFitting(){
  if(fitting)DestroyImmediate(fitting);
  fitting=null;
 }
 float yaw;
 int crop,rainLevel=100;
 bool CompareEyes=>crop==7||crop==8;
 bool CastTest=>crop==9;
 float shadow=.31f,softness=.56f,lightX=.26f,lightY=.4f;
 float levelA,levelB,clock=2;
 public static void Open(CharacterRecipe r){
  var w=GetWindow<ToonPreview>("角色预览");w.ReleaseFitting();w.recipe=r;w.minSize=new Vector2(620,430);w.Show();w.RefreshPair();
 }
 void OnDisable(){Clear();ReleaseFitting();}
 void Clear(){if(dry)DestroyImmediate(dry);if(rain)DestroyImmediate(rain);}
 void RefreshPair(){
  Clear();
  if(!recipe)return;
  try{
   if(CastTest){
    var direction=new Vector3(lightX,lightY,1);
    dry=Render(recipe,yaw,crop,0,shadow:0,light:direction);
    rain=Render(recipe,yaw,crop,0,shadow:shadow,light:direction,softness:softness);
    Repaint();return;
   }
   dry=Render(recipe,yaw,crop,0,optics:!CompareEyes);
   rain=CompareEyes?Render(recipe,yaw,crop,0):Render(recipe,yaw,crop,rainLevel,levelA,levelB,clock);
  }
  catch(Exception e){Debug.LogException(e);ShowNotification(new GUIContent("请先构建一次角色包，检查 Console"));}Repaint();
 }
 void OnGUI(){
  if(!recipe){EditorGUILayout.HelpBox("请从角色配方打开预览。",MessageType.Info);return;}
  using(new EditorGUILayout.HorizontalScope()){
   var labels=recipe.surfaces.Any(x=>x.eyeOptics)?new[]{"全身","面部","衣物","腿部","膝部","鞋","肩","双眼","虹膜","刘海投影","雨滴微距","鞋面微距"}:new[]{"全身","面部","衣物","腿部","膝部","鞋","肩"};
   int next=GUILayout.Toolbar(Mathf.Min(crop,labels.Length-1),labels);
   if(crop!=next){crop=next;RefreshPair();}
   if(GUILayout.Button("刷新对照"))RefreshPair();
  }
  yaw=EditorGUILayout.Slider("环绕角度",yaw,-180,180);
  if(CastTest){
   lightX=EditorGUILayout.Slider("光源左右",lightX,-2,2);
   lightY=EditorGUILayout.Slider("光源高度",lightY,0,2);
   shadow=EditorGUILayout.Slider("自阴影强度",shadow,0,.7f);
   softness=EditorGUILayout.Slider("柔和度",softness,0,1);
  }else using(new EditorGUI.DisabledScope(CompareEyes)){
  rainLevel=EditorGUILayout.IntSlider("全身湿润 (%)",rainLevel,0,100);
  levelA=EditorGUILayout.Slider("负 X 侧水深 (m)",levelA,0,1.8f);
  levelB=EditorGUILayout.Slider("正 X 侧水深 (m)",levelB,0,1.8f);
  clock=EditorGUILayout.Slider("水珠时间 (s)",clock,0,30);
  }
  EditorGUILayout.LabelField("修改配方或角度后点击刷新。使用上次构建的网格和当前材质参数。",EditorStyles.miniLabel);
  if(!dry||!rain)return;
  float w=(position.width-20)*.5f,h=position.height-185;
  GUI.Label(new Rect(8,155,w,20),CastTest?"关闭自阴影":CompareEyes?"原始眼睛":"干燥",EditorStyles.centeredGreyMiniLabel);
  GUI.Label(new Rect(w+12,155,w,20),CastTest?"开启自阴影":CompareEyes?"当前眼部材质":"湿润 / 涉水",EditorStyles.centeredGreyMiniLabel);
  GUI.DrawTexture(new Rect(8,175,w,h),dry,ScaleMode.ScaleToFit);
  GUI.DrawTexture(new Rect(w+12,175,w,h),rain,ScaleMode.ScaleToFit);
 }
 // Match the runtime defaults with camera-local material copies. The host scene is untouched.
 internal static void Trial(Material m,int fixture,LightingRig rig,Vector3 axis){
  bool studio=fixture==4,day=fixture==5,room=fixture==6;
  m.SetVector("_CBRigAxis",new Vector4(axis.x,axis.y,axis.z,studio?1:0));
  if(studio){
   m.SetVector("_CBRigCurve",new Vector4(rig.studioGain,rig.fill,rig.key,rig.rim));
   return;
  }
  const float mix=.72f;
  m.SetVector("_CBLampTest",new Vector4(0,0,0,mix));
  m.SetVector("_CBTestSky",day?new Vector4(.43f,.49f,.59f,0):room?new Vector4(.12f,.14f,.17f,0):new Vector4(.06f,.08f,.13f,0));
  m.SetVector("_CBTestFloor",day?new Vector4(.16f,.14f,.16f,0):new Vector4(.04f,.04f,.06f,0));
  m.SetVector("_CBTestSun",new Vector4(1,1,1,day?1:.12f));
  m.SetVector("_CBRigCurve",new Vector4(Mathf.Lerp(1,day?rig.dayGain:rig.shadeGain,mix),
    day?0:mix*rig.bounce,0,day?mix*rig.dayEdge:0));
 }
 public static Texture2D Render(CharacterRecipe recipe,float yaw,int crop,int wet,float a=0,float b=0,float clock=2,bool detail=true,bool optics=true,float blink=0,Mesh testMesh=null,float shadow=.31f,Vector3 light=default,float softness=.56f,Action<SkinnedMeshRenderer> pose=null,RenderingPath path=RenderingPath.Forward,float panPixels=0,CBStyleProfile studio=null,int testLight=0,VeilSetup veil=null,CBWave25Preview wave=null){
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Output/"+recipe.rig.id+"/Avatar.prefab");
  if(!prefab)throw new Exception("找不到角色预制体，请先构建角色。");
  var scene=EditorSceneManager.NewPreviewScene();var old=RenderTexture.active;
  int width=crop>=7?1024:512,height=crop==7?480:crop==9?1024:704;
  var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);
  var waveState=wave!=null?new Portrait.WavePreviewState():null;
  bool priorGuide=recipe.rig.bakedContour;
  Material[] mats=null;Portrait fx=null;Camera cam=null;Mesh previewMesh=null;Texture2D surfaceLookup=null;
  try{
   var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
   var sm=go.GetComponentInChildren<SkinnedMeshRenderer>(true);
   if(testMesh)sm.sharedMesh=testMesh;
   if(sm.sharedMesh.isReadable&&!sm.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord6)){
    previewMesh=Instantiate(sm.sharedMesh);
    RainShelter.Bake(previewMesh);
    sm.sharedMesh=previewMesh;
   }
   var source=sm.sharedMaterials;
   mats=source.Select(m=>new Material(m){hideFlags=HideFlags.HideAndDontSave}).ToArray();
   var fabric=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Output/"+recipe.rig.id+"/Fabric.asset");
   for(int j=0;j<mats.Length;j++){
    var f=recipe.surfaces[j];

    f.Apply(mats[j],j==recipe.baseFabricSlot?fabric:null);
    // Rain.Apply resets culling, blend mode and queue. Match the final PMX build order.
    PmxSurface.RestorePreview(source[j],mats[j]);
    if(wet==0&&mats[j].HasProperty("_RainAmount"))mats[j].SetFloat("_RainAmount",0);
    if(!optics&&mats[j].HasProperty("_CBEye"))mats[j].SetVector("_CBEye",Vector4.zero);
    if(!detail)mats[j].SetVector("_CBWater",Vector4.zero);
   }
   if(studio){
    CBStyleCompiler.Validate(studio,recipe.surfaces.Select(s=>s.slot).ToArray());
    if(!previewMesh)previewMesh=Instantiate(sm.sharedMesh);
    sm.sharedMesh=previewMesh;
    recipe.rig.bakedContour=CBOutlineBake.Bake(previewMesh,recipe.surfaces.Select(s=>s.slot).ToArray(),studio,priorGuide);
    var pen=AssetDatabase.LoadAssetAtPath<Shader>("Assets/EdgeResolve.shader");
    if(!pen||ShaderUtil.ShaderHasError(pen))throw new Exception("通用描线着色器导入失败，请查看控制台。");
    Portrait.SetFoldStyle(.69f,1.45f,0);Portrait.SetInkResponse(.82f,.68f);
    Portrait.SetContour(pen,new Color(.57f,.425f,.53f,1),.9f,1.15f,false);
    var toon=CBStyleCompiler.LoadDraft("Toon",studio.style);
    for(int j=0;j<mats.Length;j++){
     mats[j].shader=toon;
     CBStyleCompiler.Apply(mats[j],studio,j);
     if(studio.style.sceneLight&&testLight>=1&&testLight<=3){
      var box=sm.sharedMesh.bounds;
      var pos=sm.transform.TransformPoint(box.center+box.size.y*new Vector3(testLight==1?.46f:-.46f,.39f,.265f));
      mats[j].SetVector("_CBLampTest",new Vector4(pos.x,pos.y,pos.z,.72f));
      mats[j].SetVector("_CBLampColor",testLight==3?new Vector4(.32f,.66f,1,2.584f):new Vector4(1,.44f,.20f,2.584f));
     }
    }
    if(wet>0&&CBRenderModules.Resolve(studio.style).Dynamic)
     surfaceLookup=RainSurfaceAnchors.Preview(previewMesh,mats);
   }else if(mats.Length>0&&mats[0].HasProperty("_CBLightShape")){
    CBStyleCompiler.ApplyBuild(recipe.rig.id,mats,recipe.surfaces.Select(s=>s.slot).ToArray());
   }
   CBStyleCompiler.FitWave(recipe.rig.id,sm,mats);
   for(int j=0;j<mats.Length;j++){
    var f=recipe.surfaces[j];
    f.rain.ApplyActor(mats[j],f.slot);
   }
   if(veil==null)veil=VeilSetup.ForModel(recipe.rig.id,recipe.surfaces.Select(x=>x.slot).ToArray(),mats);
   if(veil!=null){
    if(veil.enabled)veil.Apply(recipe.surfaces.Select(x=>x.slot).ToArray(),mats,false,sm.sharedMesh);
    else foreach(var m in mats)if(m.HasProperty("_CBFeatureRole"))m.SetFloat("_CBFeatureRole",0);
   }
   if(wave!=null){
    wave.Controls(mats,recipe.rig.id);
    shadow=wave.shadow;softness=wave.soft;
    if(!wave.active&&testLight>=4)testLight=0;
    var head=sm.bones.FirstOrDefault(t=>t&&(t.name=="head"||t.name=="Head"||t.name=="頭"||t.name==recipe.rig.art?.role?.gaze?.head));
    if(head)head.rotation=Quaternion.AngleAxis(wave.headTurn,sm.transform.up)*head.rotation;
   }
   sm.sharedMaterials=mats;go.SetActive(true);
   if(blink>0)foreach(var key in recipe.rig.blinkKeys){
    int index=sm.sharedMesh.GetBlendShapeIndex(key);
    if(index>=0)sm.SetBlendShapeWeight(index,blink);
   }
   pose?.Invoke(sm);
   var cameraObject=new GameObject("Portrait inspection");
   SceneManager.MoveGameObjectToScene(cameraObject,scene);
   cam=cameraObject.AddComponent<Camera>();cam.enabled=false;cam.scene=scene;
   cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.042f,.08f,.14f);
   cam.targetTexture=rt;cam.allowMSAA=false;cam.allowHDR=false;
   cam.renderingPath=path;
   var bounds=sm.sharedMesh.bounds;
   var focus=bounds.center;focus.y=bounds.min.y+bounds.size.y*new[]{.5f,.86f,.61f,.255f,.32f,.088f,.765f,.86f,.86f,.86f,.32f,.031f}[crop];
   var dist=bounds.size.y*new[]{1.14f,.38f,.61f,.61f,.245f,.20f,.216f,.1f,.1f,.1f,.068f,.061f}[crop];
   if(crop==6)focus.x=-.124f;
   if(crop==5)focus.x=-.15f;
   if(crop==10)focus.x=-.125f;
   else if(crop==11)focus.x=-.158f;
   else if(crop>=7){
    focus=new Vector3(crop==8?.038f:0,crop==9?1.55f:1.535f,.043f);
    dist=crop==9?.255f:crop==7?.075f:.043f;
   }
   if(crop==7&&veil!=null&&veil.enabled){
    // Frame eye bones in the actual character rig instead of assuming a fixed height.
    var gazePath=RoleSettings.PathFor(recipe.rig.id);
    var gaze=File.Exists(gazePath)?RoleSettings.Parse(File.ReadAllText(gazePath)).gaze:null;
    var bones=sm.bones;
    var l=bones.FirstOrDefault(t=>t&&(gaze!=null?t.name==gaze.left:t.name=="eye_l"||t.name=="L_eye"||t.name=="LeftEye"||t.name=="Eye.L"));
    var r=bones.FirstOrDefault(t=>t&&(gaze!=null?t.name==gaze.right:t.name=="eye_r"||t.name=="R_eye"||t.name=="RightEye"||t.name=="Eye.R"));
    if(l&&r&&Vector3.Distance(l.position,r.position)>.001f){
     focus=(l.position+r.position)*.5f+Vector3.up*.006f;
     dist=Vector3.Distance(l.position,r.position)*1.5f;
    }
   }
   cam.orthographic=true;cam.orthographicSize=dist*.5f;
   cam.transform.position=focus+Quaternion.Euler(0,yaw,0)*Vector3.forward*(3*bounds.size.y);
   if(wave!=null&&wave.camera){
    cam.orthographic=false;cam.fieldOfView=wave.fov;
    float d=dist*.5f/Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad);
    cam.nearClipPlane=Mathf.Min(.03f,d*.05f);
    cam.transform.position=focus+Quaternion.Euler(0,yaw,0)*Vector3.forward*d;
   }
   cam.transform.LookAt(focus);
   cam.transform.position+=cam.transform.right*(dist*panPixels/height);
   var own="Assets/Recipes/"+recipe.rig.id+"/Private/Portrait.shader";
   fx=new Portrait(recipe.rig,AssetDatabase.LoadAssetAtPath<Shader>(CBStyleCompiler.PortraitPath(File.Exists(own)?own:"Assets/Portrait.shader",mats[0])));
   if(studio&&testLight>=4&&testLight<=7){
    var rig=wave?.rig??new LightingRig();
    light=testLight==4?rig.StudioAxis(cam):new Vector3(.44f,.72f,.54f).normalized;
    if(testLight==4)shadow*=rig.shadow;
    else if(testLight==6)shadow*=.52f;
    foreach(var m in mats){Trial(m,testLight,rig,light);wave?.Scene(m,testLight,light);}
   }
   if(wave!=null)wave.ApplyLines();
   fx.SetShadows(shadow,softness,light.sqrMagnitude>0?light:new Vector3(.26f,.40f,1));
   fx.Configure(recipe.style.gain,1);fx.Track(sm,null);if(studio)fx.SetPreview(sm,true);fx.Weather(wet,0);
   WetFoot Foot(float depth){
    var f=new WetFoot();f.Step(depth>0?bounds.min.y+depth:WetFoot.Dry,depth,0);return f;
   }
   fx.Contact(sm,Foot(a),Foot(b),clock);
   if(!fx.Prepare(cam,0,0))throw new Exception("预览相机类型不受支持 "+cam.cameraType);
   cam.Render();RenderTexture.active=rt;
   var output=new Texture2D(width,height,TextureFormat.RGB24,false){hideFlags=HideFlags.HideAndDontSave};
   output.ReadPixels(new Rect(0,0,width,height),0,0);output.Apply();return output;
  }finally{
   waveState?.Dispose();
   if(studio){Portrait.SetContour(null,Color.white,0,0,false);recipe.rig.bakedContour=priorGuide;}
   fx?.Dispose();if(cam)cam.targetTexture=null;
   RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
   EditorSceneManager.ClosePreviewScene(scene);
   if(surfaceLookup)Object.DestroyImmediate(surfaceLookup);
   if(previewMesh)Object.DestroyImmediate(previewMesh);
   if(mats!=null)foreach(var m in mats)if(m)Object.DestroyImmediate(m);
  }
 }
 public static void Check(){
  Directory.CreateDirectory("../Research051");
  var r=ActiveRecipe();
  var a=Render(r,12,0,0);var b=Render(r,12,0,100);
  try{
   File.WriteAllBytes("../Research051/DryAngled.png",a.EncodeToPNG());File.WriteAllBytes("../Research051/Wet.png",b.EncodeToPNG());
   var x=a.GetPixels32();var y=b.GetPixels32();
   int changed=0,pink=0;
   for(int i=0;i<x.Length;i++){
    if(x[i].r>220&&x[i].b>220&&x[i].g<20)pink++;
    if(Math.Abs(x[i].r-y[i].r)+Math.Abs(x[i].g-y[i].g)+Math.Abs(x[i].b-y[i].b)>6)changed++;
   }
   Debug.Log("PF PREVIEW dry-wet pixels="+changed+" pink="+pink);
   if(changed<1500||pink>0)throw new Exception("预览对照检查失败");
  }finally{DestroyImmediate(a);DestroyImmediate(b);}
 }
}
