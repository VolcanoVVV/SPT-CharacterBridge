using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

public sealed class CBWave25PackPreview:EditorWindow {
 [MenuItem("CharacterBridge/鸣潮 2.5 成品回读")]
 [MenuItem("CharacterBridge/终末地 2.5 成品回读")]
 [MenuItem("CharacterBridge/终末地 2.6 成品回读")]
 [MenuItem("CharacterBridge/终末地 2.7 成品回读")]
 [MenuItem("CharacterBridge/终末地 2.8 成品回读")]
 [MenuItem("CharacterBridge/终末地 3.0 成品回读")]
 [MenuItem("CharacterBridge/终末地 3.1 成品回读")]
 static void ShowPanel(){GetWindow<CBWave25PackPreview>("成品回读");}
 string source="",config="",message="";
 float turn=11,fov=20;
 bool close=true;
 Texture2D photo;
 void OnDisable(){if(photo)DestroyImmediate(photo);}
 void OnGUI(){
  EditorGUILayout.HelpBox("读取带独立渲染器的角色包，使用原包材质和 Bridge 摄影棚灯。模拟主界面透视与头部偏转，不包含游戏后处理、装备或动作。",MessageType.Info);
  if(GUILayout.Button("选择已构建的角色包")){
   string path=EditorUtility.OpenFilePanel("角色包",Environment.GetEnvironmentVariable("CB_GAME")??"","bundle");
   if(path.Length>0){source=path;message="";}
  }
  EditorGUILayout.LabelField("当前文件",Path.GetFileName(source));
  using(new EditorGUILayout.HorizontalScope()){
   if(GUILayout.Button("同步工坊配置"))config=EditorUtility.OpenFilePanel("选择 volcano.characterbridge.cfg",Environment.GetEnvironmentVariable("CB_GAME")??"","cfg");
   if(GUILayout.Button("使用包内默认值"))config="";
  }
  EditorGUILayout.LabelField("参数",config.Length>0?Path.GetFileName(config):"包内默认值");
  turn=EditorGUILayout.Slider("头部偏转",turn,-55,55);
  fov=EditorGUILayout.Slider("垂直视角",fov,8,65);
  close=EditorGUILayout.Toggle("近景",close);
  if(GUILayout.Button("重新读取并渲染")){
   try{
    var next=Read(source,config,turn,fov,close);
    if(photo)DestroyImmediate(photo);photo=next;
    message="已刷新。切换配置后请再点一次渲染。";
   }catch(Exception e){message=e.Message;Debug.LogException(e);}
  }
  EditorGUILayout.HelpBox(message,MessageType.None);
  if(photo){
   if(GUILayout.Button("导出 PNG")){
    var path=EditorUtility.SaveFilePanel("保存预览","","Portrait.png","png");
    if(path.Length>0)File.WriteAllBytes(path,photo.EncodeToPNG());
   }
   GUI.DrawTexture(GUILayoutUtility.GetRect(80,1300,80,1450,GUILayout.ExpandHeight(true)),photo,ScaleMode.ScaleToFit);
  }
 }
 public static Texture2D Read(string file,string cfg,float turn,float fov,bool close){
  if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("请退出播放模式后再用回读窗口");
  if(!File.Exists(file))throw new FileNotFoundException("请先选择角色包");
  var pack=AssetBundle.LoadFromFile(Path.GetFullPath(file));
  if(!pack)throw new InvalidDataException("无法加载角色包。请确认同名资源未被其他预览占用。");
  using(var state=new Portrait.WavePreviewState()){
   var scene=EditorSceneManager.NewPreviewScene();
   var old=RenderTexture.active;
   var rt=RenderTexture.GetTemporary(825,970,24,RenderTextureFormat.ARGB32);
   Camera camera=null;Portrait fx=null;PmxPlayer poses=null;
   try{
    var text=pack.LoadAllAssets<TextAsset>().Single(t=>t.name=="CharacterProfile");
    var id=JsonUtility.FromJson<Profile>(text.text).id;
    var profile=CharacterAsset.Read(pack,CharacterAsset.Key(id));
    var prefab=pack.LoadAllAssets<GameObject>().Single();
    var go=Object.Instantiate(prefab);go.SetActive(false);SceneManager.MoveGameObjectToScene(go,scene);
    go.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
    var skin=go.GetComponentInChildren<SkinnedMeshRenderer>(true);
    var shader=CharacterAsset.ResolveRenderer(profile,pack,null,skin);
    var replay=string.IsNullOrEmpty(cfg)?new CBWave25Preview():CBWave25Preview.Read(cfg,id);
    var eye=profile.art.role.gaze;
    Transform Find(params string[] options)=>skin.bones.FirstOrDefault(t=>t&&options.Contains(t.name));
    var head=Find(eye?.head,"head","Head","頭");
    if(head)head.rotation=Quaternion.AngleAxis(turn,skin.transform.up)*head.rotation;
    var l=Find(eye?.left,"eye_l","L_eye","LeftEye","左目");
    var r=Find(eye?.right,"eye_r","R_eye","RightEye","右目");
    var bounds=skin.sharedMesh.bounds;
    float height=bounds.size.y*skin.transform.lossyScale.y;
    var center=skin.transform.TransformPoint(bounds.center);
    if(close)center=l&&r?(l.position+r.position)*.5f-Vector3.up*.048f*height:center+Vector3.up*height*.32f;
    var camObject=new GameObject("Bridge portrait readback");
    SceneManager.MoveGameObjectToScene(camObject,scene);
    camera=camObject.AddComponent<Camera>();camera.enabled=false;camera.scene=scene;
    camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.151f,.205f,.27f);
    camera.allowHDR=false;camera.allowMSAA=false;camera.renderingPath=RenderingPath.DeferredShading;
    camera.targetTexture=rt;camera.fieldOfView=fov;camera.nearClipPlane=.02f;
    camera.transform.position=center+skin.transform.forward*(height*(close?.155f:.65f)/Mathf.Tan(fov*.5f*Mathf.Deg2Rad));
    camera.transform.LookAt(center);
    skin.updateWhenOffscreen=true;go.SetActive(true);skin.enabled=true;
    Portrait.SetLighting(replay.active?replay.rig:null);replay.ApplyLines();
    fx=new Portrait(profile,shader);fx.Configure(profile.art.gain);fx.Track(skin,null);fx.SetPreview(skin,true);
    fx.SetShadows(replay.shadow,replay.soft);
    foreach(var c in profile.art.role.controls)if((c.target=="vector"||c.target=="float")&&replay.overrides.TryGetValue(c.id,out var v))fx.SetControl(c,Mathf.Clamp(v,c.min,c.max));
    var pmx=profile.art.role.performance;
    if(pmx!=null&&replay.performance.Count>0){
     foreach(var item in replay.performance)pmx.Set(item.Key,item.Value);
     pmx.Set("fade",0);pmx.Set("blink",0);pmx.Set("breath",0);
     poses=new PmxPlayer(pmx,skin,fx){FocusScale=0};
     poses.Step(0);
    }
    if(!fx.Prepare(camera,0,0))throw new InvalidDataException("无法准备摄影棚");
    camera.Render();RenderTexture.active=rt;
    var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false){hideFlags=HideFlags.HideAndDontSave};
    image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
    return image;
   }finally{
    poses?.Dispose();fx?.Dispose();if(camera)camera.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
    EditorSceneManager.ClosePreviewScene(scene);pack.Unload(true);
   }
  }
 }
}
