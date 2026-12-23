using UnityEngine;

namespace CharacterBridge {
// Both the hand targets and the visual must use the same factor. Never
// accumulate scale on a pooled transform or move a newly substituted item.
internal static class PreviewGrip {
    internal static float Strength(int type, int twoHanded, int oneHanded, float ratio, float setting) =>
        ratio < 1 && (type == twoHanded || type == oneHanded) ? setting : 0;

    internal static bool Apply(RenderOffset offset, Camera camera, Rig rig, Transform sampled, Transform parent, Transform current) {
        if (!sampled || sampled != current || current.parent != parent || !current.gameObject.activeInHierarchy ||
            camera.transform.IsChildOf(current) || rig.Anchor.IsChildOf(current) || !rig.MatchesGrip(current)) return false;
        offset.Apply(camera, current, rig.ItemOffset, rig.ItemPivot, Mathf.Lerp(1, rig.ItemScale, rig.P.ik));
        return true;
    }
}
}
