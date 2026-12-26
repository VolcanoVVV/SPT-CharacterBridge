using UnityEngine;
using CharacterBridge;
using Object=UnityEngine.Object;
public static class OrbitTests {
 static void Check(bool ok,string name){if(!ok)throw new System.Exception(name);}
#if !CB_DANCE_TEST
 public static void All(){Run();AllMotion.Run();}
#endif
 public static void Run(){
  var rig=new GameObject("Rig");
  var cam=new GameObject("Gameplay").AddComponent<Camera>();
  var other=new GameObject("Aux").AddComponent<Camera>();
  var rt=new RenderTexture(320,180,24,RenderTextureFormat.ARGBHalf);
  cam.enabled=false;other.enabled=false;cam.targetTexture=rt;cam.allowHDR=true;
  cam.renderingPath=RenderingPath.DeferredShading;cam.fieldOfView=75;
  var witness=cam.gameObject.AddComponent<OrbitWitness>();
  var tr=cam.transform;tr.SetParent(rig.transform,false);
  rig.transform.SetPositionAndRotation(new Vector3(33,1,23),Quaternion.Euler(0,37,0));
  tr.localPosition=new Vector3(.28f,1.5f,-1.6f);tr.localRotation=Quaternion.Euler(4,0,0);
  var home=tr.localPosition;var rot=tr.localRotation;
  var orbit=new DanceOrbit();var pivot=rig.transform.position+Vector3.up*.93f;
  var early=Vector3.zero;var late=Vector3.zero;
  bool staged=false;float dt=1f/60,weight=1;
  void Observe(Camera x){if(x==cam)early=x.transform.position;}
  void Apply(Camera x){if(x==cam){if(staged)OrbitWitness.Stage(orbit,x,pivot,dt,weight);else orbit.Render(cam,pivot,0,1f/60,1,1);}}
  void Draw(Camera x){if(x==cam)late=x.transform.position;}
  void End(Camera x){orbit.After(x);}
  Camera.onPreCull+=Observe;Camera.onPreCull+=Apply;Camera.onPreRender+=Draw;Camera.onPostRender+=End;
  try{
   orbit.Start(37);orbit.Look(171,14);
   cam.Render();
   Check(witness.images==1,"image observer");
   Debug.Log($"ORBIT BEFORE early={Vector3.Distance(early,late):F3}m cull={Vector3.Distance(witness.preCull,late):F3}m render={Vector3.Distance(witness.preRender,late):F3}m image={Vector3.Distance(witness.image,late):F3}m");
   Check(tr.localPosition==home&&tr.localRotation==rot,"legacy restore");
   Check(Vector3.Distance(witness.image,late)>.1f,"original timing did not reproduce");
   staged=true;
   foreach(int hz in new[]{30,60,120}){
    dt=1f/hz;witness.images=0;float worst=0;
    orbit.Start(37);orbit.Zoom(2);orbit.Pan(.25f,.5f);
    for(int j=0;j<13;j++){
     weight=j<=6?j/6f:(12-j)/6f;
     orbit.Look(24,2);
     OrbitWitness.Stage(orbit,cam,pivot,dt,weight);
     var view=tr.position;
     var orientation=tr.rotation;
     orbit.After(other);
     Check(other.transform.position==Vector3.zero&&tr.position==view,"other camera");
     for(int k=0;k<2;k++){
      cam.Render();
      Check(tr.position==view&&tr.rotation==orientation,"camera changed on repeated render");
      foreach(var pt in new[]{early,witness.preCull,witness.preRender,late,witness.image})
       worst=Mathf.Max(worst,Vector3.Distance(pt,view));
     }
     orbit.Restore();
     Check(tr.localPosition==home&&tr.localRotation==rot,"native recovery");
    }
    Check(worst<.0001f&&witness.images==26,"stage drift");
    Debug.Log($"ORBIT AFTER hz={hz} captures={witness.images} worst={worst:F6}m");
   }
   // An early object culler sees the native FPS transform after Restore().
   // Its visibility set must also cover the reverse view behind the actor.
   var snapshot=new OrbitFrustum();
   orbit.Start(37);
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   var behind=new Bounds(pivot-rig.transform.forward*5,Vector3.one*.3f);
   snapshot.Capture(cam,70);
   var planes=snapshot.Read(cam,70);
   var native=GeometryUtility.CalculateFrustumPlanes(cam);
   Check(planes!=null&&GeometryUtility.TestPlanesAABB(planes,behind),"reverse visibility");
   for(int i=0;i<6;i++)
    Check(Vector3.Dot(planes[i].normal,native[i].normal)>.9999f&&Mathf.Abs(planes[i].distance-native[i].distance)<.5f,"plane "+i);
   orbit.Restore();
   Check(!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam),behind),"native cull fixture");
   Check(snapshot.Read(other,71)==null&&snapshot.Read(cam,71)==planes&&snapshot.Read(cam,72)==null,"frustum scope");
   snapshot.Clear();
   Check(snapshot.Read(cam,70)==null,"frustum release");
   Debug.Log("ORBIT VISIBILITY PASS native=culled orbit=visible stale=discarded");
   // Simulate a render stack caching a first-person frustum, followed by
   // another write just before cull. Neither may hide the reverse shot.
   var fps=cam.cullingMatrix;
   var custom=Matrix4x4.Translate(new Vector3(.1f,0,0))*fps;
   foreach(bool enabled in new[]{true,false}){
    cam.useOcclusionCulling=enabled;cam.cullingMatrix=custom;
    Check(!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam.cullingMatrix),behind),"stale matrix fixture");
    OrbitWitness.Stage(orbit,cam,pivot,dt,1);
    cam.cullingMatrix=fps;
    OrbitWitness.Stage(orbit,cam,pivot,dt,1);
    Check(!cam.useOcclusionCulling&&GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam.cullingMatrix),behind),"cached FPS cull");
    orbit.Restore();
    Check(cam.useOcclusionCulling==enabled&&cam.cullingMatrix.Equals(custom),"visibility restore");
    cam.ResetCullingMatrix();
   }
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   cam.cullingMatrix=custom;orbit.Restore();
   Check(cam.cullingMatrix.Equals(custom),"new matrix owner");
   cam.ResetCullingMatrix();
   Debug.Log("ORBIT CACHED MATRIX PASS reverse=visible restore=exact takeover=preserved");
   var nativeView=cam.worldToCameraMatrix;
   var cachedView=Matrix4x4.Translate(new Vector3(.25f,0,0))*nativeView;
   cam.worldToCameraMatrix=cachedView;
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   Check(GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam.cullingMatrix),behind),"cached world view");
   var orbitView=cam.worldToCameraMatrix;
   cam.worldToCameraMatrix=nativeView;
   cam.cullingMatrix=fps;
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   Check(cam.worldToCameraMatrix.Equals(orbitView)&&
       GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam.cullingMatrix),behind),"late view override");
   orbit.Restore();
   Check(cam.worldToCameraMatrix.Equals(cachedView),"custom view restore");
   cam.ResetWorldToCameraMatrix();
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   cam.worldToCameraMatrix=cachedView;
   orbit.Restore();
   Check(cam.worldToCameraMatrix.Equals(cachedView),"new view owner");
   cam.ResetWorldToCameraMatrix();
   Debug.Log("ORBIT WORLD VIEW PASS");
   var eye=new OrbitEye();
   var eyeTransform=new GameObject("ControllerEye").transform;
   eyeTransform.SetParent(rig.transform,false);
   eyeTransform.localPosition=home;eyeTransform.localRotation=rot;
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   Check(eye.Apply(eyeTransform,cam),"controller eye unavailable");
   Check(Vector3.Distance(eyeTransform.position,tr.position)<.0001f&&eyeTransform.rotation==tr.rotation,"controller pose");
   var sampledPosition=tr.position;var sampledRotation=tr.rotation;
   var parentRotation=rig.transform.rotation;
   rig.transform.rotation=Quaternion.Euler(0,105,0);
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   Check(Vector3.Distance(tr.position,sampledPosition)<.0001f&&tr.rotation==sampledRotation,"animated camera parent");
   rig.transform.rotation=parentRotation;
   eye.Restore();orbit.Restore();
   Check(eyeTransform.localPosition==home&&eyeTransform.localRotation==rot&&tr.localPosition==home,"controller restore");
   Check(!eye.Apply(rig.transform,cam),"moved camera root");
   Check(eye.Apply(eyeTransform,cam),"controller reacquire");
   eyeTransform.localPosition=Vector3.one;
   eye.Restore();Check(eyeTransform.localPosition==Vector3.one,"controller takeover");
   Debug.Log("ORBIT CONTROLLER PASS eye=aligned parent=stable release=exact");
   // Verify actual pixels, not just the plane math. This prop is behind
   // the native eye and inside the reversed camera's field of view.
   var prop=GameObject.CreatePrimitive(PrimitiveType.Cube);
   var mat=new Material(Shader.Find("Unlit/Color")){color=Color.red};
   var pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
   var oldTarget=RenderTexture.active;
   try{
    prop.transform.position=behind.center;
    prop.GetComponent<Renderer>().sharedMaterial=mat;
    cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
    int RedPixels(){
     cam.Render();RenderTexture.active=rt;
     pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);pixels.Apply();
     int count=0;
     foreach(var p in pixels.GetPixels32())if(p.r>150&&p.g<40&&p.b<40)count++;
     return count;
    }
    OrbitWitness.Stage(orbit,cam,pivot,dt,1);
    Camera.onPreCull-=Apply;
    cam.cullingMatrix=fps;
    int stale=RedPixels();
    cam.worldToCameraMatrix=cachedView;
    Camera.onPreCull+=Apply;
    int fixedCount=RedPixels();
    Debug.Log($"ORBIT PIXELS stale={stale} refreshed={fixedCount}");
    Check(stale==0&&fixedCount>25,"reverse prop missing");
   }finally{
    orbit.Restore();RenderTexture.active=oldTarget;
    Object.DestroyImmediate(prop);Object.DestroyImmediate(mat);Object.DestroyImmediate(pixels);
   }
   // An interrupted draw, external pose takeover and camera reparenting.
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   var replacement=new Vector3(.35f,1.44f,-1.3f);
   tr.localPosition=replacement;orbit.Restore();
   Check(tr.localPosition==replacement&&tr.localRotation==rot,"late camera owner");
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   tr.localPosition=home;OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   orbit.Restore();Check(tr.localPosition==home,"late native pose");
   OrbitWitness.Stage(orbit,cam,pivot,dt,1);
   tr.SetParent(other.transform,true);var otherLocal=tr.localPosition;orbit.Restore();
   Check(tr.localPosition==otherLocal,"reparent");
   tr.SetParent(rig.transform,false);
   Debug.Log("ORBIT PASS");

  }finally{
   Camera.onPreCull-=Observe;Camera.onPreCull-=Apply;Camera.onPreRender-=Draw;Camera.onPostRender-=End;
   cam.targetTexture=null;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(other.gameObject);Object.DestroyImmediate(rig);
  }
 }
}
