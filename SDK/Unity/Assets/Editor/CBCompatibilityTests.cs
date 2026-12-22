using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using CharacterBridge;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

// Tests installed package bytes directly. Do not rebuild the fixtures with the new exporter.
public static class CBCompatibilityTests {
 static void Require(bool ok,string s){if(!ok)throw new InvalidDataException(s);}
 public static void Contracts(){
  var sample=PackageContract.Create("Example",new[]{"Portrait"});
  PackageContract RoundTrip()=>PackageContract.Parse(JsonUtility.ToJson(sample),"Example");
  void Reject(string code,Action mutate){
   sample=PackageContract.Create("Example",new[]{"Portrait"});mutate();
   try{RoundTrip();}catch(InvalidDataException e)when(e.Message.StartsWith(code,StringComparison.Ordinal)){return;}
   throw new Exception("Expected "+code);
  }
  sample.optionalFeatures=new[]{"FutureSurface"};
  Require(RoundTrip().unavailable.Single()=="FutureSurface","optional feature");
  Reject("CB102",()=>sample.id="Wrong");
  Reject("CB103",()=>sample.packageFormat=9);
  Reject("CB104",()=>sample.minimumClient="99.0.0");
  Reject("CB105",()=>sample.renderApi=3);
  Reject("CB106",()=>sample.optionalFeatures=new[]{"Portrait"});
  Reject("CB107",()=>sample.requiredFeatures=new[]{"FutureSurface"});
  Reject("CB114",()=>sample.vertexLayout="Other");
  Debug.Log("CONTRACT PASS");
 }
 public static void Run(){
  Contracts();
  var game=Environment.GetEnvironmentVariable("CB_GAME");
  string mods=Path.Combine(game,"SPT_Runtime/user/mods");
  var shared=AssetBundle.LoadFromFile(Path.Combine(game,"BepInEx/plugins/CharacterBridge/characterbridge-render.bundle"));
  var roles=Path.Combine(mods,"CharacterBridge.Server/Roles");
  var roots=Directory.GetDirectories(mods).Concat(Directory.Exists(roles)?Directory.GetDirectories(roles):Array.Empty<string>());
  var paths=roots.Select(root=>Path.Combine(root,"bundles/characterbridge")).Where(Directory.Exists)
    .SelectMany(folder=>Directory.GetFiles(folder,"*.bundle")).OrderBy(x=>x).ToArray();
  Require(paths.Length>0,"No fixtures");
  var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var selectors=new HashSet<string>(StringComparer.Ordinal);
  var first=new HashSet<string>(StringComparer.Ordinal);
  var labels=new HashSet<string>(StringComparer.Ordinal);
  var sun=new GameObject("Test Sun").AddComponent<Light>();sun.type=LightType.Directional;
  RenderSettings.sun=sun;sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.45f,-.7f,-.5f));
  try{
   foreach(string file in paths){
    string key="characterbridge/"+Path.GetFileName(file);
    var bundle=AssetBundle.LoadFromFile(file);Require(bundle,"Load "+key);
    GameObject go=null;
    try{
     var p=CharacterAsset.Read(bundle,key);
     Require(names.Add(p.id)&&first.Add(p.firstPerson)&&p.selectors.All(selectors.Add),"Duplicate selector "+key);
     Require(p.art.role==null||labels.Add(p.art.role.label),"Duplicate label "+key);
     Library.Legacy(p,ClipData.Load(bundle));
     go=Object.Instantiate(bundle.LoadAllAssets<GameObject>().Single());go.SetActive(true);
     var skin=go.GetComponentInChildren<SkinnedMeshRenderer>(true);
     var shader=CharacterAsset.ResolveRenderer(p,bundle,shared,skin);
     var mat=new Material(shader);
     bool stable=mat.GetTag("CBRest",false)=="Color32F";
     Object.DestroyImmediate(mat);
     bool uv=skin.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord4);
     bool initial=skin.skinnedMotionVectors;
     foreach(bool state in new[]{true,false}){
      skin.skinnedMotionVectors=state;
      using(var second=new Portrait(p,shader)){
       using(var fx=new Portrait(p,shader)){
        fx.Track(skin,null);fx.Track(skin,null);second.Track(skin,null);
        Require(skin.skinnedMotionVectors==(state&&(stable||!uv)),"active "+key);
       }
       Require(skin.skinnedMotionVectors==(state&&(stable||!uv)),"early restore "+key);
      }
      Require(skin.skinnedMotionVectors==state,"restore "+key);
     }
     skin.skinnedMotionVectors=initial;
     Draw(p,skin,shader);
     // Exercise the current envelope over the same untouched asset in memory.
     var saved=p.package;
     var next=PackageContract.Create(p.id,stable?new[]{"Portrait","RestV2"}:new[]{"Portrait"});
     p.package=PackageContract.Parse(JsonUtility.ToJson(next),p.id);
     CharacterAsset.ResolveRenderer(p,bundle,shared,skin);
     p.package=saved;
     Debug.Log($"ROLE PASS {p.id} format={saved.packageFormat} api={p.renderApi} stable={stable}");
    }finally{if(go)Object.DestroyImmediate(go);bundle.Unload(true);}
   }
  }finally{Object.DestroyImmediate(sun.gameObject);if(shared)shared.Unload(true);}
  Debug.Log("COMPATIBILITY PASS "+names.Count);
 }
 static void Draw(Profile p,SkinnedMeshRenderer skin,Shader shader){
  const int size=320;
  skin.enabled=true;skin.updateWhenOffscreen=true;
  var cam=new GameObject("Camera_inventory").AddComponent<Camera>();
  cam.enabled=false;cam.allowHDR=true;cam.allowMSAA=false;cam.useOcclusionCulling=false;
  cam.fieldOfView=38;cam.nearClipPlane=.03f;cam.renderingPath=RenderingPath.DeferredShading;
  cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.34f,.43f,.51f);
  var target=new RenderTexture(size,size,24,RenderTextureFormat.ARGBHalf);target.Create();
  var save=RenderTexture.active;cam.targetTexture=target;
  var tex=new Texture2D(size,size,TextureFormat.RGBA32,false);
  try{
   using var fx=new Portrait(p,shader);
   fx.SetCompositeContract(0);fx.Track(skin,null);fx.SetPreview(skin,true);fx.Configure(p.art.gain,1);fx.SetShadows(.31f,.56f);
   using var performer=p.art.role?.performance==null?null:new PmxPlayer(p.art.role.performance,skin,fx);
   performer?.Step(0);
   var center=skin.transform.TransformPoint(skin.sharedMesh.bounds.center);
   cam.transform.position=center+new Vector3(0,.05f,Mathf.Max(2,skin.sharedMesh.bounds.size.y*1.75f));cam.transform.LookAt(center);
   Require(fx.PrepareBatched(cam,size,size,new Portrait.Batch()),fx.Status);
   cam.Render();Require(fx.CompositeTo(cam,target,size,size),fx.Status);
   RenderTexture.active=target;tex.ReadPixels(new Rect(0,0,size,size),0,0,false);tex.Apply();
   var pixels=tex.GetPixels32();
   Require(pixels.Count(v=>!v.Equals(pixels[0])&&v.r+v.g+v.b>24)>500,"blank "+p.id);
   Require(pixels.Count(v=>v.r>245&&v.b>245&&v.g<8)<100,"shader failure "+p.id);
   Directory.CreateDirectory("../Regression");
   File.WriteAllBytes("../Regression/"+p.id+".png",tex.EncodeToPNG());
  }finally{
   RenderTexture.active=save;cam.targetTexture=null;target.Release();
   Object.DestroyImmediate(target);Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(tex);
  }
 }
}
