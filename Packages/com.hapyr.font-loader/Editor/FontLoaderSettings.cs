using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hapyr.FontLoader
{
    /// <summary>
    /// Font Loader settings, per user and per project (UserSettings/HapyrFontLoader.json: not shared through version control,
    /// since the fonts are a personal choice). Fonts are referenced by asset GUID.
    /// </summary>
    [Serializable]
    public class FontLoaderSettings
    {
        public bool enabled;
        public string bodyFont = "";
        public string headingFont = "";
        /// <summary>IMGUI text of this size and up uses the heading font.</summary>
        public int headingFromSize = 16;
        /// <summary>Scale explicit sizes so capital letters are as tall as with Unity's font (Inter).</summary>
        public bool autoScale = true;
        public float manualScale = 1f;
        /// <summary>Base text size of UI Toolkit windows, 0 = automatic (Unity's 12 px, scaled).</summary>
        public int toolkitSize;
        /// <summary>Most custom fonts have no bold face and Unity fakes one by smearing glyphs; use the regular face instead.</summary>
        public bool regularInsteadOfBold = true;
        public string installFolder = "Assets/Hapyr Fonts";

        public Font Body => Load(bodyFont);
        public Font Heading => Load(headingFont) ?? Body;

        private static Font Load(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<Font>(path);
        }

        public static string Guid(Font f) => f == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(f));

        // ---- storage

        public const string FilePath = "UserSettings/HapyrFontLoader.json";
        private static FontLoaderSettings instance;

        public static FontLoaderSettings Instance => instance ?? (instance = Load());

        private static FontLoaderSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonUtility.FromJson<FontLoaderSettings>(File.ReadAllText(FilePath)) ?? new FontLoaderSettings();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] " + FilePath + " could not be read: " + e.Message);
            }
            return new FontLoaderSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            instance = this;
        }
    }
}
