using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class TrafficNetworkAdapter
    {
        /// <summary>
        /// The traffic's lanes on the streets rebuilt round tram stops (#1286, <see cref="LaneNetwork.StopShapes"/>):
        /// their paths bend as the shape says, and those that run together there share a stretch. Done once the
        /// network is built, from the lanes' own lines, so which lanes are neighbours, the turns and the
        /// lane numbers are those of the street without the stop.
        /// </summary>
        static void BendRoundStops(LaneNetwork lanes, TrafficNetwork network, int[] trafficLane, int[] reverseLane)
        {
            if (lanes.StopShapes == null) return;
            var paths = new List<(int lane, Polyline path)>();
            var shared = new List<SharedStretch>();
            for (int s = 0; s < lanes.StopShapes.Length; s++)
            {
                TramStopShape shape = lanes.StopShapes[s];
                if (shape == null) continue;
                int first = lanes.SegmentLaneStart[s], end = lanes.SegmentLaneStart[s + 1];
                var bent = new Dictionary<int, Polyline>(); // by strip, the way its lane runs
                for (int i = first; i < end; i++)
                {
                    NetLane lane = lanes.Lanes[i];
                    // A turn pocket's traffic keeps to the lane it widens out of until its taper, which no stop reaches.
                    NetLane line = lane.Pocket ? lanes.Lanes[lane.PocketParent] : lane;
                    if (trafficLane[i] < 0 || !shape.Moves(line.Index)) continue;
                    Polyline path = Bent(shape, line, lane.Pocket ? network.Lanes[trafficLane[i]].Path : null);
                    paths.Add((trafficLane[i], path));
                    if (!lane.Pocket) bent[lane.Index] = path;
                    if (reverseLane[i] >= 0) paths.Add((reverseLane[i], path.Reversed()));
                }

                foreach (TramStopShape.Stretch stretch in shape.Stretches)
                {
                    var ids = new List<int>();
                    var from = new List<float>();
                    var to = new List<float>();
                    foreach (int strip in stretch.Strips)
                    {
                        if (!bent.TryGetValue(strip, out Polyline path)) continue;
                        NetLane lane = lanes.Lanes[first + strip];
                        float a = AlongAt(shape, lane, path, stretch.From), b = AlongAt(shape, lane, path, stretch.To);
                        ids.Add(trafficLane[first + strip]);
                        from.Add(math.min(a, b));
                        to.Add(math.max(a, b));
                    }

                    if (ids.Count > 1) shared.Add(new SharedStretch { Lanes = ids.ToArray(), From = from.ToArray(), To = to.ToArray() });
                }
            }

            if (paths.Count > 0) network.BendLanes(paths, shared);
        }

        /// <summary>Whether a lane's line runs against its street's curve.</summary>
        static bool RunsBack(in NetLane lane) => lane.Direction == LaneDirection.Backward;

        /// <summary>A lane's path moved sideways as the shape says: along its own line, or <paramref name="along"/> (a turn pocket's) with it.</summary>
        static Polyline Bent(TramStopShape shape, in NetLane lane, Polyline along)
        {
            int steps = math.clamp((int)math.ceil(lane.Length / Spacing), 2, 1024);
            var points = new float3[steps + 1];
            bool back = RunsBack(lane);
            for (int i = 0; i <= steps; i++)
            {
                float v = i / (float)steps;
                float shift = shape.PathShift(lane.Index, shape.MetresAt(CurveParameter(shape, back, v)));
                float3 p = along == null ? lane.Curve.Position(v) : along.PointAt(v * along.Length);
                points[i] = shift == 0f ? p : p + lane.Curve.Right(v) * (back ? -shift : shift);
            }

            return new Polyline(points);
        }

        static float CurveParameter(TramStopShape shape, bool back, float v) =>
            back ? shape.T1 - (shape.T1 - shape.T0) * v : shape.T0 + (shape.T1 - shape.T0) * v;

        /// <summary>Metres along a lane's bent path level with a place <paramref name="metres"/> along its street.</summary>
        static float AlongAt(TramStopShape shape, in NetLane lane, Polyline path, float metres)
        {
            float t = shape.ParameterAt(metres);
            float v = math.saturate((t - shape.T0) / math.max(1e-6f, shape.T1 - shape.T0));
            float x = (RunsBack(lane) ? 1f - v : v) * (path.PointCount - 1);
            int i = math.min((int)x, path.PointCount - 2);
            return math.lerp(path.DistanceOf(i), path.DistanceOf(i + 1), x - i);
        }
    }
}
