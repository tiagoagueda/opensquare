using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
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
                    if (!lane.Pocket) SlowInTapers(shape, lane, path, network.Lanes[trafficLane[i]], reverseLane[i] < 0 ? null : network.Lanes[reverseLane[i]]);
                }

                KeepKerbsClear(shape, lanes, network, trafficLane, first, end);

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

        /// <summary>The sideways push of a taper that a driver takes without a thought, m/s²: 32 km/h round <see cref="TramStopShape.LaneRadius"/> (#1322).</summary>
        const float TaperPush = 2f;

        /// <summary>The slowest a taper makes road traffic, m/s: 15 km/h, where a short street leaves it short (#1322).</summary>
        const float SlowestTaper = 15f / 3.6f;

        /// <summary>
        /// A lane's bends off its line and back round a stop are run at the speed of their radius (#1322), like a bend of the
        /// street (<see cref="Lane.Curves"/>): trams by <see cref="TramCurves.CurveSpeed"/>, cars and buses by
        /// <see cref="TaperPush"/>. Bicycles keep their speed.
        /// </summary>
        static void SlowInTapers(TramStopShape shape, in NetLane lane, Polyline path, Lane forth, Lane back)
        {
            if (forth.Kind != LaneKind.Tram && forth.Kind != LaneKind.Driving && forth.Kind != LaneKind.Bus) return;
            List<(float from, float to, float radius)> tapers = shape.Tapers(lane.Index);
            if (tapers.Count == 0) return;
            List<SpeedStretch> there = null, returning = null;
            foreach ((float from, float to, float radius) in tapers)
            {
                float speed = forth.Kind == LaneKind.Tram
                    ? TramCurves.CurveSpeed(radius, lane.GaugeMm, forth.SpeedLimit)
                    : math.min(forth.SpeedLimit, math.max(SlowestTaper, math.sqrt(TaperPush * radius)));
                if (speed >= forth.SpeedLimit) continue;
                float a = AlongAt(shape, lane, path, from), b = AlongAt(shape, lane, path, to);
                (there ??= new List<SpeedStretch>()).Add(new SpeedStretch(math.min(a, b), math.max(a, b), speed));
                if (back != null) (returning ??= new List<SpeedStretch>()).Add(new SpeedStretch(path.Length - math.max(a, b), path.Length - math.min(a, b), speed));
            }

            forth.Curves = WithCurves(forth.Curves, there);
            if (back != null) back.Curves = WithCurves(back.Curves, returning);
        }

        /// <summary>
        /// Cars and buses slow over the road raised to a kerbside tram stop's platform (#1562, C1,
        /// <see cref="LaneNetwork.RaisedRoads"/>), as over a speed table: a stretch of lower speed on the lanes it lies
        /// across (<see cref="Lane.Curves"/>). Trams and bicycles keep their speed.
        /// </summary>
        static void SlowOverRaisedRoads(LaneNetwork lanes, TrafficNetwork network, int[] trafficLane, int[] reverseLane)
        {
            if (lanes.RaisedRoads == null) return;
            for (int s = 0; s < lanes.RaisedRoads.Length; s++)
            {
                Transit.RaisedRoad[] raised = lanes.RaisedRoads[s];
                if (raised == null) continue;
                for (int i = lanes.SegmentLaneStart[s]; i < lanes.SegmentLaneStart[s + 1]; i++)
                {
                    NetLane lane = lanes.Lanes[i];
                    if (lane.Pocket || trafficLane[i] < 0) continue;
                    // A lane running against the street's curve starts at its end.
                    bool against = lane.Direction == LaneDirection.Backward;
                    Slow(network.Lanes[trafficLane[i]], lane.Index, against);
                    if (reverseLane[i] >= 0) Slow(network.Lanes[reverseLane[i]], lane.Index, !against);
                }

                void Slow(Lane lane, int strip, bool against)
                {
                    if (lane.Kind != LaneKind.Driving && lane.Kind != LaneKind.Bus) return;
                    List<SpeedStretch> slow = null;
                    foreach (Transit.RaisedRoad r in raised)
                    {
                        if (!r.Covers(strip) || !(r.Speed > 0f) || r.Speed >= lane.SpeedLimit) continue;
                        float from = against ? 1f - r.To : r.From, to = against ? 1f - r.From : r.To;
                        (slow ??= new List<SpeedStretch>()).Add(new SpeedStretch(math.saturate(from) * lane.Length, math.saturate(to) * lane.Length, r.Speed));
                    }

                    lane.Curves = WithCurves(lane.Curves, slow);
                }
            }
        }

        /// <summary>
        /// Trains slow down for a tunnel entrance without a long enough hood (#1679, <see cref="LaneNetwork.TunnelMouths"/>):
        /// a stretch of lower speed from the front of its hood to just inside, on the tracks run into it, either way. It may
        /// start before the lane does (the hood stands on the track before): <c>TrafficSim.TunnelMouths</c> looks that far on.
        /// </summary>
        static void SlowAtTunnelMouths(LaneNetwork lanes, TrafficNetwork network, int[] trafficLane, int[] reverseLane)
        {
            if (lanes.TunnelMouths == null) return;
            for (int s = 0; s < lanes.TunnelMouths.Length; s++)
            {
                Underground.TunnelMouth[] mouths = lanes.TunnelMouths[s];
                if (mouths == null) continue;
                for (int i = lanes.SegmentLaneStart[s]; i < lanes.SegmentLaneStart[s + 1]; i++)
                {
                    if (lanes.Lanes[i].Type != LaneType.Rail || trafficLane[i] < 0) continue;
                    bool forward = lanes.Lanes[i].Direction != LaneDirection.Backward;
                    Slow(network.Lanes[trafficLane[i]], forward);
                    if (reverseLane[i] >= 0) Slow(network.Lanes[reverseLane[i]], !forward);
                }

                void Slow(Lane lane, bool forward)
                {
                    List<SpeedStretch> slow = null;
                    foreach (Underground.TunnelMouth m in mouths)
                    {
                        if (m.Forward == forward && m.Speed > 0f && m.Speed < lane.SpeedLimit) (slow ??= new List<SpeedStretch>()).Add(Underground.TunnelMouths.Stretch(m, lane.Length));
                    }

                    lane.Curves = WithCurves(lane.Curves, slow);
                }
            }
        }

        static IReadOnlyList<SpeedStretch> WithCurves(IReadOnlyList<SpeedStretch> curves, List<SpeedStretch> tapers)
        {
            if (tapers == null) return curves;
            if (curves != null) tapers.AddRange(curves);
            tapers.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To));
            return tapers.ToArray();
        }

        /// <summary>No bays where a stop takes a parking lane or leads the traffic away from it (#1322, <see cref="TramStopShape.NoParking"/>), besides those closed already.</summary>
        static void KeepKerbsClear(TramStopShape shape, LaneNetwork lanes, TrafficNetwork network, int[] trafficLane, int first, int end)
        {
            for (int i = first; i < end; i++)
            {
                NetLane lane = lanes.Lanes[i];
                if (lane.Type != LaneType.Parking || trafficLane[i] < 0 || lane.Index >= shape.StripCount) continue;
                List<float2> closed = shape.NoParking(lane.Index, LaneType.Parking.MinWidth());
                if (closed.Count == 0) continue;
                Lane kerb = network.Lanes[trafficLane[i]];
                var stretches = new List<KerbStretch>();
                if (kerb.NoParking != null) stretches.AddRange(kerb.NoParking);
                foreach (float2 c in closed)
                {
                    float a = AlongAt(shape, lane, kerb.Path, c.x), b = AlongAt(shape, lane, kerb.Path, c.y);
                    stretches.Add(new KerbStretch(math.min(a, b), math.max(a, b)));
                }

                stretches.Sort((a, b) => a.From.CompareTo(b.From));
                for (int k = stretches.Count - 1; k > 0; k--)
                {
                    if (stretches[k].From > stretches[k - 1].To) continue;
                    stretches[k - 1] = new KerbStretch(stretches[k - 1].From, math.max(stretches[k - 1].To, stretches[k].To));
                    stretches.RemoveAt(k);
                }

                kerb.NoParking = stretches;
            }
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
