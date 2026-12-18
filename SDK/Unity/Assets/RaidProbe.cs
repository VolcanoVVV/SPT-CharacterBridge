using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using com.volcano.characterbridge;
public static class RaidProbe {
 static int Difference(Color32[] a,Color32[] b,int threshold){
  int count=0;
  for(int i=0;i<a.Length;i++)if(Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b)>threshold)count++;
  return count;
 }
 public static void Test(Camera cam,Rig rig,Shader shader,string folder){
  Directory.CreateDirectory(Path.Combine(folder,"Research071"));
  var saved=cam.targetTexture;var prev=RenderTexture.active;var rendering=cam.renderingPath;
  var output=new RenderTexture(3840,2160,0,RenderTextureFormat.ARGB32);
  var hi=new RenderTexture(7680,4320,24,RenderTextureFormat.ARGBHalf);
  var crop=new Texture2D(1000,1720,TextureFormat.RGB24,false);
  Color32[] Pixels(string label){
   RenderTexture.active=output;
   crop.ReadPixels(new Rect(1420,220,1000,1720),0,0);crop.Apply();
   if(label!=null)File.WriteAllBytes(Path.Combine(folder,"Research071","Raid-"+label+".png"),crop.EncodeToPNG());
   RenderTexture.active=prev;return crop.GetPixels32();
  }
  try{
   hi.Create();output.Create();cam.targetTexture=hi;cam.renderingPath=RenderingPath.DeferredShading;
   using(var fx=new Portrait(rig,shader)){
    fx.Configure(rig.P.art.gain);
    Color32[] Draw(float strength,float softness,string label){
     fx.SetShadows(strength,softness);
     if(!fx.Prepare(cam,hi.width,hi.height))throw new Exception("SuperX4 prepare");
     cam.Render();Graphics.Blit(hi,output);
     if(!fx.CompositeTo(cam,output,hi.width,hi.height))throw new Exception("SuperX4 external");
     return Pixels(label);
    }
    cam.Render();Graphics.Blit(hi,output);var plain=Pixels("base");
    var flat=Draw(0,0,"flat");var sharp=Draw(.7f,0,"sharp");var soft=Draw(.7f,1,"soft");
    Debug.Log("PF RAID superX4 HDR portrait="+Difference(plain,flat,10)+" strength="+Difference(flat,sharp,10)+" softness="+Difference(sharp,soft,2));
    var stable=cam.projectionMatrix;
    var jitter=stable;jitter.m02+=.84f/hi.width;jitter.m12-=.55f/hi.height;
    bool transparent=cam.useJitteredProjectionMatrixForTransparentRendering;
    try{
     cam.nonJitteredProjectionMatrix=stable;cam.projectionMatrix=jitter;
     cam.useJitteredProjectionMatrixForTransparentRendering=true;
     var jf=Draw(0,0,null);var js=Draw(.7f,0,null);
     if(Difference(jf,js,10)<10000)throw new Exception("no shadows with jitter");
     Debug.Log("PF RAID jitter strength="+Difference(jf,js,10)+" flat divergence="+Difference(jf,flat,25));
    }finally{cam.useJitteredProjectionMatrixForTransparentRendering=transparent;cam.ResetProjectionMatrix();}
    // Recreate a post effect that releases/clears depth before other image effects.
    fx.Detach(cam);
    using(var post=new CommandBuffer{name="QA depth consumer"}){
     post.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
     post.ClearRenderTarget(true,false,Color.black);
     cam.AddCommandBuffer(CameraEvent.BeforeImageEffects,post);
     try{
      var check=Draw(0,0,null);
      Debug.Log("PF RAID post-depth clear delta="+Difference(flat,check,4));
      if(Difference(flat,check,4)>500)throw new Exception("capture ran too late");
     }finally{cam.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,post);}
    }
    // Reproduce camera effects being reset in-place. Keep all unrelated buffers intact.
    foreach(var cb in cam.GetCommandBuffers(CameraEvent.AfterForwardAlpha))if(cb.name.StartsWith("CharacterBridge Visible"))cam.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,cb);
    var recovery=Draw(.7f,0,null);
    Debug.Log("PF RAID lost buffer delta-from-sharp="+Difference(sharp,recovery,4)+" capture-count="+cam.GetCommandBuffers(CameraEvent.AfterForwardAlpha).Length);
    if(fx.Repairs!=1||Difference(sharp,recovery,4)>500||Difference(plain,flat,10)<5000||Difference(flat,sharp,10)<500||Difference(sharp,soft,2)<500)throw new Exception("lost capture or missing shadows");
    fx.Detach(cam);
    var matched=Draw(.3337557f,.7568326f,null);
    Debug.Log("PF RAID restored via detach actual cfg shadow pixels="+Difference(matched,flat,6));
   }
   cam.targetTexture=saved;
   using(var fx=new Portrait(rig,shader)){
    fx.Prepare(cam);cam.Render();
    foreach(var cb in cam.GetCommandBuffers(CameraEvent.AfterImageEffects))if(cb.name.StartsWith("CharacterBridge Composite"))cam.RemoveCommandBuffer(CameraEvent.AfterImageEffects,cb);
    fx.Prepare(cam);cam.Render();fx.Prepare(cam);
    Debug.Log("PF RAID native repairs="+fx.Repairs);
    if(fx.Repairs!=1)throw new Exception("lost native composite");
   }
   foreach(var host in rig.Drivers){
   bool off=host.forceRenderingOff,enabled=rig.Skin.enabled;
   try{
    rig.Skin.enabled=false;host.forceRenderingOff=false;
    using(var fx=new Portrait(rig.P,shader)){
     fx.Track(host,rig.Skin.sharedMaterials);
     Color32[] Host(float strength,float soft){
      fx.SetShadows(strength,soft);
      if(!fx.Prepare(cam,saved.width,saved.height)||fx.LastHosts!=1)throw new Exception("host not active");
      cam.Render();Graphics.Blit(saved,output);
      if(!fx.CompositeTo(cam,output,saved.width,saved.height))throw new Exception("host resolve");
      return Pixels(null);
     }
     var no=Host(0,0);var hard=Host(.7f,0);var feather=Host(.7f,1);
     Debug.Log("PF RAID WTT host="+host.sharedMesh.name+" maps="+fx.LastMaps+" strength="+Difference(no,hard,10)+" softness="+Difference(hard,feather,2));
     if(fx.LastMaps!=1||Difference(no,hard,10)<200||Difference(hard,feather,2)<200)throw new Exception("no WTT self-shadow");
    }
   }finally{rig.Skin.enabled=enabled;host.forceRenderingOff=off;}
   }
  }finally{
   cam.renderingPath=rendering;cam.targetTexture=saved;RenderTexture.active=prev;
   hi.Release();output.Release();UnityEngine.Object.Destroy(hi);UnityEngine.Object.Destroy(output);UnityEngine.Object.Destroy(crop);
  }
 }
}
