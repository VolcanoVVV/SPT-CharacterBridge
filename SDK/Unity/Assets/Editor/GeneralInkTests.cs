using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;

// Run in a clean batch-mode project. The optional game directory is read only.
public static class GeneralInkTests {
 const int N=768;
 static void Check(bool ok,string note){if(!ok)throw new InvalidDataException("GeneralInk "+note);}
 static Shader edge,previous;
 static void Enable(bool on,bool fixedColor=false){
  Portrait.SetContour(edge,fixedColor?Color.red:new Color(.57f,.425f,.53f,1),on?.9f:0,1.15f,fixedColor);
 }
 static Color32[] Capture(Portrait fx,Camera cam,string label){
  var rt=cam.targetTexture;
  Check(fx.Prepare(cam,N,N),fx.Status);
  cam.Render();
  Check(fx.CompositeTo(cam,rt,N,N),fx.Status);
  Debug.Log("INK TEST "+label+" general="+fx.LastGeneralInk+" "+fx.Status);
  var prev=RenderTexture.active;
  var tex=new Texture2D(N,N,TextureFormat.RGB24,false);
  try{
   RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,N,N),0,0);tex.Apply();
   var pixels=tex.GetPixels32();
   Check(pixels.Count(v=>!v.Equals(pixels[0])&&v.r+v.g+v.b>24)>500,"blank "+label);
   if(label!=null)File.WriteAllBytes("../Build/"+label+".png",tex.EncodeToPNG());
   return pixels;
  }finally{RenderTexture.active=prev;Object.DestroyImmediate(tex);}
 }
 static int Changed(Color32[] a,Color32[] b,int x,int y,int w,int h){
  int n=0;
  for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
   var l=a[j*N+i];var r=b[j*N+i];
   if(Math.Abs(l.r-r.r)+Math.Abs(l.g-r.g)+Math.Abs(l.b-r.b)>6)n++;
  }
  return n;
 }
 // One raised strip on a single face material. The upper edge crosses both
 // sockets, the lower edge is a genuine occlusion. No authored UV4/UV5 required.
 static void Fixture(Camera cam){
  var root=new GameObject("head");var skin=root.AddComponent<SkinnedMeshRenderer>();
  var mesh=new Mesh();var body=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Toon.shader"));
   var src=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Portrait.shader");
  try{
   var v=new System.Collections.Generic.List<Vector3>();var tri=new System.Collections.Generic.List<int>();
   void Quad(float x,float y,float w,float h,float z){
    int n=v.Count;v.Add(new Vector3(x,y,z));v.Add(new Vector3(x,y+h,z));v.Add(new Vector3(x+w,y+h,z));v.Add(new Vector3(x+w,y,z));
    tri.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
   }
   Quad(-.09f,-.09f,.18f,.18f,0);
   Quad(-.07f,-.04f,.14f,.04f,-.018f);
   mesh.SetVertices(v);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();
   mesh.uv=Enumerable.Repeat(new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},2).SelectMany(a=>a).ToArray();
   mesh.RecalculateTangents();mesh.bindposes=new[]{Matrix4x4.identity};
   mesh.boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},v.Count).ToArray();
   skin.sharedMesh=mesh;skin.bones=new[]{root.transform};skin.rootBone=root.transform;
   body.SetTexture("_View",Texture2D.whiteTexture);body.SetTexture("_MainTex",Texture2D.whiteTexture);
   body.SetFloat("_ViewMix",0);
   body.SetFloat("_Face",1);body.SetVector("_CBWaveAnchor",new Vector4(0,0,-.018f,.035f));
   skin.sharedMaterial=body;skin.updateWhenOffscreen=true;
   cam.transform.SetPositionAndRotation(new Vector3(0,0,-.5f),Quaternion.identity);
   cam.orthographic=false;cam.fieldOfView=2*Mathf.Atan(.12f/.482f)*Mathf.Rad2Deg;
   using var fx=new Portrait(new Profile{id="GeneralFixture",root="head",studioGain=1},src);
   fx.Track(skin,null);fx.SetCompositeContract(0);
   Enable(false);var off=Capture(fx,cam,"Off");
   Enable(true);var on=Capture(fx,cam,"On");
   int socket=Changed(off,on,235,377,74,14)+Changed(off,on,459,377,74,14);
   int fold=Changed(off,on,200,249,368,14),edgeCount=Changed(off,on,90,120,25,500);
   Debug.Log($"INK TEST socket={socket} fold={fold} silhouette={edgeCount}");
   Check(socket==0&&fold>180&&edgeCount>250,"socket and silhouette");
   Portrait.SetFoldStyle(0,1.45f,0);
   var outer=Capture(fx,cam,null);
   Check(Changed(off,outer,200,249,368,14)==0&&Changed(off,outer,90,120,25,500)>250,"silhouette only");
   Portrait.SetFoldStyle(.69f,1.45f,0);
   Enable(true,true);var red=Capture(fx,cam,"Fixed");
   Check(Changed(on,red,90,120,25,500)>250,"fixed mode");
   Portrait.SetIllustration(.72f,0);Check(Changed(off,Capture(fx,cam,null),0,0,N,N)==0,"zero width");
   Portrait.SetIllustration(.72f,1);Enable(false);
   Check(Changed(off,Capture(fx,cam,null),0,0,N,N)==0,"restore");
   cam.orthographic=true;cam.orthographicSize=.12f;
   var ortho=Capture(fx,cam,null);Enable(true);var lines=Capture(fx,cam,"Ortho");
   Check(Changed(ortho,lines,235,377,74,14)==0&&Changed(ortho,lines,200,249,368,14)>180&&
         Changed(ortho,lines,90,120,12,500)>250,"orthographic");
   // A feature layer has no independent optics entry here. Its negative
   // guide must also suppress the edge on the unprotected side of the seam.
   mesh.subMeshCount=2;
   mesh.SetTriangles(tri.Take(6).ToArray(),0);mesh.SetTriangles(tri.Skip(6).ToArray(),1);
   var eye=new Material(body);eye.SetFloat("_CBFeatureRole",3);
   try{
    skin.sharedMaterials=new[]{body,eye};
    using var pair=new Portrait(new Profile{id="FeatureFixture",root="head",studioGain=1},src);
    pair.Track(skin,null);pair.SetCompositeContract(0);fx.Detach(cam);
    Enable(false);var b=Capture(pair,cam,null);Enable(true);var a=Capture(pair,cam,null);
    Check(Changed(b,a,200,249,368,14)==0&&Changed(b,a,90,120,12,500)>250,"eye layer protection");
   }finally{Object.DestroyImmediate(eye);}
   // Sloping hair with an almost flush highlight on the left and a real
   // overlapping lock on the right. Both borders span two material slots.
   skin.enabled=false;
   var hairRoot=new GameObject("hair");
   hairRoot.transform.SetParent(root.transform,false);
   skin=hairRoot.AddComponent<SkinnedMeshRenderer>();
   var hairMesh=new Mesh();
   v.Clear();tri.Clear();
   Quad(-.09f,-.09f,.18f,.18f,0);
   Quad(-.07f,-.04f,.06f,.08f,-.00018f);
   Quad(.01f,-.04f,.06f,.08f,-.006f);
   for(int k=0;k<v.Count;k++)v[k]+=Vector3.forward*(v[k].y*.58f);
   hairMesh.SetVertices(v);hairMesh.subMeshCount=2;
   hairMesh.SetTriangles(tri.Take(6).ToArray(),0);hairMesh.SetTriangles(tri.Skip(6).ToArray(),1);
   hairMesh.uv=Enumerable.Repeat(new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},3).SelectMany(a=>a).ToArray();
   hairMesh.RecalculateNormals();hairMesh.RecalculateTangents();
   hairMesh.bindposes=new[]{Matrix4x4.identity};
   hairMesh.boneWeights=Enumerable.Repeat(new BoneWeight{weight0=1},v.Count).ToArray();
   skin.sharedMesh=hairMesh;skin.bones=new[]{root.transform};skin.rootBone=root.transform;skin.updateWhenOffscreen=true;
   body.SetFloat("_Face",0);body.SetFloat("_CBFeatureRole",6);
   var sheen=new Material(body);
   try{
    skin.sharedMaterials=new[]{body,sheen};
    using var locks=new Portrait(new Profile{id="HairFixture",root="head",studioGain=1},src);
    locks.Track(skin,null);locks.SetCompositeContract(0);
    Enable(false);var bare=Capture(locks,cam,null);
    Enable(true);var drawn=Capture(locks,cam,"Hair");
    int light=Changed(bare,drawn,144,240,222,288),lockEdge=Changed(bare,drawn,405,240,220,288);
    int outside=Changed(bare,drawn,90,120,12,500);
    Debug.Log($"HAIR TEST highlight={light} lock={lockEdge} outer={outside}");
    Check(light==0&&lockEdge>500&&outside>250,"hair highlight / overlapping strand");
   }finally{Object.DestroyImmediate(hairRoot);Object.DestroyImmediate(hairMesh);Object.DestroyImmediate(sheen);}
  }finally{
   cam.orthographic=false;
   Object.DestroyImmediate(root);Object.DestroyImmediate(mesh);Object.DestroyImmediate(body);
  }
 }
 static void Actors(Camera cam){
  var game=Environment.GetEnvironmentVariable("CB_GAME");if(string.IsNullOrEmpty(game))return;
  var root=Path.Combine(game,"SPT_Runtime/user/mods");
  var shared=AssetBundle.LoadFromFile(Path.Combine(game,"BepInEx/plugins/CharacterBridge/characterbridge-render.bundle"));
  var paths=Directory.GetDirectories(root).Select(f=>Path.Combine(f,"bundles/characterbridge"))
   .Where(Directory.Exists).SelectMany(f=>Directory.GetFiles(f,"*.bundle")).OrderBy(f=>f);
  var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;
  sun.transform.rotation=Quaternion.LookRotation(new Vector3(-.45f,-.7f,-.5f));RenderSettings.sun=sun;
  try{
   foreach(var file in paths){
    var pack=AssetBundle.LoadFromFile(file);GameObject go=null;
    try{
     var p=CharacterAsset.Read(pack,"characterbridge/"+Path.GetFileName(file));
     go=Object.Instantiate(pack.LoadAllAssets<GameObject>().Single());go.SetActive(true);
     var sm=go.GetComponentInChildren<SkinnedMeshRenderer>(true);sm.enabled=true;sm.updateWhenOffscreen=true;
     var shader=CharacterAsset.ResolveRenderer(p,pack,shared,sm);
     using var fx=new Portrait(p,shader);fx.SetCompositeContract(0);fx.Track(sm,null);fx.SetPreview(sm,true);
     var h=sm.bones.FirstOrDefault(t=>t&&t.name==(p.art.role?.gaze?.head??"head"));
     var at=h?h.position:sm.transform.TransformPoint(sm.sharedMesh.bounds.center);
     cam.transform.position=at+new Vector3(.02f,.045f,h?.58f:2.9f);cam.transform.LookAt(at);
     Enable(true);Check(fx.Prepare(cam,N,N),fx.Status);
     var info=new Material(shader);
     string picked=fx.LastStrokeName;
     var optics=p.optics;
     int native=optics.shadow;
     bool ready=optics.lids?.Ready==true;
     Debug.Log("CB PRIORITY "+p.id+"|"+picked+"|"+native+"|"+ready+"|"+optics.origin);
     if(p.art.role?.outline!=null&&sm.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord5))
      Check(picked=="Named","private pass lost "+p.id);
     if(picked=="Art"||picked=="Named"||picked=="Tinted")Check(!fx.LastGeneralInk,"duplicate ink "+p.id);
     if(picked=="Named"||picked=="Art"){
      Capture(fx,cam,p.id+"-Priority");
      Enable(false);Check(fx.Prepare(cam,N,N)&&fx.LastStrokeName==picked,"native lost with fallback disabled "+p.id);
      Enable(true);
     }
     Debug.Log("INK ACTOR "+p.id+" general="+fx.LastGeneralInk+" "+info.GetTag("CBComposite",false,"?")+" art="+sm.sharedMaterials.Count(a=>a.HasProperty("_CBStrokeStyle")&&a.GetVector("_CBStrokeStyle").x>.5f)+" native="+sm.sharedMaterials.Count(a=>a.HasProperty("_CBLineColor")&&a.GetVector("_CBLineColor").w>0)+" custom="+(p.art.role?.outline!=null));
     if(info.GetTag("CBGameShader",false,"")=="WutheringWaves")Check(!fx.LastGeneralInk,"unexpected replacement");
     Object.DestroyImmediate(info);
     if(fx.LastGeneralInk){
      var on=Capture(fx,cam,p.id+"-On");
      Enable(false);var off=Capture(fx,cam,p.id+"-Off");
      Check(Changed(on,off,0,0,N,N)>20,"no strokes "+p.id);
      if(previous){
       Portrait.SetContour(previous,new Color(.57f,.425f,.53f,1),.9f,1.15f,false);
       var old=Capture(fx,cam,p.id+"-Before");
       Check(!fx.LastGeneralInk&&Changed(on,old,0,0,N,N)>20,"legacy fallback");
      }
      Enable(true);
      cam.transform.position=at+Quaternion.Euler(0,56,0)*new Vector3(.02f,.045f,h?.58f:2.9f);
      cam.transform.LookAt(at);Capture(fx,cam,p.id+"-Side");
     }
     EyeSystemTests.Verify(p,sm,fx);
     Debug.Log("CB EYES VERIFIED "+p.id);
    }finally{if(go)Object.DestroyImmediate(go);pack.Unload(true);}
   }
  }finally{shared.Unload(true);Object.DestroyImmediate(sun.gameObject);}
 }
 public static void BuildAndCheck(){
  CharacterBridge.EditorTools.ClientResources.Build();
  var bundle=AssetBundle.LoadFromFile(Path.GetFullPath("../Client/Resources/characterbridge-edge.bundle"));
  try{
   // Unity cannot open two identically named bundles simultaneously.
   // Import the earlier two-pass shader separately in an isolated project.
   previous=AssetDatabase.LoadAssetAtPath<Shader>("Assets/CBGenerated/InkBaseline.shader");
   edge=bundle.LoadAllAssets<Shader>().Single();
   Run();
   if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CB_GAME"))){
    Enable(true);
    try{CBCompatibilityTests.Run();}finally{Enable(false);}
   }
  }finally{bundle.Unload(true);}
 }
 public static void Run(){
  Check(Application.isBatchMode,"batch only");Directory.CreateDirectory("../Build");ShaderUtil.allowAsyncCompilation=false;
  if(!edge)edge=AssetDatabase.LoadAssetAtPath<Shader>("Assets/EdgeResolve.shader");
  var m=new Material(edge);
  try{
   if(AssetDatabase.Contains(edge))for(int i=0;i<m.passCount;i++)ShaderUtil.CompilePass(m,i,true);
   Check(!ShaderUtil.ShaderHasError(edge)&&m.FindPass("GeneralInkGuide")==2&&m.FindPass("GeneralInkTrace")==3,"pass order");
  }finally{Object.DestroyImmediate(m);}
  var cam=new GameObject("Camera_inventory").AddComponent<Camera>();
  cam.enabled=false;cam.allowHDR=true;cam.allowMSAA=false;cam.useOcclusionCulling=false;
  cam.fieldOfView=38;cam.nearClipPlane=.03f;cam.renderingPath=RenderingPath.DeferredShading;
  cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.2f,.3f,.45f);
  var rt=new RenderTexture(N,N,24,RenderTextureFormat.ARGBHalf);rt.Create();cam.targetTexture=rt;
  try{
   Portrait.SetIllustration(.72f,1);Portrait.SetInkResponse(.82f,.68f);Portrait.SetFoldStyle(.69f,1.45f,0);
   Portrait.SetInkDistance(true);Actors(cam);Fixture(cam);
   InkDistanceRegression.Check();CBRenderModuleTests.Run();CBWave25Tests.CheckAll();
   Debug.Log("GENERAL INK PASS");
  }finally{
   Enable(false);cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(cam.gameObject);
  }
 }
}
