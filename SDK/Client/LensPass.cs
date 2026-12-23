using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CharacterBridge {
 internal sealed class LensPass : IDisposable {
  readonly Shader continuous;
  readonly Material skip,resolve;
  RenderTexture layer;
  readonly CommandBuffer blend=new CommandBuffer{name="PreviewLens / composite"};
  Camera attached;
  readonly CommandBuffer draw = new CommandBuffer { name="PreviewLens / continuous eyewear" };
  readonly Dictionary<Material,int> bestLod=new Dictionary<Material,int>();
#if CB_IL2CPP
  readonly Il2CppSystem.Collections.Generic.List<Material> slots=new(8);
#else
  readonly List<Material> slots=new List<Material>();
#endif
  readonly List<(Renderer renderer,int index,Material original,int lod)> swaps=new List<(Renderer,int,Material,int)>();
  readonly Dictionary<Material,Material> cache=new Dictionary<Material,Material>();
  readonly Portrait.PlaneBuffer planes=new Portrait.PlaneBuffer();
  Camera owner;
  public int Count => swaps.Count;
  public bool Attached => !ReferenceEquals(attached,null);
  public bool Busy => !ReferenceEquals(owner,null);
  AssetBundle shaders;
  public Shader LensShader=>continuous;
  public static LensPass FromEmbedded(){
#if CB_IL2CPP
   return FromBundle(PortraitResources.Embedded("Lens"));
#else
   const string key="CharacterBridge.Lens.bundle";
   using var stream=typeof(LensPass).Assembly.GetManifestResourceStream(key)
    ??throw new System.IO.FileNotFoundException(key);
   using var bytes=new System.IO.MemoryStream();
   stream.CopyTo(bytes);
   var bundle=AssetBundle.LoadFromMemory(bytes.ToArray());
   return FromBundle(bundle);
#endif
  }
  internal static LensPass FromBundle(AssetBundle bundle){
   if(!bundle)throw new System.IO.InvalidDataException("Lens bundle");
   try{
#if CB_IL2CPP
    var lens=RigAssets.Load<Shader>(bundle,"assets/editor/previewlens/lens.shader");
    var hide=RigAssets.Load<Shader>(bundle,"assets/editor/previewlens/hide.shader");
#else
    var lens=bundle.LoadAsset<Shader>("Assets/Editor/PreviewLens/Lens.shader");
    var hide=bundle.LoadAsset<Shader>("Assets/Editor/PreviewLens/Hide.shader");
#endif
    if(!lens||!hide||!lens.isSupported||!hide.isSupported||lens.passCount<2)
     throw new NotSupportedException("Missing preview lens shader passes");
    return new LensPass(lens,hide){shaders=bundle};
   }catch{bundle.Unload(true);throw;}
  }
  LensPass(Shader lens,Shader hide){
   continuous=lens;
   resolve=new Material(lens){hideFlags=HideFlags.HideAndDontSave};
   skip=new Material(hide){hideFlags=HideFlags.HideAndDontSave};
  }
  public static bool IsLens(Material m){
   if(!m||!m.shader||!m.HasProperty("_OpacityScale")||!m.HasProperty("_Tinted"))return false;
   return m.shader.name=="Transparent/DepthZwriteDithered"||
          m.shader.name=="Visualizer/Transparent/DepthZwriteDithered";
  }
  Material Convert(Material src){
   if(cache.TryGetValue(src,out var found)&&found)return found;
   var m=new Material(continuous){hideFlags=HideFlags.HideAndDontSave};
   foreach(string key in new[]{"_OpacityScale","_Tinted","_Cull"})
    if(src.HasProperty(key))m.SetFloat(key,src.GetFloat(key));
   foreach(string key in new[]{"_Color","_ReflectColor"})
    if(src.HasProperty(key))m.SetColor(key,src.GetColor(key));
   if(src.HasProperty("_MainTex")){
    m.mainTexture=src.mainTexture;
    m.mainTextureScale=src.mainTextureScale;
    m.mainTextureOffset=src.mainTextureOffset;
   }
   if(src.HasProperty("_Cube")&&src.GetTexture("_Cube"))m.SetTexture("_Cube",src.GetTexture("_Cube"));
   cache[src]=m;
   return m;
  }
  static int Lod(Renderer r){
   string name=r.name;
   int p=name.LastIndexOf("_LOD",StringComparison.OrdinalIgnoreCase)+4;
   return p>=4&&p<name.Length&&name[p]>='0'&&name[p]<='9'?name[p]-'0':-1;
  }
  // Standalone fallback for an unmodified preview.
  public void Begin(Camera cam,HashSet<Renderer> eyewear){
   Stage(cam,eyewear);
   Submit(cam,null);
  }
  public void Stage(Camera cam,HashSet<Renderer> eyewear){
   if(Busy||!cam||!cam.targetTexture||cam.actualRenderingPath!=RenderingPath.DeferredShading)return;
   Detach();
   owner=cam;
   try {
    if(cache.Count>64)ClearCache();
    planes.Calculate(cam);
    draw.Clear();
    bestLod.Clear();
    foreach(var r in eyewear){
     if(!r||!r.enabled||r.forceRenderingOff||!r.gameObject.activeInHierarchy||
        (cam.cullingMask&(1<<r.gameObject.layer))==0||r.shadowCastingMode==ShadowCastingMode.ShadowsOnly||
        !planes.Intersects(r.bounds))continue;
     r.GetSharedMaterials(slots);
     bool dirty=false;
     for(int i=0;i<slots.Count;i++){
      var src=slots[i];
      if(!IsLens(src))continue;
#if CB_IL2CPP
      var sk=r.TryCast<SkinnedMeshRenderer>();
      var mesh=sk?sk.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
#else
      var mesh=r is SkinnedMeshRenderer sk?sk.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
#endif
      if(!mesh||i>=mesh.subMeshCount)continue;
      int lod=Lod(r);
      if(lod>=0&&(!bestLod.TryGetValue(src,out var best)||lod<best))bestLod[src]=lod;
      swaps.Add((r,i,src,lod));
      slots[i]=skip;
      dirty=true;
     }
     if(dirty)r.SetSharedMaterials(slots);
    }
    if(Count==0)owner=null;
   }catch{End();Detach();throw;}
  }
  // All onPreCull handlers (including Portrait) have run at this point.
  // A borrowed surface is owned and cleared by Portrait. Never release it here.
  public void Submit(Camera cam,RenderTexture shared){
   if(!Busy||cam!=owner||Attached||Count==0)return;
   try{
     bool reuse=shared&&shared.IsCreated()&&shared.antiAliasing==1&&
      shared.width==cam.pixelWidth&&shared.height==cam.pixelHeight;
     if(reuse){
      draw.SetRenderTarget(new RenderTargetIdentifier(shared),BuiltinRenderTextureType.CameraTarget);
      draw.SetViewport(new Rect(0,0,shared.width,shared.height));
     }else Capture(cam);
     // DrawRenderer bypasses Unity LODGroup selection. Suppress all matching slots
     // but draw just the most detailed available LOD for each shared lens.
     foreach(var slot in swaps){
      int lod=slot.lod;
      if(lod<0||lod==bestLod[slot.original])
       draw.DrawRenderer(slot.renderer,Convert(slot.original),slot.index,0);
     }
     draw.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
     attached=cam;
     cam.AddCommandBuffer(CameraEvent.AfterForwardAlpha,draw);
     if(!reuse){
      blend.Clear();
      blend.Blit(layer,BuiltinRenderTextureType.CameraTarget,resolve,1);
      cam.AddCommandBuffer(CameraEvent.AfterEverything,blend);
     }
   }catch{End();Detach();throw;}
  }
  void Capture(Camera cam){
    // The deferred scene depth is still valid here, before the MSAA target resolves.
    int w=cam.pixelWidth,h=cam.pixelHeight;
    layer=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
    // Unity 6 may defer allocating the backing surface until the first bind.
    if(!layer||(!layer.IsCreated()&&!layer.Create()))
     throw new InvalidOperationException($"Lens layer unavailable ({w}x{h})");
    layer.filterMode=FilterMode.Bilinear;
    draw.SetRenderTarget(new RenderTargetIdentifier(layer),BuiltinRenderTextureType.CameraTarget);
    draw.SetViewport(new Rect(0,0,w,h));
    draw.ClearRenderTarget(false,true,Color.clear);
  }
  public void End(Camera cam=null){
   if(!Busy||cam&&cam!=owner)return;
   try{
    foreach(var entry in swaps){
     var r=entry.renderer;
     if(!r)continue;
     r.GetSharedMaterials(slots);
     if(entry.index<slots.Count&&slots[entry.index]==skip){
      slots[entry.index]=entry.original;
      r.SetSharedMaterials(slots);
     }
    }
   }finally{
    owner=null;
    swaps.Clear();
    slots.Clear();
   }
  }
  // Unity calls onPostRender before the final image events. Keep commands alive
  // until the next pre-cull or UI cleanup, but restore renderer slots immediately.
  public void Detach(Camera cam=null){
   if(cam&&cam!=attached)return;
   if(attached){
    attached.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,draw);
    if(layer)attached.RemoveCommandBuffer(CameraEvent.AfterEverything,blend);
   }
   attached=null;
   blend.Clear();draw.Clear();
   if(layer)RenderTexture.ReleaseTemporary(layer);
   layer=null;
  }
  static void Free(Material m){
   if(Application.isPlaying)Object.Destroy(m);else Object.DestroyImmediate(m);
  }
  void ClearCache(){foreach(var m in cache.Values)Free(m);cache.Clear();}
  public void Dispose(){End();Detach();ClearCache();Free(skip);Free(resolve);draw.Dispose();blend.Dispose();if(shaders)shaders.Unload(true);shaders=null;}
 }
}
