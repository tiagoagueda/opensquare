using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;
using TrafficNet = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficLane = OpenSquare.Core.Traffic.Lane;
using TrafficTurn = OpenSquare.Core.Traffic.Turn;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.UI
{
    /// <summary>
    /// The junction pass's routes between the motorway's exits and entries (#1188), and where each failed one breaks
    /// and why (#1240). For each pair a breadth-first search over the traffic lanes from every lane leaving the exit:
    /// when it reaches a lane arriving at the entry, the pathfinder is asked for that route, and again without its
    /// hierarchy when it finds none (the pathfinder's fault). When it reaches none, the network is cut: OSM's way
    /// between the two is walked, piece by piece, to the first piece the reached lanes do not follow, and the cause
    /// there named (<see cref="RouteBreaks"/>). Writes breaks.tsv and segments.tsv. The logic is Unity-free
    /// (<see cref="OsmRoadGraph"/>, <see cref="DirectedGraph.ReachFrom"/>, <see cref="RouteBreaks"/>); this reads the lanes.
    /// </summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>How far from an OSM piece's line game lanes may lie and still run along it, metres: the outer lane of a wide carriageway.</summary>
        const float AlongOsm = 9f;

        /// <summary>The least cosine between a lane's heading and an OSM piece's for the lane to run its way (about 45 degrees).</summary>
        const float AlongOsmDot = 0.7f;

        /// <summary>Game lanes are sampled for the OSM walk about this often, metres.</summary>
        const float LanePointStep = 10f;

        /// <summary>
        /// The sampled exits and entries (the game's node and where it is), for the drive pass (#1240,
        /// <c>NetworkAudit.Drive.cs</c>): filled by the route pass, empty when there was none.
        /// </summary>
        readonly List<(int node, float3 at)> m_ExitSamples = new List<(int node, float3 at)>();

        /// <summary>The routes the route pass asked for that OSM joins: the lanes each started and ended on, whether it was found, and its break; for the drive pass.</summary>
        readonly List<DriveRouteSample> m_RouteSamples = new List<DriveRouteSample>();

        // The route pass's own view: the lanes as a graph, lane points to match OSM's pieces with, OSM's pieces.
        DirectedGraph m_LaneGraph;
        AuditPointGrid m_LanePoints;
        List<int>[] m_LanesInto; // traffic lanes arriving at each intersection
        int[] m_RoadLaneOf; // lane-network lane of each traffic lane
        int[][] m_EdgeLanes; // traffic lanes along each OSM graph edge, found when first walked

        /// <summary>The traffic lanes cars may use as one graph: car turns, and the lane changes the pathfinder allows.</summary>
        IEnumerator BuildLaneGraph()
        {
            int count = m_Traffic.Lanes.Count;
            var from = new List<int>(count * 2);
            var to = new List<int>(count * 2);
            m_LanesInto = new List<int>[m_JLanes.Junctions.Length];
            m_LanePoints = new AuditPointGrid(20f);
            for (int i = 0; i < count; i++)
            {
                if (OutOfTime()) yield return null;
                TrafficLane lane = m_Traffic.Lanes[i];
                if (!TrafficNet.Allows(lane, TravelMode.Car)) continue;
                if (lane.To >= 0 && lane.To < m_LanesInto.Length) (m_LanesInto[lane.To] ??= new List<int>(4)).Add(i);
                IReadOnlyList<int> turns = lane.TurnsAtEnd;
                for (int k = 0; k < turns.Count; k++)
                {
                    TrafficTurn turn = m_Traffic.Turns[turns[k]];
                    if (turn.FromLane != i || !turn.FromLaneEnd || !turn.ToLaneStart || turn.IsWalking || !m_Traffic.Allows(turn, TravelMode.Car)) continue;
                    from.Add(i);
                    to.Add(turn.ToLane);
                }

                if (m_Traffic.HasLaneChanges)
                {
                    if (m_Traffic.MayChange(i, lane.LeftLane, TravelMode.Car))
                    {
                        from.Add(i);
                        to.Add(lane.LeftLane);
                    }

                    if (m_Traffic.MayChange(i, lane.RightLane, TravelMode.Car))
                    {
                        from.Add(i);
                        to.Add(lane.RightLane);
                    }
                }

                float length = lane.Length;
                if (!(length > 0.1f)) continue;
                int steps = Math.Max(1, (int)math.ceil(length / LanePointStep));
                for (int s = 0; s <= steps; s++)
                {
                    float along = math.min(length, s * length / steps);
                    float3 p = lane.Path.PointAt(along);
                    float3 h = lane.Path.DirectionAt(along);
                    m_LanePoints.Add(p.x, p.z, h.x, h.z, i);
                }
            }

            m_LaneGraph = new DirectedGraph(count, from, to);
        }

        /// <summary>
        /// For each OSM piece, the import's reason for refusing it (the road editor's problem), null when it was built;
        /// and whether nothing of it was built (<paramref name="unbuilt"/>: refused whole, not built in part, not a duplicate of a road there; #1248).
        /// </summary>
        static string[] RefusalsOf(IReadOnlyList<OsmStreetPiece> pieces, out bool[] unbuilt)
        {
            var reasons = new string[pieces.Count];
            unbuilt = new bool[pieces.Count];
            CityImportRecord record = CityImport.Last;
            if (record == null || record.Refusals.Count == 0) return reasons;
            var byWay = new Dictionary<long, List<int>>();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!byWay.TryGetValue(pieces[i].WayId, out List<int> list)) byWay[pieces[i].WayId] = list = new List<int>(2);
                list.Add(i);
            }

            foreach (Commands.StreetRefusal r in record.Refusals)
            {
                if (!byWay.TryGetValue(r.WayId, out List<int> list)) continue;
                string reason = r.First != RoadPlan.Problem.None ? r.First.ToString() : r.Last.ToString();
                foreach (int i in list)
                {
                    OsmStreetPiece p = pieces[i];
                    bool same = Near(p.A.X, p.A.Y, r.AX, r.AZ) && Near(p.D.X, p.D.Y, r.DX, r.DZ);
                    bool swapped = Near(p.A.X, p.A.Y, r.DX, r.DZ) && Near(p.D.X, p.D.Y, r.AX, r.AZ);
                    if ((same || swapped) && reasons[i] == null)
                    {
                        reasons[i] = reason;
                        unbuilt[i] = !r.Partial && reason != nameof(RoadPlan.Problem.Duplicate);
                        break;
                    }
                }
            }

            return reasons;
        }

        static bool Near(float ax, float az, float bx, float bz) => (ax - bx) * (ax - bx) + (az - bz) * (az - bz) <= 2.25f;

        /// <summary>A point of an OSM piece's curve and its heading there, as driven along <paramref name="ahead"/> (A to D) or back.</summary>
        static void PieceAt(OsmStreetPiece p, float t, bool ahead, out float x, out float z, out float hx, out float hz)
        {
            float u = 1f - t;
            float b0 = u * u * u, b1 = 3f * u * u * t, b2 = 3f * u * t * t, b3 = t * t * t;
            x = b0 * p.A.X + b1 * p.B.X + b2 * p.C.X + b3 * p.D.X;
            z = b0 * p.A.Y + b1 * p.B.Y + b2 * p.C.Y + b3 * p.D.Y;
            float d0 = 3f * u * u, d1 = 6f * u * t, d2 = 3f * t * t;
            hx = d0 * (p.B.X - p.A.X) + d1 * (p.C.X - p.B.X) + d2 * (p.D.X - p.C.X);
            hz = d0 * (p.B.Y - p.A.Y) + d1 * (p.C.Y - p.B.Y) + d2 * (p.D.Y - p.C.Y);
            if (hx * hx + hz * hz < 1e-8f)
            {
                hx = p.D.X - p.A.X;
                hz = p.D.Y - p.A.Y;
            }

            if (!ahead)
            {
                hx = -hx;
                hz = -hz;
            }
        }

        /// <summary>Where an OSM piece is sampled to tell whether game lanes run along it, and whether the route reached them.</summary>
        static readonly float[] CarriedAt = { 0.25f, 0.5f, 0.75f };

        static readonly float[] ReachedAt = { 0.5f, 0.75f, 0.9f };

        /// <summary>
        /// Routes between every pair of a sample of the motorway's exits and entries (where a motorway or trunk road's
        /// slip road meets another road, or the map's edge, in OSM): none where OSM joins them, and detours; and for
        /// each failed one, whose fault it is and where it breaks.
        /// </summary>
        IEnumerator SampleRoutes()
        {
            m_ExitSamples.Clear();
            m_RouteSamples.Clear();
            int wanted = SampleCap();
            IReadOnlyList<OsmStreetPiece> pieces = CityImport.Last?.OsmPieces;
            if (wanted < 2 || pieces == null)
            {
                m_JunctionText.AppendLine(wanted < 2 ? "Exits and entries: no sample asked for" : "Exits and entries: no OSM pieces (no city import in this game), no sample");
                yield break;
            }

            // OSM's roads, by its one-way rules, with the pieces the import refused marked.
            string[] refusals = RefusalsOf(pieces, out bool[] unbuilt);
            // Joined as near as the import joins them: at more, a bridge's node joined one under it and routes ended in the air (#1238).
            var osm = new OsmRoadGraph(ImportStreetsCommand.JoinRadius);
            var pieceOf = new List<int>(pieces.Count); // OSM graph piece -> import piece
            for (int i = 0; i < pieces.Count; i++)
            {
                OsmStreetPiece piece = pieces[i];
                OsmStreetProfile p = piece.Profile;
                if (p == null || p.Rail != null || p.Class == RoadClass.Footway) continue;
                bool forward = false, backward = false;
                foreach (OsmLane lane in p.Lanes)
                {
                    if (lane.Type != LaneType.Driving) continue;
                    forward |= lane.Direction != LaneDirection.Backward;
                    backward |= lane.Direction != LaneDirection.Forward;
                }

                if (!forward && !backward) continue;
                osm.Add(piece.A.X, piece.A.Y, piece.D.X, piece.D.Y, forward, backward, IsMotorwayLink(p.Highway), refusals[i] != null, piece.WayId,
                    LaneNetworkBuilder.NoTurningRound(p.Class));
                pieceOf.Add(i);
                if (OutOfTime()) yield return null;
            }

            MapDefinition d = m_Map.Definition;
            List<int> ends = osm.ExitsAndEntries(d.Min.x, d.Min.y, d.Max.x, d.Max.y, MapEdge);

            // The game's junction at each, with the car lanes leaving and arriving there.
            var junctionAt = new Dictionary<long, List<int>>();
            for (int j = 0; j < m_JLanes.Junctions.Length; j++)
            {
                float3 p = m_JLanes.Junctions[j].Position;
                long key = JunctionSquare((long)math.floor(p.x / 50f), (long)math.floor(p.z / 50f));
                if (!junctionAt.TryGetValue(key, out List<int> list)) junctionAt[key] = list = new List<int>(2);
                list.Add(j);
            }

            var points = new List<(int osm, int junction)>();
            var seen = new HashSet<int>();
            foreach (int k in JunctionRoutes.Spread(ends.Count, wanted * 2))
            {
                if (points.Count >= wanted) break;
                int n = ends[k];
                int j = NearestJunction(junctionAt, osm.X(n), osm.Z(n));
                if (j >= 0 && seen.Add(j)) points.Add((n, j));
            }

            var departs = new Dictionary<int, List<int>>();
            var arrives = new Dictionary<int, List<int>>();
            foreach ((int osmNode, int j) in points)
            {
                departs[j] = new List<int>();
                arrives[j] = new List<int>();
            }

            for (int i = 0; i < m_Traffic.Lanes.Count; i++)
            {
                TrafficLane lane = m_Traffic.Lanes[i];
                if (lane.PocketOf >= 0 || !TrafficNet.Allows(lane, TravelMode.Car)) continue;
                if (departs.TryGetValue(lane.From, out List<int> leaving)) leaving.Add(i);
                if (arrives.TryGetValue(lane.To, out List<int> coming)) coming.Add(i);
            }

            points.RemoveAll(p => departs[p.junction].Count == 0 || arrives[p.junction].Count == 0);
            foreach ((int osmNode, int j) in points) m_ExitSamples.Add((NodeEntityOf(j), m_JLanes.Junctions[j].Position));
            Debug.Log(LogPrefix + $"exits and entries: {ends.Count} in OSM, {points.Count} sampled; {points.Count * (points.Count - 1)} routes at most");

            yield return BuildLaneGraph();
            m_EdgeLanes = new int[osm.EdgeCount][];
            var breaks = new RouteBreakTable();
            var attribution = new RouteAttribution();
            var segmentRoutes = new SegmentRoutes(m_SegmentCount);
            Phase("exit routes", points.Count * Math.Max(0, points.Count - 1));

            // Searches from each sampled point, kept: the pairs come in an order that spreads over the points.
            var laneReach = new Dictionary<int, int[]>();
            var osmFull = new Dictionary<int, int[]>();
            var osmBuilt = new Dictionary<int, int[]>();
            var clock = Stopwatch.StartNew();
            int tried = 0, found = 0, foundOsmNone = 0, missing = 0, missingOsmToo = 0, detours = 0;
            bool cut = false;
            var stepSegments = new List<int>();
            foreach ((int a, int b) in JunctionRoutes.PairOrder(points.Count))
            {
                if (clock.Elapsed.TotalMinutes > SampleMinutes)
                {
                    cut = true;
                    break;
                }

                m_PhaseDone = tried;
                if (OutOfTime()) yield return null;
                tried++;
                (int osmA, int ja) = points[a];
                (int osmB, int jb) = points[b];
                if (!laneReach.TryGetValue(ja, out int[] root)) laneReach[ja] = root = m_LaneGraph.ReachFrom(departs[ja]);

                // The first lane arriving at the entry the search reached, and the lane leaving the exit it was reached from.
                int end = -1;
                foreach (int lane in arrives[jb])
                {
                    if (root[lane] < 0) continue;
                    end = lane;
                    break;
                }

                Route route = null;
                RouteOutcome outcome = RouteOutcome.Network;
                if (end >= 0)
                {
                    route = FindRoute(root[end], 0f, end, m_Traffic.Lanes[end].Length);
                    if (route == null)
                    {
                        bool hierarchy = m_Finder.UseHierarchy;
                        m_Finder.UseHierarchy = false;
                        Route plain = FindRoute(root[end], 0f, end, m_Traffic.Lanes[end].Length);
                        m_Finder.UseHierarchy = hierarchy;
                        outcome = plain != null ? RouteOutcome.PathfinderHierarchy : RouteOutcome.Pathfinder;
                    }
                }

                // OSM's way, asked for every pair: a route found where OSM has none ran through a join OSM does not have (#1238).
                if (!osmFull.TryGetValue(osmA, out int[] full)) osmFull[osmA] = full = osm.Search(osmA);
                List<int> fullPath = osm.PathTo(full, osmB);
                float3 pa = m_JLanes.Junctions[ja].Position, pb = m_JLanes.Junctions[jb].Position;
                double straight = math.distance(pa.xz, pb.xz);
                var driveSample = new DriveRouteSample
                {
                    FromLane = end >= 0 ? root[end] : departs[ja][0],
                    ToLane = end >= 0 ? end : arrives[jb][0],
                    Found = route != null,
                    OsmJoins = fullPath != null,
                };
                if (route != null)
                {
                    m_RouteSamples.Add(driveSample);
                    found++;
                    if (fullPath == null) foundOsmNone++;
                    attribution.AddFound(fullPath != null);
                    stepSegments.Clear();
                    foreach (RouteStep step in route.Steps)
                    {
                        if (!m_Traffic.IsTurnTraversable(step.Traversable)) stepSegments.Add(DenseOfTrafficLane(step.Traversable));
                    }

                    segmentRoutes.AddRoute(stepSegments);
                    double metres = RouteMetres(route);
                    if (JunctionRoutes.JudgeSample(true, metres, straight, true) != null)
                    {
                        detours++;
                        JReport(JunctionRoutes.SampleDetour, AuditSeverity.Warning, NodeEntityOf(ja), pa, string.Format(CultureInfo.InvariantCulture,
                            "to the exit or entry at {0:0},{1:0} (node {2}), {3:0} m in a straight line, the route {4:0} m", pb.x, pb.z, NodeEntityOf(jb), straight, metres));
                    }

                    continue;
                }

                if (fullPath == null)
                {
                    missingOsmToo++;
                    attribution.OsmNone++;
                    continue;
                }

                missing++;
                m_RouteSamples.Add(driveSample);
                string towards = string.Format(CultureInfo.InvariantCulture, "from the exit or entry at {0:0},{1:0} (node {2}) to the one at {3:0},{4:0} (node {5}), {6:0} m in a straight line",
                    pa.x, pa.z, NodeEntityOf(ja), pb.x, pb.z, NodeEntityOf(jb), straight);
                if (end >= 0)
                {
                    attribution.Add(outcome);
                    JReport(JunctionRoutes.SampleNone, AuditSeverity.Error, NodeEntityOf(ja), pa, towards + (outcome == RouteOutcome.PathfinderHierarchy
                        ? "; the lanes join: the pathfinder found it only without its hierarchy"
                        : "; the lanes join: the pathfinder found no route, with its hierarchy or without"));
                    continue;
                }

                // The network is cut: walk OSM's way, without the refused pieces where it has one.
                if (!osmBuilt.TryGetValue(osmA, out int[] built)) osmBuilt[osmA] = built = osm.Search(osmA, skipRefused: true);
                List<int> path = osm.PathTo(built, osmB);
                bool onlyRefused = path == null;
                path ??= fullPath;
                RouteBreak at = WalkToBreak(osm, pieces, pieceOf, refusals, unbuilt, path, root, departs[ja], junctionAt, breaks, segmentRoutes);
                driveSample.Break = at;
                attribution.Add(onlyRefused ? RouteOutcome.Refused : RouteOutcome.Network, at.Cause);
                JReport(JunctionRoutes.SampleNone, AuditSeverity.Error, at.Node, new float3(at.X, m_Map.HeightAt(new float2(at.X, at.Z)), at.Z),
                    string.Format(CultureInfo.InvariantCulture, "cut here ({0}{1}): {2}", RouteBreaks.Name(at.Cause), onlyRefused ? "; OSM joins them only through refused pieces" : string.Empty, towards));
            }

            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Exits and entries: {0} in OSM, {1} sampled; {2} of {3} routes tried{4} in {5:0.0} min: {6} found ({11} of them where OSM has no way), {7} none where OSM joins them, {8} none where OSM has no way either, {9} detours over {10}x the straight line",
                ends.Count, points.Count, tried, points.Count * Math.Max(0, points.Count - 1), cut ? $" (stopped after {SampleMinutes:0} min)" : string.Empty,
                clock.Elapsed.TotalMinutes, found, missing, missingOsmToo, detours, JunctionRoutes.DetourFactor, foundOsmNone));
            m_JunctionText.AppendLine("Where the routes OSM joins fail (#1240; OSM's way edge by edge, no U-turns but at dead ends, no turn restrictions):");
            foreach (string line in attribution.Lines()) m_JunctionText.AppendLine(line);
            WriteBreaks(breaks);
            WriteSegmentRoutes(segmentRoutes);
            m_LaneGraph = null;
            m_LanePoints = null;
            m_LanesInto = null;
            m_EdgeLanes = null;
        }

        static bool IsMotorwayLink(string highway) =>
            ImportCurves.IsRamp(highway) && (highway.StartsWith("motorway", StringComparison.Ordinal) || highway.StartsWith("trunk", StringComparison.Ordinal));

        /// <summary>The dense segment of a traffic lane, -1 for none.</summary>
        int DenseOfTrafficLane(int lane)
        {
            if (m_RoadLaneOf == null || lane < 0 || lane >= m_RoadLaneOf.Length) return -1;
            int net = m_RoadLaneOf[lane];
            return net >= 0 && net < m_JLanes.Lanes.Length ? DenseSegment(m_JLanes.Lanes[net].Segment) : -1;
        }

        /// <summary>The road entity's index of a traffic lane's segment, -1 for none.</summary>
        int SegmentEntityOfTrafficLane(int lane)
        {
            int dense = DenseOfTrafficLane(lane);
            return dense >= 0 ? m_SegEntity[dense].Index : -1;
        }

        /// <summary>Traffic lanes within reach of points of an OSM piece, running its way (or the other way, <paramref name="opposite"/>).</summary>
        void LanesAlong(OsmStreetPiece piece, bool ahead, float[] at, bool opposite, List<int> into, List<int> scratch, out int carried)
        {
            into.Clear();
            carried = 0;
            foreach (float t in at)
            {
                PieceAt(piece, t, ahead, out float x, out float z, out float hx, out float hz);
                if (opposite)
                {
                    hx = -hx;
                    hz = -hz;
                }

                m_LanePoints.Near(x, z, AlongOsm, scratch, hx, hz, AlongOsmDot);
                if (scratch.Count > 0) carried++;
                foreach (int lane in scratch)
                {
                    if (!into.Contains(lane)) into.Add(lane);
                }
            }
        }

        /// <summary>
        /// Walks OSM's way for a route the lanes do not join, finds the first piece the reached lanes do not follow, names
        /// the cause there, and counts the route on that row of the table. <paramref name="root"/> is the lane search from
        /// the exit's lanes (<see cref="DirectedGraph.ReachFrom"/>).
        /// </summary>
        RouteBreak WalkToBreak(OsmRoadGraph osm, IReadOnlyList<OsmStreetPiece> pieces, List<int> pieceOf, string[] refusals, bool[] unbuilt, List<int> path, int[] root,
            List<int> departing, Dictionary<long, List<int>> junctionAt, RouteBreakTable table, SegmentRoutes segments)
        {
            var lanes = new List<int>();
            var scratch = new List<int>();
            var reached = new bool[path.Count];
            var notBuilt = new bool[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                int e = path[i];
                notBuilt[i] = unbuilt[pieceOf[osm.EdgePiece(e)]];
                if (m_EdgeLanes[e] == null)
                {
                    // The lanes along each edge are the same for every route: found once.
                    OsmStreetPiece piece = pieces[pieceOf[osm.EdgePiece(e)]];
                    LanesAlong(piece, Ahead(osm, e, piece), ReachedAt, false, lanes, scratch, out _);
                    m_EdgeLanes[e] = lanes.ToArray();
                }

                foreach (int lane in m_EdgeLanes[e]) reached[i] |= root[lane] >= 0;
            }

            int cutAt = RouteBreaks.FirstCut(reached, notBuilt);
            int edge = cutAt < 0 ? path[path.Count - 1] : path[cutAt];
            int before = cutAt > 0 ? path[cutAt - 1] : cutAt < 0 ? edge : -1;
            int node = cutAt < 0 ? osm.EdgeTo(edge) : osm.EdgeFrom(edge);
            float x = osm.X(node), z = osm.Z(node);

            // What lies there.
            OsmStreetPiece next = pieces[pieceOf[osm.EdgePiece(edge)]];
            bool ahead = Ahead(osm, edge, next);
            var nextLanes = new List<int>();
            LanesAlong(next, ahead, CarriedAt, false, nextLanes, scratch, out int carried);
            nextLanes.RemoveAll(l => root[l] >= 0); // lanes the route reached (a carriageway beside it) are not the piece's
            var opposite = new List<int>();
            LanesAlong(next, ahead, CarriedAt, true, opposite, scratch, out _);
            int j = NearestJunction(junctionAt, x, z);
            var evidence = new BreakEvidence
            {
                Carried = cutAt < 0 ? CarriedAt.Length : carried,
                Samples = CarriedAt.Length,
                Refusal = cutAt < 0 ? null : refusals[pieceOf[osm.EdgePiece(edge)]],
                Unbuilt = cutAt >= 0 && unbuilt[pieceOf[osm.EdgePiece(edge)]],
                OppositeLanes = opposite.Count > 0,
                OsmGore = osm.IsGore(node),
                OsmArms = osm.PiecesAt(node),
                GameArms = j >= 0 ? CarArms(j) : -1,
            };

            // Where the next piece's lanes start: a reached lane ending there is a join; a lane beside it turning in, a lane change lost.
            int startJunction = -1;
            foreach (int lane in nextLanes)
            {
                int from = m_Traffic.Lanes[lane].From;
                if (from < 0 || from >= m_LanesInto.Length || m_LanesInto[from] == null) continue;
                if (startJunction < 0) startJunction = from;
                foreach (int into in m_LanesInto[from])
                {
                    if (root[into] < 0) continue;
                    evidence.Joined = true;
                    startJunction = from;
                    if (SiblingTurnsInto(into, from, root, nextLanes)) evidence.SiblingTurns = true;
                }
            }

            // The lanes follow OSM's way to the entry and still reach no lane arriving there: no cause to name.
            BreakCause cause = cutAt < 0 ? BreakCause.Unknown : RouteBreaks.Classify(evidence);
            int segmentBefore = -1, segmentAfter = nextLanes.Count > 0 ? SegmentEntityOfTrafficLane(nextLanes[0]) : -1;
            int denseCut = nextLanes.Count > 0 ? DenseOfTrafficLane(nextLanes[0]) : -1;
            if (before >= 0)
            {
                foreach (int lane in m_EdgeLanes[before])
                {
                    if (root[lane] < 0) continue;
                    segmentBefore = SegmentEntityOfTrafficLane(lane);
                    if (denseCut < 0) denseCut = DenseOfTrafficLane(lane);
                    break;
                }
            }
            else if (departing.Count > 0)
            {
                segmentBefore = SegmentEntityOfTrafficLane(departing[0]);
            }

            segments.AddCut(denseCut);
            int gameNode = startJunction >= 0 ? NodeEntityOf(startJunction) : j >= 0 ? NodeEntityOf(j) : -1;
            long wayBefore = before >= 0 ? osm.EdgeWay(before) : 0, wayAfter = osm.EdgeWay(edge);
            string highway = next.Profile != null ? next.Profile.Highway : "?";
            BreakEvidence seen = evidence;
            return table.Cut(node, cause, () => new RouteBreak
            {
                X = x,
                Z = z,
                Node = gameNode,
                SegmentBefore = segmentBefore,
                SegmentAfter = segmentAfter,
                WayBefore = wayBefore,
                WayAfter = wayAfter,
                Detail = string.Format(CultureInfo.InvariantCulture,
                    "{0}OSM's next piece {1} (way {2}): game lanes on {3} of {4} points{5}{6}; OSM {7} piece ends here{8}, the game's node {9}",
                    cutAt < 0 ? "the lanes follow OSM's way to the entry but reach no lane arriving there; " : string.Empty,
                    highway, wayAfter, seen.Carried, seen.Samples, seen.Refusal != null ? ", refused (" + seen.Refusal + ")" : string.Empty,
                    seen.OppositeLanes && seen.Carried < seen.Samples ? ", lanes the other way on it" : string.Empty,
                    seen.OsmArms, seen.OsmGore ? " (a gore)" : string.Empty,
                    seen.GameArms < 0 ? "none within " + SampleSnap.ToString("0", CultureInfo.InvariantCulture) + " m" : seen.GameArms + " car arms"),
            });
        }

        /// <summary>Whether an OSM graph edge drives its piece from A to D.</summary>
        static bool Ahead(OsmRoadGraph osm, int edge, OsmStreetPiece piece)
        {
            int from = osm.EdgeFrom(edge);
            float ax = osm.X(from) - piece.A.X, az = osm.Z(from) - piece.A.Y, dx = osm.X(from) - piece.D.X, dz = osm.Z(from) - piece.D.Y;
            return ax * ax + az * az <= dx * dx + dz * dz;
        }

        /// <summary>Arms of junction <paramref name="j"/> carrying cars.</summary>
        int CarArms(int j)
        {
            int n = 0;
            foreach (JunctionArm arm in ArmsOf(j))
            {
                if (arm.CarriesCars) n++;
            }

            return n;
        }

        /// <summary>
        /// Whether a lane beside <paramref name="reachedLane"/> (the same segment, the same way, arriving at
        /// <paramref name="junction"/>), not reached itself, has a car turn into one of <paramref name="targets"/>.
        /// </summary>
        bool SiblingTurnsInto(int reachedLane, int junction, int[] root, List<int> targets)
        {
            int segment = DenseOfTrafficLane(reachedLane);
            if (segment < 0) return false;
            foreach (int other in m_LanesInto[junction])
            {
                if (other == reachedLane || root[other] >= 0 || DenseOfTrafficLane(other) != segment) continue;
                IReadOnlyList<int> turns = m_Traffic.Lanes[other].TurnsAtEnd;
                for (int k = 0; k < turns.Count; k++)
                {
                    TrafficTurn turn = m_Traffic.Turns[turns[k]];
                    if (turn.FromLane == other && !turn.IsWalking && m_Traffic.Allows(turn, TravelMode.Car) && targets.Contains(turn.ToLane)) return true;
                }
            }

            return false;
        }

        int NearestJunction(Dictionary<long, List<int>> junctionAt, float x, float z)
        {
            long cx = (long)math.floor(x / 50f), cz = (long)math.floor(z / 50f);
            int best = -1;
            float bestD = SampleSnap * SampleSnap;
            for (long i = -1; i <= 1; i++)
            {
                for (long k = -1; k <= 1; k++)
                {
                    if (!junctionAt.TryGetValue(JunctionSquare(cx + i, cz + k), out List<int> list)) continue;
                    foreach (int j in list)
                    {
                        float3 p = m_JLanes.Junctions[j].Position;
                        float dd = math.distancesq(p.xz, new float2(x, z));
                        if (dd < bestD)
                        {
                            bestD = dd;
                            best = j;
                        }
                    }
                }
            }

            return best;
        }

        // ---------- Writing ----------

        void WriteBreaks(RouteBreakTable table)
        {
            List<RouteBreak> ranked = table.Ranked();
            try
            {
                using var tsv = new StreamWriter(Path.Combine(m_Folder, "breaks.tsv"), false, new UTF8Encoding(false), 1 << 16);
                tsv.WriteLine(RouteBreakTable.Header);
                for (int i = 0; i < ranked.Count; i++)
                {
                    ranked[i].Rank = i + 1;
                    tsv.WriteLine(RouteBreakTable.Line(i + 1, ranked[i]));
                }
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "cannot write breaks.tsv: " + e.Message);
            }

            int[] routes = table.RoutesByCause(), places = table.PlacesByCause();
            var text = new StringBuilder();
            for (int c = 0; c < RouteBreaks.Names.Length; c++)
            {
                if (places[c] == 0) continue;
                text.Append(text.Length == 0 ? string.Empty : ", ").Append(string.Format(CultureInfo.InvariantCulture, "{0} {1} ({2} routes)", places[c], RouteBreaks.Names[c], routes[c]));
            }

            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture, "Breaks in breaks.tsv: {0} places, ranked by the routes each cuts{1}{2}",
                ranked.Count, text.Length > 0 ? ": " : string.Empty, text));
        }

        void WriteSegmentRoutes(SegmentRoutes routes)
        {
            int written = 0;
            try
            {
                using var tsv = new StreamWriter(Path.Combine(m_Folder, "segments.tsv"), false, new UTF8Encoding(false), 1 << 16);
                tsv.WriteLine(SegmentRoutes.Header);
                for (int s = 0; s < routes.Count; s++)
                {
                    if (routes.Routes(s) == 0 && routes.Cut(s) == 0) continue;
                    tsv.WriteLine(SegmentRoutes.Line(m_SegEntity[s].Index, m_MidX[s], m_MidZ[s], m_SegClass[s].ToString(), SegmentIsLink(s), routes.Routes(s), routes.Cut(s)));
                    written++;
                }
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "cannot write segments.tsv: " + e.Message);
            }

            (long mainline, long link, int mainlineSegments, int linkSegments) = routes.Totals(SegmentIsLink);
            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Routes per segment in segments.tsv: {0} segments; found routes run along {1} mainline segments ({2} segment-routes) and {3} link segments ({4}); mainline or link from OSM's tag",
                written, mainlineSegments, mainline, linkSegments, link));
        }
    }
}
