using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// The ruleset a map's country plays by (issue #1795), when neither a
    /// scenario nor the player chose one: the one its region kit names
    /// (<see cref="RegionKit.Ruleset"/>), else a loaded ruleset made for the
    /// country, else none (the default ruleset). Pure.
    /// </summary>
    public readonly struct PlaceRuleset
    {
        /// <summary>The ruleset's full id, or null: the default one.</summary>
        public readonly string RulesetId;

        /// <summary>The ruleset the country's kit names that is not loaded (its package missing or switched off), or null.</summary>
        public readonly string Missing;

        public PlaceRuleset(string rulesetId, string missing)
        {
            RulesetId = rulesetId;
            Missing = missing;
        }

        /// <param name="country">The map's country, an ISO 3166 code of any case; empty for an invented map.</param>
        /// <param name="kits">The loaded packages' region kits.</param>
        /// <param name="loaded">The loaded rulesets: full id and country.</param>
        public static PlaceRuleset For(string country, RegionKitCatalog kits, IEnumerable<(string id, string country)> loaded)
        {
            country = (country ?? string.Empty).Trim();
            if (country.Length == 0 || loaded == null) return default;
            string named = kits?.ForCountry(country)?.Ruleset ?? string.Empty;
            bool found = false;
            string own = null;
            foreach ((string id, string of) in loaded)
            {
                if (named.Length > 0 && id == named) found = true;
                // Two rulesets for one country: the first by id, so that every machine picks the same.
                if (string.Equals((of ?? string.Empty).Trim(), country, StringComparison.OrdinalIgnoreCase) &&
                    (own == null || string.CompareOrdinal(id, own) < 0))
                {
                    own = id;
                }
            }

            return found ? new PlaceRuleset(named, null) : new PlaceRuleset(own, named.Length > 0 ? named : null);
        }
    }
}
