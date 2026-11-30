using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Hapyr.FontLoader
{
    /// <summary>Project Settings > Hapyr > Font Loader (also Tools > Hapyr > Font Loader > Settings).</summary>
    internal sealed class FontLoaderSettingsProvider : SettingsProvider
    {
        public const string SettingsPath = "Project/Hapyr/Font Loader";

        private FontLoaderSettingsProvider() : base(SettingsPath, SettingsScope.Project)
        {
            keywords = new HashSet<string> { "font", "text", "typeface", "editor font", "hapyr" };
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new FontLoaderSettingsProvider();

        public static void Open() => SettingsService.OpenProjectSettings(SettingsPath);

        public override void OnGUI(string searchContext)
        {
            FontLoaderSettings s = FontLoaderSettings.Instance;
            EditorGUIUtility.labelWidth = 200f;
            bool changed = false;

            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 6, 6) }))
            {
                EditorGUILayout.LabelField("Uses your own fonts for the Unity editor's text. No fonts are included: install one below (from a .zip download, a font file or a font installed in Windows). Settings are yours only (" + FontLoaderSettings.FilePath + ").", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(4);

                using (new EditorGUILayout.HorizontalScope())
                {
                    bool on = EditorGUILayout.ToggleLeft("Use these fonts in the editor", s.enabled, EditorStyles.boldLabel);
                    if (on != s.enabled)
                    {
                        if (on && s.Body == null)
                            EditorUtility.DisplayDialog("Font Loader", "Pick a body font first.", "OK");
                        else
                            FontLoader.SetEnabled(on);
                    }
                }

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Fonts", EditorStyles.boldLabel);
                Font body = (Font)EditorGUILayout.ObjectField(new GUIContent("Body text", "All normal editor text."), s.Body, typeof(Font), false);
                if (body != s.Body) { s.bodyFont = FontLoaderSettings.Guid(body); changed = true; }
                Font heading = (Font)EditorGUILayout.ObjectField(new GUIContent("Headings (optional)", "Titles and big text. Empty: the body font."),
                    string.IsNullOrEmpty(s.headingFont) ? null : s.Heading, typeof(Font), false);
                string hg = FontLoaderSettings.Guid(heading);
                if (hg != (s.headingFont ?? "")) { s.headingFont = hg; changed = true; }
                int from = EditorGUILayout.IntSlider(new GUIContent("Headings from size", "IMGUI text this size and bigger uses the heading font."), s.headingFromSize, 12, 32);
                if (from != s.headingFromSize) { s.headingFromSize = from; changed = true; }

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Size", EditorStyles.boldLabel);
                bool auto = EditorGUILayout.ToggleLeft(new GUIContent("Match Unity's letter height automatically",
                    "Measures the capital letters of your font and of Unity's Inter and scales text so both look the same size."), s.autoScale);
                if (auto != s.autoScale) { s.autoScale = auto; changed = true; }
                using (new EditorGUI.DisabledScope(s.autoScale))
                {
                    float m = EditorGUILayout.Slider("Scale", s.manualScale, 0.6f, 1.5f);
                    if (!Mathf.Approximately(m, s.manualScale)) { s.manualScale = m; changed = true; }
                }
                if (s.Body != null)
                    EditorGUILayout.LabelField(" ", "Text scale now: " + FontLoader.Scale(s.Body).ToString("0.00") + "   (12 px text becomes " + Mathf.RoundToInt(12f * FontLoader.Scale(s.Body)) + " px)", EditorStyles.miniLabel);
                int tk = EditorGUILayout.IntSlider(new GUIContent("UI Toolkit text size (0 = auto)", "Base text size in UI Toolkit windows (Package Manager, VRChat SDK)."), s.toolkitSize, 0, 18);
                if (tk != s.toolkitSize) { s.toolkitSize = tk; changed = true; }
                bool reg = EditorGUILayout.ToggleLeft(new GUIContent("Regular instead of bold",
                    "Most custom fonts have no bold face and Unity fakes one by smearing the letters. Turn off if your font has a real bold."), s.regularInsteadOfBold);
                if (reg != s.regularInsteadOfBold) { s.regularInsteadOfBold = reg; changed = true; }

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Install a font", EditorStyles.boldLabel);
                string folder = EditorGUILayout.DelayedTextField(new GUIContent("Install into", "A folder inside Assets."), s.installFolder);
                if (folder != s.installFolder && folder.StartsWith("Assets")) { s.installFolder = folder.TrimEnd('/'); changed = true; }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("From .zip..."))
                        FontLoaderMenu.InstallZip();
                    if (GUILayout.Button("From font file..."))
                        FontLoaderMenu.InstallFile();
                    if (Application.platform == RuntimePlatform.WindowsEditor && GUILayout.Button("A Windows font..."))
                        FontLoaderMenu.InstallWindowsFont();
                }
                if (s.Body != null && GUILayout.Button(new GUIContent("Set import settings of the chosen fonts",
                        "Smooth hinted rendering, the family name, and an import size that matches Unity's 12 px text.")))
                {
                    FontInstaller.ConfigureImporter(s.Body);
                    if (!string.IsNullOrEmpty(s.headingFont) && s.Heading != s.Body)
                        FontInstaller.ConfigureImporter(s.Heading);
                    changed = true;
                }

                EditorGUILayout.Space(8);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!s.enabled))
                        if (GUILayout.Button("Apply again"))
                            FontLoader.Reapply();
                    if (GUILayout.Button("Unity's fonts (switch off)"))
                        FontLoader.SetEnabled(false);
                }
                HapyrLinks.Footer("Font Loader");
            }

            if (changed)
            {
                s.Save();
                if (s.enabled)
                    FontLoader.ScheduleReapply();
            }
        }
    }

    internal static class FontLoaderMenu
    {
        private const string Enabled = FontLoader.MenuRoot + "/Use Custom Fonts";

        [MenuItem(FontLoader.MenuRoot + "/Settings...", false, 1)]
        private static void OpenSettings() => FontLoaderSettingsProvider.Open();

        [MenuItem(Enabled, false, 20)]
        private static void Toggle()
        {
            FontLoaderSettings s = FontLoaderSettings.Instance;
            if (!s.enabled && s.Body == null)
            {
                FontLoaderSettingsProvider.Open();
                return;
            }
            FontLoader.SetEnabled(!s.enabled);
        }

        [MenuItem(Enabled, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(Enabled, FontLoaderSettings.Instance.enabled);
            return true;
        }

        [MenuItem(FontLoader.MenuRoot + "/Install Font from .zip...", false, 40)]
        public static void InstallZip()
        {
            string zip = EditorUtility.OpenFilePanel("Install fonts from a .zip", "", "zip");
            if (string.IsNullOrEmpty(zip))
                return;
            List<Font> fonts = FontInstaller.FromZip(zip);
            Offer(fonts.FirstOrDefault(f => f.name.IndexOf("Regular", System.StringComparison.OrdinalIgnoreCase) >= 0) ?? fonts.FirstOrDefault(), fonts.Count);
        }

        [MenuItem(FontLoader.MenuRoot + "/Install Font File...", false, 41)]
        public static void InstallFile()
        {
            string file = EditorUtility.OpenFilePanel("Install a font file", "", "ttf,otf");
            if (!string.IsNullOrEmpty(file))
                Offer(FontInstaller.FromFile(file), 1);
        }

        [MenuItem(FontLoader.MenuRoot + "/Install a Windows Font...", false, 42)]
        public static void InstallWindowsFont() => SystemFontPicker.Show(f => Offer(f, 1));

        [MenuItem(FontLoader.MenuRoot + "/Install a Windows Font...", true)]
        private static bool InstallWindowsFontValidate() => Application.platform == RuntimePlatform.WindowsEditor;

        // After installing: offer to use the font for editor text.
        internal static void Offer(Font font, int count)
        {
            if (font == null)
                return;
            EditorGUIUtility.PingObject(font);
            int choice = EditorUtility.DisplayDialogComplex("Font Loader",
                (count > 1 ? count + " fonts installed. " : "Installed " + font.name + ". ") + "Use " + font.name + " for the editor's text?",
                "Body text", "Not now", "Headings");
            FontLoaderSettings s = FontLoaderSettings.Instance;
            if (choice == 0) s.bodyFont = FontLoaderSettings.Guid(font);
            else if (choice == 2) s.headingFont = FontLoaderSettings.Guid(font);
            else return;
            s.Save();
            if (s.enabled) FontLoader.Reapply();
            else if (s.Body != null) FontLoader.SetEnabled(true);
        }
    }
}
