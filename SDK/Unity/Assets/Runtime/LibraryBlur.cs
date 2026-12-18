using System;
using UnityEngine;
using UnityEngine.Rendering;
namespace com.volcano.characterbridge {
public sealed class LibraryBlur:IDisposable {
 readonly Material shader;
 Camera owner;
 CommandBuffer commands;
 RenderTexture scratch,output;
 public RenderTexture Image=>output;
 public LibraryBlur(Shader program){
  if(!program||!program.isSupported)throw new InvalidOperationException("Library blur shader unavailable");
  shader=new Material(program){hideFlags=HideFlags.HideAndDontSave};
  shader.SetFloat("_Radius",1.45f/1080f);
 }
 static RenderTexture Make(int w,int h){
  var tex=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32){name="Library blur",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
  if(!tex.Create()){UnityEngine.Object.Destroy(tex);throw new InvalidOperationException("Library texture allocation failed");}
  return tex;
 }
 void Allocate(int w,int h){
  float scale=Mathf.Min(.5f,720f/h);
  int x=Mathf.Max(1,Mathf.RoundToInt(w*scale)),y=Mathf.Max(1,Mathf.RoundToInt(h*scale));
  if(output&&output.IsCreated()&&scratch&&scratch.IsCreated()&&output.width==x&&output.height==y)return;
  Clear();scratch=Make(x,y);output=Make(x,y);
 }
 public void Attach(Camera cam){
  Allocate(cam.pixelWidth,cam.pixelHeight);
  if(owner==cam&&commands!=null)return;
  Detach();owner=cam;
  commands=new CommandBuffer{name="CharacterBridge warehouse background"};
  commands.Blit(BuiltinRenderTextureType.CameraTarget,scratch,shader,0);
  commands.Blit(scratch,output,shader,1);
  commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
  owner.AddCommandBuffer(CameraEvent.AfterEverything,commands);
 }
 public void Sample(RenderTexture scene){
  Detach();Allocate(scene.width,scene.height);
  var prior=RenderTexture.active;
  try{Graphics.Blit(scene,scratch,shader,0);Graphics.Blit(scratch,output,shader,1);}
  finally{RenderTexture.active=prior;}
 }
 public void Detach(){
  if(commands==null)return;
  if(owner)owner.RemoveCommandBuffer(CameraEvent.AfterEverything,commands);
  commands.Release();commands=null;owner=null;
 }
 static void Drop(RenderTexture tex){if(tex){tex.Release();UnityEngine.Object.Destroy(tex);}}
 public void Clear(){Detach();Drop(output);Drop(scratch);scratch=null;output=null;}
 public void Dispose(){Clear();if(shader)UnityEngine.Object.Destroy(shader);}
}
}