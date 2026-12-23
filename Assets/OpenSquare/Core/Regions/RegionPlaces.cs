using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// Which world region a place is in (#962), as data: a package's
    /// <c>world-regions/places.toml</c> (the game's is in core.regions) lists
    /// each region's countries (ISO 3166) under <c>[countries]</c>, and boxes of
    /// latitude and longitude under <c>[[box]]</c> for a map whose country is
    /// not known. A country may be in two regions (Turkey and Cyprus are in
    /// Europe and the Middle East). Boxes are tried in the order they are
    /// read, the first that holds the place wins, so a small box goes before a
    /// big one round it. Every package's file adds to the table, in load
    /// order. Replaces the time-zone guess (<c>BuildingStyles.RegionOfZone</c>)
    /// for the active region. Pure.
    /// </summary>
    public sealed class RegionPlaces
    {
        public const string FilePath = "world-regions/places.toml";

        /// <summary>Most boxes a table may hold.</summary>
        public const int MaxBoxes = 2000;

        struct Box
        {
            public double South, North, West, East;
            public string[] Regions;

            // A box may cross the antimeridian: west greater than east.
            public bool Holds(double latitude, double longitude) =>
                latitude >= South && latitude <= North &&
                (West <= East ? longitude >= West && longitude <= East : longitude >= West || longitude <= East);
        }

        readonly Dictionary<string, List<string>> m_ByCountry = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        readonly List<Box> m_Boxes = new List<Box>();

        /// <summary>The running game's table; empty until its packages are loaded (no place is then known).</summary>
        public static RegionPlaces Current { get; set; } = new RegionPlaces();

        public int CountryCount => m_ByCountry.Count;
        public int BoxCount => m_Boxes.Count;

        /// <summary>The regions a country (ISO 3166, any case) is in, in the order the file names them; empty when unknown.</summary>
        public IReadOnlyList<string> RegionsOfCountry(string country)
        {
            string code = country?.Trim().ToUpperInvariant();
            return code != null && m_ByCountry.TryGetValue(code, out List<string> regions) ? regions : (IReadOnlyList<string>)Array.Empty<string>();
        }

        /// <summary>The regions of the first box that holds a place; empty when none does or the place is not a number.</summary>
        public IReadOnlyList<string> RegionsAt(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsNaN(longitude)) return Array.Empty<string>();
            foreach (Box b in m_Boxes)
            {
                if (b.Holds(latitude, longitude)) return b.Regions;
            }

            return Array.Empty<string>();
        }

        /// <summary>The regions of a real map: its country's (from its territory), else its centre's box.</summary>
        public IReadOnlyList<string> RegionsOfPlace(string country, double latitude, double longitude)
        {
            IReadOnlyList<string> byCountry = RegionsOfCountry(country);
            return byCountry.Count > 0 ? byCountry : RegionsAt(latitude, longitude);
        }

        /// <summary>Every country the table puts in a region, in ordinal order.</summary>
        public List<string> CountriesOf(string region)
        {
            var result = new List<string>();
            foreach (KeyValuePair<string, List<string>> c in m_ByCountry)
            {
                if (c.Value.Contains(region)) result.Add(c.Key);
            }

            result.Sort(StringComparer.Ordinal);
            return result;
        }

        /// <summary>Adds one file's text; false, with the reasons in <paramref name="errors"/>, when it is not sound (nothing of it is then added).</summary>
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
                if (key != "countries" && key != "box") return Fail($"unknown key '{key}' (expected [countries] and [[box]])");
            }

            var countries = new List<(string code, string region)>();
            if (root.TryGetValue("countries", out object countriesValue))
            {
                if (!(countriesValue is Dictionary<string, object> table)) return Fail("[countries] must be a table of region = [countries]");
                foreach (KeyValuePair<string, object> r in table)
                {
                    if (!WorldRegions.IsId(r.Key)) return Fail($"[countries] names an unknown region '{r.Key}' (expected {string.Join(", ", WorldRegions.Ids)})");
                    if (!(r.Value is List<object> list)) return Fail($"[countries] {r.Key} must be a list of ISO 3166 codes");
                    foreach (object o in list)
                    {
                        if (!(o is string code) || code.Length != 2 || !(code[0] >= 'A' && code[0] <= 'Z' && code[1] >= 'A' && code[1] <= 'Z'))
                        {
                            return Fail($"[countries] {r.Key}: '{o}' is not an ISO 3166 code of two upper case letters");
                        }

                        countries.Add((code, r.Key));
                    }
                }
            }

            var boxes = new List<Box>();
            if (root.TryGetValue("box", out object boxValue))
            {
                if (!(boxValue is List<object> list)) return Fail("box must be written [[box]]");
                if (list.Count + m_Boxes.Count > MaxBoxes) return Fail($"more than {MaxBoxes} boxes");
                int n = 0;
                foreach (object o in list)
                {
                    n++;
                    if (!(o is Dictionary<string, object> b)) return Fail($"box {n} must be a table");
                    foreach (string key in b.Keys)
                    {
                        if (key != "region" && key != "south" && key != "north" && key != "west" && key != "east") return Fail($"box {n} has an unknown key '{key}'");
                    }

                    string[] regions;
                    if (b.TryGetValue("region", out object rv) && rv is string one) regions = WorldRegions.IsId(one) ? new[] { one } : null;
                    else if (rv is List<object> many)
                    {
                        var ids = new List<string>();
                        foreach (object m in many) ids.Add(m as string);
                        regions = WorldRegions.Parse(ids, out _);
                    }
                    else regions = null;

                    if (regions == null) return Fail($"box {n}: 'region' must be one of {string.Join(", ", WorldRegions.Ids)}, or a list of them");
                    if (!Number(b, "south", -90, 90, out double south) || !Number(b, "north", -90, 90, out double north) ||
                        !Number(b, "west", -180, 180, out double west) || !Number(b, "east", -180, 180, out double east) || south > north)
                    {
                        return Fail($"box {n} needs south and north (-90 to 90, south first) and west and east (-180 to 180)");
                    }

                    boxes.Add(new Box { South = south, North = north, West = west, East = east, Regions = regions });
                }
            }

            foreach ((string code, string region) in countries)
            {
                if (!m_ByCountry.TryGetValue(code, out List<string> regions)) m_ByCountry[code] = regions = new List<string>();
                if (!regions.Contains(region)) regions.Add(region);
            }

            m_Boxes.AddRange(boxes);
            return true;
        }

        static bool Number(Dictionary<string, object> table, string key, double min, double max, out double value)
        {
            value = double.NaN;
            if (!table.TryGetValue(key, out object raw)) return false;
            if (raw is long l) value = l;
            else if (raw is double d) value = d;
            return value >= min && value <= max;
        }

        /// <summary>The tables of the loaded packages, in load order. A broken file is left out and reported.</summary>
        public static RegionPlaces Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var places = new RegionPlaces();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!string.Equals(path, FilePath, StringComparison.Ordinal)) continue;
                    places.Add($"{package.Id}: {path}", package.ReadText(path), errors);
                }
            }

            return places;
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} countries, {1} boxes", m_ByCountry.Count, m_Boxes.Count);
    }
}
