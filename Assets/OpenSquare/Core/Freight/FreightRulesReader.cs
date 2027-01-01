using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Reads the ruleset tables <c>freight_track</c> and <c>freight_places</c> (#1363, docs/RULESETS.md) from plain data:
    /// numbers, texts, dictionaries by name and lists. What a table leaves out keeps the game's own value; unknown names
    /// are refused. Throws <see cref="FormatException"/> with where and why.
    /// </summary>
    public static class FreightRulesReader
    {
        // ---- freight_track ---------------------------------------------------------

        /// <summary>The <c>freight_track</c> table; null: the game's own rules.</summary>
        public static FreightTrackRules ReadTrack(IDictionary<string, object> table)
        {
            FreightTrackRules rules = FreightTrackRules.Default();
            if (table == null) return rules;
            const string where = "freight_track";
            foreach (string key in Keys(table))
            {
                if (key == "regions") continue;
                RailKind kind = Kind(key, where, "regions");
                IDictionary<string, object> k = Table(table[key], $"{where}.{key}");
                foreach (string name in Keys(k))
                {
                    if (name == "inherits")
                    {
                        string parent = Text(k[name], $"{where}.{key}.{name}");
                        Try(where, () => rules.SetInherits(kind, parent.Length == 0 ? (RailKind?)null : Kind(parent, $"{where}.{key}.inherits")));
                        continue;
                    }

                    (int field, bool limit, double value) = TrackValue(k, name, $"{where}.{key}");
                    rules.SetValue(kind, field, limit, value);
                }
            }

            if (!table.TryGetValue("regions", out object raw)) return rules;
            var regions = new List<FreightTrackRegion>();
            IDictionary<string, object> all = Table(raw, where + ".regions");
            foreach (string id in Keys(all))
            {
                string at = $"{where}.regions.{id}";
                IDictionary<string, object> t = Table(all[id], at);
                if (!t.TryGetValue("countries", out object countries)) throw new FormatException($"{at}: a freight track region needs its 'countries'");
                var region = new FreightTrackRegion { Id = id, Countries = Countries(countries, at) };
                foreach (string key in Keys(t))
                {
                    if (key == "countries") continue;
                    if (key == "inherits")
                    {
                        region.Inherits = Text(t[key], $"{at}.inherits");
                        continue;
                    }

                    RailKind kind = Kind(key, at, "countries", "inherits");
                    IDictionary<string, object> k = Table(t[key], $"{at}.{key}");
                    foreach (string name in Keys(k))
                    {
                        (int field, bool limit, double value) = TrackValue(k, name, $"{at}.{key}");
                        region.Edits.Add((kind, FreightTrackRules.Fields[field].Key, value, limit));
                    }
                }

                regions.Add(region);
            }

            Try(where + ".regions", () => rules.SetRegions(regions));
            return rules;
        }

        static (int field, bool limit, double value) TrackValue(IDictionary<string, object> t, string name, string where)
        {
            if (!FreightTrackRules.TryKey(name, out int field, out bool limit))
                throw Unknown(where, name, FreightTrackRules.Fields.SelectMany(f => f.HasLimit ? new[] { "preferred_" + f.Key, f.Key } : new[] { f.Key }));
            FreightTrackRules.TableField f = FreightTrackRules.Fields[field];
            return (field, limit, Number(t, name, 0, f.Min, f.Max, where));
        }

        static RailKind Kind(string word, string where, params string[] others) => RailKindExtensions.TryParse(word, out RailKind kind)
            ? kind
            : throw Unknown(where, word, Enum.GetValues(typeof(RailKind)).Cast<RailKind>().Select(k => k.Key()).Concat(others));

        static string[] Countries(object raw, string where)
        {
            var codes = new List<string>();
            foreach (object o in raw as IList<object> ?? throw new FormatException($"{where}: 'countries' must be a list of ISO 3166 codes"))
            {
                string c = o is string s ? RailRules.CleanCountry(s) : string.Empty;
                if (c.Length == 0) throw new FormatException($"{where}: 'countries' must be ISO 3166 codes such as \"ES\"");
                if (!codes.Contains(c)) codes.Add(c);
            }

            return codes.ToArray();
        }

        // ---- freight_places ----------------------------------------------------------

        static readonly string[] s_Top =
        {
            "preferred_dangerous_zone", "dangerous_zone", "siding_handling", "trailer_drop_minutes", "parcel_t_per_m2", "shunt_minutes", "parcel_shunt_minutes",
            "rolling_road", "places", "storage",
        };

        static readonly string[] s_Place =
        {
            "load_tph", "unload_tph", "m3_per_hour", "metres_per_position", "min_length", "preferred_width", "min_width", "max_width", "straight", "preferred_max_grade", "max_grade",
        };

        static readonly string[] s_Storage = { "kg_per_m2", "kg_per_m2_pad", "m2_per_bay", "steps", "fill" };
        static readonly string[] s_RollingRoad = { "train_length", "stand_minutes", "fare", "lorry_per_km", "lorry_per_hour", "lorry_waiting_per_hour", "beyond_km", "beyond_kmh", "lane_buffer_m" };

        /// <summary>The <c>freight_places</c> table; null: the game's own rules.</summary>
        public static FreightPlaceRules ReadPlaces(IDictionary<string, object> t)
        {
            FreightPlaceRules rules = FreightPlaceRules.Default();
            if (t == null) return rules;
            const string where = "freight_places";
            Only(t, s_Top, where);
            float soft = (float)Number(t, "preferred_dangerous_zone", rules.DangerousZone.Preferred, 0, 1_000, where), hard = (float)Number(t, "dangerous_zone", rules.DangerousZone.Hard, 0, 1_000, where);
            rules.DangerousZone = AtLeast(soft, hard, where, "dangerous_zone");
            rules.SidingHandlingCents = (int)Whole(t, "siding_handling", 100, rules.SidingHandlingCents, 0, 1_000_000, where);
            rules.TrailerDropSeconds = (int)Whole(t, "trailer_drop_minutes", 60, rules.TrailerDropSeconds, 0, 86_400, where);
            rules.ParcelKgPerSquareMetre = (int)Whole(t, "parcel_t_per_m2", 1_000, rules.ParcelKgPerSquareMetre, 0, 100_000, where);
            rules.ShuntSecondsGoods = (int)Whole(t, "shunt_minutes", 60, rules.ShuntSecondsGoods, 0, 86_400, where);
            rules.ShuntSecondsParcels = (int)Whole(t, "parcel_shunt_minutes", 60, rules.ShuntSecondsParcels, 0, 86_400, where);

            if (t.TryGetValue("rolling_road", out object road))
            {
                const string at = where + ".rolling_road";
                IDictionary<string, object> k = Table(road, at);
                Only(k, s_RollingRoad, at);
                RollingRoadRule r = rules.RollingRoad;
                r.TrainLength = (float)Number(k, "train_length", r.TrainLength, 50, 10_000, at);
                r.StandSeconds = (int)Whole(k, "stand_minutes", 60, r.StandSeconds, 0, 86_400, at);
                r.FareCents = Whole(k, "fare", 100, r.FareCents, 0, 100_000_000, at);
                r.LorryCentsPerKm = Whole(k, "lorry_per_km", 100, r.LorryCentsPerKm, 0, 1_000_000, at);
                r.LorryCentsPerHour = Whole(k, "lorry_per_hour", 100, r.LorryCentsPerHour, 1, 100_000_000, at);
                r.LorryWaitingCentsPerHour = Whole(k, "lorry_waiting_per_hour", 100, r.LorryWaitingCentsPerHour, 0, 100_000_000, at);
                r.BeyondKm = (int)Whole(k, "beyond_km", 1, r.BeyondKm, Transit.CoachLinks.MinDistanceKm, 1_500, at);
                r.BeyondKmh = (float)Number(k, "beyond_kmh", r.BeyondKmh, 1, 200, at);
                r.LaneBufferMetres = (int)Whole(k, "lane_buffer_m", 1, r.LaneBufferMetres, 0, 100_000, at);
            }

            if (t.TryGetValue("places", out object places))
            {
                const string at = where + ".places";
                IDictionary<string, object> all = Table(places, at);
                Only(all, LoadingPlaceKinds.Drawn.Select(LoadingPlaceKinds.Key), at);
                foreach (string key in Keys(all)) ReadPlace(Table(all[key], $"{at}.{key}"), rules.Of(LoadingPlaceKinds.Parse(key)), $"{at}.{key}");
            }

            if (t.TryGetValue("storage", out object storage))
            {
                const string at = where + ".storage";
                IDictionary<string, object> all = Table(storage, at);
                Only(all, FreightPlaceRules.Stores.Select(FreightStorageKinds.Key), at);
                foreach (string key in Keys(all)) ReadStore(Table(all[key], $"{at}.{key}"), rules.Of(FreightStorageKinds.Parse(key)), $"{at}.{key}");
            }

            return rules;
        }

        static void ReadPlace(IDictionary<string, object> t, PlaceRule p, string where)
        {
            Only(t, s_Place, where);
            p.LoadKgPerHour = (int)Whole(t, "load_tph", 1_000, p.LoadKgPerHour, 0, 100_000_000, where);
            p.UnloadKgPerHour = (int)Whole(t, "unload_tph", 1_000, p.UnloadKgPerHour, 0, 100_000_000, where);
            p.CubicMetresPerHour = (int)Whole(t, "m3_per_hour", 1, p.CubicMetresPerHour, 0, 100_000, where);
            // A rate of nothing one way: it does not work that way.
            if (p.CubicMetresPerHour == 0 && (p.LoadKgPerHour > 0 || p.UnloadKgPerHour > 0))
                p.Direction = (p.LoadKgPerHour > 0 ? PlaceDirection.Load : 0) | (p.UnloadKgPerHour > 0 ? PlaceDirection.Unload : 0);
            p.MetresPerPosition = (float)Number(t, "metres_per_position", p.MetresPerPosition, 0, 10_000, where);
            p.MinLength = (float)Number(t, "min_length", t.ContainsKey("metres_per_position") ? p.MetresPerPosition : p.MinLength, 0, 10_000, where);
            float width = (float)Number(t, "preferred_width", p.Width.Preferred, 0.5, 1_000, where), least = (float)Number(t, "min_width", p.Width.Hard, 0.5, 1_000, where);
            p.Width = AtLeast(width, least, where, "min_width");
            p.WidestWidth = (float)Number(t, "max_width", p.WidestWidth, 0.5, 1_000, where);
            if (p.WidestWidth < p.Width.Preferred) throw new FormatException($"{where}: 'max_width' must be at least 'preferred_width'");
            p.Straight = t.TryGetValue("straight", out object straight) ? straight is bool b ? b : throw new FormatException($"{where}: 'straight' must be true or false") : p.Straight;
            if (!t.ContainsKey("preferred_max_grade") && !t.ContainsKey("max_grade")) return;
            float most = (float)Number(t, "max_grade", p.Grade.IsNone ? 1 : p.Grade.Hard, 0, 1, where);
            float grade = (float)Number(t, "preferred_max_grade", p.Grade.IsNone ? most : Math.Min(p.Grade.Preferred, most), 0, 1, where);
            if (grade > most) throw new FormatException($"{where}: 'preferred_max_grade' must be at most 'max_grade'");
            p.Grade = Limit.AtMost(grade, most);
        }

        static void ReadStore(IDictionary<string, object> t, StorageRule s, string where)
        {
            Only(t, s_Storage, where);
            s.KgPerSquareMetre = (float)Number(t, "kg_per_m2", s.KgPerSquareMetre, 0, 1_000_000, where);
            s.KgPerSquareMetrePad = (float)Number(t, "kg_per_m2_pad", s.KgPerSquareMetrePad, 0, 1_000_000, where);
            s.BayMetres2 = (float)Number(t, "m2_per_bay", s.BayMetres2, 0, 10_000, where);
            s.Fill = (float)Number(t, "fill", s.Fill, 0, 1, where);
            if (!t.TryGetValue("steps", out object raw)) return;
            // One silo or tank keeps its step's number, so the list may grow but not be cut in a city that has them.
            if (!(raw is IList<object> list) || list.Count == 0 || list.Count > 16) throw new FormatException($"{where}: 'steps' must be a list of 1 to 16 sizes");
            var steps = new int[list.Count];
            for (int i = 0; i < steps.Length; i++)
            {
                if (!(list[i] is double d) || d != Math.Floor(d) || d < 1 || d > 1_000_000 || (i > 0 && d <= steps[i - 1]))
                    throw new FormatException($"{where}: 'steps' must be whole sizes from 1, each above the one before");
                steps[i] = (int)d;
            }

            s.Steps = steps;
        }

        // ---- plain data --------------------------------------------------------------

        // In ordinal order, so that what is read never depends on how the table was stored.
        static IEnumerable<string> Keys(IDictionary<string, object> t) => t.Keys.OrderBy(k => k, StringComparer.Ordinal);

        static void Only(IDictionary<string, object> t, IEnumerable<string> known, string where)
        {
            var names = new List<string>(known);
            foreach (string key in Keys(t))
            {
                if (!names.Contains(key)) throw Unknown(where, key, names);
            }
        }

        static FormatException Unknown(string where, string key, IEnumerable<string> expected) =>
            new FormatException($"{where}: unknown entry '{(key.Length <= 64 ? key : key.Substring(0, 61) + "...")}' (expected {string.Join(", ", expected)})");

        static IDictionary<string, object> Table(object raw, string where) => raw as IDictionary<string, object> ?? throw new FormatException($"{where}: must be a table with named entries");

        static string Text(object raw, string where) => raw as string ?? throw new FormatException($"{where}: must be a text");

        static double Number(IDictionary<string, object> t, string key, double fallback, double min, double max, string where)
        {
            if (!t.TryGetValue(key, out object raw) || raw == null) return fallback;
            if (!(raw is double d) || double.IsNaN(d) || double.IsInfinity(d)) throw new FormatException($"{where}: '{key}' must be a number");
            return d >= min && d <= max ? d : throw new FormatException(FormattableString.Invariant($"{where}: '{key}' must be from {min} to {max}"));
        }

        // A value in the game's whole units: cents, seconds, kilograms.
        static long Whole(IDictionary<string, object> t, string key, long scale, long fallback, long min, long max, string where) =>
            (long)Math.Round(Number(t, key, fallback / (double)scale, min / (double)scale, max / (double)scale, where) * scale, MidpointRounding.ToEven);

        static Limit AtLeast(float preferred, float hard, string where, string key) => preferred >= hard
            ? Limit.AtLeast(preferred, hard)
            : throw new FormatException($"{where}: 'preferred_{key.Replace("min_", string.Empty)}' must be at least '{key}'");

        static void Try(string where, Action set)
        {
            try
            {
                set();
            }
            catch (ArgumentException e)
            {
                throw new FormatException($"{where}: {e.Message}");
            }
        }
    }
}
