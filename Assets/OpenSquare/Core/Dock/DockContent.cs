using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Dock
{
    /// <summary>
    /// Reads the packages' <c>dock</c> files (issue #459; docs/MODDING.md,
    /// "The build dock"): TOML files listed in the manifest under <c>dock</c>,
    /// each table one category, tab or section named by its path:
    /// <code>
    /// ["transport/space"]          # a tab of the Transport category
    /// name = "Spaceports"
    /// icon = "plane-takeoff"
    /// order = 9
    /// tools = ["transport.someone.spaceport*"]
    ///
    /// ["transport/rail/heritage"]  # a section of the Rail tab
    /// name = "Heritage railways"
    /// tools = ["transport.someone.steam-shed"]
    /// </code>
    /// A table naming one that exists changes only the keys it gives, and adds
    /// to its lists. A broken file or table is left out and reported, not the package.
    /// </summary>
    public static class DockContent
    {
        public const string ManifestKey = "dock";

        /// <summary>Most tables one file may hold, and most entries in one list.</summary>
        public const int MaxTables = 256, MaxList = 256;

        /// <summary>Longest tool pattern, name, icon or picture.</summary>
        public const int MaxText = 200;

        static readonly HashSet<string> s_Keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "name", "icon", "picture", "order", "key", "groups", "tools", "also", "modes",
        };

        /// <summary>The game's own dock, then each package's changes in load order.</summary>
        public static DockCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            DockCatalog dock = DockDefaults.Build();
            foreach (ModPackage package in loadOrder ?? Enumerable.Empty<ModPackage>())
            {
                AddPackage(dock, package, errors);
            }

            return dock;
        }

        /// <summary>The files a package's manifest lists under <c>dock</c>.</summary>
        public static IReadOnlyList<string> Files(ModManifest manifest, List<string> errors)
        {
            if (manifest?.Raw == null || !manifest.Raw.TryGetValue(ManifestKey, out object v)) return Array.Empty<string>();
            if (v is List<object> list && list.All(x => x is string s && s.Length > 0)) return list.Cast<string>().ToArray();
            errors.Add($"{manifest.Id}: '{ManifestKey}' must be a list of file names");
            return Array.Empty<string>();
        }

        /// <summary>Adds what each file a package lists under <c>dock</c> holds; returns how many tables were taken.</summary>
        public static int AddPackage(DockCatalog dock, ModPackage package, List<string> errors)
        {
            int count = 0;
            foreach (string path in Files(package.Manifest, errors))
            {
                string where = $"{package.Id}: {path}";
                string text;
                try
                {
                    if (!package.Exists(path))
                    {
                        errors.Add($"{where} is listed under {ManifestKey} but is not in the package");
                        continue;
                    }

                    text = package.ReadText(path);
                }
                catch (ModException e)
                {
                    errors.Add($"{where}: {e.Message}");
                    continue;
                }

                count += AddFile(dock, package.Id, where, text, errors);
            }

            return count;
        }

        /// <summary>Adds the tables of one file's text; <paramref name="where"/> starts its errors. Returns how many were taken.</summary>
        public static int AddFile(DockCatalog dock, string packageId, string where, string text, List<string> errors)
        {
            Dictionary<string, object> toml;
            try
            {
                toml = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                errors.Add($"{where}: {e.Message}");
                return 0;
            }

            var tables = new List<(string[] path, Dictionary<string, object> table)>();
            foreach (KeyValuePair<string, object> entry in toml)
            {
                if (!(entry.Value is Dictionary<string, object> table))
                {
                    errors.Add($"{where}: '{entry.Key}' must be a table such as [\"transport/rail\"]");
                    continue;
                }

                string[] path = entry.Key.Split('/');
                if (path.Length > 3 || !path.All(DockCatalog.IsValidId))
                {
                    errors.Add($"{where}: [\"{entry.Key}\"] must be a category, category/tab or category/tab/section of a-z, 0-9 and '-'");
                    continue;
                }

                if (tables.Count == MaxTables)
                {
                    errors.Add($"{where}: a file may hold at most {MaxTables} tables");
                    break;
                }

                tables.Add((path, table));
            }

            // Categories first, then tabs, then sections, so a file may add a tab to a category it adds.
            int taken = 0;
            foreach ((string[] path, Dictionary<string, object> table) in tables.OrderBy(t => t.path.Length))
            {
                if (Take(dock, packageId, $"{where}: [\"{string.Join("/", path)}\"]", path, table, errors)) taken++;
            }

            return taken;
        }

        static bool Take(DockCatalog dock, string packageId, string where, string[] path, Dictionary<string, object> table, List<string> errors)
        {
            foreach (string key in table.Keys)
            {
                if (!s_Keys.Contains(key))
                {
                    errors.Add($"{where}: unknown key '{key}' (known: {string.Join(", ", s_Keys)})");
                    return false;
                }
            }

            if (!Read(table, where, errors, out Fields f)) return false;
            switch (path.Length)
            {
                case 1:
                {
                    if (f.Groups != null || f.Tools != null || f.Also != null || f.Modes != null)
                    {
                        errors.Add($"{where}: a category holds tabs, not groups, tools or modes");
                        return false;
                    }

                    DockCategory c = dock.Category(path[0]);
                    if (c == null)
                    {
                        if (f.Name == null) return Missing(where, errors);
                        c = new DockCategory { Id = path[0] };
                    }

                    c.Name = f.Name ?? c.Name;
                    c.Icon = f.Icon ?? c.Icon;
                    c.Picture = f.Picture ?? c.Picture;
                    c.Order = f.Order ?? c.Order;
                    c.Key = f.Key ?? c.Key;
                    c.Package = packageId;
                    dock.Add(c);
                    return true;
                }

                case 2:
                {
                    if (dock.Category(path[0]) == null)
                    {
                        errors.Add($"{where}: there is no category '{path[0]}'");
                        return false;
                    }

                    DockTab t = dock.Tab(path[0], path[1]);
                    if (t == null)
                    {
                        if (f.Name == null) return Missing(where, errors);
                        t = new DockTab { Category = path[0], Id = path[1], Order = int.MaxValue / 2 };
                    }

                    t.Name = f.Name ?? t.Name;
                    t.Icon = f.Icon ?? t.Icon;
                    t.Picture = f.Picture ?? t.Picture;
                    t.Order = f.Order ?? t.Order;
                    t.Key = f.Key ?? t.Key;
                    t.Package = packageId;
                    if (f.Groups != null)
                    {
                        // A group goes to one tab: the latest to claim it.
                        foreach (DockTab other in dock.AllTabs) other.Groups.RemoveAll(f.Groups.Contains);
                        t.Groups.AddRange(f.Groups);
                    }

                    if (f.Modes != null) Unclaim(dock, f.Modes);
                    Append(t.Tools, f.Tools);
                    Append(t.Also, f.Also);
                    Append(t.Modes, f.Modes);
                    dock.Add(t);
                    return true;
                }

                default:
                {
                    if (dock.Tab(path[0], path[1]) == null)
                    {
                        errors.Add($"{where}: there is no tab '{path[0]}/{path[1]}'");
                        return false;
                    }

                    if (f.Groups != null)
                    {
                        errors.Add($"{where}: a section takes tools, not groups (give the groups to its tab)");
                        return false;
                    }

                    DockSection s = dock.Section(path[0], path[1], path[2]);
                    if (s == null)
                    {
                        if (f.Name == null) return Missing(where, errors);
                        s = new DockSection { Category = path[0], Tab = path[1], Id = path[2], Order = int.MaxValue / 2 };
                    }

                    if (f.Key != null)
                    {
                        errors.Add($"{where}: a section has no key of its own");
                        return false;
                    }

                    s.Name = f.Name ?? s.Name;
                    s.Icon = f.Icon ?? s.Icon;
                    s.Picture = f.Picture ?? s.Picture;
                    s.Order = f.Order ?? s.Order;
                    s.Package = packageId;
                    if (f.Modes != null) Unclaim(dock, f.Modes);
                    Append(s.Tools, f.Tools);
                    Append(s.Also, f.Also);
                    Append(s.Modes, f.Modes);
                    dock.Add(s);
                    return true;
                }
            }
        }

        // A mode is for one tab or section: the latest to claim it.
        static void Unclaim(DockCatalog dock, List<string> modes)
        {
            foreach (DockTab t in dock.AllTabs) t.Modes.RemoveAll(modes.Contains);
            foreach (DockSection s in dock.AllSections) s.Modes.RemoveAll(modes.Contains);
        }

        static void Append(List<string> into, List<string> items)
        {
            if (items == null) return;
            foreach (string item in items)
            {
                if (!into.Contains(item)) into.Add(item);
            }
        }

        static bool Missing(string where, List<string> errors)
        {
            errors.Add($"{where}: a new entry needs a name");
            return false;
        }

        sealed class Fields
        {
            public string Name, Icon, Picture, Key;
            public int? Order;
            public List<string> Groups, Tools, Also, Modes;
        }

        static bool Read(Dictionary<string, object> table, string where, List<string> errors, out Fields f)
        {
            f = new Fields();
            bool ok = Text(table, "name", where, errors, out f.Name)
                      & Text(table, "icon", where, errors, out f.Icon)
                      & Text(table, "picture", where, errors, out f.Picture)
                      & Text(table, "key", where, errors, out f.Key)
                      & List(table, "groups", where, errors, out f.Groups)
                      & List(table, "tools", where, errors, out f.Tools)
                      & List(table, "also", where, errors, out f.Also)
                      & List(table, "modes", where, errors, out f.Modes);
            if (table.TryGetValue("order", out object order))
            {
                if (order is long n && n >= -1_000_000 && n <= 1_000_000) f.Order = (int)n;
                else
                {
                    errors.Add($"{where}: 'order' must be a whole number between -1000000 and 1000000");
                    ok = false;
                }
            }

            if (f.Modes != null && !f.Modes.All(DockCatalog.IsValidId))
            {
                errors.Add($"{where}: 'modes' are kebab-case ids such as \"light-rail\"");
                ok = false;
            }

            if ((f.Tools ?? new List<string>()).Concat(f.Also ?? new List<string>()).Any(p => p.IndexOf('*') >= 0 && p.IndexOf('*') != p.Length - 1))
            {
                errors.Add($"{where}: a tool pattern may have a '*' only at its end");
                ok = false;
            }

            return ok;
        }

        static bool Text(Dictionary<string, object> table, string key, string where, List<string> errors, out string value)
        {
            value = null;
            if (!table.TryGetValue(key, out object v)) return true;
            if (v is string s && s.Length > 0 && s.Length <= MaxText)
            {
                value = s;
                return true;
            }

            errors.Add($"{where}: '{key}' must be text of 1 to {MaxText} characters");
            return false;
        }

        static bool List(Dictionary<string, object> table, string key, string where, List<string> errors, out List<string> value)
        {
            value = null;
            if (!table.TryGetValue(key, out object v)) return true;
            if (v is List<object> list && list.Count <= MaxList && list.All(x => x is string s && s.Length > 0 && s.Length <= MaxText))
            {
                value = list.Cast<string>().ToList();
                return true;
            }

            errors.Add($"{where}: '{key}' must be a list of at most {MaxList} texts of 1 to {MaxText} characters");
            return false;
        }
    }
}
