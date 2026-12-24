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
   // 5.0 ObjectCulling combines its view list restrictively. The hideout
   // dance therefore uses a conservative world-sized view instead of adding
   // the orbit frustum. Keep this geometry fixture independent of IL2CPP.
   const float extent=100000f;
   var broad=new Plane[]{
    new Plane(Vector3.right,new Vector3(-extent,0,0)),
    new Plane(Vector3.left,new Vector3(extent,0,0)),
    new Plane(Vector3.up,new Vector3(0,-extent,0)),
    new Plane(Vector3.down,new Vector3(0,extent,0)),
    new Plane(Vector3.forward,new Vector3(0,0,-extent)),
    new Plane(Vector3.back,new Vector3(0,0,extent))};
   Check(GeometryUtility.TestPlanesAABB(broad,new Bounds(new Vector3(50000,-50000,-50000),Vector3.one)),"broad hideout view");
   Check(!GeometryUtility.TestPlanesAABB(broad,new Bounds(new Vector3(extent+10,0,0),Vector3.one)),"broad view boundary");
   Debug.Log("ORBIT CONSERVATIVE VIEW PASS extent=100000");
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
