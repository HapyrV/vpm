using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>
    /// Shared by the Hapyr tools (each package carries its own copy, so none depends on another): buttons that open the other
    /// installed tools' settings, and a one-time Console hint the first time a tool loads in a project.
    /// </summary>
    internal static class HapyrLinks
    {
        private static readonly (string label, string path, string type)[] Tools =
        {
            ("Theme Loader", "Preferences/Hapyr/Theme Loader", "Hapyr.Retroma.RetromaEditorTheme, Hapyr.ThemeLoader.Editor"),
            ("Font Loader", "Project/Hapyr/Font Loader", "Hapyr.FontLoader.FontLoader, Hapyr.FontLoader.Editor"),
            ("Menu Sorter", "Project/Hapyr/Menu Sorter", "Hapyr.MenuSorter.MenuSorter, Hapyr.MenuSorter.Editor"),
            ("Hierarchy Colours", "Preferences/Hapyr/Hierarchy Colours", "Hapyr.HierarchyColors.HierarchyColors, Hapyr.HierarchyColors.Editor"),
        };

        private static (string label, string path)[] installed;

        /// <summary>A row of buttons to the other Hapyr tools' settings pages (nothing when none is installed).</summary>
        public static void Footer(string self)
        {
            if (installed == null)
                installed = Tools.Where(t => Type.GetType(t.type) != null).Select(t => (t.label, t.path)).ToArray();
            (string label, string path)[] others = installed.Where(t => t.label != self).ToArray();
            if (others.Length == 0)
                return;
            EditorGUILayout.Space(10);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Other Hapyr tools:", EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                foreach ((string label, string path) in others)
                {
                    if (!GUILayout.Button(label + " settings", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        continue;
                    if (path.StartsWith("Preferences/", StringComparison.Ordinal))
                        SettingsService.OpenUserPreferences(path);
                    else
                        SettingsService.OpenProjectSettings(path);
                }
            }
        }

        /// <summary>Logs a line the first time this tool loads in this project; never again after that.</summary>
        public static void FirstRunHint(string tool, string message)
        {
            string key = "Hapyr." + tool.Replace(" ", "") + ".Hinted:" + Application.dataPath;
            if (EditorPrefs.GetBool(key, false))
                return;
            EditorPrefs.SetBool(key, true);
            Debug.Log("[" + tool + "] " + message);
        }
    }
}
