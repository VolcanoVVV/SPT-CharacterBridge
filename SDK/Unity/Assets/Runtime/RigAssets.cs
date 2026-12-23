using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if CB_IL2CPP
using Il2CppInterop.Runtime;
#endif

namespace CharacterBridge {
// Snapshot the actual addresses once per read. AssetBundle.Contains returned a
// false positive for an absent optional file in the Unity 6 IL2CPP player.
internal sealed class RigAddresses {
 internal const string Performance="assets/cbperformance.json";
 internal const string Portrait="assets/portrait.shader";
 readonly HashSet<string> names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 internal RigAddresses(IEnumerable<string> addresses){
  if(addresses==null)throw new InvalidDataException("Missing rig address list");
  foreach(var name in addresses)
   if(string.IsNullOrEmpty(name)||!names.Add(name))throw new InvalidDataException("Invalid or duplicate rig address "+name);
 }
 internal bool Has(string address)=>names.Contains(address);
 internal void CheckRequired(PackageContract contract,string settings){
  foreach(var feature in contract.requiredFeatures){
   string file=feature switch {
    "PMX"=>Performance,"EmbeddedRenderer"=>Portrait,"RoleSettings"=>settings,_=>null
   };
   if(file!=null&&!Has(file))throw new InvalidDataException("CB108 missing "+feature+" asset "+file);
  }
 }
}

// The caller owns the bundle and must keep it loaded for the lifetime of Avatar.
// No scene instances, materials, or role extensions are created by this reader.
internal sealed class RigAssets {
 internal readonly GameObject Prefab;
 internal readonly SkinnedMeshRenderer Avatar;
 internal readonly string ProfileJson,Descriptor,Hands;
 internal readonly int Vertices;
 internal readonly RigAddresses Addresses;
 const string HandFile="assets/cbhands.json";

 internal static T Load<T>(AssetBundle bundle,string address) where T:UnityEngine.Object {
#if CB_IL2CPP
  var asset=bundle.LoadAsset(address,Il2CppType.Of<T>())?.TryCast<T>();
#else
  var asset=bundle.LoadAsset<T>(address);
#endif
  if(!asset)throw new InvalidDataException("Missing rig asset "+address);
  return asset;
 }

 internal RigAssets(AssetBundle bundle,string role){
  if(!bundle||string.IsNullOrEmpty(role))throw new InvalidDataException("Missing rig bundle or ID");
  foreach(char c in role)if(!char.IsLetterOrDigit(c))throw new InvalidDataException("Invalid rig ID");
  string folder="assets/output/"+role.ToLowerInvariant()+"/";
  ProfileJson=Load<TextAsset>(bundle,folder+"characterprofile.json").text;
  Addresses=new RigAddresses(bundle.GetAllAssetNames());
  if(Addresses.Has(PackageContract.Address))
   Descriptor=Load<TextAsset>(bundle,PackageContract.Address).text
    ??throw new InvalidDataException("CB100 unreadable manifest");
  if(Addresses.Has(HandFile))Hands=Load<TextAsset>(bundle,HandFile).text;
  Prefab=Load<GameObject>(bundle,folder+"avatar.prefab");
  Avatar=Prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  if(!Avatar||!Avatar.sharedMesh)throw new InvalidDataException("Missing rig mesh");
  Vertices=Avatar.sharedMesh.vertexCount;
 }
}
}
