using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Unity's UI Toolkit editor theme (main toolbar, Scene view toolbar and overlays, tab bars, fields, Package Manager, ...) is a set of
    /// "Dark" style sheets (DefaultCommonDark, ToolbarDark, EditorToolbarDark, MainToolbarDark, OverlayDark, ...). Some are attached to
    /// single elements, below anything Retroma can add, and use literal colours as well as variables, so a sheet on top cannot win.
    /// Instead the colour table of each of those sheets is recoloured in place, the same way RetromaCatalog recolours the IMGUI style
    /// catalog: greys onto the Retroma ramp, Unity's blue onto the accent. No Unity file is touched. The original tables are kept in
    /// SessionState (the sheets are native objects and stay changed across script reloads), and Restore() puts them back.
    /// Some tools ship sheets that do the same with greys written as literals (Poiyomi/Thry's material inspector, the VRChat SDK):
    /// those named in ToolSheets are recoloured the same way. Their own colours (pinks, greens, reds) are left as they are.
    /// </summary>
    public static class RetromaSheets
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const string StoreKey = "Hapyr.Retroma.SheetOriginals";

        private static Dictionary<int, Color[]> originals;   // sheet instance id -> Unity's own colour table

        public static bool Applied => Store().Count > 0;

        // Tool sheets recoloured like Unity's (asset names; Thry's selectable themes end in ".thrytheme").
        private static readonly HashSet<string> ToolSheets = new HashSet<string>(StringComparer.Ordinal)
        {
            "ThryTheme", "MaskLevels", "TranslatorEditorStyles", "AvatarMaterialTranslatorStyles",
            "VRCSdkPanelStyles", "VRCSdkBuilderStyles", "VRCSDKSettingsStyle", "VRCSdkAvatarBuilderContentInfoStyles",
            "StepFoldoutStyles", "ChecklistStyles", "ThumbnailStyles", "TagsFieldStyles", "OptionsPopupFieldStyles", "ModalStyles",
            "BuilderProgressStyles", "AvatarSelectorStyles",
        };

        private static bool IsToolSheet(StyleSheet sheet) =>
            ToolSheets.Contains(sheet.name) || sheet.name.EndsWith(".thrytheme", StringComparison.Ordinal);

        /// <summary>True once a sheet of the Poiyomi/Thry inspector has been recoloured (it loads with the first material shown).</summary>
        public static bool HasThry { get; private set; }

        /// <summary>Recolours after a short pause (the accent may still be moving); the panels are then restyled by RetromaEditorTheme.Refresh.</summary>
        public static void ScheduleApply() => ApplyLater.Schedule();

        private static readonly Debounce ApplyLater = new Debounce(0.3, () =>
        {
            if (Apply() > 0)
                RetromaEditorTheme.Refresh();
        });

        /// <summary>Recolours every Unity dark sheet; returns how many.</summary>
        public static int Apply()
        {
            if (!EditorGUIUtility.isProSkin)
                return 0;
            Dictionary<int, Color[]> store = Store();
            int sheets = 0, colours = 0;
            foreach (StyleSheet sheet in ThemedSheets())
            {
                if (sheet.name.StartsWith("Thry", StringComparison.Ordinal))
                    HasThry = true;
                Color[] table = TableOf(sheet);
                if (table == null)
                    continue;
                int id = sheet.GetInstanceID();
                if (!store.TryGetValue(id, out Color[] original) || original.Length != table.Length)
                {
                    original = (Color[])table.Clone();
                    store[id] = original;
                }
                for (int i = 0; i < table.Length; i++)
                    table[i] = RetromaCatalog.Retheme(original[i]);
                sheets++;
                colours += table.Length;
            }
            Save(store);
            if (ThemeSettings.Log)
                Debug.Log("[Theme Loader] recoloured " + colours + " colours in " + sheets + " Unity UI Toolkit sheets");
            return sheets;
        }

        public static void Restore()
        {
            Dictionary<int, Color[]> store = Store();
            foreach (KeyValuePair<int, Color[]> kv in store)
            {
                Color[] table = EditorUtility.InstanceIDToObject(kv.Key) is StyleSheet sheet ? TableOf(sheet) : null;
                if (table != null && table.Length == kv.Value.Length)
                    Array.Copy(kv.Value, table, table.Length);
            }
            store.Clear();
            SessionState.EraseString(StoreKey);
        }

        /// <summary>
        /// Unity loads a dark sheet again now and then (a window type opened for the first time, a theme switch); the new one is
        /// pristine, so theme it too. Costs one Resources.FindObjectsOfTypeAll (tens of ms in a big scene): RetromaEditorTheme
        /// calls it only after the window layout changed, after Unity rebuilt its catalog, and every few minutes.
        /// </summary>
        public static void Verify()
        {
            Dictionary<int, Color[]> store = Store();
            bool fresh = false;
            foreach (StyleSheet sheet in ThemedSheets())
            {
                if (sheet.name.StartsWith("Thry", StringComparison.Ordinal))
                    HasThry = true;
                if (!store.ContainsKey(sheet.GetInstanceID()))
                    fresh = true;
            }
            if (store.Count > 0 && fresh)
                ScheduleApply();
        }

        // Unity's own sheets live in its editor resources (no Assets/ or Packages/ path); "Dark" marks the dark theme.
        // Tool sheets are matched by name and must come from the project (Assets/ or Packages/).
        private static IEnumerable<StyleSheet> ThemedSheets()
        {
            foreach (StyleSheet sheet in Resources.FindObjectsOfTypeAll<StyleSheet>())
            {
                if (sheet == null)
                    continue;
                bool tool = IsToolSheet(sheet);
                if (!tool && sheet.name.IndexOf("Dark", StringComparison.Ordinal) < 0)
                    continue;
                string path = AssetDatabase.GetAssetPath(sheet);
                bool unity = string.IsNullOrEmpty(path) || path.StartsWith("Library/", StringComparison.Ordinal);
                if (tool ? !unity : unity)
                    yield return sheet;
            }
        }

        // StyleSheet keeps its colours in an internal array; found by type so a renamed field still works.
        private static Color[] TableOf(StyleSheet sheet) =>
            sheet.GetType().GetFields(Any).FirstOrDefault(f => f.FieldType == typeof(Color[]))?.GetValue(sheet) as Color[];

        // ---- originals, kept across script reloads ----------------------------------------------------------------------

        private static Dictionary<int, Color[]> Store()
        {
            if (originals != null)
                return originals;
            originals = new Dictionary<int, Color[]>();
            foreach (string entry in SessionState.GetString(StoreKey, string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = entry.IndexOf(':');
                if (colon < 0 || !int.TryParse(entry.Substring(0, colon), out int id))
                    continue;
                string[] bits = entry.Substring(colon + 1).Split(',');
                var table = new Color[bits.Length / 4];
                for (int i = 0; i < table.Length; i++)
                    table[i] = new Color(Parse(bits[i * 4]), Parse(bits[i * 4 + 1]), Parse(bits[i * 4 + 2]), Parse(bits[i * 4 + 3]));
                originals[id] = table;
            }
            return originals;
        }

        private static void Save(Dictionary<int, Color[]> store)
        {
            var sb = new StringBuilder();
            foreach (KeyValuePair<int, Color[]> kv in store)
            {
                sb.Append(kv.Key).Append(':');
                foreach (Color c in kv.Value)
                    sb.Append(Fmt(c.r)).Append(',').Append(Fmt(c.g)).Append(',').Append(Fmt(c.b)).Append(',').Append(Fmt(c.a)).Append(',');
                sb.Append(';');
            }
            SessionState.SetString(StoreKey, sb.ToString());
        }

        private static string Fmt(float f) => f.ToString("R", CultureInfo.InvariantCulture);

        private static float Parse(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
    }
}
