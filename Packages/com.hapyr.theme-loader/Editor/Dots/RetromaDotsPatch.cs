#if HAPYR_HARMONY
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// After Unity draws the big flat background of a window or panel (window, Hierarchy list, Project area...), the dot tile
    /// is drawn over it. Harmony is the copy the VRChat SDK ships. Safety:
    ///  - only while the theme and "Dotted backgrounds" are on; undone when either is switched off and before every script reload;
    ///  - the patch only draws a texture after Unity's own draw call and swallows every exception it could raise;
    ///  - a guard flag is set while patching; if the editor ever dies in the middle of it, the next start does NOT patch again
    ///    (so a bad patch can never trap the editor in a crash loop).
    /// </summary>
    internal static class RetromaDotsPatch
    {
        private const string Id = "hapyr.retroma.detour";
        private const string GuardKey = "Hapyr.Retroma.DetourGuard";

        // GUIStyle names Unity uses for the big flat surfaces (found with a draw probe, 2022.3).
        private static readonly HashSet<string> Surfaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TabWindowBackground", "ScrollViewAlt", "ProjectBrowserIconAreaBg", "scrollview",
        };

        private static Harmony harmony;
        private static bool drawing;

        [InitializeOnLoadMethod]
        private static void Register()
        {
            RetromaDots.Patcher = (Apply, Remove, () => harmony != null);
            AssemblyReloadEvents.beforeAssemblyReload += Remove;
        }

        private static void Apply()
        {
            Remove();
            if (EditorPrefs.GetBool(GuardKey, false))
            {
                EditorPrefs.DeleteKey(GuardKey);
                Debug.LogWarning("[Theme Loader] The editor stopped while the dots patch was being applied last time; dots stay off. Switch \"Dotted backgrounds\" on again to retry.");
                ThemeSettings.Dots = false;
                return;
            }

            EditorPrefs.SetBool(GuardKey, true);
            try
            {
                harmony = new Harmony(Id);
                int patched = 0;
                foreach (MethodBase m in AccessTools.GetDeclaredMethods(typeof(GUIStyle)))
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (m.Name != "Draw" || p.Length == 0 || p[0].ParameterType != typeof(Rect) || p[0].Name != "position")
                        continue;
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(RetromaDotsPatch), nameof(DrawPostfix)));
                    patched++;
                }
                if (ThemeSettings.Log)
                    Debug.Log("[Theme Loader] dots patch on " + patched + " GUIStyle.Draw overloads");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Theme Loader] dots patch failed: " + e.Message);
                Remove();
            }
            finally
            {
                EditorPrefs.DeleteKey(GuardKey);
            }
        }

        private static void Remove()
        {
            if (harmony == null)
                return;
            try
            {
                harmony.UnpatchAll(Id);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Theme Loader] Unpatch: " + e.Message);
            }
            harmony = null;
        }

        // Runs after every GUIStyle.Draw(Rect position, ...). Cheap checks first: almost every call is a small control.
        private static void DrawPostfix(GUIStyle __instance, Rect position)
        {
            if (drawing || position.width < 120f || position.height < 120f)
                return;
            try
            {
                Event e = Event.current;
                if (e == null || e.type != EventType.Repaint || __instance == null || !Surfaces.Contains(__instance.name ?? string.Empty))
                    return;
                drawing = true;
                GUI.DrawTextureWithTexCoords(position, RetromaDots.Texture(), new Rect(0f, 0f, position.width / RetromaDots.Tile, position.height / RetromaDots.Tile), true);
            }
            catch (Exception)
            {
                // drawing a background decoration must never break the editor's own GUI
            }
            finally
            {
                drawing = false;
            }
        }
    }
}
#endif
