using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CharacterBridge;

internal static class BlendShapeBuffers
{
    // Unity 6000.5.7f1's generated Mesh getter calls AsSpan on all three arrays.
    // A zero-length span represents an omitted channel without a null wrapper.
    // Only the empty buffer is shared. Unity cannot write any vertices into it.
    internal static readonly Il2CppStructArray<Vector3> Empty = new(0);
}
