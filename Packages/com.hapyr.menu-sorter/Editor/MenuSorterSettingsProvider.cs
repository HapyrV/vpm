using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Hapyr.MenuSorter
{
    /// <summary>Project Settings > Hapyr > Menu Sorter. Changes are saved at once and the menus re-sorted shortly after.</summary>
    internal sealed class MenuSorterSettingsProvider : SettingsProvider
    {
        public const string SettingsPath = "Project/Hapyr/Menu Sorter";

        private static readonly (string root, string label)[] Tabs =
        {
            ("Tools", "Tools"), ("GameObject", "GameObject"), ("Assets", "Project right-click"), ("Assets/Create", "Create"),
            ("Window", "Window"), ("Help", "Help"),
        };

        private const string TabKey = "Hapyr.MenuSorter.Tab";
        private static int tab { get => SessionState.GetInt(TabKey, 0); set => SessionState.SetInt(TabKey, value); }
        private Vector2 scroll;
        private string filter = "";
        private List<MenuSorter.Entry> preview;
        private List<IGrouping<string, MenuSorter.Entry>> previewTops;   // preview grouped by tool, built with it
        private string previewRoot;
        private ReorderableList groupList;
        private MenuRule listRule;
        private bool showAdvanced, showPull = true;
        private static double applyAt = -1;

        private MenuSorterSettingsProvider() : base(SettingsPath, SettingsScope.Project)
        {
            keywords = new HashSet<string> { "menu", "sort", "tools", "context", "right-click", "create", "window", "hapyr" };
        }

        [SettingsProvider]
        private static SettingsProvider Create() => new MenuSorterSettingsProvider();

        public static void Open() => SettingsService.OpenProjectSettings(SettingsPath);

        // Re-sorting rebuilds every menu, so a burst of edits is applied once, 0.6 s after the last one.
        private static void ScheduleApply()
        {
            if (applyAt < 0)
                EditorApplication.update += ApplyLater;
            applyAt = EditorApplication.timeSinceStartup + 0.6;
        }

        private static void ApplyLater()
        {
            if (EditorApplication.timeSinceStartup < applyAt)
                return;
            EditorApplication.update -= ApplyLater;
            applyAt = -1;
            MenuSorter.ApplyAll(true);
        }

        public override void OnGUI(string searchContext)
        {
            MenuSorterSettings s = MenuSorterSettings.Instance;
            bool changed = false;
            EditorGUIUtility.labelWidth = 220f;

            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 6, 6) }))
            {
                if (!MenuSorter.ApiAvailable)
                    EditorGUILayout.HelpBox("This Unity version has no menu API the sorter can use. Menus are left as they are.", MessageType.Warning);

                EditorGUILayout.LabelField("Sorts Unity's menus into submenus. Package files are never edited: the original entries are hidden and copies run the same code. Settings are saved in " + MenuSorterSettings.FilePath + ".", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(4);

                using (new EditorGUILayout.HorizontalScope())
                {
                    bool on = EditorGUILayout.ToggleLeft("Sort Unity's menus", s.enabled, EditorStyles.boldLabel);
                    if (on != s.enabled)
                    {
                        MenuSorter.SetEnabled(on);
                        preview = null;
                    }
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Sort now", GUILayout.Width(90)))
                        MenuSorter.ApplyAll(true);
                    if (GUILayout.Button("Print report", GUILayout.Width(100)))
                        Debug.Log(MenuSorter.Report());
                }

                bool redirect = EditorGUILayout.ToggleLeft(new GUIContent("Redirect old menu paths",
                    "Tools that open a moved entry by its old path (EditorApplication.ExecuteMenuItem) are sent to the new path. Needs the Harmony library the VRChat SDK ships."),
                    s.redirectOldPaths);
                if (redirect != s.redirectOldPaths) { s.redirectOldPaths = redirect; changed = true; }
                if (Type.GetType("Hapyr.MenuSorter.MenuPathRedirect, Hapyr.MenuSorter.Redirect") == null)
                    EditorGUILayout.LabelField("   (inactive: Harmony from the VRChat SDK was not found in this project)", EditorStyles.miniLabel);
                bool log = EditorGUILayout.ToggleLeft("Log a line to the Console after each sort", s.logChanges);
                if (log != s.logChanges) { s.logChanges = log; changed = true; }

                EditorGUILayout.Space(8);
                tab = GUILayout.Toolbar(Mathf.Clamp(tab, 0, Tabs.Length - 1), Tabs.Select(t => t.label).ToArray());
                string root = Tabs[tab].root;
                MenuRule rule = s.Rule(root);
                if (rule == null)
                {
                    rule = MenuSorterDefaults.ForRoot(root) ?? new MenuRule { root = root, enabled = false };
                    s.menus.Add(rule);
                    changed = true;
                }
                if (previewRoot != root)
                {
                    preview = null;
                    filter = "";
                }

                scroll = EditorGUILayout.BeginScrollView(scroll);
                changed |= DrawRule(rule);
                EditorGUILayout.EndScrollView();

                EditorGUILayout.Space(6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reset this menu"))
                    {
                        if (EditorUtility.DisplayDialog("Menu Sorter", "Reset the " + Tabs[tab].label + " menu to the defaults?", "Reset", "Cancel"))
                        {
                            s.menus[s.menus.IndexOf(rule)] = MenuSorterDefaults.ForRoot(root) ?? new MenuRule { root = root };
                            changed = true;
                            groupList = null;
                        }
                    }
                    if (GUILayout.Button("Reset everything"))
                    {
                        if (EditorUtility.DisplayDialog("Menu Sorter", "Reset every menu to the defaults?", "Reset", "Cancel"))
                        {
                            MenuSorterSettings.Replace(MenuSorterDefaults.Create());
                            groupList = null;
                            preview = null;
                            ScheduleApply();
                            GUIUtility.ExitGUI();
                        }
                    }
                    if (GUILayout.Button("Export..."))
                    {
                        string file = EditorUtility.SaveFilePanel("Export menu sorter settings", "", "MenuSorter.json", "json");
                        if (!string.IsNullOrEmpty(file))
                            File.WriteAllText(file, s.ToJson());
                    }
                    if (GUILayout.Button("Import..."))
                    {
                        string file = EditorUtility.OpenFilePanel("Import menu sorter settings", "", "json");
                        if (!string.IsNullOrEmpty(file))
                        {
                            MenuSorterSettings loaded = null;
                            try { loaded = MenuSorterSettings.FromJson(File.ReadAllText(file)); }
                            catch (Exception e) { Debug.LogWarning("[Menu Sorter] " + e.Message); }
                            if (loaded == null)
                                EditorUtility.DisplayDialog("Menu Sorter", "That file is not a Menu Sorter settings file.", "OK");
                            else
                            {
                                MenuSorterSettings.Replace(loaded);
                                groupList = null;
                                preview = null;
                                ScheduleApply();
                                GUIUtility.ExitGUI();
                            }
                        }
                    }
                }
                HapyrLinks.Footer("Menu Sorter");
            }

            if (changed)
            {
                s.Save();
                preview = null;
                ScheduleApply();
            }
        }

        private bool DrawRule(MenuRule rule)
        {
            bool changed = false;
            bool on = EditorGUILayout.ToggleLeft("Sort the " + Tabs[tab].label + " menu", rule.enabled, EditorStyles.boldLabel);
            if (on != rule.enabled) { rule.enabled = on; changed = true; }

            using (new EditorGUI.DisabledScope(!rule.enabled))
            {
                // ---- groups
                if (groupList == null || listRule != rule)
                {
                    listRule = rule;
                    groupList = new ReorderableList(rule.groups, typeof(MenuGroup), true, true, true, true)
                    {
                        drawHeaderCallback = r => EditorGUI.LabelField(r, "Groups (submenus, in menu order). Use / for a sub-folder."),
                        elementHeight = EditorGUIUtility.singleLineHeight + 4,
                        onAddCallback = l => { rule.groups.Add(new MenuGroup("New group")); MarkChanged(); },
                        onRemoveCallback = l => { rule.groups.RemoveAt(l.index); MarkChanged(); },
                        onReorderCallback = l => MarkChanged(),
                    };
                    groupList.drawElementCallback = (r, i, active, focused) =>
                    {
                        MenuGroup g = rule.groups[i];
                        r.y += 2;
                        r.height = EditorGUIUtility.singleLineHeight;
                        float w = r.width;
                        string name = EditorGUI.DelayedTextField(new Rect(r.x, r.y, w - 230, r.height), g.name);
                        string clean = (name ?? "").Trim().Trim('/').Trim();
                        if (clean != g.name && clean.Length > 0)
                        {
                            if (rule.otherGroup == g.name)
                                rule.otherGroup = clean;   // the "entries no group lists" choice follows the rename
                            g.name = clean;
                            MarkChanged();
                        }
                        bool sep = EditorGUI.ToggleLeft(new Rect(r.x + w - 222, r.y, 120, r.height), "Line above", g.separatorBefore);
                        if (sep != g.separatorBefore) { g.separatorBefore = sep; MarkChanged(); }
                        EditorGUI.LabelField(new Rect(r.x + w - 100, r.y, 100, r.height), g.members.Count + " listed", EditorStyles.miniLabel);
                    };
                }
                listChanged = false;
                groupList.DoLayoutList();
                changed |= listChanged;

                // ---- unlisted entries
                var names = new List<string> { "Stay where they are" };
                names.AddRange(rule.groups.Select(g => g.name));
                int cur = string.IsNullOrEmpty(rule.otherGroup) ? 0 : Math.Max(0, names.FindIndex(n => n == rule.otherGroup));
                int pick = EditorGUILayout.Popup(new GUIContent("Entries no group lists", "Where entries go that are not in any group (new add-ons, for example)."), cur, names.ToArray());
                if (pick != cur) { rule.otherGroup = pick == 0 ? "" : names[pick]; changed = true; }

                showAdvanced = EditorGUILayout.Foldout(showAdvanced, "Advanced", true);
                if (showAdvanced)
                {
                    EditorGUI.indentLevel++;
                    int p = EditorGUILayout.DelayedIntField(new GUIContent("Priority of the first group",
                        "Unity orders menu entries by priority and draws a line where it jumps by more than 10. Raise it to move the groups lower."), rule.basePriority);
                    if (p != rule.basePriority) { rule.basePriority = p; changed = true; }
                    EditorGUI.indentLevel--;
                }

                // ---- top-bar menus pulled into Tools
                if (rule.root == "Tools")
                {
                    EditorGUILayout.Space(6);
                    showPull = EditorGUILayout.Foldout(showPull, "Menus in the top bar to move into Tools", true);
                    if (showPull)
                    {
                        EditorGUI.indentLevel++;
                        foreach (string top in MenuSorter.AddonTopMenus().Union(rule.pullIn).Distinct().OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
                        {
                            bool inIt = rule.pullIn.Contains(top);
                            bool want = EditorGUILayout.ToggleLeft(top, inIt);
                            if (want == inIt)
                                continue;
                            if (want) rule.pullIn.Add(top); else rule.pullIn.Remove(top);
                            changed = true;
                        }
                        EditorGUILayout.LabelField("VRChat SDK stays in the bar: other tools open its panel by that path.", EditorStyles.miniLabel);
                        EditorGUI.indentLevel--;
                    }
                }

                // ---- entries
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Entries in this menu", EditorStyles.boldLabel);
                if (rule.root == "Assets")
                    EditorGUILayout.LabelField("Unity's Open, Delete, Rename, Reimport All and a few others cannot be rebuilt by a script, so they always stay and are not listed.", EditorStyles.wordWrappedMiniLabel);
                filter = EditorGUILayout.TextField("Filter", filter);
                if (preview == null)
                {
                    preview = MenuSorter.Preview(rule);
                    previewRoot = rule.root;
                    previewTops = preview.GroupBy(e => e.Top, StringComparer.OrdinalIgnoreCase)
                        .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
                }
                var options = new List<string> { "(not listed)", "Stay where it is" };
                options.AddRange(rule.groups.Select(g => "Group: " + g.name));
                string unlistedGoes = string.IsNullOrEmpty(rule.otherGroup) ? "stays" : "goes to " + rule.otherGroup;

                string[] shown = options.ToArray();
                shown[0] = "(not listed: " + unlistedGoes + ")";
                foreach (IGrouping<string, MenuSorter.Entry> top in previewTops)
                {
                    if (!string.IsNullOrEmpty(filter) && top.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    int now = Assignment(rule, top.Key);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string tag = top.All(e => e.Native) ? "  (Unity built-in)" : top.Any(e => e.Pulled) ? "  (from the top bar)" : "";
                        int count = top.Count();
                        EditorGUILayout.LabelField(new GUIContent(top.Key + tag, count + " entr" + (count == 1 ? "y" : "ies") + ", for example " + top.First().Original),
                            GUILayout.MinWidth(200));
                        int next = EditorGUILayout.Popup(now, shown, GUILayout.Width(260));
                        if (next != now)
                        {
                            Assign(rule, top.Key, next);
                            changed = true;
                        }
                    }
                }
            }
            return changed;
        }

        private bool listChanged;
        private void MarkChanged() => listChanged = true;

        // 0 = not listed, 1 = keep, 2+i = group i
        private static int Assignment(MenuRule rule, string top)
        {
            if (rule.keep.Any(k => string.Equals(k, top, StringComparison.OrdinalIgnoreCase)))
                return 1;
            int gi = rule.groups.FindIndex(g => g.members.Any(m => string.Equals(m, top, StringComparison.OrdinalIgnoreCase)));
            return gi < 0 ? 0 : gi + 2;
        }

        private static void Assign(MenuRule rule, string top, int choice)
        {
            rule.keep.RemoveAll(k => string.Equals(k, top, StringComparison.OrdinalIgnoreCase));
            foreach (MenuGroup g in rule.groups)
                g.members.RemoveAll(m => string.Equals(m, top, StringComparison.OrdinalIgnoreCase));
            if (choice == 1)
                rule.keep.Add(top);
            else if (choice >= 2)
                rule.groups[choice - 2].members.Add(top);
        }
    }

    internal static class MenuSorterMenu
    {
        private const string Enabled = MenuSorter.SelfMenu + "/Enabled";

        [MenuItem(MenuSorter.SelfMenu + "/Settings...", false, 1)]
        private static void OpenSettings() => MenuSorterSettingsProvider.Open();

        [MenuItem(Enabled, false, 20)]
        private static void Toggle() => MenuSorter.SetEnabled(!MenuSorterSettings.Instance.enabled);

        [MenuItem(Enabled, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(Enabled, MenuSorterSettings.Instance.enabled);
            return MenuSorter.ApiAvailable;
        }

        [MenuItem(MenuSorter.SelfMenu + "/Sort Menus Now", false, 21)]
        private static void SortNow() => MenuSorter.ApplyAll(true);

        [MenuItem(MenuSorter.SelfMenu + "/Print Report to Console", false, 40)]
        private static void Report() => Debug.Log(MenuSorter.Report());
    }
}
