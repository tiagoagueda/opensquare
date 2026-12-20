// Which ways a tram can turn at a junction, and which the lane network left out and why (#1142). OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>Why a way between two tram arms of a junction has no track (#1142).</summary>
    public enum TramTurnGap : byte
    {
        /// <summary>Joined: trams turn this way.</summary>
        None,

        /// <summary>Sharper than a tram may turn at a junction (<see cref="RailBends.TramMaxTurnDegrees"/>): a hairpin between nearly parallel arms.</summary>
        TooSharp,

        /// <summary>The tracks are not joined that way: the player's lane connections or turn bans, or no track leaving that way.</summary>
        NotJoined,
    }

    /// <summary>One way through a junction from a tram arm into another (#1142).</summary>
    public struct TramJunctionTurn
    {
        /// <summary>The arms, as lane-network segment indices.</summary>
        public int FromSegment, ToSegment;

        /// <summary>Which way from the junction each arm runs, on the ground (x, z), unit length.</summary>
        public float2 FromDirection, ToDirection;

        /// <summary>How far a tram turns that way, degrees (0 straight on).</summary>
        public float Degrees;

        public TramTurnGap Gap;

        /// <summary>Joined: the radius of its curve, the tightest of its tracks', metres (#1258); infinite straight on.</summary>
        public float Radius;

        /// <summary>
        /// Joined: how far the junction's kerb corners inside the turn stay from its tracks' centre
        /// lines, metres (#1258, the swept path); infinite where none lies inside it. Under
        /// <see cref="TramCurves.CornerClearance"/> a tram's body sweeps over the kerb.
        /// </summary>
        public float Clearance;

        /// <summary>Joined: a building stands in the way a tram's body takes round it (<see cref="TramSweep"/>, #1291). Only when asked with the buildings.</summary>
        public bool FrontInPath;

        public bool Joined => Gap == TramTurnGap.None;

        /// <summary>Whether a tram's body clears the kerbs round this turn (#1258).</summary>
        public bool SweptPathClear => Clearance >= TramCurves.CornerClearance * (1f - RailBends.RadiusTolerance);
    }

    /// <summary>
    /// The ways trams can and cannot turn at a junction (#1142), for the
    /// junction's card: for each arm with tram track coming in and each other
    /// arm with tram track (or light-rail track it runs on into, #1111) going
    /// out, whether the lane network joined them, and if not, why. Where only two tram
    /// arms meet, just when the track bends there (from <see cref="RailBends.SwitchDegrees"/>,
    /// as a corner's curve is laid): a street corner, not a joint in a line (#1292).
    /// </summary>
    public static class TramJunctionTurns
    {
        /// <param name="fronts">The buildings near the junction, for <see cref="TramJunctionTurn.FrontInPath"/>; null to leave them out.</param>
        public static List<TramJunctionTurn> At(LaneNetwork network, int node, BuildingFronts fronts = null)
        {
            var result = new List<TramJunctionTurn>();
            if (network?.Lanes == null || network.Turns == null || node < 0)
            {
                return result;
            }

            var into = new SortedDictionary<int, float2>();
            var outOf = new SortedDictionary<int, float2>();
            bool tram = false;
            foreach (NetLane lane in network.Lanes)
            {
                bool light = lane.Type == LaneType.LightRail || lane.Type == LaneType.Rail && lane.RailKind == (byte)(RailKind.LightRail + 1);
                if (!light) continue;
                bool both = lane.Direction == LaneDirection.Both;
                if (lane.ToJunction == node) Add(into, lane.Segment, Away(lane.Curve.Reversed()));
                if (lane.FromJunction == node) Add(outOf, lane.Segment, Away(lane.Curve));
                if (both && lane.FromJunction == node) Add(into, lane.Segment, Away(lane.Curve));
                if (both && lane.ToJunction == node) Add(outOf, lane.Segment, Away(lane.Curve.Reversed()));
                tram |= lane.Type == LaneType.LightRail && (lane.ToJunction == node || lane.FromJunction == node);
            }

            var arms = new HashSet<int>(into.Keys);
            arms.UnionWith(outOf.Keys);
            if (!tram || arms.Count < 2)
            {
                return result;
            }

            // The junction's outline: its kerb corners, for the swept path (#1258).
            var outline = new List<float2>();
            if (network.Junctions != null && network.Outlines != null)
            {
                foreach (NetJunction j in network.Junctions)
                {
                    if (j.Node != node) continue;
                    for (int k = j.OutlineStart; k < j.OutlineStart + j.OutlineCount && k < network.Outlines.Length; k++) outline.Add(network.Outlines[k]);
                    break;
                }
            }

            var joined = new HashSet<long>();
            var radius = new Dictionary<long, float>();
            var clearance = new Dictionary<long, float>();
            var blocked = new HashSet<long>();
            foreach (NetTurn turn in network.Turns)
            {
                if (turn.Junction != node || !network.Lanes[turn.From].Type.IsTrack() || !network.Lanes[turn.To].Type.IsTrack()) continue;
                long key = ((long)network.Lanes[turn.From].Segment << 32) | (uint)network.Lanes[turn.To].Segment;
                joined.Add(key);
                float r = RailSections.MinRadius(turn.Curve, 16);
                radius[key] = radius.TryGetValue(key, out float had) ? math.min(had, r) : r;
                float c = InsideClearance(turn.Curve, outline);
                clearance[key] = clearance.TryGetValue(key, out float was) ? math.min(was, c) : c;
                if (fronts != null && !blocked.Contains(key) && MeetsFront(TramSweep.Through(network, turn), fronts)) blocked.Add(key);
            }

            foreach (KeyValuePair<int, float2> from in into)
            {
                foreach (KeyValuePair<int, float2> to in outOf)
                {
                    if (from.Key == to.Key) continue;
                    float degrees = TrackJunctionRoom.TurnDegrees(from.Value, to.Value);
                    if (arms.Count == 2 && degrees < RailBends.SwitchDegrees - RailBends.AngleTolerance) continue; // a joint in one line
                    long key = ((long)from.Key << 32) | (uint)to.Key;
                    TramTurnGap gap = joined.Contains(key) ? TramTurnGap.None
                        : degrees > RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance ? TramTurnGap.TooSharp
                        : TramTurnGap.NotJoined;
                    result.Add(new TramJunctionTurn
                    {
                        FromSegment = from.Key, ToSegment = to.Key, FromDirection = from.Value, ToDirection = to.Value, Degrees = degrees, Gap = gap,
                        Radius = radius.TryGetValue(key, out float r) ? r : float.PositiveInfinity,
                        Clearance = clearance.TryGetValue(key, out float c) ? c : float.PositiveInfinity,
                        FrontInPath = blocked.Contains(key),
                    });
                }
            }

            return result;
        }

        static bool MeetsFront(List<Rect2> swept, BuildingFronts fronts)
        {
            foreach (Rect2 car in swept)
            {
                if (fronts.Meets(car)) return true;
            }

            return false;
        }

        static void Add(SortedDictionary<int, float2> arms, int segment, float2 away)
        {
            if (!arms.ContainsKey(segment)) arms[segment] = away;
        }

        /// <summary>
        /// How near the outline's corners on the inside of a turning curve come to it, metres (#1258): for each
        /// corner whose nearest point of the curve has it on the side the curve turns to, its distance; infinite
        /// for a straight run or none inside. The curve's own ends lie on the outline's arm ends and are skipped.
        /// </summary>
        public static float InsideClearance(in Bezier3 curve, List<float2> outline)
        {
            const int Steps = 24;
            float2 a0 = math.normalizesafe(curve.Direction(0f).xz), a1 = math.normalizesafe(curve.Direction(1f).xz);
            float turn = a0.x * a1.y - a0.y * a1.x;
            if (outline == null || outline.Count == 0 || math.abs(turn) < 1e-3f) return float.PositiveInfinity;
            var points = new float2[Steps + 1];
            for (int i = 0; i <= Steps; i++) points[i] = curve.Position(i / (float)Steps).xz;
            float least = float.PositiveInfinity;
            foreach (float2 k in outline)
            {
                float best = float.PositiveInfinity;
                int at = 0;
                for (int i = 0; i <= Steps; i++)
                {
                    float d = math.distancesq(points[i], k);
                    if (d < best)
                    {
                        best = d;
                        at = i;
                    }
                }

                if (at == 0 || at == Steps) continue; // beside an end: the arm's edge, not a corner the curve rounds
                float2 dir = math.normalizesafe(curve.Direction(at / (float)Steps).xz), v = k - points[at];
                if ((dir.x * v.y - dir.y * v.x) * turn <= 0f) continue; // outside the turn
                least = math.min(least, math.sqrt(best));
            }

            return least;
        }

        /// <summary>Which way a curve leaving the junction at its start runs, unit length on the ground.</summary>
        static float2 Away(in Bezier3 leaving) => math.normalizesafe(leaving.Position(0.25f).xz - leaving.A.xz);
    }
}
