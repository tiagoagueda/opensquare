using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>What an OSM node says the street does there (issue #566): traffic signals, a pedestrian crossing, a toll (#1369).</summary>
    [Flags]
    public enum OsmStreetControl : ushort
    {
        None = 0,

        /// <summary>Traffic signals (<c>highway=traffic_signals</c>, or a crossing with <c>crossing=traffic_signals</c>).</summary>
        Signals = 1,

        /// <summary>A marked crossing (a zebra): drivers give way to people on it.</summary>
        MarkedCrossing = 2,

        /// <summary>An unmarked crossing: people may cross, with no priority.</summary>
        UnmarkedCrossing = 4,

        /// <summary>A railway crossover between two tracks of the formation through this node (issue #1116, OsmStreetNetwork.Rail.cs).</summary>
        Crossover = 8,

        // 16 to 128 are a crossover's own flags (ImportCrossovers).

        /// <summary>A toll booth (<c>barrier=toll_booth</c>, #1369): on a motorway or trunk road, a toll barrier where every vehicle stops and pays.</summary>
        TollBooth = 256,

        /// <summary>An electronic toll gantry (<c>highway=toll_gantry</c>, #1369): on a motorway or trunk road, vehicles pay without stopping.</summary>
        TollGantry = 512,

        /// <summary>Either toll.</summary>
        Toll = TollBooth | TollGantry,
    }

    /// <summary>
    /// The importer's street rules beyond one way's tags (issue #566): the
    /// signals and crossings on OSM nodes, tram ways running along streets,
    /// a way's <c>placement</c>, and dual carriageways drawn as two one-way
    /// ways merged into one divided street.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>A crossing or signals this close to a junction (metres along the street) belong to it.</summary>
        public const float ControlReach = 25f;

        /// <summary>A tram way within this of a street's line for most of its length runs in that street, metres.</summary>
        public const float TramReach = 4f;

        /// <summary>Side of the grid cells the reading's searches for lines near a line use (issue #1100), metres.</summary>
        const float SearchCell = 256f;

        /// <summary>The most two one-way carriageways' lines may lie apart to be merged into one street, metres.</summary>
        public const float DualCarriagewayGap = 30f;

        /// <summary>Share of each carriageway's nodes that must lie beside the other for a merge.</summary>
        public const float DualCarriagewayShare = 0.8f;

        /// <summary>One-way pairs merged into divided streets (issue #566).</summary>
        public int MergedCarriageways;

        /// <summary>Streets found to carry a tram way (issue #566).</summary>
        public int TramStreets;

        /// <summary>The control a node's tags give, <see cref="OsmStreetControl.None"/> for none.</summary>
        public static OsmStreetControl ControlOf(IReadOnlyDictionary<string, string> tags)
        {
            if (tags == null) return OsmStreetControl.None;
            // Tolls (#1369): a booth is a barrier, a gantry a highway node; a booth wins where a node is tagged both.
            if (tags.TryGetValue("barrier", out string barrier) && barrier == "toll_booth") return OsmStreetControl.TollBooth;
            if (!tags.TryGetValue("highway", out string highway)) return OsmStreetControl.None;
            if (highway == "toll_gantry") return OsmStreetControl.TollGantry;
            tags.TryGetValue("crossing", out string crossing);
            tags.TryGetValue("crossing:markings", out string markings);
            if (highway == "traffic_signals") return OsmStreetControl.Signals;
            if (highway != "crossing") return OsmStreetControl.None;
            if (crossing == "traffic_signals") return OsmStreetControl.Signals;
            if (crossing == "unmarked" || markings == "no") return OsmStreetControl.UnmarkedCrossing;
            if (crossing == "no") return OsmStreetControl.None;
            return OsmStreetControl.MarkedCrossing; // zebra, marked, uncontrolled, or just highway=crossing
        }

        // ---------------------------------------------------------------- trams

        /// <summary>
        /// Marks the streets a tram way runs along (most of the street's nodes, or of its length, within <see cref="TramReach"/> of it).
        /// <paramref name="gauges"/> (issue #1260), one for each tram line in <paramref name="trams"/> or null: the
        /// gauge of the tram way, millimetres, <see cref="TrackGauges.Unset"/> when not known. A street takes the gauge of the lines along it that
        /// is commonest by length (the lower on a tie), see <see cref="TramGaugeOf"/>. A street whose own tags give it
        /// tram track (issue #1275) keeps the gauge of its own tag unless a line along it has a <c>gauge</c> tag: the tram way's wins.
        /// </summary>
        void MarkTrams(List<Way> ways, List<List<long>> trams, Dictionary<long, Vector2> positions, List<int> gauges = null)
        {
            if (trams == null || trams.Count == 0) return;
            var lines = new List<Vector2[]>();
            var lineGauges = new List<int>();
            var tagged = new List<bool>(); // #1275: each line's tram way has a gauge tag of its own
            var guided = new List<bool>(); // #1261: each line's tram way has a central guide rail
            var runs = new List<(sbyte way, bool both)>(); // #1327: which way trams run along each line's tram way
            for (int t = 0; t < trams.Count; t++)
            {
                var line = new List<Vector2>();
                foreach (long n in trams[t])
                {
                    if (positions.TryGetValue(n, out Vector2 p)) line.Add(p);
                }

                if (line.Count < 2) continue;
                lines.Add(line.ToArray());
                lineGauges.Add(gauges != null && t < gauges.Count ? gauges[t] : TrackGauges.Unset);
                tagged.Add(m_GaugeTaggedTramLines.Contains(trams[t]));
                guided.Add(m_GuidedTramLines.Contains(trams[t]));
                runs.Add(m_TramRuns.TryGetValue(trams[t], out (sbyte, bool) run) ? run : ((sbyte)0, false));
            }

            // The tram lines' boxes in a grid (issue #1100): each street is tested against the lines near it, in
            // the lines' order, instead of against every line of the map, which grew as streets times lines.
            var grid = new RoadSpatialGrid(SearchCell);
            for (int i = 0; i < lines.Count; i++)
            {
                Box(lines[i], out Vector2 min, out Vector2 max);
                grid.Add(i, min.X, min.Y, max.X, max.Y);
            }

            var nearby = new List<int>();
            foreach (Way way in ways)
            {
                if (way.Profile.Rail != null || way.Profile.Class == RoadClass.Footway || way.Profile.Class == RoadClass.Motorway) continue;
                bool own = way.Profile.Tram;   // its own tags give it tram track (#1275)
                if (own && gauges == null) continue;
                List<Vector2> points = Points(way, positions);
                if (points.Count < 2) continue;
                Box(points, out Vector2 wayMin, out Vector2 wayMax);
                const float pad = TramReach + 1f; // wider than the test below, which still decides
                grid.Query(wayMin.X - pad, wayMin.Y - pad, wayMax.X + pad, wayMax.Y + pad, nearby);
                Dictionary<int, float> along = null;   // millimetres -> metres of tram line along this street (#1260)
                bool guidedAlong = false, oneWay = IsOneWayStreet(way.Profile), with = false, against = false;
                foreach (int index in nearby)
                {
                    Vector2[] line = lines[index];
                    if (own && !tagged[index]) continue;   // names no gauge: the street's own tag stands (#1275)
                    if (!BoxesMeet(points, line, TramReach)) continue;
                    int near = 0;
                    foreach (Vector2 p in points)
                    {
                        if (DistanceToPolyline(p, line, 0, line.Length - 1) <= TramReach) near++;
                    }

                    if (near < points.Count * 0.6f && !MostlyAlong(points, line)) continue;
                    along ??= new Dictionary<int, float>();
                    along.TryGetValue(lineGauges[index], out float length);
                    along[lineGauges[index]] = length + Length(line);
                    guidedAlong |= guided[index]; // #1261
                    if (oneWay && (runs[index].both || runs[index].way != 0))
                    {
                        bool same = RunsWith(points, line) == runs[index].way >= 0;
                        with |= same || runs[index].both;
                        against |= !same || runs[index].both;
                    }

                    if (gauges == null) break;   // no gauges to weigh: the first line decides, as before
                }

                if (along != null)
                {
                    way.Profile = Copy(way.Profile);
                    way.Profile.Tram = true;
                    way.Profile.TramGaugeMm = TramGaugeOf(along);
                    if (own) continue;   // it had its tram track already, and its own tags say whether that has a guide rail
                    way.Profile.TramCentralRail |= guidedAlong; // #1261
                    way.Profile.TramAgainst = against; // #1327
                    way.Profile.TramWith = with;
                    TramStreets++;
                }
            }
        }

        /// <summary>Whether a tram line beside a street is drawn the same way as the street, where the two run together (#1327).</summary>
        static bool RunsWith(List<Vector2> street, Vector2[] line)
        {
            float same = 0f;
            for (int i = 1; i < street.Count; i++)
            {
                Vector2 along = street[i] - street[i - 1], middle = (street[i] + street[i - 1]) * 0.5f;
                int nearest = -1;
                float best = float.MaxValue;
                for (int k = 1; k < line.Length; k++)
                {
                    float d = DistanceToPolyline(middle, line, k - 1, k);
                    if (d >= best) continue;
                    best = d;
                    nearest = k;
                }

                if (nearest < 0 || best > TramReach * 2f) continue;
                Vector2 tram = line[nearest] - line[nearest - 1];
                float length = tram.Length();
                if (length > 0f) same += Vector2.Dot(along, tram) / length;
            }

            return same >= 0f;
        }

        /// <summary>
        /// Whether a tram line runs along most of a street's length (#1272): a straight street of two nodes, one of them a
        /// corner the track cuts, had only half its nodes by the track, so its track was lost and the line cut there.
        /// </summary>
        static bool MostlyAlong(List<Vector2> street, Vector2[] line)
        {
            int total = 0, near = 0;
            foreach (Vector2 p in Samples(street.ToArray()))
            {
                total++;
                if (DistanceToPolyline(p, line, 0, line.Length - 1) <= TramReach) near++;
            }

            return total > 0 && near >= total * 0.6f;
        }

        /// <summary>
        /// The gauge of the tram track in a street (issue #1260) from the metres of tram line of each gauge along
        /// it: the commonest by length, a gauge that is known beating "not known" (<see cref="TrackGauges.Unset"/>), the lower gauge on a tie.
        /// </summary>
        public static int TramGaugeOf(Dictionary<int, float> metresByGauge)
        {
            int best = TrackGauges.Unset;
            float most = -1f;
            foreach (KeyValuePair<int, float> pair in metresByGauge)
            {
                if (!TrackGauges.IsSet(pair.Key)) continue;
                if (pair.Value > most || (pair.Value == most && pair.Key < best))
                {
                    best = pair.Key;
                    most = pair.Value;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- dual carriageways

        /// <summary>
        /// Merges dual carriageways (issue #566): two one-way ways of the same
        /// class (and name, when they have one; never motorways or trunk roads,
        /// <see cref="KeptAsCarriageways"/>) running opposite ways side by
        /// side, at most <see cref="DualCarriagewayGap"/> apart for most of their
        /// length, become one two-way street along their middle line with a
        /// median between its directions, as osm2streets does. Other ways that
        /// met the dropped carriageway meet the merged street at the same place
        /// along it (<see cref="JoinOnMerged"/>).
        /// Pairs are taken by way id, so the result does not depend on the order of ways.
        /// </summary>
        void MergeDualCarriageways(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            SplitPartialPairs(ways, positions);
            var oneWays = new List<Way>();
            foreach (Way w in ways)
            {
                if (IsOneWayStreet(w.Profile) && Points(w, positions).Count >= 2) oneWays.Add(w);
            }

            if (oneWays.Count < 2) return;
            oneWays.Sort(ByIdAndPart);

            // A grid of the ways' boxes (grown by the gap), so each way is compared only with those near it.
            const float cell = 200f;
            var points = new List<Vector2>[oneWays.Count];
            var grid = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < oneWays.Count; i++)
            {
                points[i] = Points(oneWays[i], positions);
                Box(points[i], out Vector2 min, out Vector2 max);
                int x0 = (int)Math.Floor((min.X - DualCarriagewayGap) / cell), x1 = (int)Math.Floor((max.X + DualCarriagewayGap) / cell);
                int y0 = (int)Math.Floor((min.Y - DualCarriagewayGap) / cell), y1 = (int)Math.Floor((max.Y + DualCarriagewayGap) / cell);
                if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > 4096) continue; // a way kilometres long is no carriageway to pair
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (!grid.TryGetValue((x, y), out List<int> list)) grid[(x, y)] = list = new List<int>();
                        list.Add(i);
                    }
            }

            var near = new Dictionary<int, SortedSet<int>>();
            foreach (List<int> list in grid.Values)
            {
                foreach (int i in list)
                {
                    if (!near.TryGetValue(i, out SortedSet<int> set)) near[i] = set = new SortedSet<int>();
                    foreach (int j in list) if (j > i) set.Add(j);
                }
            }

            // The ways at each node, so streets that met a dropped carriageway still join the merged one.
            var waysAt = new Dictionary<long, List<Way>>();
            foreach (Way w in ways)
            {
                foreach (long n in w.Nodes)
                {
                    if (!waysAt.TryGetValue(n, out List<Way> list)) waysAt[n] = list = new List<Way>();
                    if (!list.Contains(w)) list.Add(w);
                }
            }

            // Every other street's line in a grid (issue #1115), to tell a pair with a street between them.
            var streets = new List<(Way Way, Vector2[] Line)>();
            var streetGrid = new RoadSpatialGrid(SearchCell);
            foreach (Way w in ways)
            {
                if (w.Profile == null || w.Profile.Rail != null || w.Profile.Class == RoadClass.Footway) continue;
                List<Vector2> line = Points(w, positions);
                if (line.Count < 2) continue;
                Box(line, out Vector2 min, out Vector2 max);
                streetGrid.Add(streets.Count, min.X, min.Y, max.X, max.Y);
                streets.Add((w, line.ToArray()));
            }

            var used = new HashSet<Way>();
            var remap = new Dictionary<long, long>();
            var dropped = new HashSet<Way>();
            var remnants = new HashSet<Way>();
            var nearby = new List<int>();
            for (int i = 0; i < oneWays.Count; i++)
            {
                Way a = oneWays[i];
                if (used.Contains(a) || !near.TryGetValue(i, out SortedSet<int> candidates)) continue;
                List<Vector2> pa = points[i];
                foreach (int j in candidates)
                {
                    Way b = oneWays[j];
                    if (used.Contains(b) || !Pairable(a.Profile, b.Profile)) continue;
                    List<Vector2> pb = points[j];
                    if (!BoxesMeet(pa, pb.ToArray(), DualCarriagewayGap)) continue;
                    if (!SideBySide(pa, pb, out bool bOnLeft, out float gap)) continue;
                    if (StreetBetween(a, b, pa, pb, gap, streets, streetGrid, nearby)) continue;
                    if (RailCrossesOne(a, b, positions, waysAt) || RailCrossesOne(b, a, positions, waysAt)) continue;
                    Merge(a, b, pa, pb, bOnLeft, gap, positions, remap, waysAt);
                    used.Add(a);
                    used.Add(b);
                    dropped.Add(b);
                    MergedCarriageways++;
                    break;
                }
            }

            if (dropped.Count == 0) return;
            ways.RemoveAll(dropped.Contains);
            foreach (Way w in ways)
            {
                bool loop = w.Nodes[0] == w.Nodes[w.Nodes.Count - 1];
                for (int k = 0; k < w.Nodes.Count; k++) w.Nodes[k] = Follow(remap, w.Nodes[k]);

                // A way moved onto the same node twice in a row keeps it once.
                for (int k = w.Nodes.Count - 1; k > 0; k--)
                {
                    if (w.Nodes[k] == w.Nodes[k - 1]) w.Nodes.RemoveAt(k);
                }

                // A short carriageway left between two merged stretches, both its ends moved onto the same junction
                // of the merged street (issue #1115): the merged street runs there already. Built, it was a loop of
                // two halves lying over each other and over the merged street.
                if (!loop && w.Nodes[0] == w.Nodes[w.Nodes.Count - 1] && IsOneWayStreet(w.Profile)) remnants.Add(w);
            }

            DroppedRemnants += ways.RemoveAll(remnants.Contains);
        }

        /// <summary>Carriageways dropped because both their ends were moved onto one junction of a merged street (issue #1115).</summary>
        public int DroppedRemnants;

        static int ByIdAndPart(Way a, Way b)
        {
            int c = a.Id.CompareTo(b.Id);
            return c != 0 ? c : a.Part.CompareTo(b.Part);
        }

        /// <summary>One-way ways cut where a carriageway beside them begins or ends, so the stretch beside it merges (issue #1115).</summary>
        public int SplitCarriageways;

        /// <summary>
        /// Cuts one-way carriageways that run beside each other for only part of their length (issue #1115):
        /// OSM splits the two carriageways of a divided road at different places, so neither lies beside the
        /// other for most of its length and they were not merged. Built apart, a few metres apart, their
        /// surfaces lay over each other and met at acute forks. Each way is cut at the ends of its longest
        /// stretch beside the other (each part left at least <see cref="MinPiece"/> long); the stretches are
        /// then a pair <see cref="MergeDualCarriageways"/> merges, and the parts beyond run on from the
        /// merged street's ends as a fork. Pairs are taken by way id, and a few passes catch a way beside
        /// two others in turn.
        /// </summary>
        void SplitPartialPairs(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                var oneWays = new List<Way>();
                foreach (Way w in ways)
                {
                    if (!IsOneWayStreet(w.Profile) || w.Nodes.Count < 2 || !AllPlaced(w, positions)) continue;
                    oneWays.Add(w);
                }

                if (oneWays.Count < 2) return;
                oneWays.Sort(ByIdAndPart);
                var lines = new Vector2[oneWays.Count][];
                var grid = new RoadSpatialGrid(SearchCell);
                for (int i = 0; i < oneWays.Count; i++)
                {
                    lines[i] = Points(oneWays[i], positions).ToArray();
                    Box(lines[i], out Vector2 min, out Vector2 max);
                    if ((max.X - min.X) * (max.Y - min.Y) > 4096f * 200f * 200f) continue;   // kilometres long: no carriageway to pair
                    grid.Add(i, min.X - DualCarriagewayGap, min.Y - DualCarriagewayGap, max.X + DualCarriagewayGap, max.Y + DualCarriagewayGap);
                }

                var cuts = new Dictionary<Way, (int from, int to)>();
                var nearby = new List<int>();
                for (int i = 0; i < oneWays.Count; i++)
                {
                    Way a = oneWays[i];
                    if (cuts.ContainsKey(a)) continue;
                    Box(lines[i], out Vector2 amin, out Vector2 amax);
                    grid.Query(amin.X - DualCarriagewayGap, amin.Y - DualCarriagewayGap, amax.X + DualCarriagewayGap, amax.Y + DualCarriagewayGap, nearby);
                    nearby.Sort();
                    foreach (int j in nearby)
                    {
                        Way b = oneWays[j];
                        if (j <= i || cuts.ContainsKey(b) || !Pairable(a.Profile, b.Profile)) continue;
                        if (!BoxesMeet(new List<Vector2>(lines[i]), lines[j], DualCarriagewayGap)) continue;
                        (int a0, int a1) = BesideRun(lines[i], lines[j]);
                        (int b0, int b1) = BesideRun(lines[j], lines[i]);
                        bool wholeA = a0 == 0 && a1 == lines[i].Length - 1, wholeB = b0 == 0 && b1 == lines[j].Length - 1;
                        if (a1 - a0 < 1 || b1 - b0 < 1 || (wholeA && wholeB)) continue;
                        if (RunLength(lines[i], a0, a1) < 2f * MinPiece || RunLength(lines[j], b0, b1) < 2f * MinPiece) continue;
                        var subA = Slice(lines[i], a0, a1);
                        var subB = Slice(lines[j], b0, b1);
                        if (!SideBySide(subA, subB, out _, out _)) continue;
                        if (!wholeA) cuts[a] = (a0, a1);
                        if (!wholeB) cuts[b] = (b0, b1);
                        break;
                    }
                }

                if (cuts.Count == 0) return;
                var result = new List<Way>(ways.Count + cuts.Count * 2);
                foreach (Way w in ways)
                {
                    if (!cuts.TryGetValue(w, out (int from, int to) cut))
                    {
                        result.Add(w);
                        continue;
                    }

                    SplitCarriageways++;
                    int part = w.Part * 3;   // parts of a part stay in their order among the way's
                    if (cut.from > 0) result.Add(PartOf(w, 0, cut.from, part));
                    result.Add(PartOf(w, cut.from, cut.to, part + 1));
                    if (cut.to < w.Nodes.Count - 1) result.Add(PartOf(w, cut.to, w.Nodes.Count - 1, part + 2));
                }

                ways.Clear();
                ways.AddRange(result);
            }
        }

        static Way PartOf(Way w, int from, int to, int part)
        {
            var p = new Way { Id = w.Id, Part = part, Profile = w.Profile };
            for (int k = from; k <= to; k++) p.Nodes.Add(w.Nodes[k]);
            return p;
        }

        static List<Vector2> Slice(Vector2[] line, int from, int to)
        {
            var part = new List<Vector2>(to - from + 1);
            for (int k = from; k <= to; k++) part.Add(line[k]);
            return part;
        }

        static bool AllPlaced(Way w, Dictionary<long, Vector2> positions)
        {
            foreach (long n in w.Nodes)
            {
                if (!positions.ContainsKey(n)) return false;
            }

            return true;
        }

        static float RunLength(Vector2[] line, int from, int to)
        {
            float length = 0f;
            for (int k = from + 1; k <= to; k++) length += Vector2.Distance(line[k - 1], line[k]);
            return length;
        }

        /// <summary>
        /// The longest run of a line's points within <see cref="DualCarriagewayGap"/> of another line (by length
        /// along it; ties to the first), widened to the line's end where what is left beyond is shorter than
        /// <see cref="MinPiece"/>: the stretch a carriageway runs beside the other.
        /// </summary>
        static (int from, int to) BesideRun(Vector2[] line, Vector2[] other)
        {
            int bestFrom = 0, bestTo = -1, from = -1;
            float best = -1f;
            for (int k = 0; k <= line.Length; k++)
            {
                bool near = k < line.Length && DistanceToPolyline(line[k], other, 0, other.Length - 1) <= DualCarriagewayGap;
                if (near)
                {
                    if (from < 0) from = k;
                    continue;
                }

                if (from < 0) continue;
                float length = RunLength(line, from, k - 1);
                if (length > best)
                {
                    best = length;
                    bestFrom = from;
                    bestTo = k - 1;
                }

                from = -1;
            }

            if (bestTo < 0) return (0, -1);
            if (RunLength(line, 0, bestFrom) < MinPiece) bestFrom = 0;
            if (RunLength(line, bestTo, line.Length - 1) < MinPiece) bestTo = line.Length - 1;
            return (bestFrom, bestTo);
        }

        static bool IsOneWayStreet(OsmStreetProfile p)
        {
            if (p == null || p.Rail != null || p.Class == RoadClass.Footway || p.Highway == null || p.Highway.EndsWith("_link", StringComparison.Ordinal)) return false;
            int forward = 0, backward = 0;
            foreach (OsmLane lane in p.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if (lane.Direction == LaneDirection.Forward) forward++;
                else if (lane.Direction == LaneDirection.Backward) backward++;
            }

            return forward > 0 && backward == 0;
        }

        static bool Pairable(OsmStreetProfile a, OsmStreetProfile b) =>
            a.Class == b.Class && !KeptAsCarriageways(a.Class) && a.Level == b.Level && a.Bridge == b.Bridge && a.Tunnel == b.Tunnel &&
            string.Equals(a.Name ?? string.Empty, b.Name ?? string.Empty, StringComparison.Ordinal);

        /// <summary>
        /// Motorways and trunk roads, and their slip roads, are never merged (issue #1213, the maintainer's
        /// decision of 17 Dec 2026): they stay two one-way carriageways, as OSM draws them. Merged, the ends of
        /// each pair met the carriageways beyond at forks where lanes came in with no turn leaving and the
        /// surfaces lay over each other (#1201); <see cref="KeepApart"/> keeps the two clear of each other
        /// instead. Town dual carriageways (primary and below) still merge. Slip roads are never one-way
        /// streets to pair (<see cref="IsOneWayStreet"/>).
        /// </summary>
        static bool KeptAsCarriageways(RoadClass c) => c == RoadClass.Motorway || c == RoadClass.Trunk;

        /// <summary>
        /// Whether two one-way lines run opposite ways side by side: most of
        /// each one's points within the gap of the other, between 2 m and
        /// <see cref="DualCarriagewayGap"/> apart. Says on which side of
        /// <paramref name="a"/> (looking along it) <paramref name="b"/> lies,
        /// and their usual distance apart.
        /// </summary>
        static bool SideBySide(List<Vector2> a, List<Vector2> b, out bool bOnLeft, out float gap)
        {
            bOnLeft = false;
            gap = 0f;
            Vector2 da = a[a.Count - 1] - a[0], db = b[b.Count - 1] - b[0];
            if (da.LengthSquared() < 1f || db.LengthSquared() < 1f) return false;
            if (Vector2.Dot(Vector2.Normalize(da), Vector2.Normalize(db)) > -0.8f) return false; // not opposite ways
            Vector2[] la = a.ToArray(), lb = b.ToArray();
            if (Share(a, lb, out float gapA) < DualCarriagewayShare || Share(b, la, out float gapB) < DualCarriagewayShare) return false;
            gap = (gapA + gapB) * 0.5f;
            if (gap < 2f) return false;
            Vector2 ma = Mid(a), mb = Mid(b);
            bOnLeft = da.X * (mb.Y - ma.Y) - da.Y * (mb.X - ma.X) > 0f;
            return true;
        }

        /// <summary>Share of another street's points lying between two carriageways for them to count as having a street between them.</summary>
        const float BetweenShare = 0.5f;

        /// <summary>Cosine of the most a street between two carriageways may turn from them and still run along them (30°).</summary>
        const float AlongCosine = 0.866f;

        /// <summary>
        /// Whether another street runs between two carriageways for most of its length (issue #1115):
        /// a two-way link between a one-way pair, a service road between them. Merged into one street
        /// along their middle line, the pair would be laid on top of it.
        /// </summary>
        static bool StreetBetween(Way a, Way b, List<Vector2> pa, List<Vector2> pb, float gap, List<(Way Way, Vector2[] Line)> streets,
            RoadSpatialGrid grid, List<int> nearby)
        {
            Box(pa, out Vector2 min, out Vector2 max);
            grid.Query(min.X - gap, min.Y - gap, max.X + gap, max.Y + gap, nearby);
            Vector2[] la = pa.ToArray(), lb = pb.ToArray();
            foreach (int index in nearby)
            {
                (Way way, Vector2[] line) = streets[index];
                if (way == a || way == b) continue;
                int total = 0, between = 0;
                foreach (Vector2 p in Samples(line))
                {
                    total++;
                    float toA = DistanceToPolyline(p, la, 0, la.Length - 1), toB = DistanceToPolyline(p, lb, 0, lb.Length - 1);
                    if (toA >= gap || toB >= gap || toA <= 1f || toB <= 1f) continue;
                    if (Math.Abs(Vector2.Dot(Direction(line, p), Direction(la, p))) < AlongCosine) continue;   // across them, not along
                    between++;
                }

                // Most of it, along them for a few samples: not a street across them, nor a turning between them.
                if (between >= 3 && between >= total * BetweenShare) return true;
            }

            return false;
        }

        /// <summary>The share of points within the gap of a line, and their mean distance to it.</summary>
        static float Share(List<Vector2> points, Vector2[] line, out float meanGap)
        {
            int near = 0;
            float sum = 0f;
            foreach (Vector2 p in points)
            {
                float d = DistanceToPolyline(p, line, 0, line.Length - 1);
                if (d > DualCarriagewayGap) continue;
                near++;
                sum += d;
            }

            meanGap = near > 0 ? sum / near : 0f;
            return near / (float)points.Count;
        }

        void Merge(Way a, Way b, List<Vector2> pa, List<Vector2> pb, bool bOnLeft, float gap, Dictionary<long, Vector2> positions, Dictionary<long, long> remap,
            Dictionary<long, List<Way>> waysAt)
        {
            OsmStreetProfile pA = a.Profile, pB = b.Profile;
            var merged = Copy(pA);
            merged.Lanes.Clear();
            // b's lanes seen along a: in the opposite order, running backward.
            var reversed = new List<OsmLane>();
            for (int k = pB.Lanes.Count - 1; k >= 0; k--)
            {
                OsmLane l = pB.Lanes[k];
                l.Direction = l.Direction == LaneDirection.Forward ? LaneDirection.Backward : l.Direction == LaneDirection.Backward ? LaneDirection.Forward : l.Direction;
                reversed.Add(l);
            }

            // Each carriageway's lanes, left to right along a, without the pavement it had on the side of the other (#1108,
            // #1115): a one-way street is given pavements on both sides, and merged they ran along the central reserve,
            // pavement, reserve, pavement, a street 5 m wider than the same avenue where it is one way, and grey slabs between.
            List<OsmLane> left = WithoutInnerPavement(bOnLeft ? reversed : new List<OsmLane>(pA.Lanes), atEnd: true);
            List<OsmLane> right = WithoutInnerPavement(bOnLeft ? new List<OsmLane>(pA.Lanes) : reversed, atEnd: false);
            float median = Math.Max(0.8f, Math.Min(20f, gap - (Width(left) + Width(right)) * 0.5f));
            var middle = new OsmLane(LaneType.Median, LaneDirection.Both, median, median >= 2f ? Surface.Grass : Surface.Concrete);
            merged.Lanes.AddRange(left);
            merged.Lanes.Add(middle);
            merged.Lanes.AddRange(right);

            merged.SpeedLimit = Math.Max(pA.SpeedLimit, pB.SpeedLimit);
            merged.Tram = pA.Tram || pB.Tram;
            merged.TramGaugeMm = pA.Tram ? TrackGauges.Or(pA.TramGaugeMm, pB.TramGaugeMm) : pB.TramGaugeMm;   // #1260, #1275
            merged.TramCentralRail = pA.TramCentralRail || pB.TramCentralRail; // #1283: a guide rail on either carriageway
            merged.PlacementOffset = 0f;
            a.Profile = merged;

            // The middle line: each of a's nodes moves half way to b; one where a street or railway crosses
            // both carriageways to the middle of its two crossings, so it stays straight (issue #1115).
            Vector2[] lb = pb.ToArray();
            var moved = new Dictionary<long, Vector2>();
            foreach (long n in a.Nodes)
            {
                if (moved.ContainsKey(n) || !positions.TryGetValue(n, out Vector2 p)) continue;
                moved[n] = CrossesToB(n, a, b, positions, waysAt, out Vector2 onB) ? (p + onB) * 0.5f : (p + ClosestOnPolyline(p, lb)) * 0.5f;
            }

            foreach (KeyValuePair<long, Vector2> m in moved) positions[m.Key] = m.Value;

            // Where other streets met b, they meet the merged street at the same place along it.
            foreach (long n in b.Nodes)
            {
                if (remap.ContainsKey(n) || a.Nodes.Contains(n) || !positions.TryGetValue(n, out Vector2 p)) continue;
                if (!waysAt.TryGetValue(n, out List<Way> at) || at.Count < 2) continue; // only b: nothing to join
                // Where the pair ends at a node the other pair moved onto it, the two already meet (issue #1107): no cycle.
                long to = Follow(remap, JoinOnMerged(n, p, a, b, at, positions, waysAt));
                if (to != n) remap[n] = to;
            }
        }

        /// <summary>
        /// Whether a street or railway through a's node <paramref name="n"/> goes on to b next (it crosses both
        /// carriageways there), and where it meets b: the lowest such node id, so the result depends only on the data.
        /// </summary>
        static bool CrossesToB(long n, Way a, Way b, Dictionary<long, Vector2> positions, Dictionary<long, List<Way>> waysAt, out Vector2 onB)
        {
            onB = default;
            if (!waysAt.TryGetValue(n, out List<Way> at)) return false;
            long best = 0;
            float reachSq = (DualCarriagewayGap + MinPiece) * (DualCarriagewayGap + MinPiece);
            foreach (Way w in at)
            {
                if (w == a || w == b) continue;
                for (int k = 0; k < w.Nodes.Count; k++)
                {
                    if (w.Nodes[k] != n) continue;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int j = k + s;
                        if (j < 0 || j >= w.Nodes.Count || !b.Nodes.Contains(w.Nodes[j]) || !positions.TryGetValue(w.Nodes[j], out Vector2 q)) continue;
                        if (Vector2.DistanceSquared(positions[n], q) > reachSq || (best != 0 && w.Nodes[j] >= best)) continue;
                        best = w.Nodes[j];
                        onB = q;
                    }
                }
            }

            return best != 0;
        }

        /// <summary>The most a node of b may lie from a node of the merged street along it and join it, metres.</summary>
        const float JoinAlong = 2f;

        /// <summary>
        /// Where a street that met the dropped carriageway <paramref name="b"/> at
        /// node <paramref name="n"/> meets the merged street <paramref name="a"/>
        /// (issue #566): a street crossing both carriageways at its junction on
        /// a; else the merged street's node at the same place along it (within
        /// <see cref="JoinAlong"/>, or a junction or an end within
        /// <see cref="MinPiece"/>, which would be merged anyway); else n itself,
        /// moved onto the merged line and made one of its nodes. Ties go to the
        /// lower node id, so the result depends only on the data.
        /// </summary>
        static long JoinOnMerged(long n, Vector2 p, Way a, Way b, List<Way> at, Dictionary<long, Vector2> positions, Dictionary<long, List<Way>> waysAt)
        {
            // A street crossing both carriageways: from its junction on a straight to n.
            long crossing = 0;
            float crossingSq = (DualCarriagewayGap + MinPiece) * (DualCarriagewayGap + MinPiece);
            foreach (Way w in at)
            {
                if (w == a || w == b) continue;
                for (int k = 0; k < w.Nodes.Count; k++)
                {
                    if (w.Nodes[k] != n) continue;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int j = k + s;
                        if (j < 0 || j >= w.Nodes.Count || !a.Nodes.Contains(w.Nodes[j]) || !positions.TryGetValue(w.Nodes[j], out Vector2 q)) continue;
                        float d = Vector2.DistanceSquared(p, q);
                        if (d < crossingSq || (d == crossingSq && w.Nodes[j] < crossing))
                        {
                            crossingSq = d;
                            crossing = w.Nodes[j];
                        }
                    }
                }
            }

            if (crossing != 0) return crossing;

            // A railway crossing b here crosses the merged street where its track meets the middle line, not at the
            // nearest node of a, so the track stays straight (issue #1115: a level crossing pulled metres aside).
            if (RailCrossing(n, a, at, positions, out int railPiece, out Vector2 railAt))
            {
                foreach (long m in new[] { a.Nodes[railPiece - 1], a.Nodes[railPiece] })
                {
                    if (Vector2.DistanceSquared(positions[m], railAt) <= 0.25f) return m;
                }

                a.Nodes.Insert(railPiece, n);
                positions[n] = railAt;
                at.Add(a);
                return n;
            }

            // The nearest point of the merged line (ties: the earlier piece of it).
            int piece = -1;
            float t = 0f, bestSq = float.MaxValue;
            Vector2 onLine = p;
            for (int i = 1; i < a.Nodes.Count; i++)
            {
                if (!positions.TryGetValue(a.Nodes[i - 1], out Vector2 s0) || !positions.TryGetValue(a.Nodes[i], out Vector2 s1)) continue;
                Vector2 ab = s1 - s0;
                float u = ab.LengthSquared() > 1e-9f ? Math.Max(0f, Math.Min(1f, Vector2.Dot(p - s0, ab) / ab.LengthSquared())) : 0f;
                Vector2 q = s0 + ab * u;
                float d = Vector2.DistanceSquared(p, q);
                if (d < bestSq)
                {
                    bestSq = d;
                    piece = i;
                    t = u;
                    onLine = q;
                }
            }

            if (piece < 0) return n;
            long before = a.Nodes[piece - 1], after = a.Nodes[piece];
            if (piece == 1 && t <= 0f) return before;                      // beyond its start: its end
            if (piece == a.Nodes.Count - 1 && t >= 1f) return after;       // beyond its end
            long near = 0;
            float nearSq = float.MaxValue;
            foreach (long m in new[] { before, after })
            {
                float d = Vector2.DistanceSquared(positions[m], onLine);
                if (d < nearSq || (d == nearSq && m < near))
                {
                    nearSq = d;
                    near = m;
                }
            }

            bool junction = near == a.Nodes[0] || near == a.Nodes[a.Nodes.Count - 1] || (waysAt.TryGetValue(near, out List<Way> there) && there.Count >= 2);
            float reach = junction ? MinPiece : JoinAlong;
            if (nearSq <= reach * reach) return near;

            // A junction of its own on the merged street, where the street met b.
            a.Nodes.Insert(piece, n);
            positions[n] = onLine;
            at.Add(a);
            return n;
        }

        /// <summary>
        /// Where a node moved onto a merged street ends up, through every move made since
        /// (issue #1107). Two pairs of carriageways that OSM splits at different places each
        /// move the other's end onto their own; followed once each, those moves swapped the two
        /// ends and left the merged streets apart, overlapping where they should have met.
        /// </summary>
        static long Follow(Dictionary<long, long> remap, long n)
        {
            long at = n;
            for (int steps = 0; steps <= remap.Count && remap.TryGetValue(at, out long to); steps++) at = to;
            return at;
        }

        /// <summary>
        /// Whether a railway meets <paramref name="one"/> at a node (a level crossing) but neither meets nor
        /// crosses <paramref name="other"/> (issue #1115): merged, the level crossing would be pulled metres
        /// off the track onto the middle line, and the track bent there.
        /// </summary>
        static bool RailCrossesOne(Way one, Way other, Dictionary<long, Vector2> positions, Dictionary<long, List<Way>> waysAt)
        {
            foreach (long n in one.Nodes)
            {
                if (!waysAt.TryGetValue(n, out List<Way> at)) continue;
                foreach (Way rail in at)
                {
                    if (rail.Profile?.Rail == null) continue;
                    bool meets = false;
                    foreach (long m in rail.Nodes)
                    {
                        if (!other.Nodes.Contains(m)) continue;
                        meets = true;
                        break;
                    }

                    if (!meets && !LinesCross(rail, other, positions)) return true;
                }
            }

            return false;
        }

        static bool LinesCross(Way x, Way y, Dictionary<long, Vector2> positions)
        {
            for (int i = 1; i < x.Nodes.Count; i++)
            {
                if (!positions.TryGetValue(x.Nodes[i - 1], out Vector2 p0) || !positions.TryGetValue(x.Nodes[i], out Vector2 p1)) continue;
                for (int j = 1; j < y.Nodes.Count; j++)
                {
                    if (!positions.TryGetValue(y.Nodes[j - 1], out Vector2 q0) || !positions.TryGetValue(y.Nodes[j], out Vector2 q1)) continue;
                    if (Crosses(p0, p1, q0, q1)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Where a railway through <paramref name="n"/> (on the dropped carriageway) crosses the merged street a,
        /// nearest n along its track and within <see cref="DualCarriagewayGap"/> of it: the piece of a it crosses
        /// (index of its end node) and the point. The first railway through n, in order.
        /// </summary>
        static bool RailCrossing(long n, Way a, List<Way> at, Dictionary<long, Vector2> positions, out int piece, out Vector2 point)
        {
            piece = -1;
            point = default;
            Vector2 p = positions[n];
            float bestSq = DualCarriagewayGap * DualCarriagewayGap;
            foreach (Way w in at)
            {
                if (w.Profile?.Rail == null || !w.Nodes.Contains(n)) continue;
                for (int k = 1; k < w.Nodes.Count; k++)
                {
                    if (!positions.TryGetValue(w.Nodes[k - 1], out Vector2 r0) || !positions.TryGetValue(w.Nodes[k], out Vector2 r1)) continue;
                    for (int i = 1; i < a.Nodes.Count; i++)
                    {
                        if (!positions.TryGetValue(a.Nodes[i - 1], out Vector2 s0) || !positions.TryGetValue(a.Nodes[i], out Vector2 s1)) continue;
                        Vector2 r = r1 - r0, e = s1 - s0;
                        float d = Cross(r, e);
                        if (Math.Abs(d) < 1e-9f) continue;
                        float t = Cross(s0 - r0, e) / d, u = Cross(s0 - r0, r) / d;
                        if (t < 0f || t > 1f || u < 0f || u > 1f) continue;
                        Vector2 x = r0 + r * t;
                        float sq = Vector2.DistanceSquared(x, p);
                        if (sq >= bestSq) continue;
                        bestSq = sq;
                        piece = i;
                        point = x;
                    }
                }

                if (piece > 0) return true;
            }

            return false;
        }

        static Vector2 ClosestOnPolyline(Vector2 p, Vector2[] line)
        {
            Vector2 best = line[0];
            float bestSq = float.MaxValue;
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 a = line[i - 1], ab = line[i] - a;
                float t = ab.LengthSquared() > 1e-9f ? Math.Max(0f, Math.Min(1f, Vector2.Dot(p - a, ab) / ab.LengthSquared())) : 0f;
                Vector2 q = a + ab * t;
                float d = Vector2.DistanceSquared(p, q);
                if (d < bestSq)
                {
                    bestSq = d;
                    best = q;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- placement

        /// <summary>
        /// A street's line moved <paramref name="offset"/> metres to its right
        /// (<see cref="OsmStreetProfile.PlacementOffset"/>), its two ends left
        /// where they are so it still meets the streets at its junctions.
        /// </summary>
        public static Vector2[] Offset(Vector2[] line, float offset)
        {
            if (line == null || line.Length < 3 || Math.Abs(offset) < 0.05f) return line;
            var moved = (Vector2[])line.Clone();
            for (int i = 1; i < line.Length - 1; i++)
            {
                Vector2 d = line[i + 1] - line[i - 1];
                if (d.LengthSquared() < 1e-9f) continue;
                d = Vector2.Normalize(d);
                moved[i] = line[i] + new Vector2(d.Y, -d.X) * offset;
            }

            return moved;
        }

        // ---------------------------------------------------------------- curves (issue #1123)

        /// <summary>
        /// Each piece's tightest radius read over a length of its street (<see cref="ImportCurves.RoadRadius"/>):
        /// the OSM line of the piece's whole street between two junctions (the pieces of one
        /// <see cref="OsmStreetPiece.Edge"/> that lie next to each other in the list, in their order),
        /// so a piece of one short OSM stretch reads the curve its street makes, not the kink at its
        /// ends. Infinity for a straight street; railways are read too, but the import uses roads' only.
        /// </summary>
        public static float[] RoadRadii(IReadOnlyList<OsmStreetPiece> pieces)
        {
            var radii = new float[pieces?.Count ?? 0];
            var line = new List<Vector2>();
            int start = 0;
            while (start < radii.Length)
            {
                int end = start + 1;
                while (end < radii.Length && pieces[end].Edge == pieces[start].Edge && pieces[end].Index == pieces[end - 1].Index + 1) end++;

                // The street's line from its pieces' points, each joint once, measured from the first piece's start.
                line.Clear();
                for (int i = start; i < end; i++)
                {
                    Vector2[] points = pieces[i].Points;
                    if (points == null || points.Length < 2)
                    {
                        points = new[] { pieces[i].A, pieces[i].D };
                    }

                    for (int k = line.Count == 0 ? 0 : 1; k < points.Length; k++) line.Add(points[k]);
                }

                float offset = pieces[start].StartAlong;
                for (int i = start; i < end; i++)
                {
                    radii[i] = ImportCurves.RoadRadius(line, pieces[i].StartAlong - offset, pieces[i].EndAlong - offset);
                }

                start = end;
            }

            return radii;
        }

        /// <summary>
        /// A copy of a street's profile signed at <paramref name="speedLimit"/> m/s (issue #1123: a curve
        /// tighter than the street's class allows at its limit), each lane's own limit kept no higher.
        /// </summary>
        public static OsmStreetProfile WithSpeedLimit(OsmStreetProfile profile, float speedLimit)
        {
            OsmStreetProfile slower = Copy(profile);
            slower.SpeedLimit = speedLimit;
            slower.LaneControl = profile.LaneControl;
            for (int i = 0; i < slower.Lanes.Count; i++)
            {
                OsmLane lane = slower.Lanes[i];
                if (lane.SpeedLimit <= speedLimit) continue;
                lane.SpeedLimit = speedLimit;
                slower.Lanes[i] = lane;
            }

            return slower;
        }

        // ---------------------------------------------------------------- helpers

        static List<Vector2> Points(Way way, Dictionary<long, Vector2> positions)
        {
            var points = new List<Vector2>(way.Nodes.Count);
            foreach (long n in way.Nodes)
            {
                if (positions.TryGetValue(n, out Vector2 p)) points.Add(p);
            }

            return points;
        }

        static Vector2 Mid(List<Vector2> points)
        {
            Vector2 sum = Vector2.Zero;
            foreach (Vector2 p in points) sum += p;
            return sum / points.Count;
        }

        static bool BoxesMeet(List<Vector2> a, Vector2[] b, float reach)
        {
            Box(a, out Vector2 amin, out Vector2 amax);
            Box(b, out Vector2 bmin, out Vector2 bmax);
            return amin.X - reach <= bmax.X && bmin.X - reach <= amax.X && amin.Y - reach <= bmax.Y && bmin.Y - reach <= amax.Y;
        }

        static void Box(IEnumerable<Vector2> points, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue);
            max = new Vector2(float.MinValue);
            foreach (Vector2 p in points)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        /// <summary>
        /// A carriageway's lanes without the pavements on its side towards the other carriageway of a merged pair
        /// (<paramref name="atEnd"/>: the last lanes, else the first; #1108, #1115).
        /// A carriageway with nothing but pavements keeps them.
        /// </summary>
        static List<OsmLane> WithoutInnerPavement(List<OsmLane> lanes, bool atEnd)
        {
            int count = 0;
            for (int k = 0; k < lanes.Count; k++)
            {
                OsmLane lane = lanes[atEnd ? lanes.Count - 1 - k : k];
                if (lane.Type != LaneType.Sidewalk) break;
                count++;
            }

            if (count == 0 || count == lanes.Count) return lanes;
            var kept = new List<OsmLane>(lanes);
            kept.RemoveRange(atEnd ? lanes.Count - count : 0, count);
            return kept;
        }

        static float Width(List<OsmLane> lanes)
        {
            float width = 0f;
            foreach (OsmLane lane in lanes) width += lane.Width;
            return width;
        }

        // ---------------------------------------------------------------- two-way stubs one way only

        /// <summary>Two-way motorway and trunk ways made one-way because no road could bring traffic into one of their ways (#1238).</summary>
        public int OneWayStubs;

        /// <summary>
        /// A two-way motorway or trunk way that ends where other roads meet, none of which brings traffic to that node (or takes it
        /// away), is one-way, with all its lanes the way that can be driven (#1238, Ashford: the A28's two-way stub between the bridge
        /// road and the dual carriageway, which only leaves that node; its lane the other way had no turn into it, and its two-way end
        /// drew loose slabs). Nothing where both ways could be driven, or where neither could.
        /// </summary>
        void MakeStubsOneWay(List<Way> ways)
        {
            var arrive = new Dictionary<long, int>();
            var leave = new Dictionary<long, int>();
            foreach (Way way in ways)
            {
                Ways(way.Profile, out bool forward, out bool backward);
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    bool first = i == 0, last = i == way.Nodes.Count - 1;
                    if (forward && !first || backward && !last) Add(arrive, way.Nodes[i]);
                    if (forward && !last || backward && !first) Add(leave, way.Nodes[i]);
                }
            }

            foreach (Way way in ways)
            {
                OsmStreetProfile p = way.Profile;
                if (p.Rail != null || !KeptAsCarriageways(p.Class) || way.Nodes.Count < 2 || way.Nodes[0] == way.Nodes[way.Nodes.Count - 1]) continue;
                Ways(p, out bool forward, out bool backward);
                if (!forward || !backward || HasBoth(p)) continue;
                // Counted without this way's own lanes at each end: it brings to its last node forwards and takes away backwards.
                long start = way.Nodes[0], end = way.Nodes[way.Nodes.Count - 1];
                int inAtStart = Of(arrive, start) - 1, outAtStart = Of(leave, start) - 1, inAtEnd = Of(arrive, end) - 1, outAtEnd = Of(leave, end) - 1;
                bool startMet = inAtStart + outAtStart > 0, endMet = inAtEnd + outAtEnd > 0;
                // Forwards is driven from the start, where something must arrive, to the end, where something must leave.
                bool forwardDead = startMet && inAtStart == 0 || endMet && outAtEnd == 0;
                bool backwardDead = endMet && inAtEnd == 0 || startMet && outAtStart == 0;
                if (forwardDead == backwardDead) continue;
                LaneDirection kept = forwardDead ? LaneDirection.Backward : LaneDirection.Forward;
                OsmStreetProfile one = Copy(p);
                for (int i = 0; i < one.Lanes.Count; i++)
                {
                    OsmLane lane = one.Lanes[i];
                    if (lane.Direction == LaneDirection.Both || !lane.Type.IsForMovingVehicles() || lane.Type == LaneType.Biking) continue;
                    lane.Direction = kept;
                    one.Lanes[i] = lane;
                }

                way.Profile = one;
                OneWayStubs++;
            }

            static void Add(Dictionary<long, int> counts, long node) => counts[node] = Of(counts, node) + 1;
            static int Of(Dictionary<long, int> counts, long node) => counts.TryGetValue(node, out int n) ? n : 0;

            static void Ways(OsmStreetProfile p, out bool forward, out bool backward)
            {
                forward = backward = false;
                if (p.Rail != null) return;
                foreach (OsmLane lane in p.Lanes)
                {
                    if (!lane.Type.IsForMovingVehicles() || lane.Type == LaneType.Biking) continue;
                    forward |= lane.Direction == LaneDirection.Forward || lane.Direction == LaneDirection.Both;
                    backward |= lane.Direction == LaneDirection.Backward || lane.Direction == LaneDirection.Both;
                }
            }

            static bool HasBoth(OsmStreetProfile p)
            {
                foreach (OsmLane lane in p.Lanes)
                {
                    if (lane.Type.IsForMovingVehicles() && lane.Direction == LaneDirection.Both) return true;
                }

                return false;
            }
        }

        static OsmStreetProfile Copy(OsmStreetProfile p)
        {
            var c = new OsmStreetProfile
            {
                Highway = p.Highway, Class = p.Class, SpeedLimit = p.SpeedLimit, Bridge = p.Bridge, Tunnel = p.Tunnel, Movable = p.Movable,
                Layer = p.Layer, Name = p.Name, LeftHandTraffic = p.LeftHandTraffic, Rail = p.Rail, Tram = p.Tram, TramAgainst = p.TramAgainst, TramWith = p.TramWith, TramGaugeMm = p.TramGaugeMm, TramCentralRail = p.TramCentralRail, PlacementOffset = p.PlacementOffset,
                ServiceTrack = p.ServiceTrack, Viaduct = p.Viaduct, TrackDirection = p.TrackDirection, TrackSurface = p.TrackSurface,
            };
            c.Lanes.AddRange(p.Lanes);
            return c;
        }
    }
}
