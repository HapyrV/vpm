using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hapyr.FontLoader
{
    /// <summary>
    /// "Regular instead of bold" for every IMGUI style, including the ones other tools make themselves.
    /// Unity draws bold text in a font without a bold face by thickening each glyph, which at editor sizes runs the letters into
    /// each other. A font whose file says it is bold is never thickened. So, while the setting is on, the editor gets a copy of
    /// each chosen font with only the bold flags set (OS/2 weight + fsSelection, head macStyle); its glyphs are the regular ones.
    /// Regular text looks the same, and bold text from any tool now shows the clean regular letters. Copies live in
    /// "&lt;install folder&gt;/Regular as Bold" and are made again when the source font changes.
    /// </summary>
    public static class FontFaces
    {
        public const string FolderName = "Regular as Bold";

        private static readonly Dictionary<string, Font> Made = new Dictionary<string, Font>();

        /// <summary>The font the editor should draw with: the bold-flagged copy while "Regular instead of bold" is on.</summary>
        public static Font ForEditor(Font font)
        {
            FontLoaderSettings s = FontLoaderSettings.Instance;
            if (font == null || !s.regularInsteadOfBold || !font.dynamic)
                return font;
            string source = AssetDatabase.GetAssetPath(font);
            if (string.IsNullOrEmpty(source) || !File.Exists(source))
                return font;
            string key = source + "|" + File.GetLastWriteTimeUtc(source).Ticks;
            if (Made.TryGetValue(key, out Font made) && made != null)
                return made;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                return font;   // the next Apply makes it
            made = Make(font, source, s.installFolder);
            if (made != null)
                Made[key] = made;
            return made ?? font;
        }

        /// <summary>True for the copies this class makes (they are not offered as fonts of their own).</summary>
        public static bool IsCopy(string assetPath) =>
            !string.IsNullOrEmpty(assetPath) && assetPath.Replace('\\', '/').Contains("/" + FolderName + "/");

        private static Font Make(Font font, string source, string folder)
        {
            try
            {
                if (IsCopy(source))
                    return font;
                byte[] data = File.ReadAllBytes(source);
                if (!SetBold(data, out bool alreadyBold))
                    return font;   // a collection or a file this cannot read: leave it as it is
                if (alreadyBold)
                    return font;   // a real bold face: nothing is thickened anyway
                if (string.IsNullOrEmpty(folder) || !folder.Replace('\\', '/').StartsWith("Assets", StringComparison.Ordinal))
                    folder = "Assets/Hapyr Fonts";
                string dir = folder.TrimEnd('/', '\\') + "/" + FolderName;
                string path = dir + "/" + Path.GetFileName(source);
                bool write = !File.Exists(path) || !Same(File.ReadAllBytes(path), data);
                if (write)
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(path, data);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                }
                Font copy = AssetDatabase.LoadAssetAtPath<Font>(path);
                if (copy == null)
                    return font;
                FontInstaller.ConfigureImporter(copy);
                return AssetDatabase.LoadAssetAtPath<Font>(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] could not make the regular-as-bold copy of " + font.name + ": " + e.Message);
                return font;
            }
        }

        // Sets the bold flags of a TrueType/OpenType file in place (fixed-size fields, so nothing moves). False if the tables
        // are not found. Table checksums are not updated: font engines do not check them.
        private static bool SetBold(byte[] b, out bool alreadyBold)
        {
            alreadyBold = false;
            if (b.Length < 12)
                return false;
            uint tag0 = U32(b, 0);
            if (tag0 != 0x00010000 && tag0 != 0x4F54544F)   // TrueType or 'OTTO' (not 'ttcf' collections)
                return false;
            int count = U16(b, 4);
            int os2 = -1, head = -1;
            for (int i = 0; i < count; i++)
            {
                int rec = 12 + 16 * i;
                if (rec + 16 > b.Length)
                    return false;
                string tag = System.Text.Encoding.ASCII.GetString(b, rec, 4);
                int offset = (int)U32(b, rec + 8);
                if (tag == "OS/2") os2 = offset;
                else if (tag == "head") head = offset;
            }
            if (os2 < 0 || head < 0 || os2 + 64 > b.Length || head + 46 > b.Length)
                return false;
            int fsSelection = U16(b, os2 + 62);
            int macStyle = U16(b, head + 44);
            alreadyBold = (fsSelection & 0x20) != 0 || (macStyle & 1) != 0;
            if (alreadyBold)
                return true;
            Put16(b, os2 + 4, Math.Max(700, U16(b, os2 + 4)));        // usWeightClass
            Put16(b, os2 + 62, (fsSelection | 0x20) & ~0x40);          // BOLD on, REGULAR off
            Put16(b, head + 44, macStyle | 1);                          // macStyle bold
            return true;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        private static int U16(byte[] b, int o) => (b[o] << 8) | b[o + 1];
        private static uint U32(byte[] b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

        private static void Put16(byte[] b, int o, int v)
        {
            b[o] = (byte)(v >> 8);
            b[o + 1] = (byte)v;
        }
    }
}
