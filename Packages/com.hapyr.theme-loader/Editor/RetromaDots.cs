using System;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// The faint dot pattern drawn over the big window and panel backgrounds, like the Obsidian canvas. Drawing it over
    /// Unity's own panels needs a Harmony patch on GUIStyle.Draw, which lives in the optional Hapyr.ThemeLoader.Dots assembly
    /// (compiled only when the VRChat SDK's Harmony is in the project); it registers itself in <see cref="Patcher"/>.
    /// Without it, dots still appear in windows that use RetromaGui.
    /// </summary>
    public static class RetromaDots
    {
        public const float Tile = 20f;

        /// <summary>Set by the Harmony assembly: (apply, remove, isActive).</summary>
        public static (Action apply, Action remove, Func<bool> active)? Patcher;

        private static Texture2D dotTexture;
        private static Color dotColor;
        private static float dotStrength;

        public static bool PatchAvailable => Patcher != null;
        public static bool PatchActive => Patcher?.active() ?? false;

        public static void SetEnabled(bool on)
        {
            ThemeSettings.Dots = on;
            if (ThemeSettings.Enabled)
            {
                if (on) ApplyPatch();
                else RemovePatch();
            }
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public static void ApplyPatch()
        {
            if (ThemeSettings.Dots)
                Patcher?.apply();
        }

        public static void RemovePatch() => Patcher?.remove();

        /// <summary>Draws the dot tile over a rect (also used by RetromaGui windows).</summary>
        public static void DrawDots(Rect rect)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || !ThemeSettings.Dots)
                return;
            GUI.DrawTextureWithTexCoords(rect, Texture(), new Rect(0f, 0f, rect.width / Tile, rect.height / Tile), true);
        }

        public static Texture2D Texture()
        {
            Color color = RetromaPalette.AccentSoft;
            float strength = ThemeSettings.DotStrength;
            if (dotTexture != null && color == dotColor && Mathf.Approximately(strength, dotStrength))
                return dotTexture;
            if (dotTexture != null)
                UnityEngine.Object.DestroyImmediate(dotTexture);
            dotColor = color;
            dotStrength = strength;
            const int size = 20;
            dotTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            Color edge = color.WithAlpha(Mathf.Clamp01(0.12f * strength)), core = color.WithAlpha(Mathf.Clamp01(0.42f * strength));
            for (int d = 8; d <= 11; d++)   // a one-pixel soft edge around the 2x2 dot
            {
                pixels[8 * size + d] = edge;
                pixels[11 * size + d] = edge;
                pixels[d * size + 8] = edge;
                pixels[d * size + 11] = edge;
            }
            for (int y = 9; y <= 10; y++)
                for (int x = 9; x <= 10; x++)
                    pixels[y * size + x] = core;
            dotTexture.SetPixels32(pixels);
            dotTexture.Apply(false, false);
            return dotTexture;
        }
    }
}
