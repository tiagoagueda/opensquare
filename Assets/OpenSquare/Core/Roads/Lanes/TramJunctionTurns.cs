// Which ways a tram can turn at a junction, and which the lane network left out and why (#1142). OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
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

        public bool Joined => Gap == TramTurnGap.None;
    }

    /// <summary>
    /// The ways trams can and cannot turn at a junction (#1142), for the
    /// junction's card: for each arm with tram track coming in and each other
    /// arm with tram track (or light-rail track it runs on into, #1111) going
    /// out, whether the lane network joined them, and if not, why.
    /// </summary>
    public static class TramJunctionTurns
    {
        public static List<TramJunctionTurn> At(LaneNetwork network, int node)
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
            if (!tram || arms.Count < 3)
            {
                return result;
            }

            var joined = new HashSet<long>();
            foreach (NetTurn turn in network.Turns)
            {
                if (turn.Junction != node || !network.Lanes[turn.From].Type.IsTrack() || !network.Lanes[turn.To].Type.IsTrack()) continue;
                joined.Add(((long)network.Lanes[turn.From].Segment << 32) | (uint)network.Lanes[turn.To].Segment);
            }

            foreach (KeyValuePair<int, float2> from in into)
            {
                foreach (KeyValuePair<int, float2> to in outOf)
                {
                    if (from.Key == to.Key) continue;
                    float degrees = TrackJunctionRoom.TurnDegrees(from.Value, to.Value);
                    TramTurnGap gap = joined.Contains(((long)from.Key << 32) | (uint)to.Key) ? TramTurnGap.None
                        : degrees > RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance ? TramTurnGap.TooSharp
                        : TramTurnGap.NotJoined;
                    result.Add(new TramJunctionTurn
                    {
                        FromSegment = from.Key, ToSegment = to.Key, FromDirection = from.Value, ToDirection = to.Value, Degrees = degrees, Gap = gap,
                    });
                }
            }

            return result;
        }

        static void Add(SortedDictionary<int, float2> arms, int segment, float2 away)
        {
            if (!arms.ContainsKey(segment)) arms[segment] = away;
        }

        /// <summary>Which way a curve leaving the junction at its start runs, unit length on the ground.</summary>
        static float2 Away(in Bezier3 leaving) => math.normalizesafe(leaving.Position(0.25f).xz - leaving.A.xz);
    }
}
