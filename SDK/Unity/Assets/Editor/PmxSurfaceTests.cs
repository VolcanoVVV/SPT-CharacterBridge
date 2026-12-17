using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Independent optical test. The difference between white and black backgrounds
// measures transmittance even for brightly shaded materials.
public static class PmxSurfaceTests {
 [MenuItem("CharacterBridge/检查工具/验证 PMX 透明材质")]
 public static void Run(){
  var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
  var mesh=quad.GetComponent<MeshFilter>().sharedMesh;
  quad.SetActive(false);
  var cam=new GameObject("PMX test").AddComponent<Camera>();
  cam.transform.position=new Vector3(0,0,-2);
  cam.orthographic=true;cam.orthographicSize=.5f;cam.cullingMask=0;cam.enabled=false;
  cam.allowMSAA=false;cam.allowHDR=false;cam.renderingPath=RenderingPath.Forward;
  var rt=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
  var image=new Texture2D(64,64,TextureFormat.RGBA32,false,true);
  var mask=new Texture2D(2,1,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};
  mask.SetPixels(new[]{new Color(.5f,.5f,.5f,0),new Color(.5f,.5f,.5f,1)});mask.Apply();
  var cmd=new CommandBuffer();
  cam.targetTexture=rt;cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
  var old=RenderTexture.active;
  try{
   foreach(var name in new[]{"Host","Toon","Portrait"}){
    var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/"+name+".shader");
    var m=new Material(shader);
    try{
     int pass=name=="Portrait"?m.FindPass("GlassPortrait"):0;
     if(pass<0||!shader.isSupported||ShaderUtil.ShaderHasError(shader))throw new Exception("PMX shader "+name);
     m.SetTexture("_MainTex",mask);
     bool suppress=false;
     Vector2 Read(Color bg){
      cmd.Clear();cmd.ClearRenderTarget(true,true,bg);
      cmd.SetGlobalFloat("_CBPortraitGlass",suppress?1:0);
      cmd.DrawMesh(mesh,Matrix4x4.identity,m,0,pass);
      cmd.SetGlobalFloat("_CBPortraitGlass",0);
      cam.Render();RenderTexture.active=rt;
      image.ReadPixels(new Rect(0,0,64,64),0,0);image.Apply();RenderTexture.active=old;
      return new Vector2(image.GetPixel(16,32).r,image.GetPixel(48,32).r);
     }
     void Check(string kind,float opacity,float expected,bool use=true){
      var slot=new PmxSurface{mode=kind,opacity=opacity,textureAlpha=use,cutoff=.35f,doubleSided=true};
      slot.Apply(m);
      var diff=Read(Color.white)-Read(Color.black);
      Debug.Log($"PMX {name} {kind} opacity={opacity:F2} background L={diff.x:F3} R={diff.y:F3}");
      if(Mathf.Abs(diff.x-(use?1:expected))>.03f||Mathf.Abs(diff.y-expected)>.03f)throw new Exception("PMX transmittance "+name+" "+kind);
     }
     Check("Transparent",.25f,.75f);
     Check("TransparentPlastic",.25f,.75f);
     if(name!="Portrait"){
      suppress=true;Check("TransparentPlastic",.25f,1);suppress=false;
     }
     Check("Glass",.4f,.6f);
     Check("SheerFabric",.6f,.4f);
     Check("Transparent",0,1);
     Check("Transparent",.5f,.5f,false);
     if(name!="Portrait"){Check("Cutout",1,0);Check("Opaque",1,0,false);}
    }finally{Object.DestroyImmediate(m);}
   }
   Debug.Log("PMX SURFACE PASS");
  }finally{
   RenderTexture.active=old;cam.RemoveCommandBuffer(CameraEvent.AfterEverything,cmd);cmd.Release();
   cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(mask);Object.DestroyImmediate(image);
   Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(quad);
  }
 }
}
