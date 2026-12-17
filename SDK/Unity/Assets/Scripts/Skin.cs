// Serialization fields for the role builder. Game implementations come from the host.
#pragma warning disable 0169
using UnityEngine;
namespace Diz.Skinning {
 public class Skin : AbstractSkin {
  [SerializeField] private SkinnedMeshRenderer _skinnedMeshRenderer;
  [SerializeField] private string[] _bonePaths;
  [SerializeField] private string _rootBonePath;
 }
}
