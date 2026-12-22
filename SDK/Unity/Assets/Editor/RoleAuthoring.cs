using System;
using System.Collections.Generic;
using UnityEngine;
// Optional editor-only authoring hooks. Each recipe owns its own implementation.
public abstract class RoleAuthoring {
 static readonly Dictionary<string,RoleAuthoring> entries=new Dictionary<string,RoleAuthoring>();
 public static void Register(string id,RoleAuthoring value)=>entries.Add(id,value);
 public static RoleAuthoring Find(string id)=>entries.TryGetValue(id,out var value)?value:null;
 public virtual void Prepare(){}
 public virtual void MeshReady(Mesh mesh,string[] slots){}
 public virtual bool Initialize(CharacterRecipe recipe,string folder,SkinnedMeshRenderer skin)=>false;
 public virtual void Upgrade(CharacterRecipe recipe,SkinnedMeshRenderer skin,int schema){}
 public virtual void BeforeBake(CharacterRecipe recipe){}
 // Edit the shared materials in place. Existing recipe-only hooks still run once.
 public virtual void BeforeBake(CharacterRecipe recipe,Material[] materials)=>BeforeBake(recipe);
 internal static void ApplyBeforeBake(RoleAuthoring author,CharacterRecipe recipe,SkinnedMeshRenderer skin,bool generatedContour){
  // MeshReady may have written its own UV5. Reset stale state before the hook
  // declares the authored guide, since the generic baker skips occupied channels.
  recipe.rig.bakedContour=generatedContour;
  author?.BeforeBake(recipe,skin.sharedMaterials);
 }
}
