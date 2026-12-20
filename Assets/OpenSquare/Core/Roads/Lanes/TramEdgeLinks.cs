using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The way back for trams whose track leaves the map (issue #1323, docs/TRANSIT.md). A real line's two tracks are
    /// often two one-way tracks, and where the map ends one only leads out and the other only leads in: nothing could
    /// come back. At the map's edge a one-way tram track out is joined to the one-way track in beside it by a turning
    /// loop beyond the edge, as the line has one somewhere out there. Trams run it like any track; nothing is built, and
    /// it is there only in the traffic. Track that ends inside the map, and track with a way back of its own, gets none.
    /// </summary>
    public static class TramEdgeLinks
    {
        /// <summary>The high bits of a loop's lane key (<see cref="Lane.RoadId"/>), mixed with its track's.</summary>
        public const ulong KeyTag = 0x5452_414D_4544_4745UL; // "TRAMEDGE"

        /// <summary>How far apart the track out and the track in may be, metres.</summary>
        public const float Apart = 60f;

        /// <summary>The loop's radius, how far beyond the track's end its middle is, metres, and the speed trams take it at, m/s.</summary>
        public const float Radius = 20f, Beyond = 45f, Speed = 5f;

        /// <summary>The turns between the track and the loop are this long, metres.</summary>
        const float Joint = 0.5f;

        /// <summary>One end of a loop: the track that leads out, or the one that leads in.</summary>
        struct End
        {
            public int Lane, Junction;
            public float3 At;
            public float2 Heading;
            public int GaugeMm;
            public bool Wired;
            public ulong Key;
        }

        /// <summary>
        /// Adds the loops to a traffic network being built from <paramref name="lanes"/>, over the edge of a map
        /// <paramref name="halfMap"/> metres each way from its middle (0: no edge). <paramref name="trafficLane"/> is each lane's traffic lane, -1 for none. Returns how many were added.
        /// </summary>
        public static int Add(TrafficNetworkBuilder builder, LaneNetwork lanes, int[] trafficLane, float2 halfMap)
        {
            if (builder == null || lanes?.Lanes == null || lanes.Junctions == null || halfMap.x <= 0f || halfMap.y <= 0f) return 0;

            // The junctions at the edge tram track only arrives at, and those it only leaves from.
            var arrives = new Dictionary<int, int>();
            var leaves = new Dictionary<int, int>();
            var open = new HashSet<int>();
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                NetLane lane = lanes.Lanes[i];
                if (trafficLane[i] < 0 || lane.Type != LaneType.LightRail) continue;
                if (LaneNetworkBuilder.IsTwoWayTrack(lane))
                {
                    open.Add(lane.FromJunction);
                    open.Add(lane.ToJunction);
                    continue;
                }

                // Two tracks the same way at one end: a junction, not a line's end.
                if (arrives.ContainsKey(lane.ToJunction)) open.Add(lane.ToJunction);
                else arrives[lane.ToJunction] = i;
                if (leaves.ContainsKey(lane.FromJunction)) open.Add(lane.FromJunction);
                else leaves[lane.FromJunction] = i;
            }

            bool AtEdge(int junction)
            {
                float3 p = lanes.Junctions[junction].Position;
                return TrackEnds.LeavesMap(p.x, p.z, halfMap.x, halfMap.y);
            }

            var outs = new List<End>();
            var ins = new List<End>();
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                NetLane lane = lanes.Lanes[i];
                if (trafficLane[i] < 0 || lane.Type != LaneType.LightRail) continue;
                if (arrives.TryGetValue(lane.ToJunction, out int arriving) && arriving == i && !leaves.ContainsKey(lane.ToJunction) && !open.Contains(lane.ToJunction) && AtEdge(lane.ToJunction))
                {
                    outs.Add(EndOf(lane, trafficLane[i], lane.ToJunction, 1f));
                }

                if (leaves.TryGetValue(lane.FromJunction, out int leaving) && leaving == i && !arrives.ContainsKey(lane.FromJunction) && !open.Contains(lane.FromJunction) && AtEdge(lane.FromJunction))
                {
                    ins.Add(EndOf(lane, trafficLane[i], lane.FromJunction, 0f));
                }
            }

            // The nearest pairs first; of two as near, the one made first.
            var pairs = new List<(float apart, int o, int i)>();
            for (int o = 0; o < outs.Count; o++)
            {
                for (int i = 0; i < ins.Count; i++)
                {
                    float apart = math.distance(outs[o].At.xz, ins[i].At.xz);
                    if (apart <= Apart && outs[o].GaugeMm == ins[i].GaugeMm && math.dot(outs[o].Heading, ins[i].Heading) < 0f) pairs.Add((apart, o, i));
                }
            }

            pairs.Sort((a, b) => a.apart != b.apart ? a.apart.CompareTo(b.apart) : a.o != b.o ? a.o.CompareTo(b.o) : a.i.CompareTo(b.i));
            var usedOut = new HashSet<int>();
            var usedIn = new HashSet<int>();
            int added = 0;
            foreach ((float _, int o, int i) in pairs)
            {
                if (usedOut.Contains(o) || usedIn.Contains(i)) continue;
                usedOut.Add(o);
                usedIn.Add(i);
                End from = outs[o], to = ins[i];
                int loop = builder.AddLane(LaneKind.Tram, from.Junction, to.Junction, Path(from, to), Speed, KeyOf(from.Key));
                builder.SetTraction(loop, from.Wired && to.Wired, from.GaugeMm, true);
                builder.AddTurn(from.Lane, loop, null, TurnKind.Straight);
                builder.AddTurn(loop, to.Lane, null, TurnKind.Straight);
                builder.SetEdgeLoop(loop);
                added++;
            }

            return added;
        }

        /// <summary>The key of the loop a track with key <paramref name="track"/> leads into, the same each time the network is made.</summary>
        public static long KeyOf(ulong track) => unchecked((long)(track ^ KeyTag));

        static End EndOf(in NetLane lane, int trafficLane, int junction, float t) => new End
        {
            Lane = trafficLane,
            Junction = junction,
            At = t > 0.5f ? lane.Curve.D : lane.Curve.A,
            Heading = math.normalizesafe(lane.Curve.Direction(t).xz),
            GaugeMm = lane.GaugeMm,
            Wired = (lane.Overhead & OverheadWires.TramCatenary) != 0,
            Key = lane.Key,
        };

        /// <summary>The loop: out beside the track in, round, and back, its height even between the two ends.</summary>
        static Polyline Path(in End from, in End to)
        {
            float2 a = from.At.xz + from.Heading * Joint, b = to.At.xz - to.Heading * Joint;
            float2 onward = math.normalizesafe(from.Heading - to.Heading, from.Heading);
            float2 side = new float2(onward.y, -onward.x);
            if (math.dot(b - a, side) < 0f) side = -side;   // from the side the track out is on round to the other
            float radius = math.max(Radius, math.distance(a, b) * 0.5f);
            float2 middle = (a + b) * 0.5f + onward * (Beyond + radius - Radius);

            var line = new List<float2>();
            float2 enter = middle - side * radius, leave = middle + side * radius;
            const int parts = 8;
            for (int k = 0; k <= parts; k++) line.Add(Ease(a, from.Heading, enter, onward, k / (float)parts));
            for (int k = 1; k < parts; k++)
            {
                float angle = math.PI * k / parts;
                line.Add(middle - side * (radius * math.cos(angle)) + onward * (radius * math.sin(angle)));
            }

            for (int k = 0; k <= parts; k++) line.Add(Ease(leave, -onward, b, to.Heading, k / (float)parts));

            float length = 0f;
            for (int k = 1; k < line.Count; k++) length += math.distance(line[k - 1], line[k]);
            var path = new float3[line.Count];
            float along = 0f;
            for (int k = 0; k < path.Length; k++)
            {
                if (k > 0) along += math.distance(line[k - 1], line[k]);
                path[k] = new float3(line[k].x, math.lerp(from.At.y, to.At.y, along / length), line[k].y);
            }

            return new Polyline(path);
        }

        /// <summary>A place on the easy curve that leaves <paramref name="p"/> one way and comes to <paramref name="q"/> another.</summary>
        static float2 Ease(float2 p, float2 heading, float2 q, float2 into, float t)
        {
            float reach = math.distance(p, q) / 3f, s = 1f - t;
            return p * (s * s * s) + (p + heading * reach) * (3f * s * s * t) + (q - into * reach) * (3f * s * t * t) + q * (t * t * t);
        }
    }
}
