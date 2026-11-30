using nadena.dev.ndmf;
using UnityEngine;

[assembly: ExportsPlugin(typeof(Hapyr.HierarchyColors.StripHierarchyColors))]

namespace Hapyr.HierarchyColors
{
    /// <summary>
    /// Removes Hierarchy Colour components from the avatar build copy first thing (Resolving phase), so optimisers such as
    /// Avatar Optimizer neither warn about an unknown component nor keep objects because one is on them. The scene and the
    /// prefabs keep their colours.
    /// </summary>
    public sealed class StripHierarchyColors : Plugin<StripHierarchyColors>
    {
        public override string QualifiedName => "com.hapyr.hierarchy-colors.strip";
        public override string DisplayName => "Hapyr Hierarchy Colours (strip)";

        protected override void Configure()
        {
            InPhase(BuildPhase.Resolving).Run("Remove Hierarchy Colour components", ctx =>
            {
                foreach (HierarchyColor c in ctx.AvatarRootObject.GetComponentsInChildren<HierarchyColor>(true))
                    Object.DestroyImmediate(c);
            });
        }
    }
}
