using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// A few editor panels paint with colours written into Unity's C# code instead of the skin or the style catalog (found by
    /// listing every static grey Color field of the editor, 2022.3). Those fields are recoloured with the catalog's mapping
    /// while the theme is on and put back by Restore(). They are plain managed fields, so a script reload resets them to Unity's
    /// values and Apply() runs again. Fields this Unity version does not have are skipped.
    /// </summary>
    public static class RetromaStatics
    {
        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // type, field: what it paints
        private static readonly (string type, string field)[] Fields =
        {
            ("UnityEditor.SceneVisibilityHierarchyGUI+Styles", "backgroundColor"),                // Hierarchy: the eye / hand column
            ("UnityEditor.SceneVisibilityHierarchyGUI+Styles", "hoveredBackgroundColor"),
            ("UnityEditor.SceneVisibilityHierarchyGUI+Styles", "selectedBackgroundColor"),
            ("UnityEditor.SceneVisibilityHierarchyGUI+Styles", "selectedNoFocusBackgroundColor"),
            ("UnityEditor.GameObjectTreeViewGUI+GameObjectStyles", "hoveredBackgroundColor"),    // Hierarchy: row under the mouse
            ("UnityEditor.ContainerWindow", "darkSkinColor"),                                     // behind docked panels, while resizing
            ("UnityEditor.EditorGUI", "kCurveBGColor"),                                           // curve fields (particle systems, ...)
            ("UnityEditor.AnimEditor", "s_InRangeColorDark"),                                     // Animation window: the clip's range
        };

        private static readonly Dictionary<FieldInfo, object> originals = new Dictionary<FieldInfo, object>();

        public static bool Applied => originals.Count > 0;

        /// <summary>Recolours every listed field from Unity's own value; returns how many were changed.</summary>
        public static int Apply()
        {
            if (!EditorGUIUtility.isProSkin)
                return 0;
            int count = 0;
            foreach ((string type, string field) in Fields)
            {
                FieldInfo f = Find(type, field);
                if (f == null)
                    continue;
                try
                {
                    if (!originals.TryGetValue(f, out object original))
                        originals[f] = original = f.GetValue(null);
                    Color c = original is Color32 c32 ? (Color)c32 : (Color)original;
                    Color m = RetromaCatalog.Retheme(c);
                    f.SetValue(null, f.FieldType == typeof(Color32) ? (object)(Color32)m : m);
                    count++;
                }
                catch (Exception e)
                {
                    if (ThemeSettings.Log)
                        Debug.LogWarning("[Theme Loader] " + type + "." + field + " left as it is: " + e.Message);
                }
            }
            return count;
        }

        public static void Restore()
        {
            foreach (KeyValuePair<FieldInfo, object> kv in originals)
            {
                try { kv.Key.SetValue(null, kv.Value); }
                catch (Exception) { /* a field that cannot be written was never changed */ }
            }
            originals.Clear();
        }

        private static FieldInfo Find(string type, string field)
        {
            Type t = typeof(Editor).Assembly.GetType(type);
            FieldInfo f = t?.GetField(field, Statics);
            return f != null && (f.FieldType == typeof(Color) || f.FieldType == typeof(Color32)) && !f.IsLiteral ? f : null;
        }
    }
}
