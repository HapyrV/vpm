using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hapyr.MenuSorter
{
    /// <summary>
    /// Unity draws some menu entries from native code, with no C# method behind them. To move one, the sorter removes it and
    /// adds a copy that does the same job with Unity's own public (or, where marked, internal) helpers. Entries that cannot be
    /// rebuilt faithfully (Open, Delete, Rename, Reimport All, ...) are not listed here and always stay where they are.
    /// </summary>
    internal static class NativeMenuItems
    {
        internal sealed class Native
        {
            public string Rel;       // path below the menu root: "Shader/Unlit Shader"
            public Action Run;
            public Func<bool> Check;
            public string Shortcut = "";
        }

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static List<Native> For(string root)
        {
            var list = new List<Native>();
            try
            {
                if (root == "Assets/Create")
                    CreateMenu(list);
                else if (root == "Assets")
                    AssetsMenu(list);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Menu Sorter] built-in entries for " + root + " skipped: " + e.Message);
            }
            return list.Where(n => n.Run != null).ToList();
        }

        private static void Add(List<Native> list, string rel, Action run, Func<bool> check = null, string shortcut = "") =>
            list.Add(new Native { Rel = rel, Run = run, Check = check, Shortcut = shortcut });

        // ---------------------------------------------------------------- Assets/Create

        private static Action Asset(Func<Object> make, string file) => () => ProjectWindowUtil.CreateAsset(make(), file);

        private static Action Internal(Type type, string method)
        {
            MethodInfo m = type?.GetMethod(method, Any, null, Type.EmptyTypes, null);
            return m == null ? null : (Action)(() => m.Invoke(null, null));
        }

        private static Action Template(string file)
        {
            string path = Path.Combine(EditorApplication.applicationContentsPath, "Resources/ScriptTemplates", file);
            if (!File.Exists(path))
                return null;
            string name = Path.GetFileNameWithoutExtension(file);   // drops .txt
            name = name.Substring(name.LastIndexOf('-') + 1);
            return () => ProjectWindowUtil.CreateScriptAssetFromTemplateFile(path, name);
        }

        private static void CreateMenu(List<Native> l)
        {
            Add(l, "Shader/Standard Surface Shader", Template("83-Shader__Standard Surface Shader-NewSurfaceShader.shader.txt"));
            Add(l, "Shader/Unlit Shader", Template("84-Shader__Unlit Shader-NewUnlitShader.shader.txt"));
            Add(l, "Shader/Image Effect Shader", Template("85-Shader__Image Effect Shader-NewImageEffectShader.shader.txt"));
            Add(l, "Shader/Compute Shader", Template("90-Shader__Compute Shader-NewComputeShader.compute.txt"));
            Add(l, "Shader/Ray Tracing Shader", Template("93-Shader__Ray Tracing Shader-NewRayTracingShader.raytrace.txt"));
            Add(l, "Playables/Playable Behaviour C# Script", Template("87-Playables__Playable Behaviour C# Script-NewPlayableBehaviour.cs.txt"));
            Add(l, "Playables/Playable Asset C# Script", Template("88-Playables__Playable Asset C# Script-NewPlayableAsset.cs.txt"));
            Add(l, "Assembly Definition", Template("91-Assembly Definition-NewAssembly.asmdef.txt"));
            Add(l, "Assembly Definition Reference", Template("93-Assembly Definition Reference-NewAssemblyReference.asmref.txt"));
            Add(l, "Scene Template Pipeline", Template("202-Scene Template Pipeline-NewSceneTemplatePipeline.cs.txt"));

            Add(l, "Shader Variant Collection", Asset(() => new ShaderVariantCollection(), "NewShaderVariants.shadervariants"));
            Add(l, "Material Variant", () =>
            {
                var parent = (Material)Selection.activeObject;
                ProjectWindowUtil.CreateAsset(new Material(parent) { parent = parent }, parent.name + " Variant.mat");
            }, () => Selection.activeObject is Material && AssetDatabase.Contains(Selection.activeObject));
            Add(l, "Lens Flare", Asset(() => new Flare(), "New Lens Flare.flare"));
            Add(l, "Render Texture", Asset(() => new RenderTexture(256, 256, 24), "New Render Texture.renderTexture"));
            Add(l, "Custom Render Texture", Asset(() => new CustomRenderTexture(256, 256), "New Custom Render Texture.asset"));
            Add(l, "Lightmap Parameters", Asset(() => new LightmapParameters(), "New Lightmap Parameters.giparams"));
            Add(l, "Lighting Settings", Asset(() => new LightingSettings(), "New Lighting Settings.lighting"));
            Add(l, "Legacy/Cubemap", Asset(() => new Cubemap(64, TextureFormat.RGBA32, false), "New Cubemap.cubemap"));

            Add(l, "Animator Controller", Internal(typeof(ProjectWindowUtil), "CreateAnimatorController"));
            Add(l, "Animation", Asset(() => new AnimationClip(), "New Animation.anim"));
            Add(l, "Animator Override Controller", () =>
            {
                var o = new AnimatorOverrideController();
                if (Selection.activeObject is RuntimeAnimatorController rc && !(rc is AnimatorOverrideController))
                    o.runtimeAnimatorController = rc;
                ProjectWindowUtil.CreateAsset(o, "New Animator Override Controller.overrideController");
            });
            Add(l, "Avatar Mask", Asset(() => new AvatarMask(), "New Avatar Mask.mask"));

            Add(l, "Audio Mixer", Internal(typeof(ProjectWindowUtil), "CreateAudioMixer"));
            Add(l, "Physic Material", Asset(() => new PhysicMaterial(), "New Physic Material.physicMaterial"));
            Add(l, "Custom Font", Asset(() => new Font(), "New Font.fontsettings"));
        }

        // ---------------------------------------------------------------- Assets (the Project window right-click menu)

        private static string[] SelectedPaths() =>
            Selection.assetGUIDs.Select(AssetDatabase.GUIDToAssetPath).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToArray();

        private static bool HasSelection() => SelectedPaths().Length > 0;

        private static readonly MethodInfo ActiveFolder = typeof(ProjectWindowUtil).GetMethod("GetActiveFolderPath", Any, null, Type.EmptyTypes, null);

        // The folder the Project window shows (or the selected folder), where Unity imports new files.
        private static string TargetFolder()
        {
            string[] sel = SelectedPaths();
            if (sel.Length == 1)
                return AssetDatabase.IsValidFolder(sel[0]) ? sel[0] : Path.GetDirectoryName(sel[0]).Replace('\\', '/');
            string folder = ActiveFolder?.Invoke(null, null) as string;
            return string.IsNullOrEmpty(folder) ? "Assets" : folder;
        }

        private static void AssetsMenu(List<Native> l)
        {
            string reveal = Application.platform == RuntimePlatform.OSXEditor ? "Reveal in Finder" : "Show in Explorer";
            Add(l, reveal, () =>
            {
                string[] sel = SelectedPaths();
                if (sel.Length == 0)
                    EditorUtility.RevealInFinder(TargetFolder());
                foreach (string p in sel.Take(10))
                    EditorUtility.RevealInFinder(p);
            });

            Add(l, "Copy Path", () => EditorGUIUtility.systemCopyBuffer = string.Join("\n", SelectedPaths()),
                HasSelection, "%&c");

            Add(l, "Select Dependencies", () =>
            {
                string[] deps = AssetDatabase.GetDependencies(SelectedPaths(), true);
                Selection.objects = deps.Select(AssetDatabase.LoadMainAssetAtPath).Where(o => o != null).ToArray();
            }, HasSelection);

            Add(l, "View in Package Manager", () =>
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(SelectedPaths()[0]);
                if (info != null)
                    UnityEditor.PackageManager.UI.Window.Open(info.name);
            }, () =>
            {
                string[] sel = SelectedPaths();
                return sel.Length == 1 && UnityEditor.PackageManager.PackageInfo.FindForAssetPath(sel[0]) != null;
            });

            Add(l, "Import New Asset...", () =>
            {
                string file = EditorUtility.OpenFilePanel("Import New Asset", "", "");
                if (string.IsNullOrEmpty(file))
                    return;
                string folder = TargetFolder();
                string dest = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Path.GetFileName(file));
                File.Copy(file, dest);
                AssetDatabase.ImportAsset(dest);
                Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(dest);
            });

            Add(l, "Import Package/Custom Package...", () =>
            {
                string file = EditorUtility.OpenFilePanel("Import package", "", "unitypackage");
                if (!string.IsNullOrEmpty(file))
                    AssetDatabase.ImportPackage(file, true);
            });

            Add(l, "Export Package...", Internal(typeof(Editor).Assembly.GetType("UnityEditor.PackageExport"), "ShowExportPackage"));

            Add(l, "Refresh", () => AssetDatabase.Refresh(), null, "%r");

            Add(l, "Reimport", () =>
            {
                foreach (string p in SelectedPaths())
                    AssetDatabase.ImportAsset(p, AssetDatabase.IsValidFolder(p)
                        ? ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive
                        : ImportAssetOptions.ForceUpdate);
            }, HasSelection);
        }
    }
}
