using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Railways from OpenStreetMap (issue #206), read and laid with the streets
    /// so bridges, tunnels and level crossings between them work out as they
    /// do between streets: each railway way becomes a piece whose profile
    /// carries its formation from <see cref="OsmRail"/> (kind, gauge, power,
    /// speed). OSM draws each track as its own way, so ways of the same line
    /// running side by side are laid as one line of several tracks.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The railways of a map, downloaded beside its streets and merged into <see cref="FileName"/>.</summary>
        public static string RailOverpassQuery(double west, double south, double east, double north)
        {
            return Terrain.Import.OverpassBudget.Header(Terrain.Import.OverpassBudget.SquareSeconds, Terrain.Import.OverpassBudget.SquareBytes) +
                   "(" + RailStatements(Box(west, south, east, north)) + ");out geom;";
        }

        /// <summary>
        /// The railway ways, and the railway nodes the import reads (issue #1116, #1147): OSM's switches
        /// (<c>railway=switch</c>) and stations and halts, where running lines are slowed.
        /// </summary>
        static string RailStatements(string box) => "way[\"railway\"~\"^(rail|light_rail|subway|narrow_gauge)$\"]" + box + ";" +
                                                    "node[\"railway\"~\"^(switch|station|halt)$\"]" + box + ";";

        /// <summary>Cache file of the railways of the square whose south-west corner is given (same grid as streets).</summary>
        public static string RailTileFileName(double west, double south) =>
            string.Format(CultureInfo.InvariantCulture, "railways_{0:0.000}_{1:0.000}_{2:0.###}.osm", west, south, TileDegrees);

        /// <summary>Railway ways read as railways, and parallel tracks folded into another way's line.</summary>
        public int RailWays;
        public int MergedTracks;

        /// <summary>Rules railways are composed by: null for the rules in force.</summary>
        RailRules m_RailRules;

        RailRules RailRulesInUse => m_RailRules ?? RailRules.Current;

        /// <summary>
        /// The profile of a railway way, or null when it is not one this game
        /// lays (see <see cref="OsmRail.Section"/>), when railways are not
        /// wanted, or for a tram crossover (the street's track has its own).
        /// A yard's tracks are folded side by side as any line's are, into
        /// formations of up to four tracks; a crossover is laid by
        /// <see cref="MergeParallelTracks"/> (issue #1116).
        /// </summary>
        public static OsmStreetProfile RailProfile(IReadOnlyDictionary<string, string> tags, OsmStreetOptions options = null)
        {
            if (options != null && !options.Railways) return null;
            if (options?.Highways != null && !options.Highways.Rails) return null; // -osrealmaphighways without rail (#1239)
            bool tram = tags.TryGetValue("railway", out string railway) && railway == "tram";
            tags.TryGetValue("service", out string service);
            if (service == "crossover" && tram) return null;
            if (tags.TryGetValue("area", out string area) && area == "yes") return null;
            bool guided = tram && CentralRail.IsGuidedWay(tags); // #1261, read before the tram's tags become light rail's
            if (tram) tags = TramAsLightRail(tags);
            RailRules rules = options?.RailRules ?? RailRules.Current;
            RailCrossSection rail = OsmRail.Section(tags, rules);
            if (rail == null) return null;
            if (guided) rail = WithCentralRail(rail, rules); // #1283: off the street too

            // A station, yard or siding track runs at its own speed, or OSM's for it where it has one (issue #1116).
            bool serviceTrack = RailRules.IsServiceTrack(service);
            rail.SpeedLimit = rules.TrackSpeed(rail.SpeedLimit, serviceTrack, SignedKmh(tags));
            tags.TryGetValue("bridge", out string bridge);
            tags.TryGetValue("tunnel", out string tunnel);
            tags.TryGetValue("name", out string name);
            var profile = new OsmStreetProfile
            {
                Highway = tram ? TramHighway : "railway",
                Class = RoadClass.Rural,
                SpeedLimit = rail.SpeedLimit,
                Name = name,
                Bridge = IsOn(bridge),
                Viaduct = bridge == "viaduct",
                Tunnel = IsOn(tunnel),
                Rail = rail,
                ServiceTrack = serviceTrack,
                Crossover = service == "crossover",
                TramCentralRail = guided, // #1261: a guided tram way
                TramGaugeMm = tram ? OsmRail.TaggedTramGauge(tags, rules) : TrackGauges.Unset, // #1275: whether the way itself names its gauge
                TrackDirection = tram ? TramDirection(tags) : (sbyte)0, // #1327
                TrackSurface = tram ? TramSurface(tags) : null,
            };
            if (tags.TryGetValue("layer", out string layerText) &&
                int.TryParse(layerText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int layer))
            {
                profile.Layer = Math.Max(-5, Math.Min(5, layer));
            }

            if (SignedKmh(tags) > 0f) s_Signed.Add(profile, Signed); // its speed is OSM's: no station slows it
            return profile;
        }

        /// <summary>
        /// The speed OSM signs a track at, km/h, 0 for none (issue #1116): its <c>maxspeed</c>, else the
        /// faster of <c>maxspeed:forward</c> and <c>maxspeed:backward</c> (a track is laid both ways).
        /// </summary>
        static float SignedKmh(IReadOnlyDictionary<string, string> tags)
        {
            if (tags.TryGetValue("maxspeed", out string text) && OsmRail.TryMaxSpeed(text, out float speed)) return speed * 3.6f;
            float fastest = 0f;
            foreach (string key in new[] { "maxspeed:forward", "maxspeed:backward" })
            {
                if (tags.TryGetValue(key, out string directed) && OsmRail.TryMaxSpeed(directed, out float s)) fastest = Math.Max(fastest, s * 3.6f);
            }

            return fastest;
        }

        /// <summary>The <see cref="OsmStreetProfile.Highway"/> of a tram way laid as track of its own (issue #1120).</summary>
        public const string TramHighway = "tram";

        /// <summary>A tram way's tags read as light rail, overhead-electrified unless it says otherwise: trams are light rail on a street or beside it.</summary>
        static IReadOnlyDictionary<string, string> TramAsLightRail(IReadOnlyDictionary<string, string> tags)
        {
            var copy = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> pair in tags) copy[pair.Key] = pair.Value;
            copy["railway"] = "light_rail";
            if (!copy.ContainsKey("electrified")) copy["electrified"] = "contact_line";
            return copy;
        }

        /// <summary>A guided tram way's track of its own (#1283): light rail as its tags say, with a central guide rail instead of rails.</summary>
        static RailCrossSection WithCentralRail(RailCrossSection rail, RailRules rules)
        {
            Electrification e = rail.Electrification == Electrification.ThirdRail ? Electrification.Overhead : rail.Electrification;
            RailCrossSection guided = RailPresets.Compose(RailKind.LightRail, rail.TrackCount, e, rules, CentralRail.GaugeMm, 0,
                e == rail.Electrification ? rail.Power : default);
            guided.SpeedLimit = rail.SpeedLimit;
            return guided;
        }

        /// <summary>The way trams run along a tram way that is one track (#1327): its <c>oneway</c>, else its <c>railway:preferred_direction</c>.</summary>
        static sbyte TramDirection(IReadOnlyDictionary<string, string> tags)
        {
            if (!tags.TryGetValue("oneway", out string way)) tags.TryGetValue("railway:preferred_direction", out way);
            return way switch
            {
                "yes" or "true" or "1" or "forward" => 1,
                "-1" or "reverse" or "backward" => -1,
                _ => 0,
            };
        }

        /// <summary>The surface a tram way's <c>surface</c> tag names (#1327), also the older <c>concrete:lanes</c>; null for none or one the game has not.</summary>
        static Surface? TramSurface(IReadOnlyDictionary<string, string> tags)
        {
            if (!tags.TryGetValue("surface", out string text) || string.IsNullOrEmpty(text)) return null;
            switch (text)
            {
                case "grass":
                    return Surface.Grass;
                case "gravel":
                case "ballast":
                case "fine_gravel":
                case "railway_ballast":
                    return Surface.Ballast;
            }

            Surface a = OsmStreetTags.SurfaceOf(text, Surface.Asphalt), b = OsmStreetTags.SurfaceOf(text, Surface.Setts);
            return a == b ? a : (Surface?)null; // a word it does not know gives the fallback
        }

        static bool IsOn(string value) => value != null && value != "no" && value != "false";

        /// <summary>A railway profile with another number of tracks, keeping its kind, gauge, power and speed.</summary>
        static OsmStreetProfile WithTracks(OsmStreetProfile profile, int tracks, RailRules rules)
        {
            RailCrossSection r = profile.Rail;
            RailCrossSection rail = RailPresets.Compose(r.Kind, Math.Max(1, Math.Min(4, tracks)), r.Electrification, rules, r.GaugeMm, r.SecondGaugeMm, r.Power);
            rail.SpeedLimit = r.SpeedLimit;
            var folded = new OsmStreetProfile
            {
                Highway = profile.Highway,
                Class = profile.Class,
                SpeedLimit = profile.SpeedLimit,
                Name = profile.Name,
                Bridge = profile.Bridge,
                Viaduct = profile.Viaduct,
                Tunnel = profile.Tunnel,
                Layer = profile.Layer,
                LeftHandTraffic = profile.LeftHandTraffic,
                Rail = rail,
                ServiceTrack = profile.ServiceTrack,
                Crossover = profile.Crossover,
                TramCentralRail = profile.TramCentralRail, // #1283
                TrackDirection = rail.TrackCount == 1 ? profile.TrackDirection : (sbyte)0, // #1327
                TrackSurface = profile.TrackSurface,
            };
            if (IsSigned(profile)) s_Signed.Add(folded, Signed);
            return folded;
        }

        /// <summary>Whether this railway profile's speed is the one OSM signs it at (<c>maxspeed</c>), issue #1116.</summary>
        static bool IsSigned(OsmStreetProfile profile) => profile != null && s_Signed.TryGetValue(profile, out _);

        /// <summary>The railway profiles OSM signs a speed for; not sent with a piece, only read while the import lays its lines.</summary>
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<OsmStreetProfile, object> s_Signed =
            new System.Runtime.CompilerServices.ConditionalWeakTable<OsmStreetProfile, object>();

        static readonly object Signed = new object();

        /// <summary>Whether two railways may be laid as tracks of one formation.</summary>
        static bool SameLine(OsmStreetProfile a, OsmStreetProfile b)
        {
            RailCrossSection x = a.Rail, y = b.Rail;
            return a.Highway == b.Highway && x.Kind == y.Kind && x.Electrification == y.Electrification && x.Power == y.Power &&
                   x.GaugeMm == y.GaugeMm && x.SecondGaugeMm == y.SecondGaugeMm && a.Level == b.Level;
        }

        static float TrackSpacing(RailCrossSection rail)
        {
            foreach (RailStrip strip in rail.Strips)
            {
                if (strip.IsTrack) return strip.Width;
            }

            return 4.5f;
        }

        /// <summary>Most a track may stray from its neighbour's line, in track spacings, to be laid as part of it.</summary>
        const float AlongsideSpacings = 1.6f;

        /// <summary>Share of a way that must run beside another for it to be one of its tracks.</summary>
        const float AlongsideShare = 0.8f;

        /// <summary>How far apart the points tested along a track are, metres.</summary>
        const float SampleStep = 10f;

        sealed class Track
        {
            public Way Way;
            public Vector2[] Line;
            public float Length;
            public Vector2 Min, Max;
            public bool Done;
        }

        /// <summary>
        /// Folds railway ways that run beside a longer one of the same line
        /// (kind, gauge, power, level) into it. Taking the longest first, each
        /// way that lies along it for most of its length is absorbed: when the
        /// longer one in turn lies along the absorbed ones for most of its own,
        /// they are its other tracks (its track count grows to at most four,
        /// and its line moves to the middle of them); otherwise the shorter way
        /// is a loop, siding or crossover beside it and is left out. Nodes other
        /// ways use on an absorbed way (a branch, a level crossing) are moved
        /// onto the line it joins, so they stay joined. Running lines go
        /// first, so a siding or yard track beside a main line becomes one of
        /// its tracks rather than the main line one of the yard's (issue #1105).
        /// Then crossovers are laid (<see cref="LayCrossovers"/>) and the
        /// switches found (<see cref="FindSwitches"/>), issue #1116.
        /// </summary>
        void MergeParallelTracks(List<Way> ways, Dictionary<long, Vector2> positions, Dictionary<long, OsmStreetControl> controls = null)
        {
            Dictionary<Way, (Vector2 a, Vector2 b)> ends = CrossoverEnds(ways, positions); // before folding moves them onto the line
            FoldTracks(ways, positions);
            LayCrossovers(ways, positions, controls, ends);
            SlowThroughStations(ways, positions);
            FindSwitches(ways);
        }

        void FoldTracks(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            FoldStreetTrams(ways, positions);
            var tracks = new List<Track>();
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail == null || way.Profile.Crossover) continue;
                var line = new List<Vector2>();
                foreach (long n in way.Nodes)
                {
                    if (positions.TryGetValue(n, out Vector2 p)) line.Add(p);
                }

                if (line.Count < 2) continue;
                RailWays++;
                Vector2[] points = line.ToArray();
                var track = new Track { Way = way, Line = points, Length = Length(points), Min = points[0], Max = points[0] };
                foreach (Vector2 p in points)
                {
                    track.Min = Vector2.Min(track.Min, p);
                    track.Max = Vector2.Max(track.Max, p);
                }

                tracks.Add(track);
            }

            if (tracks.Count < 2) return;

            // Running lines before station, yard and siding track (issue #1105), then longest first; equal lengths
            // by id, so the result does not depend on the order of ways.
            tracks.Sort((x, y) =>
            {
                int c = x.Way.Profile.ServiceTrack.CompareTo(y.Way.Profile.ServiceTrack);
                if (c != 0) return c;
                c = y.Length.CompareTo(x.Length);
                return c != 0 ? c : x.Way.Id.CompareTo(y.Way.Id);
            });

            // The ways each railway node is on, to tell which nodes of an absorbed way others need.
            var users = new Dictionary<long, List<Way>>();
            foreach (Track track in tracks)
            {
                foreach (long n in track.Way.Nodes) users[n] = null;
            }

            foreach (Way way in ways)
            {
                foreach (long n in way.Nodes)
                {
                    if (!users.TryGetValue(n, out List<Way> list)) continue;
                    if (list == null) users[n] = list = new List<Way>();
                    if (!list.Contains(way)) list.Add(way);
                }
            }

            // The tracks' boxes in a grid (issue #1100), so each line looks only at the tracks near it, in the
            // same order (longest first) as a look at every track, which grew as the square of the railways.
            var grid = new RoadSpatialGrid(SearchCell);
            for (int i = 0; i < tracks.Count; i++) grid.Add(i, tracks[i].Min.X, tracks[i].Min.Y, tracks[i].Max.X, tracks[i].Max.Y);
            var nearby = new List<int>();

            var dropped = new HashSet<Way>();
            var remap = new Dictionary<long, long>();
            foreach (Track main in tracks)
            {
                if (main.Done) continue;
                main.Done = true;
                float reach = AlongsideSpacings * TrackSpacing(main.Way.Profile.Rail);
                var partners = new List<Track>();
                float pad = reach + 1f; // wider than the test below, which still decides
                grid.Query(main.Min.X - pad, main.Min.Y - pad, main.Max.X + pad, main.Max.Y + pad, nearby);
                foreach (int index in nearby)
                {
                    Track other = tracks[index];
                    if (other.Done || !SameLine(main.Way.Profile, other.Way.Profile)) continue;
                    if (other.Min.X > main.Max.X + reach || other.Max.X < main.Min.X - reach ||
                        other.Min.Y > main.Max.Y + reach || other.Max.Y < main.Min.Y - reach) continue;
                    if (ShareAlongside(other.Line, main.Line, reach) < AlongsideShare) continue;
                    partners.Add(other);
                }

                if (partners.Count == 0) continue;

                // How many tracks lie beside the main one, at each point along it: the most usual count is added.
                var counts = new Dictionary<int, int>();
                foreach (Vector2 p in Samples(main.Line))
                {
                    int beside = 0;
                    foreach (Track partner in partners)
                    {
                        if (Beside(p, Direction(main.Line, p), partner.Line, reach, out _)) beside += partner.Way.Profile.Rail.TrackCount;
                    }

                    counts.TryGetValue(beside, out int seen);
                    counts[beside] = seen + 1;
                }

                int extra = 0, best = -1;
                foreach (KeyValuePair<int, int> pair in counts)
                {
                    if (pair.Value > best || (pair.Value == best && pair.Key < extra))
                    {
                        best = pair.Value;
                        extra = pair.Key;
                    }
                }

                int own = main.Way.Profile.Rail.TrackCount;
                if (extra > 0)
                {
                    // Its line to the middle of the tracks beside it, each track weighing the same.
                    var moved = new Dictionary<long, Vector2>();
                    foreach (long n in main.Way.Nodes)
                    {
                        if (moved.ContainsKey(n) || !positions.TryGetValue(n, out Vector2 p)) continue;
                        Vector2 sum = p * own;
                        int weight = own;
                        Vector2 direction = Direction(main.Line, p);
                        foreach (Track partner in partners)
                        {
                            if (!Beside(p, direction, partner.Line, reach, out Vector2 near)) continue;
                            int t = partner.Way.Profile.Rail.TrackCount;
                            sum += near * t;
                            weight += t;
                        }

                        moved[n] = sum / weight;
                    }

                    foreach (KeyValuePair<long, Vector2> pair in moved) positions[pair.Key] = pair.Value;
                    main.Way.Profile = WithTracks(main.Way.Profile, own + extra, RailRulesInUse);
                }

                foreach (Track partner in partners)
                {
                    partner.Done = true;
                    dropped.Add(partner.Way);
                    MergedTracks++;
                }

                // Nodes of absorbed ways that other ways use join the main line where they come closest to it.
                var mainNodes = new HashSet<long>(main.Way.Nodes);
                foreach (Track partner in partners)
                {
                    foreach (long n in partner.Way.Nodes)
                    {
                        if (mainNodes.Contains(n) || remap.ContainsKey(n) || !UsedElsewhere(users[n], dropped)) continue;
                        if (!positions.TryGetValue(n, out Vector2 p)) continue;
                        if (!Nearest(main.Way.Nodes, positions, p, out int segment, out Vector2 q) || Vector2.Distance(p, q) > reach) continue;
                        long a = main.Way.Nodes[segment], b = main.Way.Nodes[segment + 1];
                        // Through every move made before (issue #1105): a bridge's line and the line it runs on into
                        // each move the other's end onto their own; followed once, two such moves could swap the ends.
                        long to = Vector2.Distance(q, positions[a]) < 0.5f ? Follow(remap, a) : Vector2.Distance(q, positions[b]) < 0.5f ? Follow(remap, b) : 0;
                        if (to != 0)
                        {
                            if (to != n) remap[n] = to;
                        }
                        else
                        {
                            main.Way.Nodes.Insert(segment + 1, n);
                            positions[n] = q;
                        }

                        mainNodes.Add(n);
                    }
                }
            }

            if (dropped.Count == 0) return;
            ways.RemoveAll(w => dropped.Contains(w));
            if (remap.Count == 0) return;
            foreach (Way way in ways)
            {
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    way.Nodes[i] = Follow(remap, way.Nodes[i]);
                }
            }
        }

        // ---------------------------------------------------------------- crossovers and switches (issue #1116)

        /// <summary>Crossovers laid between two tracks of one formation, and crossovers kept as track of their own between two lines (issue #1116).</summary>
        public int Crossovers, CrossoverLinks;

        /// <summary>
        /// Ids of the nodes put on a line where a crossover inside it is laid: far below OSM's ids (all
        /// positive) and the ids the network gives its own cuts (-1 down), so none is taken twice.
        /// </summary>
        const long CrossoverNodeIds = long.MinValue / 2;

        long m_NextCrossoverNode = CrossoverNodeIds;

        /// <summary>The nodes where a crossover was laid inside a formation (issue #1116), for tests.</summary>
        public readonly List<long> CrossoverNodes = new List<long>();

        /// <summary>
        /// OSM's crossovers (issue #1116). OSM draws a crossover as a short way from one track to the
        /// one beside it; once the tracks of a line are folded into one formation, both its ends are on
        /// that formation, and as track of its own it would lie along it. So a crossover along a
        /// formation is laid inside it instead: the formation gets a node at the crossover's middle,
        /// marked <see cref="OsmStreetControl.Crossover"/>, where the import joins the tracks to the
        /// ones beside them (<c>RoadNetworkEditor.LayImportedCrossovers</c>). A crossover between two
        /// lines that were not folded together (they part, or run at other levels) stays a short piece
        /// of track between them, a turnout's piece at each end.
        /// </summary>
        void LayCrossovers(List<Way> ways, Dictionary<long, Vector2> positions, Dictionary<long, OsmStreetControl> controls,
            Dictionary<Way, (Vector2 a, Vector2 b)> ends = null)
        {
            List<Way> crossovers = null;
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail != null && way.Profile.Crossover && way.Nodes.Count >= 2) (crossovers ??= new List<Way>()).Add(way);
            }

            if (crossovers == null) return;

            // The lines (not crossovers) each node is on.
            var linesAt = new Dictionary<long, List<Way>>();
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail == null || way.Profile.Crossover) continue;
                foreach (long n in way.Nodes) LineAt(linesAt, n, way);
            }

            var laid = new HashSet<Way>();
            foreach (Way crossover in crossovers)
            {
                long a = crossover.Nodes[0], b = crossover.Nodes[crossover.Nodes.Count - 1];
                if (!positions.TryGetValue(a, out Vector2 pa) || !positions.TryGetValue(b, out Vector2 pb)) continue;
                Vector2 middle = (pa + pb) * 0.5f;
                Way line = LineAlong(a, b, middle, linesAt, positions);
                if (line == null)
                {
                    CrossoverLinks++;
                    continue;
                }

                laid.Add(crossover);
                if (line.Profile.Rail.TrackCount < 2) continue; // the track it led to was left out as a loop beside the line
                long node = CrossoverNode(line, middle, positions, linesAt);
                if (node == 0) continue;
                if (controls != null)
                {
                    // Its shape rides on the node: which way a train steps across, and on which side of the line (two switches and a diagonal, not a scissors).
                    controls.TryGetValue(node, out OsmStreetControl had);
                    (Vector2 a, Vector2 b) where = ends != null && ends.TryGetValue(crossover, out var e) ? e : (pa, pb);
                    controls[node] = had | ImportCrossovers.Describe(positions[node], LineDirection(line, node, positions), where.a, where.b);
                }

                m_Switches.Add(node);
                CrossoverNodes.Add(node);
                SplitAt(ways, line, node, linesAt);
                Crossovers++;
            }

            if (laid.Count > 0) ways.RemoveAll(w => laid.Contains(w));
        }

        /// <summary>Where each crossover's ends lie on their tracks, before folding moves them onto the line (issue #1116).</summary>
        static Dictionary<Way, (Vector2 a, Vector2 b)> CrossoverEnds(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            var ends = new Dictionary<Way, (Vector2 a, Vector2 b)>();
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail == null || !way.Profile.Crossover || way.Nodes.Count < 2) continue;
                if (positions.TryGetValue(way.Nodes[0], out Vector2 a) && positions.TryGetValue(way.Nodes[way.Nodes.Count - 1], out Vector2 b)) ends[way] = (a, b);
            }

            return ends;
        }

        /// <summary>The way a line runs at one of its nodes: from the node before it to the one after (or the node itself at an end).</summary>
        static Vector2 LineDirection(Way line, long node, Dictionary<long, Vector2> positions)
        {
            int k = line.Nodes.IndexOf(node);
            if (k < 0) return Vector2.Zero;
            long before = line.Nodes[Math.Max(0, k - 1)], after = line.Nodes[Math.Min(line.Nodes.Count - 1, k + 1)];
            return positions.TryGetValue(before, out Vector2 p) && positions.TryGetValue(after, out Vector2 q) ? q - p : Vector2.Zero;
        }

        static void LineAt(Dictionary<long, List<Way>> linesAt, long node, Way way)
        {
            if (!linesAt.TryGetValue(node, out List<Way> list)) linesAt[node] = list = new List<Way>();
            if (!list.Contains(way)) list.Add(way);
        }

        /// <summary>
        /// The line a crossover from node <paramref name="a"/> to <paramref name="b"/> lies along: one
        /// either end is on whose formation holds the crossover's middle and both its ends (within half
        /// its width, and a little); null when there is none. Of several, the one with the lowest id.
        /// </summary>
        static Way LineAlong(long a, long b, Vector2 middle, Dictionary<long, List<Way>> linesAt, Dictionary<long, Vector2> positions)
        {
            Way best = null;
            foreach (long end in new[] { a, b })
            {
                if (!linesAt.TryGetValue(end, out List<Way> lines)) continue;
                foreach (Way line in lines)
                {
                    if (best != null && line.Id >= best.Id) continue;
                    RailCrossSection rail = line.Profile.Rail;
                    float reach = TrackSpacing(rail) * Math.Max(1, rail.TrackCount) * 0.5f + 0.5f;
                    Vector2[] points = Points(line, positions).ToArray();
                    if (points.Length < 2) continue;
                    if (DistanceToPolyline(middle, points, 0, points.Length - 1) > reach) continue;
                    if (DistanceToPolyline(positions[a], points, 0, points.Length - 1) > reach) continue;
                    if (DistanceToPolyline(positions[b], points, 0, points.Length - 1) > reach) continue;
                    best = line;
                }
            }

            return best;
        }

        /// <summary>
        /// The node of a line nearest a crossover's middle: one it has within 2 m, else one put on its
        /// line there. 0 when the line has no segment.
        /// </summary>
        long CrossoverNode(Way line, Vector2 middle, Dictionary<long, Vector2> positions, Dictionary<long, List<Way>> linesAt)
        {
            if (!Nearest(line.Nodes, positions, middle, out int segment, out Vector2 q)) return 0;
            long a = line.Nodes[segment], b = line.Nodes[segment + 1];
            float da = Vector2.Distance(q, positions[a]), db = Vector2.Distance(q, positions[b]);
            if (Math.Min(da, db) <= 2f) return da <= db ? a : b;
            long node = m_NextCrossoverNode++;
            positions[node] = q;
            line.Nodes.Insert(segment + 1, node);
            LineAt(linesAt, node, line);
            return node;
        }

        /// <summary>Splits a line at one of its inner nodes into two ways of the same id and profile, so the node is a junction.</summary>
        static void SplitAt(List<Way> ways, Way line, long node, Dictionary<long, List<Way>> linesAt)
        {
            int k = line.Nodes.IndexOf(node);
            if (k <= 0 || k >= line.Nodes.Count - 1) return;
            var rest = new Way { Id = line.Id, Profile = line.Profile };
            rest.Nodes.AddRange(line.Nodes.GetRange(k, line.Nodes.Count - k));
            line.Nodes.RemoveRange(k + 1, line.Nodes.Count - k - 1);
            ways.Insert(ways.IndexOf(line) + 1, rest);
            for (int i = 0; i < rest.Nodes.Count; i++)
            {
                long n = rest.Nodes[i];
                if (i > 0 && linesAt.TryGetValue(n, out List<Way> list) && !line.Nodes.Contains(n)) list.Remove(line);
                LineAt(linesAt, n, rest);
            }
        }

        /// <summary>
        /// Railway switches OSM does not tag (issue #1116): where three or more tracks' ways meet, and
        /// where a line's number of tracks changes (two tracks running on as one). Each is added to
        /// OSM's own <c>railway=switch</c> nodes, so a short piece of track there is a turnout's.
        /// </summary>
        void FindSwitches(List<Way> ways)
        {
            var arms = new Dictionary<long, List<int>>();
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail == null) continue;
                int tracks = way.Profile.Rail.TrackCount;
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    if (!arms.TryGetValue(way.Nodes[i], out List<int> list)) arms[way.Nodes[i]] = list = new List<int>();
                    list.Add(tracks);
                    if (i > 0 && i < way.Nodes.Count - 1) list.Add(tracks); // a line passing through: an arm each way
                }
            }

            foreach (KeyValuePair<long, List<int>> pair in arms)
            {
                List<int> list = pair.Value;
                if (list.Count >= 3 || (list.Count == 2 && list[0] != list[1])) m_Switches.Add(pair.Key);
            }
        }

        // ---------------------------------------------------------------- stations (issue #1116)

        /// <summary>The speed a running line passes a station at, km/h, unless OSM signs it (issue #1116): its curves and points are a station's.</summary>
        public const float StationKmh = 80f;

        /// <summary>How far either side of a station a running line is slowed, metres: its platforms and the points at their ends.</summary>
        public const float StationHalfLength = 250f;

        /// <summary>A station node this near a line, metres, is on it (OSM often puts it on the building beside the tracks).</summary>
        public const float StationReach = 120f;

        /// <summary>Stations and halts read (<c>railway=station|halt</c>), and the stretches of running line slowed through them.</summary>
        public int Stations, StationStretches;

        /// <summary>Each station read: its node, and which lines stop there (main-line trains, metro, light rail).</summary>
        readonly List<(long node, bool train, bool metro, bool light)> m_Stations = new List<(long, bool, bool, bool)>();

        /// <summary>Ids of the nodes put on a line where a station stretch begins or ends: below the crossovers' (issue #1116).</summary>
        const long StationNodeIds = long.MinValue / 4;

        long m_NextStationNode = StationNodeIds;

        /// <summary>
        /// A railway node OSM tags (issue #1116, #1147): a switch (<c>railway=switch</c>, of any
        /// <c>railway:switch</c> kind: ordinary, slip or three-way), so a short piece of track there is
        /// a turnout's; or a station or halt, where running lines are slowed.
        /// </summary>
        void NoteRailNode(long node, IReadOnlyDictionary<string, string> tags)
        {
            if (!tags.TryGetValue("railway", out string railway)) return;
            if (railway == "switch")
            {
                m_Switches.Add(node);
                NoteTurnoutSide(node, tags);   // which way the diverging road leaves (#1147, OsmStreetNetwork.Turnouts.cs)
                return;
            }

            if (railway != "station" && railway != "halt") return;
            tags.TryGetValue("station", out string station);
            bool metro = station == "subway" || Yes(tags, "subway");
            bool light = station == "light_rail" || station == "tram" || Yes(tags, "light_rail") || Yes(tags, "tram");
            bool train = Yes(tags, "train") || (station != "subway" && station != "light_rail" && station != "tram") || !(metro || light);
            m_Stations.Add((node, train, metro, light));
            Stations++;
        }

        static bool Yes(IReadOnlyDictionary<string, string> tags, string key) => tags.TryGetValue(key, out string v) && v == "yes";

        /// <summary>Whether trains of this kind of line stop at a station that serves these lines.</summary>
        static bool Serves((long node, bool train, bool metro, bool light) station, RailKind kind) => kind switch
        {
            RailKind.Metro => station.metro,
            RailKind.LightRail => station.light,
            _ => station.train,
        };

        /// <summary>
        /// Running lines through a station (issue #1116): OSM gives a line one speed along its length,
        /// so a main line's 160 km/h runs through every station, and its points and platform curves
        /// are judged against it. Where a station or halt the line's trains stop at lies within
        /// <see cref="StationReach"/> of a running line OSM signs no speed for, the line is slowed to
        /// <see cref="StationKmh"/> for <see cref="StationHalfLength"/> either side of it: the way is
        /// cut there and the middle laid at that speed. Station, yard and siding tracks have their own.
        /// </summary>
        void SlowThroughStations(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            foreach ((long node, bool train, bool metro, bool light) station in m_Stations)
            {
                if (!positions.TryGetValue(station.node, out Vector2 at)) continue;
                for (int w = 0; w < ways.Count; w++)
                {
                    Way way = ways[w];
                    OsmStreetProfile profile = way.Profile;
                    if (profile?.Rail == null || profile.ServiceTrack || profile.Crossover || IsSigned(profile) || !Serves(station, profile.Rail.Kind)) continue;
                    float slow = StationKmh / 3.6f;
                    if (profile.Rail.SpeedLimit <= slow + 0.01f) continue;
                    if (!Nearest(way.Nodes, positions, at, out int segment, out Vector2 q) || Vector2.Distance(at, q) > StationReach) continue;
                    float along = Along(way, positions, segment) + Vector2.Distance(positions[way.Nodes[segment]], q);
                    float length = Along(way, positions, way.Nodes.Count - 1);
                    long first = NodeAt(way, positions, Math.Max(0f, along - StationHalfLength));
                    long last = NodeAt(way, positions, Math.Min(length, along + StationHalfLength));
                    int i = way.Nodes.IndexOf(first), j = way.Nodes.IndexOf(last);
                    if (i < 0 || j <= i) continue;

                    var parts = new List<Way>();
                    if (i > 0) parts.Add(Part(way, 0, i, profile));
                    parts.Add(Part(way, i, j, Slowed(profile, slow)));
                    if (j < way.Nodes.Count - 1) parts.Add(Part(way, j, way.Nodes.Count - 1, profile));
                    ways.RemoveAt(w);
                    ways.InsertRange(w, parts);
                    w += parts.Count - 1;
                    StationStretches++;
                }
            }
        }

        /// <summary>How far along a way its node at <paramref name="index"/> lies, metres.</summary>
        static float Along(Way way, Dictionary<long, Vector2> positions, int index)
        {
            float along = 0f;
            for (int k = 1; k <= index && k < way.Nodes.Count; k++)
            {
                if (positions.TryGetValue(way.Nodes[k - 1], out Vector2 a) && positions.TryGetValue(way.Nodes[k], out Vector2 b)) along += Vector2.Distance(a, b);
            }

            return along;
        }

        /// <summary>The way's node <paramref name="distance"/> metres along it: one it has within 5 m, else one put there.</summary>
        long NodeAt(Way way, Dictionary<long, Vector2> positions, float distance)
        {
            float along = 0f;
            for (int k = 1; k < way.Nodes.Count; k++)
            {
                if (!positions.TryGetValue(way.Nodes[k - 1], out Vector2 a) || !positions.TryGetValue(way.Nodes[k], out Vector2 b)) continue;
                float piece = Vector2.Distance(a, b);
                if (along + piece < distance - 1e-3f && k < way.Nodes.Count - 1)
                {
                    along += piece;
                    continue;
                }

                if (distance - along <= 5f) return way.Nodes[k - 1];
                if (along + piece - distance <= 5f) return way.Nodes[k];
                long node = m_NextStationNode++;
                positions[node] = a + (b - a) * ((distance - along) / piece);
                way.Nodes.Insert(k, node);
                return node;
            }

            return way.Nodes[way.Nodes.Count - 1];
        }

        /// <summary>A way of the same id from node <paramref name="from"/> to node <paramref name="to"/> of another (indices, both kept).</summary>
        static Way Part(Way way, int from, int to, OsmStreetProfile profile)
        {
            var part = new Way { Id = way.Id, Profile = profile };
            part.Nodes.AddRange(way.Nodes.GetRange(from, to - from + 1));
            return part;
        }

        /// <summary>A railway profile at a lower speed, otherwise the same.</summary>
        OsmStreetProfile Slowed(OsmStreetProfile profile, float speed)
        {
            OsmStreetProfile slowed = WithTracks(profile, profile.Rail.TrackCount, RailRulesInUse);
            slowed.Rail.SpeedLimit = Math.Min(slowed.Rail.SpeedLimit, speed);
            slowed.SpeedLimit = Math.Min(profile.SpeedLimit, speed);
            return slowed;
        }

        /// <summary>Tram ways laid as track of their own (issue #1120).</summary>
        public int TramTracks;

        /// <summary>
        /// The node lists of tram ways with a central guide rail (#1261), as they are handed to
        /// <see cref="MarkTrams"/>: a street a guided tram way runs along gets central-rail track.
        /// </summary>
        readonly HashSet<List<long>> m_GuidedTramLines = new HashSet<List<long>>();

        /// <summary>Which way trams run along each folded tram way (#1327): its nodes' way (1), against it (-1) or not said (0); or both, a track each way.</summary>
        readonly Dictionary<List<long>, (sbyte way, bool both)> m_TramRuns = new Dictionary<List<long>, (sbyte way, bool both)>();

        /// <summary>Tram ways laid with a central guide rail because the ruleset lists their line, not because of their tags (#1282).</summary>
        public int KnownGuidedWays;

        /// <summary>
        /// Gives a tram way of a guided line the ruleset lists (#1282, <see cref="GuidedLines.Find"/>) the tag OpenStreetMap
        /// has for it elsewhere (<c>guide_rail=centre</c>), so it is read as Padua's are from here on. Its place is its first known node's.
        /// </summary>
        void TagKnownGuidedLine(Way way, Dictionary<string, string> tags, Dictionary<long, Vector2> positions, double centreLatitude, double centreLongitude)
        {
            if (!tags.TryGetValue("railway", out string railway) || railway != "tram") return;
            foreach (long n in way.Nodes)
            {
                if (!positions.TryGetValue(n, out Vector2 p)) continue;
                (double lat, double lon) = Unproject(centreLatitude, centreLongitude, p);
                if (GuidedLines.Find(RailRulesInUse.KnownGuidedLines, tags, lat, lon) == null) return;
                tags["guide_rail"] = "centre";
                KnownGuidedWays++;
                return;
            }
        }

        /// <summary>The latitude and longitude of a point of the map: <see cref="Project"/> the other way round.</summary>
        static (double latitude, double longitude) Unproject(double centreLatitude, double centreLongitude, Vector2 p)
        {
            double latitude = centreLatitude + p.Y / MetresPerDegree;
            return (latitude, centreLongitude + p.X / (MetresPerDegree * Math.Cos(latitude * Math.PI / 180.0)));
        }

        /// <summary>The folded tram ways whose own <c>gauge</c> tag gives their gauge (issue #1275): they win over a street's own tag.</summary>
        readonly HashSet<List<long>> m_GaugeTaggedTramLines = new HashSet<List<long>>();

        /// <summary>
        /// A tram way within <see cref="TramReach"/> of a street for most of its
        /// length runs in that street: it is dropped and the street carries its
        /// tram track (<see cref="MarkTrams"/>), as before. A tram way anywhere
        /// else (a reserved track, a depot siding) stays a track of its own.
        /// </summary>
        void FoldStreetTrams(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            List<Way> trams = null;
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail != null && way.Profile.Highway == TramHighway) (trams ??= new List<Way>()).Add(way);
            }

            if (trams == null) return;

            // The streets' boxes in a grid, so each tram way looks only at the streets near it.
            var lines = new List<Vector2[]>();
            var grid = new RoadSpatialGrid(SearchCell);
            foreach (Way way in ways)
            {
                if (way.Profile?.Rail != null || way.Profile == null || way.Profile.Class == RoadClass.Footway || way.Profile.Class == RoadClass.Motorway) continue;
                List<Vector2> points = Points(way, positions);
                if (points.Count < 2) continue;
                Box(points, out Vector2 min, out Vector2 max);
                grid.Add(lines.Count, min.X, min.Y, max.X, max.Y);
                lines.Add(points.ToArray());
            }

            var along = new List<List<long>>();
            var alongGauges = new List<int>();   // each folded way's gauge, for its street (#1260)
            var folded = new HashSet<Way>();
            var nearby = new List<int>();
            foreach (Way tram in trams)
            {
                List<Vector2> points = Points(tram, positions);
                if (points.Count < 2 || lines.Count == 0) continue;
                Vector2[] line = points.ToArray();
                Box(points, out Vector2 min, out Vector2 max);
                const float pad = TramReach + 1f;
                grid.Query(min.X - pad, min.Y - pad, max.X + pad, max.Y + pad, nearby);
                int total = 0, near = 0;
                foreach (Vector2 p in Samples(line))
                {
                    total++;
                    foreach (int index in nearby)
                    {
                        if (DistanceToPolyline(p, lines[index], 0, lines[index].Length - 1) > TramReach) continue;
                        near++;
                        break;
                    }
                }

                if (near < total * 0.6f) continue;
                folded.Add(tram);
                var nodes = new List<long>(tram.Nodes);
                along.Add(nodes);
                alongGauges.Add(tram.Profile.TramCentralRail ? TrackGauges.Unset : tram.Profile.Rail.GaugeMm); // a guide rail has no gauge to weigh: MarkTrams marks it apart
                if (TrackGauges.IsSet(tram.Profile.TramGaugeMm)) m_GaugeTaggedTramLines.Add(nodes); // #1275
                if (tram.Profile.TramCentralRail) m_GuidedTramLines.Add(nodes); // #1261: the street's track gets its central rail
                m_TramRuns[nodes] = (tram.Profile.TrackDirection, tram.Profile.Rail.TrackCount > 1); // #1327
            }

            if (folded.Count == 0)
            {
                TramTracks += trams.Count;
                return;
            }

            ways.RemoveAll(w => folded.Contains(w));
            TramTracks += trams.Count - folded.Count;
            MarkTrams(ways, along, positions, alongGauges);
        }

        static bool UsedElsewhere(List<Way> users, HashSet<Way> dropped)
        {
            foreach (Way way in users)
            {
                if (!dropped.Contains(way)) return true;
            }

            return false;
        }

        /// <summary>Points along a line, at its corners and about every <see cref="SampleStep"/> metres between.</summary>
        static IEnumerable<Vector2> Samples(Vector2[] line)
        {
            yield return line[0];
            for (int i = 1; i < line.Length; i++)
            {
                float length = Vector2.Distance(line[i - 1], line[i]);
                int steps = Math.Max(1, (int)Math.Ceiling(length / SampleStep));
                for (int s = 1; s <= steps; s++) yield return Vector2.Lerp(line[i - 1], line[i], s / (float)steps);
            }
        }

        /// <summary>Share of a line's points that have another line beside them, running the same way (either direction).</summary>
        static float ShareAlongside(Vector2[] line, Vector2[] other, float reach)
        {
            int total = 0, beside = 0;
            foreach (Vector2 p in Samples(line))
            {
                total++;
                if (Beside(p, Direction(line, p), other, reach, out _)) beside++;
            }

            return total == 0 ? 0f : beside / (float)total;
        }

        /// <summary>Whether a line passes within reach of a point, running within about 20 degrees of a direction; and its nearest point.</summary>
        static bool Beside(Vector2 p, Vector2 direction, Vector2[] line, float reach, out Vector2 nearest)
        {
            nearest = p;
            float best = float.MaxValue;
            int segment = -1;
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 q = Closest(p, line[i - 1], line[i]);
                float d = Vector2.Distance(p, q);
                if (d < best)
                {
                    best = d;
                    nearest = q;
                    segment = i;
                }
            }

            if (segment < 0 || best > reach) return false;
            Vector2 run = line[segment] - line[segment - 1];
            if (run.LengthSquared() < 1e-9f) return true;
            return Math.Abs(Vector2.Dot(Vector2.Normalize(run), direction)) >= 0.94f;
        }

        /// <summary>The direction of a line at the segment nearest a point.</summary>
        static Vector2 Direction(Vector2[] line, Vector2 p)
        {
            float best = float.MaxValue;
            Vector2 direction = Vector2.UnitX;
            for (int i = 1; i < line.Length; i++)
            {
                float d = DistanceToSegment(p, line[i - 1], line[i]);
                Vector2 run = line[i] - line[i - 1];
                if (d < best && run.LengthSquared() > 1e-9f)
                {
                    best = d;
                    direction = Vector2.Normalize(run);
                }
            }

            return direction;
        }

        static bool Nearest(List<long> nodes, Dictionary<long, Vector2> positions, Vector2 p, out int segment, out Vector2 nearest)
        {
            segment = -1;
            nearest = p;
            float best = float.MaxValue;
            for (int i = 1; i < nodes.Count; i++)
            {
                if (!positions.TryGetValue(nodes[i - 1], out Vector2 a) || !positions.TryGetValue(nodes[i], out Vector2 b)) continue;
                Vector2 q = Closest(p, a, b);
                float d = Vector2.Distance(p, q);
                if (d < best)
                {
                    best = d;
                    nearest = q;
                    segment = i - 1;
                }
            }

            return segment >= 0;
        }

        static Vector2 Closest(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSq = ab.LengthSquared();
            float t = lengthSq < 1e-9f ? 0f : Math.Max(0f, Math.Min(1f, Vector2.Dot(p - a, ab) / lengthSq));
            return a + ab * t;
        }
    }
}
