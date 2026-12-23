using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A parking lane a drawn street stop takes (#1403, C9: its pavement brought out over the parking lane where it is too
    /// narrow for the ramps and a clear footway): the strip of its street's cross-section and the stretch, as shares
    /// (0 to 1) of the street between its junctions, where no car parks.
    /// </summary>
    public readonly struct ParkingTaken
    {
        public readonly int Strip;
        public readonly float From, To;

        public ParkingTaken(int strip, float from, float to)
        {
            Strip = strip;
            From = from;
            To = to;
        }
    }

    /// <summary>
    /// The road raised from the kerb to the track at a drawn kerbside tram stop (C1, #1562): every lane beyond
    /// <see cref="Track"/> on <see cref="Side"/>, along the stretch raised (ramps included), as shares (0 to 1) of the
    /// street between its junctions, and the speed cars and buses drive over it, m/s.
    /// </summary>
    public readonly struct RaisedRoad
    {
        public readonly int Track, Side;
        public readonly float From, To, Speed;

        public RaisedRoad(int track, int side, float from, float to, float speed)
        {
            Track = track;
            Side = side;
            From = from;
            To = to;
            Speed = speed;
        }

        /// <summary>Whether it lies across <paramref name="strip"/> of the street.</summary>
        public bool Covers(int strip) => Side > 0 ? strip > Track : strip < Track;
    }

    /// <summary>The parking lanes drawn stops take, closed to parked cars in the lane network (#1403). Unity-free.</summary>
    public static class StreetStopParking
    {
        /// <summary>
        /// <paramref name="closed"/> (the kerb stretches where no car parks, by lane index, <see cref="Roads.Lanes.TramSweep.NoParking"/>;
        /// may be null) with the stretches drawn stops take (<see cref="LaneNetwork.ParkingTaken"/>) added, in metres along
        /// each parking lane; null when there are none.
        /// </summary>
        public static Dictionary<int, KerbStretch[]> With(LaneNetwork network, Dictionary<int, KerbStretch[]> closed)
        {
            if (network?.ParkingTaken == null) return closed;
            for (int s = 0; s < network.ParkingTaken.Length && s + 1 < network.SegmentLaneStart.Length; s++)
            {
                ParkingTaken[] taken = network.ParkingTaken[s];
                if (taken == null || taken.Length == 0) continue;
                for (int i = network.SegmentLaneStart[s]; i < network.SegmentLaneStart[s + 1]; i++)
                {
                    NetLane lane = network.Lanes[i];
                    if (lane.Type != LaneType.Parking || lane.Pocket || !(lane.Length > 0f)) continue;
                    List<KerbStretch> stretches = null;
                    foreach (ParkingTaken p in taken)
                    {
                        if (p.Strip != lane.Index) continue;
                        float a = Math.Max(0f, Math.Min(1f, p.From)), b = Math.Max(0f, Math.Min(1f, p.To));
                        // A lane running against the street's curve starts at its end.
                        if (lane.Direction == LaneDirection.Backward)
                        {
                            float t = a;
                            a = 1f - b;
                            b = 1f - t;
                        }

                        (stretches ??= new List<KerbStretch>()).Add(new KerbStretch(a * lane.Length, b * lane.Length));
                    }

                    if (stretches == null) continue;
                    closed ??= new Dictionary<int, KerbStretch[]>();
                    if (closed.TryGetValue(i, out KerbStretch[] before)) stretches.AddRange(before);
                    closed[i] = Merged(stretches);
                }
            }

            return closed;
        }

        /// <summary>Stretches sorted and joined where they meet.</summary>
        public static KerbStretch[] Merged(List<KerbStretch> stretches)
        {
            stretches.Sort((x, y) => x.From.CompareTo(y.From));
            var merged = new List<KerbStretch>();
            foreach (KerbStretch k in stretches)
            {
                if (merged.Count > 0 && k.From <= merged[merged.Count - 1].To)
                {
                    KerbStretch last = merged[merged.Count - 1];
                    merged[merged.Count - 1] = new KerbStretch(last.From, Math.Max(last.To, k.To));
                }
                else
                {
                    merged.Add(k);
                }
            }

            return merged.ToArray();
        }
    }
}
