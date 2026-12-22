using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using Unity.Collections;
using CharacterBridge;
using Object=UnityEngine.Object;
#pragma warning disable 0649
public static class BuildBridge {
 [Serializable] class Bone {public string name;public int parent;public float[] p,q;}
 [Serializable] class Surface {public PmxSurface mmd;public string name,lit,shade,normal,ink;public float brightness,guide,face,dark,strength;public float[] tint;}
 [Serializable] class Source {public Bone[] bones;public Surface[] materials;public string[] shapes;public float[] lobes;public int triangles,points,fabricSlot;}
 [Serializable] class RenderChoice { public bool embedded; }
 static bool Private(string id){
  if(FoundationShader.Active(id)||CBStyleCompiler.Active(id))return true;
  var path="../Input/"+id+"/renderer.json";
  return File.Exists(path)&&JsonUtility.FromJson<RenderChoice>(File.ReadAllText(path)).embedded;
 }
 static string ShaderFile(string id,string file)=>FoundationShader.Active(id)?FoundationShader.PathFor(id,file):Z30Compiler.Enabled(id)?Z30Compiler.PathFor(id,file):
  CBStyleCompiler.Active(id)?CBStyleCompiler.ShaderPath(id,file):(Private(id)?"Assets/Recipes/"+id+"/Private/":"Assets/")+file+".shader";
 public const string Stage="../Stage/BepInEx/plugins/CharacterBridge/";
 static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static Texture2D Image(string id,string name,bool color=false,bool view=false){
  Require(Path.GetFileName(name)==name && !string.IsNullOrWhiteSpace(name),"贴图名不应包含目录");
  string file="Assets/Sources/"+id+"/"+name;
  var imp=AssetImporter.GetAtPath(file) as TextureImporter;Require(imp,"Missing "+file);
  var format=view?TextureImporterCompression.Uncompressed:TextureImporterCompression.CompressedHQ;
  if(imp.textureType!=TextureImporterType.Default || imp.sRGBTexture!=color || imp.mipmapEnabled==view || imp.textureCompression!=format || (view && imp.npotScale!=TextureImporterNPOTScale.None)){
   imp.textureType=TextureImporterType.Default;imp.sRGBTexture=color;imp.mipmapEnabled=!view;imp.textureCompression=format;imp.alphaIsTransparency=false;
   imp.npotScale=TextureImporterNPOTScale.None;imp.anisoLevel=view?0:4;
   if(view){imp.wrapMode=TextureWrapMode.Clamp;imp.filterMode=FilterMode.Bilinear;}
   imp.SaveAndReimport();
  }
  var t=AssetDatabase.LoadAssetAtPath<Texture2D>(file);
  Require(t&&(!view||(t.width==1089&&t.height==33)),"Texture "+name);return t;
 }
 static Material MakeSurface(Profile p,Surface s,float[] l,string path){
  var shader=AssetDatabase.LoadAssetAtPath<Shader>(ShaderFile(p.id,"Toon"));
  Require(shader&&!ShaderUtil.ShaderHasError(shader),shader?string.Join(" / ",ShaderUtil.GetShaderMessages(shader).Select(x=>x.line+" "+x.message)):"无法找到着色器");
  var mat=new Material(shader){name=s.name};
  if(!string.IsNullOrEmpty(s.lit)){
   mat.SetTexture("_MainTex",Image(p.id,s.lit,true));
   mat.SetTexture("_Shade",Image(p.id,string.IsNullOrEmpty(s.shade)?s.lit:s.shade,true));
  }
  else if(s.mmd!=null && !string.IsNullOrEmpty(s.mmd.mode) && s.mmd.mode!="Legacy"){
   var white=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Output/PMXWhite.asset");
   if(white){mat.SetTexture("_MainTex",white);mat.SetTexture("_Shade",white);}
  }
  if(!string.IsNullOrEmpty(s.normal))mat.SetTexture("_NormalXY",Image(p.id,s.normal));
  if(!string.IsNullOrEmpty(s.ink))mat.SetTexture("_Ink",Image(p.id,s.ink));
  mat.SetTexture("_View",Image(p.id,"View.png",false,true));
  mat.SetVector("_SkyPos",new Vector4(l[0],l[2],l[4],0));mat.SetVector("_SkyNeg",new Vector4(l[1],l[3],l[5],0));
  mat.color=new Color(s.tint[0],s.tint[1],s.tint[2]);
  mat.SetFloat("_Guide",s.guide);mat.SetFloat("_Face",s.face);mat.SetFloat("_Brightness",s.brightness);
  mat.SetFloat("_Dark",s.dark);mat.SetFloat("_Strength",s.strength);mat.SetFloat("_ViewMix",p.viewMix);
  AssetDatabase.CreateAsset(mat,path);return mat;
 }
 static Vector3 V(BinaryReader b)=>new Vector3(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
 static Mesh MakeMesh(string file,Source src,Transform[] bones){
  using var f=new BinaryReader(File.OpenRead(file));
  Require(f.ReadInt32()==0x43423031,"format");
  int n=f.ReadInt32();var v=new Vector3[n];var norm=new Vector3[n];var uv=new Vector2[n];var uv2=new Vector2[n];var col=new Color[n];
  var count=new byte[n];var weights=new List<BoneWeight1>();
  for(int i=0;i<n;i++){
   v[i]=V(f);norm[i]=V(f);uv[i]=new Vector2(f.ReadSingle(),f.ReadSingle());uv2[i]=new Vector2(f.ReadSingle(),f.ReadSingle());
   col[i]=new Color(f.ReadSingle(),f.ReadSingle(),f.ReadSingle(),f.ReadSingle());count[i]=f.ReadByte();
   float sum=0;
   for(int k=0;k<count[i];k++){
    int j=f.ReadInt32();float w=f.ReadSingle();Require(j>=0&&j<bones.Length&&w>=0,"网格权重或骨骼索引无效");
    sum+=w;weights.Add(new BoneWeight1{boneIndex=j,weight=w});
   }
   Require(Mathf.Abs(sum-1)<.0001f,"顶点权重之和需要为 1");
  }
  var mesh=new Mesh{name="BridgeMesh",indexFormat=n>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16,vertices=v,normals=norm,uv=uv,uv2=uv2,colors=col,bindposes=bones.Select(t=>t.worldToLocalMatrix).ToArray(),subMeshCount=src.materials.Length};
  using(var nc=new NativeArray<byte>(count,Allocator.Temp))
  using(var nw=new NativeArray<BoneWeight1>(weights.ToArray(),Allocator.Temp))mesh.SetBoneWeights(nc,nw);
  for(int i=0;i<src.materials.Length;i++){
   var tris=new int[f.ReadInt32()];for(int j=0;j<tris.Length;j++)tris[j]=f.ReadInt32();mesh.SetTriangles(tris,i);
  }
  Require(mesh.triangles.Length==src.triangles*3,"三角面数量不匹配");mesh.RecalculateBounds();mesh.RecalculateTangents();
  var tangents=mesh.tangents;var data=new List<Vector4>();
  for(int i=0;i<n;i++){
   var c=col[i];var d=new Vector3(1-2*c.r,2*c.b-1,2*c.g-1);
   var t=(Vector3)tangents[i];var b=Vector3.Cross(norm[i],t)*tangents[i].w;
   bool valid=d.magnitude>.8f && d.magnitude<1.18f && b.sqrMagnitude>.9f;
   d.Normalize();data.Add(valid?new Vector4(Vector3.Dot(d,t),Vector3.Dot(d,b),Vector3.Dot(d,norm[i]),1):Vector4.zero);
  }
  mesh.SetUVs(2,data);
  // Continuous coordinates in metres across UV seams, unaffected by skinning.
  float sole=mesh.bounds.min.y;
  mesh.SetUVs(4,v.Select(p=>new Vector4(p.x,p.y-sole,p.z,1)).ToList());
  RainShelter.Bake(mesh);
  var delta=new Vector3[n];
  foreach(var key in src.shapes){
   for(int i=0;i<n;i++)delta[i]=V(f);mesh.AddBlendShapeFrame(key,100,delta,null,null);
  }
  Require(f.BaseStream.Position==f.BaseStream.Length,"模型文件存在多余数据，请重新执行构建");
  Debug.Log($"PF mesh vertices={n} triangles={src.triangles} bones={bones.Length} shapes={mesh.blendShapeCount} maxWeights={count.Max()}");
  return mesh;
 }
 public static void Run()=>BuildAll(false);
 public static void ModelOnly()=>BuildAll(true);
 static void BuildAll(bool modelOnly){
  Directory.CreateDirectory(Stage);
  if(!AssetDatabase.IsValidFolder("Assets/Output"))AssetDatabase.CreateFolder("Assets","Output");
  const string library="characterbridge-render.bundle";
  var builds=new List<AssetBundleBuild>{new AssetBundleBuild{assetBundleName=library,assetNames=new[]{"Assets/Toon.shader","Assets/Portrait.shader"}}};
  var profiles=new List<Profile>();
  foreach(var file in Directory.GetFiles("../Profiles","*.json").OrderBy(x=>x)){
   var p=JsonUtility.FromJson<Profile>(File.ReadAllText(file));p.Validate();
   Require(p.id==Path.GetFileNameWithoutExtension(file),"配置编号与文件名不一致");
   var input="../Input/"+p.id+"/";var src=JsonUtility.FromJson<Source>(File.ReadAllText(input+"source.json"));
   string folder="Assets/Output/"+p.id;
   if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/Output",p.id);
   bool refreshAvatar=AssetDatabase.IsMainAssetAtPathLoaded(folder+"/Avatar.prefab")||File.Exists(CBStyleCompiler.ProfilePath(p.id));
   if(FoundationShader.Active(p.id))FoundationShader.Prepare(p.id);
   else if(Z30Compiler.Enabled(p.id)){
    if(!Private(p.id))throw new InvalidDataException("Zenless 3.0 需要 embedded 私有 Shader");
    Z30Compiler.Prepare(p.id);
   }else if(CBStyleCompiler.Active(p.id)){
    CBStyleCompiler.Validate(CBStyleCompiler.Active(p.id),src.materials.Select(s=>s.name).ToArray());
    CBStyleCompiler.Prepare(p.id);
   }
   var go=new GameObject("Avatar_"+p.id);
   var bones=src.bones.Select(b=>new GameObject(b.name).transform).ToArray();
   for(int i=0;i<bones.Length;i++){
    var b=src.bones[i];bones[i].SetPositionAndRotation(new Vector3(b.p[0],b.p[1],b.p[2]),new Quaternion(b.q[0],b.q[1],b.q[2],b.q[3]));
   }
   for(int i=0;i<bones.Length;i++){int j=src.bones[i].parent;bones[i].SetParent(j<0?go.transform:bones[j],true);}
   var mesh=MakeMesh(input+"source.bin",src,bones);
   var rainStyle=CBStyleCompiler.Active(p.id)?.style;
   if(CBRenderModules.Resolve(rainStyle).Anchors)
    RainShelter.BindNormals(mesh,mesh.normals);
   if(File.Exists(input+"Performance.json"))PmxBake.Apply(mesh,input,CBStyleCompiler.Active(p.id),bones);
   RoleAuthoring.Find(p.id)?.MeshReady(mesh,src.materials.Select(s=>s.name).ToArray());
   bool bakedContour=CBOutlineBake.Bake(mesh,src.materials.Select(s=>s.name).ToArray(),CBStyleCompiler.Active(p.id));
   AssetDatabase.CreateAsset(mesh,folder+"/Mesh.asset");
   var sm=go.AddComponent<SkinnedMeshRenderer>();sm.bones=bones;sm.sharedMesh=mesh;
   sm.rootBone=go.transform;sm.localBounds=new Bounds(mesh.bounds.center,Vector3.one*4.8f);sm.updateWhenOffscreen=true;
   sm.sharedMaterials=src.materials.Select((s,i)=>MakeSurface(p,s,src.lobes,folder+"/Surface"+i+".mat")).ToArray();
   CBToonLab.ApplyBuild(p.id,mesh,sm.sharedMaterials,src.materials.Select(s=>s.name).ToArray());
   if(src.fabricSlot>=0){
    var mask=new Texture2D(1024,1024,TextureFormat.R8,true,true){name="Fabric",wrapMode=TextureWrapMode.Clamp};
    var raw=File.ReadAllBytes(input+"fabric.r8");Require(raw.Length==1024*1024,"织物遮罩需要 1024 × 1024 像素");
    mask.SetPixelData(raw,0);mask.Apply(true,true);
    AssetDatabase.CreateAsset(mask,folder+"/Fabric.asset");
    var body=sm.sharedMaterials[src.fabricSlot];body.SetTexture("_FabricMask",mask);EditorUtility.SetDirty(body);
   }
   var recipe=CharacterRecipe.Get(p,sm);recipe.baseFabricSlot=src.fabricSlot;
   if(recipe.surfaces.Length==src.materials.Length)for(int j=0;j<src.materials.Length;j++)recipe.surfaces[j].slot=src.materials[j].name;
   RoleAuthoring.Find(p.id)?.BeforeBake(recipe);
   var animations=recipe.Bake(sm,modelOnly);
   // Bake after all authored morphs to preserve existing channel indices.
   string[] eyeNames=File.Exists(input+"Performance.json")?
    PmxPerformance.Parse(File.ReadAllText(input+"Performance.json")).eyes:null;
   var hands=HandProfile.Measure(p,sm);
   string handFile=folder+"/HandProfile.json";
   if(hands!=null){
    if(SleeveRoom.Bake(p,sm,sm.sharedMesh))EditorUtility.SetDirty(sm.sharedMesh);
    File.WriteAllText(handFile,JsonUtility.ToJson(hands,true));
    AssetDatabase.ImportAsset(handFile,ImportAssetOptions.ForceSynchronousImport);
    Debug.Log($"HAND SDK {p.id} width={hands.sides[0].width:F4}/{hands.sides[1].width:F4}");
   }else handFile=null;
   var equipment=EquipmentProfile.Measure(p,sm,eyeNames);
   string gearFile=folder+"/EquipmentProfile.json";
   if(equipment.Valid(p.id,sm.sharedMesh.vertexCount)){
    bool baked=OutfitGeometry.Bake(p,equipment,sm,sm.sharedMesh);
    if(baked)EditorUtility.SetDirty(sm.sharedMesh);
    File.WriteAllText(gearFile,JsonUtility.ToJson(equipment,true));
    AssetDatabase.ImportAsset(gearFile,ImportAssetOptions.ForceSynchronousImport);
    Debug.Log($"FIT SDK {p.id} eyes={equipment.Eyes} shape={baked} rows={equipment.front.Length}");
   }else gearFile=null;
   UpperContactBake.Apply(p,recipe.rig,sm,equipment);
   var paints=sm.sharedMaterials;
   for(int i=0;i<paints.Length;i++)src.materials[i].mmd?.Apply(paints[i]);
   CBStyleCompiler.ApplyBuild(p.id,sm.sharedMaterials,src.materials.Select(s=>s.name).ToArray());
   CBStyleCompiler.FitWave(p.id,sm,sm.sharedMaterials);
   EF30Studio.BindFibres(mesh,bones,sm.sharedMaterials,CBStyleCompiler.Active(p.id));
   ZenlessBake.Apply(p.id,sm,src.materials.Select(s=>s.name).ToArray(),input,folder);
   if(Z30Compiler.Enabled(p.id))Z30Bake.Apply(p.id,sm,src.materials.Select(s=>s.name).ToArray(),input,folder);
   var portrait=AssetDatabase.LoadAssetAtPath<Shader>(ShaderFile(p.id,"Portrait"));
   var veilNames=src.materials.Select(m=>m.name).ToArray();
   var veil=VeilSetup.ForModel(p.id,veilNames,sm.sharedMaterials,true);
   if(veil!=null&&veil.enabled){
    if(!Private(p.id)||!portrait||portrait.FindPropertyIndex("_CBFeatureRole")<0)
     throw new InvalidDataException("请使用带透眉 2.0 的角色独立渲染器 "+p.id);
    var probe=new Material(portrait);
    try{
     foreach(string passName in new[]{"BrowFeatures","BrowLayers","SoftVeil","VeilDepth"})
      if(probe.FindPass(passName)<0)throw new InvalidDataException("透眉缺少绘制通道 "+passName);
    }finally{Object.DestroyImmediate(probe);}
    veil.Apply(veilNames,sm.sharedMaterials,true,sm.sharedMesh);
   }
   if(CBRenderModules.Resolve(rainStyle).Actor){
    var rainMaterials=sm.sharedMaterials;
    for(int j=0;j<rainMaterials.Length;j++){
     var f=recipe.surfaces[j];
     f.rain.ApplyActor(rainMaterials[j],f.slot);
    }
   }
   if(CBRenderModules.Resolve(rainStyle).Anchors)
    RainSurfaceAnchors.Bake(sm.sharedMesh,sm.sharedMaterials,folder,CBRenderModules.Resolve(rainStyle).Dynamic,CBRenderModules.Resolve(rainStyle).Actor);
   string prefab=folder+"/Avatar.prefab";
   if(CBRestStream.Enabled(p.id)){sm.sharedMesh=CBRestStream.RenderCopy(folder,sm.sharedMesh);CBRestStream.CheckPair(sm,portrait);}
   go.SetActive(false);PrefabUtility.SaveAsPrefabAsset(go,prefab);Object.DestroyImmediate(go);AssetDatabase.SaveAssets();
   // A preview may have loaded this prefab before CreateAsset replaced the
   // mesh and materials. Reimport their references before packing in this case.
   if(refreshAvatar){
    AssetDatabase.ImportAsset(prefab,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
    var imported=AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponentInChildren<SkinnedMeshRenderer>(true);
    Require(imported.sharedMesh&&imported.sharedMaterials.Length==src.materials.Length&&imported.sharedMaterials.All(m=>m&&m.shader),"角色预制体引用不完整 "+p.id);
   }
   Directory.CreateDirectory("../Build/"+p.id);

   Require(portrait && !ShaderUtil.ShaderHasError(portrait),portrait?string.Join(" / ",ShaderUtil.GetShaderMessages(portrait).Select(x=>x.line+" "+x.message)):"缺少 Portrait 着色器");
   string metadata=folder+"/CharacterProfile.json";
   recipe.rig.eyeParts=EyeLayout.Encode(src.materials.Select(x=>x.name).ToArray());
   recipe.rig.bakedContour=bakedContour;EditorUtility.SetDirty(recipe);AssetDatabase.SaveAssets();
   File.WriteAllText(metadata,JsonUtility.ToJson(recipe.rig));
   AssetDatabase.ImportAsset(metadata,ImportAssetOptions.ForceSynchronousImport);
   if(!modelOnly){
   var catalogFile=input+"Emotes.json";
   string catalog=folder+"/Emotes.json";
   if(File.Exists(catalogFile))File.Copy(catalogFile,catalog,true);
   else File.WriteAllText(catalog,JsonUtility.ToJson(new Library{profile=p.id,items=recipe.action?new[]{new Emote{id=1,name=recipe.action.name,clip=recipe.action.name,icon="dance"}}:Array.Empty<Emote>()}));
   AssetDatabase.ImportAsset(catalog,ImportAssetOptions.ForceSynchronousImport);
   var motionAssets=new List<string>{catalog,folder+"/ActionTracks.bytes"};
   EmoteAudio.Include(input,folder,catalog,motionAssets,recipe.danceLoops);
   foreach(var motion in Directory.GetFiles(input,"*.motion").OrderBy(x=>x)){
    string copy=folder+"/External_"+Path.GetFileNameWithoutExtension(motion)+".bytes";
    File.Copy(motion,copy,true);AssetDatabase.ImportAsset(copy,ImportAssetOptions.ForceSynchronousImport);motionAssets.Add(copy);
   }
   builds.Add(new AssetBundleBuild{assetBundleName="actions-"+p.id.ToLowerInvariant()+".bundle",assetNames=motionAssets.ToArray()});
   }
   profiles.Add(recipe.rig);
   var roleAssets=new List<string>{prefab,metadata};
   if(gearFile!=null)roleAssets.Add(gearFile);
   if(handFile!=null)roleAssets.Add(handFile);
   var stage=folder+"/Performance.json";
   if(File.Exists(input+"Performance.json")){
    if(!Private(p.id))throw new InvalidDataException("PMX 表演需要独立着色器");
    var json=File.ReadAllText(input+"Performance.json");
    var data=PmxPerformance.Parse(json);
    var avatar=AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponentInChildren<SkinnedMeshRenderer>(true);
    data.Bind(avatar);
    if(data.emitters.Length>0)roleAssets.Add("Assets/CBParticles.shader");
    if(portrait.FindPropertyIndex("_CBPlay")<0||avatar.sharedMaterials.Any(m=>!m.HasProperty("_CBPlay")))
     throw new InvalidDataException("请更新角色私有渲染器，缺少 PMX 表演属性");
    File.WriteAllText(stage,json);
    AssetDatabase.ImportAsset(stage,ImportAssetOptions.ForceSynchronousImport);roleAssets.Add(stage);
   }
   string config=CBStyleCompiler.Settings(p.id);
   if(veil!=null)config=veil.Settings(p.id,config,folder,veilNames);
   var inkSkin=AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponentInChildren<SkinnedMeshRenderer>(true);
   var profile42=CBStyleCompiler.Active(p.id);
   if(profile42&&profile42.style.ef42&&EF25Studio.Active(profile42.style)){
    var paint42=inkSkin.sharedMaterials;
    for(int j=0;j<paint42.Length;j++){
     var mat=paint42[j];
     if(mat.GetTag("CBEndfieldVersion",false)!="4.3"||mat.GetVector("_CBStrokeStyle").x<.5f||
        mat.GetTag("CBEndfieldShader",false)!=(profile42.style.ef50?"5.0":"4.3"))
      throw new InvalidDataException("终末地版本不符或缺少分区描边 "+mat.name);
     var zone42=CBOutlineBake.ZoneFor(profile42.slots[j]);
     if((zone42==CBArtInk.Zone.Face||zone42==CBArtInk.Zone.Hair)&&mat.GetVector("_CBStrokeStyle").x!=(int)zone42)
      throw new InvalidDataException("终末地头发或脸部被错误保护 "+mat.name);
    }
    Debug.Log((profile42.style.ef50?"EF50":"EF43")+" INK PASS "+p.id+" slots="+paint42.Length);
   }
   config=CBArtInk.Settings(p.id,config,folder,inkSkin.sharedMaterials,portrait);
   config=CBEndfield.Settings(p.id,config,folder,inkSkin.sharedMaterials);
   if(FoundationShader.Active(p.id)&&!File.Exists(config)){
    config=folder+"/RoleSettings.json";
    File.WriteAllText(config,"{\"version\":1,\"label\":\""+p.id+"\",\"controls\":[]}");
    AssetDatabase.ImportAsset(config,ImportAssetOptions.ForceSynchronousImport);
   }
   if(File.Exists(config)){
    var role=RoleSettings.Parse(File.ReadAllText(config));
    if(!Private(p.id)&&role.outline!=null)throw new InvalidDataException("An outline requires an embedded renderer");
    var skin=AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponentInChildren<SkinnedMeshRenderer>(true);
    role.ValidateSkin(skin);RoleControl.ValidateShaders(role,skin.sharedMaterials,portrait);
    roleAssets.Add(config);
   }
   var descriptor=CBPackageWriter.Write(folder,p.id,Private(p.id),roleAssets.Contains(config),roleAssets.Contains(stage),portrait);
   roleAssets.Add(descriptor);
   roleAssets.AddRange(animations);
   if(Private(p.id)){
    Require(File.Exists(config),"找不到角色专属 RoleSettings.json");
    roleAssets.Add(ShaderFile(p.id,"Toon"));roleAssets.Add(ShaderFile(p.id,"Portrait"));
   }
   builds.Add(new AssetBundleBuild{assetBundleName=p.id.ToLowerInvariant()+".bundle",assetNames=roleAssets.ToArray(),
    addressableNames=roleAssets.Select(s=>s==descriptor?PackageContract.Address:s==handFile?"assets/cbhands.json":s==gearFile?"assets/cbequipment.json":s==stage?"assets/cbperformance.json":s==config?RoleSettings.PathFor(p.id).ToLowerInvariant():s.EndsWith(".shader")?"assets/"+Path.GetFileName(s).ToLowerInvariant():s.ToLowerInvariant()).ToArray()});
  }
  const string output="../Build/SDK/";
  Directory.CreateDirectory(output);
  builds.Add(LibraryBuild.Entry);
  var manifest=BuildPipeline.BuildAssetBundles(output,builds.ToArray(),BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.ForceRebuildAssetBundle|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64);
  Require(manifest&&manifest.GetAllDependencies(library).Length==0,"Renderer dependencies");
  foreach(var p in profiles)Require(manifest.GetAllDependencies(p.id.ToLowerInvariant()+".bundle").SequenceEqual(Private(p.id)?Array.Empty<string>():new[]{library}),"Expected only the rendering core for "+p.id);
  File.Copy(output+LibraryBuild.FileName,Stage+LibraryBuild.FileName,true);
  File.Copy(output+library,Stage+library,true);
  Debug.Log("PF CORE shared shader bundle, characters="+profiles.Count);
  foreach(var p in profiles){
   if(modelOnly){PackExporter.StageRole(p.id,output+p.id.ToLowerInvariant()+".bundle",null);continue;}
   var motion=output+"actions-"+p.id.ToLowerInvariant()+".bundle";
   Require(manifest.GetAllDependencies(Path.GetFileName(motion)).Length==0,"Action library must be self-contained");
   var check=AssetBundle.LoadFromFile(Path.GetFullPath(motion));Require(check,"Action bundle");
   try{var items=Library.Load(check,p,new Dictionary<string,ClipData>());Debug.Log("PF ACTIONS "+p.id+" "+string.Join(", ",items.Select(x=>x.id+"="+x.clip+" "+x.Seconds+"s")));}finally{check.Unload(true);}
   PackExporter.StageRole(p.id,output+p.id.ToLowerInvariant()+".bundle",motion);
   Debug.Log("PF BUILT "+p.id);
  }
 }
}
