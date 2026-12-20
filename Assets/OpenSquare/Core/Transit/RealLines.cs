using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop of a real line, as its source gives it.</summary>
    public sealed class RealStop
    {
        /// <summary>The source's own id (GTFS <c>stop_id</c>, OSM node id).</summary>
        public string Id;

        public string Name;
        public double Latitude, Longitude;

        /// <summary>Where it is on the map, metres (X east, Y north), once projected.</summary>
        public Vector2 Position;

        /// <summary>Where passengers wait, when the source gives it apart from the stop (an OSM platform member beside its <c>stop_position</c>, #1288), and on the map once projected.</summary>
        public bool HasPlatform;
        public double PlatformLatitude, PlatformLongitude;
        public Vector2 Platform;

        public RealStop Clone() => (RealStop)MemberwiseClone();
    }

    /// <summary>
    /// A real public transport line read from GTFS (<see cref="GtfsFeed"/>) or
    /// from an OpenStreetMap route relation (<see cref="OsmTransitRoutes"/>):
    /// its stops in one direction (and its own for the way back, where the source
    /// has them, #1321), its mode, number, colour and how often it runs. Plain
    /// data; <see cref="RealLines.Plan"/> fits it to a map.
    /// </summary>
    public sealed class RealLine
    {
        /// <summary>"gtfs" or "osm".</summary>
        public string Source;

        /// <summary>The source's id (GTFS <c>route_id</c>, OSM relation id).</summary>
        public string Id;

        /// <summary>What passengers see ("28", "M2"), and its long name.</summary>
        public string Label;
        public string Name;

        public TransitMode Mode;
        public LineShape Shape = LineShape.TwoWay;

        /// <summary>0xRRGGBB, or -1 when the source gives none.</summary>
        public int Colour = -1;

        /// <summary>Minutes between departures at the morning peak and off-peak; 0 when unknown.</summary>
        public int PeakMinutes, OffPeakMinutes;

        /// <summary>Length of its path in one direction, metres, when the source draws it (GTFS shapes); 0 when not.</summary>
        public float PathMetres;

        public readonly List<RealStop> Stops = new List<RealStop>();

        /// <summary>Its stops on the way back, in the order it calls at them from the far end (#1321: OSM has a route relation for each way); empty when the source gives one way only.</summary>
        public readonly List<RealStop> Back = new List<RealStop>();

        public override string ToString() => $"{Mode} {Label}: {Stops.Count} stops";
    }

    /// <summary>A real line fitted to a map: the points where its stops go, and how many vehicles it starts with.</summary>
    public sealed class PlannedLine
    {
        public RealLine Line;

        /// <summary>Its stops on the map, snapped to a road or track, shared with the other lines that call there.</summary>
        public readonly List<Vector2> Stops = new List<Vector2>();

        /// <summary>Its own stops for the way back (#1321), from the far end; empty when it has none, or fewer than two on the map.</summary>
        public readonly List<Vector2> Back = new List<Vector2>();

        public int Vehicles;

        /// <summary>Stops left out: off the map, or with no road or track near.</summary>
        public int DroppedStops;
    }

    /// <summary>A real line that runs on the map but could not be opened there (#1327), and why: a marked text, translated where it is shown.</summary>
    public readonly struct LeftOutLine
    {
        public readonly RealLine Line;
        public readonly string Reason;

        public LeftOutLine(RealLine line, string reason)
        {
            Line = line;
            Reason = reason;
        }
    }

    /// <summary>What <see cref="RealLines.Plan"/> made of a set of lines.</summary>
    public sealed class RealLinePlan
    {
        public readonly List<PlannedLine> Lines = new List<PlannedLine>();

        /// <summary>Lines left out: a mode the game does not run, fewer than two stops on the map, or the same line again.</summary>
        public int Unsupported, OffMap, Duplicates;

        /// <summary>
        /// The lines left out although they have two stops or more on the map, and why (#1327): a mode the game does not
        /// run, or no track or street near their stops. Lines really outside the map and repeats are only counted.
        /// </summary>
        public readonly List<LeftOutLine> LeftOut = new List<LeftOutLine>();
    }

    /// <summary>
    /// Real lines and stops (issue #186): what GTFS and OpenStreetMap modes
    /// mean in the game, and fitting lines to a map (projected, clipped,
    /// stops snapped to the game's roads and tracks and shared between lines)
    /// for <c>ImportTransitLinesCommand</c> to place. Free of Unity.
    /// </summary>
    public static class RealLines
    {
        public const string GtfsAttribution = "Lines and stops: from the GTFS feeds in the map's gtfs folder, under their publishers' licences.";

        /// <summary>The map's folder of GTFS feeds (zip files) the player adds.</summary>
        public const string GtfsFolder = "gtfs";

        /// <summary>Stops of one line closer than this are one stop, metres.</summary>
        public const float MinStopSpacing = 40f;

        /// <summary>
        /// How close stops of different lines must be to be one: a bus stop
        /// serves both lines within a short walk; a station takes in all its
        /// platforms.
        /// </summary>
        public static float ShareRadius(TransitMode mode) => TrainRoutes.KindOf(mode) != null ? 250f : 30f;

        /// <summary>
        /// Whether the game runs lines of a mode: road modes from bus depots,
        /// trams from tram depots and rail modes from train depots. Ferries and
        /// cable cars have no depots yet.
        /// </summary>
        public static bool Supported(TransitMode mode)
        {
            TransitSystem s = TransitSystems.Of(mode);
            return s.Guideway == Guideway.Road || s.StreetTrack || s.Track != null;
        }

        /// <summary>What a line is called in a notice or the log: its label, else its name, else its id.</summary>
        public static string NameOf(RealLine line) =>
            !string.IsNullOrEmpty(line.Label) ? line.Label : !string.IsNullOrEmpty(line.Name) ? line.Name : line.Id ?? "?";

        /// <summary>Most lines a notice names for one reason; the rest are counted.</summary>
        public const int MostNamed = 12;

        /// <summary>The lines' names in a row for a notice ("T5, T6"), in order, each once, at most <see cref="MostNamed"/> of them and then "and 3 more".</summary>
        public static string NamesOf(IEnumerable<RealLine> lines)
        {
            var names = new List<string>();
            foreach (RealLine line in lines)
            {
                string name = NameOf(line);
                if (!names.Contains(name)) names.Add(name);
            }

            if (names.Count <= MostNamed) return string.Join(", ", names);
            // TRANSLATORS: A text in the real lines. {0} is a list of names, joined with commas; {1} is the most named
            return Translations.T("{0} and {1} more", string.Join(", ", names.GetRange(0, MostNamed)), names.Count - MostNamed);
        }

        /// <summary>
        /// The lines that could not run, for a notice (#1327): each reason once, in the order first met, after the names of
        /// its lines ("T5, T6: There is no tram track near its stops."). Empty when there are none.
        /// </summary>
        public static string Describe(IReadOnlyList<LeftOutLine> lines)
        {
            var reasons = new List<string>();
            foreach (LeftOutLine l in lines)
            {
                if (!reasons.Contains(l.Reason)) reasons.Add(l.Reason);
            }

            var parts = new List<string>();
            foreach (string reason in reasons)
            {
                var of = new List<RealLine>();
                foreach (LeftOutLine l in lines)
                {
                    if (l.Reason == reason) of.Add(l.Line);
                }

                // TRANSLATORS: A text in the real lines. {0} is the names of; {1} is the t
                parts.Add(Translations.T("{0}: {1}", NamesOf(of), Translations.T(reason)));
            }

            return string.Join(" ", parts);
        }

        /// <summary>Why a line with stops on the map keeps fewer than two of them there (#1327), by what its vehicles run on.</summary>
        static string NoWayReason(TransitMode mode, int placed)
        {
            if (placed >= 2) return Translations.Mark("Its stops on the map are too close together to be a line.");
            if (TransitSystems.Of(mode).StreetTrack) return Translations.Mark("There is no tram track near its stops on the map.");
            return TrainRoutes.KindOf(mode) != null
                ? Translations.Mark("There is no railway near its stops on the map.")
                : Translations.Mark("There is no street near its stops on the map.");
        }

        /// <summary>
        /// The other mode a tram or light rail line may be laid as (#1327): real networks mix them, and a map may draw a light
        /// rail line's track as tram track (or a tram's as light rail), where only the other mode's stops can stand. Null for other modes.
        /// </summary>
        public static TransitMode? OtherTramMode(TransitMode mode) =>
            mode == TransitMode.Tram ? TransitMode.LightRail : mode == TransitMode.LightRail ? TransitMode.Tram : (TransitMode?)null;

        /// <summary>The mode of a GTFS <c>route_type</c>, basic or extended, from the systems' <c>gtfs_route_types</c> (#434); null for those no system takes (funiculars, monorails...).</summary>
        public static TransitMode? ModeOfGtfs(int routeType) => TransitSystems.Current.OfGtfs(routeType)?.Mode;

        /// <summary>
        /// The mode of an OSM route relation from its <c>route</c> and
        /// <c>service</c> tags; null for routes that are not public transport
        /// lines the game knows (hiking, roads, funiculars, monorails...).
        /// </summary>
        public static TransitMode? ModeOfOsm(string route, string service = null, string highspeed = null) =>
            ModeOfOsm(route, key => key == "service" ? service : key == "highspeed" ? highspeed : null);

        /// <summary>The mode of an OSM route relation from its <c>route</c> tag and its other tags, from the systems' <c>osm_routes</c> (#434).</summary>
        public static TransitMode? ModeOfOsm(string route, Func<string, string> tag) => TransitSystems.Current.OfOsm(route, tag)?.Mode;

        /// <summary>A colour as GTFS ("FF8800") or OSM ("#ff8800", "#f80") write it; -1 when it is none of those (OSM colour names included).</summary>
        public static int ParseColour(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return -1;
            string s = text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length == 3) s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            return s.Length == 6 && int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int c) ? c : -1;
        }

        /// <summary>
        /// Minutes in an OSM <c>interval</c> ("10", "00:10", "1:30", "00:10:00");
        /// 0 when unreadable.
        /// </summary>
        public static int ParseInterval(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            string[] parts = text.Trim().Split(';')[0].Trim().Split(':');
            var n = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return 0;
            }

            int minutes = parts.Length switch
            {
                1 => n[0],
                2 => n[0] * 60 + n[1],
                3 => n[0] * 60 + n[1] + (n[2] >= 30 ? 1 : 0),
                _ => 0,
            };
            return minutes is > 0 and <= 240 ? minutes : 0;
        }

        /// <summary>Minutes between departures when the source does not say: the system's <c>import_headway_minutes</c>.</summary>
        public static int DefaultHeadwayMinutes(TransitMode mode) => TransitSystems.Of(mode).ImportHeadwayMinutes;

        /// <summary>Average speed over a whole run with its stops, metres per second, to size a fleet.</summary>
        public static float AverageSpeed(TransitMode mode) => TransitSystems.Of(mode).ImportSpeedMs;

        /// <summary>Most vehicles an imported line starts with; the player adds more.</summary>
        public const int MaxVehicles = 20;

        /// <summary>
        /// Vehicles a line needs for its peak headway (its own, or the mode's
        /// usual one) over the stops it keeps on the map: the round at the
        /// mode's average speed, streets winding a third longer than the
        /// straight line between stops, with the mode's rest at each end.
        /// </summary>
        public static int Vehicles(RealLine line, IReadOnlyList<Vector2> stops)
        {
            float metres = 0f;
            for (int i = 1; i < stops.Count; i++) metres += Vector2.Distance(stops[i - 1], stops[i]) * 1.3f;
            if (line.Shape == LineShape.Loop && stops.Count > 2) metres += Vector2.Distance(stops[stops.Count - 1], stops[0]) * 1.3f;
            else metres *= 2f;
            int headway = (line.PeakMinutes > 0 ? line.PeakMinutes : DefaultHeadwayMinutes(line.Mode)) * 60;
            var plan = new ServicePlan(line.Mode, metres / AverageSpeed(line.Mode), line.Shape == LineShape.Loop ? 1 : 2);
            return Math.Max(1, Math.Min(MaxVehicles, plan.VehiclesFor(headway)));
        }

        /// <summary>
        /// The real lines of a map's folder, projected onto it: those of the
        /// GTFS feeds in its <see cref="GtfsFolder"/> first, then the
        /// OpenStreetMap routes (<see cref="OsmTransitRoutes.FileName"/>) of
        /// lines the feeds do not have (<see cref="Distinct"/>). Empty when it
        /// has neither.
        /// </summary>
        public static List<RealLine> LoadFolder(string folder, double centreLatitude, double centreLongitude)
        {
            var lines = new List<RealLine>();
            if (string.IsNullOrEmpty(folder)) return lines;
            lines.AddRange(GtfsFeed.LoadFolder(System.IO.Path.Combine(folder, GtfsFolder)));
            string osm = System.IO.Path.Combine(folder, OsmTransitRoutes.FileName);
            if (System.IO.File.Exists(osm)) lines.AddRange(OsmTransitRoutes.Load(osm));
            lines = Distinct(lines);
            Project(lines, centreLatitude, centreLongitude);
            return lines;
        }

        /// <summary>
        /// The lines with the first of each mode and label (lines without a label all kept), in order. Where a later one of
        /// the same source runs the other way, its stops become the first's way back (#1321).
        /// </summary>
        public static List<RealLine> Distinct(IEnumerable<RealLine> lines)
        {
            var seen = new Dictionary<string, RealLine>(StringComparer.Ordinal);
            var list = new List<RealLine>();
            foreach (RealLine line in lines)
            {
                string key = line.Mode + "|" + line.Label;
                if (!string.IsNullOrEmpty(line.Label) && seen.TryGetValue(key, out RealLine first))
                {
                    if (first.Back.Count == 0 && IsWayBack(first, line)) first.Back.AddRange(line.Stops);
                    continue;
                }

                if (!string.IsNullOrEmpty(line.Label)) seen.Add(key, line);
                list.Add(line);
            }

            return list;
        }

        /// <summary>Whether a line is another's other direction (#1321): of the same source, neither a round, and each starts nearer the other's end than its start.</summary>
        static bool IsWayBack(RealLine line, RealLine other)
        {
            if (line.Source != other.Source || line.Shape == LineShape.Loop || other.Shape == LineShape.Loop || line.Stops.Count < 2 || other.Stops.Count < 2) return false;
            RealStop from = line.Stops[0], to = line.Stops[line.Stops.Count - 1], back = other.Stops[0], home = other.Stops[other.Stops.Count - 1];
            return Apart(back, to) < Apart(back, from) && Apart(home, from) < Apart(home, to);
        }

        /// <summary>How far apart two stops are by latitude and longitude, squared, in degrees of latitude: to compare distances only.</summary>
        static double Apart(RealStop a, RealStop b)
        {
            double north = a.Latitude - b.Latitude, east = (a.Longitude - b.Longitude) * Math.Cos(a.Latitude * Math.PI / 180.0);
            return north * north + east * east;
        }

        /// <summary>Gives each stop its place on a map centred on a latitude and longitude, projected as the map's streets are.</summary>
        public static void Project(IEnumerable<RealLine> lines, double centreLatitude, double centreLongitude)
        {
            foreach (RealLine line in lines)
            {
                foreach (RealStop s in line.Stops) Project(s, centreLatitude, centreLongitude);
                foreach (RealStop s in line.Back) Project(s, centreLatitude, centreLongitude);
            }
        }

        static void Project(RealStop s, double centreLatitude, double centreLongitude)
        {
            s.Position = OsmStreetNetwork.Project(centreLatitude, centreLongitude, s.Longitude, s.Latitude);
            if (s.HasPlatform) s.Platform = OsmStreetNetwork.Project(centreLatitude, centreLongitude, s.PlatformLongitude, s.PlatformLatitude);
        }

        /// <summary>
        /// Fits projected lines to a map (min..max, metres): each keeps its
        /// longest run of stops on the map; each stop goes where
        /// <paramref name="snap"/> puts it on a road (road modes, trams) or
        /// track (rail modes), or is left out when it returns null; stops of
        /// one line closer than <see cref="MinStopSpacing"/> become one; stops
        /// of different lines of the same guideway within
        /// <see cref="ShareRadius"/> become one; lines of modes the game does
        /// not run, lines with fewer than two stops left, and a line already
        /// planned (same mode and label, or the same stops) are left out.
        /// Deterministic: lines in the order given.
        /// A bus line never shares a tram's stop: that may stand on an island in
        /// the street, where buses do not call (#1271). A stop the source gives to
        /// both a bus line and a tram line (the same stop id: OSM <c>bus=yes</c>
        /// with <c>tram=yes</c>, a GTFS stop on both) is snapped as the bus's, to
        /// the pavement, and both lines share it there.
        /// A line with stops of its own for the way back (#1321) keeps the two ways apart: neither takes
        /// a stop that is nearer one of the other way's (<see cref="IsOtherWays"/>).
        /// </summary>
        public static RealLinePlan Plan(IReadOnlyList<RealLine> lines, Vector2 min, Vector2 max, Func<Vector2, TransitMode, Vector2?> snap) =>
            PlanPlaces(lines, min, max, snap == null ? (Func<RealStopPlace, TransitMode, Vector2?>)null : (place, mode) => snap(place.Position, mode));

        /// <summary>As <see cref="Plan"/>, with <paramref name="snap"/> told all the source says of where each stop is: its platform and the way the line runs past it (#1288).</summary>
        public static RealLinePlan PlanPlaces(IReadOnlyList<RealLine> lines, Vector2 min, Vector2 max, Func<RealStopPlace, TransitMode, Vector2?> snap)
        {
            var plan = new RealLinePlan();
            var shared = new List<SharedStop>();
            var seen = new HashSet<string>();

            // Stops buses call at, by source and id, and the mode a shared stop is snapped as (#1271).
            var busStops = new HashSet<string>();
            TransitMode busMode = TransitMode.Bus;
            bool anyBus = false;
            foreach (RealLine line in lines)
            {
                if (line == null || !Supported(line.Mode) || TrainRoutes.KindOf(line.Mode) != null || TransitSystems.Of(line.Mode).StreetTrack) continue;
                if (!anyBus) busMode = line.Mode;
                anyBus = true;
                foreach (RealStop stop in line.Stops)
                {
                    if (!string.IsNullOrEmpty(stop.Id)) busStops.Add(line.Source + "|" + stop.Id);
                }

                foreach (RealStop stop in line.Back)
                {
                    if (!string.IsNullOrEmpty(stop.Id)) busStops.Add(line.Source + "|" + stop.Id);
                }
            }

            foreach (RealLine line in lines)
            {
                if (!Supported(line.Mode))
                {
                    plan.Unsupported++;
                    if (LongestRunInside(line.Stops, min, max).Count >= 2) plan.LeftOut.Add(new LeftOutLine(line, Translations.Mark("The game does not run lines of its kind.")));
                    continue;
                }

                FitMode(line, min, max, snap);
                string key = line.Mode + "|" + (line.Label ?? string.Empty);
                if (!string.IsNullOrEmpty(line.Label) && seen.Contains(key))
                {
                    plan.Duplicates++;
                    continue;
                }

                var planned = new PlannedLine { Line = line };
                List<RealStop> run = LongestRunInside(line.Stops, min, max);
                planned.DroppedStops = line.Stops.Count - run.Count;
                bool rail = TrainRoutes.KindOf(line.Mode) != null;
                bool tram = TransitSystems.Of(line.Mode).StreetTrack;
                float radius = ShareRadius(line.Mode);
                int placed = 0;

                Vector2? Snapped(RealStop stop, List<RealStop> way, out bool withBuses)
                {
                    RealStopPlace place = PlaceOf(line, stop, way);
                    withBuses = tram && !string.IsNullOrEmpty(stop.Id) && busStops.Contains(line.Source + "|" + stop.Id);
                    Vector2? snapped = snap != null ? snap(place, withBuses ? busMode : line.Mode) : stop.Position;
                    if (snapped == null && withBuses)
                    {
                        withBuses = false; // no road for the bus there: the tram's own place
                        snapped = snap(place, line.Mode);
                    }

                    return snapped;
                }

                // Where its stops on the way back go, before any is shared (#1321): the way out leaves those to them.
                var back = new List<(Vector2 at, bool withBuses)>();
                if (!rail && line.Shape == LineShape.TwoWay)
                {
                    foreach (RealStop stop in LongestRunInside(line.Back, min, max))
                    {
                        if (Snapped(stop, line.Back, out bool withBuses) is Vector2 at) back.Add((at, withBuses));
                    }
                }

                if (back.Count < 2) back.Clear();
                List<Vector2> backPoints = back.ConvertAll(b => b.at);
                var outPoints = new List<Vector2>();
                foreach (RealStop stop in run)
                {
                    Vector2? snapped = Snapped(stop, line.Stops, out bool withBuses);
                    if (snapped == null)
                    {
                        planned.DroppedStops++;
                        continue;
                    }

                    placed++;
                    outPoints.Add(snapped.Value);
                    Vector2 at = Share(shared, snapped.Value, rail, tram, !rail && (!tram || withBuses), radius, backPoints);
                    if (planned.Stops.Count > 0 && Vector2.Distance(planned.Stops[planned.Stops.Count - 1], at) < MinStopSpacing)
                    {
                        planned.DroppedStops++;
                        continue;
                    }

                    planned.Stops.Add(at);
                }

                // A loop's last stop is its first again: the game goes round from the last to the first by itself.
                if (planned.Stops.Count > 2 && Vector2.Distance(planned.Stops[0], planned.Stops[planned.Stops.Count - 1]) < MinStopSpacing)
                {
                    planned.Stops.RemoveAt(planned.Stops.Count - 1);
                    line.Shape = LineShape.Loop;
                }

                if (planned.Stops.Count < 2)
                {
                    // Only a line with fewer than two stops on the map is outside it; another is named, with why (#1327).
                    if (run.Count < 2) plan.OffMap++;
                    else plan.LeftOut.Add(new LeftOutLine(line, NoWayReason(line.Mode, placed)));
                    continue;
                }

                string stopsKey = line.Mode + "@" + StopsKey(planned.Stops);
                if (!seen.Add(stopsKey))
                {
                    plan.Duplicates++;
                    continue;
                }

                if (line.Shape == LineShape.TwoWay)
                {
                    foreach ((Vector2 p, bool withBuses) in back)
                    {
                        Vector2 at = Share(shared, p, rail, tram, !tram || withBuses, radius, outPoints);
                        if (planned.Back.Count == 0 || Vector2.Distance(planned.Back[planned.Back.Count - 1], at) >= MinStopSpacing) planned.Back.Add(at);
                    }

                    if (planned.Back.Count < 2) planned.Back.Clear();
                }

                if (!string.IsNullOrEmpty(line.Label)) seen.Add(key);
                planned.Vehicles = Vehicles(line, planned.Stops);
                plan.Lines.Add(planned);
            }

            return plan;
        }

        /// <summary>
        /// Whether a stop standing at <paramref name="at"/> belongs to a line's other way rather than to its stop at
        /// <paramref name="p"/> (#1321): it is nearer one of the <paramref name="otherWay"/>'s, across the street.
        /// </summary>
        public static bool IsOtherWays(Vector2 p, Vector2 at, IReadOnlyList<Vector2> otherWay)
        {
            float own = Vector2.Distance(p, at);
            for (int i = 0; i < otherWay.Count; i++)
            {
                if (Vector2.Distance(otherWay[i], at) < own) return true;
            }

            return false;
        }

        /// <summary>
        /// The stops of a line's way back that go with a part of its way out (#1321: a line something cuts runs a part only):
        /// those whose nearest stop on the way out is one of the <paramref name="count"/> from <paramref name="first"/>.
        /// </summary>
        public static List<Vector2> BackOfPart(IReadOnlyList<Vector2> back, IReadOnlyList<Vector2> stops, int first, int count)
        {
            var kept = new List<Vector2>();
            foreach (Vector2 p in back)
            {
                int nearest = 0;
                for (int i = 1; i < stops.Count; i++)
                {
                    if (Vector2.Distance(stops[i], p) < Vector2.Distance(stops[nearest], p)) nearest = i;
                }

                if (nearest >= first && nearest < first + count) kept.Add(p);
            }

            return kept;
        }

        static RealStopPlace PlaceOf(RealLine line, RealStop stop, List<RealStop> way) => new RealStopPlace
        {
            Position = stop.Position, HasPlatform = stop.HasPlatform, Platform = stop.Platform,
            Travel = RealStopSides.TravelAt(way, way.IndexOf(stop), line.Shape == LineShape.Loop),
        };

        /// <summary>Lays a tram line as light rail, or a light rail line as a tram (#1327), when more of its stops on the map stand beside the other's track.</summary>
        static void FitMode(RealLine line, Vector2 min, Vector2 max, Func<RealStopPlace, TransitMode, Vector2?> snap)
        {
            if (snap == null || !(OtherTramMode(line.Mode) is TransitMode other) || !Supported(other)) return;
            int own = 0, others = 0;
            foreach (RealStop stop in LongestRunInside(line.Stops, min, max))
            {
                RealStopPlace place = PlaceOf(line, stop, line.Stops);
                if (snap(place, line.Mode) != null) own++;
                if (snap(place, other) != null) others++;
            }

            if (others >= 2 && others > own) line.Mode = other;
        }

        /// <summary>A stop planned so far: where, for trains or not, and whether trams and buses call there.</summary>
        sealed class SharedStop
        {
            public Vector2 At;
            public bool Rail, Tram, Bus;
        }

        /// <summary>
        /// The stop already planned for another line within the radius that this
        /// line's vehicles can call at, else this one (now planned). Stations are
        /// for trains. A tram calls at trams' stops; a bus at buses' stops (on the
        /// pavement), never at a tram's own, which may stand on an island in the
        /// street (#1271); a stop both call at in the source goes to buses' stops,
        /// and trams call there too. Not one of the line's own <paramref name="otherWay"/> (#1321).
        /// </summary>
        static Vector2 Share(List<SharedStop> shared, Vector2 p, bool rail, bool tram, bool bus, float radius, IReadOnlyList<Vector2> otherWay)
        {
            int best = -1;
            float bestDistance = radius;
            for (int i = 0; i < shared.Count; i++)
            {
                SharedStop s = shared[i];
                if (s.Rail != rail || (bus && !s.Bus) || (tram && !bus && !s.Tram)) continue;
                float d = Vector2.Distance(s.At, p);
                if (d <= bestDistance && !IsOtherWays(p, s.At, otherWay))
                {
                    best = i;
                    bestDistance = d;
                }
            }

            if (best >= 0)
            {
                shared[best].Tram |= tram;
                return shared[best].At;
            }

            shared.Add(new SharedStop { At = p, Rail = rail, Tram = tram, Bus = bus });
            return p;
        }

        static string StopsKey(List<Vector2> stops)
        {
            var parts = new List<string>(stops.Count);
            foreach (Vector2 s in stops) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0}", s.X, s.Y));
            var forward = string.Join(";", parts);
            parts.Reverse();
            var backward = string.Join(";", parts);
            return string.CompareOrdinal(forward, backward) <= 0 ? forward : backward;
        }

        /// <summary>The longest unbroken run of stops inside the rectangle (a line that leaves the map and comes back keeps its longer part).</summary>
        static List<RealStop> LongestRunInside(List<RealStop> stops, Vector2 min, Vector2 max)
        {
            int bestStart = 0, bestLength = 0, start = 0;
            for (int i = 0; i <= stops.Count; i++)
            {
                bool inside = i < stops.Count && Inside(stops[i].Position, min, max);
                if (inside) continue;
                if (i - start > bestLength)
                {
                    bestStart = start;
                    bestLength = i - start;
                }

                start = i + 1;
            }

            return stops.GetRange(bestStart, bestLength);
        }

        static bool Inside(Vector2 p, Vector2 min, Vector2 max) => p.X > min.X && p.Y > min.Y && p.X < max.X && p.Y < max.Y;
    }
}
