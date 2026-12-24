using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// One convention of speed limit signs (#962), as data: a package's
    /// <c>signs/*.toml</c> names it and gives a set of signs for km/h
    /// (<c>[metric]</c>), for mph (<c>[imperial]</c>) or for both. A region
    /// kit picks one with <c>signs = "id"</c>; see docs/MODDING.md "Sign
    /// conventions". Pure.
    /// </summary>
    public sealed class SignConvention
    {
        public const string Folder = "signs/";

        /// <summary>The convention's id: lower case letters, digits and '-'.</summary>
        public string Id { get; private set; } = string.Empty;

        /// <summary>Its English name.</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>The signs in km/h; null when it has none.</summary>
        public SpeedSignStyle Metric { get; private set; }

        /// <summary>The signs in mph; null when it has none.</summary>
        public SpeedSignStyle Imperial { get; private set; }

        /// <summary>The set of signs in these units; null when the convention has none.</summary>
        public SpeedSignStyle For(UnitSystem units) => units == UnitSystem.Imperial ? Imperial : Metric;

        /// <summary>The set in these units, else the one it has: what a place that signs by this convention shows.</summary>
        public SpeedSignStyle Nearest(UnitSystem units) => For(units) ?? Metric ?? Imperial;

        /// <summary>Reads one file's text; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static SignConvention Parse(string where, string text, List<string> errors)
        {
            SignConvention Fail(string why)
            {
                errors?.Add($"{where}: {why}");
                return null;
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
                if (key != "id" && key != "name" && key != "metric" && key != "imperial") return Fail($"unknown key '{key}' (expected id, name, [metric] and [imperial])");
            }

            if (!(root.TryGetValue("id", out object id) && id is string idText && RegionKit.IsId(idText)))
            {
                return Fail("'id' must be 1 to 40 lower case letters, digits and '-', such as \"vienna\"");
            }

            if (!(root.TryGetValue("name", out object name) && name is string nameText) || nameText.Trim().Length == 0 || nameText.Length > 60)
            {
                return Fail("'name' must be a text of 1 to 60 characters");
            }

            var c = new SignConvention { Id = idText, Name = nameText.Trim() };
            if (root.TryGetValue("metric", out object metric))
            {
                c.Metric = RegionKit.ParseSigns(metric, "metric", false, idText, UnitSystem.Metric, out string bad);
                if (c.Metric == null) return Fail(bad);
            }

            if (root.TryGetValue("imperial", out object imperial))
            {
                c.Imperial = RegionKit.ParseSigns(imperial, "imperial", false, idText, UnitSystem.Imperial, out string bad);
                if (c.Imperial == null) return Fail(bad);
            }

            return c.Metric == null && c.Imperial == null ? Fail("it needs a [metric] or an [imperial] set of signs") : c;
        }
    }

    /// <summary>
    /// The sign conventions of the loaded packages (#962), in load order; a
    /// later package's convention takes the place of an earlier one of the
    /// same id. Pure.
    /// </summary>
    public sealed class SignConventions
    {
        /// <summary>The convention of a place whose region kit names none: the Vienna Convention's, the international one.</summary>
        public const string DefaultId = "vienna";

        /// <summary>The convention an invented map without a kit shows a player who reads mph: the United States'.</summary>
        public const string DefaultMilesId = "us";

        readonly List<SignConvention> m_All = new List<SignConvention>();

        /// <summary>The running game's conventions; empty until its packages are loaded.</summary>
        public static SignConventions Current { get; set; } = new SignConventions();

        public IReadOnlyList<SignConvention> All => m_All;

        /// <summary>Adds a convention, in the place of the one with its id.</summary>
        public void Add(SignConvention convention)
        {
            if (convention == null) return;
            int at = m_All.FindIndex(c => c.Id == convention.Id);
            if (at >= 0) m_All[at] = convention;
            else m_All.Add(convention);
        }

        /// <summary>The convention with an id, or null.</summary>
        public SignConvention Get(string id) => m_All.Find(c => c.Id == id);

        /// <summary>
        /// The signs of a place no kit gives any: the default convention's in these units, else those of
        /// <see cref="DefaultMilesId"/>, else of the first convention that has a set in them, else the default's
        /// own, else <see cref="SpeedSignStyles.Vienna"/>.
        /// </summary>
        public SpeedSignStyle Default(UnitSystem units)
        {
            SignConvention own = Get(DefaultId);
            SpeedSignStyle style = own?.For(units) ?? Get(DefaultMilesId)?.For(units);
            if (style != null) return style;
            foreach (SignConvention c in m_All)
            {
                style = c.For(units);
                if (style != null) return style;
            }

            return own?.Nearest(units) ?? SpeedSignStyles.Vienna;
        }

        /// <summary>Every <c>signs/*.toml</c> of the packages in load order. A broken file is left out and reported.</summary>
        public static SignConventions Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var result = new SignConventions();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(SignConvention.Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    result.Add(SignConvention.Parse($"{package.Id}: {path}", package.ReadText(path), errors));
                }
            }

            return result;
        }
    }
}
