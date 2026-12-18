using UnityEngine;
namespace com.volcano.characterbridge {
public sealed partial class Plugin {
 Material handLines;
 void DrawContacts(Camera cam){
  if(!cam)return;
  foreach(var pair in layers){
   var r=pair.Key;
   if(!r.Preview&&(!pair.Value.actor||!pair.Value.actor.IsYourPlayer))continue;
   if(!r.Showing||!r.Skin||!ExternalView(r,pair.Value)||!pair.Value.scaledItem||
    (cam.cullingMask&(1<<r.Skin.gameObject.layer))==0||pair.Value.pack.bindings.hands["debug"]<.5f)continue;
   DrawMarkers(cam,r.LeftContact,r.RightContact);
  }
  foreach(var pair in armSkins){
   var s=pair.Key;
   if(!s||!s.isVisible||!s.enabled||(cam.cullingMask&(1<<s.gameObject.layer))==0||pair.Value.pack.bindings.hands["debug"]<.5f)continue;
   if(pair.Value.fit.Driver is FirstPersonHands.Binding b)DrawMarkers(cam,b.Markers(0),b.Markers(1));
  }
 }
 void DrawMarkers(Camera camera,Rig.ContactSample left,Rig.ContactSample right){
  if(left.weight+right.weight<=0)return;
  if(!handLines){
   var shader=Shader.Find("Hidden/Internal-Colored");if(!shader)return;
   handLines=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
   handLines.SetInt("_ZWrite",0);handLines.SetInt("_ZTest",(int)UnityEngine.Rendering.CompareFunction.Always);
  }
  if(!handLines.SetPass(0))return;
  GL.PushMatrix();
  try{
   GL.LoadOrtho();GL.Begin(GL.LINES);
   try{Mark(camera,left);Mark(camera,right);}finally{GL.End();}
  }finally{GL.PopMatrix();}
 }
 static void Mark(Camera cam,Rig.ContactSample s){
  if(s.weight<=0)return;
  Line(cam,s.target,s.actual,new Color(1,.45f,0));
  if(s.digits>0)Line(cam,s.thumbTarget,s.thumb,new Color(.85f,.24f,1));
 }
 static void Line(Camera cam,Vector3 a,Vector3 b,Color color){
  var p=cam.WorldToViewportPoint(a);var q=cam.WorldToViewportPoint(b);
  if(p.z<=0||q.z<=0)return;
  p.z=q.z=0;
  Vector3 x=Vector3.right*(4f/Mathf.Max(1,cam.pixelWidth)),y=Vector3.up*(4f/Mathf.Max(1,cam.pixelHeight));
  GL.Color(Color.white);GL.Vertex(p);GL.Vertex(q);
  GL.Color(Color.green);GL.Vertex(p-x);GL.Vertex(p+x);GL.Vertex(p-y);GL.Vertex(p+y);
  GL.Color(color);GL.Vertex(q-x-y);GL.Vertex(q+x+y);GL.Vertex(q+x-y);GL.Vertex(q-x+y);
 }
}
}
