using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Themes everything Unity paints from its built-in style catalog: window and tab backgrounds, toolbars, the Hierarchy,
    /// Project and Console panels, field and button colours. In Unity 2022.3 those flat surfaces carry no texture; their
    /// colours are values in the catalog's colour table, so the table is recoloured in place (greys onto the Retroma ramp,
    /// Unity's selection blue onto the accent) and the skin is refreshed. No Unity file is touched and no code is patched;
    /// Restore() puts the original table back. After a script reload the catalog is rebuilt by Unity, and Apply() runs again.
    /// Fonts are the Hapyr Font Loader's job.
    /// </summary>
    public static class RetromaCatalog
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static readonly Type ResourcesType = typeof(Editor).Assembly.GetType("UnityEditor.Experimental.EditorResources");

        // Unity's dark greys (sRGB average) -> target lightness (OKLCH). #191919 -> darkest, #383838 -> window, #c8c8c8 -> text.
        private static readonly double[] RampIn = { 0.0, 0.098, 0.22, 0.4, 0.78, 1.0 };
        private static readonly double[] RampOut = { 0.0, 0.13, 0.17, 0.34, 0.75, 0.97 };

        private static IList<Color> live;
        private static Color[] original;
        private static readonly Debounce ApplyLater = new Debounce(0.3, () => Apply());

        /// <summary>Raised after this package made Unity refresh its editor skin (the Font Loader re-applies its sizes then).</summary>
        public static event Action SkinRefreshed;

        public static bool Applied => original != null;

        /// <summary>Recolours after a short pause, so dragging the accent colour does not refresh Unity's skin every frame.</summary>
        public static void ScheduleApply() => ApplyLater.Schedule();

        public static bool Apply()
        {
            try
            {
                if (!EditorGUIUtility.isProSkin || !FindColors(out IList<Color> colors))
                    return false;
                if (original == null || !ReferenceEquals(colors, live))
                {
                    live = colors;
                    original = colors.ToArray();
                }

                int changed = 0;
                for (int i = 0; i < original.Length; i++)
                {
                    Color m = Retheme(original[i]);
                    if (m != original[i])
                        changed++;
                    live[i] = m;
                }

                RefreshSkin();
                InternalEditorUtility.RepaintAllViews();
                if (ThemeSettings.Log)
                    Debug.Log("[Theme Loader] recoloured " + changed + " of " + original.Length + " catalog colours");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Theme Loader] catalog theme failed: " + e.Message);
                return false;
            }
        }

        public static void Restore()
        {
            try
            {
                if (original != null && live != null)
                    for (int i = 0; i < original.Length && i < live.Count; i++)
                        live[i] = original[i];
                original = null;
                live = null;
                RefreshSkin();
                InternalEditorUtility.RepaintAllViews();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Theme Loader] catalog restore failed: " + e.Message);
            }
        }

        /// <summary>
        /// Unity rebuilds the catalog now and then (theme or font change, window layouts); the new table is pristine, so it is
        /// themed again. Returns true when that happened.
        /// </summary>
        public static bool Verify()
        {
            if (live == null || !FindColors(out IList<Color> colors, false) || ReferenceEquals(colors, live))
                return false;
            if (ThemeSettings.Log)
                Debug.Log("[Theme Loader] Unity rebuilt its style catalog; theming it again");
            Apply();   // at once: a rebuilt catalog shows Unity's greys until then
            return true;
        }

        private static bool FindColors(out IList<Color> colors, bool warn = true)
        {
            colors = null;
            object catalog = ResourcesType?.GetProperty("styleCatalog", Any)?.GetValue(null);
            object buffers = catalog?.GetType().GetProperty("buffers", Any)?.GetValue(catalog);
            object table = buffers?.GetType().GetField("colors", Any)?.GetValue(buffers);
            colors = table as IList<Color>;
            if (colors == null && warn)
                Debug.LogWarning("[Theme Loader] style catalog colour table not found (" + (table?.GetType().Name ?? "null") + ")");
            return colors != null;
        }

        private static void RefreshSkin()
        {
            ResourcesType.GetMethod("RefreshSkin", Any)?.Invoke(null, null);
            try { SkinRefreshed?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>Unity's dark-theme colour onto the Retroma palette: the same mapping the catalog table gets.</summary>
        public static Color Retheme(Color c)
        {
            if (paramsVersion != RetromaPalette.Version)
            {
                Oklch.FromSrgb(RetromaPalette.Deep.r, RetromaPalette.Deep.g, RetromaPalette.Deep.b, out _, out sc, out sh);
                Oklch.FromSrgb(RetromaPalette.Text.r, RetromaPalette.Text.g, RetromaPalette.Text.b, out _, out tc, out th);
                Oklch.FromSrgb(RetromaPalette.Accent.r, RetromaPalette.Accent.g, RetromaPalette.Accent.b, out _, out ac, out ah);
                paramsVersion = RetromaPalette.Version;
            }
            return Map(c, sc, sh, tc, th, ac, ah);
        }

        // OKLCH chroma and hue of the surface, text and accent colours, worked out once per palette.
        private static int paramsVersion = -1;
        private static double sc, sh, tc, th, ac, ah;

        private static Color Map(Color c, double sc, double sh, double tc, double th, double ac, double ah)
        {
            if (c.a < 0.01f)
                return c;
            Oklch.FromSrgb(c.r, c.g, c.b, out double l, out double chroma, out double hue);
            double r, g, b;
            if (chroma < 0.025)
            {
                double v = (c.r + c.g + c.b) / 3.0;
                double t = Math.Min(1.0, Math.Max(0.0, (v - 0.30) / 0.20));
                Oklch.ToSrgb(Ramp(v), sc + (tc - sc) * t, t < 0.5 ? sh : th, out r, out g, out b);
            }
            else if (chroma > 0.04 && hue >= 200.0 && hue <= 290.0)
                Oklch.ToSrgb(Math.Max(l, 0.40), Math.Min(chroma, ac), ah, out r, out g, out b);   // selection / focus blue -> accent
            else
                return c;
            return new Color((float)r, (float)g, (float)b, c.a);
        }

        private static double Ramp(double v)
        {
            for (int i = 1; i < RampIn.Length; i++)
                if (v <= RampIn[i])
                    return RampOut[i - 1] + (RampOut[i] - RampOut[i - 1]) * (v - RampIn[i - 1]) / (RampIn[i] - RampIn[i - 1]);
            return RampOut[RampOut.Length - 1];
        }
    }
}
