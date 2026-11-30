using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Some tools paint IMGUI panels with GUIStyles of their own whose backgrounds are small textures filled with a grey in code
    /// (the VRChat SDK's Settings and Content Manager boxes, for example). Those styles live in static fields, so they are found
    /// by name, and each made-in-code background gets a recoloured copy (greys onto the Retroma ramp, like the skin); text colours
    /// are mapped the same way. Tools build their styles again now and then (window opened, scene loaded), so Tick() checks the
    /// fields (a few reflection reads) and themes a new style when one appears. Restore() puts the tools' own textures back.
    /// </summary>
    public static class RetromaToolStyles
    {
        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // Classes whose static GUIStyle fields are themed (full name; any assembly). Types not loaded are skipped.
        private static readonly string[] Types =
        {
            "VRCSdkControlPanel",   // VRChat SDK window: boxGuiStyle (Settings, Content Manager), list buttons, title
        };

        private sealed class Themed
        {
            public GUIStyle style;
            public Texture2D[] background = new Texture2D[8];
            public Color[] text = new Color[8];
            public Texture2D[] made = new Texture2D[8];
        }

        private static readonly Dictionary<FieldInfo, Themed> live = new Dictionary<FieldInfo, Themed>();
        private static List<FieldInfo> fields;

        public static bool Applied => live.Count > 0;

        /// <summary>Themes every listed style that is new or was rebuilt since the last call; returns how many.</summary>
        public static int Apply()
        {
            if (!EditorGUIUtility.isProSkin)
                return 0;
            int count = 0;
            foreach (FieldInfo f in Fields())
            {
                GUIStyle style;
                try { style = f.GetValue(null) as GUIStyle; }
                catch (Exception) { continue; }
                if (style == null)
                    continue;
                if (live.TryGetValue(f, out Themed t))
                {
                    if (ReferenceEquals(t.style, style) && StillOurs(t))
                        continue;
                    if (ReferenceEquals(t.style, style))
                        Put(t);   // the tool replaced a texture of the same style: start from its own values again
                    Destroy(t);
                }
                live[f] = Theme(style);
                count++;
            }
            return count;
        }

        /// <summary>Cheap check for rebuilt styles (RetromaEditorTheme calls it once a second); repaints when one was themed.</summary>
        public static void Tick()
        {
            if (Apply() > 0)
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public static void Restore()
        {
            foreach (Themed t in live.Values)
            {
                Put(t);
                Destroy(t);
            }
            live.Clear();
        }

        private static Themed Theme(GUIStyle style)
        {
            var t = new Themed { style = style };
            GUIStyleState[] states = States(style);
            for (int i = 0; i < states.Length; i++)
            {
                GUIStyleState s = states[i];
                t.background[i] = s.background;
                t.text[i] = s.textColor;
                s.textColor = RetromaCatalog.Retheme(s.textColor);
                Texture2D made = Recolor(s.background);
                if (made != null)
                {
                    t.made[i] = made;
                    s.background = made;
                }
            }
            return t;
        }

        // Puts the tool's own textures and colours back.
        private static void Put(Themed t)
        {
            GUIStyleState[] states = States(t.style);
            for (int i = 0; i < states.Length; i++)
            {
                if (t.made[i] != null && states[i].background == t.made[i])
                    states[i].background = t.background[i];
                states[i].textColor = t.text[i];
            }
        }

        private static bool StillOurs(Themed t)
        {
            GUIStyleState[] states = States(t.style);
            for (int i = 0; i < states.Length; i++)
                if (t.made[i] != null && states[i].background != t.made[i])
                    return false;
            return true;
        }

        private static void Destroy(Themed t)
        {
            foreach (Texture2D tex in t.made)
                if (tex != null)
                    Object.DestroyImmediate(tex);
        }

        private static GUIStyleState[] States(GUIStyle s) =>
            new[] { s.normal, s.hover, s.active, s.focused, s.onNormal, s.onHover, s.onActive, s.onFocused };

        // Only textures made in code: small, readable, not an asset and not one of Retroma's own (skin copies are themed already).
        private static Texture2D Recolor(Texture2D src)
        {
            if (src == null || EditorUtility.IsPersistent(src) || !src.isReadable || src.width * src.height > 4096
                || src.name.StartsWith("Retroma:", StringComparison.Ordinal))
                return null;
            try
            {
                Color[] px = src.GetPixels();
                bool changed = false;
                for (int i = 0; i < px.Length; i++)
                {
                    Color m = RetromaCatalog.Retheme(px[i]);
                    changed |= m != px[i];
                    px[i] = m;
                }
                if (!changed)
                    return null;
                var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false)
                {
                    name = "Retroma:tool " + src.name,
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = src.filterMode,
                    wrapMode = src.wrapMode,
                };
                tex.SetPixels(px);
                tex.Apply(false);
                return tex;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static List<FieldInfo> Fields()
        {
            if (fields != null)
                return fields;
            fields = new List<FieldInfo>();
            foreach (string name in Types)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type type = asm.GetType(name, false);
                    if (type == null)
                        continue;
                    fields.AddRange(type.GetFields(Statics).Where(f => f.FieldType == typeof(GUIStyle) && !f.IsLiteral));
                    break;
                }
            }
            return fields;
        }
    }
}
