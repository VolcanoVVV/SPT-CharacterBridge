using System;
using System.IO;
using UnityEngine;
#if CB_IL2CPP
using Il2CppInterop.Runtime;
#endif

namespace CharacterBridge {
// The caller owns the bundle and must keep it loaded for the lifetime of Avatar.
// No scene instances, materials, or role extensions are created by this reader.
internal sealed class RigAssets {
 internal readonly GameObject Prefab;
 internal readonly SkinnedMeshRenderer Avatar;
 internal readonly string ProfileJson,Descriptor,Hands;
 internal readonly int Vertices;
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
  if(bundle.Contains(PackageContract.Address))
   Descriptor=Load<TextAsset>(bundle,PackageContract.Address).text
    ??throw new InvalidDataException("CB100 unreadable manifest");
  if(bundle.Contains(HandFile))Hands=Load<TextAsset>(bundle,HandFile).text;
  Prefab=Load<GameObject>(bundle,folder+"avatar.prefab");
  Avatar=Prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
  if(!Avatar||!Avatar.sharedMesh)throw new InvalidDataException("Missing rig mesh");
  Vertices=Avatar.sharedMesh.vertexCount;
 }
}
}
