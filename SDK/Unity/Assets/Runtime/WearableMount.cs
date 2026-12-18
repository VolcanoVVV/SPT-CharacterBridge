using UnityEngine;
namespace com.volcano.characterbridge {
// Optional integration for visual clothing outside the game's slot system.
// Place this component on the attachment root, never on the player root.
public sealed class WearableMount:MonoBehaviour {
 public Transform driver;
 public WearableFit.Region region;
}
}
