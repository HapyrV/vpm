using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Themes Unity's own IMGUI panels (Hierarchy, Project, Console, Inspector, toolbars, tabs, fields) by recolouring the
    /// built-in editor skins: every skin texture and text colour is mapped, grey by grey, onto the Retroma palette, and
    /// Unity's blues become the accent. The originals are kept in RetromaSkinStore, so Restore() puts everything back.
    /// </summary>
    public static class RetromaSkin
    {
        // The skins Unity draws the dark editor with: "DarkSkin" and its runtime clone "DarkSkin(Clone)" (EditorSkin.Inspector is the light one).
        private static List<GUISkin> DarkSkins() =>
            Resources.FindObjectsOfTypeAll<GUISkin>().Where(k => k != null && k.name.StartsWith("DarkSkin", StringComparison.Ordinal))
                .OrderBy(k => k.name, StringComparer.Ordinal).ToList();

        private static List<List<GUIStyle>> CollectAll() => CollectAll(DarkSkins());
        private static List<List<GUIStyle>> CollectAll(List<GUISkin> dark) => dark.Select(Collect).ToList();
        private const int MaxTexture = 512;
        private const double DebounceSeconds = 0.6;

        private static RetromaSkinStore store;
        private static double due;
        private static bool pending;

        // Colour mapping, rebuilt from the palette for every Apply.
        private static readonly Color32[] greyLut = new Color32[256];
        private static readonly Dictionary<int, Color32> pixelCache = new Dictionary<int, Color32>();
        private static float accentHue;

        [InitializeOnLoadMethod]
        private static void OnLoad() => EditorApplication.delayCall += DestroyGarbage;

        private static RetromaSkinStore Store()
        {
            if (store != null)
                return store;
            store = Resources.FindObjectsOfTypeAll<RetromaSkinStore>().FirstOrDefault();
            if (store == null)
            {
                store = ScriptableObject.CreateInstance<RetromaSkinStore>();
                store.hideFlags = HideFlags.HideAndDontSave;
            }
            return store;
        }

        /// <summary>Recolours after a short pause, so dragging the accent colour does not redo it every frame.</summary>
        public static void ScheduleApply()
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
            Apply();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public static void Apply()
        {
            RetromaSkinStore s = Store();
            if (s.version != 2)
                RestoreLegacy(s);
            string key = Key();
            // One FindObjectsOfTypeAll for the whole pass: it walks every loaded object (tens of ms in a big scene).
            List<GUISkin> dark = DarkSkins();
            if (s.originals.Count > 0 && s.paletteKey == key && StillPatched(s, dark))
            {
                // Unity puts the checkboxes' 1x images back on a script reload while the rest of the skin stays recoloured.
                if (!CheckboxesThemed(dark))
                    ThemeCheckboxes(CollectAll(dark), s.made);
                return;
            }

            Stopwatch clock = Stopwatch.StartNew();
            List<List<GUIStyle>> skins = CollectAll(dark);
            if (s.originals.Count == 0 || !StylesMatch(s, skins))
                Capture(s, skins);

            BuildMapping();
            var cache = new Dictionary<Texture2D, Texture2D>();
            var made = new List<Texture2D>();
            s.sentinelSkin = -1;
            foreach (RetromaSkinStore.Entry e in s.originals)
            {
                GUIStyleState state = State(skins[e.skin][e.style], e.state);
                if (e.background != null)
                {
                    Texture2D tex = Recolor(e.background, cache, made);
                    state.background = tex;
                    if (s.sentinelSkin < 0 && tex != e.background)
                    {
                        s.sentinelSkin = e.skin;
                        s.sentinelStyle = e.style;
                        s.sentinelState = e.state;
                        s.sentinel = tex;
                    }
                }
                if (e.scaled != null && e.scaled.Length > 0)
                    state.scaledBackgrounds = e.scaled.Select(t => Recolor(t, cache, made)).ToArray();
                state.textColor = Map(e.text);
            }
            ThemeCheckboxes(skins, made);

            s.garbage.AddRange(s.made);
            s.made = made;
            s.paletteKey = key;
            if (ThemeSettings.Log)
                Debug.Log("[Theme Loader] editor skin recoloured (" + made.Count + " textures, " + clock.ElapsedMilliseconds + " ms)");
        }

        /// <summary>Puts Unity's original textures and colours back.</summary>
        public static void Restore() => RestoreInto(Store(), CollectAll());

        // Store layout 1 indexed EditorSkin.Inspector/Scene/Game (the light skin, the dark skin, the game skin).
        private static void RestoreLegacy(RetromaSkinStore s)
        {
            RestoreInto(s, new[] { EditorSkin.Inspector, EditorSkin.Scene, EditorSkin.Game }
                .Select(k => Collect(EditorGUIUtility.GetBuiltinSkin(k))).ToList());
            s.version = 2;
        }

        private static void RestoreInto(RetromaSkinStore s, List<List<GUIStyle>> skins)
        {
            if (s.originals.Count == 0)
                return;
            foreach (RetromaSkinStore.Entry e in s.originals)
            {
                if (e.skin >= skins.Count || e.style >= skins[e.skin].Count)
                    continue;
                GUIStyleState state = State(skins[e.skin][e.style], e.state);
                if (e.background != null || IsOurs(state.background))
                    state.background = e.background;
                if (e.scaled != null && e.scaled.Length > 0)
                    state.scaledBackgrounds = e.scaled;
                state.textColor = e.text;
            }
            // Checkbox states without a stored entry (hover has nothing set) may still hold our images.
            foreach (List<GUIStyle> styles in skins)
            {
                foreach (GUIStyle style in styles)
                {
                    if (style == null)
                        continue;
                    for (int c = 0; c < 8; c++)
                    {
                        GUIStyleState state = State(style, c);
                        if (IsOurs(state.background))
                            state.background = null;
                        if (HasOurs(state.scaledBackgrounds))
                            state.scaledBackgrounds = new Texture2D[0];
                    }
                }
            }
            s.garbage.AddRange(s.made);
            s.made.Clear();
            s.originals.Clear();
            s.paletteKey = null;
            s.sentinelSkin = -1;
        }

        // Replaced textures may still be held by style copies until the scripts reload; they are destroyed afterwards.
        private static void DestroyGarbage()
        {
            RetromaSkinStore s = Store();
            foreach (Texture2D t in s.garbage)
                if (t != null)
                    Object.DestroyImmediate(t);
            s.garbage.Clear();
        }

        private static string Key() => ColorUtility.ToHtmlStringRGB(RetromaPalette.Accent);

        private static bool StillPatched(RetromaSkinStore s, List<GUISkin> dark)
        {
            if (s.sentinelSkin < 0 || s.sentinel == null)
                return false;
            if (s.sentinelSkin >= dark.Count)
                return false;
            List<GUIStyle> styles = Collect(dark[s.sentinelSkin]);
            return s.sentinelStyle < styles.Count && State(styles[s.sentinelStyle], s.sentinelState).background == s.sentinel;
        }

        private static bool StylesMatch(RetromaSkinStore s, List<List<GUIStyle>> skins) =>
            s.originals.All(e => e.skin < skins.Count && e.style < skins[e.skin].Count);

        private static List<GUIStyle> Collect(GUISkin skin)
        {
            var list = new List<GUIStyle>
            {
                skin.box, skin.button, skin.toggle, skin.label, skin.textField, skin.textArea, skin.window,
                skin.horizontalSlider, skin.horizontalSliderThumb, skin.verticalSlider, skin.verticalSliderThumb,
                skin.horizontalScrollbar, skin.horizontalScrollbarThumb, skin.horizontalScrollbarLeftButton,
                skin.horizontalScrollbarRightButton, skin.verticalScrollbar, skin.verticalScrollbarThumb,
                skin.verticalScrollbarUpButton, skin.verticalScrollbarDownButton, skin.scrollView,
            };
            if (skin.customStyles != null)
                list.AddRange(skin.customStyles);
            return list;
        }

        private static GUIStyleState State(GUIStyle style, int index)
        {
            switch (index)
            {
                case 0: return style.normal;
                case 1: return style.hover;
                case 2: return style.active;
                case 3: return style.focused;
                case 4: return style.onNormal;
                case 5: return style.onHover;
                case 6: return style.onActive;
                default: return style.onFocused;
            }
        }

        private static void Capture(RetromaSkinStore s, List<List<GUIStyle>> skins)
        {
            s.originals.Clear();
            for (int a = 0; a < skins.Count; a++)
            {
                for (int b = 0; b < skins[a].Count; b++)
                {
                    GUIStyle style = skins[a][b];
                    if (style == null)
                        continue;
                    for (int c = 0; c < 8; c++)
                    {
                        GUIStyleState state = State(style, c);
                        Texture2D bg = IsOurs(state.background) ? null : state.background;
                        Texture2D[] scaled = HasOurs(state.scaledBackgrounds) ? null : state.scaledBackgrounds;
                        Color text = state.textColor;
                        bool hasScaled = scaled != null && scaled.Length > 0;
                        if (bg == null && !hasScaled && text == Color.black)
                            continue;   // nothing set, nothing to recolour
                        s.originals.Add(new RetromaSkinStore.Entry
                        {
                            skin = a, style = b, state = c,
                            background = bg,
                            scaled = hasScaled ? scaled : null,
                            text = text,
                        });
                    }
                }
            }
        }

        private static bool IsOurs(Texture2D t) => t != null && t.name.StartsWith("Retroma:", StringComparison.Ordinal);

        // ---- checkboxes ---------------------------------------------------------------------------------------------

        // The dark skin's checkbox styles only carry @2x images. At 100 % display scaling Unity draws its flat built-in
        // d_toggle_* images instead, which the skin pass never sees: they stayed #2a2a2a grey in every IMGUI panel. Each
        // state gets a recoloured copy as its 1x background, with an accent edge like the UI Toolkit checkmark (a field-dark
        // square on a navy panel is otherwise close to invisible).
        private static readonly string[] CheckboxSuffix = { "_bg", "_bg_hover", "_bg_hover", "_bg_focus", "_on", "_on_hover", "_on_hover", "_on_focus" };

        private static bool CheckboxesThemed(List<GUISkin> dark) => dark.All(k => k.toggle == null || CheckboxThemed(k.toggle));

        private static bool CheckboxThemed(GUIStyle toggle) =>
            IsOurs(toggle.normal.background) && IsOurs(toggle.normal.scaledBackgrounds?.FirstOrDefault());

        private static bool HasOurs(Texture2D[] scaled) => scaled != null && scaled.Any(IsOurs);

        /// <summary>Cheap check for a timer: puts the checkbox images back if Unity reset them (no object search).</summary>
        public static void KeepCheckboxes()
        {
            RetromaSkinStore s = store;
            if (s == null || s.originals.Count == 0 || s.paletteKey != Key())
                return;
            GUIStyle toggle = EditorStyles.toggle;
            if (toggle == null || CheckboxThemed(toggle))
                return;
            ThemeCheckboxes(CollectAll(), s.made);
        }

        // Images already made for this palette (in "made") are reused, so a re-run after a reload adds nothing.
        private static void ThemeCheckboxes(List<List<GUIStyle>> skins, List<Texture2D> made)
        {
            var cache = new Dictionary<string, Texture2D>();
            foreach (Texture2D t in made)
                if (t != null && t.name.StartsWith("Retroma:d_toggle", StringComparison.Ordinal))
                    cache[t.name.Substring(8)] = t;
            foreach (List<GUIStyle> styles in skins)
            {
                foreach (GUIStyle style in styles)
                {
                    string first = style?.normal.scaledBackgrounds?.FirstOrDefault()?.name;
                    if (first == null)
                        continue;
                    if (first.StartsWith("Retroma:", StringComparison.Ordinal))
                        first = first.Substring(8);
                    bool mixed = first == "toggle mixed@2x" || first == "d_toggle_mixed_bg@2x";
                    if (!mixed && first != "toggle@2x" && first != "d_toggle_bg@2x")
                        continue;
                    for (int c = 0; c < 8; c++)
                    {
                        GUIStyleState state = State(style, c);
                        if (state.background != null && !IsOurs(state.background))
                            continue;   // a real 1x image: the skin pass already themed it
                        string suffix = CheckboxSuffix[c];
                        string name = mixed ? "d_toggle_mixed" + suffix.Replace("_on", "_bg") : "d_toggle" + suffix;
                        bool hover = c == 1 || c == 2 || c == 5 || c == 6;
                        Texture2D tex = CachedCheckbox(cache, made, name, hover, 1);
                        if (tex != null)
                            state.background = tex;
                        // At 200 % scaling Unity draws the @2x images, whose dark-skin versions are an older gradient
                        // design: use the flat d_toggle_*@2x set like the 1x pass (hover states have none of their own).
                        Texture2D tex2 = CachedCheckbox(cache, made, name + "@2x", hover, 2);
                        if (tex2 != null)
                            state.scaledBackgrounds = new[] { tex2 };
                    }
                }
            }
        }

        private static Texture2D CachedCheckbox(Dictionary<string, Texture2D> cache, List<Texture2D> made, string name, bool hover, int scale)
        {
            if (cache.TryGetValue(name, out Texture2D tex))
                return tex;
            tex = CheckboxImage(name, hover, scale);
            if (tex != null)
                made.Add(tex);
            cache[name] = tex;
            return tex;
        }

        // scale 1 = 1x image on a 16x15 canvas with a 1 px ring; scale 2 = @2x image on 32x30 with a 2 px ring.
        private static Texture2D CheckboxImage(string name, bool hover, int scale)
        {
            Texture2D src = EditorGUIUtility.Load(name) as Texture2D;
            if (src == null)
                src = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t.name == name);
            if (src == null || src.width > MaxTexture || src.height > MaxTexture)
                return null;
            Texture2D tex;
            try
            {
                tex = Build(src);
            }
            catch (Exception)
            {
                return null;
            }
            Color32 edge = hover ? RetromaPalette.Accent : Color.Lerp(RetromaPalette.Chrome, RetromaPalette.Accent, 0.45f);
            Color32 fill = RetromaPalette.Chrome;
            int w = tex.width, h = tex.height;
            Color32[] px = tex.GetPixels32();
            var outPx = (Color32[])px.Clone();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 p = px[y * w + x];
                    if (p.a == 0 || Saturated(p))
                        continue;   // keep the focus ring (accent)
                    bool ring = IsRing(px, w, h, x, y, scale);
                    if (!ring && Luma(p) > 30f)
                        continue;   // the tick / dash and its soft edge keep their mapped text colour
                    Color32 o = ring ? edge : fill;
                    o.a = p.a;
                    outPx[y * w + x] = o;
                }
            }
            // The checkbox styles slice their background with border l:16 t:15 r:0 b:0, so the image must fill exactly that
            // corner (a 14x14 image would be stretched across the label). Put it top-left on a transparent 16x15 canvas.
            int cw = Math.Max(w, 16 * scale), ch = Math.Max(h, 15 * scale);
            var canvas = new Color32[cw * ch];
            for (int y = 0; y < h; y++)
                Array.Copy(outPx, y * w, canvas, (y + ch - h) * cw, w);
            tex.Reinitialize(cw, ch);
            tex.SetPixels32(canvas);
            tex.Apply(false, false);
            return tex;
        }

        // Within "width" pixels (diamond) of the image edge or a transparent pixel.
        private static bool IsRing(Color32[] px, int w, int h, int x, int y, int width)
        {
            for (int dy = -width; dy <= width; dy++)
            {
                for (int dx = -width; dx <= width; dx++)
                {
                    if ((dx == 0 && dy == 0) || Math.Abs(dx) + Math.Abs(dy) > width)
                        continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || px[ny * w + nx].a == 0)
                        return true;
                }
            }
            return false;
        }

        private static bool Saturated(Color32 p)
        {
            int max = Math.Max(p.r, Math.Max(p.g, p.b)), min = Math.Min(p.r, Math.Min(p.g, p.b));
            return max > 0 && (max - min) * 100 > max * 45 && max > 90;
        }

        private static float Luma(Color32 p) => 0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b;

        // ---- colour mapping -------------------------------------------------------------------------------------

        // Unity's dark skin is made of greys (#191919 toolbars ... #383838 windows ... #c2c2c2 text). Each grey level is
        // looked up on a ramp through the Retroma palette; saturated blues (selection, focus) take the accent hue.
        private static void BuildMapping()
        {
            Color white = Color.white;
            float[] at = { 0f, 0.098f, 0.157f, 56f / 255f, 0.259f, 0.298f, 0.345f, 0.50f, 0.72f, 0.85f, 1f };
            Color[] to =
            {
                RetromaPalette.Darkest, RetromaPalette.Chrome, RetromaPalette.Chrome, RetromaPalette.Deep,
                RetromaPalette.Panel, RetromaPalette.Raised, Color.Lerp(RetromaPalette.Raised, RetromaPalette.TextMuted, 0.25f),
                RetromaPalette.TextMuted, RetromaPalette.TextSoft, RetromaPalette.Text, Color.Lerp(RetromaPalette.Text, white, 0.55f),
            };
            for (int i = 0; i < 256; i++)
            {
                float y = i / 255f;
                int k = 1;
                while (k < at.Length - 1 && y > at[k])
                    k++;
                float t = Mathf.InverseLerp(at[k - 1], at[k], y);
                greyLut[i] = Color.Lerp(to[k - 1], to[k], t);
            }
            Color.RGBToHSV(RetromaPalette.Accent, out accentHue, out _, out _);
            pixelCache.Clear();
        }

        private static Color Map(Color c)
        {
            if (c.a <= 0f)
                return c;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            float sat = max <= 0f ? 0f : (max - min) / max;
            if (sat < 0.22f)
            {
                float y = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                Color o = greyLut[Mathf.Clamp(Mathf.RoundToInt(y * 255f), 0, 255)];
                o.a = c.a;
                return o;
            }
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (h > 0.45f && h < 0.78f)
                h = accentHue;
            Color m = Color.HSVToRGB(h, s, v);
            m.a = c.a;
            return m;
        }

        private static Texture2D Recolor(Texture2D src, Dictionary<Texture2D, Texture2D> cache, List<Texture2D> made)
        {
            if (src == null)
                return null;
            if (cache.TryGetValue(src, out Texture2D done))
                return done;
            Texture2D result = src;
            if (src.width > 0 && src.width <= MaxTexture && src.height > 0 && src.height <= MaxTexture)
            {
                try
                {
                    result = Build(src);
                    made.Add(result);
                }
                catch (Exception)
                {
                    result = src;   // leave textures we cannot read as they are
                }
            }
            cache[src] = result;
            return result;
        }

        // GPU copy (skin textures are not readable), keeping the bytes as they are: an sRGB texture goes through an sRGB target.
        private static Texture2D Build(Texture2D src)
        {
            bool srgb = GraphicsFormatUtility.IsSRGBFormat(src.graphicsFormat);
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, !srgb)
                {
                    name = "Retroma:" + src.name,
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = src.filterMode,
                    wrapMode = src.wrapMode,
                };
                tex.ReadPixels(new Rect(0f, 0f, src.width, src.height), 0, 0);
                Color32[] px = tex.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 p = px[i];
                    if (p.a == 0)
                        continue;
                    // Skin textures use few distinct colours: map each one once per pass.
                    int rgb = p.r | (p.g << 8) | (p.b << 16);
                    if (!pixelCache.TryGetValue(rgb, out Color32 m))
                    {
                        Color c = Map(new Color(p.r / 255f, p.g / 255f, p.b / 255f, 1f));
                        m = new Color32((byte)Mathf.RoundToInt(c.r * 255f), (byte)Mathf.RoundToInt(c.g * 255f), (byte)Mathf.RoundToInt(c.b * 255f), 255);
                        pixelCache[rgb] = m;
                    }
                    m.a = p.a;
                    px[i] = m;
                }
                tex.SetPixels32(px);
                tex.Apply(false, false);
                return tex;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
