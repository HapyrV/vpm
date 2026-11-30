using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hapyr.MenuSorter
{
    /// <summary>
    /// Sorts Unity's menus into submenus. For every menu in the settings it collects the entries (C# [MenuItem]s,
    /// [CreateAssetMenu] assets and the native entries NativeMenuItems can rebuild), files each top-level entry into its group,
    /// removes the original and adds a copy under "Menu/Group/..." that runs the same method. Package files are never edited.
    /// Unity rebuilds its menus after every script reload (and at other times), which brings the originals back and drops
    /// the copies; the sorter notices (menuChanged event + a cheap check every 2 s) and sorts again.
    /// </summary>
    [InitializeOnLoad]
    public static class MenuSorter
    {
        public const string SelfMenu = "Tools/Hapyr/Menu Sorter";

        // ------------------------------------------------------------------ Unity's internal menu API

        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo AddM = typeof(Menu).GetMethod("AddMenuItem", Any, null,
            new[] { typeof(string), typeof(string), typeof(bool), typeof(int), typeof(Action), typeof(Func<bool>) }, null);
        private static readonly MethodInfo RemoveM = typeof(Menu).GetMethod("RemoveMenuItem", Any, null, new[] { typeof(string) }, null);
        private static readonly MethodInfo ExistsM = typeof(Menu).GetMethod("MenuItemExists", Any, null, new[] { typeof(string) }, null);
        private static readonly MethodInfo ExtractM = typeof(Menu).GetMethod("ExtractSubmenus", Any, null, new[] { typeof(string) }, null);
        private static readonly MethodInfo RebuildM = typeof(Menu).GetMethod("RebuildAllMenus", Any, null, Type.EmptyTypes, null);
        private static readonly MethodInfo GetItemsM = typeof(Menu).GetMethod("GetMenuItems", Any, null, new[] { typeof(string), typeof(bool), typeof(bool) }, null);
        private static readonly EventInfo MenuChangedE = typeof(Menu).GetEvent("menuChanged", Any);

        public static bool ApiAvailable => AddM != null && RemoveM != null && ExistsM != null;

        internal static bool Exists(string path)
        {
            try { return (bool)ExistsM.Invoke(null, new object[] { path }); }
            catch { return false; }
        }

        private static void Remove(string path) => RemoveM.Invoke(null, new object[] { path });

        private static void Add(string path, string shortcut, int priority, Action run, Func<bool> check) =>
            AddM.Invoke(null, new object[] { path, shortcut ?? "", false, priority, run, check });

        // ------------------------------------------------------------------ state

        public sealed class Entry
        {
            public string Original;   // full path without shortcut: "Tools/Pumkin/Avatar Tools"
            public string Rel;        // below the menu root (or the whole path for a pulled-in top-bar menu)
            public string Top;        // first segment of Rel: "Pumkin"
            public string Shortcut = "";
            public int Priority = 1000;
            public bool Native;       // a Unity built-in rebuilt by NativeMenuItems
            public bool Pulled;       // came from a top-bar menu
            public string Group;      // null: stays where it is
            public string Target;     // new full path, null when it stays
            public int NewPriority;
            internal Action Run;
            internal Func<bool> Check;
        }

        public sealed class RuleResult
        {
            public MenuRule Rule;
            public List<Entry> Entries = new List<Entry>();
            public string Probe, Sentinel;
            public int Moved => Entries.Count(e => e.Target != null);
        }

        private static readonly Dictionary<string, RuleResult> Results = new Dictionary<string, RuleResult>();
        private static readonly Dictionary<string, string> Redirects = new Dictionary<string, string>(StringComparer.Ordinal);
        private static bool applying, dirty, warnedNoApi, appliedOnce;
        private static double nextCheck;
        private static readonly Action OnMenuChanged = () => { if (!applying) dirty = true; };

        public static IReadOnlyDictionary<string, RuleResult> LastResults => Results;

        static MenuSorter()
        {
            // The first sort of an editor session lets Unity rebuild its menus first, so native entries another tool (or an
            // older sorter) removed are back and get recorded; later script reloads skip that.
            EditorApplication.delayCall += () =>
            {
                bool first = !SessionState.GetBool(StartedKey, false);
                SessionState.SetBool(StartedKey, true);
                ApplyAll(first);
                int moved = Results.Values.Sum(r => r.Moved);
                if (MenuSorterSettings.Instance.enabled && moved > 0)
                    HapyrLinks.FirstRunHint("Menu Sorter", "Sorted " + moved + " menu entries into groups. Change the groups or switch it off in "
                                                           + "Tools > Hapyr > Menu Sorter > Settings.");
            };
            EditorApplication.update += Tick;
            try { MenuChangedE?.GetAddMethod(true)?.Invoke(null, new object[] { OnMenuChanged }); }
            catch { /* the 2 s check still runs */ }
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                try { MenuChangedE?.GetRemoveMethod(true)?.Invoke(null, new object[] { OnMenuChanged }); }
                catch { }
            };
        }

        private static void Tick()
        {
            if (applying)
                return;
            double now = EditorApplication.timeSinceStartup;
            if (!dirty && now < nextCheck)
                return;
            nextCheck = now + 2.0;
            dirty = false;
            if (!MenuSorterSettings.Instance.enabled || EditorApplication.isCompiling)
                return;
            if (!appliedOnce || NeedsApply())
                ApplyAll(false);
        }

        // Unity rebuilt the menus when one of our copies is gone or an original is back.
        private static bool NeedsApply()
        {
            foreach (RuleResult r in Results.Values)
            {
                if (r.Moved == 0)
                    continue;
                if ((r.Probe != null && !Exists(r.Probe)) || (r.Sentinel != null && Exists(r.Sentinel)))
                    return true;
            }
            return false;
        }

        /// <summary>Path a moved entry has now, for tools that still open it by its old path (see Redirect assembly).</summary>
        public static string Redirect(string oldPath)
        {
            if (string.IsNullOrEmpty(oldPath) || !MenuSorterSettings.Instance.redirectOldPaths || applying)
                return null;
            return Redirects.TryGetValue(StripShortcut(oldPath, out _), out string to) && !Exists(oldPath) ? to : null;
        }

        // ------------------------------------------------------------------ public actions

        /// <summary>Sorts every enabled menu. rebuild = let Unity rebuild its menus first (needed after a settings change).</summary>
        public static void ApplyAll(bool rebuild)
        {
            if (!ApiAvailable)
            {
                if (!warnedNoApi)
                    Debug.LogWarning("[Menu Sorter] This Unity version has no menu API the sorter can use; menus are left as they are.");
                warnedNoApi = true;
                return;
            }
            MenuSorterSettings settings = MenuSorterSettings.Instance;
            applying = true;
            appliedOnce = true;
            try
            {
                if (rebuild)
                    RebuildMenus();
                Results.Clear();
                Redirects.Clear();
                if (settings.enabled)
                {
                    List<MenuRule> rules = settings.menus.Where(r => r.enabled && !string.IsNullOrEmpty(r.root)).ToList();
                    foreach (MenuRule rule in rules)
                    {
                        try { ApplyRule(rule, rules); }
                        catch (Exception e) { Debug.LogWarning("[Menu Sorter] " + rule.root + " menu skipped: " + e); }
                    }
                }
                RestoreUnmovedNatives();
                if (settings.logChanges)
                    Debug.Log("[Menu Sorter] " + string.Join(", ", Results.Values.Select(r => r.Rule.root + ": " + r.Moved + " moved")));
            }
            finally
            {
                applying = false;
                dirty = false;
                nextCheck = EditorApplication.timeSinceStartup + 2.0;
            }
        }

        /// <summary>Puts Unity's own menus back (the sorter stays off until switched on again).</summary>
        public static void RestoreUnityMenus()
        {
            MenuSorterSettings s = MenuSorterSettings.Instance;
            s.enabled = false;
            s.Save();
            ApplyAll(true);
        }

        public static void SetEnabled(bool on)
        {
            MenuSorterSettings s = MenuSorterSettings.Instance;
            if (s.enabled == on)
                return;
            s.enabled = on;
            s.Save();
            ApplyAll(true);
        }

        private static void RebuildMenus()
        {
            try { RebuildM?.Invoke(null, null); }
            catch (Exception e) { Debug.LogWarning("[Menu Sorter] Unity could not rebuild its menus: " + e.Message); }
        }

        /// <summary>What sorting a menu would do with the current settings, without touching the menus (for the settings page).</summary>
        public static List<Entry> Preview(MenuRule rule)
        {
            List<MenuRule> rules = MenuSorterSettings.Instance.menus.Where(r => r.enabled).ToList();
            if (!rules.Contains(rule))
                rules.Add(rule);
            List<Entry> entries = Collect(rule, rules, false);
            Classify(rule, entries);
            return entries;
        }

        public static string Report()
        {
            var sb = new StringBuilder("[Menu Sorter] ");
            sb.AppendLine(MenuSorterSettings.Instance.enabled ? "on" : "off");
            foreach (RuleResult r in Results.Values)
            {
                sb.AppendLine();
                sb.AppendLine(r.Rule.root + "  (" + r.Moved + " moved)");
                foreach (Entry e in r.Entries.Where(x => x.Target != null).OrderBy(x => x.Target, StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine("    " + e.Original + "   ->   " + e.Target + (e.Native ? "   (Unity built-in)" : ""));
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ core

        private static void ApplyRule(MenuRule rule, List<MenuRule> rules)
        {
            List<Entry> entries = Collect(rule, rules, true);
            Classify(rule, entries);
            var result = new RuleResult { Rule = rule, Entries = entries };
            Results[rule.root] = result;

            List<Entry> moved = entries.Where(e => e.Target != null).OrderBy(e => e.NewPriority).ToList();
            if (moved.Count == 0)
                return;

            // Remove everything first, then add: an original leaf can share its name with a new submenu, and removing the
            // leaf after the submenu was built would take the submenu with it.
            HashSet<string> removed = RemovedNatives();
            foreach (Entry e in moved)
            {
                if (Exists(e.Target))
                    Remove(e.Target);
                if (Exists(e.Original))
                {
                    Remove(e.Original);
                    if (e.Native)
                        removed.Add(e.Original);
                }
            }
            SaveSet(RemovedKey, removed);

            foreach (Entry e in moved)
            {
                Add(e.Target, e.Shortcut, e.NewPriority, e.Run, e.Check);
                Redirects[e.Original] = e.Target;
            }

            foreach (string top in moved.Where(e => e.Pulled).Select(e => e.Top).Distinct())
                RemoveIfEmpty(top);

            result.Probe = moved.Last().Target;
            result.Sentinel = moved.FirstOrDefault(e => !e.Native)?.Original;
        }

        private static void Classify(MenuRule rule, List<Entry> entries)
        {
            var keep = new HashSet<string>(rule.keep, StringComparer.OrdinalIgnoreCase);
            var groupNames = new HashSet<string>(rule.groups.Select(g => g.name.Split('/')[0]), StringComparer.OrdinalIgnoreCase);
            MenuGroup other = string.IsNullOrEmpty(rule.otherGroup) ? null : rule.Group(rule.otherGroup) ?? new MenuGroup(rule.otherGroup);
            List<MenuGroup> order = rule.groups.ToList();
            if (other != null && !order.Contains(other))
                order.Add(other);

            foreach (Entry e in entries)
            {
                e.Group = null;
                e.Target = null;
                if (keep.Contains(e.Top) || (!e.Pulled && groupNames.Contains(e.Top)) || IsSelf(e))
                    continue;
                MenuGroup g = rule.groups.FirstOrDefault(x => x.members.Any(m => string.Equals(m, e.Top, StringComparison.OrdinalIgnoreCase)))
                              ?? other;
                if (g == null)
                    continue;
                e.Group = g.name;
                e.Target = rule.root + "/" + g.name + "/" + e.Rel;
            }

            // Priorities: the first entry of group i gets basePriority + i (+11 per separator before it), so the groups sit
            // together in the parent menu. Inside a group each tool keeps the order and separators its author chose, tools
            // follow the group's member order, and a nested group ("Clothing/Outfits") goes after its parent's own tools.
            int separators = 0;
            for (int gi = 0; gi < order.Count; gi++)
            {
                MenuGroup g = order[gi];
                if (g.separatorBefore)
                    separators++;
                int slash = g.name.LastIndexOf('/');
                bool nestedInGroup = slash > 0 && order.Any(p => string.Equals(p.name, g.name.Substring(0, slash), StringComparison.OrdinalIgnoreCase));
                int groupBase = nestedInGroup ? 900000 + gi * 1000 : rule.basePriority + gi + 11 * separators;
                var vendors = entries.Where(e => e.Group == g.name).GroupBy(e => e.Top, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(v => MemberIndex(g, v.Key)).ThenBy(v => v.Key, StringComparer.OrdinalIgnoreCase).ToList();
                for (int r = 0; r < vendors.Count; r++)
                {
                    int min = vendors[r].Min(e => e.Priority);
                    foreach (Entry e in vendors[r])
                        e.NewPriority = groupBase + r * 1000 + Mathf.Clamp(e.Priority - min, 0, 999);
                }
            }
        }

        private static int MemberIndex(MenuGroup g, string top)
        {
            int i = g.members.FindIndex(m => string.Equals(m, top, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? int.MaxValue : i;
        }

        // Hapyr tools use checkmarks (Menu.SetChecked by path), which only work where the entry was declared: never move them.
        private static bool IsSelf(Entry e) => e.Original.StartsWith("Tools/Hapyr/", StringComparison.Ordinal);

        // ------------------------------------------------------------------ collecting entries

        private sealed class Attr
        {
            public string Path, Shortcut = "";
            public int Priority = 1000;
            public MethodInfo Exec, Valid;
        }

        private static List<Attr> attrCache;

        private static List<Attr> Attrs()
        {
            if (attrCache != null)
                return attrCache;
            var map = new Dictionary<string, Attr>(StringComparer.Ordinal);
            foreach (MethodInfo m in TypeCache.GetMethodsWithAttribute<MenuItem>())
            {
                if (!m.IsStatic)
                    continue;
                object[] found;
                try { found = m.GetCustomAttributes(typeof(MenuItem), false); }
                catch { continue; }
                foreach (MenuItem a in found)
                {
                    if (string.IsNullOrEmpty(a.menuItem))
                        continue;
                    string path = StripShortcut(a.menuItem, out string shortcut);
                    if (!map.TryGetValue(path, out Attr at))
                        map[path] = at = new Attr { Path = path };
                    if (a.validate)
                        at.Valid = at.Valid ?? m;
                    else if (at.Exec == null)
                    {
                        at.Exec = m;
                        at.Priority = a.priority;
                        at.Shortcut = shortcut;
                    }
                }
            }
            return attrCache = map.Values.Where(x => x.Exec != null).ToList();
        }

        private static List<Entry> Collect(MenuRule rule, List<MenuRule> rules, bool live)
        {
            string prefix = rule.root + "/";
            // a menu sorted by its own rule ("Assets/Create") is left out of its parent's ("Assets")
            string[] excluded = rules.Where(r => r != rule && r.root.StartsWith(prefix, StringComparison.Ordinal))
                .Select(r => r.root + "/").ToArray();
            var pull = new HashSet<string>(rule.pullIn, StringComparer.Ordinal);
            var entries = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool perObject = rule.root == "GameObject";

            foreach (Attr a in Attrs())
            {
                if (a.Exec.DeclaringType != null && a.Exec.DeclaringType.Assembly == typeof(MenuSorter).Assembly)
                    continue;
                string rel;
                bool pulled = false;
                if (a.Path.StartsWith(prefix, StringComparison.Ordinal) && a.Path.Length > prefix.Length)
                {
                    if (excluded.Any(x => a.Path.StartsWith(x, StringComparison.Ordinal)))
                        continue;
                    rel = a.Path.Substring(prefix.Length);
                }
                else
                {
                    int slash = a.Path.IndexOf('/');
                    if (slash <= 0 || !pull.Contains(a.Path.Substring(0, slash)))
                        continue;
                    rel = a.Path;
                    pulled = true;
                }
                if (!seen.Add(rel))
                    continue;
                Attr captured = a;
                entries.Add(new Entry
                {
                    Original = a.Path,
                    Rel = rel,
                    Top = rel.Split('/')[0].Trim(),
                    Shortcut = a.Shortcut,
                    Priority = a.Priority,
                    Pulled = pulled,
                    Run = () => Invoke(captured.Exec, perObject),
                    Check = captured.Valid == null ? (Func<bool>)null : () => Validate(captured.Valid),
                });
            }

            if (rule.root == "Assets/Create")
                foreach (Entry e in ScriptableAssets())
                    if (seen.Add(e.Rel))
                        entries.Add(e);

            HashSet<string> present = LoadSet(PresentKey);
            HashSet<string> removed = RemovedNatives();
            bool changed = false;
            foreach (NativeMenuItems.Native n in NativeMenuItems.For(rule.root))
            {
                string full = rule.root + "/" + n.Rel;
                if (!seen.Add(n.Rel))
                    continue;
                bool exists = Exists(full);
                if (live && exists && present.Add(full))
                {
                    changed = true;
                    RememberPriority(full);
                }
                if (!exists && !present.Contains(full) && !removed.Contains(full))
                    continue;   // not a menu entry in this editor (other platform or version)
                entries.Add(new Entry
                {
                    Original = full,
                    Rel = n.Rel,
                    Top = n.Rel.Split('/')[0],
                    Shortcut = n.Shortcut,
                    Priority = NativePriority(full),
                    Native = true,
                    Run = Safe(n.Run),
                    Check = n.Check == null ? null : SafeCheck(n.Check),
                });
            }
            if (changed)
                SaveSet(PresentKey, present);
            return entries;
        }

        private static IEnumerable<Entry> ScriptableAssets()
        {
            foreach (Type t in TypeCache.GetTypesWithAttribute<CreateAssetMenuAttribute>())
            {
                CreateAssetMenuAttribute a;
                try { a = t.GetCustomAttribute<CreateAssetMenuAttribute>(); }
                catch { continue; }
                if (a == null || t.IsAbstract || !typeof(ScriptableObject).IsAssignableFrom(t))
                    continue;
                string rel = string.IsNullOrEmpty(a.menuName) ? ObjectNames.NicifyVariableName(t.Name) : a.menuName;
                string file = string.IsNullOrEmpty(a.fileName) ? "New " + ObjectNames.NicifyVariableName(t.Name) + ".asset" : a.fileName;
                if (!System.IO.Path.HasExtension(file))
                    file += ".asset";
                Type type = t;
                yield return new Entry
                {
                    Original = "Assets/Create/" + rel,
                    Rel = rel,
                    Top = rel.Split('/')[0],
                    Priority = a.order,
                    Run = Safe(() => ProjectWindowUtil.CreateAsset(ScriptableObject.CreateInstance(type), file)),
                };
            }
        }

        // ------------------------------------------------------------------ running moved entries

        private static void Invoke(MethodInfo m, bool perObject)
        {
            try
            {
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 0)
                    m.Invoke(null, null);
                else if (ps.Length == 1 && ps[0].ParameterType == typeof(MenuCommand))
                {
                    // The hierarchy right-click menu runs GameObject entries once per selected object.
                    Object[] sel = Selection.objects;
                    if (perObject && sel.Length > 1)
                        foreach (Object o in sel)
                            m.Invoke(null, new object[] { new MenuCommand(o) });
                    else
                        m.Invoke(null, new object[] { new MenuCommand(Selection.activeObject) });
                }
                else
                    Debug.LogWarning("[Menu Sorter] " + m.DeclaringType + "." + m.Name + " has parameters a menu cannot pass.");
            }
            catch (TargetInvocationException e) { Debug.LogException(e.InnerException ?? e); }
            catch (Exception e) { Debug.LogException(e); }
        }

        private static bool Validate(MethodInfo m)
        {
            try
            {
                ParameterInfo[] ps = m.GetParameters();
                object r = ps.Length == 0 ? m.Invoke(null, null)
                    : ps.Length == 1 && ps[0].ParameterType == typeof(MenuCommand) ? m.Invoke(null, new object[] { new MenuCommand(Selection.activeObject) })
                    : true;
                return !(r is bool b) || b;
            }
            catch { return true; }
        }

        private static Action Safe(Action a) => () =>
        {
            try { a(); }
            catch (Exception e) { Debug.LogException(e); }
        };

        private static Func<bool> SafeCheck(Func<bool> f) => () =>
        {
            try { return f(); }
            catch { return false; }
        };

        // ------------------------------------------------------------------ natives across script reloads

        // Native entries do not come back when Unity rebuilds its menus, so the sorter remembers (per editor session) which
        // ones existed, which it removed, and their priority, to put them back if they are no longer moved.
        private const string StartedKey = "Hapyr.MenuSorter.Started";
        private const string PresentKey = "Hapyr.MenuSorter.NativePresent";
        private const string RemovedKey = "Hapyr.MenuSorter.NativeRemoved";
        private const string PrioKey = "Hapyr.MenuSorter.NativePrio.";

        private static HashSet<string> LoadSet(string key) =>
            new HashSet<string>(SessionState.GetString(key, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

        private static void SaveSet(string key, HashSet<string> set) => SessionState.SetString(key, string.Join("\n", set));

        private static HashSet<string> RemovedNatives() => LoadSet(RemovedKey);

        private static int NativePriority(string full) => SessionState.GetInt(PrioKey + full, 20);

        private static void RememberPriority(string full)
        {
            try
            {
                int slash = full.LastIndexOf('/');
                if (GetItemsM == null || slash <= 0)
                    return;
                foreach (object item in (Array)GetItemsM.Invoke(null, new object[] { full.Substring(0, slash), false, false }))
                {
                    Type t = item.GetType();
                    object path = t.GetField("path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(item)
                                  ?? t.GetProperty("path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(item);
                    if (!(path is string p) || StripShortcut(p, out _) != full)
                        continue;
                    object prio = t.GetField("priority", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(item)
                                  ?? t.GetProperty("priority", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(item);
                    if (prio is int i)
                        SessionState.SetInt(PrioKey + full, i);
                    return;
                }
            }
            catch { /* default priority 20 */ }
        }

        // Natives removed earlier this session that no rule moves now go back to their original place.
        private static void RestoreUnmovedNatives()
        {
            HashSet<string> removed = RemovedNatives();
            if (removed.Count == 0)
                return;
            var moved = new HashSet<string>(Results.Values.SelectMany(r => r.Entries).Where(e => e.Target != null).Select(e => e.Original), StringComparer.Ordinal);
            foreach (string full in removed.ToList())
            {
                if (moved.Contains(full))
                    continue;
                string root = MatchRoot(full);
                NativeMenuItems.Native n = root == null ? null : NativeMenuItems.For(root).FirstOrDefault(x => root + "/" + x.Rel == full);
                if (n != null && !Exists(full))
                    Add(full, n.Shortcut, NativePriority(full), Safe(n.Run), n.Check == null ? null : SafeCheck(n.Check));
                removed.Remove(full);
            }
            SaveSet(RemovedKey, removed);
        }

        private static string MatchRoot(string full) =>
            full.StartsWith("Assets/Create/", StringComparison.Ordinal) ? "Assets/Create"
            : full.StartsWith("Assets/", StringComparison.Ordinal) ? "Assets" : null;

        // ------------------------------------------------------------------ helpers

        private static void RemoveIfEmpty(string menu)
        {
            try
            {
                if (!Exists(menu) || ExtractM == null)
                    return;
                if (ExtractM.Invoke(null, new object[] { menu }) is string[] left && left.Length == 0)
                    Remove(menu);
            }
            catch { /* an empty header is cosmetic */ }
        }

        /// <summary>"Tools/Do Thing %#d" -> "Tools/Do Thing" (shortcut "%#d").</summary>
        public static string StripShortcut(string path, out string shortcut)
        {
            shortcut = "";
            int i = path.LastIndexOf(' ');
            if (i <= 0 || i == path.Length - 1)
                return path;
            string tail = path.Substring(i + 1);
            if (tail.IndexOf('/') >= 0 || "%#&_^".IndexOf(tail[0]) < 0)
                return path;
            int k = 0;
            while (k < tail.Length && "%#&_^".IndexOf(tail[k]) >= 0)
                k++;
            if (k >= tail.Length)
                return path;
            shortcut = tail;
            return path.Substring(0, i).TrimEnd();
        }

        private static List<string> addonTops;

        /// <summary>Top-bar menus (next to File, Edit...) that add-ons created: candidates for "move into Tools".</summary>
        public static List<string> AddonTopMenus()
        {
            // The [MenuItem]s only change with a script reload, which also clears this cache (the settings page asks every repaint).
            if (addonTops != null)
                return addonTops;
            var unity = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "File", "Edit", "Assets", "GameObject", "Component", "Window", "Help", "Tools", "Jobs", "Services", "VRChat SDK" };
            var tops = new HashSet<string>(StringComparer.Ordinal);
            foreach (Attr a in Attrs())
            {
                int slash = a.Path.IndexOf('/');
                if (slash <= 0)
                    continue;
                string t = a.Path.Substring(0, slash);
                if (!unity.Contains(t) && !t.StartsWith("CONTEXT", StringComparison.Ordinal) && !t.StartsWith("internal", StringComparison.OrdinalIgnoreCase))
                    tops.Add(t);
            }
            return addonTops = tops.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
