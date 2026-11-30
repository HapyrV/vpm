using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>
    /// Colours this GameObject's name in the Hierarchy (Hapyr Hierarchy Colours). Editor only: it does nothing at run time,
    /// the VRChat SDK removes it from uploads (IEditorOnly) and, with NDMF installed, it is removed from the avatar build
    /// copy before any other plugin sees it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Hapyr/Hierarchy Colour")]
    public sealed class HierarchyColor : MonoBehaviour
#if HAPYR_VRCSDK
        , VRC.SDKBase.IEditorOnly
#endif
    {
        [Tooltip("Colour of the name in the Hierarchy.")]
        public Color color = new Color(0.392f, 0.706f, 1f, 1f);

        [Tooltip("Draw the name bold, for group headers.")]
        public bool bold;
    }
}
