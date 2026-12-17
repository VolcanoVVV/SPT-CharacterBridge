// Serialization fields for the role builder. Game implementations come from the host.
#pragma warning disable 0169
using UnityEngine;
namespace EFT.Visual {
 public class LoddedSkin : MonoBehaviour {
  [SerializeField] private Diz.Skinning.AbstractSkin[] _lods;
 }
}
