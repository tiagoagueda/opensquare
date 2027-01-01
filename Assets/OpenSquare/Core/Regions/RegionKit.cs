using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// One region's kit (issue #771): what a package's <c>regions/*.toml</c> bundles
    /// for a place, so a region is one file and no code. It names the countries the
    /// kit is for, the units and currency shown there, the speed signs and road
    /// markings (as data, see <see cref="SpeedSignStyle"/> and
    /// <see cref="RoadMarkingStyle"/>), the building tradition, the packages that hold
    /// its vehicles and buildings, a ruleset, and the culture its people, firms and
    /// districts are named in (<see cref="OpenSquare.Core.Naming.CultureNameCatalog"/>).
    /// Nothing in the code names a country: a kit is data, docs/MODDING.md "Region kits".
    /// Pure.
    /// </summary>
    public sealed class RegionKit
    {
        public const string Folder = "regions/";

        /// <summary>Most entries a list in a kit may have.</summary>
        public const int MaxList = 200;

        /// <summary>The kit's id: lower case letters, digits and '-'.</summary>
        public string Id { get; private set; } = string.Empty;

        /// <summary>The name shown for the region, English (translated where it is shown).</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>The ISO 3166 codes, upper case, the kit is for: what picks it for a map's place or a ruleset's country.</summary>
        public IReadOnlyList<string> Countries => m_Countries;

        /// <summary>The units the region reads measures in.</summary>
        public UnitSystem Units { get; private set; } = UnitSystem.Metric;

        /// <summary>The money the region shows where the ruleset names none (<see cref="Setup.Currency.Choose"/>); null: none.</summary>
        public Currency Currency { get; private set; }

        /// <summary>The speed signs of the region, written in the kit itself (<c>[signs]</c>); null: those of <see cref="Convention"/>.</summary>
        public SpeedSignStyle Signs { get; private set; }

        /// <summary>The sign convention the kit names (<c>signs = "vienna"</c>, #962, <see cref="SignConventions"/>); empty: the default one, or <see cref="Signs"/>.</summary>
        public string Convention { get; private set; } = string.Empty;

        /// <summary>The rail speed boards of the region (#1002, <c>[rail_boards]</c>); null: the game's own plain board for its units.</summary>
        public Rail.RailBoardStyle RailBoards { get; private set; }

        /// <summary>The road markings of the region (its id is the signs' id, or the kit's); null: the game's own.</summary>
        public RoadMarkingStyle Markings { get; private set; }

        /// <summary>The building tradition generated buildings are drawn in.</summary>
        public BuildingRegion Buildings { get; private set; } = BuildingRegion.Generic;

        /// <summary>The culture whose names are used (<c>names/*.toml</c>); empty: the neutral one.</summary>
        public string Culture { get; private set; } = string.Empty;

        /// <summary>The ruleset the region plays by, as "package/ruleset"; empty: the player's choice.</summary>
        public string Ruleset { get; private set; } = string.Empty;

        /// <summary>The packages whose vehicles, buildings and signs the kit uses; each must be loaded for the kit to be whole.</summary>
        public IReadOnlyList<string> Packages => m_Packages;

        /// <summary>
        /// The world region the kit is for (<c>region = "east-asia"</c>, #962; one of
        /// <see cref="WorldRegions.Ids"/>); empty when the kit names none, and then
        /// <see cref="RegionKitCatalog"/> takes it from its countries.
        /// </summary>
        public string Region { get; private set; } = string.Empty;

        /// <summary>The asset (package/asset) whose picture stands for the region on the new-game page (<c>picture</c>, #962); empty for none.</summary>
        public string Picture { get; private set; } = string.Empty;

        /// <summary>The side the kit's countries drive on (<c>traffic = "left"</c>, #962): the new-game default for maps there; null when the kit says nothing.</summary>
        public TrafficSide? Traffic { get; private set; }

        /// <summary>
        /// The kit's countries that drive on the other side than <see cref="Traffic"/> (<c>traffic_exceptions</c>, #1503):
        /// Vanuatu keeps right in the Pacific kit, which keeps left.
        /// </summary>
        public IReadOnlyList<string> TrafficExceptions => m_TrafficExceptions;

        /// <summary>The side one of the kit's countries drives on; null when the kit says nothing.</summary>
        public TrafficSide? TrafficIn(string country)
        {
            if (!Traffic.HasValue || !m_TrafficExceptions.Contains((country ?? string.Empty).Trim().ToUpperInvariant())) return Traffic;
            return Traffic == TrafficSide.Left ? TrafficSide.Right : TrafficSide.Left;
        }

        /// <summary>
        /// The models the game places by itself where the kit is in force (<c>[models]</c>, #962):
        /// slot (<see cref="ModelSlots"/>) to full asset id. Missing slots keep the game's own.
        /// </summary>
        public IReadOnlyDictionary<string, string> Models => m_Models;

        /// <summary>
        /// The slots of <c>[models]</c>: the street lamp column, the stop and give-way signs,
        /// the turn-on-red, no-turn-on-red, bus-gate and road-closed signs, the bollard, the
        /// distribution pole, the 132 kV and 400 kV pylons, the buffer stop, the signal box, the lorry signs and what stands at road works.
        /// Each replacement must be drawn in the frame of the model it replaces (docs/MODDING.md).
        /// </summary>
        public static readonly string[] ModelSlots =
        {
            "lamp", "stop", "give_way", "turn_on_red", "no_turn_on_red", "bus_gate", "road_closed", "bollard",
            "distribution_pole", "pylon_132kv", "pylon_400kv", "buffer_stop", "signal_box",
            "lorry_route", "no_through_lorries", "no_lorries", // lorry signs (#736)
            "traffic_cone", "works_barrier", "pedestrian_barrier", "road_works", "no_entry", // road works (#730)
        };

        /// <summary>The region's calendar of festive lights and city events (<c>calendar = "package/id"</c>, issues #761 and #785; <see cref="Festivities.RegionCalendar"/>); empty for the world's.</summary>
        public string Calendar { get; private set; } = string.Empty;

        /// <summary>The package the kit came from, for messages.</summary>
        public string Source { get; private set; } = string.Empty;

        readonly List<string> m_Countries = new List<string>();
        readonly List<string> m_TrafficExceptions = new List<string>();
        readonly List<string> m_Packages = new List<string>();
        readonly Dictionary<string, string> m_Models = new Dictionary<string, string>(StringComparer.Ordinal);

        static readonly HashSet<string> s_Keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "countries", "units", "culture", "buildings", "ruleset", "packages", "signs", "markings", "currency",
            "rail_boards", // #1002
            "region", "picture", "traffic", "models", // #962
            "traffic_exceptions", // #1503
            "calendar", // #761, #785
        };

        static readonly HashSet<string> s_SignKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "model_prefix", "limits", "zone_prefix", "zone_limits", "lane_signs",
        };

        static readonly HashSet<string> s_RailBoardKeys = new HashSet<string>(StringComparer.Ordinal) { "id", "model_prefix", "limits" }; // #1002

        static readonly HashSet<string> s_CurrencyKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "code", "symbol", "format", "price_scale",
        };

        /// <summary>Whether a text is a sound id: 1 to 40 of lower case letters, digits and '-', not starting or ending with '-'.</summary>
        public static bool IsId(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 40 || text[0] == '-' || text[text.Length - 1] == '-') return false;
            foreach (char c in text)
            {
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-')) return false;
            }

            return true;
        }

        /// <summary>Reads one file's text; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static RegionKit Parse(string where, string text, List<string> errors)
        {
            RegionKit Fail(string why)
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

            var kit = new RegionKit { Source = where };
            if (!(root.TryGetValue("id", out object id) && id is string idText && IsId(idText)))
            {
                return Fail("'id' must be 1 to 40 lower case letters, digits and '-', such as \"us\"");
            }

            kit.Id = idText;
            if (!Text(root, "name", out string name, 60, required: true, out string bad)) return Fail(bad);
            kit.Name = name;
            if (!Text(root, "culture", out string culture, 40, required: false, out bad)) return Fail(bad);
            kit.Culture = culture.ToLowerInvariant();
            if (!Text(root, "ruleset", out string ruleset, 100, required: false, out bad)) return Fail(bad);
            kit.Ruleset = ruleset;

            if (root.TryGetValue("countries", out object countries))
            {
                if (!(Strings(countries) is string[] codes) || codes.Length > MaxList) return Fail("'countries' must be a list of ISO 3166 codes such as \"US\"");
                foreach (string code in codes)
                {
                    string upper = code.Trim().ToUpperInvariant();
                    if (upper.Length != 2 || !(upper[0] >= 'A' && upper[0] <= 'Z' && upper[1] >= 'A' && upper[1] <= 'Z')) return Fail($"country '{code}' is not an ISO 3166 code of two letters");
                    if (!kit.m_Countries.Contains(upper)) kit.m_Countries.Add(upper);
                }
            }

            if (root.TryGetValue("units", out object units))
            {
                if (!(units is string unitsText)) return Fail("'units' must be \"metric\" or \"imperial\"");
                if (unitsText == "metric") kit.Units = UnitSystem.Metric;
                else if (unitsText == "imperial") kit.Units = UnitSystem.Imperial;
                else return Fail("'units' must be \"metric\" or \"imperial\"");
            }

            if (root.TryGetValue("buildings", out object buildings))
            {
                if (!(buildings is string buildingsText) || buildingsText.Length == 0 || !char.IsLetter(buildingsText[0]) || !Enum.TryParse(buildingsText, true, out BuildingRegion region) || !Enum.IsDefined(typeof(BuildingRegion), region))
                {
                    return Fail($"'buildings' must be one of {string.Join(", ", Enum.GetNames(typeof(BuildingRegion)))}");
                }

                kit.Buildings = region;
            }

            if (root.TryGetValue("packages", out object packages))
            {
                if (!(Strings(packages) is string[] ids) || ids.Length > MaxList) return Fail("'packages' must be a list of package ids");
                foreach (string package in ids)
                {
                    if (package.Length == 0 || package.Length > 100) return Fail($"package id '{package}' is not sound");
                    if (!kit.m_Packages.Contains(package)) kit.m_Packages.Add(package);
                }
            }

            if (root.TryGetValue("signs", out object signs) && signs is string convention)
            {
                if (!IsId(convention)) return Fail("'signs' must be a sign convention's id, such as \"vienna\", or a [signs] table");
                kit.Convention = convention;
            }
            else if (signs != null)
            {
                kit.Signs = ParseSigns(signs, "signs", true, kit.Id, kit.Units, out bad);
                if (kit.Signs == null) return Fail(bad);
            }

            if (root.TryGetValue("markings", out object markings))
            {
                kit.Markings = ParseMarkings(markings, kit.Signs?.Id ?? kit.Id, out bad);
                if (kit.Markings == null) return Fail(bad);
            }

            if (root.TryGetValue("currency", out object currency))
            {
                kit.Currency = ParseCurrency(currency, out bad);
                if (kit.Currency == null) return Fail(bad);
            }

            if (root.TryGetValue("rail_boards", out object railBoards))
            {
                kit.RailBoards = ParseRailBoards(railBoards, kit.Id, kit.Units, out bad);
                if (kit.RailBoards == null) return Fail(bad);
            }

            // The world region, its picture, the driving side and the models placed by the game (#962).
            if (root.TryGetValue("region", out object regionValue))
            {
                if (!(regionValue is string regionText) || !WorldRegions.IsId(regionText))
                {
                    return Fail($"'region' must be one of {string.Join(", ", WorldRegions.Ids)}");
                }

                kit.Region = regionText;
            }

            if (root.TryGetValue("picture", out object pictureValue))
            {
                if (!(pictureValue is string pictureText) || !IsFullAssetId(pictureText))
                {
                    return Fail("'picture' must be an asset's full id, such as \"core.region-east-asia/machiya\"");
                }

                kit.Picture = pictureText;
            }

            // The calendar of festive lights and city events (#761, #785).
            if (root.TryGetValue("calendar", out object calendarValue))
            {
                if (!(calendarValue is string calendarText) || !IsFullAssetId(calendarText))
                {
                    return Fail("'calendar' must be a calendar's full id, such as \"core.festive/china\"");
                }

                kit.Calendar = calendarText;
            }

            if (root.TryGetValue("traffic", out object trafficValue))
            {
                if (trafficValue is string t && t == "left") kit.Traffic = TrafficSide.Left;
                else if (trafficValue is string r && r == "right") kit.Traffic = TrafficSide.Right;
                else return Fail("'traffic' must be \"left\" or \"right\"");
            }

            // The countries of the kit that keep to the other side (#1503).
            if (root.TryGetValue("traffic_exceptions", out object exceptions))
            {
                if (!kit.Traffic.HasValue) return Fail("'traffic_exceptions' needs 'traffic', the side the other countries drive on");
                if (!(Strings(exceptions) is string[] others) || others.Length > MaxList) return Fail("'traffic_exceptions' must be a list of ISO 3166 codes such as \"VU\"");
                foreach (string code in others)
                {
                    string upper = code.Trim().ToUpperInvariant();
                    if (!kit.m_Countries.Contains(upper)) return Fail($"'traffic_exceptions' names '{code}', which is not one of the kit's 'countries'");
                    if (!kit.m_TrafficExceptions.Contains(upper)) kit.m_TrafficExceptions.Add(upper);
                }
            }

            if (root.TryGetValue("models", out object modelsValue))
            {
                if (!(modelsValue is Dictionary<string, object> models)) return Fail("[models] must be a table");
                foreach (KeyValuePair<string, object> m in models)
                {
                    if (Array.IndexOf(ModelSlots, m.Key) < 0) return Fail($"[models] has an unknown slot '{m.Key}' (expected {string.Join(", ", ModelSlots)})");
                    if (!(m.Value is string model) || !IsFullAssetId(model)) return Fail($"[models] '{m.Key}' must be an asset's full id, such as \"core.region-north-america/cobra-head-lamp\"");
                    kit.m_Models[m.Key] = model;
                }
            }

            return kit;
        }

        /// <summary>Whether a text looks like a full asset id: a package id, '/', an asset id.</summary>
        static bool IsFullAssetId(string text)
        {
            int slash = text.IndexOf('/');
            return slash > 0 && slash < text.Length - 1 && text.Length <= 200 && text.IndexOf('/', slash + 1) < 0 && text.IndexOf(' ') < 0;
        }

        /// <summary>A kit's rail speed boards (#1002): <c>model_prefix</c> and <c>limits</c>, in the kit's units, and an optional <c>id</c>.</summary>
        static Rail.RailBoardStyle ParseRailBoards(object table, string kitId, UnitSystem units, out string bad)
        {
            bad = null;
            if (!(table is Dictionary<string, object> boards))
            {
                bad = "[rail_boards] must be a table";
                return null;
            }

            foreach (string key in boards.Keys)
            {
                if (!s_RailBoardKeys.Contains(key))
                {
                    bad = $"[rail_boards] has an unknown key '{key}'";
                    return null;
                }
            }

            string id = kitId;
            if (boards.TryGetValue("id", out object idValue))
            {
                if (!(idValue is string idText) || !IsId(idText))
                {
                    bad = "[rail_boards] 'id' must be lower case letters, digits and '-'";
                    return null;
                }

                id = idText;
            }

            if (!Text(boards, "model_prefix", out string prefix, 200, required: true, out bad))
            {
                bad = "[rail_boards] " + bad;
                return null;
            }

            if (!boards.TryGetValue("limits", out object limitsValue) || !Ints(limitsValue, out int[] limits) || limits.Length == 0 || limits.Any(l => l <= 0))
            {
                bad = "[rail_boards] 'limits' must be a list of whole speeds above 0, such as [10, 20, 30]";
                return null;
            }

            return new Rail.RailBoardStyle(id, units, prefix, limits);
        }

        /// <summary>What a kit asks of the packages that are loaded: one text a problem. Empty when the kit is whole.</summary>
        public List<string> Problems(ICollection<string> loadedPackages)
        {
            var problems = new List<string>();
            foreach (string package in m_Packages)
            {
                if (!loadedPackages.Contains(package)) problems.Add($"{Source}: the package '{package}' is not loaded");
            }

            int slash = Ruleset.IndexOf('/');
            if (Ruleset.Length > 0)
            {
                if (slash <= 0 || slash == Ruleset.Length - 1) problems.Add($"{Source}: 'ruleset' must be \"package/ruleset\"");
                else if (!loadedPackages.Contains(Ruleset.Substring(0, slash))) problems.Add($"{Source}: the ruleset's package '{Ruleset.Substring(0, slash)}' is not loaded");
            }

            return problems;
        }

        static bool Text(Dictionary<string, object> table, string key, out string value, int max, bool required, out string bad)
        {
            value = string.Empty;
            bad = null;
            if (!table.TryGetValue(key, out object raw))
            {
                if (!required) return true;
                bad = $"'{key}' is needed";
                return false;
            }

            if (!(raw is string text) || (required && text.Trim().Length == 0) || text.Length > max)
            {
                bad = $"'{key}' must be a text of at most {max} characters";
                return false;
            }

            foreach (char c in text)
            {
                if (char.IsControl(c))
                {
                    bad = $"'{key}' has a control character";
                    return false;
                }
            }

            value = text.Trim();
            return true;
        }

        static string[] Strings(object value)
        {
            if (!(value is List<object> list)) return null;
            var result = new string[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is string s)) return null;
                result[i] = s;
            }

            return result;
        }

        static bool Ints(object value, out int[] numbers)
        {
            numbers = null;
            if (!(value is List<object> list) || list.Count > MaxList) return false;
            numbers = new int[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is long n) || n < 1 || n > 1000) return false;
                numbers[i] = (int)n;
            }

            return true;
        }

        /// <summary>One set of speed signs: a kit's <c>[signs]</c>, or a convention's set for its units (#962), which has no id of its own.</summary>
        internal static SpeedSignStyle ParseSigns(object table, string name, bool withId, string kitId, UnitSystem units, out string bad)
        {
            bad = null;
            if (!(table is Dictionary<string, object> signs))
            {
                bad = $"[{name}] must be a table";
                return null;
            }

            foreach (string key in signs.Keys)
            {
                if (!s_SignKeys.Contains(key) || (key == "id" && !withId))
                {
                    bad = $"[{name}] has an unknown key '{key}'";
                    return null;
                }
            }

            string id = kitId;
            if (signs.TryGetValue("id", out object idValue))
            {
                if (!(idValue is string idText) || !IsId(idText))
                {
                    bad = $"[{name}] 'id' must be lower case letters, digits and '-'";
                    return null;
                }

                id = idText;
            }

            if (!Text(signs, "model_prefix", out string prefix, 200, required: true, out bad))
            {
                bad = $"[{name}] {bad}";
                return null;
            }

            if (!signs.TryGetValue("limits", out object limitsValue) || !Ints(limitsValue, out int[] limits) || limits.Length == 0)
            {
                bad = $"[{name}] 'limits' must be a list of whole speed limits, such as [20, 30, 50]";
                return null;
            }

            string zonePrefix = null;
            int[] zoneLimits = null;
            if (signs.ContainsKey("zone_prefix") || signs.ContainsKey("zone_limits"))
            {
                if (!Text(signs, "zone_prefix", out zonePrefix, 200, required: true, out bad))
                {
                    bad = $"[{name}] {bad}";
                    return null;
                }

                if (!signs.TryGetValue("zone_limits", out object zoneValue) || !Ints(zoneValue, out zoneLimits) || zoneLimits.Length == 0)
                {
                    bad = $"[{name}] 'zone_limits' must be a list of whole speed limits, and goes with 'zone_prefix'";
                    return null;
                }
            }

            bool laneSigns = false;
            if (signs.TryGetValue("lane_signs", out object lane))
            {
                if (!(lane is bool b))
                {
                    bad = $"[{name}] 'lane_signs' must be true or false";
                    return null;
                }

                laneSigns = b;
            }

            return new SpeedSignStyle(id, units, prefix, limits, zonePrefix, zoneLimits) { LaneSigns = laneSigns };
        }

        static bool Float(Dictionary<string, object> table, string key, ref float field, float min, float max, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            double value;
            if (raw is long l) value = l;
            else if (raw is double d) value = d;
            else value = double.NaN;
            if (!(value >= min && value <= max))
            {
                bad = $"[markings] '{key}' must be a number from {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}";
                return false;
            }

            field = (float)value;
            return true;
        }

        static bool Bool(Dictionary<string, object> table, string key, ref bool field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            if (!(raw is bool b))
            {
                bad = $"[markings] '{key}' must be true or false";
                return false;
            }

            field = b;
            return true;
        }

        static bool Colour(Dictionary<string, object> table, string key, ref MarkingColour field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            if (raw is string s && s == "white") field = MarkingColour.White;
            else if (raw is string y && y == "yellow") field = MarkingColour.Yellow;
            else
            {
                bad = $"[markings] '{key}' must be \"white\" or \"yellow\"";
                return false;
            }

            return true;
        }

        static bool Edge(Dictionary<string, object> table, string key, ref EdgeLineKind field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            if (raw is string s && s == "none") field = EdgeLineKind.None;
            else if (raw is string a && a == "solid") field = EdgeLineKind.Solid;
            else if (raw is string d && d == "dashed") field = EdgeLineKind.Dashed;
            else
            {
                bad = $"[markings] '{key}' must be \"none\", \"solid\" or \"dashed\"";
                return false;
            }

            return true;
        }

        /// <summary>The colour of a kind of lane (#1406).</summary>
        static bool Tint(Dictionary<string, object> table, string key, ref LaneTint field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            switch (raw as string)
            {
                case "none": field = LaneTint.None; return true;
                case "red": field = LaneTint.Red; return true;
                case "green": field = LaneTint.Green; return true;
                case "blue": field = LaneTint.Blue; return true;
                case "yellow": field = LaneTint.Yellow; return true;
            }

            bad = $"[markings] '{key}' must be \"none\", \"red\", \"green\", \"blue\" or \"yellow\"";
            return false;
        }

        /// <summary>A word painted on the road (#1406), in letters the game can paint; empty for none.</summary>
        static bool Word(Dictionary<string, object> table, string key, ref string field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            if (raw is string text && (text.Length == 0 || Roads.Paint.RoadLettering.CanPaint(text)))
            {
                field = Roads.Paint.RoadLettering.Clean(text);
                return true;
            }

            bad = $"[markings] '{key}' must be at most {Roads.Paint.RoadLettering.MaxLength} Latin capitals, digits and spaces";
            return false;
        }

        /// <summary>The words the text tool offers (#1406), with commas between them.</summary>
        static bool Words(Dictionary<string, object> table, string key, ref string[] field, out string bad)
        {
            bad = null;
            if (!table.TryGetValue(key, out object raw)) return true;
            var words = new List<string>();
            foreach (string word in (raw as string ?? "?").Split(','))
            {
                if (!Roads.Paint.RoadLettering.CanPaint(word))
                {
                    bad = $"[markings] '{key}' must be words with commas between them, each at most {Roads.Paint.RoadLettering.MaxLength} Latin capitals, digits and spaces";
                    return false;
                }

                words.Add(Roads.Paint.RoadLettering.Clean(word));
            }

            field = words.ToArray();
            return true;
        }

        static RoadMarkingStyle ParseMarkings(object table, string id, out string bad)
        {
            bad = null;
            if (!(table is Dictionary<string, object> m))
            {
                bad = "[markings] must be a table";
                return null;
            }

            var known = new HashSet<string>(StringComparer.Ordinal)
            {
                "centre_colour", "lane_colour", "dash_length", "dash_gap", "fast_dash_length", "fast_dash_gap", "fast_from",
                "centre_line_from_width", "double_line_spacing", "parking_edge", "shoulder_edge", "buffer_edge", "bike_edge",
                "mouth_edge", "outer_edge_lines", "compound_turn_lane_lines", "solid_where_change_banned", "give_way_teeth",
                "unmarked_crossing_edges", "zebra_bar", "zebra_gap", "zebra_length", "stop_line_width", "give_way_dash",
                "give_way_gap", "lane_arrows",
                // #1406: level crossings, coloured lanes, bays, boxes and words.
                "level_crossing_stop_line", "bus_lane_colour", "tram_lane_colour", "bike_lane_colour", "lane_symbols", "bus_lane_text",
                "bay_lines", "taxi_text", "police_text", "loading_text", "box_colour", "hatch_colour", "words",
            };
            foreach (string key in m.Keys)
            {
                if (!known.Contains(key))
                {
                    bad = $"[markings] has an unknown key '{key}'";
                    return null;
                }
            }

            var s = new RoadMarkingStyle(id);
            bool ok =
                Colour(m, "centre_colour", ref s.CentreColour, out bad)
                && Colour(m, "lane_colour", ref s.LaneColour, out bad)
                && Float(m, "dash_length", ref s.DashLength, 0.1f, 50f, out bad)
                && Float(m, "dash_gap", ref s.DashGap, 0.1f, 50f, out bad)
                && Float(m, "fast_dash_length", ref s.FastDashLength, 0.1f, 50f, out bad)
                && Float(m, "fast_dash_gap", ref s.FastDashGap, 0.1f, 50f, out bad)
                && Float(m, "fast_from", ref s.FastFrom, 1f, 100f, out bad)
                && Float(m, "centre_line_from_width", ref s.CentreLineFromWidth, 0f, 20f, out bad)
                && Float(m, "double_line_spacing", ref s.DoubleLineSpacing, 0.05f, 2f, out bad)
                && Edge(m, "parking_edge", ref s.ParkingEdge, out bad)
                && Edge(m, "shoulder_edge", ref s.ShoulderEdge, out bad)
                && Edge(m, "buffer_edge", ref s.BufferEdge, out bad)
                && Edge(m, "bike_edge", ref s.BikeEdge, out bad)
                && Edge(m, "mouth_edge", ref s.MouthEdge, out bad)
                && Bool(m, "outer_edge_lines", ref s.OuterEdgeLines, out bad)
                && Bool(m, "compound_turn_lane_lines", ref s.CompoundTurnLaneLines, out bad)
                && Bool(m, "solid_where_change_banned", ref s.SolidWhereChangeBanned, out bad)
                && Bool(m, "give_way_teeth", ref s.GiveWayTeeth, out bad)
                && Bool(m, "unmarked_crossing_edges", ref s.UnmarkedCrossingEdges, out bad)
                && Float(m, "zebra_bar", ref s.ZebraBar, 0.05f, 5f, out bad)
                && Float(m, "zebra_gap", ref s.ZebraGap, 0.05f, 5f, out bad)
                && Float(m, "zebra_length", ref s.ZebraLength, 0.5f, 20f, out bad)
                && Float(m, "stop_line_width", ref s.StopLineWidth, 0.05f, 2f, out bad)
                && Float(m, "give_way_dash", ref s.GiveWayDash, 0.05f, 5f, out bad)
                && Float(m, "give_way_gap", ref s.GiveWayGap, 0.05f, 5f, out bad)
                && Bool(m, "lane_arrows", ref s.LaneArrows, out bad)
                && Bool(m, "level_crossing_stop_line", ref s.LevelCrossingStopLine, out bad)
                && Tint(m, "bus_lane_colour", ref s.BusLaneColour, out bad)
                && Tint(m, "tram_lane_colour", ref s.TramLaneColour, out bad)
                && Tint(m, "bike_lane_colour", ref s.BikeLaneColour, out bad)
                && Bool(m, "lane_symbols", ref s.LaneSymbols, out bad)
                && Word(m, "bus_lane_text", ref s.BusLaneText, out bad)
                && Bool(m, "bay_lines", ref s.BayLines, out bad)
                && Word(m, "taxi_text", ref s.TaxiText, out bad)
                && Word(m, "police_text", ref s.PoliceText, out bad)
                && Word(m, "loading_text", ref s.LoadingText, out bad)
                && Colour(m, "box_colour", ref s.BoxColour, out bad)
                && Colour(m, "hatch_colour", ref s.HatchColour, out bad)
                && Words(m, "words", ref s.Words, out bad);
            return ok ? s : null;
        }

        static Currency ParseCurrency(object table, out string bad)
        {
            bad = null;
            if (!(table is Dictionary<string, object> c))
            {
                bad = "[currency] must be a table";
                return null;
            }

            foreach (string key in c.Keys)
            {
                if (!s_CurrencyKeys.Contains(key))
                {
                    bad = $"[currency] has an unknown key '{key}'";
                    return null;
                }
            }

            if (!Text(c, "code", out string code, 3, required: false, out bad)) return null;
            if (!Text(c, "symbol", out string symbol, Currency.MaxSymbolChars, required: true, out bad)) return null;
            if (!Text(c, "format", out string format, Currency.MaxFormatChars, required: false, out bad)) return null;
            double scale = 1;
            if (c.TryGetValue("price_scale", out object raw))
            {
                if (raw is long l) scale = l;
                else if (raw is double d) scale = d;
                else scale = double.NaN;
            }

            try
            {
                return Currency.Create(code, symbol, format, scale);
            }
            catch (ArgumentException e)
            {
                bad = "[currency] " + e.Message;
                return null;
            }
        }
    }

    /// <summary>
    /// The region kits of the loaded packages (issue #771): a later package's kit
    /// replaces an earlier one of the same id. <see cref="Use"/> makes a catalog the
    /// running game's and registers its marking styles (and takes the previous
    /// catalog's away), so a content reload never stacks styles. Its speed signs
    /// and rail boards show only where their kit is in force (<see cref="InForce"/>).
    /// </summary>
    public sealed class RegionKitCatalog
    {
        readonly Dictionary<string, RegionKit> m_ById = new Dictionary<string, RegionKit>(StringComparer.Ordinal);
        readonly List<RegionKit> m_Order = new List<RegionKit>();
        readonly List<RoadMarkingStyle> m_Markings = new List<RoadMarkingStyle>();

        /// <summary>The running game's kits; empty until its packages are loaded.</summary>
        public static RegionKitCatalog Current { get; private set; } = new RegionKitCatalog();

        public int Count => m_Order.Count;

        /// <summary>The kits in the order their packages load.</summary>
        public IReadOnlyList<RegionKit> All => m_Order;

        /// <summary>Adds a kit, replacing the one with its id.</summary>
        public void Add(RegionKit kit)
        {
            if (kit == null) return;
            if (m_ById.TryGetValue(kit.Id, out RegionKit old)) m_Order.Remove(old);
            m_ById[kit.Id] = kit;
            m_Order.Add(kit);
        }

        /// <summary>The kit with an id, or null.</summary>
        public RegionKit Get(string id) => id != null && m_ById.TryGetValue(id, out RegionKit kit) ? kit : null;

        /// <summary>The kit for a country (ISO 3166 code, any case): the last loaded that lists it; null when none does.</summary>
        public RegionKit ForCountry(string country)
        {
            if (string.IsNullOrEmpty(country)) return null;
            string upper = country.Trim().ToUpperInvariant();
            for (int i = m_Order.Count - 1; i >= 0; i--)
            {
                if (m_Order[i].Countries.Contains(upper)) return m_Order[i];
            }

            return null;
        }

        /// <summary>
        /// The culture to name people, firms and districts in for a country: its kit's culture,
        /// else the country's own code in lower case (a culture file may exist with no kit, as
        /// "pt" does), which the name catalog falls back from to the neutral culture.
        /// </summary>
        public string CultureFor(string country)
        {
            RegionKit kit = ForCountry(country);
            if (kit != null && kit.Culture.Length > 0) return kit.Culture;
            return (country ?? string.Empty).Trim().ToLowerInvariant();
        }

        // ------------------------------------------------------------ world regions (#962)

        /// <summary>
        /// The world region of a kit: its own <c>region</c>, else the one region every country it
        /// lists is in (<paramref name="places"/>, the running game's table when null); empty when
        /// it names none and its countries do not agree.
        /// </summary>
        public static string RegionOf(RegionKit kit, RegionPlaces places = null)
        {
            if (kit == null) return string.Empty;
            if (kit.Region.Length > 0) return kit.Region;
            places = places ?? RegionPlaces.Current;
            string found = null;
            foreach (string country in kit.Countries)
            {
                IReadOnlyList<string> regions = places.RegionsOfCountry(country);
                if (regions.Count == 0) return string.Empty;
                string first = found != null && regions.Contains(found) ? found : regions[0];
                if (found != null && first != found) return string.Empty;
                found = first;
            }

            return found ?? string.Empty;
        }

        /// <summary>A region's own kit: the one whose id is the region's, else the last loaded that names it with no country of its own; null when none does.</summary>
        public RegionKit ForRegion(string region)
        {
            if (!WorldRegions.IsId(region)) return null;
            RegionKit own = Get(region);
            if (own != null && RegionOf(own) == region) return own;
            for (int i = m_Order.Count - 1; i >= 0; i--)
            {
                if (m_Order[i].Region == region && m_Order[i].Countries.Count == 0) return m_Order[i];
            }

            return null;
        }

        /// <summary>
        /// The kit in force for a game: its country's (<see cref="ForCountry"/>), else the
        /// first active region's own (<see cref="ForRegion"/>), else null (the game's own).
        /// </summary>
        public RegionKit ForPlace(string country, IReadOnlyList<string> regions)
        {
            RegionKit kit = ForCountry(country);
            if (kit != null || regions == null) return kit;
            foreach (string region in regions)
            {
                kit = ForRegion(region);
                if (kit != null) return kit;
            }

            return null;
        }

        /// <summary>The picture (an asset's full id) that stands for a region on the new-game page: its own kit's, else any kit of it with one; empty for none.</summary>
        public string PictureFor(string region)
        {
            RegionKit own = ForRegion(region);
            if (own != null && own.Picture.Length > 0) return own.Picture;
            foreach (RegionKit kit in m_Order)
            {
                if (kit.Picture.Length > 0 && RegionOf(kit) == region) return kit.Picture;
            }

            return string.Empty;
        }

        /// <summary>The driving side of maps in a country, by its kit (<see cref="RegionKit.TrafficIn"/>); null when no kit says.</summary>
        public Setup.TrafficSide? TrafficFor(string country) => ForCountry(country)?.TrafficIn(country);

        /// <summary>The kit whose <c>[models]</c>, signs, markings, rail boards and currency the running game shows (<see cref="Choose"/>); null: the game's own.</summary>
        public static RegionKit InForce { get; private set; }

        /// <summary>Whether the running game is on a map of a real place (<see cref="Choose"/>), which signs its roads its own way whether a kit describes it or not.</summary>
        public static bool RealPlace { get; private set; }

        /// <summary>
        /// The units the running game's place signs in (#962): the kit in force's; on a real map no kit
        /// describes, km/h (every country that signs in mph has a kit); elsewhere <paramref name="player"/>'s.
        /// </summary>
        public static UnitSystem SignUnits(UnitSystem player) => InForce?.Units ?? (RealPlace ? UnitSystem.Metric : player);

        /// <summary>
        /// Picks the kit in force for a game's country and home regions (<see cref="ForPlace"/>), from the running
        /// game's kits. <paramref name="realPlace"/>: its map is of a real place (<see cref="RealPlace"/>).
        /// </summary>
        public static void Choose(string country, IReadOnlyList<string> regions, bool realPlace = false)
        {
            InForce = Current.ForPlace(country, regions);
            RealPlace = realPlace;
            InForceVersion++;
        }

        /// <summary>No kit in force (a game ends, a test starts).</summary>
        public static void ChooseNone()
        {
            InForce = null;
            RealPlace = false;
            InForceVersion++;
        }

        /// <summary>Changes whenever the kit in force may have changed, so a presenter that keeps a model knows to look again.</summary>
        public static int InForceVersion { get; private set; }

        /// <summary>
        /// The model the game places by itself in a slot of <c>[models]</c> (<see cref="RegionKit.ModelSlots"/>):
        /// the kit in force's, when it names one that is in <paramref name="catalog"/> (the running
        /// game's when null), else <paramref name="fallback"/>, the game's own.
        /// </summary>
        public static string Model(string slot, string fallback, Assets.AssetCatalog catalog = null)
        {
            RegionKit kit = InForce;
            if (kit == null || !kit.Models.TryGetValue(slot, out string model)) return fallback;
            catalog = catalog ?? Assets.AssetCatalog.Current;
            return catalog?.Find(model) != null ? model : fallback;
        }

        /// <summary>Every <c>regions/*.toml</c> of the packages in load order. A broken file is left out and reported; so is a kit that asks for a package, or names a sign convention (<paramref name="conventions"/>, the running game's when null), that is not loaded (it is still kept, and its problems listed).</summary>
        public static RegionKitCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors, SignConventions conventions = null)
        {
            conventions = conventions ?? SignConventions.Current;
            var catalog = new RegionKitCatalog();
            var packages = new List<ModPackage>(loadOrder);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (ModPackage package in packages) ids.Add(package.Id);
            foreach (ModPackage package in packages)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(RegionKit.Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    RegionKit kit = RegionKit.Parse($"{package.Id}: {path}", package.ReadText(path), errors);
                    if (kit == null) continue;
                    errors?.AddRange(kit.Problems(ids));
                    if (kit.Convention.Length > 0 && conventions.Get(kit.Convention) == null) errors?.Add($"{kit.Source}: the sign convention '{kit.Convention}' is not loaded; the default one is used");
                    catalog.Add(kit);
                }
            }

            return catalog;
        }

        /// <summary>
        /// Makes a catalog the running game's: the old one's marking styles are
        /// taken away and the new one's added, ahead of the game's own of the same id.
        /// </summary>
        public static void Use(RegionKitCatalog catalog)
        {
            Current.Unregister();
            Current = catalog ?? new RegionKitCatalog();
            Current.Register();
        }

        void Register()
        {
            foreach (RegionKit kit in m_Order)
            {
                if (kit.Markings != null)
                {
                    RoadMarkingStyles.Register(kit.Markings);
                    m_Markings.Add(kit.Markings);
                }
            }
        }

        void Unregister()
        {
            foreach (RoadMarkingStyle style in m_Markings) RoadMarkingStyles.Unregister(style);
            m_Markings.Clear();
        }
    }
}
