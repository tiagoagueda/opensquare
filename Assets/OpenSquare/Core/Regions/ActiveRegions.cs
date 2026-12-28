using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// The world regions whose content a game shows (#962): growth, the build
    /// menus, traffic and transit offer only assets with no <c>regions</c> or
    /// one of the active ones. Chosen when a game starts (<see cref="Resolve"/>)
    /// and saved with it (<c>GameSetup.Regions</c>, <c>core.game</c> version 10),
    /// so every machine shows the same. Pure.
    /// <para>
    /// Region first: where fewer than every region is active, a model the game
    /// picks by itself (a building that grows, a car in traffic) comes from the
    /// region's own models wherever one fits, and from the untagged base only
    /// where none does (<see cref="PreferTagged"/>). Build menus show both.
    /// </para>
    /// </summary>
    public static class ActiveRegions
    {
        static string[] s_Regions = Array.Empty<string>();
        static bool s_All = true;
        static string s_Country = string.Empty;

        /// <summary>The active regions (empty with <see cref="All"/>).</summary>
        public static IReadOnlyList<string> Regions => s_Regions;

        /// <summary>Every region shows: the sandbox switch, and the state outside a game (menus, tests).</summary>
        public static bool All => s_All;

        /// <summary>A real map's country (ISO 3166), which narrows assets that name <c>countries</c>; empty elsewhere.</summary>
        public static string Country => s_Country;

        /// <summary>The world regions the ruleset in force names (its <c>region</c>), set when it is activated; empty for none.</summary>
        public static IReadOnlyList<string> RulesetRegions { get; set; } = Array.Empty<string>();

        /// <summary>Changes with every <see cref="Set"/> that changes something, so cached lists know to refilter.</summary>
        public static int Version { get; private set; }

        /// <summary>
        /// Makes a set the running game's. With <paramref name="all"/> (the sandbox switch) or no
        /// region, everything shows. Unknown ids are dropped.
        /// </summary>
        public static void Set(IEnumerable<string> regions, bool all, string country)
        {
            var clean = new List<string>();
            if (regions != null)
            {
                foreach (string r in regions)
                {
                    if (WorldRegions.IsId(r) && !clean.Contains(r)) clean.Add(r);
                }
            }

            clean.Sort((a, b) => Array.IndexOf(WorldRegions.Ids, a).CompareTo(Array.IndexOf(WorldRegions.Ids, b)));
            bool everything = all || clean.Count == 0;
            string[] next = everything ? Array.Empty<string>() : clean.ToArray();
            string nextCountry = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (everything == s_All && nextCountry == s_Country && Same(next, s_Regions)) return;
            s_Regions = next;
            s_All = everything;
            s_Country = nextCountry;
            Version++;
            AssetAvailability.RulesChanged();
        }

        /// <summary>Back to every region (a game ends, a test starts).</summary>
        public static void Reset() => Set(null, true, string.Empty);

        static bool Same(string[] a, string[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }

            return true;
        }

        /// <summary>Whether a region is active (every one is with <see cref="All"/>).</summary>
        public static bool IsActive(string region) => s_All || Array.IndexOf(s_Regions, region) >= 0;

        /// <summary>Whether every one of the nine regions is active, by the switch or by name.</summary>
        public static bool Everything => s_All || s_Regions.Length >= WorldRegions.Count;

        /// <summary>
        /// Whether an asset shows: it names no region or an active one, and when it names
        /// countries and the game is on a real map of a known country, that country.
        /// </summary>
        public static bool Shows(AssetDefinition definition)
        {
            if (definition == null || s_All) return true;
            string[] regions = definition.Regions ?? Array.Empty<string>();
            if (regions.Length > 0)
            {
                bool any = false;
                foreach (string r in regions)
                {
                    if (Array.IndexOf(s_Regions, r) >= 0)
                    {
                        any = true;
                        break;
                    }
                }

                if (!any) return false;
            }

            string[] countries = definition.Countries ?? Array.Empty<string>();
            return countries.Length == 0 || s_Country.Length == 0 || Array.IndexOf(countries, s_Country) >= 0;
        }

        /// <summary>Whether region first applies: fewer than every region is active.</summary>
        public static bool PreferTagged => !Everything;

        /// <summary>Whether an asset is one of the active regions' own (it names a region and shows).</summary>
        public static bool IsOwn(AssetDefinition definition) =>
            definition != null && definition.Regions != null && definition.Regions.Length > 0 && Shows(definition);

        /// <summary>
        /// Whether an asset is made for the very country of a real map: it names the country, or its package is that
        /// country's (<see cref="AssetDefinition.Country"/>). Never where the country is not known.
        /// </summary>
        public static bool IsOfCountry(AssetDefinition definition) =>
            definition != null && s_Country.Length > 0
            && (Array.IndexOf(definition.Countries ?? Array.Empty<string>(), s_Country) >= 0 || string.Equals(definition.Country, s_Country, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Region first on a list the game picks from by itself: where fewer than every region
        /// is active and some entries are the regions' own, only those; otherwise the list as it is.
        /// Keeps the order. <paramref name="definitionOf"/> reads an entry's definition.
        /// </summary>
        public static void KeepOwnFirst<T>(List<T> candidates, Func<T, AssetDefinition> definitionOf)
        {
            if (candidates == null || candidates.Count < 2 || !PreferTagged) return;
            bool anyOwn = false;
            foreach (T c in candidates)
            {
                if (IsOwn(definitionOf(c)))
                {
                    anyOwn = true;
                    break;
                }
            }

            if (anyOwn) candidates.RemoveAll(c => !IsOwn(definitionOf(c)));
        }

        /// <summary>
        /// The active regions of a new game (Tiago's decisions, 22 Dec 2026):
        /// on a real map, its place (<paramref name="mapCountry"/>, else its centre, through
        /// <paramref name="places"/>); else the ruleset's regions, else its country's; else every
        /// region. In sandbox mode the player's extra picks join, and the every-region switch
        /// (<paramref name="all"/>) shows them all; outside sandbox both are ignored.
        /// </summary>
        public static string[] Resolve(RegionPlaces places, bool geographic, string mapCountry, double latitude, double longitude,
            IReadOnlyList<string> rulesetRegions, string rulesetCountry, IReadOnlyList<string> playerExtra, bool sandbox, ref bool all)
        {
            places = places ?? new RegionPlaces();
            var result = new List<string>();
            void AddAll(IEnumerable<string> ids)
            {
                if (ids == null) return;
                foreach (string id in ids)
                {
                    if (WorldRegions.IsId(id) && !result.Contains(id)) result.Add(id);
                }
            }

            if (geographic) AddAll(places.RegionsOfPlace(mapCountry, latitude, longitude));
            if (result.Count == 0) AddAll(rulesetRegions);
            if (result.Count == 0 && !string.IsNullOrEmpty(rulesetCountry)) AddAll(places.RegionsOfCountry(rulesetCountry));
            if (result.Count == 0) AddAll(WorldRegions.Ids);
            if (sandbox) AddAll(playerExtra);
            else all = false;
            result.Sort((a, b) => Array.IndexOf(WorldRegions.Ids, a).CompareTo(Array.IndexOf(WorldRegions.Ids, b)));
            return result.ToArray();
        }
    }
}
