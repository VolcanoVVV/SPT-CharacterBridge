using System;
using System.Collections.Generic;
using UnityEngine;

namespace CharacterBridge {
 // Hold renderer identities, not snapshots of a partially loaded outfit.
 // Inactive pool entries are retained until destroyed. No timers or frame
 // deduplication: two cameras can see different outfits in the same frame.
 internal sealed class SkinRoster {
  sealed class Entry {
   public SkinnedMeshRenderer skin;
   public Mesh mesh;
   public Transform root;
   public bool needsBones;
   public int state=-1;
  }
  readonly HashSet<string> names=new HashSet<string>(StringComparer.Ordinal);
  readonly HashSet<string> bodyNames=new HashSet<string>(StringComparer.Ordinal);
  public bool IsBody(SkinnedMeshRenderer skin)=>skin&&skin.sharedMesh&&bodyNames.Contains(skin.sharedMesh.name);
  readonly Dictionary<SkinnedMeshRenderer,Entry> index=new Dictionary<SkinnedMeshRenderer,Entry>();
  readonly List<Entry> known=new List<Entry>();
  readonly List<SkinnedMeshRenderer> visible=new List<SkinnedMeshRenderer>();
  bool dirty;
  internal Func<SkinnedMeshRenderer,bool> RetainHidden;
  public int Count=>known.Count;
  public void Register(Profile p){
   dirty=true;
   bodyNames.UnionWith(p.selectors);
   names.UnionWith(p.selectors);
   if(!string.IsNullOrEmpty(p.firstPerson))names.Add(p.firstPerson);
  }
  public void Clear(){
   index.Clear();known.Clear();visible.Clear();dirty=false;
  }
  public bool Observe(SkinnedMeshRenderer skin,bool rebind=false,bool bodySlot=false){
   if(!skin)return false;
   if(index.TryGetValue(skin,out var tracked)){
    if(rebind){tracked.state=-1;dirty=true;}
    return true;
   }
   var mesh=skin.sharedMesh;
   // A native body slot can start empty or use a placeholder mesh. Observe
   // its identity, but never submit an unrelated mesh to the matcher.
   if(!bodySlot){
    if(mesh&&!names.Contains(mesh.name))return false;
    if(!mesh&&!rebind)return false;
   }
   var e=new Entry{skin=skin};
   index.Add(skin,e);known.Add(e);dirty=true;
   return true;
  }
  public void Invalidate(){
   // A pool can strip the bones while retaining both mesh and root. Resample
   // on an explicit notification, otherwise only poll incomplete bindings.
   foreach(var entry in known)entry.state=-1;
   dirty=true;
  }
  public bool Refresh(Action<List<SkinnedMeshRenderer>> reconcile){
   for(int i=known.Count-1;i>=0;i--){
    var entry=known[i];
    var skin=entry.skin;
    if(!skin){
     index.Remove(skin);known.RemoveAt(i);dirty=true;continue;
    }
    var mesh=skin.sharedMesh;
    var root=skin.rootBone;
    var go=skin.gameObject;
    int state=(go.activeInHierarchy?1:0)|(skin.enabled?2:0)|(skin.forceRenderingOff?4:0)|
              (go.layer<<3)|((int)skin.shadowCastingMode<<8);
    // The same native Transform can be represented by a different managed wrapper.
    if(state==entry.state&&mesh==entry.mesh&&(ReferenceEquals(root,entry.root)||root==entry.root)){
     if(!entry.needsBones||(state&3)!=3||skin.bones.Length==0)continue;
     entry.needsBones=false;
    }else{
     entry.needsBones=mesh&&(state&3)==3&&bodyNames.Contains(mesh.name)&&skin.bones.Length==0;
    }
    entry.mesh=mesh;entry.root=root;entry.state=state;dirty=true;
   }
   if(!dirty)return false;
   dirty=false;visible.Clear();
   foreach(var e in known)if(e.mesh&&names.Contains(e.mesh.name)&&((e.state&1)!=0||RetainHidden!=null&&RetainHidden(e.skin)))visible.Add(e.skin);
   try{reconcile(visible);}
   catch{dirty=true;throw;}
   finally{visible.Clear();}
   return true;
  }
 }
}
