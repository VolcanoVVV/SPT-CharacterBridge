using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;

public static class Starter {
 [MenuItem("CharacterBridge/构建并回读验证")]
 public static void Build(){
  AssetDatabase.Refresh();
  CBStarRailStudio.Ensure();
  CBHonkai3Studio.Ensure();
  StarterHost.Run();
  BuildBridge.ModelOnly();
  var id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  PackExporter.WriteZip(id,"../Build/"+id+"-Server.zip",true);
  Validate();
 }
 static void ValidateMaterials(SkinnedMeshRenderer skin,Shader portrait,string id){
  var source=JsonUtility.FromJson<StarterHost.Source>(File.ReadAllText("../Input/"+id+"/source.json"));
  var mats=skin.sharedMaterials;
  if(source.materials.Length!=mats.Length)throw new Exception("PMX 材质数量已变，请重新扫描");
  int count=0;
  for(int i=0;i<mats.Length;i++){
   var s=source.materials[i].mmd;
   if(s==null||string.IsNullOrEmpty(s.mode)||s.mode=="Legacy")continue;
   var m=mats[i];
   var overlay=new Material(portrait);
   try{
    overlay.CopyPropertiesFromMaterial(m);
    var packed=m.GetVector("_CBMmd");
    bool blend=packed.x>=3;
    if(!overlay.HasProperty("_CBMmd")||overlay.GetVector("_CBMmd")!=packed||
       packed.x!=Array.IndexOf(new[]{"Legacy","Opaque","Cutout","Transparent","TransparentPlastic","Glass","SheerFabric"},s.mode)||
       Mathf.Abs(packed.y-s.opacity)>.0001f||Mathf.Abs(packed.z-s.cutoff)>.0001f||
       (packed.w>.5f)!=s.textureAlpha||(m.GetFloat("_CBRainCull")==0)!=s.doubleSided||
       (m.GetFloat("_CBRainZWrite")==0)!=blend||(m.GetFloat("_RainMaterial")==6)!=blend||
       (blend&&(m.renderQueue!=3000||overlay.FindPass("GlassPortrait")<0||overlay.FindPass("GlassPortraitBack")<0)))
     throw new Exception("PMX 表面材质不匹配，位置 "+m.name);
    count++;
   }finally{Object.DestroyImmediate(overlay);}
  }
  Debug.Log("KIT PMX verified "+count+" slots");
 }
 [Serializable] sealed class VeilSource {public VeilSlot[] materials=Array.Empty<VeilSlot>();}
 [Serializable] sealed class VeilSlot {public string name="";}
 public static void Validate(){
  string id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
  ValidateRole(id);
 }
 static GameObject ReadPrefab(AssetBundle bundle,string label){
  if(!bundle)throw new InvalidDataException("Cannot open bundle "+label);
  var prefab=bundle.LoadAllAssets<GameObject>().Single();
  foreach(var node in prefab.GetComponentsInChildren<Transform>(true)){
   if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject)!=0)
    throw new InvalidDataException("Missing script in "+label+" / "+node.name);
  }
  return prefab;
 }
 internal static void ValidateRole(string id){
  var shared=AssetBundle.LoadFromFile(Path.GetFullPath(BuildBridge.Stage+"characterbridge-render.bundle"));
  var pack=AssetBundle.LoadFromFile(Path.GetFullPath(PackExporter.AssetPath(id)));
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));
  Debug.Log("KIT CONTRACT "+id+" format="+p.package.packageFormat+" renderer="+p.renderApi);
  var prefab=ReadPrefab(pack,id);
  var paths=File.ReadAllLines("../Author/upper.paths");
  var root=new GameObject("test");
  var bones=paths.Select(x=>new GameObject(x.Split('/').Last()).transform).ToArray();
  var parts=new List<SkinnedMeshRenderer>();var sources=new List<AssetBundle>();
  foreach(var part in new[]{"head","top","bottom"}){
   var bundle=AssetBundle.LoadFromFile(Path.GetFullPath("../ServerStage/SPT_Runtime/user/mods/Volcano-"+id+"/bundles/volcano_"+id.ToLowerInvariant()+"/"+part+".bundle"));
   sources.Add(bundle);var orig=ReadPrefab(bundle,id+"/"+part).GetComponentInChildren<SkinnedMeshRenderer>(true);
   var sm=new GameObject(part).AddComponent<SkinnedMeshRenderer>();sm.sharedMesh=orig.sharedMesh;sm.bones=bones;sm.rootBone=bones[0];sm.sharedMaterials=orig.sharedMaterials;parts.Add(sm);
  }
  var hands=AssetBundle.LoadFromFile(Path.GetFullPath("../ServerStage/SPT_Runtime/user/mods/Volcano-"+id+"/bundles/volcano_"+id.ToLowerInvariant()+"/hands.bundle"));
  sources.Add(hands);
  var handMesh=ReadPrefab(hands,id+"/hands").GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
  if(!handMesh||handMesh.name!=p.firstPerson)throw new InvalidDataException("First-person host mismatch "+id);
  Debug.Log("KIT HOST PASS "+id+" hands="+handMesh.name+" rest="+(handMesh.GetBlendShapeIndex("PMX_Rest")>=0));
  var bind=parts[0].sharedMesh.bindposes;
  for(int i=0;i<bones.Length;i++){
   var m=bind[i].inverse;bones[i].SetParent(root.transform,false);bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
  }
  for(int i=0;i<paths.Length;i++){
   var parent=paths.Where(x=>paths[i].StartsWith(x+"/")).OrderByDescending(x=>x.Length).FirstOrDefault();
   if(parent!=null)bones[i].SetParent(bones[Array.IndexOf(paths,parent)],true);
  }
  var matcher=new Matcher(p);
  if(matcher.Groups(parts.Take(2)).Any())throw new Exception("不完整套装被错误识别");
  using(var rig=new Rig(p,prefab,matcher.Groups(parts).Single())){
   rig.Show();rig.UpdatePose();var skin=rig.Skin;
   RoleQuality.Verify(p,rig,bones);
   var shader=CharacterAsset.ResolveRenderer(p,pack,shared,skin);
   if(CBRestStream.Enabled(p.id))CBRestStream.CheckPair(skin,shader);
   ValidateMaterials(skin,shader,id);
   var veilNames=JsonUtility.FromJson<VeilSource>(File.ReadAllText("../Input/"+id+"/source.json")).materials.Select(m=>m.name).ToArray();
   VeilSetup.Verify(id,veilNames,skin.sharedMaterials,shader,p.art.role);
   Z30Bake.Verify(id,veilNames,skin.sharedMaterials,shader);
   var profile=CBStyleCompiler.Active(id);
   if(profile){
    var wanted=CBGameShader.Key(profile.style)??"";
    var check=new Material(shader);
    try{
     var mats=skin.sharedMaterials;
     if(check.GetTag("CBGameShader",false,"")!=wanted||mats.Any(m=>m.GetTag("CBGameShader",false,"")!=wanted))
      throw new InvalidDataException("包内 Toon 与 Portrait 渲染版本不符合配方，请重打包 "+id);
     if(wanted.Length>0){
      if(profile.slots.Length!=mats.Length)throw new InvalidDataException("二代材质槽数不符");
      bool directional=profile.style.faceShadow2||profile.style.nte3;
      if(directional)CBFaceScene.Validate(CBFaceScene.Enabled(profile.style),check,p.package);
      foreach(var surface in mats.Append(check)){
       CBFacePriority.Validate(surface,profile.style);
      }
      for(int j=0;j<mats.Length;j++){
       var slot=profile.slots[j];
       if(directional&&slot.part==CBStyleProfile.Part.Face&&slot.packed&&
          (slot.layout==CBStyleProfile.Layout.FaceSDF||slot.layout==CBStyleProfile.Layout.FaceSDFReverse||slot.layout==CBStyleProfile.Layout.FacePair)){
        var mat=mats[j];
        if(!(mat.GetTexture("_CBPacked") is Texture2D field)||field.isDataSRGB||
           mat.GetVector("_CBMapOptions").x!=(int)slot.layout||
           (mat.GetVector("_CBPaintMode").w<0)!=slot.invertFaceField)
         throw new InvalidDataException("方向脸影贴图或解码方式不匹配 "+slot.name);
       }
       if(slot.layout==CBStyleProfile.Layout.FacePair &&
          (!mats[j].GetTexture("_CBPacked")||mats[j].GetVector("_CBMapOptions").x!=10))
        throw new InvalidDataException("丢失双侧脸影图 "+slot.name);
      }
      Debug.Log("CB2 BUNDLE PASS "+id+" game="+wanted+" materials="+mats.Length);
     }
    }finally{Object.DestroyImmediate(check);}
   }
   var clips=ClipData.Load(pack);
   Debug.Log("KIT renderer="+shader.name+" tracks="+clips.Count);
   using(var view=new Presentation(rig,clips,42))
   using(var fx=new Portrait(rig,shader)){
    fx.SetPreview(skin,true);fx.Configure(p.art.gain);
    var cam=new GameObject("Preview").AddComponent<Camera>();cam.enabled=false;
    cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.18f,.2f,.25f);
    var at=skin.bones.Single(t=>t.name==p.root).position;
    cam.transform.position=at+new Vector3(.15f,0,4);cam.transform.LookAt(at);cam.fieldOfView=34;
    cam.allowHDR=false;cam.allowMSAA=true;cam.renderingPath=RenderingPath.DeferredShading;
    var rt=new RenderTexture(640,832,24){antiAliasing=4};cam.targetTexture=rt;
    var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
    Color32[] Read(string name){
     cam.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();RenderTexture.active=null;
     File.WriteAllBytes("../Build/"+name+".png",tex.EncodeToPNG());return tex.GetPixels32();
    }
    var before=Read("Toon");
    if(!fx.Prepare(cam,0,0))throw new Exception("角色预览渲染未启动");
    var after=Read("Portrait");
    if(p.bakedContour && skin.sharedMesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord5)!=4)
     throw new Exception("资源包丢失 UV5 线宽数据，请检查构建时的顶点通道设置。");
    var contour=AssetDatabase.LoadAssetAtPath<Shader>("Assets/EdgeResolve.shader");
    if(!contour||ShaderUtil.ShaderHasError(contour))throw new Exception("描线着色器不可用，请检查编译日志。");
    try{
     Portrait.SetInkResponse(.82f,.68f);Portrait.SetFoldStyle(.69f,1.45f,0);
     Portrait.SetContour(contour,new Color(.57f,.425f,.53f,1),.9f,1.15f,false);
     bool art=skin.sharedMaterials.Any(m=>m.HasProperty("_CBStrokeStyle")&&m.GetVector("_CBStrokeStyle").x>0&&m.GetVector("_CBStrokeStyle").x<8);
     if(art){
      Portrait.SetIllustration(.72f,0);
      if(!fx.Prepare(cam,0,0))throw new Exception("无描线帧失败");
      var off=Read("InkOff");
      Portrait.SetIllustration(.72f,1);
      if(!fx.Prepare(cam,0,0)||fx.ColoredContour)throw new Exception("分区描线路径未启用");
      var on=Read("InkOn");
      int pixels=off.Zip(on,(l,r)=>Math.Abs(l.r-r.r)+Math.Abs(l.g-r.g)+Math.Abs(l.b-r.b)).Count(v=>v>5);
      if(!p.bakedContour||pixels<100)throw new Exception("分区描线开关未改变画面 "+pixels);
      Debug.Log("KIT ART INK pixels="+pixels);
     }else if(!fx.Prepare(cam,0,0)||!fx.ColoredContour)throw new Exception("描线回读失败");
     var result=Read("Outline");
     Debug.Log("KIT OUTLINE guide="+p.bakedContour+" changed="+result.Zip(after,(l,r)=>l.Equals(r)?0:1).Sum());
    }finally{Portrait.SetContour(null,Color.white,0,0,false);}
    int diff=before.Zip(after,(a,b)=>Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)).Count(d=>d>12);
    Debug.Log("KIT joints="+p.joints.Length+" portrait diff="+diff+" endpoint="+rig.MaxContactError);
    Debug.Log($"KIT FREE HANDS target={rig.MaxHandError:F7} hostGap={rig.HostWristGap:F7} allChains={rig.MaxContactError:F7}");
    if(rig.MaxContactError>.03f)Debug.LogWarning("KIT REVIEW reach exceeds 30 mm in reference pose · 请逐链复核手脚目标和骨长。");
    if(diff<1000||float.IsNaN(rig.MaxContactError)||float.IsInfinity(rig.MaxContactError))throw new Exception("请检查骨架校准和角色预览渲染");
    // Read the actual packed material copies, including the same role control as the client.
    var transmission=p.art.role?.controls?.SingleOrDefault(c=>c.id=="veilStrength"&&c.property=="_CBFeatureHair");
    if(transmission!=null&&transmission.value>0){
     var head=skin.bones.FirstOrDefault(t=>t&&(t.name=="head"||t.name=="Base HumanHead"));
     var pivot=head?head.position+Vector3.up*.05f:at;
     var pos=cam.transform.position;var rot=cam.transform.rotation;var fov=cam.fieldOfView;
     int best=0;
     try{
      cam.fieldOfView=9.5f;
      foreach(int yaw in new[]{0,-32,32}){
       cam.transform.position=pivot+Quaternion.Euler(0,yaw,0)*Vector3.forward*2.65f;
       cam.transform.LookAt(pivot);
       Color32[] Frame(float value,string test){
        fx.SetControl(transmission,value);
        if(!fx.Prepare(cam,0,0))throw new InvalidDataException("透眉回读相机未启动");
        return Read("Veil"+yaw+test);
       }
       var covered=Frame(0,"Off");
       var visible=Frame(transmission.value,"On");
       best=Math.Max(best,covered.Zip(visible,(l,r)=>Math.Abs(l.r-r.r)+Math.Abs(l.g-r.g)+Math.Abs(l.b-r.b)).Count(q=>q>12));
      }
     }finally{
      fx.SetControl(transmission,transmission.value);
      cam.transform.SetPositionAndRotation(pos,rot);cam.fieldOfView=fov;
     }
     if(best<4)Debug.LogWarning("KIT VEIL REVIEW "+id+" 三个角度均未见明显透出，请确认刘海是否遮住眉眼与透眉分区。");
     else Debug.Log("KIT VEIL IMAGE PASS "+id+" maxPixels="+best);
    }

    PmxTests.Verify(rig,fx,cam);
    fx.Detach(cam);cam.targetTexture=null;rt.Release();Object.DestroyImmediate(tex);Object.DestroyImmediate(cam.gameObject);
   }
  }
  Object.DestroyImmediate(root);foreach(var r in parts)Object.DestroyImmediate(r.gameObject);
  foreach(var b in sources)b.Unload(true);pack.Unload(true);shared.Unload(true);
  Debug.Log("KIT VALIDATION PASS "+id);
 }
}
