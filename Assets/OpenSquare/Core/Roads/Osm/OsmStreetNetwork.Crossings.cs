using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Ways that cross with no node in common and no level tag on either (issue #1107). OSM joins
    /// ways that meet on the level at a shared node; two that cross without one pass over or under
    /// each other, but some are drawn with no <c>layer</c>, <c>bridge</c> or <c>tunnel</c> to say
    /// which. Two ordinary streets the road editor joins where they cross, as the road tool does;
    /// but a motorway, or a railway and an expressway (<see cref="NeverOnTheLevel"/>), may not meet
    /// on the level, and would be built through each other or refused. The lesser of the two
    /// (<see cref="MergeRank"/>) dips under the other instead: its stretch around the crossing is
    /// split off and sunk one level, down from the ground on one even grade to the crossing and up
    /// again beyond it, as an underpass. A crossing too near a junction of the lesser way to dip
    /// there is left as it is, and counted.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>How far along the lesser street each way from the crossing its underpass reaches at most, metres: room for its ramps.</summary>
        public const float UnderpassReach = 120f;

        /// <summary>Crossings with no node and no level tag where the lesser street dips under the other (issue #1107).</summary>
        public int UnderpassesMade;

        /// <summary>Crossings with no node and no level tag left on the level: too near a junction of the lesser street to dip.</summary>
        public int CrossingsLeft;

        /// <summary>Splits off and sinks the stretch of the lesser street around each crossing with no node and no level (issue #1107).</summary>
        void SeparateCrossings(List<Edge> edges, ref long synthetic)
        {
            var crossings = FindLevelCrossings(edges);
            if (crossings.Count == 0) return;

            var result = new List<Edge>(edges.Count + crossings.Count * 4);
            for (int e = 0; e < edges.Count; e++)
            {
                if (!crossings.TryGetValue(e, out List<float> along))
                {
                    result.Add(edges[e]);
                    continue;
                }

                along.Sort();
                SplitAround(edges[e], along, result, ref synthetic);
            }

            edges.Clear();
            edges.AddRange(result);
        }

        /// <summary>
        /// For each edge that is the lesser of a pair crossing with no node, both on the ground and
        /// neither a path, how far along it each crossing lies. Keys are edge indices.
        /// </summary>
        static Dictionary<int, List<float>> FindLevelCrossings(List<Edge> edges)
        {
            const float cell = 64f;
            var grid = new Dictionary<(int, int), List<(int edge, int segment)>>();
            for (int e = 0; e < edges.Count; e++)
            {
                if (!Separable(edges[e])) continue;
                Vector2[] line = edges[e].Line;
                for (int s = 1; s < line.Length; s++)
                {
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int, int)> list)) grid[(x, z)] = list = new List<(int, int)>();
                        list.Add((e, s));
                    }
                }
            }

            var found = new Dictionary<int, List<float>>();
            var seen = new HashSet<(int, int, int, int)>();
            for (int e = 0; e < edges.Count; e++)
            {
                if (!Separable(edges[e])) continue;
                Vector2[] line = edges[e].Line;
                float run = 0f;
                for (int s = 1; s < line.Length; s++)
                {
                    float length = Vector2.Distance(line[s - 1], line[s]);
                    Vector2 lo = Vector2.Min(line[s - 1], line[s]), hi = Vector2.Max(line[s - 1], line[s]);
                    for (int x = (int)Math.Floor(lo.X / cell); x <= (int)Math.Floor(hi.X / cell); x++)
                    for (int z = (int)Math.Floor(lo.Y / cell); z <= (int)Math.Floor(hi.Y / cell); z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int edge, int segment)> list)) continue;
                        foreach ((int other, int segment) in list)
                        {
                            if (other <= e || SharesNode(edges[e], edges[other]) || !NeverOnTheLevel(edges[e].ProfileOrWay, edges[other].ProfileOrWay)) continue;
                            if (!seen.Add((e, s, other, segment))) continue;   // a pair of segments in several cells: once
                            Vector2[] o = edges[other].Line;
                            if (!Crosses(line[s - 1], line[s], o[segment - 1], o[segment])) continue;

                            // The lesser dips: the lower ranked, a road rather than a railway, then the higher way id.
                            bool thisDips = Lesser(edges[e], edges[other]);
                            int dips = thisDips ? e : other;
                            float at;
                            if (thisDips)
                            {
                                at = run + length * Fraction(line[s - 1], line[s], o[segment - 1], o[segment]);
                            }
                            else
                            {
                                at = AlongTo(o, segment) + Vector2.Distance(o[segment - 1], o[segment]) * Fraction(o[segment - 1], o[segment], line[s - 1], line[s]);
                            }

                            if (!found.TryGetValue(dips, out List<float> atList)) found[dips] = atList = new List<float>();
                            atList.Add(at);
                        }
                    }

                    run += length;
                }
            }

            return found;
        }

        /// <summary>Whether an edge may dip under, or be dipped under by, another: on the ground, not a bridge or tunnel already, not a path.</summary>
        static bool Separable(Edge edge)
        {
            OsmStreetProfile p = edge.ProfileOrWay;
            return p != null && edge.Level == 0 && !edge.Lifts && !p.Bridge && !p.Tunnel && p.Class != RoadClass.Footway && edge.Line != null && edge.Line.Length >= 2;
        }

        /// <summary>
        /// Whether two ways that cross may not meet on the level, so the road editor must not join them
        /// there as it joins other streets that cross: a motorway or its ramp and anything, a motorway or
        /// expressway and a railway or a street with tram track, a high-speed line, metro or third-rail
        /// line and a road (as <c>RailSections.LevelCrossingForbidden</c> has it for the tools).
        /// </summary>
        static bool NeverOnTheLevel(OsmStreetProfile a, OsmStreetProfile b)
        {
            if (a == null || b == null) return false;
            if ((a.Rail == null && a.Class == RoadClass.Motorway) || (b.Rail == null && b.Class == RoadClass.Motorway)) return true;
            if ((a.Rail == null) == (b.Rail == null)) return false;
            OsmStreetProfile rail = a.Rail != null ? a : b, road = a.Rail != null ? b : a;
            // A footpath may cross third-rail track where the region's rules allow it (#1150).
            bool foot = road.Class == RoadClass.Footway && (road.Highway == "footway" || road.Highway == "path" || road.Highway == "pedestrian");
            return !(foot ? rail.Rail.AllowsFootCrossings : rail.Rail.AllowsLevelCrossings) || Expressway(road);
        }

        /// <summary>A trunk road that is divided (a median) or one carriageway of a divided one (one-way).</summary>
        static bool Expressway(OsmStreetProfile road)
        {
            if (road.Class != RoadClass.Trunk) return false;
            bool forward = false, backward = false;
            foreach (OsmLane lane in road.Lanes)
            {
                if (lane.Type == LaneType.Median) return true;
                if (lane.Type != LaneType.Driving) continue;
                forward |= lane.Direction == LaneDirection.Forward;
                backward |= lane.Direction == LaneDirection.Backward;
            }

            return forward != backward;
        }

        /// <summary>Whether <paramref name="a"/> is the one of two crossing edges that dips under the other.</summary>
        static bool Lesser(Edge a, Edge b)
        {
            OsmStreetProfile pa = a.ProfileOrWay, pb = b.ProfileOrWay;
            int c = MergeRank(pa).CompareTo(MergeRank(pb));
            if (c != 0) return c > 0;
            bool railA = pa.Rail != null, railB = pb.Rail != null;
            if (railA != railB) return railB;   // a road dips under a railway: a railway climbs too gently to dip
            return a.Way.Id > b.Way.Id || (a.Way.Id == b.Way.Id && a.Nodes[0] > b.Nodes[0]);
        }

        /// <summary>How far along p..p2 it meets q..q2, as a fraction.</summary>
        static float Fraction(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2)
        {
            Vector2 r = p2 - p, s = q2 - q;
            float denominator = Cross(r, s);
            return Math.Abs(denominator) < 1e-9f ? 0.5f : Math.Max(0f, Math.Min(1f, Cross(q - p, s) / denominator));
        }

        static float AlongTo(Vector2[] line, int segment)
        {
            float run = 0f;
            for (int i = 1; i < segment; i++) run += Vector2.Distance(line[i - 1], line[i]);
            return run;
        }

        /// <summary>
        /// Splits an edge around its crossings (<paramref name="along"/>, sorted): crossings closer
        /// together than two <see cref="UnderpassReach"/> share one underpass. Each underpass is a
        /// ramp down to the first crossing, a stretch at depth to the last, and a ramp up, reaching
        /// <see cref="UnderpassReach"/> beyond them or to the edge's junction, whichever is nearer.
        /// </summary>
        void SplitAround(Edge edge, List<float> along, List<Edge> into, ref long synthetic)
        {
            float length = Length(edge.Line);
            var cuts = new List<(float At, bool Deep)> { (0f, false) };
            int i = 0;
            while (i < along.Count)
            {
                int j = i;
                while (j + 1 < along.Count && along[j + 1] - along[j] <= 2f * UnderpassReach) j++;
                float first = along[i], last = along[j];
                i = j + 1;
                if (last - first < MinPiece) first = last = (first + last) * 0.5f;
                float lo = first - UnderpassReach, hi = last + UnderpassReach;
                float before = cuts[cuts.Count - 1].At;
                if (lo < before + MinPiece) lo = before;
                if (hi > length - MinPiece) hi = length;

                // Each ramp at least a piece long, or the crossing stays as it is.
                if (first - lo < MinPiece || hi - last < MinPiece)
                {
                    CrossingsLeft++;
                    continue;
                }

                if (lo > before) cuts.Add((lo, false));
                cuts.Add((first, true));
                if (last > first) cuts.Add((last, true));
                cuts.Add((hi, false));
                UnderpassesMade++;
            }

            if (cuts[cuts.Count - 1].At < length) cuts.Add((length, false));
            if (cuts.Count <= 2)
            {
                into.Add(edge);
                return;
            }

            OsmStreetProfile sunk = null;
            long previous = edge.Nodes[0];
            for (int k = 1; k < cuts.Count; k++)
            {
                (float from, bool fromDeep) = cuts[k - 1];
                (float to, bool toDeep) = cuts[k];
                long end = k == cuts.Count - 1 ? edge.Nodes[edge.Nodes.Count - 1] : synthetic--;
                var part = new Edge
                {
                    Way = edge.Way,
                    Line = Cut(edge.Line, from, to),
                    Level = edge.Level,
                    StartControl = k == 1 ? edge.StartControl : OsmStreetControl.None,
                    EndControl = k == cuts.Count - 1 ? edge.EndControl : OsmStreetControl.None,
                    Profile = edge.Profile,
                };
                part.Nodes.Add(previous);
                part.Nodes.Add(end);
                if (fromDeep || toDeep)
                {
                    sunk ??= Sunk(edge.ProfileOrWay);
                    part.Profile = sunk;
                    part.Level = sunk.Level;
                    part.Lifts = true;
                    part.StartAtLevel = fromDeep;
                    part.EndAtLevel = toDeep;
                }

                into.Add(part);
                previous = end;
            }
        }

        /// <summary>A copy of a street's profile one level down: what an underpass of it is built with.</summary>
        static OsmStreetProfile Sunk(OsmStreetProfile profile)
        {
            OsmStreetProfile sunk = Copy(profile);
            sunk.Layer = -1;
            sunk.LaneControl = profile.LaneControl;
            return sunk;
        }

        /// <summary>The part of a line from <paramref name="from"/> to <paramref name="to"/> metres along it.</summary>
        public static Vector2[] Cut(Vector2[] line, float from, float to)
        {
            var part = new List<Vector2>();
            float run = 0f;
            part.Add(PointAlong(line, from));
            for (int i = 1; i < line.Length; i++)
            {
                run += Vector2.Distance(line[i - 1], line[i]);
                if (run > from + 1e-3f && run < to - 1e-3f) part.Add(line[i]);
            }

            part.Add(PointAlong(line, to));
            return part.ToArray();
        }

        static Vector2 PointAlong(Vector2[] line, float at)
        {
            float run = 0f;
            for (int i = 1; i < line.Length; i++)
            {
                float length = Vector2.Distance(line[i - 1], line[i]);
                if (run + length >= at && length > 1e-6f) return Vector2.Lerp(line[i - 1], line[i], Math.Max(0f, Math.Min(1f, (at - run) / length)));
                run += length;
            }

            return line[line.Length - 1];
        }
    }
}
