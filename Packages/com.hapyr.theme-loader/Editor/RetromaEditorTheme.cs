using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Project-wide switch (Tools > Hapyr > Theme Loader > Theme the Whole Editor). When on:
    ///  - RetromaCatalog recolours Unity's style catalog (window, tab bar, toolbar, Hierarchy / Project / Console backgrounds,
    ///    text and selection colours); RetromaSkin recolours the textured parts of the dark skins;
    ///    RetromaSheets recolours Unity's UI Toolkit "Dark" style sheets (main toolbar, Scene view toolbar and overlays, tab bars);
    ///  - RetromaDots draws the dotted pattern over the big surfaces, RetromaWindow sets the dark title bar;
    ///  - every view with a UI Toolkit tree (editor windows, dock areas, the main toolbar and status bar) gets RetromaVars.uss +
    ///    RetromaEditor.uss (Package Manager, the VRChat SDK panel, Scene view overlays, your own windows), re-checked when the
    ///    window layout changes (checked once a second) and every 20 s, so new windows are picked up.
    /// The Windows title bar and the menu bar belong to Windows and are not themed. The setting is remembered per project.
    /// </summary>
    [InitializeOnLoad]
    public static class RetromaEditorTheme
    {
        public const string MenuRoot = "Tools/Hapyr/Theme Loader";
        public const string MenuPath = MenuRoot + "/Theme the Whole Editor";

        private const string Marker = "rtm-editor";

        private static bool enabled;
        private static double nextScan;

        static RetromaEditorTheme()
        {
            enabled = ThemeSettings.Enabled;
            EditorApplication.update += Tick;
            // Tool sheets (Poiyomi/Thry) load when the first material is shown, without any layout change: check soon after
            // selecting something with materials, until one has been seen (at most every 30 s).
            Selection.selectionChanged += () =>
            {
                double now = EditorApplication.timeSinceStartup;
                if (!enabled || !ThemeSettings.PartToolkit || RetromaSheets.HasThry || now < nextMaterialCheck)
                    return;
                if (Selection.activeObject is Material || (Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInChildren<Renderer>(true) != null))
                {
                    nextMaterialCheck = now + 30.0;
                    sheetCheckAt = now + 1.0;
                }
            };
            RetromaPalette.Changed += () =>
            {
                if (!enabled)
                    return;
                if (ThemeSettings.PartCatalog)
                {
                    RetromaCatalog.ScheduleApply();
                    RetromaStatics.Apply();
                }
                if (ThemeSettings.PartSkin)
                {
                    RetromaSkin.ScheduleApply();
                    RetromaToolStyles.Restore();
                    RetromaToolStyles.Apply();
                }
                if (ThemeSettings.PartToolkit) RetromaSheets.ScheduleApply();
            };
            // The Font Loader refreshes Unity's skin when it swaps fonts; the skin's textures are recoloured again after that.
            EventInfo fontsRefreshed = Type.GetType("Hapyr.FontLoader.FontLoader, Hapyr.FontLoader.Editor")?.GetEvent("SkinRefreshed");
            if (fontsRefreshed != null)
                fontsRefreshed.AddEventHandler(null, (Action)(() =>
                {
                    if (enabled && ThemeSettings.PartSkin)
                        RetromaSkin.ScheduleApply();
                }));
            EditorApplication.delayCall += () =>
            {
                if (enabled)
                    Apply();
                else
                    HapyrLinks.FirstRunHint("Theme Loader", "Installed. Switch the theme on with Tools > Hapyr > Theme Loader > Theme the Whole Editor; "
                                                            + "pick the colour in Edit > Preferences > Hapyr > Theme Loader.");
            };
        }

        public static bool Enabled
        {
            get => enabled;
            set
            {
                if (value == enabled)
                    return;
                enabled = value;
                ThemeSettings.Enabled = value;
                if (value)
                    Apply();
                else
                    Remove();
                // Unity's panels keep copies of their styles until the scripts reload; reloading makes them pick up the change.
                EditorUtility.RequestScriptReload();
            }
        }

        /// <summary>Re-adds the stylesheets so windows pick up a regenerated RetromaVars.uss.</summary>
        public static void Refresh()
        {
            if (!enabled)
                return;
            RemoveSheets();
            ScanWindows();
        }

        /// <summary>Takes the theme off and puts it on again with the current settings (after a settings change).</summary>
        public static void Reapply()
        {
            if (!enabled)
                return;
            Remove();
            Apply();
        }

        [MenuItem(MenuPath, false, 20)]
        private static void Toggle() => Enabled = !Enabled;

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, enabled);
            return EditorGUIUtility.isProSkin;
        }

        // Timers. Each second a cheap window-layout hash (~0.1 ms) and the catalog check (~0 ms) run. The UI Toolkit scan
        // (~0.1 ms) runs for 3 s after the layout changed (new window, tab, dock or floating window) and every 20 s. The dark
        // sheet check needs Resources.FindObjectsOfTypeAll, which walks every loaded object (40-70 ms in a 150-avatar scene,
        // measured 2026-11-30), so it runs once, 1.5 s after a layout change, after Unity rebuilt its catalog, and every 5 min.
        private static double nextFullScan, burstUntil, sheetCheckAt = -1, nextSheetCheck, nextMaterialCheck;
        private static int lastLayout;
        private static int fallbackSignature;

        // After a script reload while Unity is in the background, its skin and EditorStyles do not exist until the first repaint,
        // so the startup Apply finds nothing to theme. Retry every 2 s until it took.
        private static bool applyOk;
        private static double nextRetry;
        private static int retries;

        private static readonly PropertyInfo StyleCatalogProp = typeof(Editor).Assembly.GetType("UnityEditor.Experimental.EditorResources")
            ?.GetProperty("styleCatalog", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

        private static bool Ready()
        {
            try
            {
                return EditorStyles.label != null && StyleCatalogProp?.GetValue(null) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void Tick()
        {
            RetromaWindow.Tick();
            double now = EditorApplication.timeSinceStartup;
            if (enabled && !applyOk && now >= nextRetry && retries < 15)
            {
                nextRetry = now + 2.0;
                if (Ready())
                {
                    retries++;   // ready but failing (catalog not found): give up after 15 tries instead of retrying forever
                    Apply();
                }
                return;
            }
            if (!enabled || now < nextScan)
                return;
            nextScan = now + 1.0;
            if (ThemeSettings.PartSkin && EditorGUIUtility.isProSkin)
            {
                RetromaToolStyles.Tick();
                RetromaSkin.KeepCheckboxes();
            }
            int layout = LayoutSignature();
            if (layout != lastLayout)
            {
                lastLayout = layout;
                burstUntil = now + 3.0;
                sheetCheckAt = now + 1.5;
            }
            if (ThemeSettings.PartCatalog && RetromaCatalog.Verify())
                sheetCheckAt = now;   // Unity rebuilt its skin data: its sheets may be new as well
            if (!ThemeSettings.PartToolkit)
                return;
            if (now < burstUntil || now >= nextFullScan)
            {
                nextFullScan = now + 20.0;
                ScanWindows();
            }
            if ((sheetCheckAt >= 0 && now >= sheetCheckAt) || now >= nextSheetCheck)
            {
                sheetCheckAt = -1;
                nextSheetCheck = now + 300.0;
                RetromaSheets.Verify();
            }
        }

        private static readonly Type ContainerWindowType = typeof(Editor).Assembly.GetType("UnityEditor.ContainerWindow");
        private static readonly PropertyInfo ContainerWindowsProp = ContainerWindowType?.GetProperty("windows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly PropertyInfo RootViewProp = ContainerWindowType?.GetProperty("rootView", AnyMember);
        private static readonly PropertyInfo AllChildrenProp = typeof(Editor).Assembly.GetType("UnityEditor.View")?.GetProperty("allChildren", AnyMember);
        private static readonly Type DockAreaType = typeof(Editor).Assembly.GetType("UnityEditor.DockArea");
        private static readonly FieldInfo PanesField = DockAreaType?.GetField("m_Panes", AnyMember);

        // Hash of every container window, view and docked tab. If Unity's internals are not where we expect, it returns a new
        // value each call, which brings back the old full pass every second.
        private static int LayoutSignature()
        {
            try
            {
                if (ContainerWindowsProp == null || RootViewProp == null || AllChildrenProp == null)
                    return ++fallbackSignature;
                unchecked
                {
                    int h = 17;
                    foreach (object w in (Array)ContainerWindowsProp.GetValue(null))
                    {
                        h = h * 31 + ((w as UnityEngine.Object)?.GetInstanceID() ?? 0);
                        object root = RootViewProp.GetValue(w);
                        if (root == null)
                            continue;
                        foreach (object v in (Array)AllChildrenProp.GetValue(root))
                        {
                            h = h * 31 + ((v as UnityEngine.Object)?.GetInstanceID() ?? 0);
                            if (PanesField != null && DockAreaType.IsInstanceOfType(v) && PanesField.GetValue(v) is System.Collections.IList panes)
                                foreach (object p in panes)
                                    h = h * 31 + ((p as UnityEngine.Object)?.GetInstanceID() ?? 0);
                        }
                    }
                    return h;
                }
            }
            catch (Exception)
            {
                return ++fallbackSignature;
            }
        }

        private static bool warnedSkin;

        private static void Apply()
        {
            if (!Ready())
            {
                applyOk = false;   // Tick retries once Unity has drawn its first frame
                return;
            }
            applyOk = true;
            if (!EditorGUIUtility.isProSkin)
            {
                if (!warnedSkin)
                    Debug.LogWarning("[Theme Loader] The theme recolours Unity's dark skin. Switch Unity to the Dark theme (Preferences > General > Editor Theme) to use it.");
                warnedSkin = true;
                return;
            }
            if (ThemeSettings.PartCatalog)
            {
                applyOk = RetromaCatalog.Apply();
                RetromaStatics.Apply();
            }
            if (ThemeSettings.PartSkin)
            {
                RetromaSkin.Apply();
                RetromaToolStyles.Apply();
            }
            if (ThemeSettings.PartToolkit) RetromaSheets.Apply();
            RetromaDots.ApplyPatch();
            RetromaWindow.Apply();   // dark title bar, title bar colours (Windows 11), menu bar: each follows its own setting
            RemoveSheets();   // adding them again restyles panels that already had them, so they see the recoloured Unity sheets
            ScanWindows();
            InternalEditorUtility.RepaintAllViews();
        }

        private static void Remove()
        {
            RetromaSheets.Restore();
            RemoveSheets();
            RetromaWindow.Restore();
            RetromaDots.RemovePatch();
            RetromaCatalog.Restore();
            RetromaStatics.Restore();
            RetromaToolStyles.Restore();
            RetromaSkin.Restore();
            InternalEditorUtility.RepaintAllViews();
        }

        private static void ScanWindows()
        {
            if (!ThemeSettings.PartToolkit)
                return;
            StyleSheet vars = RetromaVars.Sheet;
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Retroma.EditorUssPath);
            if (vars == null || sheet == null)
                return;   // not imported yet; the next scan retries

            int added = 0;
            foreach (VisualElement root in Roots())
            {
                if (root.ClassListContains(Marker) || HasMarkedAncestor(root))
                    continue;
                root.styleSheets.Add(vars);
                root.styleSheets.Add(sheet);
                root.AddToClassList(Marker);
                added++;
            }
            // A window that is not focused may not redraw by itself; without this a new window shows Unity's colours until hovered.
            if (added > 0)
                InternalEditorUtility.RepaintAllViews();
        }

        private static void RemoveSheets()
        {
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Retroma.EditorUssPath);
            foreach (VisualElement root in Roots())
            {
                if (!root.ClassListContains(Marker))
                    continue;
                for (int i = root.styleSheets.count - 1; i >= 0; i--)
                    if (root.styleSheets[i] != null && root.styleSheets[i].name == "RetromaVars")
                        root.styleSheets.Remove(root.styleSheets[i]);
                if (sheet != null)
                    root.styleSheets.Remove(sheet);
                root.RemoveFromClassList(Marker);
            }
        }

        private static bool HasMarkedAncestor(VisualElement ve)
        {
            for (VisualElement p = ve.parent; p != null; p = p.parent)
                if (p.ClassListContains(Marker))
                    return true;
            return false;
        }

        private static readonly Type GuiViewType = typeof(Editor).Assembly.GetType("UnityEditor.GUIView");
        private const BindingFlags AnyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // Where the sheets go: the top elements of every view (the dock areas hold the Scene view's overlays next to the window's
        // own root; the main toolbar and the status bar are UI Toolkit as well but no EditorWindow), then the root of every window
        // that sits outside those. ScanWindows skips whatever already has a marked ancestor.
        // Since 2026-11-20 (third perf pass) the views and windows come from the open window layout (the same walk as
        // LayoutSignature) instead of two Resources.FindObjectsOfTypeAll calls, which walk every loaded object (~50 ms each in
        // Mizuki's scene; Apply after every script reload made four of them). Windows that are not open need no sheets; when
        // one opens, the layout changes and the next scan styles it. If Unity's internals are not where we expect, the old
        // scan is used.
        private static IEnumerable<VisualElement> Roots()
        {
            var views = new List<UnityEngine.Object>();
            var windows = new List<EditorWindow>();
            if (!OpenViewsAndWindows(views, windows))
            {
                views.Clear();
                windows.Clear();
                if (GuiViewType != null)
                    views.AddRange(Resources.FindObjectsOfTypeAll(GuiViewType));
                windows.AddRange(Resources.FindObjectsOfTypeAll<EditorWindow>());
            }
            foreach (UnityEngine.Object view in views)
            {
                if (view == null)
                    continue;
                foreach (VisualElement top in TopElements(view))
                    yield return top;
            }
            foreach (EditorWindow window in windows)
            {
                VisualElement root = window != null ? RootOf(window) : null;
                if (root != null)
                    yield return root;
            }
        }

        private static readonly Type HostViewType = typeof(Editor).Assembly.GetType("UnityEditor.HostView");
        private static readonly PropertyInfo ActualViewProp = HostViewType?.GetProperty("actualView", AnyMember);

        private static bool OpenViewsAndWindows(List<UnityEngine.Object> views, List<EditorWindow> windows)
        {
            try
            {
                if (GuiViewType == null || ContainerWindowsProp == null || RootViewProp == null || AllChildrenProp == null
                    || PanesField == null || ActualViewProp == null)
                    return false;
                var seenViews = new HashSet<UnityEngine.Object>();
                var seenWindows = new HashSet<EditorWindow>();
                foreach (object w in (Array)ContainerWindowsProp.GetValue(null))
                {
                    object root = RootViewProp.GetValue(w);
                    if (root == null)
                        continue;
                    var all = new List<object> { root };
                    foreach (object v in (Array)AllChildrenProp.GetValue(root))
                        all.Add(v);
                    foreach (object v in all)
                    {
                        if (!(v is UnityEngine.Object view) || view == null || !seenViews.Add(view))
                            continue;
                        if (GuiViewType.IsInstanceOfType(view))
                            views.Add(view);
                        if (DockAreaType.IsInstanceOfType(view))
                        {
                            if (PanesField.GetValue(view) is System.Collections.IList panes)
                                foreach (object p in panes)
                                    if (p is EditorWindow pane && pane != null && seenWindows.Add(pane))
                                        windows.Add(pane);
                        }
                        else if (HostViewType.IsInstanceOfType(view) && ActualViewProp.GetValue(view) is EditorWindow actual
                                 && actual != null && seenWindows.Add(actual))
                            windows.Add(actual);
                    }
                }
                return views.Count > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static VisualElement RootOf(EditorWindow window)
        {
            try
            {
                return window.rootVisualElement;
            }
            catch (Exception)
            {
                return null;   // some native windows have no UI Toolkit root
            }
        }

        private static List<VisualElement> TopElements(UnityEngine.Object view)
        {
            try
            {
                foreach (string member in new[] { "visualTree", "panel" })
                {
                    object o = view.GetType().GetProperty(member, AnyMember)?.GetValue(view);
                    VisualElement tree = o as VisualElement ?? (o as IPanel)?.visualTree;
                    if (tree != null)
                        return tree.Children().ToList();
                }
            }
            catch (Exception)
            {
                // a view that is not ready yet is picked up by the next scan
            }
            return new List<VisualElement>();
        }
    }
}
