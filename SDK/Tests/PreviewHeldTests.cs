using System;
using System.Linq;
using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;

public static class PreviewHeldTests {
 static void Check(bool ok,string label){if(!ok)throw new Exception("CB MENU FAIL "+label);}
 public static void Run(){
  bool Should(bool preview,int requested,int playing,float elapsed,int bones,bool last=false)
   =>RenderOffset.PreviewDance(preview,requested,playing,elapsed,bones,last);
  Check(!Should(false,4,4,.1f,52),"raid");
  Check(!Should(true,4,4,-.05f,52),"first lead-in");
  Check(!Should(true,4,0,.2f,52),"unsupported");
  Check(!Should(true,101,101,.2f,0,true),"face only");
  Check(Should(true,4,4,.1f,52)&&Should(true,3,4,-.04f,10,true)&&Should(true,3,3,.1f,10,true),"transition");
  Check(!Should(true,0,3,.2f,52,true),"cancel during tail");
  Debug.Log("CB MENU PASS raid/unsupported/face/lead-in/action switch/cancel");
  var cam=new GameObject("Preview").AddComponent<Camera>();cam.enabled=false;
  var other=new GameObject("Other").AddComponent<Camera>();other.enabled=false;
  cam.transform.position=new Vector3(0,0,-4);
  cam.orthographic=true;cam.orthographicSize=1;cam.allowHDR=false;cam.allowMSAA=false;
  cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
  var rt=new RenderTexture(256,128,24);cam.targetTexture=rt;
  var read=new Texture2D(256,128,TextureFormat.RGB24,false);
  var mat=new Material(Shader.Find("Unlit/Color"));mat.color=Color.white;
  Renderer Part(Transform parent,float x,float y=0){
   var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
   go.transform.SetParent(parent,false);go.transform.localPosition=new Vector3(x,y,0);
   go.transform.localScale=Vector3.one*.48f;
   var result=go.GetComponent<Renderer>();result.sharedMaterial=mat;return result;
  }
  var a=new GameObject("actor preview");var b=new GameObject("neighbor preview");
  var prop=new GameObject("held visual");prop.transform.SetParent(a.transform,false);
  var main=Part(prop.transform,.85f);var child=Part(prop.transform,1.43f);
  var prior=Part(prop.transform,.85f,.6f);prior.forceRenderingOff=true;
  var neighbor=Part(b.transform,-1);
  var view=new RenderOffset();
  bool dance=false;
  void Before(Camera c){if(c==cam&&dance)view.Hide(c,prop.transform);}
  void After(Camera c){view.After(c);}
  Color32[] Shot(bool dancing){
   dance=dancing;cam.Render();RenderTexture.active=rt;
   read.ReadPixels(new Rect(0,0,256,128),0,0);read.Apply();RenderTexture.active=null;
   Check(!main.forceRenderingOff&&!child.forceRenderingOff&&prior.forceRenderingOff,"post-render flags");
   return read.GetPixels32();
  }
  Camera.onPreCull+=Before;Camera.onPostRender+=After;
  try{
   foreach(bool dual in new[]{false,true}){
    b.SetActive(dual);
    var before=Shot(false);var during=Shot(true);var again=Shot(true);var end=Shot(false);
    Check(before.SequenceEqual(end)&&during.SequenceEqual(again),"restoration");
    int removed=0;
    for(int i=0;i<before.Length;i++){
     if(i%256<128)Check(before[i].Equals(during[i]),"neighbor changed");
     else if(before[i].r>100&&during[i].r==0)removed++;
    }
    Check(removed>1400&&(!dual||during.Any(p=>p.r>100)),"rendered pixels");
    Debug.Log($"CB MENU PASS dual={dual} removed={removed} restored exact");
   }
   view.Hide(cam,prop.transform);view.After(other);
   Check(main.forceRenderingOff&&child.forceRenderingOff&&!neighbor.forceRenderingOff,"nested");
   view.Restore();view.Restore();Check(!main.forceRenderingOff&&prior.forceRenderingOff,"teardown");
   var late=Part(prop.transform,.25f);view.Hide(cam,prop.transform);
   Check(late.forceRenderingOff,"late child");Object.DestroyImmediate(late.gameObject);view.After(cam);
   view.Hide(cam,b.transform);Check(neighbor.forceRenderingOff&&!main.forceRenderingOff,"reuse");
   view.After(cam);Check(!neighbor.forceRenderingOff,"reuse restored");
   var pos=prop.transform.localPosition;
   view.Apply(cam,prop.transform,Vector3.up*.1f);view.After(cam);
   Check(prop.transform.localPosition==pos,"offset restore");
   var localRotation=prop.transform.localRotation;
   var renderRotation=Quaternion.Euler(17,-29,11);
   view.Apply(cam,prop.transform,Vector3.zero,renderRotation,1);
   Check(Quaternion.Angle(prop.transform.rotation,renderRotation)<.001f,"render rotation");
   view.After(cam);
   Check(Quaternion.Angle(prop.transform.localRotation,localRotation)<.001f,"rotation restore");
   Debug.Log("CB MENU PASS original flags/late child/replacement/nested view/cleanup/offset/rotation");
  }finally{
   Camera.onPreCull-=Before;Camera.onPostRender-=After;view.Restore();
   cam.targetTexture=null;
   foreach(var o in new Object[]{a,b,cam.gameObject,other.gameObject,rt,read,mat})Object.DestroyImmediate(o);
  }
 }
}
