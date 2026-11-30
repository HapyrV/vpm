using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Theme Loader settings. They are per user (EditorPrefs): the accent and look follow you into every project, while
    /// "Theme the whole editor" and the dots are remembered per project. Keys are the ones the original Retroma kit used,
    /// so an existing setup keeps its settings.
    /// </summary>
    public static class ThemeSettings
    {
        private static string ProjectKey(string key) => key + ":" + Application.dataPath;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(ProjectKey("Hapyr.Retroma.WholeEditor"), false);
            internal set => EditorPrefs.SetBool(ProjectKey("Hapyr.Retroma.WholeEditor"), value);
        }

        public static bool Dots
        {
            get => EditorPrefs.GetBool(ProjectKey("Hapyr.Retroma.Dots"), true);
            set => EditorPrefs.SetBool(ProjectKey("Hapyr.Retroma.Dots"), value);
        }

        /// <summary>Strength of the dot pattern, 0..1 (the centre pixel's alpha is 0.42 at 1).</summary>
        public static float DotStrength
        {
            get => EditorPrefs.GetFloat("Hapyr.Retroma.DotStrength", 1f);
            set => EditorPrefs.SetFloat("Hapyr.Retroma.DotStrength", Mathf.Clamp(value, 0.1f, 2f));
        }

        public static bool DarkTitleBar
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.DarkTitleBar", true);
            set => EditorPrefs.SetBool("Hapyr.Retroma.DarkTitleBar", value);
        }

        /// <summary>Windows 11: title bar in the bar colour, its text in the text colour, the window border in the accent.</summary>
        public static bool TitleBarColours
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.TitleBarColours", true);
            set => EditorPrefs.SetBool("Hapyr.Retroma.TitleBarColours", value);
        }

        /// <summary>Recolour Unity's IMGUI style catalog (window, panel, field and text colours).</summary>
        public static bool PartCatalog
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.Part.Catalog", true);
            set => EditorPrefs.SetBool("Hapyr.Retroma.Part.Catalog", value);
        }

        /// <summary>Recolour the textured parts of Unity's dark skin (buttons, tabs, toolbars).</summary>
        public static bool PartSkin
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.Part.Skin", true);
            set => EditorPrefs.SetBool("Hapyr.Retroma.Part.Skin", value);
        }

        /// <summary>Recolour Unity's UI Toolkit dark style sheets and style UI Toolkit windows.</summary>
        public static bool PartToolkit
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.Part.Toolkit", true);
            set => EditorPrefs.SetBool("Hapyr.Retroma.Part.Toolkit", value);
        }

        public static bool Log
        {
            get => EditorPrefs.GetBool("Hapyr.Retroma.Log", false);
            set => EditorPrefs.SetBool("Hapyr.Retroma.Log", value);
        }

        // ------------------------------------------------------------------ presets and theme files

        public readonly struct Preset
        {
            public readonly string Name, Accent;
            public Preset(string name, string accent) { Name = name; Accent = accent; }
        }

        /// <summary>Retroma's default (Obsidian's purple), the Retroma Matcha blue, and Retroma's --hue-* colours.</summary>
        public static readonly Preset[] Presets =
        {
            new Preset("Retroma (Obsidian purple)", "#8a5cf5"), new Preset("Retroma Matcha (blue)", "#2196f3"),
            new Preset("Red", "#d32f2f"), new Preset("Orange", "#ff9800"), new Preset("Yellow", "#ffeb3b"), new Preset("Green", "#4caf50"),
            new Preset("Indigo", "#3f51b5"), new Preset("Violet", "#9c27b0"), new Preset("Vermillion", "#ff5722"), new Preset("Amber", "#ffb300"),
            new Preset("Lime", "#8bc34a"), new Preset("Teal", "#009688"), new Preset("Purple", "#673ab7"), new Preset("Magenta", "#e91e63"),
            new Preset("Rose", "#f48fb1"), new Preset("Cyan", "#00bcd4"), new Preset("Gray", "#79777e"),
        };

        /// <summary>A theme file (*.hapyrtheme.json): what "Load theme..." reads and "Save theme..." writes.</summary>
        [Serializable]
        public class ThemeFile
        {
            public string name = "My theme";
            public string accent = RetromaPalette.DefaultAccentHex;
            public bool dots = true;
            public float dotStrength = 1f;
            public bool darkTitleBar = true;
            public bool titleBarColours = true;
        }

        public static ThemeFile Current() => new ThemeFile
        {
            name = "Retroma " + Hex(RetromaPalette.Accent),
            accent = Hex(RetromaPalette.Accent),
            dots = Dots,
            dotStrength = DotStrength,
            darkTitleBar = DarkTitleBar,
            titleBarColours = TitleBarColours,
        };

        public static void Save(string path, ThemeFile theme) => File.WriteAllText(path, JsonUtility.ToJson(theme, true));

        /// <summary>Reads a theme file and applies it. Returns null when it worked, otherwise what was wrong.</summary>
        public static string Load(string path)
        {
            ThemeFile t;
            try { t = JsonUtility.FromJson<ThemeFile>(File.ReadAllText(path)); }
            catch (Exception e) { return "not a theme file (" + e.Message + ")"; }
            if (t == null || string.IsNullOrEmpty(t.accent) || !ColorUtility.TryParseHtmlString(t.accent, out _))
                return "the file has no valid \"accent\" colour";
            Apply(t);
            return null;
        }

        public static void Apply(ThemeFile t)
        {
            DotStrength = t.dotStrength <= 0f ? 1f : t.dotStrength;
            bool windowChanged = DarkTitleBar != t.darkTitleBar || TitleBarColours != t.titleBarColours;
            DarkTitleBar = t.darkTitleBar;
            TitleBarColours = t.titleBarColours;
            if (windowChanged && RetromaEditorTheme.Enabled)
                RetromaWindow.Reapply();
            if (Dots != t.dots)
                RetromaDots.SetEnabled(t.dots);
            RetromaPalette.SetAccent(RetromaPalette.ParseHex(t.accent));
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c).ToLowerInvariant();
    }
}
