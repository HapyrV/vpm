using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>Preferences > Hapyr > Hierarchy Colours (per user: the colours themselves live on the GameObjects).</summary>
    internal sealed class HierarchyColorsSettingsProvider : SettingsProvider
    {
        private HierarchyColorsSettingsProvider() : base(HierarchyColors.SettingsPath, SettingsScope.User)
        {
            keywords = new HashSet<string> { "hierarchy", "colour", "color", "label", "name", "hapyr" };
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new HierarchyColorsSettingsProvider();

        private static bool Changed(bool value, bool current, out bool result)
        {
            result = value;
            return value != current;
        }

        public override void OnGUI(string searchContext)
        {
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 6, 6) }))
            {
                EditorGUILayout.LabelField("Colours the names of GameObjects in the Hierarchy. Right-click an object > Hierarchy Colour to pick a colour; the colour is stored on the object (an editor-only Hierarchy Colour component), so it travels with prefabs.", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(4);

                if (Changed(EditorGUILayout.ToggleLeft("Colour names in the Hierarchy", HierarchyColors.Enabled, EditorStyles.boldLabel), HierarchyColors.Enabled, out bool on))
                    HierarchyColors.Enabled = on;
                EditorGUILayout.LabelField(HierarchyColors.NamesPatched
                        ? "   Names are drawn in their colour; selected rows keep Unity's selection colour, inactive objects are dimmed."
                        : "   The Harmony library (shipped with the VRChat SDK) was not found, so coloured rows get a colour bar instead of a coloured name.",
                    EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Presets", EditorStyles.boldLabel);
                Swatches.Draw(null, out _);

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Color Labeler", EditorStyles.boldLabel);
                if (!ColorLabeler.Installed)
                {
                    EditorGUILayout.LabelField("Not installed. If you add it, its labels can show as name colours too.", EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    if (Changed(EditorGUILayout.ToggleLeft("Show Color Labeler labels as name colours (panels bold)", HierarchyColors.UseColorLabeler), HierarchyColors.UseColorLabeler, out bool use))
                        HierarchyColors.UseColorLabeler = use;
                    using (new EditorGUI.DisabledScope(!HierarchyColors.ColorLabelerPatched))
                    {
                        if (Changed(EditorGUILayout.ToggleLeft("Hide Color Labeler's own bars, icons and panels in the Hierarchy", HierarchyColors.HideColorLabelerRows), HierarchyColors.HideColorLabelerRows, out bool hide))
                            HierarchyColors.HideColorLabelerRows = hide;
                    }
                    EditorGUILayout.LabelField("   Its right-click label menu keeps working. A Hierarchy Colour on the same object wins over its label.", EditorStyles.wordWrappedMiniLabel);
                }
                HapyrLinks.Footer("Hierarchy Colours");
            }
        }
    }
}
