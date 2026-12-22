using System;
using System.Collections.Generic;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// The nine world regions content is made for (#962, plan #920): the ids
    /// assets name in <c>regions = [...]</c>, kits in <c>region = "..."</c> and
    /// rulesets in <c>region</c>. Which countries and places belong to each is
    /// data (<see cref="RegionPlaces"/>, core.regions); the ids are code, so an
    /// asset can be checked before any package loads. See docs/ASSETS.md
    /// "Worldwide content". Pure.
    /// </summary>
    public static class WorldRegions
    {
        public const string Europe = "europe";
        public const string NorthAmerica = "north-america";
        public const string LatinAmerica = "latin-america";
        public const string EastAsia = "east-asia";
        public const string SouthEastAsia = "south-east-asia";
        public const string SouthAsia = "south-asia";
        public const string MiddleEast = "middle-east";
        public const string Africa = "africa";
        public const string Oceania = "oceania";

        /// <summary>Every region id, in the order the new-game page shows them.</summary>
        public static readonly string[] Ids =
        {
            Europe, NorthAmerica, LatinAmerica, EastAsia, SouthEastAsia, SouthAsia, MiddleEast, Africa, Oceania,
        };

        static readonly string[] s_Names =
        {
            "Europe", "North America", "Latin America", "East Asia", "South-East Asia", "South Asia",
            "Middle East and North Africa", "Sub-Saharan Africa", "Oceania",
        };

        public static int Count => Ids.Length;

        /// <summary>Whether a text is one of the nine ids (exact, lower case).</summary>
        public static bool IsId(string id) => id != null && Array.IndexOf(Ids, id) >= 0;

        /// <summary>The English name of a region (translated where it is shown); the id itself for an unknown one.</summary>
        public static string NameOf(string id)
        {
            int i = id == null ? -1 : Array.IndexOf(Ids, id);
            return i < 0 ? id ?? string.Empty : s_Names[i];
        }

        /// <summary>
        /// Reads a list of region ids (an asset's <c>regions</c>, a ruleset's <c>region</c>): null with
        /// the reason when an entry is not one of the nine, is repeated, or the list is empty.
        /// </summary>
        public static string[] Parse(IEnumerable<string> ids, out string bad)
        {
            bad = null;
            var result = new List<string>();
            if (ids != null)
            {
                foreach (string id in ids)
                {
                    if (!IsId(id))
                    {
                        bad = $"unknown region '{id}' (expected {string.Join(", ", Ids)})";
                        return null;
                    }

                    if (result.Contains(id))
                    {
                        bad = $"region '{id}' is named twice";
                        return null;
                    }

                    result.Add(id);
                }
            }

            if (result.Count == 0)
            {
                bad = "a list of regions may not be empty (leave the key out for every region)";
                return null;
            }

            return result.ToArray();
        }

        /// <summary>
        /// Reads a list of ISO 3166 country codes (an asset's <c>countries</c>): upper case, two letters,
        /// no repeats; null with the reason otherwise.
        /// </summary>
        public static string[] ParseCountries(IEnumerable<string> codes, out string bad)
        {
            bad = null;
            var result = new List<string>();
            if (codes != null)
            {
                foreach (string code in codes)
                {
                    if (code == null || code.Length != 2 || !(code[0] >= 'A' && code[0] <= 'Z' && code[1] >= 'A' && code[1] <= 'Z'))
                    {
                        bad = $"country '{code}' is not an ISO 3166 code of two upper case letters, such as \"JP\"";
                        return null;
                    }

                    if (result.Contains(code))
                    {
                        bad = $"country '{code}' is named twice";
                        return null;
                    }

                    result.Add(code);
                }
            }

            if (result.Count == 0)
            {
                bad = "a list of countries may not be empty (leave the key out for the whole region)";
                return null;
            }

            return result.ToArray();
        }

        /// <summary>The region a building tradition belongs to; null for <see cref="BuildingRegion.Generic"/> (every region).</summary>
        public static string RegionOf(BuildingRegion style)
        {
            switch (style)
            {
                case BuildingRegion.Iberian:
                case BuildingRegion.LowCountries:
                case BuildingRegion.British:
                case BuildingRegion.Nordic:
                case BuildingRegion.CentralEurope:
                case BuildingRegion.Mediterranean:
                    return Europe;
                case BuildingRegion.NorthAmerica: return NorthAmerica;
                case BuildingRegion.LatinAmerica: return LatinAmerica;
                case BuildingRegion.EastAsia: return EastAsia;
                case BuildingRegion.SouthEastAsia: return SouthEastAsia;
                case BuildingRegion.SouthAsia: return SouthAsia;
                case BuildingRegion.MiddleEast: return MiddleEast;
                case BuildingRegion.Africa: return Africa;
                case BuildingRegion.Oceania: return Oceania;
                default: return null;
            }
        }

        /// <summary>
        /// The building tradition a region builds in when nothing finer is known (Europe's styles
        /// go by country, <see cref="BuildingStyles.RegionOfCountry"/>): Generic for Europe and an unknown id.
        /// </summary>
        public static BuildingRegion StyleOf(string region)
        {
            switch (region)
            {
                case NorthAmerica: return BuildingRegion.NorthAmerica;
                case LatinAmerica: return BuildingRegion.LatinAmerica;
                case EastAsia: return BuildingRegion.EastAsia;
                case SouthEastAsia: return BuildingRegion.SouthEastAsia;
                case SouthAsia: return BuildingRegion.SouthAsia;
                case MiddleEast: return BuildingRegion.MiddleEast;
                case Africa: return BuildingRegion.Africa;
                case Oceania: return BuildingRegion.Oceania;
                default: return BuildingRegion.Generic;
            }
        }
    }
}
