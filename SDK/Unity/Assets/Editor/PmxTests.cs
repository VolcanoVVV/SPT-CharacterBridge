using System;
using System.IO;
using System.Linq;
using UnityEngine;
using com.volcano.characterbridge;
using Object=UnityEngine.Object;

// Runs against the reloaded bundle, including the real Portrait material copies.
public static class PmxTests {
 static void Must(bool ok,string reason){if(!ok)throw new InvalidDataException("PMX QA "+reason);}
 public static void Verify(Rig rig,Portrait fx,Camera cam){
  var data=rig.P.art.role?.performance;
  if(data==null)return;
  var skin=rig.Skin;var mesh=skin.sharedMesh;
  if(rig.P.optics!=null)EyeSystemTests.Verify(rig.P,skin,fx);
  var cfg=data.sliders.Select(t=>t.value).ToArray();
  var bones=skin.bones;var poses=bones.Select(t=>new Pose(t.localPosition,t.localRotation)).ToArray();
  var baseMaterials=skin.sharedMaterials;
  var settings=JsonUtility.ToJson(data);
  var clone=PmxPerformance.Parse(settings);clone.Bind(skin);
  if(data.morphs.Length>0){
   clone.morphs[0].links=new[]{new PmxPerformance.Link{index=0,gain=1}};
   bool rejected=false;
   try{PmxPerformance.Parse(JsonUtility.ToJson(clone));}catch(InvalidDataException){rejected=true;}
   Must(rejected,"cycle");
  }
  data.Set("fade",0);data.Set("blink",0);data.Set("gaze",0);data.Set("breath",0);data.Set("motion",0);
  int used=0,uv=0,materials=0,group=0,driven=0;
  var snap=new Mesh();
  var folder="../Build/Performance/";
  Directory.CreateDirectory(folder);
  Color32[] Shot(string name){
   Must(fx.Prepare(cam,0,0),"camera rejected");cam.Render();
   var rt=cam.targetTexture;var prior=RenderTexture.active;
   var t=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
   try{
    RenderTexture.active=rt;t.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);t.Apply();
    File.WriteAllBytes(folder+name+".png",t.EncodeToPNG());
    var pixels=t.GetPixels32();
    Must(pixels.Count(c=>c.r>249&&c.b>249&&c.g<8)<32,"magenta "+name);
    return pixels;
   }finally{RenderTexture.active=prior;Object.DestroyImmediate(t);}
  }
  // Editor Camera.Render may reuse the first GPU skin buffer throughout a batch frame.
  // Freeze the real CPU-deformed mesh at the selected pose and draw with the same Portrait.
  Color32[] PoseShot(string name){
   var go=new GameObject("Pose readback"){layer=skin.gameObject.layer};
   go.transform.SetParent(skin.transform,false);
   var posed=new Mesh();var frozen=Object.Instantiate(skin.sharedMesh);
   var enabled=skin.enabled;
   try{
    skin.BakeMesh(posed);
    frozen.ClearBlendShapes();frozen.vertices=posed.vertices;frozen.normals=posed.normals;
    if(posed.tangents.Length==posed.vertexCount)frozen.tangents=posed.tangents;
    frozen.bindposes=bones.Select(t=>t.worldToLocalMatrix*skin.transform.localToWorldMatrix).ToArray();
    frozen.boneWeights=Enumerable.Repeat(new BoneWeight{boneIndex0=0,weight0=1},frozen.vertexCount).ToArray();
    var sm=go.AddComponent<SkinnedMeshRenderer>();sm.sharedMesh=frozen;sm.bones=bones;sm.rootBone=skin.transform;
    sm.sharedMaterials=skin.sharedMaterials;sm.updateWhenOffscreen=true;sm.localBounds=skin.localBounds;
    skin.enabled=false;fx.Track(sm,null);fx.SetPreview(sm,true);
    return Shot(name);
   }finally{
    skin.enabled=enabled;Object.DestroyImmediate(go);fx.Tick();
    Object.DestroyImmediate(frozen);Object.DestroyImmediate(posed);
   }
  }
  int Diff(Color32[] a,Color32[] b){
   int n=0;for(int i=0;i<a.Length;i++)if(Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b)>3)n++;return n;
  }
  using(var player=new PmxPlayer(data,skin,fx)){
   var paint=skin.sharedMaterials;
   Must(paint!=null&&paint.Length==baseMaterials.Length,"portrait");
   var owner=skin.sharedMesh;
   var baseline=mesh.uv;
   for(int i=0;i<data.morphs.Length;i++){
    var m=data.morphs[i];
    data.Set("index",i);data.Set("weight",1);player.Step(0);
    if(!string.IsNullOrEmpty(m.shape)){
     Must(Math.Abs(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(m.shape))-100)<.01f,"vertex "+i);
     used++;
    }
    if(m.type==3&&m.ids.Length>0){
     var moved=owner.uv;
     Must(m.ids.All(j=>!float.IsNaN(moved[j].x)),"uv finite");
     if(m.ids.Any(j=>Vector2.Distance(moved[j],baseline[j])>.00001f))uv++;
    }
    if(m.type==8&&paint.Any(v=>v.GetVector("_CBTint")!=Vector4.one||v.GetVector("_CBGloss")!=Vector4.zero||v.GetVector("_CBEdge")!=Vector4.one))materials++;
    if(m.type==0&&m.links.Any(l=>!string.IsNullOrEmpty(data.morphs[l.index].shape)&&Math.Abs(l.gain)>.001f)){
     Must(m.links.Any(l=>!string.IsNullOrEmpty(data.morphs[l.index].shape)&&Math.Abs(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(data.morphs[l.index].shape)))>.001f),"group "+i);group++;
    }
    if(m.type==2&&bones.Where((t,j)=>Quaternion.Angle(t.localRotation,poses[j].rotation)>.01f||Vector3.Distance(t.localPosition,poses[j].position)>.000001f).Any())driven++;
   }
   data.Set("weight",0);player.Step(0);player.Restore();
   var first=data.morphs.FirstOrDefault(m=>!string.IsNullOrEmpty(m.shape));
   if(first!=null){
    data.Set("index",Array.IndexOf(data.morphs,first));
    int idx=mesh.GetBlendShapeIndex(first.shape);
    data.Set("fade",.18f);data.Set("weight",1);player.Step(.02f);
    float partial=skin.GetBlendShapeWeight(idx);
    Must(partial>0&&partial<100,"transition");
    data.Set("weight",0);data.Set("fade",0);player.Step(0);player.Restore();
    Must(Math.Abs(skin.GetBlendShapeWeight(idx))<.001f,"transition reset");
   }
   Must(owner.uv.SequenceEqual(baseline),"UV reset");
   for(int i=0;i<bones.Length;i++)Must(Vector3.Distance(bones[i].localPosition,poses[i].position)<.00001f&&Mathf.Abs(Quaternion.Dot(poses[i].rotation,bones[i].localRotation))>.99999f,"pose reset");
   data.Set("surface",0);data.Set("fx",0);player.Step(0);
   var flat=Shot("Base");
   data.Set("surface",1);player.Step(0);var painted=Shot("Finish");
   data.Set("fx",1);player.Step(.18f);var glowing=Shot("Effects");
   var count=skin.GetComponentsInChildren<MeshRenderer>(true).Count(t=>t.enabled&&t.name=="CB local particles");
   if(data.emitters.Length>0)Must(count==data.emitters.Count(e=>e.action<=0),"emitter lifecycle");
   player.Step(.18f);var movedFX=Shot("Moving");
   Debug.Log($"KIT PMX IMAGE finish={Diff(flat,painted)} effect={Diff(painted,glowing)} animated={Diff(glowing,movedFX)} emitters={count}");
   data.Set("fx",0);player.Step(0);
   var target=data.emotions.FirstOrDefault(e=>e.targets.Any(t=>!string.IsNullOrEmpty(data.morphs[t.index].shape)));
   if(target!=null){
    skin.BakeMesh(snap);var neutral=snap.vertices;
    var pivot=bones.First(t=>t.name=="head").position;
    cam.transform.position=pivot+new Vector3(.03f,.042f,1.65f);
    cam.transform.LookAt(pivot+new Vector3(0,.055f,0));cam.fieldOfView=13;
    var front=PoseShot("Calm");
    data.Set(target.id,1);player.Step(.1f);
    var smile=PoseShot("Emotion");
    Debug.Log("KIT PMX FACE pixels="+Diff(front,smile));skin.BakeMesh(snap);var expression=snap.vertices;
    int diff=expression.Where((v,i)=>Vector3.Distance(v,neutral[i])>1e-6f).Count();
    Debug.Log("KIT expression "+target.name+" moved="+diff);
    if(diff<=0)Debug.LogWarning("KIT REVIEW 表情受抵消或未驱动可见顶点");
    if(Diff(front,smile)==0)Debug.LogWarning("KIT REVIEW 当前表情在正面无可见变化");
    data.Set(target.id,0);
    foreach(var emotion in data.emotions){
     data.Set(emotion.id,1);player.Step(0);
     PoseShot("Expression-"+emotion.id);
     data.Set(emotion.id,0);
    }
    if(data.blink>=0){
     data.Set("index",data.blink);data.Set("weight",1);player.Step(0);
     var blink=PoseShot("Blink");
     Debug.Log("KIT PMX BLINK pixels="+Diff(front,blink));
     data.Set("weight",0);
    }
    data.Set("fade",.18f);player.Step(.01f);
    Must(data.Get("fade")>0,"transition");
    data.Set("fade",0);player.Step(0);
   }
   data.Set("breath",1);data.Set("motion",1);
   player.Step(.12f);
   if(data.effects.Length>0){
    var slot=data.effects[0].slot;
    var a=paint[slot].GetVector("_CBPulse");player.Step(.13f);
    if(data.effects[0].action<=0&&data.effects[0].speed!=0&&data.Get("pace")>0)
     Must(paint[slot].GetVector("_CBPulse").x!=a.x,"frozen material");
   }
   player.Restore();
   if(data.emitters.Length>0){
    player.Step(0,14,.45f);
    Must(skin.GetComponentsInChildren<MeshRenderer>(true).Count(t=>t.name=="CB local particles"&&t.enabled)==data.emitters.Count(e=>e.action==14||e.action<0),"emitter gating");
    player.Restore();
   }
   Debug.Log($"KIT PMX PASS total={data.morphs.Length} vertex={used} group={group} bone={driven} UV={uv} material={materials} tracks={data.tracks.Length} FX={data.effects.Length} controls={data.sliders.Length}");
  }
  Must(skin.sharedMesh==mesh&&skin.sharedMaterials.SequenceEqual(baseMaterials),"resources not restored");
  Object.DestroyImmediate(snap);
  for(int i=0;i<cfg.Length;i++)data.sliders[i].value=cfg[i];
  // An optional silent validation reel. No timeline or controls are written into the user's config.
  if(Environment.GetEnvironmentVariable("CB_PMX_REEL")=="1"){
   Directory.CreateDirectory(folder+"Frames");
   var head=bones.First(t=>t.name=="head");
   var pivot=head.position;
   cam.transform.position=pivot+new Vector3(.02f,.038f,1.65f);
   cam.transform.LookAt(pivot+new Vector3(0,.027f,0));cam.fieldOfView=19;
   data.Set("fade",0);data.Set("gaze",.8f);
   using(var actor=new PmxPlayer(data,skin,fx)){
    for(int n=0;n<180;n++){
     float t=n/24f;
     float Gate(float a,float b,float ramp)=>Mathf.SmoothStep(0,1,(t-a)/ramp)*Mathf.SmoothStep(1,0,(t-b)/ramp);
     data.Set("joy",.94f*Gate(.2f,1.4f,.56f)+.42f*Gate(5.3f,6.5f,.65f));
     data.Set("surprise",.89f*Gate(2.2f,3.35f,.41f));
     data.Set("blush",.85f*Gate(4.12f,6.35f,.65f));
     data.Set("sad",.7f*Gate(3.92f,4.7f,.45f));
     if(data.blink>=0){
      data.Set("index",data.blink);
      data.Set("weight",Gate(1.9f,1.99f,.085f)+Gate(3.82f,3.92f,.075f)+Gate(5.17f,5.28f,.078f));
     }
     actor.Step(1f/24);PoseShot("Frames/"+n.ToString("D3"));
    }
   }
   for(int i=0;i<cfg.Length;i++)data.sliders[i].value=cfg[i];
   Debug.Log("KIT REEL PASS 180");
  }
  var secondary=new SecondaryMotion(rig,19);
  var report=new System.Collections.Generic.List<string>{"hz,frame,seconds,maxAngularChange,trackedBones"};
  var selected=bones.Where(t=>data.springs.Any(q=>q.bone==t.name)).ToArray();
  var rest=selected.Select(t=>t.localRotation).ToArray();
  foreach(int hz in new[]{30,60,120}){
   using(var player=new PmxPlayer(data,skin,fx)){
    for(int f=0;f<hz;f++){
     player.Restore();rig.UpdatePose();
     var anchor=bones.First(t=>t.name==rig.P.root);
     anchor.localPosition+=new Vector3(.012f*Mathf.Sin(6.2831853f*f/hz),0,0);
     secondary.Step(1f/hz,1,1,1,true,true);player.Step(1f/hz);
     float peak=0;
     for(int j=0;j<selected.Length;j++)peak=Mathf.Max(peak,Quaternion.Angle(rest[j],selected[j].localRotation));
     report.Add(FormattableString.Invariant($"{hz},{f+1},{(f+1f)/hz:F5},{peak:F4},{selected.Length}"));
     foreach(var b in bones)Must(Mathf.Abs(1-Quaternion.Dot(b.localRotation,b.localRotation))<.001f&&b.localPosition.sqrMagnitude<100,"nonfinite pose "+b.name);
    }
    Debug.Log("KIT PMX motion Hz="+hz+" samples="+hz+" nodes="+secondary.Count+" phase="+player.Phase);
   }
  }
  secondary.Stop();rig.UpdatePose();
  File.WriteAllLines(folder+"Motion.csv",report);
 }
}
