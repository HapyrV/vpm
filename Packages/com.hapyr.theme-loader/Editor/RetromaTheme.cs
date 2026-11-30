using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Retroma's dark-mode palette, derived from ONE accent colour the way theme.css does it with oklch():
    /// paper 0.16, secondary 0.10, tertiary 0.04 and text 0.75 lightness, chroma scaled by 0.3, hue rotated 330 degrees
    /// for the "primary" surfaces. Change the accent with SetAccent or Tools > Hapyr > Theme Loader.
    /// </summary>
    public static class RetromaPalette
    {
        public const string PrefKey = "Hapyr.Retroma.AccentHex";
        public const string DefaultAccentHex = "#8a5cf5";   // Obsidian's default accent: what Retroma derives from when none is set

        private const double ChromaScale = 0.3;
        private const double PrimaryRotation = 330.0;
        private const double SignalLightness = 0.75, SignalChroma = 0.15;   // theme: --rtm-color-* from the --hue-* colours

        /// <summary>Raised after SetAccent changed the palette.</summary>
        public static event System.Action Changed;

        /// <summary>Goes up by one every time the palette is rebuilt, so callers can cache what they derive from it.</summary>
        public static int Version { get; private set; }

        public static Color Accent { get; private set; }        // the picked accent, as is
        public static Color AccentSoft { get; private set; }    // accent at text lightness: card and group borders
        public static Color Deep { get; private set; }          // window / canvas background
        public static Color Chrome { get; private set; }        // bars, text fields
        public static Color Darkest { get; private set; }       // status bar
        public static Color Panel { get; private set; }         // cards
        public static Color Raised { get; private set; }        // hover
        public static Color Text { get; private set; }
        public static Color TextSoft { get; private set; }
        public static Color TextMuted { get; private set; }

        // Signal colours: fixed hues from the theme, not derived from the accent.
        public static Color Blue { get; private set; }
        public static Color Cyan { get; private set; }
        public static Color Yellow { get; private set; }
        public static Color Red { get; private set; }

        public static Color DefaultAccent => ParseHex(DefaultAccentHex);

        static RetromaPalette()
        {
            Blue = Signal("#2196f3");
            Cyan = Signal("#00bcd4");
            Yellow = Signal("#ffeb3b");
            Red = Signal("#d32f2f");
            Rebuild(ParseHex(EditorPrefs.GetString(PrefKey, DefaultAccentHex)));
        }

        public static void SetAccent(Color accent)
        {
            accent.a = 1f;
            EditorPrefs.SetString(PrefKey, "#" + ColorUtility.ToHtmlStringRGB(accent).ToLowerInvariant());
            Rebuild(accent);
            Changed?.Invoke();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public static Color ParseHex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            c.a = 1f;
            return c;
        }

        public static Color WithAlpha(this Color c, float a)
        {
            c.a = a;
            return c;
        }

        private static void Rebuild(Color accent)
        {
            Oklch.FromSrgb(accent.r, accent.g, accent.b, out _, out double c, out double h);
            double k = c * ChromaScale;
            double primary = Oklch.Normalize(h + PrimaryRotation);
            Accent = accent;
            AccentSoft = Make(0.75, c, h);
            Deep = Make(0.16, k, primary);
            Chrome = Make(0.10, k, h);
            Darkest = Make(0.04, k, primary);
            Panel = Make(0.19, k, primary);
            Raised = Make(0.22, k, primary + 15.0);
            Text = Make(0.75, k, h);
            TextSoft = Make(0.70, k, h);
            TextMuted = Make(0.50, k, h);
            Version++;
        }

        private static Color Signal(string hex)
        {
            Color c = ParseHex(hex);
            Oklch.FromSrgb(c.r, c.g, c.b, out _, out _, out double h);
            return Make(SignalLightness, SignalChroma, h);
        }

        private static Color Make(double lightness, double chroma, double hue)
        {
            Oklch.ToSrgb(lightness, chroma, Oklch.Normalize(hue), out double r, out double g, out double b);
            return new Color((float)r, (float)g, (float)b, 1f);
        }
    }

    /// <summary>UI Toolkit entry point for your own windows: <c>Retroma.Apply(rootVisualElement)</c> in CreateGUI.</summary>
    public static class Retroma
    {
        // Found by GUID, so the theme works both as a package (Packages/com.hapyr.theme-loader) and from a .unitypackage (Assets/Hapyr).
        private const string ThemeUssGuid = "8eeb3c59ca44e3a4d87b3630d6e95cb2";
        private const string EditorUssGuid = "c7e732c16bd6fed4997d1a132e1d96bc";
        private const string Folder = "Packages/com.hapyr.theme-loader/Editor/Styles";

        public static string UssPath => PathOf(ThemeUssGuid, Folder + "/RetromaTheme.uss");
        public static string EditorUssPath => PathOf(EditorUssGuid, Folder + "/RetromaEditor.uss");

        private static string PathOf(string guid, string fallback)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(p) ? fallback : p;
        }

        public static void Apply(VisualElement root)
        {
            StyleSheet vars = RetromaVars.Sheet;
            if (vars != null && !root.styleSheets.Contains(vars))
                root.styleSheets.Add(vars);
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(UssPath);
            if (sheet != null && !root.styleSheets.Contains(sheet))
                root.styleSheets.Add(sheet);
            root.AddToClassList("rtm-root");
        }
    }

    /// <summary>
    /// IMGUI helpers for EditorWindows that draw with OnGUI. Call Begin(position) first and End() last;
    /// GUILayout.Button / Label / Box then use the Retroma skin. EditorGUILayout fields keep Unity's own look.
    /// </summary>
    public static class RetromaGui
    {
        private static GUISkin skin;
        private static GUISkin previousSkin;
        private static bool stale;
        private static readonly Dictionary<Texture2D, Texture2D> hiDpi = new Dictionary<Texture2D, Texture2D>();
        private static readonly Dictionary<Color, GUIStyle> chipStyles = new Dictionary<Color, GUIStyle>();
        private static GUIStyle container, title, subtitle, textArea;
        private static readonly Dictionary<MessageType, GUIStyle> helpStyles = new Dictionary<MessageType, GUIStyle>();
        private static readonly List<Object> owned = new List<Object>();

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
            RetromaPalette.Changed += () => stale = true;   // rebuilt at the next Begin, never mid-frame
        }

        private static void Cleanup()
        {
            foreach (Object o in owned)
                if (o != null)
                    Object.DestroyImmediate(o);
            owned.Clear();
            helpStyles.Clear();
            skin = null;
            container = null;
            hiDpi.Clear();
            chipStyles.Clear();
        }

        public static GUIStyle TextAreaStyle
        {
            get { Ensure(); return textArea; }
        }

        public static void Begin(Rect windowPosition)
        {
            if (stale)
            {
                Cleanup();
                stale = false;
            }
            Ensure();
            previousSkin = GUI.skin;
            GUI.skin = skin;
            var whole = new Rect(0f, 0f, windowPosition.width, windowPosition.height);
            EditorGUI.DrawRect(whole, RetromaPalette.Deep);
            RetromaDots.DrawDots(whole);
            GUILayout.BeginVertical(container);
        }

        public static void End()
        {
            GUILayout.EndVertical();
            if (previousSkin != null)
                GUI.skin = previousSkin;
            previousSkin = null;
        }

        public static void Header(string heading, string sub)
        {
            GUILayout.Label(heading, title);
            GUILayout.Label(sub, subtitle);
            Rect line = GUILayoutUtility.GetRect(1f, 2f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(new Rect(line.x, line.y - 1f, line.width, 4f), RetromaPalette.Accent.WithAlpha(0.25f));
            EditorGUI.DrawRect(line, RetromaPalette.Accent);
        }

        /// <summary>Drop-in for EditorGUILayout.HelpBox: a neon-bordered card tinted by message type.</summary>
        public static void HelpBox(string message, MessageType type)
        {
            Ensure();
            if (!helpStyles.TryGetValue(type, out GUIStyle style) || style == null)
            {
                Color accent = type == MessageType.Error ? RetromaPalette.Red
                    : type == MessageType.Warning ? RetromaPalette.Yellow
                    : type == MessageType.Info ? RetromaPalette.Cyan
                    : RetromaPalette.Accent;
                style = new GUIStyle(skin.label)
                {
                    wordWrap = true,
                    stretchWidth = true,
                    fontSize = 12,
                    border = new RectOffset(10, 10, 10, 10),
                    padding = new RectOffset(14, 14, 10, 10),
                    margin = new RectOffset(4, 4, 4, 4),
                };
                SetStates(style, Box(RetromaPalette.Panel, accent, glow: accent.WithAlpha(0.35f)), RetromaPalette.Text);
                helpStyles[type] = style;
            }
            GUILayout.Label(message, style);
        }

        /// <summary>A small coloured label tab, like the group titles on an Obsidian canvas ("MY AVATAR").</summary>
        public static void Chip(string text, Color color)
        {
            Ensure();
            if (!chipStyles.TryGetValue(color, out GUIStyle style) || style == null)
            {
                style = new GUIStyle(skin.label)
                {
                    stretchWidth = false,
                    fixedHeight = 26f,
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft,
                    border = new RectOffset(10, 10, 10, 10),
                    padding = new RectOffset(10, 10, 4, 4),
                    margin = new RectOffset(4, 4, 6, 2),
                };
                SetStates(style, Box(color, color), RetromaPalette.Deep);
                chipStyles[color] = style;
            }
            GUILayout.Label(text, style);
        }

        public static void BeginCard()
        {
            Ensure();
            GUILayout.BeginVertical(skin.box);
        }

        public static void EndCard() => GUILayout.EndVertical();

        private static void Ensure()
        {
            if (skin != null && container != null)
                return;

            skin = Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            owned.Add(skin);
            Font head = FontBridge.Heading;
            Font font = FontBridge.Body;
            helpStyles.Clear();

            container = new GUIStyle { padding = new RectOffset(14, 14, 12, 12) };

            title = new GUIStyle(skin.label) { font = head, fontSize = 20, alignment = TextAnchor.MiddleLeft, margin = new RectOffset(2, 2, 2, 0) };
            SetStates(title, null, RetromaPalette.Cyan);
            subtitle = new GUIStyle(skin.label) { font = font, fontSize = 11, wordWrap = true, margin = new RectOffset(2, 2, 0, 6) };
            SetStates(subtitle, null, RetromaPalette.TextMuted);

            GUIStyle label = skin.label;
            label.font = font;
            label.fontSize = 12;
            SetStates(label, null, RetromaPalette.Text);

            skin.toggle.font = font;
            skin.toggle.fontSize = 12;
            SetText(skin.toggle, RetromaPalette.Text);

            GUIStyle button = skin.button;
            button.font = font;
            button.fontSize = 13;
            button.alignment = TextAnchor.MiddleCenter;
            button.border = new RectOffset(10, 10, 10, 10);
            button.padding = new RectOffset(12, 12, 5, 5);
            button.margin = new RectOffset(3, 3, 3, 3);
            Texture2D idle = Box(RetromaPalette.Panel, RetromaPalette.Accent);
            Texture2D hover = Box(RetromaPalette.Raised, RetromaPalette.Cyan, glow: RetromaPalette.Cyan.WithAlpha(0.4f));
            Texture2D press = Box(RetromaPalette.Accent.WithAlpha(0.45f), RetromaPalette.AccentSoft, glow: RetromaPalette.AccentSoft.WithAlpha(0.4f));
            SetState(button.normal, idle, RetromaPalette.Text);
            SetState(button.hover, hover, RetromaPalette.Cyan);
            SetState(button.active, press, Color.white);
            SetState(button.focused, idle, RetromaPalette.Text);
            SetState(button.onNormal, press, Color.white);
            SetState(button.onHover, hover, RetromaPalette.Cyan);
            SetState(button.onActive, press, Color.white);
            SetState(button.onFocused, press, Color.white);

            GUIStyle box = skin.box;
            box.border = new RectOffset(10, 10, 10, 10);
            box.padding = new RectOffset(10, 10, 8, 8);
            SetStates(box, Box(RetromaPalette.Panel, RetromaPalette.Accent.WithAlpha(0.7f)), RetromaPalette.Text);

            textArea = new GUIStyle(EditorStyles.textArea)
            {
                font = font,
                fontSize = 12,
                wordWrap = true,
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(10, 10, 8, 8),
            };
            Texture2D field = Box(RetromaPalette.Chrome, RetromaPalette.Blue.WithAlpha(0.8f));
            Texture2D fieldFocus = Box(RetromaPalette.Chrome, RetromaPalette.Cyan, glow: RetromaPalette.Cyan.WithAlpha(0.3f));
            SetState(textArea.normal, field, RetromaPalette.Text);
            SetState(textArea.hover, field, RetromaPalette.Text);
            SetState(textArea.active, fieldFocus, RetromaPalette.Text);
            SetState(textArea.focused, fieldFocus, RetromaPalette.Text);

            GUIStyle textField = skin.textField;
            textField.font = font;
            textField.fontSize = 12;
            textField.border = new RectOffset(10, 10, 10, 10);
            textField.padding = new RectOffset(10, 10, 5, 5);
            SetStates(textField, field, RetromaPalette.Text);
            SetState(textField.active, fieldFocus, RetromaPalette.Text);
            SetState(textField.focused, fieldFocus, RetromaPalette.Text);
        }

        private static void SetText(GUIStyle s, Color text)
        {
            s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = text;
            s.onNormal.textColor = s.onHover.textColor = s.onActive.textColor = s.onFocused.textColor = text;
        }

        private static void SetStates(GUIStyle s, Texture2D bg, Color text)
        {
            SetState(s.normal, bg, text);
            SetState(s.hover, bg, text);
            SetState(s.active, bg, text);
            SetState(s.focused, bg, text);
            SetState(s.onNormal, bg, text);
            SetState(s.onHover, bg, text);
            SetState(s.onActive, bg, text);
            SetState(s.onFocused, bg, text);
        }

        private static void SetState(GUIStyleState state, Texture2D bg, Color text)
        {
            state.background = bg;
            state.scaledBackgrounds = bg != null && hiDpi.TryGetValue(bg, out Texture2D hi) ? new[] { hi } : null;
            state.textColor = text;
        }

        /// <summary>A 9-slice rounded box: 1.5 px border, optional soft glow just outside it (4 px reserved).</summary>
        private static Texture2D Box(Color fill, Color border, Color glow = default)
        {
            Texture2D tex = Render(fill, border, glow, 1);
            hiDpi[tex] = Render(fill, border, glow, 2);   // swapped in on high-DPI displays
            return tex;
        }

        private static Texture2D Render(Color fill, Color border, Color glow, int scale)
        {
            int n = 32 * scale;
            float pad = 4f * scale, radius = 6f * scale, borderWidth = 1.5f * scale;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color[n * n];
            float half = n * 0.5f - pad;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - n * 0.5f) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - n * 0.5f) - (half - radius);
                    float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float shape = Mathf.Clamp01(0.5f - d);
                    float inner = Mathf.Clamp01(0.5f - (d + borderWidth));
                    float t = (y + 0.5f) / n;   // 0 at the bottom: a soft top-lit gradient and a 1 px inner highlight
                    Color lit = fill * (0.94f + 0.12f * t);
                    lit.a = fill.a;
                    Color body = Color.Lerp(border, lit, inner);
                    if (d < -borderWidth && d > -borderWidth - 1.2f * scale && t > 0.5f)
                        body = Color.Lerp(body, Color.white, 0.10f * body.a);
                    float g = d > 0f ? glow.a * Mathf.Pow(Mathf.Clamp01(1f - d / pad), 2f) : 0f;
                    float a = shape * body.a + (1f - shape) * g;
                    Color rgb = a > 0f ? (new Color(body.r, body.g, body.b) * (shape * body.a) + new Color(glow.r, glow.g, glow.b) * ((1f - shape) * g)) / a : Color.clear;
                    px[y * n + x] = new Color(rgb.r, rgb.g, rgb.b, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            owned.Add(tex);
            return tex;
        }
    }
}
