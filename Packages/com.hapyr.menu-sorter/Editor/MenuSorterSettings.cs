using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Hapyr.MenuSorter
{
    /// <summary>One submenu the sorter creates. A name with "/" makes a nested submenu ("Clothing/Outfit Retargeting").</summary>
    [Serializable]
    public class MenuGroup
    {
        public string name = "New group";
        public bool separatorBefore;
        /// <summary>Top-level entry names moved into this group, in the order they are listed.</summary>
        public List<string> members = new List<string>();

        public MenuGroup() { }
        public MenuGroup(string name, params string[] members) { this.name = name; this.members = members.ToList(); }
        public MenuGroup Sep() { separatorBefore = true; return this; }
    }

    /// <summary>How one menu ("Tools", "GameObject", "Assets", "Assets/Create", ...) is sorted.</summary>
    [Serializable]
    public class MenuRule
    {
        public string root = "Tools";
        public bool enabled = true;
        /// <summary>Top-level entries that always stay where they are.</summary>
        public List<string> keep = new List<string>();
        public List<MenuGroup> groups = new List<MenuGroup>();
        /// <summary>Group that receives entries no group lists. Empty: unlisted entries stay where they are.</summary>
        public string otherGroup = "";
        /// <summary>Menus in the top bar (next to File, Edit...) that are moved into this menu first. Used by Tools.</summary>
        public List<string> pullIn = new List<string>();
        /// <summary>Menu priority of the first group. Unity draws a separator where priorities jump by more than 10.</summary>
        public int basePriority = 100;

        public MenuGroup Group(string name) => groups.FirstOrDefault(g => string.Equals(g.name, name, StringComparison.OrdinalIgnoreCase));
    }

    [Serializable]
    public class MenuSorterSettings
    {
        public int version = 1;
        public bool enabled = true;
        /// <summary>Patch EditorApplication.ExecuteMenuItem so tools that open a moved entry by its old path still work (needs Harmony).</summary>
        public bool redirectOldPaths = true;
        public bool logChanges;
        public List<MenuRule> menus = new List<MenuRule>();

        public MenuRule Rule(string root) => menus.FirstOrDefault(r => r.root == root);

        // ---- storage: ProjectSettings/Packages/com.hapyr.menu-sorter/Settings.json (per project, can be shared) ----

        public const string FilePath = "ProjectSettings/Packages/com.hapyr.menu-sorter/Settings.json";
        private static MenuSorterSettings instance;

        public static MenuSorterSettings Instance
        {
            get
            {
                if (instance == null)
                    instance = Load();
                return instance;
            }
        }

        public static MenuSorterSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonUtility.FromJson<MenuSorterSettings>(File.ReadAllText(FilePath));
                    if (s != null && s.menus != null)
                        return s.Upgrade();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Menu Sorter] Settings.json could not be read, using the defaults: " + e.Message);
            }
            return MenuSorterDefaults.Create();
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            instance = this;
        }

        public static void Replace(MenuSorterSettings s)
        {
            instance = s;
            s.Save();
        }

        public string ToJson() => JsonUtility.ToJson(this, true);

        public static MenuSorterSettings FromJson(string json) => JsonUtility.FromJson<MenuSorterSettings>(json)?.Upgrade();

        // Fills in menus that a newer version knows about but this file does not.
        private MenuSorterSettings Upgrade()
        {
            foreach (MenuRule d in MenuSorterDefaults.Create().menus)
                if (Rule(d.root) == null)
                    menus.Add(d);
            foreach (MenuRule r in menus)
            {
                r.keep = r.keep ?? new List<string>();
                r.groups = r.groups ?? new List<MenuGroup>();
                r.pullIn = r.pullIn ?? new List<string>();
                r.otherGroup = r.otherGroup ?? "";
                foreach (MenuGroup g in r.groups)
                    g.members = g.members ?? new List<string>();
            }
            return this;
        }
    }

    /// <summary>Defaults for a VRChat avatar project. Anything not listed lands in the menu's "other" group.</summary>
    public static class MenuSorterDefaults
    {
        public static MenuSorterSettings Create() => new MenuSorterSettings
        {
            menus = new List<MenuRule> { Tools(), GameObject(), Assets(), CreateMenu(), Window(), Help() },
        };

        public static MenuRule ForRoot(string root) => Create().Rule(root);

        public static MenuRule Tools() => new MenuRule
        {
            root = "Tools",
            basePriority = 100,
            otherGroup = "Unsorted",
            keep = { "Hapyr" },
            pullIn =
            {
                "Poi", "Thry", "FaceEmo", "IM Facial", "TriturboFT", "bHapticsOSC", "VRLabs", "Honda Bike", "Hirabiki",
                "VRCMultiUploader", "LastationVRChat", "Dismay Custom", "An-Labo", "UniGLTF", "VRM0", "BluWizard LABS",
            },
            groups =
            {
                new MenuGroup("Avatar Setup", "Modular Avatar", "VRCFury", "NDM Framework", "Pumkin", "Nanochip", "GoGoLoco",
                    "BlendShare", "VRCBreeze", "bHapticsOSC", "VRLabs", "Honda Bike"),
                new MenuGroup("Clothing and Outfits", "Hash", "An-Labo"),
                new MenuGroup("Clothing and Outfits/Outfit Retargeting System", "MochiFitter", "Avatar Data Exporter",
                    "Config Generator", "Skinned Mesh Bone Viewer"),
                new MenuGroup("Clothing and Outfits/Fade Out System", "FOSi Animation Editor", "FOSi Material Tuner"),
                new MenuGroup("Shaders and Materials", "Poi", "Thry", "Poiyomi Duplicate Fix", "UnlitWF", "KRT Material Tools",
                    "Material Render Mode Converter", "Hand Stopper", "Light Limit Changer"),
                new MenuGroup("Optimize and Quest", "Avatar Optimizer", "d4rkpl4y3r", "VRCQuestTools", "RQIConverter",
                    "lilAvatarUtils", "Meshia Mesh Simplification"),
                new MenuGroup("Test and Upload", "Gesture Manager Emulator", "Upload Profiler", "VRCMultiUploader"),
                new MenuGroup("Photography", "VRCLens Custom", "Hirabiki", "VirtualLens2"),
                new MenuGroup("Menus and Animation", "Menu Router", "FaceEmo", "IM Facial", "TriturboFT"),
                new MenuGroup("Adult (SPS)", "Wholesome", "LastationVRChat", "Dismay Custom"),
                new MenuGroup("Utilities and Debug", "anatawa12 gists", "anatawa12's gist selector", "Export Avatar Hierarchy",
                    "AutoSave", "Demigiant", "Reorganize to Vanilla", "Reorganize to Asset", "Reorganize to Dirs", "UniGLTF",
                    "VRM0", "BluWizard LABS"),
                new MenuGroup("Unsorted"),
            },
        };

        public static MenuRule GameObject() => new MenuRule
        {
            root = "GameObject",
            basePriority = 20,
            groups =
            {
                new MenuGroup("Avatar Tools", "Modular Avatar", "VRCFury", "NDM Framework", "Nanochip", "wataameya", "Hand Stopper",
                    "VirtualLens2", "VRCBreeze"),
                new MenuGroup("Optimize", "Avatar Optimizer", "Meshia Mesh Simplification", "VRCQuestTools"),
                new MenuGroup("Shaders and Materials", "lilToon", "Poiyomi", "Thry", "UnlitWF Shader", "KRT Material Tools",
                    "Light Limit Changer"),
                new MenuGroup("Unity Objects", "3D Object", "2D Object", "Effects", "Light", "Audio", "Video", "UI", "UI Toolkit",
                    "XR", "Camera", "Light Volume", "Point Light Volume", "Demigiant"),
            },
        };

        public static MenuRule Assets() => new MenuRule
        {
            root = "Assets",
            basePriority = 61,
            otherGroup = "Other",
            keep = { "Create", "Open", "Delete", "Rename", "Open Scene Additive", "Reimport All", "Extract From Prefab",
                     "Generate Lighting", "Properties...", "Reveal in Finder" },
            groups =
            {
                new MenuGroup("Locate", "Show in Explorer", "Copy Path", "Find References In Scene", "Find References In Project",
                    "Select Dependencies", "View in Package Manager"),
                new MenuGroup("Import and Export", "Import New Asset...", "Import Package", "Export Package...",
                    "Export VPM as UnityPackage"),
                new MenuGroup("Refresh and Reimport", "Refresh", "Reimport", "View in Import Activity Window"),
                new MenuGroup("Shaders and Materials", "lilToon", "Poiyomi", "Thry", "UnlitWF Material Tools", "KRT Material Tools").Sep(),
                new MenuGroup("Avatar Tools", "Modular Avatar", "VRChat Utilities"),
                new MenuGroup("Developer", "Open C# Project", "Update UXML Schema", "Seed XR Input Bindings"),
                new MenuGroup("Other"),
            },
        };

        public static MenuRule CreateMenu() => new MenuRule
        {
            root = "Assets/Create",
            basePriority = 1000,
            otherGroup = "Other",
            keep = { "Folder", "C# Script", "Scene", "Prefab", "Prefab Variant", "Material", "Poiyomi Material" },
            groups =
            {
                new MenuGroup("Avatar Tools", "VRChat", "MochiFitter", "wataameya", "TriturboFT", "Pumkin", "Ikeiwa",
                    "FaceEmo_EmoteOverrideExample", "Modular Avatar", "VRCFury"),
                new MenuGroup("Optimize", "Avatar Optimizer", "Avatar Compressor", "VRCQuestTools"),
                new MenuGroup("Shaders and Materials", "Material Variant", "Shader", "Shader Variant Collection", "Poi",
                    "KRT Material Tools", "lilToon"),
                new MenuGroup("Animation and Timeline", "Animator Controller", "Animator Override Controller", "Animation",
                    "BlendTree", "Avatar Mask", "Timeline", "Signal").Sep(),
                new MenuGroup("Rendering", "Render Texture", "Custom Render Texture", "Lighting Settings", "Lightmap Parameters",
                    "Lens Flare", "Post-processing Profile", "Legacy", "Rendering"),
                new MenuGroup("Scripting", "Assembly Definition", "Assembly Definition Reference", "Playables", "Testing"),
                new MenuGroup("Scene Templates", "Scene Template", "Scene Template From Scene", "Scene Template Pipeline"),
                new MenuGroup("UI and Text", "TextMeshPro", "Text", "UI Toolkit", "GUI Skin", "Custom Font"),
                new MenuGroup("Physics and Audio", "Physic Material", "2D", "Audio Mixer"),
                new MenuGroup("Other"),
            },
        };

        // Unity's own Window entries stay; anything an add-on puts in Window goes to "Add-ons".
        public static MenuRule Window() => new MenuRule
        {
            root = "Window",
            basePriority = 5000,
            otherGroup = "Add-ons",
            keep = { "Panels", "Next Window", "Previous Window", "Layouts", "General", "Rendering", "Animation", "Audio",
                     "Sequencing", "Analysis", "Asset Management", "Search", "Asset Store", "Package Manager", "Text",
                     "TextMeshPro", "UI Toolkit", "2D", "AI", "Visual Scripting", "XR", "Collaborate", "Plastic SCM",
                     "Unity Version Control", "Services", "Terrain", "Probuilder", "ProBuilder" },
            groups = { new MenuGroup("Add-ons") },
        };

        public static MenuRule Help() => new MenuRule
        {
            root = "Help",
            basePriority = 5000,
            otherGroup = "Add-ons",
            keep = { "About Unity", "Unity Manual", "Scripting Reference", "Unity Learn", "Unity Services", "Unity Forum",
                     "Unity Discussions", "Unity Feedback", "Check for Updates", "Download Beta...", "Manage License",
                     "Release Notes", "Software Licenses", "Package Manager Licenses", "Report a Bug...",
                     "Reset Packages to defaults", "Troubleshoot Issue..." },
            groups = { new MenuGroup("Add-ons") },
        };
    }
}
