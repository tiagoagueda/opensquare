using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The transit systems in play, found by number (<see cref="TransitMode"/>)
    /// or by word, in a fixed order (issue #434). Built once from a list of
    /// systems and not changed after, so any thread may read it.
    /// </summary>
    public sealed class TransitSystemSet
    {
        readonly List<TransitSystem> m_All;
        readonly TransitSystem[] m_ByCode = new TransitSystem[256];
        readonly Dictionary<string, TransitSystem> m_ById = new Dictionary<string, TransitSystem>(StringComparer.Ordinal);
        readonly Dictionary<string, TransitSystem> m_LineWords = new Dictionary<string, TransitSystem>(StringComparer.Ordinal);
        readonly TransitMode[] m_LineKinds;
        readonly TransitMode[] m_Ranked;
        readonly List<(int from, int to, TransitSystem system)> m_Gtfs = new List<(int, int, TransitSystem)>();
        readonly List<(string route, string key, string value, TransitSystem system)> m_Osm = new List<(string, string, string, TransitSystem)>();

        internal TransitSystemSet(List<TransitSystem> systems)
        {
            m_All = systems;
            var lineKinds = new List<TransitMode>();
            var ranked = new List<TransitSystem>();
            foreach (TransitSystem s in systems)
            {
                foreach (string g in s.GtfsRouteTypes ?? Array.Empty<string>())
                {
                    if (TransitSystems.TryGtfsRange(g, out int from, out int to)) m_Gtfs.Add((from, to, s));
                }

                foreach (string o in s.OsmRoutes ?? Array.Empty<string>())
                {
                    if (TransitSystems.TryOsmRoute(o, out string route, out string key, out string value)) m_Osm.Add((route, key, value, s));
                }

                m_ByCode[(byte)s.Mode] = s;
                m_ById[s.Id] = s;
                _ = s.Track; // read once here, before any other thread asks
                s.RunsFrom(TransportFacilityKind.BusDepot);
                s.IsDefaultAt(TransportFacilityKind.BusDepot);
                if (!s.LineTool) continue;
                lineKinds.Add(s.Mode);
                if (s.AutomaticRank > 0) ranked.Add(s);
                if (!m_LineWords.ContainsKey(s.Id)) m_LineWords[s.Id] = s;
            }

            // Aliases after every id, so an id always wins over another system's alias.
            foreach (TransitSystem s in systems)
            {
                if (!s.LineTool || s.Aliases == null) continue;
                foreach (string a in s.Aliases)
                {
                    if (!m_LineWords.ContainsKey(a)) m_LineWords[a] = s;
                }
            }

            ranked.Sort((a, b) => a.AutomaticRank != b.AutomaticRank ? a.AutomaticRank.CompareTo(b.AutomaticRank) : systems.IndexOf(a).CompareTo(systems.IndexOf(b)));
            m_LineKinds = lineKinds.ToArray();
            m_Ranked = ranked.ConvertAll(s => s.Mode).ToArray();
        }

        /// <summary>Every system, the built-in ones first in their order, then the packages' new ones in load order.</summary>
        public IReadOnlyList<TransitSystem> All => m_All;

        /// <summary>The system of a number, or null when none has it.</summary>
        public TransitSystem Of(TransitMode mode) => m_ByCode[(byte)mode];

        /// <summary>The system with this id, or null.</summary>
        public TransitSystem Find(string id) => id != null && m_ById.TryGetValue(id, out TransitSystem s) ? s : null;

        /// <summary>The line tool's kinds of line, in order (<see cref="TransitSystem.LineTool"/>).</summary>
        public IReadOnlyList<TransitMode> LineKinds => m_LineKinds;

        /// <summary>The kinds an automatic line tries, best first (<see cref="TransitSystem.AutomaticRank"/>).</summary>
        public IReadOnlyList<TransitMode> Ranked => m_Ranked;

        /// <summary>A kind of line from its id or one of its aliases, already in lower case with '_' for '-'; null when it names none.</summary>
        public TransitSystem LineKind(string word) => word != null && m_LineWords.TryGetValue(word, out TransitSystem s) ? s : null;

        /// <summary>The system of a GTFS <c>route_type</c> (<see cref="TransitSystem.GtfsRouteTypes"/>): a number before a range, a narrower range before a wider, else the first; null for none.</summary>
        public TransitSystem OfGtfs(int routeType)
        {
            TransitSystem best = null;
            int width = int.MaxValue;
            foreach ((int from, int to, TransitSystem system) in m_Gtfs)
            {
                if (routeType < from || routeType > to || to - from >= width) continue;
                best = system;
                width = to - from;
            }

            return best;
        }

        /// <summary>The system of an OpenStreetMap route (<see cref="TransitSystem.OsmRoutes"/>): the first whose entry's tag the relation has, else the first without a tag; null for none.</summary>
        public TransitSystem OfOsm(string route, Func<string, string> tag)
        {
            if (route == null) return null;
            TransitSystem plain = null;
            foreach ((string r, string key, string value, TransitSystem system) in m_Osm)
            {
                if (r != route) continue;
                if (key == null) plain ??= system;
                else if (tag != null && tag(key) == value) return system;
            }

            return plain;
        }
    }

    /// <summary>
    /// The transit systems the game uses (issue #434): the base game's, then
    /// the loaded packages' (<see cref="TransportContent"/> catalogue
    /// <c>systems</c>). Until a game puts its packages' in play (and in
    /// tests) they are the built-in ones (<see cref="BuiltIn"/>), which
    /// <c>core.transport/transport/systems.toml</c> repeats.
    ///
    /// Saves hold no system numbers: a line keeps its vehicle type's id and
    /// its system is that type's. The built-in systems keep the number of
    /// their <see cref="TransitMode"/> member, so commands and code that name
    /// one are unchanged; a package's new system gets the next number from
    /// <see cref="FirstPackageCode"/> in load order, the same on every machine
    /// of a game with the same packages.
    /// </summary>
    public static class TransitSystems
    {
        public const string Catalog = "systems";

        /// <summary>The number of a package's first new system; built-in systems are below it.</summary>
        public const int FirstPackageCode = 64;

        /// <summary>The words a system's <see cref="TransitSystem.Timetable"/> may be.</summary>
        public static readonly IReadOnlyList<string> Timetables = new[] { "urban", "frequent", "suburban", "intercity", "high-speed" };

        /// <summary>The words a system's <see cref="TransitSystem.LineGroup"/> may be: the families the city's line statistics count.</summary>
        public static readonly IReadOnlyList<string> LineGroups = new[] { "bus", "tram", "metro", "rail", "ferry" };

        static volatile TransitSystemSet s_Current;
        [ThreadStatic] static TransitSystemSet t_Loading;
        static TransitSystemSet s_BuiltIn;

        /// <summary>The systems in play. Never null.</summary>
        public static TransitSystemSet Current => t_Loading ?? s_Current ?? (s_Current = BuiltInSet);

        /// <summary>The built-in systems as a set.</summary>
        public static TransitSystemSet BuiltInSet => s_BuiltIn ??= new TransitSystemSet(BuiltIn());

        /// <summary>The system of a number; for a number no system has, one with the rules of a main-line train (what the game did before #434).</summary>
        public static TransitSystem Of(TransitMode mode) => Current.Of(mode) ?? s_Unknown;

        /// <summary>The system with this id, or null.</summary>
        public static TransitSystem Find(string id) => Current.Find(id);

        /// <summary>Puts systems in play: the built-in ones, each replaced by a system with its id from <paramref name="systems"/>, then the new ones. Null or empty goes back to the built-in ones.</summary>
        public static void Use(IReadOnlyList<TransitSystem> systems, List<string> errors = null)
        {
            s_Current = systems == null || systems.Count == 0 ? BuiltInSet : Compose(systems, errors);
        }

        /// <summary>
        /// Makes <paramref name="loading"/> the systems this thread sees until
        /// the returned value is given back to <see cref="EndLoading"/>: while a
        /// package's files are read, its depots may name its own systems.
        /// </summary>
        internal static TransitSystemSet BeginLoading(TransitSystemSet loading)
        {
            TransitSystemSet before = t_Loading;
            t_Loading = loading;
            return before;
        }

        internal static void EndLoading(TransitSystemSet before) => t_Loading = before;

        /// <summary>
        /// The set of the built-in systems, each replaced where it stands by one
        /// of <paramref name="systems"/> with its id, then the others in their
        /// order, numbered from <see cref="FirstPackageCode"/>. Problems (too
        /// many systems, a word two systems use) go to <paramref name="errors"/>.
        /// </summary>
        public static TransitSystemSet Compose(IReadOnlyList<TransitSystem> systems, List<string> errors = null)
        {
            List<TransitSystem> all = BuiltIn();
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++) index[all[i].Id] = i;
            int next = FirstPackageCode;
            foreach (TransitSystem s in systems ?? Array.Empty<TransitSystem>())
            {
                if (s?.Id == null) continue;
                TransitSystem copy = s.Clone();
                if (index.TryGetValue(s.Id, out int at))
                {
                    copy.Mode = all[at].Mode;
                    all[at] = copy;
                    continue;
                }

                if (next > byte.MaxValue)
                {
                    errors?.Add($"{Catalog}: {s.Id}: too many transit systems (at most {byte.MaxValue - FirstPackageCode + 1} from packages)");
                    continue;
                }

                copy.Mode = (TransitMode)next++;
                index[s.Id] = all.Count;
                all.Add(copy);
            }

            if (errors != null)
            {
                var words = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (TransitSystem s in all)
                {
                    if (!s.LineTool) continue;
                    foreach (string w in Words(s))
                    {
                        if (words.TryGetValue(w, out string other) && other != s.Id) errors.Add($"{Catalog}: {s.Id}: the word \"{w}\" already names {other}");
                        else words[w] = s.Id;
                    }
                }
            }

            return new TransitSystemSet(all);
        }

        /// <summary>A GTFS entry: "2" or "100-199".</summary>
        internal static bool TryGtfsRange(string text, out int from, out int to)
        {
            from = to = 0;
            if (string.IsNullOrEmpty(text)) return false;
            int dash = text.IndexOf('-');
            System.Globalization.NumberStyles none = System.Globalization.NumberStyles.None;
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            if (dash < 0) return int.TryParse(text, none, inv, out from) && (to = from) >= 0;
            return int.TryParse(text.Substring(0, dash), none, inv, out from) && int.TryParse(text.Substring(dash + 1), none, inv, out to) && to >= from;
        }

        /// <summary>An OpenStreetMap entry: "subway", or "train service=high_speed".</summary>
        internal static bool TryOsmRoute(string text, out string route, out string key, out string value)
        {
            route = key = value = null;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(' ');
            if (parts.Length > 2 || parts[0].Length == 0) return false;
            route = parts[0];
            if (parts.Length == 1) return true;
            int eq = parts[1].IndexOf('=');
            if (eq <= 0 || eq == parts[1].Length - 1) return false;
            key = parts[1].Substring(0, eq);
            value = parts[1].Substring(eq + 1);
            return true;
        }

        static IEnumerable<string> Words(TransitSystem s)
        {
            yield return s.Id;
            if (s.Aliases == null) yield break;
            foreach (string a in s.Aliases) yield return a;
        }

        /// <summary>
        /// Problems with one system from a file, for the content check: a
        /// valid id, track only on rail, known depots, timetable, power and
        /// ruleset network.
        /// </summary>
        public static void Check(TransitSystem s, List<string> problems)
        {
            if (!IsWord(s.Id)) problems.Add("a system's id must be lower case letters, digits and '_'");
            if (s.TrackKind != null)
            {
                if (s.Guideway != Guideway.Rail) problems.Add("only a rail system has 'track_kind'");
                else if (!RailKindExtensions.TryParse(s.TrackKind, out _))
                    problems.Add($"'track_kind' must be a kind of railway track ({string.Join(", ", RailKinds())}), not \"{s.TrackKind}\"");
            }

            foreach (string d in s.Depots ?? Array.Empty<string>())
            {
                if (!TransitSystem.TryDepotKind(d, out _)) problems.Add($"'depots' must name kinds of depot ({DepotWords()}), not \"{d}\"");
            }

            foreach (string d in s.DefaultAt ?? Array.Empty<string>())
            {
                if (!TransitSystem.TryDepotKind(d, out _) || Array.IndexOf(s.Depots ?? Array.Empty<string>(), d) < 0)
                    problems.Add($"'default_at' must name kinds of depot in 'depots', not \"{d}\"");
            }

            foreach (string a in s.Aliases ?? Array.Empty<string>())
            {
                if (!IsWord(a)) problems.Add($"'aliases' must be lower case words with '_', not \"{a}\"");
            }

            if (s.Yard && s.Guideway != Guideway.Rail) problems.Add("only a rail system has a depot 'yard'");
            if (s.AutomaticRank > 0 && !s.LineTool) problems.Add("'automatic_rank' needs 'line_tool'");
            if (s.LineTool && string.IsNullOrEmpty(s.Name)) problems.Add("a kind of line needs a 'name'");
            if (!(s.WalkReachMetres > 0f)) problems.Add("'walk_reach_metres' must be above 0");
            if (!(s.StopSpacingMetres >= 0f)) problems.Add("'stop_spacing_metres' must be 0 or more");
            if (s.LayoverShareBp > 10_000) problems.Add("'layover_share_bp' is at most 10000");
            if (s.Timetable != null && !((IList<string>)Timetables).Contains(s.Timetable))
                problems.Add($"'timetable' must be one of {string.Join(", ", Timetables)}");
            if (s.RulesetNetwork != "transit" && s.RulesetNetwork != "rail") problems.Add("'ruleset_network' must be transit or rail");
            foreach (string p in s.Power ?? Array.Empty<string>())
            {
                if (!IsEnergy(p)) problems.Add($"'power' must name sources of energy (diesel, battery, overhead-wire, third-rail...), not \"{p}\"");
            }

            if (s.Icon != null && !IsGlyph(s.Icon)) problems.Add($"'icon' must be a glyph's name, lower case words with '-' (\"train\", \"tram\"), not \"{s.Icon}\"");
            if (s.VehicleRole != null && !IsGlyph(s.VehicleRole)) problems.Add($"'vehicle_role' must be a vehicle role, lower case (\"bus\", \"tram\", \"train\"), not \"{s.VehicleRole}\"");
            if (s.LineGroup != null && !((IList<string>)LineGroups).Contains(s.LineGroup))
                problems.Add($"'line_group' must be one of {string.Join(", ", LineGroups)}");
            if (!IsGlyph(s.TrafficRole)) problems.Add("'traffic_role' must be a role of the traffic simulation, lower case (\"bus\", \"tram\")");
            foreach (string g in s.GtfsRouteTypes ?? Array.Empty<string>())
            {
                if (!TryGtfsRange(g, out _, out _)) problems.Add($"'gtfs_route_types' must be numbers or ranges (\"2\", \"100-199\"), not \"{g}\"");
            }

            foreach (string o in s.OsmRoutes ?? Array.Empty<string>())
            {
                if (!TryOsmRoute(o, out _, out _, out _)) problems.Add($"'osm_routes' must be route values, each maybe with one tag (\"subway\", \"train service=high_speed\"), not \"{o}\"");
            }

            if (s.ImportHeadwayMinutes <= 0 || !(s.ImportSpeedMs > 0f)) problems.Add("'import_headway_minutes' and 'import_speed_ms' must be above 0");
            if (s.OutsideKmh <= 0) problems.Add("'outside_kmh' must be above 0");
            if (s.OutsideLayoverSeconds < 0) problems.Add("'outside_layover_seconds' must not be below 0");
            if (s.OutsideMaxDistanceKm < CoachLinks.MinDistanceKm || s.OutsideDistanceKm < CoachLinks.MinDistanceKm || s.OutsideDistanceKm > s.OutsideMaxDistanceKm)
                problems.Add($"'outside_distance_km' must be between {CoachLinks.MinDistanceKm} and 'outside_max_distance_km'");
            if (s.OutsideFareBaseCents < 0 || s.OutsideFareCentsPerKm < 0) problems.Add("'outside_fare_base_cents' and 'outside_fare_cents_per_km' must not be below 0");
            if (s.OutsidePeakPermille < 0 || s.OutsidePeakPermille > 1000 || s.OutsideCounterPeakPermille < 0 || s.OutsideCounterPeakPermille > 1000)
                problems.Add("'outside_peak_permille' and 'outside_counter_peak_permille' are between 0 and 1000");
        }

        static bool IsWord(string w)
        {
            if (string.IsNullOrEmpty(w) || w.Length > 32 || !(w[0] >= 'a' && w[0] <= 'z')) return false;
            foreach (char c in w)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
            }

            return true;
        }

        /// <summary>A glyph's or a role's name: lower case letters and digits, words joined by '-'.</summary>
        static bool IsGlyph(string w)
        {
            if (string.IsNullOrEmpty(w) || w.Length > 48 || !(w[0] >= 'a' && w[0] <= 'z') || w[w.Length - 1] == '-') return false;
            foreach (char c in w)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')) return false;
            }

            return true;
        }

        static bool IsEnergy(string word)
        {
            foreach (string n in Enum.GetNames(typeof(Assets.EnergySource)))
            {
                if (TransportContent.KebabCase(n) == word) return true;
            }

            return false;
        }

        static IEnumerable<string> RailKinds()
        {
            foreach (RailKind k in Enum.GetValues(typeof(RailKind))) yield return k.Key();
        }

        static string DepotWords()
        {
            var words = new List<string>();
            foreach (TransportFacilityKind k in TransitSystem.s_DepotKinds) words.Add(TransportContent.KebabCase(k.ToString()));
            return string.Join(", ", words);
        }

        /// <summary>What a number no system has gets: the rules of a main-line train, as the game's switches gave any mode they did not name.</summary>
        static readonly TransitSystem s_Unknown = new TransitSystem
        {
            // The name is what LineKinds.Name gave any other mode.
            Id = "unknown", Name = Translations.Mark("Cable car line"), Guideway = Guideway.Rail, WalkReachMetres = 1200f, MinLayoverSeconds = 300,
            LayoverShareBp = 800, Timetable = "urban", RulesetNetwork = "rail", RulesetPart = "heavy", Mode = (TransitMode)byte.MaxValue,
        };

        /// <summary>
        /// The base game's systems, as <c>core.transport/transport/systems.toml</c>
        /// gives them (a test keeps the two the same), in the line tool's order.
        /// A new list of new objects each call.
        /// </summary>
        public static List<TransitSystem> BuiltIn() => new List<TransitSystem>
        {
            new TransitSystem
            {
                Id = "bus", Mode = TransitMode.Bus, Name = Translations.Mark("Bus line"), Guideway = Guideway.Road,
                Power = new[] { "diesel", "battery", "cng", "hydrogen" }, Depots = new[] { "bus-depot" }, DefaultAt = new[] { "bus-depot" }, LineTool = true,
                HudGroup = "transport", HudSubgroup = "buses", Icon = "transport", WalkReachMetres = 500f, StopSpacingMetres = 400f, MinLayoverSeconds = 180, LayoverShareBp = 1_200,
                Priority = "bus", Feature = "transport.bus", RulesetNetwork = "transit", RulesetPart = "bus",
                VehicleRole = "bus", LineGroup = "bus",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                RoleVehicles = true, VehiclesName = Translations.Mark("buses"),
                DepotRefusal = Translations.Mark("A bus, trolleybus or coach line runs from a bus depot."), GtfsRouteTypes = new[] { "3", "700-799" },
                OsmRoutes = new[] { "bus" }, ImportHeadwayMinutes = 15, ImportSpeedMs = 4.5f,
            },
            new TransitSystem
            {
                Id = "trolleybus", Mode = TransitMode.Trolleybus, Name = Translations.Mark("Trolleybus line"), Guideway = Guideway.Road,
                Power = new[] { "overhead-wire", "battery" }, Depots = new[] { "bus-depot" }, LineTool = true, Aliases = new[] { "trolley" },
                HudGroup = "transport", HudSubgroup = "trams", Icon = "electric", WalkReachMetres = 500f, StopSpacingMetres = 400f, MinLayoverSeconds = 180, LayoverShareBp = 1_200,
                Priority = "bus", Feature = "transport.bus", RulesetNetwork = "transit", RulesetPart = "bus",
                VehicleRole = "trolleybus", LineGroup = "bus",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                RoleVehicles = true, TrafficRole = "trolleybus", VehiclesName = Translations.Mark("buses"),
                DepotRefusal = Translations.Mark("A bus, trolleybus or coach line runs from a bus depot."), GtfsRouteTypes = new[] { "11", "800" },
                OsmRoutes = new[] { "trolleybus" }, ImportHeadwayMinutes = 15, ImportSpeedMs = 4.5f,
            },
            new TransitSystem
            {
                Id = "coach", Mode = TransitMode.Coach, Name = Translations.Mark("Coach line"), Guideway = Guideway.Road,
                Power = new[] { "diesel" }, Depots = new[] { "bus-depot", "coach-terminal" }, DefaultAt = new[] { "coach-terminal" }, LineTool = true,
                HudGroup = "transport", HudSubgroup = "buses", Icon = "coach", WalkReachMetres = 800f, MinLayoverSeconds = 600, LayoverShareBp = 1_200,
                Timetable = "intercity", Priority = "bus", Feature = "transport.bus", RulesetNetwork = "transit", RulesetPart = "coach", LeavesMap = true,
                VehicleRole = "coach", LineGroup = "bus",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                RoleVehicles = true, VehiclesName = Translations.Mark("coaches"), TwoWay = true, CoachStops = true,
                DepotRefusal = Translations.Mark("A bus, trolleybus or coach line runs from a bus depot."), GtfsRouteTypes = new[] { "200-299" },
                OsmRoutes = new[] { "coach" }, ImportSpeedMs = 10.0f,
            },
            new TransitSystem
            {
                Id = "tram", Mode = TransitMode.Tram, Name = Translations.Mark("Tram line"), Guideway = Guideway.Rail,
                Power = new[] { "overhead-wire", "battery" }, Depots = new[] { "tram-depot" }, DefaultAt = new[] { "tram-depot" }, Yard = true, LineTool = true,
                HudGroup = "transport", HudSubgroup = "trams", Icon = "tram", WalkReachMetres = 500f, StopSpacingMetres = 500f, MinLayoverSeconds = 180, LayoverShareBp = 800,
                Priority = "tram", Feature = "transport.tram", RulesetNetwork = "rail", RulesetPart = "tram", BikeRackSpaces = 20,
                VehicleRole = "tram", LineGroup = "tram",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                RoleVehicles = true, TrafficRole = "tram", VehiclesName = Translations.Mark("trams"), StreetTrack = true,
                DepotRefusal = Translations.Mark("A tram line runs from a tram depot."), GtfsRouteTypes = new[] { "0", "5", "900-999" },
                OsmRoutes = new[] { "tram" }, ImportHeadwayMinutes = 10, ImportSpeedMs = 5.0f,
            },
            new TransitSystem
            {
                Id = "light_rail", Mode = TransitMode.LightRail, Name = Translations.Mark("Light rail line"), Guideway = Guideway.Rail, TrackKind = "light_rail",
                Power = new[] { "overhead-wire" }, Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 5, Aliases = new[] { "lightrail", "lrt" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "metro-and-light-rail", Icon = "tram", LineLetter = Translations.Mark("LR"), WalkReachMetres = 900f, StopSpacingMetres = 700f, MinLayoverSeconds = 120,
                LayoverShareBp = 800, Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "light_rail", BikeRackSpaces = 20,
                VehicleRole = "tram", LineGroup = "tram",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                YardRefusal = Translations.Mark("A light rail line runs from a light rail depot."), GtfsRouteTypes = new[] { "403", "405" },
                OsmRoutes = new[] { "light_rail" }, ImportHeadwayMinutes = 6, ImportSpeedMs = 7.0f,
            },
            new TransitSystem
            {
                Id = "metro", Mode = TransitMode.Metro, Name = Translations.Mark("Metro line"), Guideway = Guideway.Rail, TrackKind = "metro",
                Power = new[] { "third-rail", "overhead-wire" }, Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 2, Aliases = new[] { "subway", "underground" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "metro-and-light-rail", Icon = "train", LineLetter = Translations.Mark("M"), WalkReachMetres = 900f, StopSpacingMetres = 900f, MinLayoverSeconds = 120,
                LayoverShareBp = 800, Timetable = "frequent", Feature = "transport.metro", RulesetNetwork = "rail", RulesetPart = "metro", MovingBlock = true, BikeRackSpaces = 40,
                VehicleRole = "metro", LineGroup = "metro",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                RoleVehicles = true, VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                YardRefusal = Translations.Mark("A metro line runs from a metro depot."), GtfsRouteTypes = new[] { "1", "400-499" },
                OsmRoutes = new[] { "subway" }, ImportHeadwayMinutes = 6, ImportSpeedMs = 9.0f,
            },
            new TransitSystem
            {
                Id = "commuter", Mode = TransitMode.CommuterRail, Name = Translations.Mark("Commuter rail line"), Guideway = Guideway.Rail, TrackKind = "commuter",
                Power = new[] { "overhead-wire", "third-rail", "diesel", "battery" }, Depots = new[] { "rail-depot" }, DefaultAt = new[] { "rail-depot" }, Yard = true, LineTool = true,
                AutomaticRank = 1, Aliases = new[] { "commuter_rail", "suburban", "regional" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "rail", Icon = "train", LineLetter = Translations.Mark("C"), WalkReachMetres = 1200f, StopSpacingMetres = 2000f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "suburban", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "commuter", LeavesMap = true, BikeRackSpaces = 80,
                VehicleRole = "train", LineGroup = "rail", OutsideByRail = true, OutsideKmh = 60, OutsideLayoverSeconds = 10 * 60, OutsideDistanceKm = 30,
                OutsideMaxDistanceKm = 150, OutsideFareBaseCents = 150, OutsideFareCentsPerKm = 8, OutsidePeakPermille = 850, OutsideCounterPeakPermille = 250,
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                GtfsRouteTypes = new[] { "2", "100-199" }, OsmRoutes = new[] { "train", "railway" }, ImportHeadwayMinutes = 20, ImportSpeedMs = 12.0f,
            },
            new TransitSystem
            {
                Id = "intercity", Mode = TransitMode.HeavyRail, Name = Translations.Mark("Intercity line"), Guideway = Guideway.Rail, TrackKind = "heavy",
                Power = new[] { "overhead-wire", "diesel" }, Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 3,
                Aliases = new[] { "heavy", "main_line", "mainline", "ic" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "rail", Icon = "train", LineLetter = Translations.Mark("IC"), WalkReachMetres = 1200f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "intercity", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "heavy", LeavesMap = true, BikeRackSpaces = 80,
                VehicleRole = "train", LineGroup = "rail", OutsideByRail = true, OutsideKmh = 110, OutsideLayoverSeconds = 30 * 60, OutsideDistanceKm = 150,
                OutsideMaxDistanceKm = 1500, OutsideFareBaseCents = 300, OutsideFareCentsPerKm = 9,
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                GtfsRouteTypes = new[] { "102-105" },
                OsmRoutes = new[] { "train service=long_distance", "train service=night", "railway service=long_distance", "railway service=night" },
            },
            new TransitSystem
            {
                Id = "high_speed", Mode = TransitMode.HighSpeedRail, Name = Translations.Mark("High-speed line"), Guideway = Guideway.Rail, TrackKind = "high_speed",
                Power = new[] { "overhead-wire" }, Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 4, Aliases = new[] { "highspeed", "hs", "hsr" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "rail", Icon = "train", LineLetter = Translations.Mark("HS"), WalkReachMetres = 1200f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "high-speed", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "high_speed", LeavesMap = true, BikeRackSpaces = 80,
                VehicleRole = "train", LineGroup = "rail", OutsideByRail = true, OutsideKmh = 220, OutsideLayoverSeconds = 30 * 60, OutsideDistanceKm = 300,
                OutsideMaxDistanceKm = 1500, OutsideFareBaseCents = 500, OutsideFareCentsPerKm = 13,
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                ImportStation = "rail.station.highspeed", GtfsRouteTypes = new[] { "101" },
                OsmRoutes = new[] { "train highspeed=yes", "train service=high_speed", "railway highspeed=yes", "railway service=high_speed" },
                ImportSpeedMs = 35.0f,
            },
            new TransitSystem
            {
                Id = "ferry", Mode = TransitMode.Ferry, Name = Translations.Mark("Ferry line"), Guideway = Guideway.Water, Power = new[] { "diesel", "fuel-oil", "battery" },
                HudGroup = "transport", HudSubgroup = "water", Icon = "transport", WalkReachMetres = 800f, MinLayoverSeconds = 600, LayoverShareBp = 800,
                RulesetNetwork = "transit", RulesetPart = "ferry", BikeRackSpaces = 20,
                VehicleRole = "ship", LineGroup = "ferry",
                GtfsRouteTypes = new[] { "4", "1000-1299" }, OsmRoutes = new[] { "ferry" },
            },
            new TransitSystem
            {
                Id = "cable_car", Mode = TransitMode.CableCar, Name = Translations.Mark("Cable car line"), Guideway = Guideway.Cable, Power = new[] { "overhead-wire" },
                HudGroup = "transport", HudSubgroup = "cable-cars", Icon = "transport", WalkReachMetres = 800f, MinLayoverSeconds = 0, LayoverShareBp = 800,
                RulesetNetwork = "transit", RulesetPart = "cable",
                GtfsRouteTypes = new[] { "6", "1300" }, OsmRoutes = new[] { "aerialway" },
            },
            new TransitSystem
            {
                Id = "funicular", Mode = TransitMode.Funicular, Name = Translations.Mark("Funicular"), Guideway = Guideway.Rail, Power = new[] { "overhead-wire" },
                HudGroup = "transport", HudSubgroup = "funiculars", Icon = "transport", WalkReachMetres = 500f, MinLayoverSeconds = 300, LayoverShareBp = 800,
                RulesetNetwork = "rail", RulesetPart = "funicular",
            },
            new TransitSystem
            {
                Id = "freight", Mode = TransitMode.Freight, Name = Translations.Mark("Freight train service"), Guideway = Guideway.Rail, TrackKind = "heavy",
                Power = new[] { "overhead-wire", "diesel" }, Depots = new[] { "rail-depot" },
                HudGroup = "transport", HudSubgroup = "rail", Icon = "freight", WalkReachMetres = 1200f, MinLayoverSeconds = 300, LayoverShareBp = 800,
                Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "heavy",
                VehicleRole = "train", OutsideByRail = true, OutsideKmh = 70, OutsideLayoverSeconds = 30 * 60, OutsideMaxDistanceKm = 1500, // freight trains wait in loops for the passenger trains (#207)
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), Freight = true, DepotRefusal = Translations.Mark("A train line runs from a train depot."),
            },
            new TransitSystem
            {
                Id = "monorail", Mode = TransitMode.Monorail, Name = Translations.Mark("Monorail line"), Guideway = Guideway.Beam, Power = new[] { "third-rail" },
                HudGroup = "transport", HudSubgroup = "metro-and-light-rail", Icon = "train", WalkReachMetres = 900f, MinLayoverSeconds = 120, LayoverShareBp = 800,
                // A monorail has no ruleset part of its own yet (its types and prices are in the code); light rail's is the nearest.
                RulesetNetwork = "rail", RulesetPart = "light_rail",
            },
            new TransitSystem
            {
                Id = "rack", Mode = TransitMode.RackRailway, Name = Translations.Mark("Rack railway line"), Guideway = Guideway.Rail, TrackKind = "rack",
                Power = new[] { "overhead-wire", "diesel" }, Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 6,
                Aliases = new[] { "cog", "rack_railway", "cog_railway" },
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "funiculars", Icon = "train", LineLetter = Translations.Mark("R"), WalkReachMetres = 1200f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "suburban", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "rack",
                VehicleRole = "train",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), CarriesSkiers = true, DepotRefusal = Translations.Mark("A train line runs from a train depot."),
            },
            new TransitSystem
            {
                Id = "maglev", Mode = TransitMode.Maglev, Name = Translations.Mark("Maglev line"), Guideway = Guideway.Rail, TrackKind = "maglev",
                Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 7, // powered by its guideway
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "rail", Icon = "train", LineLetter = Translations.Mark("MG"), WalkReachMetres = 1200f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "high-speed", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "maglev",
                VehicleRole = "train",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                YardRefusal = Translations.Mark("A maglev line runs from a maglev depot."),
            },
            new TransitSystem
            {
                Id = "vacuum_tube", Mode = TransitMode.VacuumTube, Name = Translations.Mark("Vacuum tube line"), Guideway = Guideway.Rail, TrackKind = "vacuum_tube",
                Depots = new[] { "rail-depot" }, Yard = true, LineTool = true, AutomaticRank = 8, Aliases = new[] { "vacuumtube", "hyperloop" }, // powered by its tube
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                HudGroup = "transport", HudSubgroup = "rail", Icon = "train", LineLetter = Translations.Mark("VT"), WalkReachMetres = 1200f, MinLayoverSeconds = 300,
                LayoverShareBp = 800, Timetable = "high-speed", Feature = "transport.rail", RulesetNetwork = "rail", RulesetPart = "vacuum_tube",
                VehicleRole = "train",
                // TRANSLATORS: A name or label in the transit systems. Short text: keep the translation short too
                VehiclesName = Translations.Mark("trains"), DepotRefusal = Translations.Mark("A train line runs from a train depot."),
                YardRefusal = Translations.Mark("A vacuum tube line runs from a vacuum tube depot."),
            },
        };
    }
}
