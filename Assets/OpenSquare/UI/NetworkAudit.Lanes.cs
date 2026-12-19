using System.Collections;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The audit's checks of the lane network: lanes no turn leaves or enters, and lanes cut off from the rest (issue #1098).</summary>
    public sealed partial class NetworkAudit
    {
        LaneNetwork m_Lanes;
        int[] m_LaneNode; // dense node of each junction, -1 for none
        Entity[] m_LaneSegments; // road entity of each network segment

        /// <summary>The road entity's index of a network segment, for audit.tsv; -1 for none.</summary>
        int EntityOfLane(int segment) => m_LaneSegments != null && segment >= 0 && segment < m_LaneSegments.Length ? m_LaneSegments[segment].Index : -1;

        IEnumerator CheckLanes()
        {
            LaneNetworkSingleton singleton = LaneNetworkSystem.Get(m_Em);
            if (singleton == null || singleton.Network == null || singleton.Network.RoadVersion != RoadNetworkEditor.GetVersion(m_Em))
            {
                Debug.Log(LogPrefix + "rebuilding the lane network");
                singleton = LaneNetworkSystem.Rebuild(m_Em);
                yield return null;
            }

            m_Lanes = singleton.Network;
            m_LaneSegments = singleton.Segments;
            m_LaneNode = new int[m_Lanes.Junctions.Length];
            for (int j = 0; j < m_LaneNode.Length; j++)
            {
                int node = m_Lanes.Junctions[j].Node;
                m_LaneNode[j] = node >= 0 && node < singleton.Nodes.Length ? NodeOf(singleton.Nodes[node]) : -1;
            }

            // Segments the lane network has no lanes for.
            int[] starts = m_Lanes.SegmentLaneStart;
            for (int s = 0; starts != null && s + 1 < starts.Length && s < singleton.Segments.Length; s++)
            {
                if (starts[s + 1] > starts[s]) continue;
                int dense = SegmentOf(singleton.Segments[s]);
                if (dense < 0) continue;
                float3 mid = m_Seg[dense].Curve.Position(0.5f);
                Report("segment-no-net-lanes", AuditSeverity.Error, m_SegEntity[dense].Index, mid.x, mid.y, mid.z, Describe(dense));
            }

            yield return CheckLaneEnds();
            yield return CheckIslands("car", VehicleMask.Car);
            yield return CheckIslands("tram", VehicleMask.Tram);
            yield return CheckIslands("train", VehicleMask.Train);

            Line("Lanes: {0} lanes, {1} turns, {2} junctions", m_Lanes.Lanes.Length, m_Lanes.Turns.Length, m_Lanes.Junctions.Length);
            m_Lanes = null;
            m_LaneNode = null;
            m_LaneSegments = null;
        }

        /// <summary>Whether the lane carries vehicles from junction to junction (pockets aside).</summary>
        static bool IsTraffic(in NetLane lane) =>
            lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail || lane.Type == LaneType.Rail;

        /// <summary>A junction where two or more arms meet: a dead end has nowhere to turn, and is reported as one.</summary>
        bool IsThroughJunction(int junction)
        {
            if (junction < 0 || junction >= m_LaneNode.Length) return false;
            int node = m_LaneNode[junction];
            return node >= 0 && m_NodeDegree[node] >= 2;
        }

        static float3 Middle(in NetLane lane) => lane.Curve.Position(0.5f);

        IEnumerator CheckLaneEnds()
        {
            NetLane[] lanes = m_Lanes.Lanes;
            NetTurn[] turns = m_Lanes.Turns;

            // Turns into each lane, at either end.
            var entered = new int[lanes.Length];
            for (int t = 0; t < turns.Length; t++)
            {
                if (turns[t].To >= 0 && turns[t].To < lanes.Length) entered[turns[t].To]++;
                if (OutOfTime()) yield return null;
            }

            // Traffic lanes starting and ending at each junction, to tell a lane with nowhere to go from one the builder left (#1214).
            var startsAt = new int[m_Lanes.Junctions.Length];
            var endsAt = new int[m_Lanes.Junctions.Length];
            for (int i = 0; i < lanes.Length; i++)
            {
                NetLane l = lanes[i];
                if (!IsTraffic(l) || (l.Allowed & ~VehicleMask.Pedestrian) == 0) continue;
                if (l.FromJunction >= 0 && l.FromJunction < startsAt.Length) startsAt[l.FromJunction]++;
                if (l.ToJunction >= 0 && l.ToJunction < endsAt.Length) endsAt[l.ToJunction]++;
            }

            int noExit = 0, noEntry = 0, cutByEdge = 0, clashes = 0;
            for (int i = 0; i < lanes.Length; i++)
            {
                if (OutOfTime()) yield return null;
                NetLane lane = lanes[i];
                if (!IsTraffic(lane) || (lane.Allowed & ~VehicleMask.Pedestrian) == 0) continue;
                bool twoWay = LaneNetworkBuilder.IsTwoWayTrack(lane);
                if (lane.Direction == LaneDirection.Both && !twoWay) continue; // a shared turning lane or the like

                int segment = lane.Segment;
                int entity = EntityOfLane(segment);
                float3 p = Middle(lane);
                if (lane.TurnCount == 0 && (IsThroughJunction(lane.ToJunction) || (twoWay && IsThroughJunction(lane.FromJunction))))
                {
                    float3 end = lane.Curve.D;
                    LaneEndKind kind = LaneEndKindAt(lane.ToJunction, lane.Segment, startsAt, true);
                    string what = lane.Type + " lane " + lane.Index + " of network segment " + segment + ", " + lane.Allowed + ": no turn leaves it at a junction";
                    ReportLaneEnd("lane-no-exit", kind, entity, end, what, ref noExit, ref cutByEdge, ref clashes);
                }

                if (!lane.Pocket && entered[i] == 0 && (IsThroughJunction(lane.FromJunction) || (twoWay && IsThroughJunction(lane.ToJunction))))
                {
                    float3 start = lane.Curve.A;
                    LaneEndKind kind = LaneEndKindAt(lane.FromJunction, lane.Segment, endsAt, false);
                    string what = lane.Type + " lane " + lane.Index + " of network segment " + segment + ", " + lane.Allowed + ": no turn enters it at a junction";
                    ReportLaneEnd("lane-no-entry", kind, entity, start, what, ref noEntry, ref cutByEdge, ref clashes);
                }

                if (lane.Pocket && (lane.PocketParent < 0 || lane.PocketParent >= lanes.Length))
                {
                    Report("pocket-without-parent", AuditSeverity.Error, entity, p.x, p.y, p.z, "turn pocket on network segment " + segment);
                }
            }

            Line("Lane ends: {0} traffic lanes no turn leaves, {1} no turn enters (at junctions of two or more arms); not counted: {2} cut by the map's edge, {3} with no lane of another arm to go to or come from",
                noExit, noEntry, cutByEdge, clashes);
        }

        /// <summary>
        /// What a lane with no turn at <paramref name="junction"/> is (#1214): cut by the map's edge, with no lane of another arm to
        /// turn to (<paramref name="leaving"/>: it has no turn out, so lanes of other arms must start there) or come from, or a fault.
        /// <paramref name="counts"/> is the traffic lanes starting (or ending) at each junction; the segment's own are left out.
        /// </summary>
        LaneEndKind LaneEndKindAt(int junction, int segment, int[] counts, bool leaving)
        {
            if (junction < 0 || junction >= m_Lanes.Junctions.Length) return LaneEndKind.Fault;
            float3 at = m_Lanes.Junctions[junction].Position;
            float2 min = m_Map.Definition.Min, max = m_Map.Definition.Max;
            bool edge = AuditLaneEnds.AtMapEdge(at.x, at.z, min.x, min.y, max.x, max.y, MapEdge);
            int others = counts[junction];
            NetLane[] lanes = m_Lanes.Lanes;
            int[] starts = m_Lanes.SegmentLaneStart;
            for (int i = starts[segment]; i < starts[segment + 1] && i < lanes.Length; i++)
            {
                NetLane l = lanes[i];
                if (!IsTraffic(l) || (l.Allowed & ~VehicleMask.Pedestrian) == 0) continue;
                if ((leaving ? l.FromJunction : l.ToJunction) == junction) others--;
            }

            return AuditLaneEnds.Classify(edge, others);
        }

        /// <summary>Reports a lane end as an error, or, where the map's edge or a one-way clash explains it, as a note that is not counted as a fault.</summary>
        void ReportLaneEnd(string kind, LaneEndKind why, int entity, float3 at, string what, ref int faults, ref int cutByEdge, ref int clashes)
        {
            switch (why)
            {
                case LaneEndKind.MapEdge:
                    cutByEdge++;
                    Report("lane-cut-map-edge", AuditSeverity.Info, entity, at.x, at.y, at.z, kind + ": " + what);
                    break;
                case LaneEndKind.OneWayClash:
                    clashes++;
                    Report("lane-one-way-clash", AuditSeverity.Info, entity, at.x, at.y, at.z, kind + ": " + what);
                    break;
                default:
                    faults++;
                    Report(kind, AuditSeverity.Error, entity, at.x, at.y, at.z, what);
                    break;
            }
        }

        /// <summary>
        /// Splits the lanes a kind of vehicle may use into strongly connected parts: from any lane of a part
        /// such a vehicle can reach any other of it. Every part but the largest is an island.
        /// A lane is one vertex, arriving at its end; a two-way railway track is two, one for each way.
        /// </summary>
        IEnumerator CheckIslands(string mode, VehicleMask mask)
        {
            NetLane[] lanes = m_Lanes.Lanes;
            NetTurn[] turns = m_Lanes.Turns;
            var forward = new int[lanes.Length]; // vertex arriving at ToJunction, -1 when the lane is not in the graph
            var backward = new int[lanes.Length]; // two-way track: vertex arriving at FromJunction
            var owner = new List<int>(); // vertex -> lane
            for (int i = 0; i < lanes.Length; i++)
            {
                forward[i] = backward[i] = -1;
                NetLane lane = lanes[i];
                if (!IsTraffic(lane) || (lane.Allowed & mask) == 0) continue;
                bool twoWay = LaneNetworkBuilder.IsTwoWayTrack(lane);
                if (lane.Direction == LaneDirection.Both && !twoWay) continue;
                forward[i] = owner.Count;
                owner.Add(i);
                if (twoWay)
                {
                    backward[i] = owner.Count;
                    owner.Add(i);
                }
            }

            if (owner.Count == 0)
            {
                Line("Lane graph, {0}: no lanes", mode);
                yield break;
            }

            var from = new List<int>(owner.Count * 2);
            var to = new List<int>(owner.Count * 2);
            for (int t = 0; t < turns.Length; t++)
            {
                if (OutOfTime()) yield return null;
                NetTurn turn = turns[t];
                if ((turn.Allowed & mask) == 0 || turn.From < 0 || turn.To < 0 || turn.From >= lanes.Length || turn.To >= lanes.Length) continue;
                int a = Arriving(lanes, forward, backward, turn.From, turn.Junction);
                int b = Leaving(lanes, forward, backward, turn.To, turn.Junction);
                if (a < 0 || b < 0) continue;
                from.Add(a);
                to.Add(b);
            }

            // Lane changes: lanes of one segment running the same way reach each other; a pocket is reached from its parent.
            int[] starts = m_Lanes.SegmentLaneStart;
            for (int s = 0; s + 1 < starts.Length; s++)
            {
                if (OutOfTime()) yield return null;
                int firstForward = -1, firstBackward = -1;
                for (int i = starts[s]; i < starts[s + 1] && i < lanes.Length; i++)
                {
                    if (forward[i] < 0 || lanes[i].Pocket || backward[i] >= 0) continue;
                    bool ahead = lanes[i].Direction == LaneDirection.Forward;
                    int first = ahead ? firstForward : firstBackward;
                    if (first < 0)
                    {
                        if (ahead) firstForward = i;
                        else firstBackward = i;
                        continue;
                    }

                    from.Add(forward[first]);
                    to.Add(forward[i]);
                    from.Add(forward[i]);
                    to.Add(forward[first]);
                }
            }

            // Trains change ends on any track (#1111): each way of a railway segment reaches the other.
            if (mask == VehicleMask.Train)
            {
                var segmentOf = new int[owner.Count];
                var ahead = new bool[owner.Count];
                for (int v = 0; v < owner.Count; v++)
                {
                    NetLane lane = lanes[owner[v]];
                    segmentOf[v] = lane.Type == LaneType.Rail ? lane.Segment : -1;
                    ahead[v] = backward[owner[v]] != v && lane.Direction != LaneDirection.Backward;
                }

                TrackReversals.Add(segmentOf, ahead, from, to);
            }

            for (int i = 0; i < lanes.Length; i++)
            {
                if (lanes[i].Pocket && forward[i] >= 0 && lanes[i].PocketParent >= 0 && lanes[i].PocketParent < lanes.Length && forward[lanes[i].PocketParent] >= 0)
                {
                    from.Add(forward[lanes[i].PocketParent]);
                    to.Add(forward[i]);
                }
            }

            yield return null;
            var graph = new DirectedGraph(owner.Count, from, to);
            from = to = null;
            int[] component = graph.StronglyConnected(out int count);
            LaneComponent[] parts = graph.Describe(component, count);
            int largest = DirectedGraph.Largest(parts);
            yield return null;

            var shapes = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
            // Car islands are one line of summary.txt, not a finding each (#1240): on a road map thousands are normal
            // (one-way roads cut by the map's edge); only the largest part's share means much. Track islands stay findings.
            bool summaryOnly = mask == VehicleMask.Car;
            var islands = new IslandTally();
            int reported = 0;
            for (int c = 0; c < parts.Length; c++)
            {
                if (c == largest) continue;
                if (OutOfTime()) yield return null;
                LaneComponent part = parts[c];
                shapes.TryGetValue(part.Shape, out int n);
                shapes[part.Shape] = n + 1;

                NetLane lane = lanes[owner[part.First]];
                bool deadEnd = !IsThroughJunction(lane.ToJunction) || !IsThroughJunction(lane.FromJunction);
                // Track cut off is always worth a look (#1111): a train or tram there can never reach the rest.
                AuditSeverity severity = (part.Size > 1 && !deadEnd) || mask == VehicleMask.Train || mask == VehicleMask.Tram
                    ? AuditSeverity.Warning
                    : AuditSeverity.Info;
                if (summaryOnly)
                {
                    islands.Add(part.Shape, part.Size, deadEnd);
                    continue;
                }

                float3 p = Middle(lane);
                Report("lane-island-" + mode, severity, EntityOfLane(lane.Segment), p.x, p.y, p.z,
                    part.Shape + ", " + part.Size + " lane ends" + (deadEnd ? ", by a dead end" : string.Empty) + ", " + lane.Type + " lane " + lane.Index + " of network segment " + lane.Segment);
                reported++;
            }

            var shapeText = new System.Text.StringBuilder();
            foreach (KeyValuePair<string, int> shape in shapes) shapeText.Append(", ").Append(shape.Value).Append(' ').Append(shape.Key);
            Line("Lane graph, {0}: {1} lane ends, {2} links, {3} parts; the largest has {4} ({5:0.0} %){6}",
                mode, graph.VertexCount, graph.EdgeCount, count, largest >= 0 ? parts[largest].Size : 0,
                largest >= 0 ? 100.0 * parts[largest].Size / graph.VertexCount : 0.0, shapeText.ToString());
            if (summaryOnly) Line(islands.Line(mode));
            Debug.Log(LogPrefix + $"lane graph {mode}: {graph.VertexCount} lane ends, {count} parts, {(summaryOnly ? islands.Count : reported)} islands");
        }

        /// <summary>The vertex of a lane arriving at a junction, -1 when it does not.</summary>
        static int Arriving(NetLane[] lanes, int[] forward, int[] backward, int lane, int junction)
        {
            if (backward[lane] < 0) return lanes[lane].ToJunction == junction || lanes[lane].ToJunction < 0 ? forward[lane] : -1;
            if (lanes[lane].ToJunction == junction) return forward[lane];
            return lanes[lane].FromJunction == junction ? backward[lane] : -1;
        }

        /// <summary>The vertex of a lane leaving a junction: the one arriving at its other end; -1 when it does not leave there.</summary>
        static int Leaving(NetLane[] lanes, int[] forward, int[] backward, int lane, int junction)
        {
            if (backward[lane] < 0) return lanes[lane].FromJunction == junction || lanes[lane].FromJunction < 0 ? forward[lane] : -1;
            if (lanes[lane].FromJunction == junction) return forward[lane];
            return lanes[lane].ToJunction == junction ? backward[lane] : -1;
        }
    }
}
