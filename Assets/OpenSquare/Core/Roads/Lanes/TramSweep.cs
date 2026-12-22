// The ground a tram's body sweeps on a curve (#1291): against parked cars and building fronts. OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The swept path of a tram on a curve (#1291): a rigid car run along the track
    /// with its two axles on it, its ends swinging out and its middle in, from before
    /// the curve begins until its tail is off it. On the straight a tram keeps to its
    /// own lane, so only the places where its body leaves the track's line count.
    /// <see cref="NoParking"/> keeps parked cars out of it; the junction's card warns
    /// of a building in it (<see cref="TramJunctionTurns"/>).
    /// </summary>
    public static class TramSweep
    {
        /// <summary>
        /// The car swept, metres: as long as the Lisbon two-axle car, its axles as far apart, which swings about as the
        /// end part of a long low-floor tram does, and as wide as the widest street trams (<see cref="Rail.TramCurves.CornerClearance"/>).
        /// </summary>
        public const float CarLength = 8.4f, Wheelbase = 2f, CarWidth = 2.65f;

        /// <summary>How much of the track before and after a junction's curve is run as well, metres: a car's length, as its ends swing there.</summary>
        const float Lead = CarLength;

        /// <summary>Distance between two places of the car, metres, and the least swing of its ends that counts as a curve.</summary>
        const float Step = 0.5f, LeastSwing = 0.05f;

        /// <summary>Length of kerb looked at at a time, metres.</summary>
        const float KerbStep = 1f;

        /// <summary>
        /// Where a car's body stands on its way along pieces of track laid one after another, wherever it swings off
        /// the track's line; empty for straight track. The track is taken to run straight on beyond its ends.
        /// </summary>
        public static List<Rect2> Along(params Bezier3[] track)
        {
            var points = new List<float2>();
            var at = new List<float>();
            foreach (Bezier3 piece in track)
            {
                int n = math.clamp((int)math.ceil(piece.Length() / 0.25f), 4, 4096);
                for (int i = 0; i <= n; i++)
                {
                    float2 p = piece.Position(i / (float)n).xz;
                    float s = 0f;
                    if (points.Count > 0)
                    {
                        float d = math.distance(points[points.Count - 1], p);
                        if (d < 0.05f) continue;
                        s = at[at.Count - 1] + d;
                    }

                    points.Add(p);
                    at.Add(s);
                }
            }

            var swept = new List<Rect2>();
            if (points.Count < 2) return swept;
            float total = at[at.Count - 1];
            int steps = math.max(1, (int)math.ceil(total / Step));
            int from = 0;
            for (int i = 0; i <= steps; i++)
            {
                float s = total * i / steps;
                while (from + 2 < points.Count && at[from + 1] < s - CarLength) from++;
                float2 rear = PointAt(points, at, from, s - Wheelbase * 0.5f), front = PointAt(points, at, from, s + Wheelbase * 0.5f);
                float2 forward = math.normalizesafe(front - rear), centre = (front + rear) * 0.5f;
                float2 ahead = PointAt(points, at, from, s + CarLength * 0.5f) - centre, behind = PointAt(points, at, from, s - CarLength * 0.5f) - centre;
                if (math.max(math.abs(Off(forward, ahead)), math.abs(Off(forward, behind))) < LeastSwing) continue;
                swept.Add(new Rect2(centre, forward, new float2(CarWidth, CarLength) * 0.5f));
            }

            return swept;
        }

        static float Off(float2 forward, float2 v) => forward.x * v.y - forward.y * v.x;

        static float2 PointAt(List<float2> points, List<float> at, int from, float s)
        {
            int i = from;
            while (i + 2 < points.Count && at[i + 1] < s) i++;
            return points[i] + (points[i + 1] - points[i]) * ((s - at[i]) / (at[i + 1] - at[i]));
        }

        /// <summary>Where a car's body stands on its way through a junction, from a length before the turn's curve to a length after it.</summary>
        public static List<Rect2> Through(LaneNetwork network, in NetTurn turn) =>
            Along(End(network.Lanes[turn.From].Curve, turn.Curve.A, true), turn.Curve, End(network.Lanes[turn.To].Curve, turn.Curve.D, false));

        /// <summary>The last of a lane's track before a junction (or the first after it), run the way the turn does, whichever way the lane lies.</summary>
        static Bezier3 End(Bezier3 lane, float3 junction, bool into)
        {
            bool endsThere = math.distancesq(lane.D.xz, junction.xz) <= math.distancesq(lane.A.xz, junction.xz);
            if (endsThere != into) lane = lane.Reversed();
            float share = math.min(1f, Lead / math.max(0.01f, lane.Length()));
            return into ? lane.Sub(1f - share, 1f) : lane.Sub(0f, share);
        }

        /// <summary>
        /// Where no car may park because a tram's body sweeps over the parking lane (#1291): for each parking lane so
        /// crossed, by its index in the network, the stretches in metres along it; null when there are none. Looks at
        /// the tram turns of the junctions at each end of a parking lane and at the curves of its own street's track.
        /// </summary>
        public static Dictionary<int, KerbStretch[]> NoParking(LaneNetwork network)
        {
            var atNode = new Dictionary<int, List<int>>();
            var inStreet = new Dictionary<int, List<int>>();
            bool tram = false;
            for (int i = 0; i < network.Lanes.Length; i++)
            {
                NetLane lane = network.Lanes[i];
                tram |= lane.Type == LaneType.LightRail;
                if (lane.Type != LaneType.Parking || !(lane.Length > 0f)) continue;
                Put(inStreet, lane.Segment, i);
                if (lane.FromJunction >= 0) Put(atNode, lane.FromJunction, i);
                if (lane.ToJunction >= 0 && lane.ToJunction != lane.FromJunction) Put(atNode, lane.ToJunction, i);
            }

            if (!tram || inStreet.Count == 0) return null;
            var crossed = new SortedDictionary<int, bool[]>();
            for (int i = 0; i < network.Lanes.Length; i++)
            {
                if (network.Lanes[i].Type != LaneType.LightRail) continue;
                if (inStreet.TryGetValue(network.Lanes[i].Segment, out List<int> kerbs)) Cross(network, kerbs, Along(network.Lanes[i].Curve), crossed);
            }

            foreach (NetTurn turn in network.Turns)
            {
                if (turn.Type == TurnType.UTurn) continue; // a tram at its track's end changes ends, it runs no curve
                LaneType from = network.Lanes[turn.From].Type, to = network.Lanes[turn.To].Type;
                if (!from.IsTrack() || !to.IsTrack() || (from != LaneType.LightRail && to != LaneType.LightRail)) continue;
                if (atNode.TryGetValue(turn.Junction, out List<int> kerbs)) Cross(network, kerbs, Through(network, turn), crossed);
            }

            if (crossed.Count == 0) return null;
            var result = new Dictionary<int, KerbStretch[]>();
            foreach (KeyValuePair<int, bool[]> lane in crossed)
            {
                var stretches = new List<KerbStretch>();
                bool[] marks = lane.Value;
                float step = network.Lanes[lane.Key].Length / marks.Length;
                for (int k = 0; k < marks.Length; k++)
                {
                    if (!marks[k]) continue;
                    int first = k;
                    while (k + 1 < marks.Length && marks[k + 1]) k++;
                    stretches.Add(new KerbStretch(first * step, (k + 1) * step));
                }

                result[lane.Key] = stretches.ToArray();
            }

            return result;
        }

        static void Put(Dictionary<int, List<int>> lists, int key, int lane)
        {
            if (!lists.TryGetValue(key, out List<int> list)) lists[key] = list = new List<int>();
            list.Add(lane);
        }

        /// <summary>Marks the metres of each parking lane the car's body comes over.</summary>
        static void Cross(LaneNetwork network, List<int> kerbs, List<Rect2> swept, SortedDictionary<int, bool[]> crossed)
        {
            if (swept.Count == 0) return;
            float2 min = float.MaxValue, max = float.MinValue;
            foreach (Rect2 car in swept)
            {
                min = math.min(min, car.Centre);
                max = math.max(max, car.Centre);
            }

            foreach (int index in kerbs)
            {
                NetLane lane = network.Lanes[index];
                float reach = (CarLength + lane.Width) * 0.5f + KerbStep;
                int cells = math.max(1, (int)math.ceil(lane.Length / KerbStep));
                crossed.TryGetValue(index, out bool[] marks);
                for (int k = 0; k < cells; k++)
                {
                    float t = (k + 0.5f) / cells;
                    float2 p = lane.Curve.Position(t).xz;
                    if (p.x < min.x - reach || p.y < min.y - reach || p.x > max.x + reach || p.y > max.y + reach) continue;
                    if (marks != null && marks[k]) continue;
                    var kerb = new Rect2(p, lane.Curve.Direction(t).xz, new float2(lane.Width, lane.Length / cells) * 0.5f);
                    foreach (Rect2 car in swept)
                    {
                        if (!Rect2.Overlap(kerb, car)) continue;
                        if (marks == null) crossed[index] = marks = new bool[cells];
                        marks[k] = true;
                        break;
                    }
                }
            }
        }
    }
}
