using System;
using System.Collections.Generic;
using OpenSquare.Core.Regions;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The region looks of a catalogue (#962): assets that are only another
    /// asset's look where their region is home (<see cref="AssetDefinition.LookOf"/>),
    /// by the asset they are drawn in place of, in load order. A look of a
    /// look, of an asset of another type, or of an asset that is not loaded is
    /// never drawn. Pure.
    /// </summary>
    public sealed class RegionLookTable
    {
        public static readonly RegionLookTable Empty = new RegionLookTable();

        readonly Dictionary<uint, List<CatalogAsset>> m_Looks = new Dictionary<uint, List<CatalogAsset>>();

        /// <summary>How many assets have a look for some region.</summary>
        public int Count => m_Looks.Count;

        /// <summary>The full id a look names: as written, or in its own package when it gives the asset's id alone.</summary>
        public static string BaseIdOf(CatalogAsset look)
        {
            string of = look?.Definition.LookOf;
            if (string.IsNullOrEmpty(of)) return null;
            return of.Contains('/') ? of : AssetDefinition.FullId(look.Package?.Id ?? string.Empty, of);
        }

        public static RegionLookTable Build(AssetCatalog catalog, List<string> errors = null)
        {
            var result = new RegionLookTable();
            foreach (CatalogAsset a in catalog.All)
            {
                string of = BaseIdOf(a);
                if (of == null) continue;
                CatalogAsset b = catalog.Find(of);
                string wrong = b == null ? $"look_of names {of}, which is not loaded"
                    : b == a ? "an asset cannot be a look of itself"
                    : b.Definition.LookOf.Length > 0 ? $"{of} is itself a region look: name the asset it is a look of"
                    : b.Definition.Type != a.Definition.Type ? $"{of} is not of the same type"
                    : null;
                if (wrong != null)
                {
                    errors?.Add($"{a.FullId}: {wrong}; the look is never drawn");
                    continue;
                }

                if (!result.m_Looks.TryGetValue(b.Key, out List<CatalogAsset> looks)) result.m_Looks[b.Key] = looks = new List<CatalogAsset>();
                looks.Add(a);
            }

            return result;
        }

        /// <summary>
        /// The look to draw for each asset that has one in these home regions, the most important
        /// first: of the first region that has a look, one that names the map's country
        /// (<paramref name="country"/>, empty when not known), else one its <c>countries</c> allow
        /// there; the first in load order of several.
        /// </summary>
        public Dictionary<uint, CatalogAsset> Choose(IReadOnlyList<string> regions, string country)
        {
            var result = new Dictionary<uint, CatalogAsset>();
            foreach (KeyValuePair<uint, List<CatalogAsset>> pair in m_Looks)
            {
                CatalogAsset chosen = null;
                for (int r = 0; r < regions.Count && chosen == null; r++)
                {
                    string region = regions[r];
                    foreach (CatalogAsset a in pair.Value)
                    {
                        if (Array.IndexOf(a.Definition.Regions, region) < 0) continue;
                        string[] countries = a.Definition.Countries;
                        bool named = !string.IsNullOrEmpty(country) && Array.IndexOf(countries, country) >= 0;
                        if (named)
                        {
                            chosen = a;
                            break;
                        }

                        if (chosen == null && (countries.Length == 0 || string.IsNullOrEmpty(country))) chosen = a;
                    }
                }

                if (chosen != null) result[pair.Key] = chosen;
            }

            return result;
        }
    }

    /// <summary>
    /// Which region look the running game draws in place of an asset (#962).
    /// Looks follow the game's home regions only: its map's place, else its
    /// ruleset's (Tiago, 22 Dec 2026). Regions a sandbox player adds never
    /// change a look, and with every region home the assets are drawn as they
    /// are. Presentation only: saves and the simulation keep the asset's own
    /// key and never ask here.
    /// </summary>
    public static class RegionLooks
    {
        static string[] s_Home = Array.Empty<string>();
        static string s_Country = string.Empty;
        static AssetCatalog s_For;
        static Dictionary<uint, CatalogAsset> s_Shown = new Dictionary<uint, CatalogAsset>();

        /// <summary>The home regions looks are taken from, the most important first; empty when every asset is drawn as it is.</summary>
        public static IReadOnlyList<string> Home => s_Home;

        /// <summary>Changes whenever the home regions do, so views know to draw again.</summary>
        public static int Version { get; private set; }

        /// <summary>
        /// Sets the home regions of the running game and its map's country. <paramref name="first"/>
        /// (the region of the kit in force) goes before the others, which keep their order. None, or
        /// every region: no looks.
        /// </summary>
        public static void Set(IReadOnlyList<string> home, string first, string country)
        {
            var regions = new List<string>();
            foreach (string r in home ?? Array.Empty<string>())
            {
                if (WorldRegions.IsId(r) && !regions.Contains(r)) regions.Add(r);
            }

            if (regions.Count >= WorldRegions.Count) regions.Clear();
            if (first != null && regions.Remove(first)) regions.Insert(0, first);
            string nextCountry = (country ?? string.Empty).Trim().ToUpperInvariant();
            bool same = regions.Count == s_Home.Length && nextCountry == s_Country;
            for (int i = 0; same && i < s_Home.Length; i++) same = regions[i] == s_Home[i];
            if (same) return;
            s_Home = regions.ToArray();
            s_Country = nextCountry;
            s_For = null;
            Version++;
        }

        /// <summary>No looks (a game ends, a test starts).</summary>
        public static void Reset() => Set(null, null, string.Empty);

        static Dictionary<uint, CatalogAsset> Shown()
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (!ReferenceEquals(catalog, s_For))
            {
                s_Shown = catalog.Looks.Choose(s_Home, s_Country);
                s_For = catalog;
            }

            return s_Shown;
        }

        /// <summary>The key of the model to draw for an asset: its look's here, else its own.</summary>
        public static uint Of(uint key) => Shown().TryGetValue(key, out CatalogAsset look) ? look.Key : key;

        /// <summary>The full id of the asset whose picture stands for this one here: its look's, else the id as given.</summary>
        public static string Of(string fullId)
        {
            Dictionary<uint, CatalogAsset> shown = Shown();
            if (shown.Count == 0) return fullId;
            CatalogAsset asset = AssetCatalog.Current.Find(fullId);
            return asset != null && shown.TryGetValue(asset.Key, out CatalogAsset look) ? look.FullId : fullId;
        }
    }
}
