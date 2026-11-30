using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Hapyr.FontLoader
{
    /// <summary>
    /// Brings font files into the project (Unity can only use fonts that are assets): from a .zip download, a .ttf/.otf file,
    /// or a font installed in Windows. Files are copied into the install folder and get sensible import settings (smooth
    /// hinted rendering, the family name so Unity finds real bold/italic faces, an import size that matches Unity's text).
    /// </summary>
    public static class FontInstaller
    {
        private static readonly string[] FontExtensions = { ".ttf", ".otf" };

        private static bool IsFont(string name) => FontExtensions.Contains(Path.GetExtension(name).ToLowerInvariant());

        /// <summary>Installs every .ttf/.otf inside a zip. Returns the installed fonts.</summary>
        public static List<Font> FromZip(string zipPath)
        {
            var installed = new List<Font>();
            string folder = Folder(Path.GetFileNameWithoutExtension(zipPath));
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    // Only the file name is used, never the path inside the zip, so nothing can be written outside the folder.
                    string name = Path.GetFileName(entry.FullName);
                    if (string.IsNullOrEmpty(name) || name.StartsWith("._", StringComparison.Ordinal) || !IsFont(name) || entry.Length > 64L * 1024 * 1024)
                        continue;
                    string dest = folder + "/" + Sanitize(name);
                    if (!File.Exists(dest))
                        entry.ExtractToFile(dest);
                    Font f = ImportFont(dest);
                    if (f != null)
                        installed.Add(f);
                }
            }
            if (installed.Count == 0)
                EditorUtility.DisplayDialog("Font Loader", "That zip has no .ttf or .otf font files.", "OK");
            return installed;
        }

        /// <summary>Copies one font file into the project. Returns the font, or null.</summary>
        public static Font FromFile(string file)
        {
            if (!IsFont(file))
            {
                EditorUtility.DisplayDialog("Font Loader", "Unity can use .ttf and .otf fonts. For a .zip use \"Install from .zip\".", "OK");
                return null;
            }
            string dest = Folder(null) + "/" + Sanitize(Path.GetFileName(file));
            if (!File.Exists(dest))
                File.Copy(file, dest);
            return ImportFont(dest);
        }

        private static string Folder(string sub)
        {
            string root = FontLoaderSettings.Instance.installFolder;
            if (string.IsNullOrEmpty(root) || !root.StartsWith("Assets", StringComparison.Ordinal))
                root = "Assets/Hapyr Fonts";
            string folder = string.IsNullOrEmpty(sub) ? root : root + "/" + Sanitize(sub);
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Trim().TrimEnd('.');
        }

        /// <summary>Imports a font file with Font Loader import settings and returns it.</summary>
        public static Font ImportFont(string assetPath)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            Font font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
            if (font != null)
                ConfigureImporter(font);
            return AssetDatabase.LoadAssetAtPath<Font>(assetPath);
        }

        /// <summary>Smooth hinted rendering, the family name (so Unity finds the OS bold/italic faces) and a matching import size.</summary>
        public static bool ConfigureImporter(Font font)
        {
            string path = AssetDatabase.GetAssetPath(font);
            if (!(AssetImporter.GetAtPath(path) is TrueTypeFontImporter importer))
                return false;
            string family = FamilyName(path);
            int size = FontLoader.ImportSize(font);
            bool changed = importer.fontRenderingMode != FontRenderingMode.HintedSmooth || importer.fontSize != size
                           || (family != null && (importer.fontNames == null || importer.fontNames.FirstOrDefault() != family));
            if (!changed)
                return false;
            importer.fontRenderingMode = FontRenderingMode.HintedSmooth;
            importer.fontSize = size;
            if (family != null)
                importer.fontNames = new[] { family };
            importer.SaveAndReimport();
            return true;
        }

        // ------------------------------------------------------------------ Windows fonts

        public sealed class SystemFont
        {
            public string Path, Name;
        }

        private static List<SystemFont> systemFonts;

        /// <summary>Fonts installed in Windows (for everyone and for this user), by their full name.</summary>
        public static List<SystemFont> SystemFonts()
        {
            if (systemFonts != null)
                return systemFonts;
            var dirs = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) };
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
                dirs.Add(Path.Combine(local, "Microsoft", "Windows", "Fonts"));
            var list = new List<SystemFont>();
            foreach (string dir in dirs.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
            {
                foreach (string file in Directory.GetFiles(dir))
                {
                    if (!IsFont(file))
                        continue;
                    list.Add(new SystemFont { Path = file, Name = FullName(file) ?? Path.GetFileNameWithoutExtension(file) });
                }
            }
            return systemFonts = list.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------------ the font's own name (TrueType/OpenType 'name' table)

        public static string FamilyName(string file) => ReadName(file, 16) ?? ReadName(file, 1);

        public static string FullName(string file) => ReadName(file, 4) ?? ReadName(file, 1);

        private static string ReadName(string file, int nameId)
        {
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new BinaryReader(fs))
                {
                    if (fs.Length < 12)
                        return null;
                    fs.Position = 4;
                    int tables = U16(r);
                    fs.Position = 12;
                    long nameOffset = -1;
                    for (int i = 0; i < tables && fs.Position + 16 <= fs.Length; i++)
                    {
                        string tag = Encoding.ASCII.GetString(r.ReadBytes(4));
                        r.ReadBytes(4);   // checksum
                        long offset = U32(r);
                        r.ReadBytes(4);   // length
                        if (tag == "name")
                            nameOffset = offset;
                    }
                    if (nameOffset < 0 || nameOffset + 6 > fs.Length)
                        return null;
                    fs.Position = nameOffset;
                    U16(r);
                    int count = U16(r);
                    long strings = nameOffset + U16(r);
                    string mac = null;
                    for (int i = 0; i < count; i++)
                    {
                        int platform = U16(r), encoding = U16(r), language = U16(r), id = U16(r), length = U16(r), off = U16(r);
                        if (id != nameId)
                            continue;
                        long back = fs.Position;
                        fs.Position = strings + off;
                        byte[] bytes = r.ReadBytes(length);
                        fs.Position = back;
                        if (platform == 3 && (encoding == 1 || encoding == 0) && (language == 0x409 || language == 0))
                            return Encoding.BigEndianUnicode.GetString(bytes).Trim();
                        if (platform == 3 && encoding == 1 && mac == null)
                            mac = Encoding.BigEndianUnicode.GetString(bytes).Trim();
                        else if (platform == 1 && mac == null)
                            mac = Encoding.ASCII.GetString(bytes).Trim();
                    }
                    return string.IsNullOrEmpty(mac) ? null : mac;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Cap height in em: the top of the "H" outline (TrueType glyf), which is what you see. Fonts store a cap height in their
        /// OS/2 table too, but font tools often leave a default there; it is only used when the outline cannot be read.
        /// </summary>
        public static float CapHeightEm(string file)
        {
            float outline = OutlineCapEm(file);
            return outline > 0f ? outline : Os2CapEm(file);
        }

        private static Dictionary<string, long> Tables(BinaryReader r, Stream fs)
        {
            var tables = new Dictionary<string, long>();
            fs.Position = 4;
            int count = U16(r);
            fs.Position = 12;
            for (int i = 0; i < count && fs.Position + 16 <= fs.Length; i++)
            {
                string tag = Encoding.ASCII.GetString(r.ReadBytes(4));
                r.ReadBytes(4);
                long offset = U32(r);
                r.ReadBytes(4);
                tables[tag] = offset;
            }
            return tables;
        }

        private static float OutlineCapEm(string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                    return 0f;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new BinaryReader(fs))
                {
                    if (fs.Length < 12)
                        return 0f;
                    Dictionary<string, long> t = Tables(r, fs);
                    if (!t.TryGetValue("head", out long head) || !t.TryGetValue("cmap", out long cmap) || !t.TryGetValue("loca", out long loca)
                        || !t.TryGetValue("glyf", out long glyf))
                        return 0f;
                    fs.Position = head + 18;
                    int unitsPerEm = U16(r);
                    fs.Position = head + 50;
                    int longLoca = U16(r);
                    int glyph = GlyphIndex(r, fs, cmap, 'H');
                    if (glyph <= 0 || unitsPerEm <= 0)
                        return 0f;
                    long start, end;
                    if (longLoca == 1)
                    {
                        fs.Position = loca + glyph * 4L;
                        start = U32(r);
                        end = U32(r);
                    }
                    else
                    {
                        fs.Position = loca + glyph * 2L;
                        start = U16(r) * 2L;
                        end = U16(r) * 2L;
                    }
                    if (end <= start)
                        return 0f;
                    fs.Position = glyf + start + 8;   // numberOfContours, xMin, yMin, xMax, yMax
                    int yMax = U16(r);
                    if (yMax > 32767) yMax -= 65536;
                    return yMax > 0 ? yMax / (float)unitsPerEm : 0f;
                }
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        // Glyph id of a character from a Unicode cmap subtable (format 4).
        private static int GlyphIndex(BinaryReader r, Stream fs, long cmap, char ch)
        {
            fs.Position = cmap + 2;
            int count = U16(r);
            long sub = -1;
            for (int i = 0; i < count; i++)
            {
                int platform = U16(r), encoding = U16(r);
                long offset = U32(r);
                if ((platform == 3 && (encoding == 1 || encoding == 0)) || platform == 0)
                {
                    long back = fs.Position;
                    fs.Position = cmap + offset;
                    if (U16(r) == 4)
                    {
                        sub = cmap + offset;
                        break;
                    }
                    fs.Position = back;
                }
            }
            if (sub < 0)
                return 0;
            fs.Position = sub + 6;
            int segX2 = U16(r);
            long ends = sub + 14, starts = ends + segX2 + 2, deltas = starts + segX2, ranges = deltas + segX2;
            for (int s = 0; s < segX2 / 2; s++)
            {
                fs.Position = ends + s * 2;
                int endCode = U16(r);
                if (endCode < ch)
                    continue;
                fs.Position = starts + s * 2;
                int startCode = U16(r);
                if (startCode > ch)
                    return 0;
                fs.Position = deltas + s * 2;
                int delta = U16(r);
                fs.Position = ranges + s * 2;
                int range = U16(r);
                if (range == 0)
                    return (ch + delta) & 0xFFFF;
                fs.Position = ranges + s * 2 + range + (ch - startCode) * 2;
                int g = U16(r);
                return g == 0 ? 0 : (g + delta) & 0xFFFF;
            }
            return 0;
        }

        private static float Os2CapEm(string file)
        {
            try
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                    return 0f;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new BinaryReader(fs))
                {
                    if (fs.Length < 12)
                        return 0f;
                    fs.Position = 4;
                    int tables = U16(r);
                    fs.Position = 12;
                    long head = -1, os2 = -1;
                    for (int i = 0; i < tables && fs.Position + 16 <= fs.Length; i++)
                    {
                        string tag = Encoding.ASCII.GetString(r.ReadBytes(4));
                        r.ReadBytes(4);
                        long offset = U32(r);
                        r.ReadBytes(4);
                        if (tag == "head") head = offset;
                        else if (tag == "OS/2") os2 = offset;
                    }
                    if (head < 0 || os2 < 0 || os2 + 90 > fs.Length)
                        return 0f;
                    fs.Position = head + 18;
                    int unitsPerEm = U16(r);
                    fs.Position = os2;
                    int version = U16(r);
                    if (version < 2 || unitsPerEm <= 0)
                        return 0f;
                    fs.Position = os2 + 88;
                    int cap = U16(r);
                    if (cap > 32767) cap -= 65536;
                    return cap > 0 ? cap / (float)unitsPerEm : 0f;
                }
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        private static int U16(BinaryReader r)
        {
            byte[] b = r.ReadBytes(2);
            return b.Length < 2 ? 0 : (b[0] << 8) | b[1];
        }

        private static long U32(BinaryReader r)
        {
            byte[] b = r.ReadBytes(4);
            return b.Length < 4 ? 0 : ((long)b[0] << 24) | ((long)b[1] << 16) | ((long)b[2] << 8) | b[3];
        }
    }

    /// <summary>Searchable list of the fonts installed in Windows; picking one copies it into the project.</summary>
    internal sealed class SystemFontPicker : EditorWindow
    {
        private string search = "";
        private Vector2 scroll;
        private Action<Font> picked;

        public static void Show(Action<Font> onPicked)
        {
            var w = CreateInstance<SystemFontPicker>();
            w.titleContent = new GUIContent("Install a Windows font");
            w.picked = onPicked;
            w.minSize = new Vector2(360, 420);
            w.ShowUtility();
        }

        private List<FontInstaller.SystemFont> shown;
        private string shownFor;

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Pick a font installed in Windows. It is copied into " + FontLoaderSettings.Instance.installFolder + ".", EditorStyles.wordWrappedMiniLabel);
            GUI.SetNextControlName("search");
            search = EditorGUILayout.TextField("Search", search);
            if (Event.current.type == EventType.Repaint && string.IsNullOrEmpty(GUI.GetNameOfFocusedControl()))
                EditorGUI.FocusTextInControl("search");
            if (shown == null || shownFor != search)
            {
                shownFor = search;
                shown = FontInstaller.SystemFonts().Where(f => string.IsNullOrEmpty(search)
                                                               || f.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                                                               || Path.GetFileName(f.Path).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            }
            EditorGUILayout.LabelField(shown.Count + " fonts", EditorStyles.miniLabel);

            // Only the rows in view are drawn: Windows often has a thousand fonts or more.
            float row = EditorGUIUtility.singleLineHeight + 2f;
            Rect view = GUILayoutUtility.GetRect(10f, 100000f, 10f, 100000f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            var content = new Rect(0f, 0f, view.width - 16f, shown.Count * row);
            scroll = GUI.BeginScrollView(view, scroll, content);
            int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / row));
            int last = Mathf.Min(shown.Count, first + Mathf.CeilToInt(view.height / row) + 1);
            FontInstaller.SystemFont chosen = null;
            for (int i = first; i < last; i++)
            {
                FontInstaller.SystemFont f = shown[i];
                if (GUI.Button(new Rect(4f, i * row, content.width - 4f, row), new GUIContent(f.Name, f.Path), EditorStyles.label))
                    chosen = f;
            }
            GUI.EndScrollView();
            if (chosen == null)
                return;
            Font font = FontInstaller.FromFile(chosen.Path);
            Close();
            // After a script reload the callback is gone (it is not serialised): fall back to the usual "use it?" question.
            if (font != null)
                (picked ?? (x => FontLoaderMenu.Offer(x, 1)))(font);
            GUIUtility.ExitGUI();
        }
    }
}
