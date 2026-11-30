using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>
    /// Draws Hierarchy names in their colour. Harmony wraps Unity's GameObjectTreeViewGUI.OnContentGUI: for a coloured row
    /// the label styles get the colour (and bold) for that one draw and are put back right after. Only the normal, hover,
    /// active and focused text colours change, so selected rows keep Unity's selection colour; the "disabled" styles get
    /// half alpha, so inactive objects stay dimmed.
    ///
    /// With Color Labeler installed, its own bars, icons and panels are skipped while Unity draws the Hierarchy (its
    /// right-click menu and the Project window are left alone).
    /// </summary>
    internal static class HierarchyNamesPatch
    {
        private const BindingFlags SAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags IAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Type GuiType = typeof(Editor).Assembly.GetType("UnityEditor.GameObjectTreeViewGUI");
        private static readonly Type TvGuiType = typeof(Editor).Assembly.GetType("UnityEditor.IMGUI.Controls.TreeViewGUI");
        private static PropertyInfo lineStyleProp;
        private static readonly List<FieldInfo> StyleFields = new List<FieldInfo>();
        private static Harmony harmony;
        private static bool inLabelerRow;

        /// <summary>Rows recoloured and exceptions swallowed since the last reload (for checks).</summary>
        public static int Hits, Errors;

        // Patching at load time makes Harmony compile a copy of OnContentGUI outside any OnGUI, and Mono then runs the static
        // init of the style classes it touches (TreeViewGUI.Styles, GameObjectStyles) outside GUI. That yields
        // "StyleNotFoundError" styles: red names and no selection background until the next reload. So the patch waits until
        // the Hierarchy has drawn a row (Unity's own draw has built the styles by then).
        [InitializeOnLoadMethod]
        private static void Init()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
                return;
            EditorApplication.hierarchyWindowItemOnGUI += WaitForGui;
        }

        private static void WaitForGui(int id, Rect r)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;
            EditorApplication.hierarchyWindowItemOnGUI -= WaitForGui;
            EditorApplication.delayCall += Apply;
        }

        private static void Apply()
        {
            if (harmony != null)
                return;
            harmony = new Harmony("com.hapyr.hierarchy-colors");
            MethodInfo target = GuiType?.GetMethod("OnContentGUI", IAll | BindingFlags.DeclaredOnly);
            if (target != null && TvGuiType != null)
            {
                lineStyleProp = TvGuiType.GetProperty("lineStyle", IAll);
                // Only label styles, read lazily inside OnGUI (reading them outside GUI breaks Unity's style init).
                Type gs = GuiType.GetNestedType("GameObjectStyles", SAll);
                foreach (string n in new[] { "disabledLabel", "prefabLabel", "disabledPrefabLabel", "brokenPrefabLabel", "disabledBrokenPrefabLabel" })
                    if (gs?.GetField(n, SAll) is FieldInfo f && f.FieldType == typeof(GUIStyle))
                        StyleFields.Add(f);
                Type ts = TvGuiType.GetNestedType("Styles", SAll);
                foreach (string n in new[] { "lineStyle", "lineBoldStyle" })
                    if (ts?.GetField(n, SAll) is FieldInfo f && f.FieldType == typeof(GUIStyle))
                        StyleFields.Add(f);
                try
                {
                    harmony.Patch(target, prefix: Hook(nameof(Prefix)), finalizer: Hook(nameof(Finalizer)));
                    HierarchyColors.NamesPatched = true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Hierarchy Colours] names are not coloured (Unity changed its Hierarchy code?): " + e.Message);
                }
            }
            PatchColorLabeler();
            EditorApplication.RepaintHierarchyWindow();
        }

        private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(HierarchyNamesPatch).GetMethod(name, SAll));

        // ---- names --------------------------------------------------------------------------------------------------

        private struct Saved
        {
            public GUIStyle Style;
            public Color Normal, Hover, Active, Focused;
            public FontStyle Font;
        }

        private static readonly List<Saved> SavedStyles = new List<Saved>(8);
        private static readonly List<GUIStyle> Scratch = new List<GUIStyle>(8);

        private static void Prefix(object __instance, TreeViewItem item, out bool __state)
        {
            __state = false;
            try
            {
                if (item == null || Event.current == null || Event.current.type != EventType.Repaint)
                    return;
                if (!HierarchyColors.TryGetColor(EditorUtility.InstanceIDToObject(item.id) as GameObject, out Color c, out bool bold))
                    return;
                Scratch.Clear();
                if (lineStyleProp?.GetValue(__instance) is GUIStyle ls)
                    Scratch.Add(ls);
                foreach (FieldInfo f in StyleFields)
                    if (f.GetValue(null) is GUIStyle s && !Scratch.Contains(s))
                        Scratch.Add(s);
                SavedStyles.Clear();
                foreach (GUIStyle s in Scratch)
                {
                    SavedStyles.Add(new Saved { Style = s, Normal = s.normal.textColor, Hover = s.hover.textColor, Active = s.active.textColor, Focused = s.focused.textColor, Font = s.fontStyle });
                    Color col = c;
                    if (s.name != null && s.name.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) >= 0)
                        col.a = 0.5f;
                    s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = col;
                    if (bold)
                        s.fontStyle = FontStyle.Bold;
                }
                __state = true;
                Hits++;
            }
            catch (Exception)
            {
                Errors++;
                Restore();
            }
        }

        private static Exception Finalizer(Exception __exception, bool __state)
        {
            if (__state)
                Restore();
            return __exception;
        }

        private static void Restore()
        {
            foreach (Saved v in SavedStyles)
            {
                v.Style.normal.textColor = v.Normal;
                v.Style.hover.textColor = v.Hover;
                v.Style.active.textColor = v.Active;
                v.Style.focused.textColor = v.Focused;
                v.Style.fontStyle = v.Font;
            }
            SavedStyles.Clear();
        }

        // ---- Color Labeler ------------------------------------------------------------------------------------------

        private static void PatchColorLabeler()
        {
            Type t = ColorLabeler.Installed ? ColorLabeler.Labeler : null;
            if (t == null)
                return;
            MethodInfo row = t.GetMethod("OnHierarchyGUI", SAll);
            MethodInfo mark = t.GetMethod("DrawColorMark", SAll);
            MethodInfo panel = t.GetMethod("DrawPanel", SAll);
            if (row == null || (mark == null && panel == null))
                return;
            try
            {
                harmony.Patch(row, prefix: Hook(nameof(LabelerRowPrefix)), finalizer: Hook(nameof(LabelerRowFinalizer)));
                if (mark != null)
                    harmony.Patch(mark, prefix: Hook(nameof(SkipLabelerDraw)));
                if (panel != null)
                    harmony.Patch(panel, prefix: Hook(nameof(SkipLabelerDraw)));
                HierarchyColors.ColorLabelerPatched = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Hierarchy Colours] Color Labeler's own row colours cannot be hidden: " + e.Message);
            }
        }

        private static void LabelerRowPrefix() => inLabelerRow = true;

        private static Exception LabelerRowFinalizer(Exception __exception)
        {
            inLabelerRow = false;
            return __exception;
        }

        // false = skip Color Labeler's draw.
        private static bool SkipLabelerDraw() =>
            !(inLabelerRow && HierarchyColors.Enabled && HierarchyColors.UseColorLabeler && HierarchyColors.HideColorLabelerRows);
    }
}
