using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Zoning
{
    /// <summary>
    /// Which building tradition a country, a time zone or a place builds in
    /// (#962), as data: a package's <c>world-regions/styles.toml</c> (the
    /// game's is in core.regions) lists countries (ISO 3166) under
    /// <c>[countries]</c> and time zone names under <c>[zones]</c>, each by
    /// the style's id (<see cref="BuildingStyles.ById"/>), and boxes of
    /// latitude and longitude under <c>[[box]]</c>, tried in order before the
    /// zones. It only holds what is finer than a world region: elsewhere the
    /// style is the region's (<see cref="Regions.RegionPlaces"/>). Every
    /// package's file adds to the table in load order, a later one deciding
    /// for a country or a zone both name. Pure.
    /// </summary>
    public sealed class StylePlaces
    {
        public const string FilePath = "world-regions/styles.toml";

        /// <summary>Most boxes a table may hold.</summary>
        public const int MaxBoxes = 2000;

        struct Box
        {
            public double South, North, West, East;
            public BuildingRegion Style;
        }

        readonly Dictionary<string, BuildingRegion> m_Countries = new Dictionary<string, BuildingRegion>(StringComparer.Ordinal);
        readonly Dictionary<string, BuildingRegion> m_Zones = new Dictionary<string, BuildingRegion>(StringComparer.Ordinal);
        readonly List<Box> m_Boxes = new List<Box>();

        /// <summary>The running game's table; empty until its packages are loaded.</summary>
        public static StylePlaces Current { get; set; } = new StylePlaces();

        public int Count => m_Countries.Count + m_Zones.Count + m_Boxes.Count;

        /// <summary>The style of a country (ISO 3166, any case); generic when the table does not name it.</summary>
        public BuildingRegion OfCountry(string country)
        {
            string code = country?.Trim().ToUpperInvariant();
            return code != null && m_Countries.TryGetValue(code, out BuildingRegion style) ? style : BuildingRegion.Generic;
        }

        /// <summary>The style of a time zone ("Europe/Lisbon"); generic when the table does not name it.</summary>
        public BuildingRegion OfZone(string zone) =>
            zone != null && m_Zones.TryGetValue(zone, out BuildingRegion style) ? style : BuildingRegion.Generic;

        /// <summary>The style of the first box that holds a place; generic when none does.</summary>
        public BuildingRegion InBox(double latitude, double longitude)
        {
            foreach (Box b in m_Boxes)
            {
                if (latitude >= b.South && latitude <= b.North && longitude >= b.West && longitude <= b.East) return b.Style;
            }

            return BuildingRegion.Generic;
        }

        /// <summary>Adds one file's text; false, with the reason in <paramref name="errors"/>, when it is not sound (nothing of it is then added).</summary>
        public bool Add(string where, string text, List<string> errors)
        {
            bool Fail(string why)
            {
                errors?.Add($"{where}: {why}");
                return false;
            }

            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                return Fail(e.Message);
            }

            foreach (string key in root.Keys)
            {
                if (key != "countries" && key != "zones" && key != "box") return Fail($"unknown key '{key}' (expected [countries], [zones] and [[box]])");
            }

            if (!Lists(root, "countries", out Dictionary<string, BuildingRegion> countries, out string bad)) return Fail(bad);
            foreach (string code in countries.Keys)
            {
                if (code.Length != 2 || !(code[0] >= 'A' && code[0] <= 'Z' && code[1] >= 'A' && code[1] <= 'Z')) return Fail($"[countries]: '{code}' is not an ISO 3166 code of two upper case letters");
            }

            if (!Lists(root, "zones", out Dictionary<string, BuildingRegion> zones, out bad)) return Fail(bad);
            var boxes = new List<Box>();
            if (root.TryGetValue("box", out object boxValue))
            {
                if (!(boxValue is List<object> list)) return Fail("box must be written [[box]]");
                if (list.Count + m_Boxes.Count > MaxBoxes) return Fail($"more than {MaxBoxes} boxes");
                foreach (object o in list)
                {
                    int n = boxes.Count + 1;
                    if (!(o is Dictionary<string, object> b)) return Fail($"box {n} must be a table");
                    foreach (string key in b.Keys)
                    {
                        if (key != "style" && key != "south" && key != "north" && key != "west" && key != "east") return Fail($"box {n} has an unknown key '{key}'");
                    }

                    if (!(b.TryGetValue("style", out object s) && s is string id) || !Style(id, out BuildingRegion style)) return Fail($"box {n}: 'style' must be a building style's id, such as \"iberian\"");
                    if (!Number(b, "south", 90, out double south) || !Number(b, "north", 90, out double north) ||
                        !Number(b, "west", 180, out double west) || !Number(b, "east", 180, out double east) || south > north || west > east)
                    {
                        return Fail($"box {n} needs south and north (-90 to 90) and west and east (-180 to 180), the smaller first");
                    }

                    boxes.Add(new Box { South = south, North = north, West = west, East = east, Style = style });
                }
            }

            foreach (KeyValuePair<string, BuildingRegion> c in countries) m_Countries[c.Key] = c.Value;
            foreach (KeyValuePair<string, BuildingRegion> z in zones) m_Zones[z.Key] = z.Value;
            m_Boxes.AddRange(boxes);
            return true;
        }

        /// <summary>A table of style = [names]: each name and its style. A name may be in one list only.</summary>
        static bool Lists(Dictionary<string, object> root, string table, out Dictionary<string, BuildingRegion> result, out string bad)
        {
            result = new Dictionary<string, BuildingRegion>(StringComparer.Ordinal);
            bad = null;
            if (!root.TryGetValue(table, out object value)) return true;
            if (!(value is Dictionary<string, object> lists))
            {
                bad = $"[{table}] must be a table of style = [names]";
                return false;
            }

            foreach (KeyValuePair<string, object> entry in lists)
            {
                if (!Style(entry.Key, out BuildingRegion style))
                {
                    bad = $"[{table}] names an unknown building style '{entry.Key}'";
                    return false;
                }

                if (!(entry.Value is List<object> names))
                {
                    bad = $"[{table}] {entry.Key} must be a list of names";
                    return false;
                }

                foreach (object o in names)
                {
                    if (!(o is string name) || name.Length == 0)
                    {
                        bad = $"[{table}] {entry.Key} must be a list of names";
                        return false;
                    }

                    if (result.ContainsKey(name))
                    {
                        bad = $"[{table}] names '{name}' twice";
                        return false;
                    }

                    result[name] = style;
                }
            }

            return true;
        }

        static bool Style(string id, out BuildingRegion style)
        {
            BuildingStyle found = BuildingStyles.ById(id);
            style = found?.Region ?? BuildingRegion.Generic;
            return found != null;
        }

        static bool Number(Dictionary<string, object> table, string key, double most, out double value)
        {
            value = double.NaN;
            if (!table.TryGetValue(key, out object raw)) return false;
            if (raw is long l) value = l;
            else if (raw is double d) value = d;
            return value >= -most && value <= most;
        }

        /// <summary>The tables of the loaded packages, in load order. A broken file is left out and reported.</summary>
        public static StylePlaces Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var places = new StylePlaces();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (string.Equals(path, FilePath, StringComparison.Ordinal)) places.Add($"{package.Id}: {path}", package.ReadText(path), errors);
                }
            }

            return places;
        }
    }
}
