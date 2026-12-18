using System;
using System.IO;
using UnityEngine;
namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 AssetBundle libraryAssets;
 LibraryBlur backdrop;
 bool blurFailed;
 int backdropFrame=-1;
 bool Editing=>wheel!=null&&wheel.open&&wheel.edit&&enabledSetting.Value&&painter!=null;
 void Background(Camera cam,RenderTexture resolved=null){
  if(!Editing||blurFailed||!cam||cam.cameraType!=CameraType.Game||cam.stereoEnabled)return;
  var main=SceneCamera;
  if(main&&main.isActiveAndEnabled){
   if(cam!=main)return;
   if(!resolved&&scaledHook&&HasScaledOutput(cam)){backdrop?.Detach();return;}
  }else if(cam.targetTexture||cam.rect!=new Rect(0,0,1,1)||cam.clearFlags==CameraClearFlags.Depth||cam.clearFlags==CameraClearFlags.Nothing)return;
  try{
   if(backdrop==null){
    if(!libraryAssets)libraryAssets=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),"characterbridge-library.bundle"));
    if(!libraryAssets)throw new FileNotFoundException("Missing characterbridge-library.bundle");
    backdrop=new LibraryBlur(libraryAssets.LoadAsset<Shader>("assets/libraryblur.shader"));
   }
   if(resolved)backdrop.Sample(resolved);
   else if(cam.rect==new Rect(0,0,1,1))backdrop.Attach(cam);
   else {backdrop.Detach();return;}
   backdropFrame=Time.frameCount;painter.Backdrop=backdrop.Image;
  }catch(Exception e){blurFailed=true;ClearBackground();Note(e);}
 }
 void ClearBackground(){
  if(painter!=null)painter.Backdrop=null;
  backdrop?.Clear();backdropFrame=-1;
 }
 void DisposeBackground(){
  ClearBackground();backdrop?.Dispose();backdrop=null;
  if(libraryAssets)libraryAssets.Unload(true);
  libraryAssets=null;blurFailed=false;
 }
}
}