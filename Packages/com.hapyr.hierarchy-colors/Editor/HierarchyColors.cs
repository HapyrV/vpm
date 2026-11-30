using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>
    /// Hapyr Hierarchy Colours: which colour a Hierarchy row's name gets, the right-click menu that sets it, and the settings.
    /// The names themselves are coloured by the Harmony patch (Hapyr.HierarchyColors.Harmony, needs the Harmony library the
    /// VRChat SDK ships); without it each coloured row gets a small colour bar instead.
    /// </summary>
    [InitializeOnLoad]
    public static class HierarchyColors
    {
        public const string MenuRoot = "Tools/Hapyr/Hierarchy Colours";
        public const string SettingsPath = "Preferences/Hapyr/Hierarchy Colours";
        private const string Pref = "Hapyr.HierarchyColors.";

        /// <summary>Set by the Harmony assembly once the name colouring is patched in.</summary>
        public static bool NamesPatched { get; set; }

        /// <summary>Set by the Harmony assembly once Color Labeler's own row fills can be hidden.</summary>
        public static bool ColorLabelerPatched { get; set; }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Pref + "Enabled", true);
            set { EditorPrefs.SetBool(Pref + "Enabled", value); EditorApplication.RepaintHierarchyWindow(); }
        }

        /// <summary>Show Color Labeler's labels (and panels, bold) as name colours.</summary>
        public static bool UseColorLabeler
        {
            get => EditorPrefs.GetBool(Pref + "ColorLabeler", true);
            set { EditorPrefs.SetBool(Pref + "ColorLabeler", value); EditorApplication.RepaintHierarchyWindow(); }
        }

        /// <summary>Hide Color Labeler's own bars, icons and panels in the Hierarchy (its right-click menu stays).</summary>
        public static bool HideColorLabelerRows
        {
            get => EditorPrefs.GetBool(Pref + "HideColorLabelerRows", true);
            set { EditorPrefs.SetBool(Pref + "HideColorLabelerRows", value); EditorApplication.RepaintHierarchyWindow(); }
        }

        public readonly struct Preset
        {
            public readonly string Name;
            public readonly Color Color;
            public Preset(string name, string hex) { Name = name; ColorUtility.TryParseHtmlString(hex, out Color); }
        }

        /// <summary>Pastels that read well on dark and light Hierarchy backgrounds.</summary>
        public static readonly Preset[] Presets =
        {
            new Preset("Red", "#FF857A"), new Preset("Pink", "#F383BB"), new Preset("Purple", "#C494FA"),
            new Preset("Orange", "#F59145"), new Preset("Gold", "#E1A01D"), new Preset("Yellow", "#EDCC48"),
            new Preset("Green", "#6BC670"), new Preset("Teal", "#00C8B9"), new Preset("Blue", "#64B4FF"),
            new Preset("Grey", "#86A2BD"),
        };

        static HierarchyColors()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess())
                return;
            EditorApplication.hierarchyWindowItemOnGUI += FallbackBar;
            SceneHierarchyHooks.addItemsToGameObjectContextMenu += AddMenu;
            HapyrLinks.FirstRunHint("Hierarchy Colours", "Right-click a GameObject > Hierarchy Colour to colour its name. Settings: " + MenuRoot + ".");
        }

        // ---- which colour a row gets ------------------------------------------------------------------------------

        /// <summary>The name colour for a GameObject: its HierarchyColor, else its Color Labeler label. False when none.</summary>
        public static bool TryGetColor(GameObject go, out Color color, out bool bold)
        {
            color = default;
            bold = false;
            if (go == null || !Enabled)
                return false;
            if (go.TryGetComponent(out HierarchyColor hc))
            {
                color = hc.color;
                bold = hc.bold;
                color.a = 1f;
                return true;
            }
            return UseColorLabeler && ColorLabeler.TryGet(go, out color, out bold);
        }

        // Without the Harmony patch: a small colour bar at the right end of the row.
        private static void FallbackBar(int instanceId, Rect rect)
        {
            if (NamesPatched || Event.current.type != EventType.Repaint)
                return;
            if (TryGetColor(EditorUtility.InstanceIDToObject(instanceId) as GameObject, out Color c, out bool bold))
                EditorGUI.DrawRect(new Rect(rect.xMax - (bold ? 6f : 4f), rect.y + 2f, bold ? 5f : 3f, rect.height - 4f), c);
        }

        // ---- setting colours --------------------------------------------------------------------------------------

        /// <summary>The objects a Hierarchy right-click acts on: the selection when the clicked object is part of it.</summary>
        public static GameObject[] Targets(GameObject clicked)
        {
            GameObject[] sel = Selection.gameObjects;
            return clicked == null ? sel : sel.Contains(clicked) ? sel : new[] { clicked };
        }

        public static void SetColor(IEnumerable<GameObject> targets, Color color) => Edit(targets, "Set Hierarchy Colour", hc => hc.color = color);

        public static void SetBold(IEnumerable<GameObject> targets, bool bold) => Edit(targets, "Set Hierarchy Colour Bold", hc => hc.bold = bold);

        private static void Edit(IEnumerable<GameObject> targets, string undo, Action<HierarchyColor> change)
        {
            int group = Undo.GetCurrentGroup();
            foreach (GameObject go in targets.Where(g => g != null))
            {
                if (!go.TryGetComponent(out HierarchyColor hc))
                {
                    hc = Undo.AddComponent<HierarchyColor>(go);
                    // A new colour on an object Color Labeler already labels starts from that label.
                    if (ColorLabeler.TryGet(go, out Color c, out bool b))
                    {
                        hc.color = c;
                        hc.bold = b;
                    }
                }
                Undo.RecordObject(hc, undo);
                change(hc);
                EditorUtility.SetDirty(hc);
                PrefabUtility.RecordPrefabInstancePropertyModifications(hc);
            }
            Undo.SetCurrentGroupName(undo);
            Undo.CollapseUndoOperations(group);
            EditorApplication.RepaintHierarchyWindow();
        }

        public static void Clear(IEnumerable<GameObject> targets)
        {
            int group = Undo.GetCurrentGroup();
            foreach (GameObject go in targets.Where(g => g != null))
                if (go.TryGetComponent(out HierarchyColor hc))
                    Undo.DestroyObjectImmediate(hc);
            Undo.SetCurrentGroupName("Clear Hierarchy Colour");
            Undo.CollapseUndoOperations(group);
            EditorApplication.RepaintHierarchyWindow();
        }

        private static void AddMenu(GenericMenu menu, GameObject clicked)
        {
            if (clicked == null)
                return;
            GameObject[] targets = Targets(clicked);
            Vector2 at = Event.current != null ? GUIUtility.GUIToScreenPoint(Event.current.mousePosition) : Vector2.zero;
            clicked.TryGetComponent(out HierarchyColor own);
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Hierarchy Colour/Pick..."), false, () => HierarchyColorPicker.Open(targets, at));
            menu.AddSeparator("Hierarchy Colour/");
            foreach (Preset p in Presets)
            {
                Preset preset = p;
                menu.AddItem(new GUIContent("Hierarchy Colour/" + p.Name), own != null && Same(own.color, p.Color), () => SetColor(targets, preset.Color));
            }
            menu.AddSeparator("Hierarchy Colour/");
            bool bold = own != null && own.bold;
            menu.AddItem(new GUIContent("Hierarchy Colour/Bold"), bold, () => SetBold(targets, !bold));
            if (targets.Any(t => t != null && t.TryGetComponent(out HierarchyColor _)))
                menu.AddItem(new GUIContent("Hierarchy Colour/Clear"), false, () => Clear(targets));
            else
                menu.AddDisabledItem(new GUIContent("Hierarchy Colour/Clear"));
        }

        public static bool Same(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.004f && Mathf.Abs(a.g - b.g) < 0.004f && Mathf.Abs(a.b - b.b) < 0.004f;

        // ---- menu -------------------------------------------------------------------------------------------------

        [MenuItem(MenuRoot + "/Settings...", false, 1)]
        private static void OpenSettings() => SettingsService.OpenUserPreferences(SettingsPath);

        [MenuItem(MenuRoot + "/Colour Names", false, 20)]
        private static void Toggle() => Enabled = !Enabled;

        [MenuItem(MenuRoot + "/Colour Names", true)]
        private static bool ToggleCheck()
        {
            Menu.SetChecked(MenuRoot + "/Colour Names", Enabled);
            return true;
        }
    }

    /// <summary>
    /// Reads labels from Color Labeler (ColorLabelComponent + ObjectColorLabeler.colorPresets) by reflection, so neither
    /// package needs the other.
    /// </summary>
    public static class ColorLabeler
    {
        private static bool resolved;
        private static Type component;
        private static FieldInfo labelIndex, panelEnabled, panelColor;
        private static PropertyInfo presets;
        private static MethodInfo toColor;
        private static Color[] presetColors = new Color[0];
        private static double presetsRead = -10;

        public static bool Installed { get { Resolve(); return component != null; } }

        /// <summary>The ObjectColorLabeler type (for the Harmony patch), or null.</summary>
        public static Type Labeler { get; private set; }

        private static void Resolve()
        {
            if (resolved)
                return;
            resolved = true;
            component = TypeCache.GetTypesDerivedFrom<MonoBehaviour>().FirstOrDefault(t => t.Name == "ColorLabelComponent");
            if (component == null)
                return;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            labelIndex = component.GetField("labelIndex", F);
            panelEnabled = component.GetField("panelEnabled", F);
            panelColor = component.GetField("panelColor", F);
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("ObjectColorLabeler", false);
                if (t == null)
                    continue;
                Labeler = t;
                presets = t.GetProperty("colorPresets", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                break;
            }
        }

        public static bool TryGet(GameObject go, out Color color, out bool bold)
        {
            color = default;
            bold = false;
            Resolve();
            if (component == null || go == null)
                return false;
            Component c = go.GetComponent(component);
            if (c == null)
                return false;
            try
            {
                if (panelEnabled != null && (bool)panelEnabled.GetValue(c) && panelColor != null)
                {
                    color = (Color)panelColor.GetValue(c);
                    bold = true;
                }
                else
                {
                    int i = labelIndex == null ? -1 : (int)labelIndex.GetValue(c);
                    Color[] p = PresetColors();
                    if (i < 0 || i >= p.Length || p[i].a <= 0f)
                        return false;
                    color = p[i];
                }
            }
            catch (Exception)
            {
                return false;
            }
            color.a = 1f;
            return true;
        }

        // Read again at most once a second (the presets only change in Color Labeler's own window).
        private static Color[] PresetColors()
        {
            if (EditorApplication.timeSinceStartup - presetsRead < 1.0 || presets == null)
                return presetColors;
            presetsRead = EditorApplication.timeSinceStartup;
            try
            {
                var list = new List<Color>();
                if (presets.GetValue(null) is IList items)
                {
                    foreach (object item in items)
                    {
                        if (item == null) { list.Add(Color.clear); continue; }
                        if (toColor == null)
                            toColor = item.GetType().GetMethod("ToColor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                        list.Add(toColor != null ? (Color)toColor.Invoke(item, null) : Color.clear);
                    }
                }
                presetColors = list.ToArray();
            }
            catch (Exception)
            {
                // keep the last good list
            }
            return presetColors;
        }
    }
}
