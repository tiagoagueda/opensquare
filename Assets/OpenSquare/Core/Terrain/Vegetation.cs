using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Terrain
{
    /// <summary>What a wild plant drawn on the land is (issue #956): the part of a <see cref="Biome"/>'s lists it is picked from.</summary>
    public enum WildRole : byte
    {
        /// <summary>A tree of a conifer stand.</summary>
        Conifer = 0,

        /// <summary>A tree of a broadleaf stand.</summary>
        Broadleaf = 1,

        /// <summary>A lone tree out in the open, on heath or in a marsh.</summary>
        Lone = 2,

        /// <summary>A shrub of heath and scrub.</summary>
        Shrub = 3,

        /// <summary>A clump of reeds in a marsh.</summary>
        Reed = 4,

        /// <summary>A boulder or outcrop on bare rock.</summary>
        Rock = 5,
    }

    /// <summary>
    /// The wild plants of one kind of climate (issue #956): a package's <c>vegetation/*.toml</c>, data and no code,
    /// so a region kit can bring its own later (#962). It says where it grows (ranges of the annual mean temperature
    /// and the yearly rain) and, for each <see cref="WildRole"/>, the models drawn ("package/asset" ids). The rules of
    /// what covers the land (<see cref="LandCover"/>) stay the same everywhere; this only says what it looks like.
    /// Pure; tested in .NET (<c>VegetationTests</c>).
    /// </summary>
    public sealed class Biome
    {
        public const string Folder = "vegetation/";

        /// <summary>Most models one list may name.</summary>
        public const int MaxList = 16;

        public string Id { get; private set; } = string.Empty;

        /// <summary>English, for the docs and messages.</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>Breaks ties between biomes that both fit a climate: the higher wins.</summary>
        public int Priority { get; private set; }

        /// <summary>The annual mean air temperature it grows in, °C.</summary>
        public float AnnualMin { get; private set; }

        public float AnnualMax { get; private set; }

        /// <summary>The yearly rain it grows in, mm.</summary>
        public float RainMin { get; private set; }

        public float RainMax { get; private set; }

        /// <summary>The package the file came from, for messages.</summary>
        public string Source { get; private set; } = string.Empty;

        readonly string[][] m_Models = new string[6][];

        static readonly string[] s_RoleKeys = { "conifers", "broadleaves", "lone", "shrubs", "reeds", "rocks" };

        static readonly HashSet<string> s_Keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "priority", "annual", "rain", "conifers", "broadleaves", "lone", "shrubs", "reeds", "rocks",
        };

        Biome()
        {
            for (int i = 0; i < m_Models.Length; i++) m_Models[i] = Array.Empty<string>();
        }

        /// <summary>The models of a role, "package/asset" ids; empty when the biome draws none.</summary>
        public IReadOnlyList<string> Models(WildRole role) => m_Models[(int)role];

        /// <summary>How far a climate lies outside the biome's ranges: 0 inside, about 1 for 5 °C or twice the rain off.</summary>
        public float Distance(float annualMean, float rain)
        {
            float d = 0f;
            if (annualMean < AnnualMin) d += (AnnualMin - annualMean) / 5f;
            else if (annualMean > AnnualMax) d += (annualMean - AnnualMax) / 5f;
            float r = Math.Max(1f, rain);
            if (r < RainMin) d += (float)Math.Log(RainMin / r, 2.0);
            else if (r > RainMax) d += (float)Math.Log(r / RainMax, 2.0);
            return d;
        }

        /// <summary>Reads one file's text; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static Biome Parse(string where, string text, List<string> errors)
        {
            Biome Fail(string why)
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
                if (!s_Keys.Contains(key)) return Fail($"unknown key '{key}'");
            }

            var biome = new Biome { Source = where };
            if (!(root.TryGetValue("id", out object id) && id is string idText && Regions.RegionKit.IsId(idText)))
                return Fail("'id' must be 1 to 40 lower case letters, digits and '-', such as \"temperate\"");
            biome.Id = idText;
            if (!(root.TryGetValue("name", out object name) && name is string nameText && nameText.Length > 0 && nameText.Length <= 80))
                return Fail("'name' must be a text of 1 to 80 characters");
            biome.Name = nameText;
            if (root.TryGetValue("priority", out object priority))
            {
                if (!(priority is long p) || p < -1000 || p > 1000) return Fail("'priority' must be a whole number from -1000 to 1000");
                biome.Priority = (int)p;
            }

            if (!Range(root, "annual", -60f, 60f, out float a0, out float a1)) return Fail("'annual' must be [lowest, highest], °C from -60 to 60");
            if (!Range(root, "rain", 0f, 20000f, out float r0, out float r1)) return Fail("'rain' must be [least, most], mm a year from 0 to 20000");
            biome.AnnualMin = a0;
            biome.AnnualMax = a1;
            biome.RainMin = r0;
            biome.RainMax = r1;

            for (int i = 0; i < s_RoleKeys.Length; i++)
            {
                if (!root.TryGetValue(s_RoleKeys[i], out object value)) continue;
                if (!(value is List<object> list) || list.Count > MaxList) return Fail($"'{s_RoleKeys[i]}' must be a list of at most {MaxList} \"package/asset\" ids");
                var models = new string[list.Count];
                for (int k = 0; k < list.Count; k++)
                {
                    if (!(list[k] is string model) || !IsModelId(model)) return Fail($"'{s_RoleKeys[i]}' must name models as \"package/asset\"");
                    models[k] = model;
                }

                biome.m_Models[i] = models;
            }

            return biome;
        }

        static bool IsModelId(string id)
        {
            int slash = id.IndexOf('/');
            return slash > 0 && slash < id.Length - 1 && id.IndexOf('/', slash + 1) < 0 && id.Trim().Length == id.Length;
        }

        static bool Range(Dictionary<string, object> root, string key, float lo, float hi, out float min, out float max)
        {
            min = max = 0f;
            if (!(root.TryGetValue(key, out object value) && value is List<object> list && list.Count == 2)) return false;
            if (!Number(list[0], out min) || !Number(list[1], out max)) return false;
            return min >= lo && max <= hi && min <= max;
        }

        static bool Number(object value, out float number)
        {
            switch (value)
            {
                case long l:
                    number = l;
                    return true;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                    number = (float)d;
                    return true;
                default:
                    number = 0f;
                    return false;
            }
        }
    }

    /// <summary>
    /// The biomes of the loaded packages (issue #956): a later package's biome replaces an earlier one of the same id.
    /// <see cref="For"/> picks the one a climate fits.
    /// </summary>
    public sealed class VegetationCatalog
    {
        readonly Dictionary<string, Biome> m_ById = new Dictionary<string, Biome>(StringComparer.Ordinal);
        readonly List<Biome> m_Order = new List<Biome>();

        /// <summary>The running game's biomes; empty until its packages are loaded.</summary>
        public static VegetationCatalog Current { get; set; } = new VegetationCatalog();

        public int Count => m_Order.Count;

        public IReadOnlyList<Biome> All => m_Order;

        /// <summary>Adds a biome, replacing the one with its id.</summary>
        public void Add(Biome biome)
        {
            if (biome == null) return;
            if (m_ById.TryGetValue(biome.Id, out Biome old)) m_Order.Remove(old);
            m_ById[biome.Id] = biome;
            m_Order.Add(biome);
        }

        public Biome Get(string id) => id != null && m_ById.TryGetValue(id, out Biome biome) ? biome : null;

        /// <summary>
        /// The biome a climate fits: the one it lies inside, or nearest to (<see cref="Biome.Distance"/>); among
        /// those as near, the higher priority, then the later loaded. Null when there are none.
        /// </summary>
        public Biome For(float annualMean, float rain)
        {
            Biome best = null;
            float bestDistance = float.MaxValue;
            foreach (Biome b in m_Order)
            {
                float d = b.Distance(annualMean, rain);
                if (best == null || d < bestDistance - 1e-4f || Math.Abs(d - bestDistance) <= 1e-4f && b.Priority >= best.Priority)
                {
                    best = b;
                    bestDistance = d;
                }
            }

            return best;
        }

        /// <summary>The biome for a map's climate.</summary>
        public Biome For(in CoverClimate climate) => For(climate.MeanTemperature, climate.Precipitation);

        /// <summary>Every <c>vegetation/*.toml</c> of the packages in load order; a broken file is left out and reported.</summary>
        public static VegetationCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var catalog = new VegetationCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(Biome.Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    catalog.Add(Biome.Parse($"{package.Id}: {path}", package.ReadText(path), errors));
                }
            }

            return catalog;
        }
    }
}
