using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hapyr.FontLoader
{
    /// <summary>
    /// UI Toolkit text (Package Manager, the VRChat SDK panel, toolbars, newer windows) does not use the IMGUI skin. Each open
    /// view gets a small style sheet, built in memory with Unity's USS importer, that sets the font and base text size. Unity's
    /// own sheets give text a font definition (Inter), which wins over -unity-font, so both are set.
    /// </summary>
    internal static class FontToolkit
    {
        private const string Marker = "hfl-editor";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly Type ImporterType = typeof(Editor).Assembly.GetType("UnityEditor.UIElements.StyleSheets.StyleSheetImporterImpl");
        private static readonly MethodInfo ImportMethod = ImporterType?.GetMethod("Import", AnyInstance, null, new[] { typeof(StyleSheet), typeof(string) }, null);

        private static StyleSheet sheet;
        private static string built;

        public static void Refresh(FontLoaderSettings s)
        {
            Remove();
            Scan(s);
        }

        public static void Scan(FontLoaderSettings s)
        {
            StyleSheet css = Sheet(s);
            if (css == null)
                return;
            int added = 0;
            foreach (VisualElement root in Roots())
            {
                if (root.ClassListContains(Marker) || HasMarkedAncestor(root))
                    continue;
                root.styleSheets.Add(css);
                root.AddToClassList(Marker);
                added++;
            }
            // A window that is not focused may not redraw by itself; without this a new window shows Unity's font until hovered.
            if (added > 0)
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public static void Remove()
        {
            foreach (VisualElement root in Roots())
            {
                if (!root.ClassListContains(Marker))
                    continue;
                for (int i = root.styleSheets.count - 1; i >= 0; i--)
                    if (root.styleSheets[i] != null && root.styleSheets[i].name == "HapyrFontLoader")
                        root.styleSheets.Remove(root.styleSheets[i]);
                root.RemoveFromClassList(Marker);
            }
        }

        public static void Destroy()
        {
            if (sheet != null)
                UnityEngine.Object.DestroyImmediate(sheet);
            sheet = null;
            built = null;
        }

        private static StyleSheet Sheet(FontLoaderSettings s)
        {
            Font body = s.Body;
            if (body == null)
                return null;
            string text = Build(s, body);
            if (sheet != null && text == built)
                return sheet;
            if (ImporterType == null || ImportMethod == null)
                return null;
            try
            {
                var fresh = ScriptableObject.CreateInstance<StyleSheet>();
                fresh.name = "HapyrFontLoader";
                fresh.hideFlags = HideFlags.HideAndDontSave;
                ImportMethod.Invoke(Activator.CreateInstance(ImporterType, true), new object[] { fresh, text });
                Destroy();
                sheet = fresh;
                built = text;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font Loader] could not build the UI Toolkit font sheet: " + (e.InnerException ?? e).Message);
            }
            return sheet;
        }

        private static string Build(FontLoaderSettings s, Font body)
        {
            string url = "url(\"project://database/" + AssetDatabase.GetAssetPath(body) + "\")";
            int size = s.toolkitSize > 0 ? s.toolkitSize : Mathf.Max(8, Mathf.RoundToInt(12f * FontLoader.Scale(body)));
            var sb = new StringBuilder();
            sb.Append(".hfl-editor {\n    -unity-font: ").Append(url).Append(";\n    -unity-font-definition: ").Append(url)
              .Append(";\n    font-size: ").Append(size.ToString(CultureInfo.InvariantCulture)).Append("px;\n}\n");
            sb.Append(".hfl-editor .unity-text-element,\n.hfl-editor TextElement,\n.hfl-editor .unity-foldout__text,\n.hfl-editor .unity-group-box__label {\n")
              .Append("    -unity-font: ").Append(url).Append(";\n    -unity-font-definition: ").Append(url).Append(";\n}\n");
            if (s.regularInsteadOfBold)
                sb.Append(".hfl-editor .text-bold,\n.hfl-editor .field-label,\n.hfl-editor .unity-text-element--bold {\n    -unity-font-style: normal;\n}\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ where the sheet goes

        private static readonly Type GuiViewType = typeof(Editor).Assembly.GetType("UnityEditor.GUIView");
        private static readonly Type ContainerWindowType = typeof(Editor).Assembly.GetType("UnityEditor.ContainerWindow");
        private static readonly PropertyInfo ContainerWindowsProp = ContainerWindowType?.GetProperty("windows", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly PropertyInfo RootViewProp = ContainerWindowType?.GetProperty("rootView", AnyInstance);
        private static readonly PropertyInfo AllChildrenProp = typeof(Editor).Assembly.GetType("UnityEditor.View")?.GetProperty("allChildren", AnyInstance);
        private static readonly Type DockAreaType = typeof(Editor).Assembly.GetType("UnityEditor.DockArea");
        private static readonly FieldInfo PanesField = DockAreaType?.GetField("m_Panes", AnyInstance);
        private static readonly Type HostViewType = typeof(Editor).Assembly.GetType("UnityEditor.HostView");
        private static readonly PropertyInfo ActualViewProp = HostViewType?.GetProperty("actualView", AnyInstance);

        private static bool HasMarkedAncestor(VisualElement ve)
        {
            for (VisualElement p = ve.parent; p != null; p = p.parent)
                if (p.ClassListContains(Marker))
                    return true;
            return false;
        }

        // The top elements of every open view (dock areas, main toolbar, status bar), then the root of each open window.
        // Walks the open window layout; if Unity's internals are not where expected it falls back to FindObjectsOfTypeAll.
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
                if (view != null)
                    foreach (VisualElement top in TopElements(view))
                        yield return top;
            foreach (EditorWindow window in windows)
            {
                VisualElement root = null;
                try { root = window != null ? window.rootVisualElement : null; }
                catch (Exception) { /* some native windows have no UI Toolkit root */ }
                if (root != null)
                    yield return root;
            }
        }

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

        private static List<VisualElement> TopElements(UnityEngine.Object view)
        {
            try
            {
                foreach (string member in new[] { "visualTree", "panel" })
                {
                    object o = view.GetType().GetProperty(member, AnyInstance)?.GetValue(view);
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
