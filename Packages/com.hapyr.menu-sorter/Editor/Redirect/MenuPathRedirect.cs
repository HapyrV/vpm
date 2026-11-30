#if HAPYR_HARMONY
using System;
using HarmonyLib;
using UnityEditor;
using UnityEngine;

namespace Hapyr.MenuSorter
{
    /// <summary>
    /// Some tools open menu entries by path (EditorApplication.ExecuteMenuItem("Tools/X/Open")). After the sorter moved
    /// "Tools/X" into a group that path no longer exists, so this prefix swaps in the entry's new path. Only active while the
    /// old path is missing and the setting "Redirect old menu paths" is on. Uses the Harmony copy the VRChat SDK ships;
    /// without it this file is not compiled and nothing is patched.
    /// </summary>
    [InitializeOnLoad]
    internal static class MenuPathRedirect
    {
        private const string Id = "com.hapyr.menu-sorter.redirect";
        private static Harmony harmony;

        static MenuPathRedirect()
        {
            try
            {
                var target = typeof(EditorApplication).GetMethod(nameof(EditorApplication.ExecuteMenuItem), new[] { typeof(string) });
                if (target == null || target.GetMethodBody() == null)
                    return;
                harmony = new Harmony(Id);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(MenuPathRedirect), nameof(Prefix)));
                AssemblyReloadEvents.beforeAssemblyReload += () =>
                {
                    try { harmony?.UnpatchAll(Id); }
                    catch { }
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Menu Sorter] old-path redirect not available: " + e.Message);
            }
        }

        private static void Prefix(ref string menuItemPath)
        {
            try
            {
                string to = MenuSorter.Redirect(menuItemPath);
                if (to != null)
                    menuItemPath = to;
            }
            catch
            {
                // never break the original call
            }
        }

        internal static bool Active => harmony != null;
    }
}
#endif
