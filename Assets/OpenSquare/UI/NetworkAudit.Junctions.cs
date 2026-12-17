using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using TrafficNet = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficLane = OpenSquare.Core.Traffic.Lane;
using TrafficTurn = OpenSquare.Core.Traffic.Turn;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;
using TurnKind = OpenSquare.Core.Traffic.TurnKind;

namespace OpenSquare.UI
{
    /// <summary>
    /// The audit's junction pass (#1188), with <c>-osnetauditjunctions [n]</c>: after the rest of the audit, every
    /// junction of the road network one by one. Which ways a car may go through it, a route from about a kilometre
    /// up each arm to about a kilometre down each arm it may turn into (found by the traffic's own
    /// <see cref="Pathfinder"/>), routes between a sample of the motorway's exits and entries, and two pictures of
    /// each junction. The checks are Unity-free (<see cref="JunctionCoverage"/>, <see cref="JunctionRoutes"/>,
    /// <see cref="OsmRoadGraph"/>); this reads the lanes and moves the camera. docs/ROADS.md, "The network audit".
    /// </summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>How far up and down the arms a junction's routes start and end, metres.</summary>
        const float ArmReach = 1000f;

        /// <summary>At most this many (in-arm, out-arm) pairs a junction are routed.</summary>
        const int PairsPerJunction = 16;

        /// <summary>A walk along the arms gives up after this many lanes.</summary>
        const int WalkLanes = 64;

        /// <summary>The speed the routes are found for, m/s: above any limit, so each lane's own counts.</summary>
        const float RouteSpeed = 40f;

        /// <summary>Exits and entries routed between, at most (<c>-osnetauditjunctionsample n</c>).</summary>
        const int SampleDefault = 200;

        /// <summary>The routes between exits stop after this long, minutes; summary.txt says how many were tried.</summary>
        const double SampleMinutes = 60.0;

        /// <summary>An OSM exit and the game's junction for it are at most this far apart, metres.</summary>
        const float SampleSnap = 30f;

        /// <summary>The pictures' size unless <c>-osnetauditjunctionsize WxH</c> says otherwise.</summary>
        const int JunctionShotWidth = 1280, JunctionShotHeight = 720;

        /// <summary>The low picture's pitch, degrees; the top one looks straight down.</summary>
        const float JunctionLowPitch = 30f, JunctionTopPitch = 89f;

        static bool JunctionPassWanted => DevCommandLine.Has("-osnetauditjunctions");

        StreamWriter m_JunctionTsv;
        readonly AuditTally m_JunctionTally = new AuditTally();
        readonly StringBuilder m_JunctionText = new StringBuilder();

        /// <summary>The junctions to picture, in the order of junctions.tsv: index, centre, the radius to frame, the yaw of the low picture.</summary>
        readonly List<(int index, float3 at, float radius, float yaw)> m_JunctionShots = new List<(int index, float3 at, float radius, float yaw)>();

        // The pass's view of the lanes: the road code's lane network and the traffic network built from it.
        LaneNetwork m_JLanes;
        LaneNetworkSingleton m_JSingleton;
        TrafficNet m_Traffic;
        int[] m_TrafficOf; // traffic lane of each lane-network lane, -1 for none
        Pathfinder m_Finder;

        /// <summary><c>-osnetauditjunctions n</c>: how many junctions at most (all when not given).</summary>
        static int JunctionCap()
        {
            string value = DevCommandLine.Value("-osnetauditjunctions");
            return value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : int.MaxValue;
        }

        static int SampleCap()
        {
            string value = DevCommandLine.Value("-osnetauditjunctionsample");
            return value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0 ? n : SampleDefault;
        }

        /// <summary>The pictures' size; 0 by 0 for none.</summary>
        static (int width, int height) JunctionShotSize()
        {
            string value = DevCommandLine.Value("-osnetauditjunctionsize");
            if (value != null && JunctionFraming.TryParseSize(value, out int w, out int h)) return (w, h);
            if (value != null) Debug.LogWarning(LogPrefix + $"-osnetauditjunctionsize {value}: not WxH (64 to 8192 each); {JunctionShotWidth}x{JunctionShotHeight}");
            return (JunctionShotWidth, JunctionShotHeight);
        }

        void JReport(string kind, AuditSeverity severity, int entity, float3 p, string detail, HashSet<string> kinds = null)
        {
            Report(kind, severity, entity, p.x, p.y, p.z, detail);
            m_JunctionTally.Add(kind, severity);
            kinds?.Add(kind);
        }

        IEnumerator Junctions()
        {
            var watch = Stopwatch.StartNew();
            m_JSingleton = LaneNetworkSystem.Get(m_Em);
            if (m_JSingleton == null || m_JSingleton.Network == null || m_JSingleton.Network.RoadVersion != RoadNetworkEditor.GetVersion(m_Em))
            {
                m_JSingleton = LaneNetworkSystem.Rebuild(m_Em);
                yield return null;
            }

            m_JLanes = m_JSingleton.Network;
            // The traffic's own network, built from these lanes as the traffic builds it: one intersection a junction, in order.
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(m_JLanes);
            m_Traffic = built.Network;
            m_TrafficOf = built.TrafficLane;
            m_Finder = new Pathfinder(m_Traffic);
            yield return null;

            m_JunctionTsv = new StreamWriter(Path.Combine(m_Folder, "junctions.tsv"), false, new UTF8Encoding(false), 1 << 16);
            m_JunctionTsv.WriteLine(JunctionTsv.Header);
            try
            {
                List<int> chosen = ChooseJunctions(out int candidates);
                Debug.Log(LogPrefix + $"junction pass: {chosen.Count} of {candidates} junctions");
                Phase("junctions", chosen.Count);
                int tried = 0, found = 0;
                for (int i = 0; i < chosen.Count; i++)
                {
                    m_PhaseDone = i;
                    if (OutOfTime()) yield return null;
                    (int pairs, int ok) = CheckJunction(i + 1, chosen[i]);
                    tried += pairs;
                    found += ok;
                }

                m_JunctionTsv.Flush();
                Timed("junctions", watch);
                m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "Junction pass (#1188): {0} junctions checked of {1} (3 or more arms with cars, or 2 where the class or lanes change); {2} routes asked, {3} found, in {4:0.0} min",
                    chosen.Count, candidates, tried, found, watch.Elapsed.TotalMinutes));

                watch.Restart();
                yield return SampleRoutes();
                Timed("junction sample routes", watch);
            }
            finally
            {
                m_JunctionTsv?.Dispose();
                m_JunctionTsv = null;
                m_Finder = null;
                m_Traffic = null;
                m_TrafficOf = null;
                m_JLanes = null;
                m_JSingleton = null;
                if (CityImport.Last != null) CityImport.Last.OsmPieces = null; // kept for the sample; let them go
            }

            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture, "Junction findings: {0} (kind, info, warning, error, total)", m_JunctionTally.Total));
            foreach ((string kind, int info, int warning, int error) in m_JunctionTally.Rows())
            {
                m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-36} {1,8} {2,8} {3,8} {4,9}", kind, info, warning, error, info + warning + error));
            }
        }

        // ---------- Which junctions ----------

        /// <summary>The car lanes of a lane network's lane that count: traffic lanes cars may use, one way, not a pocket.</summary>
        static bool IsCarLane(in NetLane lane) =>
            IsTraffic(lane) && (lane.Allowed & VehicleMask.Car) != 0 && lane.Direction != LaneDirection.Both && !lane.Pocket;

        /// <summary>The arm of junction <paramref name="j"/> a lane belongs to, -1 for none; <paramref name="arriving"/> for a lane coming in.</summary>
        int ArmOf(int j, in NetLane lane, bool arriving)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            int match = -1;
            for (int a = 0; a < junction.ArmCount; a++)
            {
                NetArm arm = m_JLanes.Arms[junction.ArmStart + a];
                if (arm.Segment != lane.Segment) continue;
                // A forward lane ends at its segment's end and starts at its start; a segment with both ends here has two arms.
                bool atStart = arriving == (lane.Direction == LaneDirection.Backward);
                if (arm.AtStart == atStart) return a;
                match = a;
            }

            return match;
        }

        /// <summary>The arms of a junction with their car lanes in and out.</summary>
        JunctionArm[] ArmsOf(int j)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            var arms = new JunctionArm[junction.ArmCount];
            int[] starts = m_JLanes.SegmentLaneStart;
            for (int a = 0; a < junction.ArmCount; a++)
            {
                NetArm arm = m_JLanes.Arms[junction.ArmStart + a];
                arms[a].Class = (int)arm.Class;
                int s = arm.Segment;
                if (s < 0 || s + 1 >= starts.Length) continue;
                for (int i = starts[s]; i < starts[s + 1]; i++)
                {
                    NetLane lane = m_JLanes.Lanes[i];
                    if (!IsCarLane(lane)) continue;
                    if (lane.ToJunction == j && ArmOf(j, lane, true) == a) arms[a].LanesIn++;
                    if (lane.FromJunction == j && ArmOf(j, lane, false) == a) arms[a].LanesOut++;
                }
            }

            return arms;
        }

        /// <summary>The junctions the pass checks, in map order a row of terrain tiles at a time; spread evenly over the map when capped.</summary>
        List<int> ChooseJunctions(out int candidates)
        {
            var picked = new List<int>();
            for (int j = 0; j < m_JLanes.Junctions.Length; j++)
            {
                if (JunctionCoverage.IsJunction(ArmsOf(j))) picked.Add(j);
            }

            candidates = picked.Count;
            MapDefinition d = m_Map.Definition;
            float tile = HeightTile.Size * d.CellSize;
            var keys = new long[picked.Count];
            for (int i = 0; i < picked.Count; i++)
            {
                float3 p = m_JLanes.Junctions[picked[i]].Position;
                long tx = (long)math.floor((p.x - d.Min.x) / tile), tz = (long)math.floor((p.z - d.Min.y) / tile);
                keys[i] = ((tz << 20) + ((tz & 1) == 0 ? tx : (1 << 20) - 1 - tx)) * 1_000_000L + i; // ties by junction order
            }

            int[] order = picked.ToArray();
            Array.Sort(keys, order);
            var sorted = new List<int>(order);
            int cap = JunctionCap();
            if (cap >= sorted.Count) return sorted;
            var capped = new List<int>(cap);
            foreach (int k in JunctionRoutes.Spread(sorted.Count, cap)) capped.Add(sorted[k]);
            return capped;
        }

        // ---------- One junction ----------

        int NodeEntityOf(int j)
        {
            int node = m_JLanes.Junctions[j].Node;
            return node >= 0 && node < m_JSingleton.Nodes.Length ? m_JSingleton.Nodes[node].Index : -1;
        }

        int DenseSegment(int networkSegment) =>
            networkSegment >= 0 && networkSegment < m_JSingleton.Segments.Length ? SegmentOf(m_JSingleton.Segments[networkSegment]) : -1;

        /// <summary>Checks one junction, writes its line of junctions.tsv and its findings; returns the routes asked and found.</summary>
        (int tried, int found) CheckJunction(int index, int j)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            float3 at = junction.Position;
            int entity = NodeEntityOf(j);
            JunctionArm[] arms = ArmsOf(j);
            var kinds = new HashSet<string>(StringComparer.Ordinal);

            // The car turns through it, with their arms and paths.
            var turns = new List<JunctionTurn>();
            var turnIds = new List<int>();
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = m_JLanes.Turns[t];
                if ((turn.Allowed & VehicleMask.Car) == 0 || turn.From < 0 || turn.To < 0) continue;
                NetLane from = m_JLanes.Lanes[turn.From], to = m_JLanes.Lanes[turn.To];
                if (!IsTraffic(from) || !IsTraffic(to)) continue;
                int fromArm = ArmOf(j, from.Pocket ? m_JLanes.Lanes[from.PocketParent] : from, true);
                int toArm = ArmOf(j, to, false);
                if (fromArm < 0 || toArm < 0) continue;
                var path = new float[16];
                for (int k = 0; k < 8; k++)
                {
                    float3 p = turn.Curve.Position(k / 7f);
                    path[2 * k] = p.x;
                    path[2 * k + 1] = p.z;
                }

                turns.Add(new JunctionTurn(fromArm, toArm, turn.From, turn.To, path));
                turnIds.Add(t);
            }

            JunctionCoverage coverage = JunctionCoverage.Check(arms, turns);
            foreach (JunctionFinding f in coverage.Findings) JReport(f.Kind, f.Severity, entity, at, f.Detail + "; " + JunctionText(j, arms), kinds);

            // A route for each way through.
            int tried = 0, found = 0, none = 0, detours = 0, loops = 0;
            foreach ((int fromArm, int toArm) in coverage.Pairs(PairsPerJunction))
            {
                int t = -1;
                for (int k = 0; k < turns.Count && t < 0; k++)
                {
                    if (turns[k].FromArm == fromArm && turns[k].ToArm == toArm) t = turnIds[k];
                }

                if (t < 0) continue;
                tried++;
                string verdict = RouteThrough(j, m_JLanes.Turns[t], out double metres, out double along);
                if (verdict != JunctionRoutes.None) found++;
                if (verdict == null) continue;
                if (verdict == JunctionRoutes.None) none++;
                else if (verdict == JunctionRoutes.Detour) detours++;
                else if (verdict == JunctionRoutes.Loops) loops++;
                AuditSeverity severity = verdict == JunctionRoutes.Detour ? AuditSeverity.Warning : AuditSeverity.Error;
                JReport(verdict, severity, entity, at, string.Format(CultureInfo.InvariantCulture,
                    "arm {0} to arm {1}: {2}along the arms {3:0} m; {4}", fromArm, toArm,
                    verdict == JunctionRoutes.None ? string.Empty : $"route {metres:0} m, ", along, JunctionText(j, arms)), kinds);
            }

            // What it is: the roads, and whether it stands on the ground, on a bridge or in a tunnel.
            var armText = new List<string>(arms.Length);
            for (int a = 0; a < arms.Length; a++)
            {
                NetArm arm = m_JLanes.Arms[junction.ArmStart + a];
                int s = DenseSegment(arm.Segment);
                armText.Add(JunctionTsv.Arm(s >= 0 ? m_SegPreset[s] : "?", arm.Class.ToString(), arms[a].LanesIn, arms[a].LanesOut));
            }

            m_JunctionTsv.WriteLine(JunctionTsv.Line(index, entity, at.x, at.y, at.z, armText, Structure(j), coverage.Summary(),
                JunctionTsv.Routes(tried, found, none, detours, loops), kinds));
            m_JunctionShots.Add((index, at, Extent(j), LowYaw(j, arms)));
            return (tried, found);
        }

        /// <summary>The arms in brief for a finding's detail: each arm's class and car lanes in and out.</summary>
        string JunctionText(int j, JunctionArm[] arms)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            var text = new StringBuilder("arms");
            for (int a = 0; a < arms.Length; a++)
            {
                NetArm arm = m_JLanes.Arms[junction.ArmStart + a];
                text.Append(' ').Append(a).Append(' ').Append(arm.Class).Append(' ').Append(arms[a].LanesIn).Append('+').Append(arms[a].LanesOut);
            }

            return text.ToString();
        }

        /// <summary>Ground, bridge or tunnel, from where each arm meets the node; joined by + where they differ.</summary>
        string Structure(int j)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            float3 at = junction.Position;
            float ground = m_Map.HeightAt(new float2(at.x, at.z));
            bool onGround = false, bridge = false, tunnel = false;
            for (int a = 0; a < junction.ArmCount; a++)
            {
                NetArm arm = m_JLanes.Arms[junction.ArmStart + a];
                int s = DenseSegment(arm.Segment);
                if (s < 0) continue;
                float t = arm.AtStart ? 0f : 1f;
                if (m_Seg[s].InTunnelAt(t, ground, UndergroundTunnels.TunnelFrom(m_Em, m_SegEntity[s]))) tunnel = true;
                else if (m_Seg[s].OnStructureAt(t, ground)) bridge = true;
                else onGround = true;
            }

            var parts = new List<string>(3);
            if (onGround) parts.Add("ground");
            if (bridge) parts.Add("bridge");
            if (tunnel) parts.Add("tunnel");
            return parts.Count == 0 ? "?" : string.Join("+", parts);
        }

        /// <summary>How far the junction reaches from its centre (its outline, else its lanes' ends), plus the pictures' margin.</summary>
        float Extent(int j)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            float3 at = junction.Position;
            float reach = 0f;
            for (int k = junction.OutlineStart; k < junction.OutlineStart + junction.OutlineCount && k < m_JLanes.Outlines.Length; k++)
            {
                reach = math.max(reach, math.distance(m_JLanes.Outlines[k], at.xz));
            }

            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = m_JLanes.Turns[t];
                reach = math.max(reach, math.max(math.distance(turn.Curve.A.xz, at.xz), math.distance(turn.Curve.D.xz, at.xz)));
            }

            return reach + JunctionFraming.Margin;
        }

        /// <summary>The low picture looks back at the junction from out along its busiest arm.</summary>
        float LowYaw(int j, JunctionArm[] arms)
        {
            NetJunction junction = m_JLanes.Junctions[j];
            int busiest = -1;
            for (int a = 0; a < arms.Length; a++)
            {
                if (busiest < 0 || arms[a].LanesIn + arms[a].LanesOut > arms[busiest].LanesIn + arms[busiest].LanesOut) busiest = a;
            }

            if (busiest < 0) return 0f;
            float2 direction = m_JLanes.Arms[junction.ArmStart + busiest].Direction;
            return JunctionFraming.YawLookingBack(direction.x, direction.y);
        }

        // ---------- Routes ----------

        /// <summary>The traffic lane a route may start or end on for a lane-network lane: a pocket's is the lane it widens out of.</summary>
        int TrafficLaneOf(int netLane)
        {
            if (netLane < 0 || netLane >= m_TrafficOf.Length) return -1;
            int lane = m_TrafficOf[netLane];
            if (lane < 0) return -1;
            int parent = m_Traffic.Lanes[lane].PocketOf;
            return parent >= 0 ? parent : lane;
        }

        /// <summary>The lane before (<paramref name="upstream"/>) or after one, through a car turn not at junction <paramref name="j"/>; straight on first.</summary>
        int NextLane(int lane, int j, bool upstream)
        {
            TrafficLane l = m_Traffic.Lanes[lane];
            IReadOnlyList<int> attached = upstream ? l.TurnsAtStart : l.TurnsAtEnd;
            int best = -1;
            bool bestStraight = false;
            for (int i = 0; i < attached.Count; i++)
            {
                TrafficTurn turn = m_Traffic.Turns[attached[i]];
                if (turn.Intersection == j || turn.IsWalking || !m_Traffic.Allows(turn, TravelMode.Car)) continue;
                if (upstream ? turn.ToLane != lane : turn.FromLane != lane) continue;
                int other = upstream ? turn.FromLane : turn.ToLane;
                if (other == lane) continue;
                int parent = m_Traffic.Lanes[other].PocketOf;
                if (parent >= 0) other = parent;
                bool straight = turn.Kind == TurnKind.Straight;
                if (best < 0 || (straight && !bestStraight))
                {
                    best = other;
                    bestStraight = straight;
                }
            }

            return best;
        }

        /// <summary>Metres a route drives, from where it starts on its first step to where it ends on its last.</summary>
        double RouteMetres(Route route)
        {
            if (route == null || route.Steps.Count == 0) return 0;
            double metres = 0;
            foreach (RouteStep step in route.Steps) metres += m_Traffic.LengthOf(step.Traversable);
            RouteStep last = route.Steps[route.Steps.Count - 1];
            return math.max(0.0, metres - route.StartOffset - (m_Traffic.LengthOf(last.Traversable) - route.EndOffset));
        }

        /// <summary>How many of a route's turns are at intersection <paramref name="j"/>.</summary>
        int TimesThrough(Route route, int j)
        {
            int n = 0;
            foreach (RouteStep step in route.Steps)
            {
                if (m_Traffic.IsTurnTraversable(step.Traversable) && m_Traffic.Turns[m_Traffic.TurnOf(step.Traversable)].Intersection == j) n++;
            }

            return n;
        }

        Route FindRoute(int startLane, float startAlong, int endLane, float endAlong)
        {
            try
            {
                return m_Finder.Find(TravelMode.Car, RouteSpeed, startLane, startAlong, endLane, endAlong);
            }
            catch (Exception e)
            {
                Debug.LogWarning(LogPrefix + $"route {startLane} to {endLane}: {e.GetType().Name}: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// A route from about <see cref="ArmReach"/> up the turn's arm in to about as far down its arm out, and the verdict
        /// on it (null when fine). <paramref name="along"/> is the way along the arms and through the turn.
        /// </summary>
        string RouteThrough(int j, in NetTurn turn, out double metres, out double along)
        {
            metres = along = 0;
            int into = TrafficLaneOf(turn.From), outOf = TrafficLaneOf(turn.To);
            if (into < 0 || outOf < 0) return null;
            var up = new List<int>();
            var down = new List<int>();
            float walkedUp = LaneWalk.Walk(into, ArmReach, l => m_Traffic.Lanes[l].Length, l => NextLane(l, j, true), WalkLanes, up);
            float walkedDown = LaneWalk.Walk(outOf, ArmReach, l => m_Traffic.Lanes[l].Length, l => NextLane(l, j, false), WalkLanes, down);
            int start = up[up.Count - 1], end = down[down.Count - 1];
            float startAlong = LaneWalk.StartAlong(walkedUp, m_Traffic.Lanes[start].Length, ArmReach);
            float endAlong = LaneWalk.EndAlong(walkedDown, m_Traffic.Lanes[end].Length, ArmReach);
            along = math.min(walkedUp, ArmReach) + turn.Length + math.min(walkedDown, ArmReach);
            Route route = FindRoute(start, startAlong, end, endAlong);
            metres = RouteMetres(route);
            return JunctionRoutes.Judge(route != null, metres, along, route != null ? TimesThrough(route, j) : 0);
        }

        // ---------- Routes between exits and entries ----------

        /// <summary>
        /// Routes between every pair of a sample of the motorway's exits and entries (where a motorway or trunk road's
        /// slip road meets another road, or the map's edge, in OSM): none where OSM joins them, and detours.
        /// </summary>
        IEnumerator SampleRoutes()
        {
            int wanted = SampleCap();
            IReadOnlyList<OsmStreetPiece> pieces = CityImport.Last?.OsmPieces;
            if (wanted < 2 || pieces == null)
            {
                m_JunctionText.AppendLine(wanted < 2 ? "Exits and entries: no sample asked for" : "Exits and entries: no OSM pieces (no city import in this game), no sample");
                yield break;
            }

            // OSM's roads, by its one-way rules.
            var osm = new OsmRoadGraph();
            foreach (OsmStreetPiece piece in pieces)
            {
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
                bool link = ImportCurves.IsRamp(p.Highway) && (p.Highway.StartsWith("motorway", StringComparison.Ordinal) || p.Highway.StartsWith("trunk", StringComparison.Ordinal));
                osm.Add(piece.A.X, piece.A.Y, piece.D.X, piece.D.Y, forward, backward, link);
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
            Debug.Log(LogPrefix + $"exits and entries: {ends.Count} in OSM, {points.Count} sampled; {points.Count * (points.Count - 1)} routes at most");
            Phase("exit routes", points.Count * Math.Max(0, points.Count - 1));

            var reach = new Dictionary<int, bool[]>();
            var clock = Stopwatch.StartNew();
            int tried = 0, found = 0, missing = 0, missingOsmToo = 0, detours = 0;
            bool cut = false;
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
                Route route = null;
                List<int> from = departs[ja], to = arrives[jb];
                // A route from one lane leaving the first to one arriving at the second; a few more pairs of lanes before giving up.
                for (int attempt = 0; attempt < 4 && route == null; attempt++)
                {
                    int start = from[attempt % from.Count], end = to[(attempt / 2) % to.Count];
                    if (attempt > 0 && start == from[0] && end == to[0]) continue;
                    route = FindRoute(start, 0f, end, m_Traffic.Lanes[end].Length);
                }

                float3 pa = m_JLanes.Junctions[ja].Position, pb = m_JLanes.Junctions[jb].Position;
                double straight = math.distance(pa.xz, pb.xz);
                bool osmConnects = false;
                if (route == null)
                {
                    if (!reach.TryGetValue(osmA, out bool[] r)) reach[osmA] = r = osm.Reach(osmA);
                    osmConnects = r[osmB];
                }

                double metres = RouteMetres(route);
                if (route != null) found++;
                string verdict = JunctionRoutes.JudgeSample(route != null, metres, straight, osmConnects);
                if (route == null && !osmConnects) missingOsmToo++;
                if (verdict == null) continue;
                if (verdict == JunctionRoutes.SampleNone) missing++;
                else detours++;
                JReport(verdict, verdict == JunctionRoutes.SampleNone ? AuditSeverity.Error : AuditSeverity.Warning, NodeEntityOf(ja), pa,
                    string.Format(CultureInfo.InvariantCulture, "to the exit or entry at {0:0},{1:0} (node {2}), {3:0} m in a straight line{4}",
                        pb.x, pb.z, NodeEntityOf(jb), straight, route != null ? $", the route {metres:0} m" : ", OSM joins them"));
            }

            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Exits and entries: {0} in OSM, {1} sampled; {2} of {3} routes tried{4} in {5:0.0} min: {6} found, {7} none where OSM joins them, {8} none where OSM has no way either, {9} detours over {10}x the straight line",
                ends.Count, points.Count, tried, points.Count * Math.Max(0, points.Count - 1), cut ? $" (stopped after {SampleMinutes:0} min)" : string.Empty,
                clock.Elapsed.TotalMinutes, found, missing, missingOsmToo, detours, JunctionRoutes.DetourFactor));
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

        // ---------- Pictures ----------

        /// <summary>Two pictures of each junction checked, in junctions/: straight down and from low along its busiest arm.</summary>
        IEnumerator JunctionPictures()
        {
            (int width, int height) = JunctionShotSize();
            if (m_JunctionShots.Count == 0) yield break;
            if (width == 0)
            {
                m_JunctionText.AppendLine("Junction pictures: none asked for (-osnetauditjunctionsize 0)");
                yield break;
            }

            var camera = FindAnyObjectByType<RtsCameraController>();
            if (camera == null || (Application.isBatchMode && !OffscreenShots.Active))
            {
                m_JunctionText.AppendLine("Junction pictures: none, no camera or no graphics device");
                yield break;
            }

            string folder = Path.Combine(m_Folder, "junctions");
            Directory.CreateDirectory(folder);
            float fov = Camera.main != null ? Camera.main.fieldOfView : 60f;
            Debug.Log(LogPrefix + $"junction pictures: {m_JunctionShots.Count} junctions, two each, {width}x{height}");
            Phase("junction pictures", m_JunctionShots.Count);
            var watch = Stopwatch.StartNew();
            bool photo = OpenPhotoMode(ShotHour);
            List<(VisualElement root, StyleEnum<DisplayStyle> display)> hidden = HideInterface();
            camera.Scripted = true;
            try
            {
                for (int i = 0; i < m_JunctionShots.Count; i++)
                {
                    m_PhaseDone = i;
                    (int index, float3 at, float radius, float yaw) = m_JunctionShots[i];
                    string name = JunctionFraming.Name(index, at.x, at.z);
                    float distance = JunctionFraming.DistanceFor(radius, fov);
                    camera.Pose(new CameraView { Focus = at, Yaw = 0f, Distance = distance, Tilt = JunctionTopPitch - RtsCameraMath.AutoPitch(distance) });
                    string top = Path.Combine(folder, name + "-top.png");
                    yield return Picture(top, i == 0 ? 5f : 0.6f);
                    FitPicture(top, width, height);

                    float low = distance * 1.2f;
                    camera.Pose(new CameraView { Focus = at, Yaw = yaw, Distance = low, Tilt = JunctionLowPitch - RtsCameraMath.AutoPitch(low) });
                    string side = Path.Combine(folder, name + "-low.png");
                    yield return Picture(side, 0.6f);
                    FitPicture(side, width, height);
                    if (OutOfTime()) yield return null;
                }
            }
            finally
            {
                camera.Scripted = false;
                if (photo) PhotoMode.Instance.SetOpen(false);
                foreach ((VisualElement root, StyleEnum<DisplayStyle> display) in hidden) root.style.display = display;
            }

            m_JunctionText.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Junction pictures in junctions/: {0} junctions, NNNN-<x>_<z>-top.png and -low.png, {1}x{2}, in {3:0.0} min",
                m_JunctionShots.Count, width, height, watch.Elapsed.TotalMinutes));
        }

        /// <summary>A key for a square of the junction grid (x and z square numbers in one long).</summary>
        static long JunctionSquare(long x, long z) => (z << 32) ^ (x & 0xffffffffL);

        /// <summary>Crops a saved picture to the size's shape, about its centre, and scales it to the size.</summary>
        static void FitPicture(string path, int width, int height)
        {
            if (!File.Exists(path)) return;
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D output = null;
            RenderTexture target = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                if (!source.LoadImage(File.ReadAllBytes(path)) || (source.width == width && source.height == height)) return;
                float want = (float)width / height, have = (float)source.width / source.height;
                var scale = Vector2.one;
                var offset = Vector2.zero;
                if (have > want)
                {
                    scale.x = want / have;
                    offset.x = (1f - scale.x) * 0.5f;
                }
                else
                {
                    scale.y = have / want;
                    offset.y = (1f - scale.y) * 0.5f;
                }

                target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(source, target, scale, offset);
                RenderTexture.active = target;
                output = new Texture2D(width, height, TextureFormat.RGB24, false);
                output.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                output.Apply();
                File.WriteAllBytes(path, output.EncodeToPNG());
            }
            catch (Exception e)
            {
                Debug.LogWarning(LogPrefix + $"picture {path} kept at its size: {e.Message}");
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                Destroy(source);
                if (output != null) Destroy(output);
            }
        }
    }
}
