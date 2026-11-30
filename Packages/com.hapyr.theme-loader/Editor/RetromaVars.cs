using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hapyr.Retroma
{
    /// <summary>
    /// USS cannot compute OKLCH, so the accent-derived colours are written as plain USS variables (--rtm-deep, --rtm-text...).
    /// The sheet is built in memory with Unity's own USS importer, so the package never writes a file (it also works when the
    /// package folder is read-only). Rebuilt, debounced, when the accent changes.
    /// </summary>
    public static class RetromaVars
    {
        private const double DebounceSeconds = 0.4;
        private static StyleSheet sheet;
        private static string built;
        private static double due;
        private static bool pending;

        private static readonly Type ImporterType = typeof(Editor).Assembly.GetType("UnityEditor.UIElements.StyleSheets.StyleSheetImporterImpl");
        private static readonly MethodInfo ImportMethod = ImporterType?.GetMethod("Import", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { typeof(StyleSheet), typeof(string) }, null);

        /// <summary>The variables sheet for the current palette, or null if this Unity version cannot build one in memory.</summary>
        public static StyleSheet Sheet
        {
            get
            {
                string text = Build();
                if (sheet != null && text == built)
                    return sheet;
                StyleSheet fresh = FromText(text, "RetromaVars");
                if (fresh == null)
                    return sheet;
                if (sheet != null)
                    UnityEngine.Object.DestroyImmediate(sheet);
                sheet = fresh;
                built = text;
                return sheet;
            }
        }

        /// <summary>Builds a StyleSheet from USS text with Unity's importer. Null if the importer is not available.</summary>
        public static StyleSheet FromText(string uss, string name)
        {
            if (ImporterType == null || ImportMethod == null)
                return null;
            try
            {
                var s = ScriptableObject.CreateInstance<StyleSheet>();
                s.name = name;
                s.hideFlags = HideFlags.HideAndDontSave;
                object importer = Activator.CreateInstance(ImporterType, true);
                ImportMethod.Invoke(importer, new object[] { s, uss });
                return s;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Theme Loader] could not build a style sheet in memory: " + (e.InnerException ?? e).Message);
                return null;
            }
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            RetromaPalette.Changed += Schedule;
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                if (sheet != null)
                    UnityEngine.Object.DestroyImmediate(sheet);
                sheet = null;
            };
        }

        private static void Schedule()
        {
            due = EditorApplication.timeSinceStartup + DebounceSeconds;
            if (pending)
                return;
            pending = true;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < due)
                return;
            EditorApplication.update -= Tick;
            pending = false;
            RetromaEditorTheme.Refresh();   // re-adds the sheets, which picks up the new variables
        }

        private static string Build()
        {
            var sb = new StringBuilder();
            sb.Append(".rtm-root, .rtm-editor {\n");
            Line(sb, "deep", RetromaPalette.Deep);
            Line(sb, "chrome", RetromaPalette.Chrome);
            Line(sb, "panel", RetromaPalette.Panel);
            Line(sb, "raised", RetromaPalette.Raised);
            Line(sb, "accent", RetromaPalette.Accent);
            Line(sb, "accent-soft", RetromaPalette.AccentSoft);
            sb.Append("    --rtm-accent-10: ").Append(Rgba(RetromaPalette.Accent, 0.10f)).Append(";\n");
            sb.Append("    --rtm-accent-45: ").Append(Rgba(RetromaPalette.Accent, 0.45f)).Append(";\n");
            Line(sb, "blue", RetromaPalette.Blue);
            Line(sb, "cyan", RetromaPalette.Cyan);
            Line(sb, "yellow", RetromaPalette.Yellow);
            Line(sb, "red", RetromaPalette.Red);
            Line(sb, "text", RetromaPalette.Text);
            Line(sb, "text-soft", RetromaPalette.TextSoft);
            Line(sb, "text-muted", RetromaPalette.TextMuted);
            sb.Append("}\n");
            return sb.ToString();
        }

        private static void Line(StringBuilder sb, string name, Color c) =>
            sb.Append("    --rtm-").Append(name).Append(": ").Append(ThemeSettings.Hex(c)).Append(";\n");

        private static string Rgba(Color c, float alpha) =>
            string.Format(CultureInfo.InvariantCulture, "rgba({0}, {1}, {2}, {3})",
                Mathf.RoundToInt(c.r * 255f), Mathf.RoundToInt(c.g * 255f), Mathf.RoundToInt(c.b * 255f), alpha);
    }

    /// <summary>Fonts for RetromaGui: the Hapyr Font Loader's fonts when that package is installed and on, else Unity's.</summary>
    internal static class FontBridge
    {
        private static readonly Type Loader = Type.GetType("Hapyr.FontLoader.FontLoader, Hapyr.FontLoader.Editor");

        private static Font Get(string property) => Loader?.GetProperty(property, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as Font;

        public static Font Body => Get("BodyFont") ?? UnityLabelFont();

        private static Font UnityLabelFont()
        {
            try { return EditorStyles.label.font; }
            catch (Exception) { return null; }   // EditorStyles are not ready before the first repaint
        }
        public static Font Heading => Get("HeadingFont") ?? Body;
    }
}
