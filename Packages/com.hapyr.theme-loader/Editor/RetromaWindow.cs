using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Windows only: themes the title bars of the editor's top-level windows (the main window and floating windows).
    ///  - Dark title bar: DWM immersive dark mode (Windows 10 2004+ and 11).
    ///  - Title bar colours: DWM caption, caption text and border colours. These attributes exist on Windows 11 only
    ///    (build 22000+); Windows 10 answers E_INVALIDARG, after which they are not tried again this session.
    /// Both are plain DWM window attributes: no window procedure is replaced and nothing calls back into C#. Restore() undoes them.
    ///
    /// Tried and left out (Windows 10, 2026-11-24):
    ///  - The native menu bar: a SetMenuInfo background brush is ignored while a visual style draws the bar, and
    ///    SetWindowTheme on the main window (to get an unthemed, brush-coloured bar) also swaps the DWM title bar for a
    ///    classic frame that does not come back until the window is recreated. Painting the bar ourselves needs a replaced
    ///    window procedure, which a script reload would leave pointing at unloaded code.
    ///  - Whole-window transparency: a layered window stops Unity's DirectX 11 swap chain from reaching the screen.
    /// </summary>
    public static class RetromaWindow
    {
        private const string ContainerClass = "UnityContainerWndClass";
        private const int DwmUseImmersiveDarkMode = 20;
        private const int DwmBorderColor = 34, DwmCaptionColor = 35, DwmTextColor = 36;
        private const int DwmColorDefault = unchecked((int)0xFFFFFFFF);
        private const int EInvalidArg = unchecked((int)0x80070057);

        private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private static bool active;
        private static double nextScan;
        private static readonly uint ProcessId = CurrentProcessId();

        private static uint CurrentProcessId()
        {
            using (System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess())
                return (uint)p.Id;
        }

        // Windows already styled with the current colours; the 3 s pass only touches new ones (floating windows).
        private static readonly HashSet<IntPtr> styled = new HashSet<IntPtr>();
        private static int styledVersion = -1;

        /// <summary>False once Windows has refused the caption colour attribute (Windows 10).</summary>
        public static bool TitleBarColoursSupported { get; private set; } = true;

        /// <summary>The title bar colour on Windows 11: the theme's bar colour.</summary>
        public static Color BarColor => RetromaPalette.Chrome;

        private static bool IsWindows => Application.platform == RuntimePlatform.WindowsEditor;

        public static void Apply() => Apply(true);

        private static void Apply(bool all)
        {
            if (!IsWindows)
                return;
            active = true;
            if (all || styledVersion != RetromaPalette.Version)
                styled.Clear();
            styledVersion = RetromaPalette.Version;
            ForEachEditorWindow(hwnd =>
            {
                if (!styled.Add(hwnd))
                    return;
                if (ThemeSettings.DarkTitleBar)
                    SetDark(hwnd, 1);
                if (ThemeSettings.TitleBarColours && TitleBarColoursSupported)
                    SetTitleColours(hwnd, true);
            });
        }

        public static void Restore()
        {
            if (!IsWindows)
                return;
            active = false;
            styled.Clear();
            ForEachEditorWindow(hwnd =>
            {
                SetDark(hwnd, 0);
                if (TitleBarColoursSupported)
                    SetTitleColours(hwnd, false);
            });
        }

        /// <summary>Puts the windows back, then applies what the settings ask for (after a settings change).</summary>
        public static void Reapply()
        {
            if (!IsWindows)
                return;
            Restore();
            if (RetromaEditorTheme.Enabled)
                Apply();
        }

        /// <summary>Picks up windows opened since the last pass (floating windows) and a changed accent.</summary>
        public static void Tick()
        {
            if (!active || EditorApplication.timeSinceStartup < nextScan)
                return;
            nextScan = EditorApplication.timeSinceStartup + 3.0;
            Apply(false);
        }

        private static void SetDark(IntPtr hwnd, int value) => DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, sizeof(int));

        private static void SetTitleColours(IntPtr hwnd, bool on)
        {
            int caption = on ? ColorRef(BarColor) : DwmColorDefault;
            if (DwmSetWindowAttribute(hwnd, DwmCaptionColor, ref caption, sizeof(int)) == EInvalidArg)
            {
                TitleBarColoursSupported = false;   // Windows 10: the attribute does not exist
                return;
            }
            int text = on ? ColorRef(RetromaPalette.Text) : DwmColorDefault;
            int border = on ? ColorRef(RetromaPalette.Accent) : DwmColorDefault;
            DwmSetWindowAttribute(hwnd, DwmTextColor, ref text, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmBorderColor, ref border, sizeof(int));
        }

        // COLORREF: 0x00BBGGRR.
        private static int ColorRef(Color c)
        {
            Color32 k = c;
            return k.r | (k.g << 8) | (k.b << 16);
        }

        private static void ForEachEditorWindow(Action<IntPtr> action)
        {
            uint self = ProcessId;
            var found = new List<IntPtr>();
            var name = new StringBuilder(64);
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == self && IsWindowVisible(hwnd))
                {
                    name.Length = 0;
                    GetClassName(hwnd, name, name.Capacity);
                    if (name.ToString() == ContainerClass)
                        found.Add(hwnd);
                }
                return true;
            }, IntPtr.Zero);
            foreach (IntPtr hwnd in found)
            {
                try
                {
                    action(hwnd);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Theme Loader] window style failed: " + e.Message);
                }
            }
        }
    }
}
