using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Roads
{
    /// <summary>One strip of a road preset as a file gives it; the surface is the lane type's own when not given.</summary>
    public readonly struct PresetLane
    {
        public readonly LaneType Type;
        public readonly LaneDirection Direction;
        public readonly float Width;
        public readonly Surface? Surface;

        /// <summary>Movements marked on the lane at the junction it leads into; None for no marking (every movement the junction offers).</summary>
        public readonly TurnMask Turns;

        /// <summary>The lane's own speed limit, km/h (issue #923); 0 for its kind's on the road.</summary>
        public readonly int SpeedLimitKmh;

        /// <summary>The road users the lane is signed for (issue #926); none for all its kind carries.</summary>
        public readonly LaneVehicles Vehicles;

        /// <summary>Tram track that runs both ways laid as gauntlet track (#1280).</summary>
        public readonly bool Gauntlet;

        public PresetLane(LaneType type, LaneDirection direction, float width, Surface? surface, TurnMask turns = TurnMask.None,
            int speedLimitKmh = 0, LaneVehicles vehicles = LaneVehicles.None, bool gauntlet = false)
        {
            Type = type;
            Direction = direction;
            Width = width;
            Surface = surface;
            Turns = turns;
            SpeedLimitKmh = speedLimitKmh;
            Vehicles = vehicles;
            Gauntlet = gauntlet;
        }
    }

    /// <summary>
    /// A road preset as read from a package file, before it becomes a
    /// cross-section (<c>RoadPresetLoader</c>): lanes left to
    /// right for right-hand traffic, then supplements switched on in order
    /// and wires overhead.
    /// </summary>
    public sealed class RoadPresetData
    {
        public string Id;
        public string Name;
        public RoadClass Class;

        /// <summary>Speed limit in metres per second (the file gives km/h).</summary>
        public float SpeedLimit;

        public readonly List<PresetLane> Lanes = new List<PresetLane>();

        /// <summary>Road supplement words ("water", "tram", "trolleybus"...), applied in this order.</summary>
        public readonly List<string> Supplements = new List<string>();

        /// <summary>Overhead wire words: "trolleybus", "tram", "rail", "third-rail".</summary>
        public readonly List<string> Overhead = new List<string>();

        /// <summary>
        /// Utility supplement words ("water", "low-voltage") the road tool adds when
        /// a player picks the preset (issue #638). They are not part of the preset.
        /// </summary>
        public readonly List<string> Starter = new List<string>();

        /// <summary>Gauge of its tram track in millimetres, 0 for a central guide rail (#1307); <see cref="TrackGauges.Unset"/> when the file gives none: standard gauge.</summary>
        public int TrackGaugeMm = TrackGauges.Unset;

        /// <summary>Whether buses may stop on it (<c>bus_stops</c>), over its class's rule (issue #824).</summary>
        public BusStoppingRule BusStops;

        /// <summary>Laid as steps (<c>steps</c>, issue #701): stairs for walking only.</summary>
        public bool Steps;

        /// <summary>A slip road of its class (<c>link</c>, #1763; <c>CrossSection.Link</c>).</summary>
        public bool Link;

        /// <summary>How the bays of its parking strips are laid out and reserved (the default: parallel, none reserved); with <see cref="KerbPerSide"/>, the right kerb's.</summary>
        public KerbParking Kerb;

        /// <summary>The left kerb has a layout of its own, <see cref="LeftKerb"/> (#585: the <c>left_</c> keys).</summary>
        public bool KerbPerSide;

        /// <summary>The left kerb's layout when <see cref="KerbPerSide"/>.</summary>
        public KerbParking LeftKerb;
    }

    /// <summary>
    /// Reads road and railway presets from a package's preset files (listed
    /// under <c>roads</c> in manifest.toml). One table per preset, its id as
    /// the table name. The base game's are in the package <c>core.roads</c>;
    /// the format is in docs/MODDING.md ("Road and rail presets").
    /// <code>
    /// ["someone.boulevard"]
    /// name = "Boulevard"
    /// class = "arterial"          # local, collector, arterial, rural, motorway, footway, trunk
    /// speed = 50                  # km/h
    /// lanes = ["sidewalk both 4 calcada", "parking backward 4.8", "driving backward 3.5", "median both 2",
    ///          "driving forward 3.5 turns=left+straight", "driving forward 3.5 turns=right", "sidewalk both 4 calcada"]
    /// supplements = ["water", "trees"]   # optional, switched on in order
    /// overhead = ["trolleybus"]          # optional
    /// starter = ["water", "low-voltage"] # optional: utility lines the road tool adds when a player picks it
    /// parking = "angled"                 # optional: bay layout of every parking strip
    /// bays = ["disabled 2", "ev-charging 1"]  # optional: reserved bays per 100 m of kerb
    /// charger = "dc-fast"                # optional, with ev-charging bays
    /// left_parking = "parallel"          # optional: the left kerb's own layout, bays and charger (#585);
    /// left_bays = []                     #   each left out is the same as the right kerb's
    /// bus_stops = false                  # optional: whether buses may stop on it; left out, the ruleset's rule for its class
    /// steps = true                       # optional: stairs (#701); every lane must be a sidewalk
    /// link = true                        # optional: a slip road of its class, with the class's link grade and link speed (#1763)
    ///
    /// ["someone.rail.heritage"]
    /// network = "rail"
    /// name = "Heritage line"
    /// kind = "heavy"              # light-rail, metro, commuter, heavy, high-speed
    /// electrification = "none"    # none, overhead, third-rail
    /// power = "25kV 50Hz"         # when electrified
    /// speed = 60
    /// clearance = 4.8             # metres above the rails
    /// strips = ["cess 3", "track both main 4 1000", "cess 3"]
    /// </code>
    /// </summary>
    public static class RoadPresetFile
    {
        public const string ManifestKey = "roads";

        /// <summary>The same factor the built-in presets are written with, so speeds read from files match them exactly.</summary>
        const float Kmh = 1f / 3.6f;

        /// <summary>
        /// Reads every preset of a file. A preset with a problem is left out
        /// and the problem added to <paramref name="errors"/> (prefixed with
        /// <paramref name="where"/>); the others are kept.
        /// </summary>
        public static void Parse(string where, string text, List<RoadPresetData> roads, List<RailCrossSection> rails, List<string> errors)
        {
            Dictionary<string, object> toml;
            try
            {
                toml = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                errors.Add($"{where}: {e.Message}");
                return;
            }

            foreach (KeyValuePair<string, object> entry in toml)
            {
                if (!(entry.Value is Dictionary<string, object> table))
                {
                    errors.Add($"{where}: '{entry.Key}' is not a preset: give each preset its own [\"id\"] table");
                    continue;
                }

                try
                {
                    if (!ModManifest.IsValidId(entry.Key))
                    {
                        throw new FormatException("the id must look like \"yourname.my-road\"");
                    }

                    string network = Text(table, "network", false) ?? "road";
                    switch (network)
                    {
                        case "road":
                            roads.Add(ReadRoad(entry.Key, table));
                            break;
                        case "rail":
                            rails.Add(ReadRail(entry.Key, table));
                            break;
                        default:
                            throw new FormatException($"network '{network}' is not road or rail");
                    }
                }
                catch (FormatException e)
                {
                    errors.Add($"{where}: {entry.Key}: {e.Message}");
                }
            }
        }

        static RoadPresetData ReadRoad(string id, Dictionary<string, object> table)
        {
            var preset = new RoadPresetData
            {
                Id = id,
                Name = Text(table, "name", false) ?? id,
                Class = Word<RoadClass>(Text(table, "class", true), "class"),
                SpeedLimit = (float)Number(table, "speed", true) * Kmh,
                TrackGaugeMm = ReadGauge(table),
            };

            foreach (string lane in List(table, "lanes", true))
            {
                preset.Lanes.Add(ReadLane(lane));
            }

            preset.Supplements.AddRange(List(table, "supplements", false));
            preset.Starter.AddRange(List(table, "starter", false));
            foreach (string wire in List(table, "overhead", false))
            {
                if (Array.IndexOf(OverheadWords, wire) < 0)
                {
                    throw new FormatException($"overhead '{wire}' is not one of {string.Join(", ", OverheadWords)}");
                }

                preset.Overhead.Add(wire);
            }

            preset.Kerb = ReadKerb(table, preset, string.Empty, default);
            KerbParking left = ReadKerb(table, preset, LeftPrefix, preset.Kerb);
            if (!KerbParking.Alike(left, preset.Kerb))
            {
                preset.KerbPerSide = true;
                preset.LeftKerb = left;
            }

            foreach (string key in KerbKeys)
            {
                if (table.ContainsKey(key) || table.ContainsKey(LeftPrefix + key))
                {
                    CheckStripDepths(preset);
                    break;
                }
            }

            if (table.TryGetValue("bus_stops", out object busStops))
            {
                if (!(busStops is bool allowed)) throw new FormatException("\"bus_stops\" must be true or false");
                preset.BusStops = allowed ? BusStoppingRule.Allowed : BusStoppingRule.Forbidden;
            }

            if (table.TryGetValue("steps", out object steps))
            {
                if (!(steps is bool stairs)) throw new FormatException("\"steps\" must be true or false");
                foreach (PresetLane lane in preset.Lanes)
                {
                    if (stairs && lane.Type != LaneType.Sidewalk) throw new FormatException("\"steps\" is for walking only: every lane must be a sidewalk");
                }

                preset.Steps = stairs;
            }

            if (table.TryGetValue("link", out object link))
            {
                if (!(link is bool slip)) throw new FormatException("\"link\" must be true or false");
                preset.Link = slip;
            }

            return preset;
        }

        /// <summary>
        /// The <c>gauge</c> key: the tram track's gauge in millimetres, 0 for a central guide rail
        /// (<see cref="TrackGauges.FromPresetFile"/>); standard gauge without it.
        /// </summary>
        static int ReadGauge(Dictionary<string, object> table)
        {
            if (!table.ContainsKey("gauge")) return TrackGauges.Unset;
            int gauge = (int)Number(table, "gauge", true);
            if (gauge < 0 || gauge >= ushort.MaxValue)
            {
                throw new FormatException("\"gauge\" must be the track's width in millimetres, such as 1435, or 0 for a central guide rail");
            }

            return TrackGauges.FromPresetFile(gauge);
        }

        /// <summary>
        /// The kerb parking keys: <c>parking</c> (bay layout), <c>bays</c>
        /// ("&lt;use&gt; &lt;per 100 m&gt;") and <c>charger</c>. They apply to every
        /// parking strip, so a preset that gives them needs one, in its lanes
        /// or from the "parking" supplement; a strip given in its lanes must be
        /// as deep as the layout needs. With <paramref name="prefix"/> <c>left_</c>
        /// (#585), the left kerb's own keys: each one given replaces the right
        /// kerb's (<paramref name="start"/>), so <c>left_bays = []</c> reserves
        /// none on the left.
        /// </summary>
        static KerbParking ReadKerb(Dictionary<string, object> table, RoadPresetData preset, string prefix, KerbParking start)
        {
            KerbParking kerb = start;
            string layout = Text(table, prefix + "parking", false);
            List<string> bays = List(table, prefix + "bays", false);
            bool hasBays = prefix.Length == 0 ? bays.Count > 0 : table.ContainsKey(prefix + "bays");
            string charger = Text(table, prefix + "charger", false);
            if (layout == null && !hasBays && charger == null)
            {
                return kerb;
            }

            bool strip = preset.Supplements.Contains("parking");
            foreach (PresetLane lane in preset.Lanes)
            {
                strip |= lane.Type == LaneType.Parking;
            }

            if (!strip)
            {
                throw new FormatException($"kerb parking ({prefix}parking, {prefix}bays, {prefix}charger) needs a parking strip in lanes or the \"parking\" supplement");
            }

            if (layout != null)
            {
                kerb.Layout = Word<ParkingLayout>(layout, prefix + "parking");
            }

            if (hasBays)
            {
                foreach (BayUse reserved in KerbParking.Reserved)
                {
                    kerb = kerb.With(reserved, 0);
                }
            }

            if (bays.Count > KerbParking.Reserved.Length)
            {
                throw new FormatException($"\"bays\" lists at most {KerbParking.Reserved.Length} uses");
            }

            foreach (string bay in bays)
            {
                string[] parts = Split(bay);
                if (parts.Length != 2)
                {
                    throw new FormatException($"{prefix}bays \"{bay}\" should read \"<use> <bays per 100 m>\"");
                }

                BayUse use = Word<BayUse>(parts[0], "bay use");
                if (use == BayUse.General)
                {
                    throw new FormatException("general bays are what the reserved ones leave; list only reserved uses");
                }

                if (kerb.PerHundred(use) > 0)
                {
                    throw new FormatException($"{prefix}bays '{parts[0]}' is listed twice");
                }

                if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int perHundred)
                    || perHundred < 1 || perHundred > KerbParking.MaxPerHundred)
                {
                    throw new FormatException($"{prefix}bays \"{bay}\" should give 1 to {KerbParking.MaxPerHundred} bays per 100 m");
                }

                kerb = kerb.With(use, perHundred);
            }

            if (charger != null)
            {
                if (kerb.EvCharging == 0)
                {
                    throw new FormatException($"\"{prefix}charger\" needs ev-charging bays");
                }

                kerb.Charger = Word<ChargerKind>(charger, prefix + "charger");
            }

            return kerb;
        }

        /// <summary>The prefix of the left kerb's own keys (#585).</summary>
        public const string LeftPrefix = "left_";

        /// <summary>The kerb parking keys; a preset that gives none keeps its strips as deep as they are.</summary>
        static readonly string[] KerbKeys = { "parking", "bays", "charger" };

        /// <summary>
        /// Every parking strip in <c>lanes</c> must be as deep as its kerb's
        /// layout: the left kerb's for a strip left of the middle, the right
        /// kerb's otherwise (one layout for both unless the left has its own).
        /// </summary>
        static void CheckStripDepths(RoadPresetData preset)
        {
            float total = 0f;
            foreach (PresetLane lane in preset.Lanes)
            {
                total += lane.Width;
            }

            float before = 0f;
            foreach (PresetLane lane in preset.Lanes)
            {
                bool right = before + lane.Width * 0.5f - total * 0.5f >= 0f;
                before += lane.Width;
                if (lane.Type != LaneType.Parking)
                {
                    continue;
                }

                KerbParking kerb = preset.KerbPerSide && !right ? preset.LeftKerb : preset.Kerb;
                float depth = KerbParking.StripWidth(kerb.Layout);
                if (lane.Width < depth - 1e-3f)
                {
                    throw new FormatException(
                        $"a parking strip {lane.Width.ToString("0.##", CultureInfo.InvariantCulture)} m deep is too shallow for {Kebab(kerb.Layout.ToString())} bays " +
                        $"({depth.ToString("0.##", CultureInfo.InvariantCulture)} m)");
                }
            }
        }

        /// <summary>The words <c>overhead</c> takes.</summary>
        public static readonly string[] OverheadWords = { "trolleybus", "tram", "rail", "third-rail" };

        /// <summary>
        /// Reads "driving forward 3.5", "sidewalk both 4 calcada" or "driving
        /// forward 3.25 setts turns=left+straight speed=60 users=bus+taxi": type,
        /// direction, width in metres, then an optional surface, optional turn
        /// markings, the lane's own speed limit in km/h (issue #923) and the road
        /// users it is signed for (issue #926). "light-rail both 3.2 setts gauntlet" is
        /// interlaced tram track (#1280).
        /// </summary>
        public static PresetLane ReadLane(string text)
        {
            const string shape = "<type> <direction> <width> [surface] [turns=<turn>+<turn>...] [speed=<km/h>] [users=<user>+<user>...] [gauntlet]";
            string[] parts = Split(text);
            if (parts.Length < 3 || parts.Length > 8)
            {
                throw new FormatException($"lane \"{text}\" should read \"{shape}\"");
            }

            LaneType type = Word<LaneType>(parts[0], "lane type");
            LaneDirection direction = Word<LaneDirection>(parts[1], "direction");
            float width = Width(parts[2], text);
            Surface? surface = null;
            TurnMask turns = TurnMask.None;
            bool turnsGiven = false;
            int speedKmh = 0;
            var users = LaneVehicles.None;
            bool speedGiven = false, usersGiven = false, gauntlet = false;
            for (int i = 3; i < parts.Length; i++)
            {
                if (parts[i] == GauntletWord)
                {
                    if (gauntlet)
                    {
                        throw new FormatException($"lane \"{text}\" says gauntlet twice");
                    }

                    if (type != LaneType.LightRail || direction != LaneDirection.Both)
                    {
                        throw new FormatException($"lane \"{text}\": only tram track that runs both ways can be gauntlet");
                    }

                    gauntlet = true;
                }
                else if (parts[i].StartsWith(SpeedPrefix, StringComparison.Ordinal))
                {
                    if (speedGiven)
                    {
                        throw new FormatException($"lane \"{text}\" gives speed twice");
                    }

                    speedGiven = true;
                    if (!int.TryParse(parts[i].Substring(SpeedPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out speedKmh)
                        || speedKmh < 5 || speedKmh > (int)Math.Round(LaneRules.MaxSpeedLimit * 3.6f))
                    {
                        throw new FormatException($"lane \"{text}\": speed is a limit in km/h, 5 to {Math.Round(LaneRules.MaxSpeedLimit * 3.6f)}");
                    }

                    if (!LaneRules.TakesSpeedLimit(type))
                    {
                        throw new FormatException($"lane \"{text}\": only lanes vehicles move on take a speed limit");
                    }
                }
                else if (parts[i].StartsWith(UsersPrefix, StringComparison.Ordinal))
                {
                    if (usersGiven)
                    {
                        throw new FormatException($"lane \"{text}\" gives users twice");
                    }

                    usersGiven = true;
                    users = ReadUsers(parts[i].Substring(UsersPrefix.Length), text);
                    if (!LaneRules.CanSign(type, users))
                    {
                        throw new FormatException($"lane \"{text}\": a {Kebab(type.ToString())} lane carries none of those users");
                    }

                    users = LaneRules.Normalised(type, users);
                }
                else if (parts[i].StartsWith(TurnsPrefix, StringComparison.Ordinal))
                {
                    if (turnsGiven)
                    {
                        throw new FormatException($"lane \"{text}\" gives turns twice");
                    }

                    turnsGiven = true;
                    turns = ReadTurns(parts[i].Substring(TurnsPrefix.Length), text);
                }
                else if (surface != null || turnsGiven || speedGiven || usersGiven || gauntlet)
                {
                    throw new FormatException($"lane \"{text}\" should read \"{shape}\"");
                }
                else
                {
                    surface = Word<Surface>(parts[i], "surface");
                }
            }

            if (turnsGiven)
            {
                if (!LaneStripChoices.HasTurns(type))
                {
                    throw new FormatException($"lane \"{text}\": only driving, bus and biking lanes take turn markings");
                }

                if (direction == LaneDirection.Both)
                {
                    throw new FormatException($"lane \"{text}\": turn markings need a lane that runs one way");
                }
            }

            return new PresetLane(type, direction, width, surface, turns, speedKmh, users, gauntlet);
        }

        const string TurnsPrefix = "turns=", SpeedPrefix = "speed=", UsersPrefix = "users=", GauntletWord = "gauntlet";

        /// <summary>The road users a lane can be signed for, in the files' order.</summary>
        static readonly LaneVehicles[] UserWords =
        {
            LaneVehicles.Car, LaneVehicles.Motorcycle, LaneVehicles.Lorry, LaneVehicles.Bus, LaneVehicles.Taxi, LaneVehicles.Bike,
        };

        /// <summary>Reads "bus+taxi": road users joined by '+' (car, motorcycle, lorry, bus, taxi, bike), each at most once.</summary>
        public static LaneVehicles ReadUsers(string words, string text)
        {
            var users = LaneVehicles.None;
            foreach (string word in words.Split('+'))
            {
                LaneVehicles user = LaneVehicles.None;
                foreach (LaneVehicles known in UserWords)
                {
                    if (string.Equals(Kebab(known.ToString()), word, StringComparison.Ordinal)) user = known;
                }

                if (user == LaneVehicles.None)
                {
                    throw new FormatException($"user '{word}' in \"{text}\" is not one of car, motorcycle, lorry, bus, taxi, bike");
                }

                if ((users & user) != 0)
                {
                    throw new FormatException($"user '{word}' in \"{text}\" is given twice");
                }

                users |= user;
            }

            return users;
        }

        /// <summary>"bus+taxi" for a lane's road users; empty for none.</summary>
        public static string UserWordsOf(LaneVehicles users)
        {
            var words = new List<string>();
            foreach (LaneVehicles user in UserWords)
            {
                if ((users & user) != 0) words.Add(Kebab(user.ToString()));
            }

            return string.Join("+", words);
        }

        /// <summary>Reads "left+straight": turn words joined by '+', each at most once.</summary>
        static TurnMask ReadTurns(string words, string text)
        {
            var turns = TurnMask.None;
            string[] parts = words.Split('+');
            if (parts.Length > LaneStripChoices.Turns.Length)
            {
                throw new FormatException($"lane \"{text}\" lists more turns than there are ({TurnWordList()})");
            }

            foreach (string word in parts)
            {
                TurnMask turn = TurnMask.None;
                foreach (TurnMask known in LaneStripChoices.Turns)
                {
                    if (string.Equals(TurnWord(known), word, StringComparison.Ordinal))
                    {
                        turn = known;
                    }
                }

                if (turn == TurnMask.None)
                {
                    throw new FormatException($"turn '{word}' in \"{text}\" is not one of {TurnWordList()}");
                }

                if ((turns & turn) != 0)
                {
                    throw new FormatException($"turn '{word}' in \"{text}\" is given twice");
                }

                turns |= turn;
            }

            return turns;
        }

        /// <summary>A single turn's word: "u-turn", "left", "slight-left", "straight", "slight-right", "right".</summary>
        public static string TurnWord(TurnMask turn) => Kebab(turn.ToString());

        static string TurnWordList()
        {
            var words = new List<string>();
            foreach (TurnMask turn in LaneStripChoices.Turns)
            {
                words.Add(TurnWord(turn));
            }

            return string.Join(", ", words);
        }

        /// <summary>"left+straight" for a lane's turn markings (in the lane editor's order, u-turn to right); empty for none.</summary>
        public static string TurnWords(TurnMask turns)
        {
            var words = new List<string>();
            foreach (TurnMask turn in LaneStripChoices.Turns)
            {
                if ((turns & turn) != 0)
                {
                    words.Add(TurnWord(turn));
                }
            }

            return string.Join("+", words);
        }

        static RailCrossSection ReadRail(string id, Dictionary<string, object> table)
        {
            string kindWord = Text(table, "kind", true);
            if (!RailKindExtensions.TryParse(kindWord, out RailKind kind))
            {
                throw new FormatException($"kind '{kindWord}' is not light-rail, metro, commuter, heavy or high-speed");
            }

            string electrificationWord = Text(table, "electrification", false) ?? "none";
            if (!ElectrificationExtensions.TryParse(electrificationWord, out Electrification electrification))
            {
                throw new FormatException($"electrification '{electrificationWord}' is not none, overhead or third-rail");
            }

            PowerSystem power = default;
            string powerText = Text(table, "power", false);
            if (powerText != null && !PowerSystem.TryParse(powerText, out power))
            {
                throw new FormatException($"power '{powerText}' is not a power system such as \"25kV 50Hz\" or \"750V DC\"");
            }

            if (electrification != Electrification.None && power.IsNone)
            {
                power = RailRules.Current.PowerOf(kind, electrification);
            }

            var strips = new List<RailStrip>();
            foreach (string strip in List(table, "strips", true))
            {
                strips.Add(ReadStrip(strip));
            }

            // Track for rubber-tyred trains (#1189): its guide bars are its conductor rails.
            bool rubberTyred = false;
            if (table.TryGetValue("rubber_tyred", out object rubber))
            {
                rubberTyred = rubber as bool? ?? throw new FormatException("rubber_tyred must be true or false");
                if (rubberTyred && electrification != Electrification.ThirdRail)
                {
                    throw new FormatException("rubber_tyred track needs electrification = \"third-rail\": its guide bars carry the current");
                }
            }

            // A glass-topped tube (#1179): only a kind drawn as a tube (the vacuum tube).
            bool glazed = false;
            if (table.TryGetValue("glazed", out object glass))
            {
                glazed = glass as bool? ?? throw new FormatException("glazed must be true or false");
                if (glazed && RailRules.Current.Kind(kind).Look != TrackLook.Tube)
                {
                    throw new FormatException("glazed is for a vacuum tube only: other track has no tube to glaze");
                }
            }

            // A maglev's track laid as a trough (#1178).
            bool trough = false;
            if (table.TryGetValue("trough", out object troughValue))
            {
                trough = troughValue as bool? ?? throw new FormatException("trough must be true or false");
                if (trough && kind != RailKind.Maglev)
                {
                    throw new FormatException("trough track needs kind = \"maglev\": it is a maglev's guideway");
                }
            }

            float clearance = table.ContainsKey("clearance") ? (float)Number(table, "clearance", true) : 0f;
            return new RailCrossSection(id, Text(table, "name", false) ?? id, kind, electrification, power,
                (float)Number(table, "speed", true) * Kmh, clearance, strips) { RubberTyred = rubberTyred, Glazed = glazed, Trough = trough };
        }

        /// <summary>Reads "cess 4.5", "interspace 1.5" or "track forward main 4.5 1668" (a dual-gauge track "1668+1435").</summary>
        public static RailStrip ReadStrip(string text)
        {
            string[] parts = Split(text);
            RailStripType type = parts.Length > 0 ? Word<RailStripType>(parts[0], "strip type") : RailStripType.Cess;
            if (type != RailStripType.Track)
            {
                if (parts.Length != 2)
                {
                    throw new FormatException($"strip \"{text}\" should read \"<cess|interspace> <width>\"");
                }

                return new RailStrip(type, Width(parts[1], text));
            }

            if (parts.Length != 5)
            {
                throw new FormatException($"track \"{text}\" should read \"track <direction> <role> <width> <gauge mm>\"");
            }

            string[] gauges = parts[4].Split('+');
            if (gauges.Length > 2 || !int.TryParse(gauges[0], NumberStyles.None, CultureInfo.InvariantCulture, out int gauge)
                || (gauges.Length == 2 && !int.TryParse(gauges[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                throw new FormatException($"gauge '{parts[4]}' should be millimetres, such as 1435 or 1668+1435");
            }

            int second = gauges.Length == 2 ? int.Parse(gauges[1], CultureInfo.InvariantCulture) : 0;
            return new RailStrip(RailStripType.Track, Width(parts[3], text),
                Word<TrackDirection>(parts[1], "direction"), Word<TrackRole>(parts[2], "track role"), gauge, second);
        }

        /// <summary>
        /// A preset file holding these presets, roads then railways, that
        /// <see cref="Parse"/> reads back to the same presets: what a tool or a
        /// player's exported road writes. Keys at their defaults are left out.
        /// </summary>
        public static string Write(IEnumerable<RoadPresetData> roads, IEnumerable<RailCrossSection> rails = null)
        {
            var sb = new StringBuilder();
            foreach (RoadPresetData road in roads ?? Array.Empty<RoadPresetData>())
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("[").Append(Quote(road.Id)).Append("]\n");
                sb.Append("name = ").Append(Quote(road.Name ?? road.Id)).Append('\n');
                sb.Append("class = ").Append(Quote(Kebab(road.Class.ToString()))).Append('\n');
                sb.Append("speed = ").Append(KmhText(road.SpeedLimit)).Append('\n');
                if (TrackGauges.NeedsSaving(road.TrackGaugeMm))   // standard gauge is what a file without the key has
                {
                    sb.Append("gauge = ").Append(road.TrackGaugeMm.ToString(CultureInfo.InvariantCulture)).Append('\n');
                }

                var lanes = new List<string>();
                foreach (PresetLane lane in road.Lanes)
                {
                    lanes.Add(WriteLane(lane));
                }

                AppendList(sb, "lanes", lanes, true);
                AppendList(sb, "supplements", road.Supplements, false);
                AppendList(sb, "overhead", road.Overhead, false);
                AppendList(sb, "starter", road.Starter, false);
                if (road.BusStops != BusStoppingRule.ByClass)
                {
                    sb.Append("bus_stops = ").Append(road.BusStops == BusStoppingRule.Allowed ? "true" : "false").Append('\n');
                }

                if (road.Steps) sb.Append("steps = true\n");
                if (road.Link) sb.Append("link = true\n");
                KerbParking kerb = road.Kerb;
                if (kerb.Layout != ParkingLayout.Parallel)
                {
                    sb.Append("parking = ").Append(Quote(Kebab(kerb.Layout.ToString()))).Append('\n');
                }

                List<string> bays = BayWords(kerb);
                AppendList(sb, "bays", bays, false);
                if (kerb.EvCharging > 0 && kerb.Charger != default(ChargerKind))
                {
                    sb.Append("charger = ").Append(Quote(Kebab(kerb.Charger.ToString()))).Append('\n');
                }

                // The left kerb's own keys (#585), each only where it differs from the right kerb's.
                if (road.KerbPerSide && !KerbParking.Alike(road.LeftKerb, kerb))
                {
                    KerbParking left = road.LeftKerb;
                    if (left.Layout != kerb.Layout)
                    {
                        sb.Append(LeftPrefix).Append("parking = ").Append(Quote(Kebab(left.Layout.ToString()))).Append('\n');
                    }

                    List<string> leftBays = BayWords(left);
                    if (string.Join(",", leftBays) != string.Join(",", bays))
                    {
                        AppendList(sb, LeftPrefix + "bays", leftBays, true);
                    }

                    if (left.EvCharging > 0 && left.Charger != kerb.Charger)
                    {
                        sb.Append(LeftPrefix).Append("charger = ").Append(Quote(Kebab(left.Charger.ToString()))).Append('\n');
                    }
                }
            }

            foreach (RailCrossSection rail in rails ?? Array.Empty<RailCrossSection>())
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("[").Append(Quote(rail.Id)).Append("]\n");
                sb.Append("network = \"rail\"\n");
                sb.Append("name = ").Append(Quote(rail.Name ?? rail.Id)).Append('\n');
                sb.Append("kind = ").Append(Quote(rail.Kind.IdPart())).Append('\n');
                sb.Append("electrification = ").Append(Quote(rail.Electrification.IdPart())).Append('\n');
                if (!rail.Power.IsNone)
                {
                    sb.Append("power = ").Append(Quote(rail.Power.ToString())).Append('\n');
                }

                sb.Append("speed = ").Append(KmhText(rail.SpeedLimit)).Append('\n');
                if (rail.Clearance > 0f)
                {
                    sb.Append("clearance = ").Append(Metres(rail.Clearance)).Append('\n');
                }

                if (rail.Glazed)
                {
                    sb.Append("glazed = true\n");   // a glass-topped tube (#1179)
                }

                var strips = new List<string>();
                foreach (RailStrip strip in rail.Strips)
                {
                    strips.Add(WriteStrip(strip));
                }

                AppendList(sb, "strips", strips, true);
            }

            return sb.ToString();
        }

        /// <summary>A kerb's reserved bays as the <c>bays</c> key lists them: "disabled 2".</summary>
        static List<string> BayWords(KerbParking kerb)
        {
            var bays = new List<string>();
            foreach (BayUse use in KerbParking.Reserved)
            {
                if (kerb.PerHundred(use) > 0)
                {
                    bays.Add($"{Kebab(use.ToString())} {kerb.PerHundred(use).ToString(CultureInfo.InvariantCulture)}");
                }
            }

            return bays;
        }

        /// <summary>A lane as <see cref="ReadLane"/> reads it: "driving forward 3.25 setts turns=left+straight".</summary>
        public static string WriteLane(PresetLane lane)
        {
            string text = $"{Kebab(lane.Type.ToString())} {Kebab(lane.Direction.ToString())} {Metres(lane.Width)}";
            if (lane.Surface.HasValue)
            {
                text += " " + Kebab(lane.Surface.Value.ToString());
            }

            if (lane.Turns != TurnMask.None)
            {
                text += " " + TurnsPrefix + TurnWords(lane.Turns);
            }

            if (lane.SpeedLimitKmh > 0)
            {
                text += " " + SpeedPrefix + lane.SpeedLimitKmh.ToString(CultureInfo.InvariantCulture);
            }

            if (lane.Vehicles != LaneVehicles.None)
            {
                text += " " + UsersPrefix + UserWordsOf(lane.Vehicles);
            }

            if (lane.Gauntlet)
            {
                text += " " + GauntletWord;
            }

            return text;
        }

        /// <summary>A strip as <see cref="ReadStrip"/> reads it: "cess 3" or "track both main 4 1668+1435".</summary>
        public static string WriteStrip(RailStrip strip)
        {
            if (!strip.IsTrack)
            {
                return $"{Kebab(strip.Type.ToString())} {Metres(strip.Width)}";
            }

            string gauge = strip.GaugeMm.ToString(CultureInfo.InvariantCulture);
            if (strip.SecondGaugeMm > 0)
            {
                gauge += "+" + strip.SecondGaugeMm.ToString(CultureInfo.InvariantCulture);
            }

            return $"track {Kebab(strip.Direction.ToString())} {Kebab(strip.Role.ToString())} {Metres(strip.Width)} {gauge}";
        }

        static void AppendList(StringBuilder sb, string key, List<string> items, bool always)
        {
            if (items.Count == 0 && !always)
            {
                return;
            }

            sb.Append(key).Append(" = [");
            if (items.Count > 0)
            {
                sb.Append('\n');
                foreach (string item in items)
                {
                    sb.Append("  ").Append(Quote(item)).Append(",\n");
                }
            }

            sb.Append("]\n");
        }

        /// <summary>A speed in metres per second as the km/h the file gives, to the thousandth.</summary>
        static string KmhText(float metresPerSecond) =>
            Math.Round(metresPerSecond * 3.6, 3).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Metres, written so they read back to the same float.</summary>
        static string Metres(float metres) => metres.ToString("R", CultureInfo.InvariantCulture);

        static string Quote(string text)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in text ?? string.Empty)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\r': sb.Append("\\r"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }

            return sb.Append('"').ToString();
        }

        /// <summary>An enum value from its name in lower case with hyphens: "shared-left-turn" is SharedLeftTurn.</summary>
        public static T Word<T>(string word, string what) where T : struct, Enum
        {
            string wanted = (word ?? string.Empty).Replace("-", string.Empty).Replace("_", string.Empty);
            foreach (T value in (T[])Enum.GetValues(typeof(T)))
            {
                if (string.Equals(value.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }

            var known = new List<string>();
            foreach (T value in (T[])Enum.GetValues(typeof(T)))
            {
                known.Add(Kebab(value.ToString()));
            }

            throw new FormatException($"{what} '{word}' is not one of {string.Join(", ", known)}");
        }

        /// <summary>"SharedLeftTurn" as "shared-left-turn".</summary>
        public static string Kebab(string name)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]))
                {
                    sb.Append('-');
                }

                sb.Append(char.ToLowerInvariant(name[i]));
            }

            return sb.ToString();
        }

        static string[] Split(string text) => (text ?? string.Empty).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        static float Width(string word, string text)
        {
            if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double width) || !(width > 0) || width > 50)
            {
                throw new FormatException($"width '{word}' in \"{text}\" should be metres above 0");
            }

            return (float)width;
        }

        static string Text(Dictionary<string, object> table, string key, bool required)
        {
            if (!table.TryGetValue(key, out object value))
            {
                if (required) throw new FormatException($"\"{key}\" is missing");
                return null;
            }

            return value as string ?? throw new FormatException($"\"{key}\" must be a string");
        }

        static double Number(Dictionary<string, object> table, string key, bool required)
        {
            if (!table.TryGetValue(key, out object value))
            {
                return required ? throw new FormatException($"\"{key}\" is missing") : 0;
            }

            return value switch
            {
                long l => l,
                double d => d,
                _ => throw new FormatException($"\"{key}\" must be a number"),
            };
        }

        static List<string> List(Dictionary<string, object> table, string key, bool required)
        {
            var list = new List<string>();
            if (!table.TryGetValue(key, out object value))
            {
                return required ? throw new FormatException($"\"{key}\" is missing") : list;
            }

            if (!(value is List<object> items))
            {
                throw new FormatException($"\"{key}\" must be a list of strings");
            }

            foreach (object item in items)
            {
                list.Add(item as string ?? throw new FormatException($"\"{key}\" must be a list of strings"));
            }

            return list;
        }
    }
}
