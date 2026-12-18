using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using com.volcano.characterbridge;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
public static class VerifyBridge {
 static void Check(bool b,string msg){if(!b)throw new Exception(msg);}
 static void Shot(string name,RenderingPath path,Vector3 focus,Vector3 offset){
  var c=new GameObject("QA").AddComponent<Camera>();c.renderingPath=path;c.allowHDR=true;
  c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.44f,.405f,.26f);
  c.transform.position=focus+offset;c.transform.LookAt(focus);c.fieldOfView=29;
  var rt=RenderTexture.GetTemporary(760,940,24,RenderTextureFormat.ARGB32);c.targetTexture=rt;
  c.Render();Check(c.actualRenderingPath==path,"Path");
  RenderTexture.active=rt;var im=new Texture2D(760,940,TextureFormat.RGB24,false);
  im.ReadPixels(new Rect(0,0,760,940),0,0);im.Apply();var px=im.GetPixels32();
  int pink=px.Count(x=>x.r>180&&x.g<35&&x.b>180),light=px.Count(x=>x.g>135);
  Debug.Log($"PF {name} pink={pink} lit={light}");
  File.WriteAllBytes("../"+name+".png",im.EncodeToPNG());
  Check(pink==0&&light>800,"Render");
  RenderTexture.active=null;c.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(c.gameObject);
 }
 public static void Run(){
  string id=System.Environment.GetEnvironmentVariable("CB_ROLE");
  if(!System.Text.RegularExpressions.Regex.IsMatch(id ?? "", "^[A-Za-z][A-Za-z0-9]{1,29}$"))throw new System.InvalidOperationException("Set CB_ROLE");
  var rendererCore=AssetBundle.LoadFromFile(Path.GetFullPath(BuildBridge.Stage+"characterbridge-render.bundle"));Check(rendererCore&&rendererCore.LoadAllAssets<Shader>().Length==2,"shared shader library");
  var pack=AssetBundle.LoadFromFile(Path.GetFullPath(PackExporter.AssetPath(id)));Check(pack,"AssetBundle");
  var p=CharacterAsset.Read(pack,CharacterAsset.Key(id));var matcher=new Matcher(p);
  var prefab=pack.LoadAllAssets<GameObject>().Single();
  var inputs=new List<SkinnedMeshRenderer>();
  var names=File.ReadAllLines("../Input/upper.paths").Select(x=>x.Split('/').Last()).ToArray();
  var driver=new GameObject("Driver");var bones=names.Select(n=>new GameObject(n).transform).ToArray();
  foreach(string part in new[]{"head","top","bottom"}){
   var ab=AssetBundle.LoadFromFile(Path.GetFullPath("../Input/Host/"+part+".bundle"));Check(ab,part);
   var source=ab.LoadAllAssets<GameObject>().Single().GetComponentInChildren<SkinnedMeshRenderer>();
   var r=new GameObject(part).AddComponent<SkinnedMeshRenderer>();r.sharedMesh=source.sharedMesh;r.sharedMaterials=source.sharedMaterials;
   r.bones=bones;r.rootBone=bones[0];inputs.Add(r);
  }
  var bind=inputs[0].sharedMesh.bindposes;
  for(int i=0;i<bones.Length;i++){
   var m=bind[i].inverse;bones[i].SetParent(driver.transform,false);bones[i].SetPositionAndRotation(m.GetColumn(3),m.rotation);
  }
  var paths=File.ReadAllLines("../Input/upper.paths");
  for(int i=0;i<paths.Length;i++){
   var parent=paths.Where(x=>paths[i].StartsWith(x+"/")).OrderByDescending(x=>x.Length).FirstOrDefault();
   if(parent!=null)bones[i].SetParent(bones[Array.IndexOf(paths,parent)],true);
  }
  Transform Find(string n)=>bones[Array.IndexOf(names,"Base Human"+n)];
  Check(!matcher.Groups(inputs.Take(2)).Any(),"partial match");
  var other=new GameObject("Base HumanPelvis");var mismatched=(Transform[])bones.Clone();mismatched[0]=other.transform;
  inputs[2].bones=mismatched;Check(!matcher.Groups(inputs).Any(),"mixed avatars");inputs[2].bones=bones;
  var group=matcher.Groups(inputs).Single();var backup=bones.Select(x=>x.localToWorldMatrix).ToArray();
  RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.white*.48f;
  var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=.72f;sun.transform.rotation=Quaternion.Euler(55,144,0);
  using(var rig=new Rig(p,prefab,group)){
   rig.Show();Check(group.All(x=>x.forceRenderingOff)&&rig.Model.activeInHierarchy,"visibility");
   Check(!matcher.Groups(inputs).Any(),"no duplicates");
   Check(rig.Skin.bones.Length==323&&rig.Skin.sharedMesh.blendShapeCount==90,"source rig");
   var skin=rig.Skin;var mesh=skin.sharedMesh;
   Check(mesh.triangles.Length==40459*3 && mesh.GetBonesPerVertex().ToArray().Max()==8,"source weights");
   Check(skin.sharedMaterials.All(m=>m.HasProperty("_View")&&m.GetTexture("_View")&&m.FindPass("OpaqueDeferred")>=0),"material");
   var src=skin.bones.ToDictionary(t=>t.name);
   float Width()=>Vector3.Distance(src["upperarm_l"].position,src["upperarm_r"].position)/p.scale;
   float width=Width();
   Debug.Log($"PF shoulder={width:F6} contact={rig.MaxContactError:F5} unreachable={rig.MaxUnreachable:F5}");
   Check(Mathf.Abs(width-.2607411f)<.001f,"shoulder");
   Check(bones.Select((t,i)=>t.localToWorldMatrix==backup[i]).All(x=>x),"mutated driver");
   var baked=new Mesh();skin.BakeMesh(baked);var rest=baked.vertices;
   Check(rest.All(v=>!float.IsNaN(v.x+v.y+v.z)),"invalid coordinates");
   var discrepancyHead=src["head"].position.y-Find("Head").position.y;
   var discrepancyShoulder=src["upperarm_l"].position.y-Find("LUpperarm").position.y;
   float Sole()=>baked.vertices.Min(v=>skin.transform.TransformPoint(v).y);
   Debug.Log($"PF stature headDelta={discrepancyHead:F5} shoulderDelta={discrepancyShoulder:F5} sole={Sole():F5} headY={src["head"].position.y:F4}");
   Shot("Bind",RenderingPath.DeferredShading,new Vector3(0,.93f,0),new Vector3(0,0,4));
   foreach(var s in new[]{"L","R"}){
    var a=Find(s+"Upperarm");var b=Find(s+"Forearm1");
    var direction=new Vector3(s=="L"?-.31f:.31f,-1,-.11f);
    a.rotation=Quaternion.FromToRotation(b.position-a.position,direction)*a.rotation;
   }
   Find("Head").Rotate(Vector3.up,18,Space.World);
   rig.UpdatePose();skin.BakeMesh(baked);
   int changes=rest.Zip(baked.vertices,(x,y)=>Vector3.Distance(x,y)).Count(v=>v>.001f);
   Debug.Log($"PF moved={changes} width={Width():F6} contact={rig.MaxContactError:F5} unreachable={rig.MaxUnreachable:F5}");
   Check(changes>6000&&Mathf.Abs(Width()-width)<.0001f,"motion");
   // Editor batch cameras may retain the previous GPU pose until the next frame.
   var snapshot=new GameObject("CurrentPose");snapshot.transform.SetPositionAndRotation(skin.transform.position,skin.transform.rotation);snapshot.transform.localScale=skin.transform.lossyScale;
   snapshot.AddComponent<MeshFilter>().sharedMesh=baked;snapshot.AddComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;
   skin.enabled=false;
   Debug.Log("PF wrist "+src["hand_l"].position.ToString("F4")+" goal "+Find("LPalm").position.ToString("F4"));
   Debug.Log($"PF pose sole={Sole():F4} footY={src["foot_l"].position.y:F4} shoulderY={src["upperarm_l"].position.y:F4}");
   Shot("Pose",RenderingPath.DeferredShading,new Vector3(0,.94f,0),new Vector3(.35f,.23f,4));
   Shot("Detail",RenderingPath.DeferredShading,new Vector3(0,1.385f,0),new Vector3(-.58f,.10f,1.94f));
   Shot("Forward",RenderingPath.Forward,new Vector3(0,1.385f,0),new Vector3(-.58f,.10f,1.94f));
   Object.DestroyImmediate(snapshot);skin.enabled=true;
   var lengths=p.chains.Select(x=>Vector3.Distance(src[x.start].position,src[x.mid].position)).ToArray();
   float maxError=0,drift=0;
   for(int i=0;i<120;i++){
    Find("LUpperarm").Rotate(0,0,1,Space.World);Find("LThigh1").Rotate(.4f,0,0,Space.World);
    driver.transform.position+=new Vector3(.01f,0,0);driver.transform.Rotate(0,1,0);
    rig.UpdatePose();
    maxError=Mathf.Max(maxError,rig.MaxContactError-rig.MaxUnreachable);
    Check(Vector3.Distance(rig.RootTarget,src["pelvis"].position)<.0001f,"pelvis");
    for(int j=0;j<p.chains.Length;j++){
     var t=p.chains[j];drift=Mathf.Max(drift,Mathf.Abs(lengths[j]-Vector3.Distance(src[t.start].position,src[t.mid].position)));
    }
   }
   Debug.Log($"PF sweep extraContact={maxError:F6} boneLengthDrift={drift:F7}");
   Check(drift<.0001f&&maxError<.001f,"sweep");
   RecipeTests.Run(rig,pack,rendererCore);
   inputs[1].enabled=false;Check(!rig.Valid(),"unequip");
  }
  Check(inputs.All(r=>!r.forceRenderingOff),"restore");
  Debug.Log("PF BRIDGE PASS");
 }
}

