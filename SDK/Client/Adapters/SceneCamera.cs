using System;
using BepInEx.Configuration;
using UnityEngine;

namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 AssetBundle sceneBundle;
 ConfigEntry<bool> sensorLighting;
 void SetupSceneReceiver(){
  sensorLighting=General("环境光照","跟随夜视与热成像",true,new ConfigDescription(
   "按当前相机识别设备。夜视保留游戏滤镜，热成像使用游戏的原生调色板。"));
  try{
   using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("CharacterBridge.Scene.bundle")
    ??throw new System.IO.FileNotFoundException("CharacterBridge.Scene.bundle");
   using var bytes=new System.IO.MemoryStream();stream.CopyTo(bytes);
   sceneBundle=AssetBundle.LoadFromMemory(bytes.ToArray());
   if(!sceneBundle)throw new InvalidOperationException("scene resource");
   var shader=sceneBundle.LoadAsset<Shader>("assets/scenereceiver.shader");
   if(!shader)throw new InvalidOperationException("scene shader");
   Portrait.SetSceneReceiver(shader);
   Logger.LogInfo("Scene receiver ready / four lights / native sensor input");
  }catch(Exception e){Logger.LogWarning("Scene receiver unavailable. Using original lighting. "+e.Message);}
 }
 void ReleaseSceneReceiver(){
  Portrait.SetSceneReceiver(null);
  if(sceneBundle)sceneBundle.Unload(true);
  sceneBundle=null;
 }
 Portrait.Vision CameraVision(Camera cam){
  if(!sensorLighting.Value||cam.cameraType!=CameraType.Game)return Portrait.Vision.Visible;
  // A magnified sight can render in a different mode from the eye camera
  // within the same frame. Do not read another camera's shader globals.
  if(cam.TryGetComponent<ThermalVision>(out var thermal)&&thermal.isActiveAndEnabled&&thermal.On)
   return Portrait.Vision.Thermal;
  if(cam.TryGetComponent<BSG.CameraEffects.NightVision>(out var night)&&night.isActiveAndEnabled&&night.On)
   return Portrait.Vision.Night;
  return Portrait.Vision.Visible;
 }
}
}
