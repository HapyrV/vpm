using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>Preferences > Hapyr > Theme Loader (also Tools > Hapyr > Theme Loader > Settings).</summary>
    internal sealed class ThemeLoaderSettingsProvider : SettingsProvider
    {
        public const string SettingsPath = "Preferences/Hapyr/Theme Loader";

        private ThemeLoaderSettingsProvider() : base(SettingsPath, SettingsScope.User)
        {
            keywords = new HashSet<string> { "theme", "retroma", "accent", "colour", "color", "dark", "dots", "hapyr" };
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new ThemeLoaderSettingsProvider();

        public static void Open() => SettingsService.OpenUserPreferences(SettingsPath);

        public override void OnGUI(string searchContext)
        {
            EditorGUIUtility.labelWidth = 200f;
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 6, 6) }))
            {
                EditorGUILayout.LabelField("Retroma: a neon-dark editor theme derived from one accent colour (after the MIT-licensed Obsidian theme Retroma by emarpiee). No Unity file is edited; switching it off puts everything back.", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(4);

                if (!EditorGUIUtility.isProSkin)
                    EditorGUILayout.HelpBox("The theme recolours Unity's Dark skin. Switch to it in Preferences > General > Editor Theme.", MessageType.Warning);

                bool on = EditorGUILayout.ToggleLeft("Theme the whole editor (this project)", RetromaEditorTheme.Enabled, EditorStyles.boldLabel);
                if (on != RetromaEditorTheme.Enabled)
                    RetromaEditorTheme.Enabled = on;
                EditorGUILayout.LabelField("   Switching it on or off reloads scripts once, so every window picks up the change.", EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Colour", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                Color picked = EditorGUILayout.ColorField(new GUIContent("Accent", "Backgrounds, text and borders are all derived from this one colour."),
                    RetromaPalette.Accent, true, false, false);
                if (EditorGUI.EndChangeCheck())
                    RetromaPalette.SetAccent(picked);

                EditorGUILayout.LabelField("Presets");
                ThemeSettings.Preset[] presets = ThemeSettings.Presets;
                const int perRow = 6;
                for (int row = 0; row * perRow < presets.Length; row++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        for (int i = row * perRow; i < (row + 1) * perRow; i++)
                        {
                            Rect r = GUILayoutUtility.GetRect(30, 22, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                            if (i >= presets.Length)
                                continue;   // keeps the last row's swatches the same width as the others
                            Color c = RetromaPalette.ParseHex(presets[i].Accent);
                            if (GUI.Button(r, new GUIContent("", presets[i].Name + "  " + presets[i].Accent)))
                                RetromaPalette.SetAccent(c);
                            EditorGUI.DrawRect(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), c);
                        }
                    }
                }
                DrawSwatches();

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Look", EditorStyles.boldLabel);
                bool dots = EditorGUILayout.ToggleLeft("Dotted backgrounds", ThemeSettings.Dots);
                if (dots != ThemeSettings.Dots)
                    RetromaDots.SetEnabled(dots);
                if (!RetromaDots.PatchAvailable)
                    EditorGUILayout.LabelField("   Dots over Unity's own panels need the Harmony library from the VRChat SDK; without it they only show in Retroma windows.", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(!ThemeSettings.Dots))
                {
                    EditorGUI.BeginChangeCheck();
                    float strength = EditorGUILayout.Slider("Dot strength", ThemeSettings.DotStrength, 0.1f, 2f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        ThemeSettings.DotStrength = strength;
                        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                    }
                }
                if (Application.platform == RuntimePlatform.WindowsEditor)
                {
                    EditorGUILayout.Space(8);
                    EditorGUILayout.LabelField("Window frame (Windows)", EditorStyles.boldLabel);
                    bool frame = false;
                    frame |= Part("Dark title bar", () => ThemeSettings.DarkTitleBar, v => ThemeSettings.DarkTitleBar = v);
                    using (new EditorGUI.DisabledScope(!RetromaWindow.TitleBarColoursSupported))
                        frame |= Part("Title bar in the theme colours (Windows 11)", () => ThemeSettings.TitleBarColours, v => ThemeSettings.TitleBarColours = v);
                    if (!RetromaWindow.TitleBarColoursSupported)
                        EditorGUILayout.LabelField("   Needs Windows 11. On Windows 10 the title bar takes the Windows accent colour (Settings > Personalisation > Colours > \"Title bars and window borders\"); pick the theme accent " + ThemeSettings.Hex(RetromaPalette.Accent) + " there to match.", EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("   The menu bar (File, Edit, ...) and native menus are drawn by your Windows theme and keep its colours.", EditorStyles.wordWrappedMiniLabel);
                    if (frame && RetromaEditorTheme.Enabled)
                        RetromaWindow.Reapply();
                }

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("What gets themed", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Switch a part off if it clashes with another tool.", EditorStyles.miniLabel);
                bool parts = false;
                parts |= Part("Panel, field and text colours (IMGUI style catalog)", () => ThemeSettings.PartCatalog, v => ThemeSettings.PartCatalog = v);
                parts |= Part("Buttons, tabs and toolbars (skin textures)", () => ThemeSettings.PartSkin, v => ThemeSettings.PartSkin = v);
                parts |= Part("UI Toolkit windows (Package Manager, VRChat SDK, toolbars)", () => ThemeSettings.PartToolkit, v => ThemeSettings.PartToolkit = v);
                if (parts && RetromaEditorTheme.Enabled)
                    EditorApplication.delayCall += RetromaEditorTheme.Reapply;
                bool log = EditorGUILayout.ToggleLeft("Log theme changes to the Console", ThemeSettings.Log);
                if (log != ThemeSettings.Log)
                    ThemeSettings.Log = log;

                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Theme files", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Load theme file..."))
                        ThemeLoaderMenu.LoadTheme();
                    if (GUILayout.Button("Save theme file..."))
                        ThemeLoaderMenu.SaveTheme();
                    if (GUILayout.Button("Reset to Retroma defaults"))
                    {
                        ThemeSettings.Apply(new ThemeSettings.ThemeFile());
                        ThemeSettings.PartCatalog = ThemeSettings.PartSkin = ThemeSettings.PartToolkit = true;
                        if (RetromaEditorTheme.Enabled)
                            EditorApplication.delayCall += RetromaEditorTheme.Reapply;
                    }
                }
                HapyrLinks.Footer("Theme Loader");
            }
        }

        private static bool Part(string label, System.Func<bool> get, System.Action<bool> set)
        {
            bool v = get();
            bool n = EditorGUILayout.ToggleLeft(label, v);
            if (n == v)
                return false;
            set(n);
            return true;
        }

        private static void DrawSwatches()
        {
            (string, Color)[] swatches =
            {
                ("Deep", RetromaPalette.Deep), ("Chrome", RetromaPalette.Chrome), ("Panel", RetromaPalette.Panel), ("Raised", RetromaPalette.Raised),
                ("Accent", RetromaPalette.Accent), ("Soft", RetromaPalette.AccentSoft), ("Text", RetromaPalette.Text), ("Muted", RetromaPalette.TextMuted),
            };
            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach ((string name, Color c) in swatches)
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(30), GUILayout.ExpandWidth(true)))
                    {
                        Rect r = GUILayoutUtility.GetRect(30, 18, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                        EditorGUI.DrawRect(r, c);
                        // GUILayout.Label, not EditorGUILayout.LabelField: the latter asks for label width + field width each
                        GUILayout.Label(name, EditorStyles.centeredGreyMiniLabel, GUILayout.MinWidth(30), GUILayout.ExpandWidth(true));
                    }
                }
            }
        }
    }

    internal static class ThemeLoaderMenu
    {
        [MenuItem(RetromaEditorTheme.MenuRoot + "/Settings...", false, 1)]
        private static void OpenSettings() => ThemeLoaderSettingsProvider.Open();

        [MenuItem(RetromaEditorTheme.MenuRoot + "/Load Theme File...", false, 40)]
        public static void LoadTheme()
        {
            string file = EditorUtility.OpenFilePanel("Load theme", "", "json");
            if (string.IsNullOrEmpty(file))
                return;
            string error = ThemeSettings.Load(file);
            if (error != null)
                EditorUtility.DisplayDialog("Theme Loader", "Could not load the theme: " + error + ".", "OK");
        }

        [MenuItem(RetromaEditorTheme.MenuRoot + "/Save Theme File...", false, 41)]
        public static void SaveTheme()
        {
            string file = EditorUtility.SaveFilePanel("Save theme", "", "My theme.hapyrtheme.json", "json");
            if (!string.IsNullOrEmpty(file))
                ThemeSettings.Save(file, ThemeSettings.Current());
        }
    }
}
