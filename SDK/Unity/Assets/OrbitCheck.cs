using System;
using UnityEngine;
using com.volcano.characterbridge;
public static class OrbitCheck {
 static void Require(bool condition,string message){if(!condition)throw new Exception("Orbit "+message);}
 public static void Layout(Emote[] items){
  foreach(var size in new[]{new Vector2(1024,768),new Vector2(1280,720),new Vector2(1440,900),new Vector2(1920,1080),new Vector2(3440,1440),new Vector2(3840,2160)}){
   var w=new WheelState(items,WheelLayout.Initial(items));w.Show(0);
   for(int i=0;i<2;i++){
    if(i==1)w.ToggleEdit(1);
    w.Size(size.x,size.y);
    Require(Mathf.Approximately(w.scale*2,Mathf.Min(size.x/1190f,size.y/835f)),"diameter");
    Require((i==0?w.center.x>size.x*.5f:w.center.x<size.x*.5f)&&w.center.x>340*w.scale&&w.center.x+322*w.scale<size.x,"right");
    Require(w.center.y==size.y*.5f,"center");
    if(i==1)Require(w.panel.xMax<size.x&&w.panel.yMin>0&&w.panel.yMax<size.y&&w.panel.xMin>w.center.x+330*w.scale,"warehouse");
    for(int j=0;j<8;j++){
     w.Point(w.center+w.Direction(j)*200*w.scale,2);
     Require(w.hot==j,"sector");
    }
    w.Point(size*.5f,2);if(i==0)Require(w.hot==-1,"initial cursor");
   }
  }
  Debug.Log("PF WHEEL HALF PASS 6 resolutions, both layouts, boundaries");
 }
 public static void Run(Camera cam,Action<string> capture){
  var orbit=new DanceOrbit();var startPos=cam.transform.position;var startRot=cam.transform.rotation;
  var pivot=new Vector3(0,.93f,0);
  orbit.Start(0);
  for(int i=0;i<4;i++){
   orbit.Render(cam,pivot,0,1f/60);
   Require(Vector3.Dot(cam.transform.forward,(pivot-cam.transform.position).normalized)>.9999f,"aim");
   if(i==0)Require(cam.transform.position.z>1.5f,"front");
   capture("Orbit"+(90*i));
   orbit.After(cam);
   Require((cam.transform.position-startPos).sqrMagnitude<1e-7f&&Quaternion.Angle(cam.transform.rotation,startRot)<.08f,"restore");
   orbit.Look(90,0);
  }
  Require(Mathf.Abs(orbit.yaw-180)<.01f,"wrap");
  bool applied=false,restored=false;
  void Before(Camera c){if(c!=cam)return;orbit.Render(c,pivot,0,.02f);applied=(c.transform.position-startPos).sqrMagnitude>.0001f;}
  void After(Camera c){if(c!=cam)return;orbit.After(c);restored=(c.transform.position-startPos).sqrMagnitude<1e-7f;}
  Camera.onPreCull+=Before;Camera.onPostRender+=After;
  try{cam.Render();}finally{Camera.onPreCull-=Before;Camera.onPostRender-=After;orbit.Restore();}
  Require(applied&&restored,"camera events");
  Debug.Log("PF ORBIT CALLBACK PASS pre-cull and post-render");
  orbit.Look(0,360);Require(orbit.pitch==-36,"lower");orbit.Look(0,-360);Require(orbit.pitch==65,"upper");
  orbit.Start(0);
  Vector3 Shot(){
   orbit.Render(cam,pivot,0,1f);
   var pos=cam.transform.position;
   orbit.Restore();return pos;
  }
  var normal=Shot();
  orbit.Zoom(4);var close=Shot();
  Require(Vector3.Distance(pivot,close)<Vector3.Distance(pivot,normal)*.65f,"zoom in");
  orbit.Pan(3,4);var shifted=Shot();
  var local=Quaternion.Inverse(Quaternion.Euler(6,180,0))*(shifted-close);
  Require(local.x<-.01f&&local.y<-.01f&&Mathf.Abs(local.z)<.001f&&orbit.yaw==180&&orbit.pitch==6,"pan");
  orbit.Start(0);Require(Vector3.Distance(normal,Shot())<.0001f,"reset zoom/pan");
  orbit.Zoom(-4);Require(Vector3.Distance(pivot,Shot())>Vector3.Distance(pivot,normal),"zoom out");
  orbit.Start(0);
  Debug.Log("PF ORBIT PASS zoom, screen pan, restart reset");
  var wall=new GameObject("OrbitWall");wall.layer=29;
  wall.transform.position=new Vector3(0,1,1.2f);wall.AddComponent<BoxCollider>().size=new Vector3(2,3,.1f);
  Physics.SyncTransforms();
  orbit.Render(cam,pivot,1<<29,.02f);
  Require(cam.transform.position.z<1.1f&&cam.transform.position.z>.25f,"collision");
  orbit.Restore();wall.SetActive(false);UnityEngine.Object.Destroy(wall);
  var proxy=new GameObject("item");
  var sub=new GameObject("was hidden");sub.transform.SetParent(proxy.transform);
  var visible=proxy.AddComponent<MeshRenderer>();var hidden=sub.AddComponent<MeshRenderer>();hidden.forceRenderingOff=true;
  var stow=new HeldVisuals();stow.Set(proxy);stow.Set(proxy);
  Require(visible.forceRenderingOff&&hidden.forceRenderingOff,"hide");
  stow.Restore();stow.Restore();
  Require(!visible.forceRenderingOff&&hidden.forceRenderingOff,"preserve original");
  var body=new DanceBody();
  visible.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
  body.Show(visible,false);body.Show(hidden,true);
  Require(visible.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On&&hidden.forceRenderingOff,"third person");
  body.Restore();
  Require(visible.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly&&hidden.forceRenderingOff,"restore first person");
  UnityEngine.Object.Destroy(proxy);
  Debug.Log("PF ORBIT PASS 360, pitch, collision, render restore, held visuals");
 }
}