using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Disasters
{
    /// <summary>
    /// How strong the natural hazards of the open map are (issue #1819): the
    /// shaking its quakes give, how many tornadoes come and how high storms
    /// raise its sea. A real map has its place's, from the shipped world table
    /// (<see cref="WorldClimate"/>); an invented one the kind its player chose
    /// (<see cref="Types"/>). Without a place or a choice everything stays as
    /// the disasters' own defaults have it, a moderate European country's.
    /// The same map gives the same figures on every machine, so nothing of
    /// this is saved but an invented map's choice, in its map.json.
    /// </summary>
    public sealed class PlaceHazards
    {
        /// <summary>The 475-year shaking on rock, g; NaN leaves the rules' own.</summary>
        public double ShakingG = double.NaN;

        /// <summary>The largest magnitude round here, and how deep its quakes usually are, km.</summary>
        public double MaxMagnitude, DepthKm;

        /// <summary>Tornadoes a square kilometre a year; NaN for the European mean.</summary>
        public double TornadoesPerKm2Year = double.NaN;

        /// <summary>The storm surges of its coast; null where the table has none near, and the tide tells.</summary>
        public SurgeClimate? Surge;

        /// <summary>
        /// The country a real map lies in, two letters, or empty when it does not
        /// say: rules made for it have their own figures for its quakes. Null for
        /// a kind a player chose, which no rules change.
        /// </summary>
        public string Country;

        /// <summary>The open map's hazards; null for the defaults. Set when a map opens (<c>MapSession</c>).</summary>
        public static PlaceHazards Current { get; set; }

        /// <summary>A real place's hazards, or null when the table is missing.</summary>
        public static PlaceHazards Of(double latitude, double longitude, string country = null)
        {
            WorldClimate world = WorldClimate.Shipped;
            if (world == null || double.IsNaN(latitude) || double.IsNaN(longitude)) return null;
            var h = new PlaceHazards { Country = country ?? string.Empty, TornadoesPerKm2Year = world.TornadoesPerKm2(latitude, longitude) };
            world.Earthquakes(latitude, longitude, out h.ShakingG, out h.MaxMagnitude, out h.DepthKm);
            // About one storm a year counts, as for the climates in SurgeClimate.
            if (world.TrySurge(latitude, longitude, out float location, out float scale)) h.Surge = new SurgeClimate(location, scale, location);
            return h;
        }

        /// <summary>The rules' earthquakes with this place's strength; the rules as they are where theirs count (<see cref="Country"/>).</summary>
        public EarthquakeRules Over(EarthquakeRules rules)
        {
            bool own = rules.SetsHazard && Country != null
                && (Country.Length == 0 || string.IsNullOrEmpty(rules.Country) || string.Equals(Country, rules.Country, StringComparison.OrdinalIgnoreCase));
            if (own || double.IsNaN(ShakingG)) return rules;
            EarthquakeRules here = rules.Clone();
            here.ReferencePgaG = ShakingG;
            here.MaxMagnitude = MaxMagnitude;
            here.DepthKm = DepthKm;
            here.RegionKm = 150; // the circle the table counts quakes in
            return here;
        }

        // ---------- What a player picks for an invented map ----------

        /// <summary>A kind of place, by its hazards: its id (stored in map.json), English name and one line on it.</summary>
        public sealed class HazardType
        {
            public string Id;
            public string Name;
            public string Description;
        }

        /// <summary>The kind an invented map has unless the player picks another: the defaults.</summary>
        public const string UsualId = "usual";

        static HazardType[] s_Types;

        /// <summary>The kinds an invented map may have, in the order the new-game page offers them.</summary>
        public static IReadOnlyList<HazardType> Types => s_Types ??= new[]
        {
            // TRANSLATORS: A kind of natural hazards an invented map may have. Short text: keep the translation short too
            new HazardType { Id = UsualId, Name = Translations.Mark("A bit of each"),
                // TRANSLATORS: What the hazards "A bit of each" are like, on the new-game page
                Description = Translations.Mark("A strong earthquake once in many years, few tornadoes, modest storm surges.") },
            // TRANSLATORS: A kind of natural hazards an invented map may have. Short text: keep the translation short too
            new HazardType { Id = "quiet", Name = Translations.Mark("Quiet"),
                // TRANSLATORS: What the hazards "Quiet" are like, on the new-game page
                Description = Translations.Mark("Hardly any earthquakes, tornadoes or storm surges.") },
            // TRANSLATORS: A kind of natural hazards an invented map may have. Short text: keep the translation short too
            new HazardType { Id = "earthquakes", Name = Translations.Mark("Earthquakes"),
                // TRANSLATORS: What the hazards "Earthquakes" are like, on the new-game page. Tokyo is an example of such a place
                Description = Translations.Mark("Earthquakes are common and some are very strong, as in Tokyo.") },
            // TRANSLATORS: A kind of natural hazards an invented map may have. Short text: keep the translation short too
            new HazardType { Id = "tornadoes", Name = Translations.Mark("Tornadoes"),
                // TRANSLATORS: What the hazards "Tornadoes" are like, on the new-game page. Oklahoma is an example of such a place
                Description = Translations.Mark("Many storms bring tornadoes, as in Oklahoma.") },
            // TRANSLATORS: A kind of natural hazards an invented map may have. Short text: keep the translation short too
            new HazardType { Id = "surges", Name = Translations.Mark("Storm surges"),
                // TRANSLATORS: What the hazards "Storm surges" are like, on the new-game page. The North Sea coast is an example of such a place
                Description = Translations.Mark("Winter storms push the sea metres above its tide, as on the North Sea.") },
        };

        /// <summary>A kind by its id, or null.</summary>
        public static HazardType Type(string id)
        {
            foreach (HazardType t in Types)
            {
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
            }

            return null;
        }

        /// <summary>Whether a map's or a code's hazards are the usual ones: none named, or <see cref="UsualId"/>. Older games know no others.</summary>
        public static bool IsUsual(string id) => string.IsNullOrEmpty(id) || string.Equals(id, UsualId, StringComparison.OrdinalIgnoreCase);

        /// <summary>A kind's hazards; null, the defaults, for the usual one and for an unknown id.</summary>
        public static PlaceHazards OfType(string id)
        {
            switch (Type(id)?.Id)
            {
                case "quiet":
                    return new PlaceHazards
                    {
                        ShakingG = 0.01, MaxMagnitude = 6.2, DepthKm = 10, TornadoesPerKm2Year = 1e-6, Surge = SurgeClimate.Enclosed,
                    };
                case "earthquakes":
                    PlaceHazards tokyo = Of(35.68, 139.75);
                    return tokyo == null ? null : new PlaceHazards { ShakingG = tokyo.ShakingG, MaxMagnitude = tokyo.MaxMagnitude, DepthKm = tokyo.DepthKm };
                case "tornadoes":
                    PlaceHazards oklahoma = Of(35.47, -97.52);
                    return oklahoma == null ? null : new PlaceHazards { TornadoesPerKm2Year = oklahoma.TornadoesPerKm2Year };
                case "surges":
                    return new PlaceHazards { Surge = SurgeClimate.NorthSea };
                default:
                    return null;
            }
        }

        /// <summary>What the new-game page says of a kind; a coast's storm surges are nothing to a map <paramref name="withoutSea"/>.</summary>
        public static string DescribeType(string id, bool withoutSea)
        {
            HazardType type = Type(id);
            if (type == null) return string.Empty;
            return withoutSea && type.Id == "surges"
                // TRANSLATORS: On the new-game page, when the player chose the natural hazards "Storm surges" for a generated map without any sea
                ? Translations.T("This map has no sea, so no storm surge can come. Give it a side with sea, or choose other hazards.")
                : Translations.T(type.Description);
        }

        // ---------- In words ----------

        /// <summary>
        /// What a real place has to fear, for the new-game page, in the
        /// player's language: the hazards worth a warning, or that there are none.
        /// With the <paramref name="rules"/> the game will be played by, its quakes are
        /// what these make of the place's (<see cref="Over"/>): Lisbon by Portugal's rules has Portugal's.
        /// </summary>
        public string Describe(EarthquakeRules rules = null)
        {
            var some = new List<string>();
            double quakes = SeismicHazard.YearlyRate(Over(rules ?? new EarthquakeRules()));
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            if (quakes >= 0.2) some.Add(Translations.T("strong earthquakes"));
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            else if (quakes >= 0.04) some.Add(Translations.T("earthquakes now and then"));
            double tornadoes = double.IsNaN(TornadoesPerKm2Year) ? TornadoClimatology.PerKm2Year : TornadoesPerKm2Year;
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            if (tornadoes >= 1e-4) some.Add(Translations.T("tornadoes"));
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            else if (tornadoes >= 2e-5) some.Add(Translations.T("a rare tornado"));
            float surge = Surge?.ReturnLevelM(100) ?? 0f;
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            if (surge >= 1.5f) some.Add(Translations.T("high storm surges"));
            // TRANSLATORS: One of the natural hazards of a place, in a list after "Here:"
            else if (surge >= 0.5f) some.Add(Translations.T("small storm surges"));
            return some.Count == 0
                // TRANSLATORS: On the new-game page, for a real place with hardly any natural hazards
                ? Translations.T("Here: hardly any earthquakes, tornadoes or storm surges.")
                // TRANSLATORS: On the new-game page. {0} is a list of the place's natural hazards, such as "strong earthquakes, small storm surges"
                : Translations.T("Here: {0}.", string.Join(", ", some));
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current = null;
    }
}
