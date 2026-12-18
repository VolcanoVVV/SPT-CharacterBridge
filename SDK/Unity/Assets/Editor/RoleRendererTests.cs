using System;
using System.IO;
using System.Linq;
using UnityEngine;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

public static class RoleRendererTests {
 static void Assert(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
 static AssetBundle Load(string path){
  var b=AssetBundle.LoadFromFile(Path.GetFullPath(path));
  Assert(b,"Missing bundle "+path);return b;
 }
 static void TestDistance(GameObject prefab,Profile p,Shader shader){
  var actor=Object.Instantiate(prefab);
  var camera=new GameObject("Distance check").AddComponent<Camera>();
  try{
   actor.SetActive(true);
   var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>(true);
   camera.enabled=false;camera.fieldOfView=60;camera.farClipPlane=180;
   using(var fx=new Portrait(p,shader)){
    fx.Track(skin,null);fx.SetPreview(skin,false);
    bool Draw(float distance){
     camera.transform.position=skin.bounds.center-Vector3.forward*distance;
     return fx.Prepare(camera,512,512);
    }
    Assert(Draw(3)&&Draw(62)&&!Draw(90)&&skin.enabled&&!skin.forceRenderingOff,"Distance transition");
    fx.DistanceLod=false;Assert(Draw(90),"Distance override");
    fx.DistanceLod=true;Assert(Draw(3),"Distance recovery");
   }
   Debug.Log("PF DISTANCE PASS");
  }finally{Object.DestroyImmediate(actor);Object.DestroyImmediate(camera.gameObject);}
 }
 public static void Run(){
  var localPath=Environment.GetEnvironmentVariable("CB_LOCAL_ROLE");
  var sharedPath=Environment.GetEnvironmentVariable("CB_FALLBACK");
  var legacyPath=Environment.GetEnvironmentVariable("CB_LEGACY_ROLE");
  foreach(bool localFirst in new[]{true,false}){
   AssetBundle local=null,legacy=null,shared=null;
   Shader Read(AssetBundle bundle,bool embedded){
    var prefab=bundle.LoadAllAssets<GameObject>().Single();
    var sm=prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
    var profile=CharacterAsset.Read(bundle,"characterbridge/"+Path.GetFileName(embedded?localPath:legacyPath));
    Assert(CharacterAsset.LocalRenderer(bundle)==embedded,"Unexpected source");
    var shader=CharacterAsset.ResolveRenderer(profile,bundle,shared,sm);
    if(embedded)TestDistance(prefab,profile,shader);
    using(var fx=new Portrait(profile,shader)){
     fx.Track(sm,null);
     Assert(fx.CanShadow,"Missing depth pass");
     if(embedded){
      var settings=profile.art.role;
      Assert(settings.gaze!=null&&settings.contacts!=null&&settings.outline!=null,"Incomplete role settings");
      Assert(new CameraGaze(sm,settings.gaze).Ready,"Gaze mapping");
      Assert(fx.InkPixels==settings.outline.width,"Default width mismatch");
      var changed=RoleSettings.Parse(JsonUtility.ToJson(settings));
      changed.outline.width=1.75f;
      profile.art.role=RoleSettings.Parse(JsonUtility.ToJson(changed));
      using(var other=new Portrait(profile,shader))Assert(other.InkPixels==1.75f,"Asset width override");
      changed.outline.width=-1;
      bool rejected=false;
      try{RoleSettings.Parse(JsonUtility.ToJson(changed));}catch(InvalidDataException){rejected=true;}
      Assert(rejected,"Invalid settings accepted");
     }else Assert(fx.InkPixels==0&&profile.art.role==null,"Legacy bleed");
    }
    return shader;
   }
   try{
    if(localFirst){local=Load(localPath);Read(local,true);}
    legacy=Load(legacyPath);shared=Load(sharedPath);
    var common=Read(legacy,false);
    if(!localFirst)local=Load(localPath);
    var own=Read(local,true);
    Assert(own!=common&&Read(legacy,false)==common,"Shader cross binding");
    Debug.Log("PF MIXED localFirst="+localFirst+" local="+own.name+" shared="+common.name);
   }finally{
    if(local)local.Unload(true);if(legacy)legacy.Unload(true);if(shared)shared.Unload(true);
   }
  }
  Debug.Log("PF ROLE TEST PASS");
 }
}
