using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Hapyr.FontLoader
{
    /// <summary>
    /// Puts your own fonts into the Unity editor without editing any Unity file:
    ///  - the editor's font table (EditorResources.supportedFonts) gets the body font, so Unity itself uses it wherever it sets
    ///    the editor font, then the skin is refreshed;
    ///  - every style of the dark skins and EditorStyles gets the body font (heading font from a set size up), with explicit sizes
    ///    scaled so capital letters stay as tall as with Unity's Inter, and bold turned into regular for fonts without a bold face;
    ///  - UI Toolkit windows get a small style sheet (built in memory) with the font and text size.
    /// The original fonts, sizes and weights are kept in SessionState (native skins keep changed fonts until the editor restarts)
    /// and put back by Restore().
    /// </summary>
    [InitializeOnLoad]
    public static class FontLoader
    {
        public const string MenuRoot = "Tools/Hapyr/Font Loader";

        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static readonly Type ResourcesType = typeof(Editor).Assembly.GetType("UnityEditor.Experimental.EditorResources");

        /// <summary>Raised after the Font Loader made Unity refresh its editor skin (the Theme Loader recolours the skin again then).</summary>
        public static event Action SkinRefreshed;

        private static bool applied, pendingStyles;
        private static object catalogSeen;
        private static double nextVerify, nextScan;

        private static FontLoaderSettings S => FontLoaderSettings.Instance;

        /// <summary>The body font while the Font Loader is on (null when off). The Theme Loader's windows use it.</summary>
        public static Font BodyFont => applied ? Body : null;

        /// <summary>The heading font while the Font Loader is on (null when off).</summary>
        public static Font HeadingFont => applied ? Heading : null;

        // The fonts IMGUI draws with: the chosen ones, or their regular-as-bold copies (FontFaces) when bold is turned off.
        private static Font Body => FontFaces.ForEditor(S.Body);
        private static Font Heading => FontFaces.ForEditor(S.Heading);

        public static bool Applied => applied;

        static FontLoader()
        {
            EditorApplication.delayCall += () =>
            {
                if (S.enabled && Ready())
                    Apply();
                if (S.Body == null)
                    HapyrLinks.FirstRunHint("Font Loader", "Installed. No fonts are included: install one and pick it in Tools > Hapyr > Font Loader > Settings "
                                                           + "(from a .zip, a font file or a font installed in Windows).");
            };
            EditorApplication.update += Tick;
            // The Theme Loader refreshes Unity's skin when it recolours it, which resets style sizes: set them again after that.
            EventInfo themeRefreshed = Type.GetType("Hapyr.Retroma.RetromaCatalog, Hapyr.ThemeLoader.Editor")?.GetEvent("SkinRefreshed");
            themeRefreshed?.AddEventHandler(null, (Action)ScheduleStyles);
            AssemblyReloadEvents.beforeAssemblyReload += FontToolkit.Destroy;
        }

        public static void SetEnabled(bool on)
        {
            if (S.enabled == on)
                return;
            S.enabled = on;
            S.Save();
            if (on)
                Apply();
            else
            {
                Restore();
                // EditorStyles are copies made at script load; a reload rebuilds them from the restored skin.
                EditorUtility.RequestScriptReload();
            }
        }

        /// <summary>Reapply after a short pause: settings sliders call this every frame while dragged.</summary>
        public static void ScheduleReapply()
        {
            reapplyAt = EditorApplication.timeSinceStartup + 0.4;
            if (reapplyHooked)
                return;
            reapplyHooked = true;
            EditorApplication.update += ReapplyLater;
        }

        private static double reapplyAt;
        private static bool reapplyHooked;

        private static void ReapplyLater()
        {
            if (EditorApplication.timeSinceStartup < reapplyAt)
                return;
            EditorApplication.update -= ReapplyLater;
            reapplyHooked = false;
            Reapply();
        }

        /// <summary>Applies the current settings (switching fonts restores the originals first).</summary>
        public static void Reapply()
        {
            if (!S.enabled)
                return;
            if (applied)
                RestoreFonts();
            Apply();
        }

        // After a script reload while Unity is in the background, the skin and EditorStyles do not exist until the first repaint,
        // so the startup Apply waits; Tick retries every 2 s until it took.
        private static double nextRetry;
        private static int retries;

        private static bool Ready()
        {
            try { return EditorStyles.label != null && Catalog() != null; }
            catch (Exception) { return false; }
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (!applied && S.enabled && now >= nextRetry && retries < 15 && S.Body != null)
            {
                nextRetry = now + 2.0;
                if (Ready())
                {
                    retries++;
                    Apply();
                }
                return;
            }
            if (!applied)
                return;
            if (now >= nextVerify)
            {
                nextVerify = now + 1.0;
                // Unity rebuilds its style catalog now and then (theme or layout change); the font table goes with it.
                object catalog = Catalog();
                if (catalog != null && !ReferenceEquals(catalog, catalogSeen))
                {
                    Apply();
                    return;
                }
                // Unity also refreshes its skin by itself (after a script reload, for example): fonts stay, sizes and weights
                // go back. One sample style tells.
                if (StylesDrifted())
                    ApplyStyles(Body, Heading);
            }
            if (now >= nextScan)
            {
                nextScan = now + 2.0;
                FontToolkit.Scan(S);
            }
        }

        private static void ScheduleStyles()
        {
            if (!applied || pendingStyles)
                return;
            pendingStyles = true;
            EditorApplication.delayCall += () =>
            {
                pendingStyles = false;
                if (applied)
                    ApplyStyles(Body, Heading);
            };
        }

        public static void Apply()
        {
            Font body = Body;
            if (body == null)
            {
                Debug.LogWarning("[Font Loader] No body font is set (or it was deleted). Pick one in Tools > Hapyr > Font Loader > Settings.");
                return;
            }
            try
            {
                CaptureSkinFonts();
                int swapped = ReplaceUnityFonts(body);
                RefreshSkin();
                ApplyStyles(body, Heading);
                applied = true;
                catalogSeen = Catalog();
                FontToolkit.Refresh(S);
                InternalEditorUtility.RepaintAllViews();
                if (swapped == 0)
                    Debug.LogWarning("[Font Loader] Unity's editor font table was not found; only skin styles were changed.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] applying fonts failed: " + e);
            }
        }

        public static void Restore()
        {
            try
            {
                applied = false;
                FontToolkit.Remove();
                ResourcesType?.GetField("s_SupportedFonts", Any)?.SetValue(null, null);   // Unity rebuilds its own font table
                RestoreFonts();
                RefreshSkin();
                InternalEditorUtility.RepaintAllViews();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] restoring fonts failed: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ measuring

        /// <summary>Inter's cap height in em (its design value): Unity's editor text is Inter, and sizes are matched to it.</summary>
        public const float InterCap = 0.727f;
        private static readonly Dictionary<int, float> CapCache = new Dictionary<int, float>();

        /// <summary>
        /// Capital-letter height of a font in em, read from the font file (OS/2 sCapHeight). Unity sizes fonts by the em, so
        /// equal cap heights mean equal-looking text. Fonts that do not record it are measured against Inter instead.
        /// </summary>
        public static float Cap(Font f)
        {
            if (f == null)
                return InterCap;
            if (CapCache.TryGetValue(f.GetInstanceID(), out float v))
                return v;
            v = FontInstaller.CapHeightEm(AssetDatabase.GetAssetPath(f));
            if (v <= 0f)
            {
                float mine = RenderedCap(f), inter = RenderedCap(InterFont());
                v = mine > 0f && inter > 0f ? InterCap * mine / inter : InterCap;
            }
            v = Mathf.Clamp(v, 0.4f, 1.1f);
            CapCache[f.GetInstanceID()] = v;
            return v;
        }

        // Height of a rendered "H" at size 64 (only compared between fonts, never used as em).
        private static float RenderedCap(Font f)
        {
            if (f == null)
                return 0f;
            try
            {
                const int size = 64;
                if (f.dynamic)
                    f.RequestCharactersInTexture("H", size, FontStyle.Normal);
                return f.GetCharacterInfo('H', out CharacterInfo ci, f.dynamic ? size : 0, FontStyle.Normal) ? Mathf.Abs(ci.glyphHeight) : 0f;
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        private static Font InterFont()
        {
            Dictionary<string, int> store = LoadFontStore();
            if (store.TryGetValue(SafeKey(SkinPrefix + "|label"), out int id) && id != 0 && EditorUtility.InstanceIDToObject(id) is Font stored)
                return stored;
            return Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f != null && f.name.StartsWith("Inter", StringComparison.Ordinal)
                                                                              && f.name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) < 0);
        }

        /// <summary>The factor explicit IMGUI sizes are multiplied by.</summary>
        public static float Scale(Font body) => S.autoScale ? Mathf.Clamp(InterCap / Cap(body), 0.6f, 1.4f) : Mathf.Clamp(S.manualScale, 0.5f, 2f);

        /// <summary>The import size that makes a font's default size match Unity's 12 px text.</summary>
        public static int ImportSize(Font body) => Mathf.Max(8, Mathf.RoundToInt(12f * Scale(body)));

        // ------------------------------------------------------------------ Unity's font table

        private static object Catalog() => ResourcesType?.GetProperty("styleCatalog", Any)?.GetValue(null);

        private static void RefreshSkin()
        {
            ResourcesType?.GetMethod("RefreshSkin", Any)?.Invoke(null, null);
            try { SkinRefreshed?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // Unity keeps its editor fonts in a table (EditorResources.supportedFonts: name -> FontDef -> style -> font). Putting
        // the body font in the current entry makes Unity itself use it wherever it sets the editor font.
        private static int ReplaceUnityFonts(Font body)
        {
            int count = 0;
            try
            {
                string current = ResourcesType?.GetProperty("currentFontName", Any)?.GetValue(null) as string;
                if (!(ResourcesType?.GetProperty("supportedFonts", Any)?.GetValue(null) is IDictionary all) || current == null || !all.Contains(current))
                    return 0;
                object def = all[current];
                if (!(def.GetType().GetField("m_Fonts", Any)?.GetValue(def) is IDictionary map))
                    return 0;
                foreach (object key in map.Keys.Cast<object>().ToList())
                {
                    object data = map[key];
                    if (data == null)
                        continue;
                    bool set = false;
                    foreach (FieldInfo field in data.GetType().GetFields(Any))
                    {
                        if (field.FieldType != typeof(Font))
                            continue;
                        field.SetValue(data, body);
                        set = true;
                    }
                    if (set)
                    {
                        map[key] = data;   // FontData may be a struct: write the modified copy back
                        count++;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] font table swap failed: " + e.Message);
            }
            return count;
        }

        // ------------------------------------------------------------------ skin styles

        // The skin Unity draws the editor with: "DarkSkin" (and its runtime clone) in the dark theme, "LightSkin" in the light one.
        private static string SkinPrefix => EditorGUIUtility.isProSkin ? "DarkSkin" : "LightSkin";

        private static bool IsEditorSkin(GUISkin skin) =>
            skin != null && (skin.name.StartsWith("DarkSkin", StringComparison.Ordinal) || skin.name.StartsWith("LightSkin", StringComparison.Ordinal));

        private static readonly string[] BuiltInNames = { "box", "button", "toggle", "label", "textField", "textArea", "window", "scrollView" };

        private static GUIStyle[] BuiltIns(GUISkin skin) =>
            new[] { skin.box, skin.button, skin.toggle, skin.label, skin.textField, skin.textArea, skin.window, skin.scrollView };

        private static void ApplyStyles(Font body, Font head)
        {
            if (body == null)
                return;
            if (head == null)
                head = body;
            float scale = Scale(body);

            Dictionary<string, int> store = LoadFontStore();
            string prefix = SkinPrefix;
            GUISkin[] skins = Resources.FindObjectsOfTypeAll<GUISkin>();   // walks every loaded object: once per pass
            foreach (GUISkin skin in skins)
            {
                if (skin == null || !skin.name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                Remember(store, skin.name + "|skin", skin.font);
                skin.font = body;
                GUIStyle[] builtIn = BuiltIns(skin);
                for (int i = 0; i < builtIn.Length; i++)
                    SetFont(builtIn[i], skin.name + "|" + BuiltInNames[i], store, body, head, scale);
                GUIStyle[] custom = skin.customStyles ?? Array.Empty<GUIStyle>();
                for (int i = 0; i < custom.Length; i++)
                    if (custom[i] != null)
                        SetFont(custom[i], skin.name + "#" + i + ":" + custom[i].name, store, body, head, scale);
            }
            SaveFontStore(store);

            // EditorStyles are rebuilt from the skin by a script reload, so they need no stored originals.
            foreach (PropertyInfo p in typeof(EditorStyles).GetProperties(BindingFlags.Public | BindingFlags.Static).Where(p => p.PropertyType == typeof(GUIStyle)))
            {
                try { SetFont((GUIStyle)p.GetValue(null), null, null, body, head, scale); }
                catch (Exception) { /* a style that cannot be read right now is skipped */ }
            }
            GUISkin main = skins.FirstOrDefault(k => k != null && k.name == prefix);
            if (main != null)
                CopySkinSizes(main);
            PickSample(main);
        }

        // A style whose size the loader changed, to notice cheaply when Unity put the sizes back.
        private static GUISkin sampleSkin;
        private static string sampleName;
        private static int sampleSize = -1;
        private static FontStyle sampleWeight;

        private static void PickSample(GUISkin dark)
        {
            sampleSkin = dark;
            sampleSize = -1;
            if (dark == null)
                return;
            foreach (string name in new[] { "ControlLabel", "label", "MiniLabel", "BoldLabel" })
            {
                GUIStyle st = dark.FindStyle(name);
                if (st == null || st.fontSize <= 0)
                    continue;
                sampleName = name;
                sampleSize = st.fontSize;
                sampleWeight = st.fontStyle;
                return;
            }
        }

        private static bool StylesDrifted()
        {
            if (sampleSkin == null || sampleSize < 0)
                return false;
            GUIStyle st = sampleSkin.FindStyle(sampleName);
            return st != null && (st.fontSize != sampleSize || st.fontStyle != sampleWeight);
        }

        private static void SetFont(GUIStyle s, string key, Dictionary<string, int> store, Font body, Font head, float scale)
        {
            if (s == null)
                return;
            int size = s.fontSize;
            FontStyle weight = s.fontStyle;
            if (store != null)
            {
                Remember(store, key, s.font);
                // originals of size and weight too: styles are set again after every reload and must not be scaled twice
                key = SafeKey(key);
                if (!store.ContainsKey(key + "|size"))
                {
                    store[key + "|size"] = size;
                    storeDirty = true;
                }
                if (!store.ContainsKey(key + "|style"))
                {
                    store[key + "|style"] = (int)weight;
                    storeDirty = true;
                }
                size = store[key + "|size"];
                weight = (FontStyle)store[key + "|style"];
                // a few styles (scene notifications) take their size from a large special font ("System Warning"):
                // with the font swapped, that size has to be set explicitly or the text shrinks
                Font orig = store.TryGetValue(key, out int id) && id != 0 ? EditorUtility.InstanceIDToObject(id) as Font : null;
                if (size == 0 && orig != null && !orig.name.StartsWith("Inter", StringComparison.Ordinal) && orig.fontSize > 13)
                    size = orig.fontSize;
            }
            // Titles (headingFromSize and up) get the heading font at their own size.
            if (size >= S.headingFromSize)
            {
                s.font = head;
                if (store != null)
                    s.fontSize = size;
                return;
            }
            if (s.font != null)
                s.font = body;
            if (store == null)
                return;   // EditorStyles: copied from the already-changed skin styles by CopySkinSizes()
            if (size > 0)
                s.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * scale));
            s.fontStyle = !S.regularInsteadOfBold ? weight
                : weight == FontStyle.Bold ? FontStyle.Normal
                : weight == FontStyle.BoldAndItalic ? FontStyle.Italic : weight;
        }

        // EditorStyles are copies of skin styles made at script load; give each the size and weight of its skin style.
        private static void CopySkinSizes(GUISkin skin)
        {
            foreach (PropertyInfo p in typeof(EditorStyles).GetProperties(BindingFlags.Public | BindingFlags.Static).Where(p => p.PropertyType == typeof(GUIStyle)))
            {
                try
                {
                    var s = (GUIStyle)p.GetValue(null);
                    GUIStyle src = s == null || string.IsNullOrEmpty(s.name) ? null : skin.FindStyle(s.name);
                    if (src == null || ReferenceEquals(src, s))
                        continue;
                    s.fontSize = src.fontSize;
                    s.fontStyle = src.fontStyle;
                }
                catch (Exception)
                {
                    // a style that cannot be read right now is skipped
                }
            }
        }

        // ------------------------------------------------------------------ originals (SessionState survives script reloads)

        // The key the original Retroma kit used, so a session that started with it restores correctly.
        private const string FontStoreKey = "Hapyr.Retroma.OriginalFonts";

        private static string SafeKey(string key) => key.Replace(';', '_').Replace('=', '_');

        private static void Remember(Dictionary<string, int> store, string key, Font font)
        {
            key = SafeKey(key);
            if (store.ContainsKey(key))
                return;
            store[key] = font != null ? font.GetInstanceID() : 0;
            storeDirty = true;
        }

        // Parsed once per script load (a few thousand entries); written back only when something was added.
        private static Dictionary<string, int> fontStore;
        private static bool storeDirty;

        private static Dictionary<string, int> LoadFontStore()
        {
            if (fontStore != null)
                return fontStore;
            var store = fontStore = new Dictionary<string, int>();
            foreach (string part in SessionState.GetString(FontStoreKey, string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.LastIndexOf('=');
                if (eq > 0 && int.TryParse(part.Substring(eq + 1), out int id))
                    store[part.Substring(0, eq)] = id;
            }
            return store;
        }

        private static void SaveFontStore(Dictionary<string, int> store)
        {
            if (!storeDirty)
                return;
            SessionState.SetString(FontStoreKey, string.Join(";", store.Select(kv => kv.Key + "=" + kv.Value)));
            storeDirty = false;
        }

        // Unity's own skin refresh also sets the font of other skins (GameSkin, the runtime IMGUI default), so every skin's font is kept.
        private static void CaptureSkinFonts()
        {
            Dictionary<string, int> store = LoadFontStore();
            foreach (GUISkin skin in Resources.FindObjectsOfTypeAll<GUISkin>())
                if (skin != null)
                    Remember(store, skin.name + "|skin", skin.font);
            SaveFontStore(store);
        }

        private static void RestoreSize(GUIStyle s, string key, Dictionary<string, int> store)
        {
            key = SafeKey(key);
            if (store.TryGetValue(key + "|size", out int size))
                s.fontSize = size;
            if (store.TryGetValue(key + "|style", out int weight))
                s.fontStyle = (FontStyle)weight;
        }

        private static void RestoreFonts()
        {
            Dictionary<string, int> store = LoadFontStore();
            if (store.Count == 0)
                return;
            Font Original(string key) => store.TryGetValue(SafeKey(key), out int id) && id != 0 ? EditorUtility.InstanceIDToObject(id) as Font : null;
            foreach (GUISkin skin in Resources.FindObjectsOfTypeAll<GUISkin>())
            {
                if (skin == null)
                    continue;
                if (store.ContainsKey(SafeKey(skin.name + "|skin")))
                    skin.font = Original(skin.name + "|skin");
                if (!IsEditorSkin(skin))
                    continue;
                GUIStyle[] builtIn = BuiltIns(skin);
                for (int i = 0; i < builtIn.Length; i++)
                    if (builtIn[i] != null && store.ContainsKey(SafeKey(skin.name + "|" + BuiltInNames[i])))
                    {
                        builtIn[i].font = Original(skin.name + "|" + BuiltInNames[i]);
                        RestoreSize(builtIn[i], skin.name + "|" + BuiltInNames[i], store);
                    }
                GUIStyle[] custom = skin.customStyles ?? Array.Empty<GUIStyle>();
                for (int i = 0; i < custom.Length; i++)
                {
                    if (custom[i] == null)
                        continue;
                    string key = skin.name + "#" + i + ":" + custom[i].name;
                    if (store.ContainsKey(SafeKey(key)))
                    {
                        custom[i].font = Original(key);
                        RestoreSize(custom[i], key, store);
                    }
                }
                if (skin.name == SkinPrefix)
                    CopySkinSizes(skin);
            }
            SessionState.EraseString(FontStoreKey);
            fontStore = null;
            storeDirty = false;
        }
    }
}
