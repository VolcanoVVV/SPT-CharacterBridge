using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Diz.Skinning;
using EFT.Visual;
public class StarterHost {
 static void Log(string x)=>Debug.Log("PF "+x);
 static string[] parts={"head","top","bottom","hands"};
 static string id;
 static string Dest=>"../ServerTemplates/"+id+"/Volcano-"+id+"/bundles/volcano_"+id.ToLowerInvariant();
 [Serializable] public class Frame {public string name;public Vector3 position;public Quaternion rotation;}
 [Serializable] public class Host {public Frame[] bones;}
 [Serializable] public class Surface {public PmxSurface mmd;public string lit;public float[] tint;}
 [Serializable] public class Source {public Surface[] materials;}
 static Surface[] slots;
 static string Table(string part)=>part=="hands"?"hand":"upper";
 static string[] Paths(string part)=>File.ReadAllLines("../Author/"+Table(part)+".paths");
 static Transform[] Rig(string part){
  var frames=JsonUtility.FromJson<Host>(File.ReadAllText("../Author/"+Table(part)+".json")).bones;
  var paths=Paths(part);
  Check(frames.Length==paths.Length,"path count");
  return frames.Select((f,i)=>{
   Check(f.name==paths[i].Split('/').Last(),"path order "+i);
   var t=new GameObject(f.name).transform;t.SetPositionAndRotation(f.position,f.rotation);return t;
  }).ToArray();
 }
 static void Check(bool cond,string msg){if(!cond)throw new Exception(msg);}
 // PMX permits a constant RGBA material with no texture (e.g. a translucent shadow card).
 static Texture2D White(){
  const string path="Assets/Output/PMXWhite.asset";
  var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
  if(tex)return tex;
  tex=new Texture2D(1,1,TextureFormat.RGBA32,false){name="PMXWhite"};
  tex.SetPixel(0,0,Color.white);tex.Apply();
  AssetDatabase.CreateAsset(tex,path);return tex;
 }
 static Material Mat(int idx){
   var path="Assets/Output/"+id+"_Host"+idx+".mat";
   var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   var sh=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Host.shader");
   Check(sh && !ShaderUtil.ShaderHasError(sh),"host shader");
   if(!mat){mat=new Material(sh);AssetDatabase.CreateAsset(mat,path);}
   // A host asset can survive Repack when a slot switches back to Legacy.
   if(mat.HasProperty("_CBMmd")){
    mat.SetVector("_CBMmd",new Vector4(0,1,.35f,1));
    mat.SetFloat("_CBRainCull",0);mat.SetFloat("_CBRainZWrite",1);mat.SetFloat("_CBRainDst",0);
    mat.renderQueue=-1;mat.SetOverrideTag("RenderType","");
   }
   mat.SetFloat("_Region",idx);
   var slot=slots[idx];
   var image=string.IsNullOrEmpty(slot.lit)?White():AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sources/"+id+"/"+slot.lit);
   Check(image,"texture "+slot.lit);
   mat.SetTexture("_MainTex",image);mat.SetTexture("_Shade",image);mat.color=new Color(slot.tint[0],slot.tint[1],slot.tint[2]);slot.mmd?.Apply(mat);
   EditorUtility.SetDirty(mat);return mat;
 }
 // Optional CBH1 trailer. Old host meshes remain on the original skinning
 // path. A partial/mismatched trailer must never opt in to retargeting.
 static void HandRest(BinaryReader r,Mesh mesh,Vector3[] host,Vector3[] hostNormals){
   var stream=r.BaseStream;
   if(stream.Position==stream.Length)return;
   int count=host.Length;
   Check(stream.Length-stream.Position==8L+24L*count&&r.ReadUInt32()==0x31484243u&&r.ReadInt32()==count,
    "Invalid CBH1 hand rest stream. Rebuild the model from source.");
   var rest=new Vector3[count];var normals=new Vector3[count];
   Vector3 Read(){
    var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
    Check(!float.IsNaN(p.sqrMagnitude)&&!float.IsInfinity(p.sqrMagnitude),"Non-finite hand rest pose");
    return p;
   }
   for(int i=0;i<count;i++){rest[i]=Read();normals[i]=Read();}
   // Keep frame zero identical for clients without a compatible hand rig.
   // The driver activates the source frame on a private mesh copy.
   var old=mesh.tangents;
   mesh.vertices=rest;mesh.normals=normals;mesh.RecalculateTangents();
   var tangent=mesh.tangents;
   mesh.vertices=host;mesh.normals=hostNormals;mesh.tangents=old;mesh.RecalculateBounds();
   mesh.SetUVs(4,rest.Select(p=>new Vector4(p.x,p.y,p.z,1)).ToList());
   RainShelter.BindNormals(mesh,normals);
   var dt=new Vector3[count];
   for(int i=0;i<count;i++){
    rest[i]-=host[i];normals[i]-=hostNormals[i];dt[i]=(Vector3)(tangent[i]-old[i]);
   }
   mesh.AddBlendShapeFrame("PMX_Rest",100f,rest,normals,dt);
 }
 static string Make(string part){
   var paths=Paths(part);
   var bones=Rig(part);
   using var r=new BinaryReader(File.OpenRead("../"+part+".meshdata"));
   var nv=r.ReadInt32();var nt=r.ReadInt32();
   var v=new Vector3[nv];var n=new Vector3[nv];var u=new Vector2[nv];var u2=new Vector2[nv];var w=new BoneWeight[nv];
   for(int i=0;i<nv;i++){
    v[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());n[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
    u[i]=new Vector2(r.ReadSingle(),r.ReadSingle());u2[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
    w[i]=new BoneWeight{boneIndex0=r.ReadInt32(),boneIndex1=r.ReadInt32(),boneIndex2=r.ReadInt32(),boneIndex3=r.ReadInt32(),weight0=r.ReadSingle(),weight1=r.ReadSingle(),weight2=r.ReadSingle(),weight3=r.ReadSingle()};
   }
   var tris=Enumerable.Range(0,slots.Length).Select(_=>new System.Collections.Generic.List<int>()).ToArray();
   for(int i=0;i<nt;i++){var t=tris[r.ReadInt32()];for(int j=0;j<3;j++)t.Add(r.ReadInt32());}
   var ids=Enumerable.Range(0,slots.Length).Where(i=>tris[i].Count>0).ToArray();
   string prefix="Assets/Output/"+id+"_"+part;
   var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,name=id+"_"+part,vertices=v,normals=n,uv=u,uv2=u2,boneWeights=w,bindposes=bones.Select(b=>b.worldToLocalMatrix).ToArray(),subMeshCount=ids.Length};
   for(int i=0;i<ids.Length;i++)mesh.SetTriangles(tris[ids[i]],i);
   mesh.RecalculateBounds();mesh.RecalculateTangents();
   if(part=="hands")HandRest(r,mesh,v,n);
   AssetDatabase.CreateAsset(mesh,prefix+".asset");
   var go=new GameObject(id+"_"+part);
   var sm=new GameObject(id+"_"+part+"_LOD0").AddComponent<SkinnedMeshRenderer>();
   sm.transform.SetParent(go.transform,false);
   sm.sharedMesh=mesh;sm.sharedMaterials=ids.Select(Mat).ToArray();
   sm.quality=SkinQuality.Bone4;sm.localBounds=new Bounds(Vector3.zero,Vector3.one*4.6f);
   sm.updateWhenOffscreen=true;
   var skin=sm.gameObject.AddComponent<Skin>();
   var so=new SerializedObject(skin);
   so.FindProperty("_skinnedMeshRenderer").objectReferenceValue=sm;
   var ar=so.FindProperty("_bonePaths");ar.arraySize=paths.Length;
   for(int i=0;i<paths.Length;i++)ar.GetArrayElementAtIndex(i).stringValue=paths[i];
   so.FindProperty("_rootBonePath").stringValue=part=="hands"?paths.Single(p=>p.EndsWith("RUpperarm")):paths[0];
   so.ApplyModifiedPropertiesWithoutUndo();
   var lod=go.AddComponent<LoddedSkin>();
   var lo=new SerializedObject(lod);var ls=lo.FindProperty("_lods");ls.arraySize=1;ls.GetArrayElementAtIndex(0).objectReferenceValue=skin;lo.ApplyModifiedPropertiesWithoutUndo();
   var group=go.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.0001f,new Renderer[]{sm})});group.localReferencePoint=mesh.bounds.center;group.size=2.0f;
   foreach(var node in bones)UnityEngine.Object.DestroyImmediate(node.gameObject);
   var result=PrefabUtility.SaveAsPrefabAsset(go,prefix+".prefab");Check(result,"prefab");
   UnityEngine.Object.DestroyImmediate(go);return prefix+".prefab";
 }
 public static void Run(){
   if(!AssetDatabase.IsValidFolder("Assets/Output"))AssetDatabase.CreateFolder("Assets","Output");
   id=Path.GetFileNameWithoutExtension(Directory.GetFiles("../Profiles","*.json").Single());
   slots=JsonUtility.FromJson<Source>(File.ReadAllText("../Input/"+id+"/source.json")).materials;
   var list=parts.Select(p=>new AssetBundleBuild{assetBundleName=Key(p),assetNames=new[]{Make(p)}}).ToArray();
   AssetDatabase.SaveAssets();Directory.CreateDirectory("../Build");
   var result=BuildPipeline.BuildAssetBundles("../Build",list,BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64);
   Check(result!=null,"no bundles"); Directory.CreateDirectory(Dest);
   foreach(string p in parts){
    Check(result.GetAllDependencies(Key(p)).Length==0,"external dependency");
    File.Copy("../Build/"+Key(p),Dest+"/"+p+".bundle",true);
   }
   Verify();
 }
 static string Key(string part)=>id.ToLowerInvariant()+"_"+part+".bundle";
 static void Verify(){
   foreach(string p in parts){
    var ab=AssetBundle.LoadFromFile(Path.GetFullPath(Dest+"/"+p+".bundle"));
    Check(ab && ab.GetAllAssetNames().Length==1,p+" asset");
    var go=UnityEngine.Object.Instantiate(ab.LoadAllAssets<GameObject>().Single());
    var sm=go.GetComponentInChildren<SkinnedMeshRenderer>();
    var skin=sm.GetComponent<Skin>();var data=new SerializedObject(skin);
    var paths=Paths(p);var arr=data.FindProperty("_bonePaths");
    Check(arr.arraySize==paths.Length && paths.Length==sm.sharedMesh.bindposes.Length,"counts");
    for(int k=0;k<paths.Length;k++)Check(arr.GetArrayElementAtIndex(k).stringValue==paths[k],"path");
    Check(data.FindProperty("_skinnedMeshRenderer").objectReferenceValue==sm && new SerializedObject(go.GetComponent<LoddedSkin>()).FindProperty("_lods").GetArrayElementAtIndex(0).objectReferenceValue==skin,"skin");
    Check(sm.sharedMaterials.All(m=>m && m.shader && m.shader.name=="CharacterBridge/Host" && (m.HasProperty("_Region")&&m.GetTexture("_MainTex")!=null)),"mat");
    var bones=Rig(p);
    sm.bones=bones;sm.rootBone=bones[Array.IndexOf(paths,data.FindProperty("_rootBonePath").stringValue)];
    var m=new Mesh();sm.BakeMesh(m);
    float error=m.vertices.Zip(sm.sharedMesh.vertices,(a,b)=>(a-b).magnitude).Max();
    var vs=m.vertices;var sample=p=="bottom"?"LCalf":p=="head"?"Head":"LUpperarm";
    var pivot=bones.First(b=>b.name=="Base Human"+sample);
    var parent=paths[Array.IndexOf(bones,pivot)];
    for(int j=0;j<paths.Length;j++)if(bones[j]!=pivot && paths[j].StartsWith(parent+"/"))bones[j].SetParent(pivot,true);
    var rot=pivot.rotation;pivot.Rotate(0,0,30,Space.World);sm.BakeMesh(m);
    int changed=vs.Zip(m.vertices,(a,b)=>(a-b).sqrMagnitude).Count(d=>d>.0000001f);pivot.rotation=rot;
    Log(p+" tris="+sm.sharedMesh.triangles.Length/3+" bones="+paths.Length+" restError="+error+" moved="+changed+" mats="+sm.sharedMaterials.Length);
    Check(error<.0001f && changed>0,"deformation "+p);
    UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(m);foreach(var bone in bones)if(bone)UnityEngine.Object.DestroyImmediate(bone.gameObject);ab.Unload(true);
   }
   Log("BUNDLES PASS");
 }
}
