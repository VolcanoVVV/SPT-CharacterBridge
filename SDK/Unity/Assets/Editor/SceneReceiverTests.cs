using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

// Batch-mode fixture. Run in an empty test project using -executeMethod SceneReceiverTests.Run.
public static class SceneReceiverTests {
 static void Check(bool state,string key){if(!state)throw new Exception("Light fixture "+key);}
 public static void Run(){
  Check(Application.isBatchMode,"batch only");
  var src=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Portrait.shader");
  var body=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Toon.shader");
  var pass=AssetDatabase.LoadAssetAtPath<Shader>("Assets/SceneReceiver.shader");
  Check(src&&body&&pass&&pass.passCount==2&&pass.isSupported,"supported shaders");
  var mat=new Material(body);mat.SetTexture("_View",Texture2D.whiteTexture);
  mat.SetFloat("_ViewMix",0);mat.SetColor("_Color",new Color(.64f,.64f,.64f,1));
  var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);
  var mesh=Object.Instantiate(sphere.GetComponent<MeshFilter>().sharedMesh);
  Object.DestroyImmediate(sphere);
  var root=new GameObject("fixture");
  var skin=root.AddComponent<SkinnedMeshRenderer>();
  mesh.bindposes=new[]{Matrix4x4.identity};
  mesh.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=0,weight0=1},mesh.vertexCount).ToArray();
  skin.sharedMesh=mesh;skin.bones=new[]{root.transform};skin.rootBone=root.transform;
  skin.sharedMaterial=mat;skin.updateWhenOffscreen=true;
  var camera=new GameObject("Test eye").AddComponent<Camera>();camera.enabled=false;
  camera.transform.position=Vector3.back*2;camera.fieldOfView=41;
  camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
  camera.renderingPath=RenderingPath.DeferredShading;camera.allowHDR=false;
  var dest=new RenderTexture(256,256,24);camera.targetTexture=dest;dest.Create();
  var heat=new RenderTexture(256,256,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);heat.Create();
  var read=new CommandBuffer{name="Read thermal input"};
  read.Blit(BuiltinRenderTextureType.GBuffer0,heat);read.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,read);
  var image=new Texture2D(1,1,TextureFormat.RGB24,false);
  Color Center(RenderTexture rt){
   var prev=RenderTexture.active;RenderTexture.active=rt;
   image.ReadPixels(new Rect(128,128,1,1),0,0);image.Apply();RenderTexture.active=prev;
   return image.GetPixel(0,0);
  }
  var torch=new GameObject("Spot").AddComponent<Light>();
  torch.type=LightType.Spot;torch.spotAngle=28;torch.intensity=4;torch.range=6;torch.color=Color.red;
  torch.transform.position=Vector3.back*1.7f;
  var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=Vector3.back;
  wall.transform.localScale=new Vector3(1,1,.05f);wall.SetActive(false);
  var wallMat=new Material(Shader.Find("Standard"));wallMat.color=Color.black;
  wall.GetComponent<Renderer>().sharedMaterial=wallMat;
  Portrait.SetLighting(new LightingRig{transition=0});Portrait.SetSunZenith(120);
  Portrait.SetEnvironment(1,1,0,0);
  Portrait.SetSceneReceiver(pass);
  using(var fx=new Portrait(new Profile{root="fixture",studioGain=1},src)){
   fx.Track(skin,null);fx.SetPreview(skin,false);
   var opt=new GameObject("Test scope").AddComponent<Camera>();
   opt.CopyFrom(camera);opt.enabled=false;opt.transform.position=camera.transform.position;
   void Sample(Portrait.Vision mode){
    Check(fx.PrepareCamera(camera,0,0,null,mode),"draw "+mode);
    camera.Render();
   }
   torch.enabled=false;
   Sample(Portrait.Vision.Visible);var dim=Center(dest);
   torch.enabled=true;
   fx.SetPreview(skin,true);fx.Prepare(camera,0,0);fx.SetPreview(skin,false);
   Sample(Portrait.Vision.Visible);var lit=Center(dest);
   Check(fx.LastLocalLights==1&&lit.r>dim.r+.05f&&lit.r>lit.g,"spot response "+dim+" "+lit);
   Check(fx.PrepareCamera(opt,0,0,null,Portrait.Vision.Thermal),"scope");
   Check(camera.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==1&&opt.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0,"camera isolation");
   Sample(Portrait.Vision.Thermal);var hot=Center(heat);
   Check(hot.r>.08f&&Mathf.Abs(hot.r-hot.g)<.006f,"mono");
   wall.SetActive(true);Sample(Portrait.Vision.Thermal);var hidden=Center(heat);
   Check(hidden.r<hot.r*.25f,"depth occlusion "+hot+" "+hidden);
   wall.SetActive(false);Sample(Portrait.Vision.Night);
   Check(camera.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==0&&camera.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==0,"night route");
   Check(fx.PrepareCamera(camera,256,256,null,Portrait.Vision.Night)&&!fx.CompositeTo(camera,dest,256,256),"SSAA double conversion");
   Sample(Portrait.Vision.Visible);var again=Center(dest);
   Check(Mathf.Abs(again.r-lit.r)<.01f,"restore "+again+" "+lit);
   var batch=new Portrait.Batch();
   int tests=0,peak=0;
   var levels=new[]{Portrait.Vision.Visible,Portrait.Vision.Night,Portrait.Vision.Thermal};
   foreach(int hz in new[]{30,60,120}){
    float a=0;
    for(int i=0;i<hz*2;i++){
     a=LightingRig.Approach(a,1,1f/hz,.38f);
     int eyeMode=i/3%3,scopeMode=(eyeMode+1+i%2)%3;
     void Probe(Camera c,int mode){
      batch.Reset();
      Check(fx.PrepareCamera(c,0,0,batch,levels[mode]),"mode "+mode);
      Check(c.GetCommandBuffers(CameraEvent.AfterImageEffects).Length==(mode==0?1:0),"late command");
      Check(c.GetCommandBuffers(CameraEvent.AfterGBuffer).Length==(mode==2?1:0),"thermal command");
      peak=Math.Max(peak,c.commandBufferCount);
     }
     Probe(camera,eyeMode);Probe(opt,scopeMode);
     opt.Render();camera.Render();tests+=2;
     if(eyeMode==2)Check(Mathf.Abs(Center(heat).r-hot.r)<.005f,"thermal leak");
     if(eyeMode==0)Check(Mathf.Abs(Center(dest).r-lit.r)<.005f,"recovered visible");
     if(i%13==0){fx.Detach(opt);Check(opt.commandBufferCount==0,"removed scope");}
    }
    Check(Mathf.Abs(a-(1-Mathf.Exp(-2/.38f)))<.0001f,"frame rate");
    Debug.Log("SCENE RATE "+hz+" smooth="+a);
   }
   Debug.Log($"SCENE SWITCHES draws={tests} peakBuffers={peak}");
   fx.Detach(opt);Object.DestroyImmediate(opt.gameObject);
   Debug.Log($"SCENE FIXTURE dim={dim} lit={lit} heat={hot} blocked={hidden}");
  }
  camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,read);read.Release();
  Check(camera.commandBufferCount==0,"camera cleanup");
  Portrait.SetSceneReceiver(null);Portrait.SetEnvironment(0,0,0,0);Portrait.SetLighting(null);
  camera.targetTexture=null;dest.Release();heat.Release();
  foreach(var v in new Object[]{wall,wallMat,root,mesh,mat,torch.gameObject,camera.gameObject,image,dest,heat})Object.DestroyImmediate(v);
  Debug.Log("SCENE FIXTURE PASS");
 }
}
