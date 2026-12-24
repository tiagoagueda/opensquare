using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The way a line's vehicles would go through some places and back, before the line exists (the line wizard,
    /// issue #715): on the same lanes, profile and pathfinder as a running line's, so it follows wires, gauges and
    /// one-way streets. It only reads the traffic network.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>A way out through some places and back again.</summary>
        public sealed class WizardWay
        {
            /// <summary>The lanes' middles, from the first place to the last, and from the last back to the first.</summary>
            public readonly List<float3> Out = new List<float3>();
            public readonly List<float3> Back = new List<float3>();

            /// <summary>The round's length and its driving time without stops.</summary>
            public double Metres, Seconds;

            /// <summary>The leg that is cut, by the places' order from 0, -1 the depot; both 0 when none is.</summary>
            public int CutFrom, CutTo;

            /// <summary>How far the vehicles got before the cut, to tell the vehicle that got furthest.</summary>
            public int Reached;

            public bool Whole => CutFrom == CutTo;
        }

        /// <summary>What turning back where the line goes on is held to cost, seconds: only where there is no other way.</summary>
        const float TurnBackSeconds = 60f;

        /// <summary>Rounds this near each other in time, seconds, are as quick: then the vehicles call at a place before they turn round past it, not after.</summary>
        const float AsQuickSeconds = 1f;

        /// <summary>
        /// The quickest way for <paramref name="vehicleType"/> from the first of <paramref name="places"/> through the rest in order
        /// and back, of the lanes beside each. With a <paramref name="depot"/> gate, its vehicles must get from there to the
        /// first place and home again. Without a network to route on (no roads yet) the ways are straight.
        /// </summary>
        public static WizardWay WayThrough(TrafficSim sim, LaneLocator locator, string vehicleType, float2? depot, IReadOnlyList<float3> places)
        {
            var way = new WizardWay();
            int n = places.Count;
            if (n < 2) return way;
            if (sim == null || locator == null)
            {
                for (int i = 0; i < n; i++) way.Out.Add(places[i]);
                for (int i = n - 1; i >= 0; i--) way.Back.Add(places[i]);
                for (int i = 1; i < n; i++) way.Metres += 2.0 * math.distance(places[i - 1].xz, places[i].xz) * StreetDetour;
                way.Seconds = way.Metres / RunningSpeed;
                return way;
            }

            var input = new BusLineInput { Shape = LineShape.TwoWay, VehicleType = vehicleType, Depot = (0, depot ?? places[0].xz), Buses = 1 };
            for (int i = 0; i < n; i++) input.Stops.Add((i + 1, places[i].xz));
            Line line = Build(locator, input);
            var points = new Point[n];
            for (int i = 0; i < n; i++) points[i] = Locate(locator, line, i + 1, places[i].xz, StopReach, places[i].y);

            // The round: out through the places, back through them, and home to the first.
            int legs = 2 * n - 2;
            int PlaceOf(int step) => step < n ? step : legs - step;
            var cost = new List<float[]>();
            var came = new List<(int from, Route route)[]>();
            var first = new float[points[0].Candidates.Count];
            bool any = false;
            for (int c = 0; c < first.Length; c++)
            {
                first[c] = 0f;
                if (depot.HasValue && !Reaches(sim, line, line.Depot.Candidates, points[0].Candidates[c])) first[c] = float.PositiveInfinity;
                any |= !float.IsInfinity(first[c]);
            }

            if (!any)
            {
                way.CutFrom = -1;
                return way;
            }

            cost.Add(first);
            came.Add(null);
            for (int step = 0; step < legs; step++)
            {
                int from = PlaceOf(step), to = PlaceOf(step + 1);
                List<(int lane, float along)> starts = points[from].Candidates, ends = points[to].Candidates;
                float[] before = cost[step];
                var next = new float[ends.Count];
                var steps = new (int from, Route route)[ends.Count];
                var ways = new List<(float total, int from, Route route)>[ends.Count];
                for (int q = 0; q < ends.Count; q++)
                {
                    next[q] = float.PositiveInfinity;
                    ways[q] = new List<(float total, int from, Route route)>();
                }

                float best = float.PositiveInfinity;
                int bestAt = 0;
                for (int c = 0; c < before.Length; c++)
                {
                    if (before[c] < best)
                    {
                        best = before[c];
                        bestAt = c;
                    }
                }

                bool turns = ReverseHere(line, step % line.Round.Count);
                any = false;
                for (int c = 0; c < starts.Count; c++)
                {
                    // Where it may turn round, it may leave from the other lanes too.
                    float at = before[c];
                    int arrived = c;
                    if (turns && best + TurnBackSeconds < at)
                    {
                        at = best + TurnBackSeconds;
                        arrived = bestAt;
                    }

                    if (float.IsInfinity(at)) continue;
                    for (int q = 0; q < ends.Count; q++)
                    {
                        Route route = WizardRoute(sim, line, starts[c], ends[q]);
                        if (route == null) continue;
                        ways[q].Add((at + route.Seconds, arrived, route));
                        next[q] = math.min(next[q], at + route.Seconds);
                        any = true;
                    }
                }

                // Of the ways as quick as the quickest, the one that calls at the place soonest.
                for (int q = 0; q < ends.Count; q++)
                {
                    float limit = next[q] + AsQuickSeconds;
                    int chosen = -1;
                    for (int w = 0; w < ways[q].Count; w++)
                    {
                        if (ways[q][w].total > limit) continue;
                        float sooner = chosen < 0 ? -1f : before[ways[q][w].from] - before[ways[q][chosen].from];
                        if (sooner < 0f || (sooner == 0f && ways[q][w].total < ways[q][chosen].total)) chosen = w;
                    }

                    if (chosen < 0) continue;
                    next[q] = ways[q][chosen].total;
                    steps[q] = (ways[q][chosen].from, ways[q][chosen].route);
                }

                if (!any)
                {
                    way.CutFrom = from;
                    way.CutTo = to;
                    way.Reached = step + 1;
                    return way;
                }

                cost.Add(next);
                came.Add(steps);
            }

            // Home to the depot from where the round ends, from any lane it can turn to.
            if (depot.HasValue)
            {
                bool home = false;
                for (int c = 0; c < points[0].Candidates.Count && !home; c++)
                {
                    if (float.IsInfinity(cost[legs][c])) continue;
                    foreach ((int, float) q in line.Depot.Candidates) home |= Routes(sim, line, points[0].Candidates[c].lane, points[0].Candidates[c].along, q.Item1, q.Item2);
                }

                if (!home && !ReverseHere(line, 0))
                {
                    way.CutTo = -1;
                    way.Reached = legs + 1;
                    return way;
                }
            }

            int last = 0;
            for (int c = 1; c < cost[legs].Length; c++) if (cost[legs][c] < cost[legs][last]) last = c;
            var routes = new Route[legs];
            for (int step = legs; step > 0; step--)
            {
                routes[step - 1] = came[step][last].route;
                last = came[step][last].from;
            }

            for (int step = 0; step < legs; step++)
            {
                List<float3> path = step < n - 1 ? way.Out : way.Back;
                int had = path.Count;
                AppendRoute(path, sim.Network, routes[step]);
                for (int i = math.max(1, had); i < path.Count; i++) way.Metres += math.distance(path[i - 1], path[i]);
                way.Seconds += routes[step].Seconds;
            }

            return way;
        }

        /// <summary>Whether a vehicle of a line can get from any of <paramref name="starts"/> to <paramref name="end"/>.</summary>
        static bool Reaches(TrafficSim sim, Line line, List<(int lane, float along)> starts, (int lane, float along) end)
        {
            foreach ((int lane, float along) s in starts)
            {
                if (Routes(sim, line, s.lane, s.along, end.lane, end.along)) return true;
            }

            return false;
        }

        static Route WizardRoute(TrafficSim sim, Line line, (int lane, float along) from, (int lane, float along) to) =>
            sim.Pathfinder.Find(line.Travel, line.Profile.MaxSpeed, from.lane, from.along, to.lane, to.along, line.Profile.BannedTurns, line.Profile.LaneFilter,
                VehicleClasses.None, line.Profile.RoadClassCost)
            ?? (line.OffWire == null ? null
                : sim.Pathfinder.Find(line.Travel, line.OffWire.MaxSpeed, from.lane, from.along, to.lane, to.along, null, line.OffWire.LaneFilter));

        /// <summary>Adds the lanes' middles along a route.</summary>
        static void AppendRoute(List<float3> points, TrafficNetwork network, Route route)
        {
            for (int s = 0; s < route.Steps.Count; s++)
            {
                Polyline path = network.PathOf(route.Steps[s].Traversable);
                float a = s == 0 ? route.StartOffset : 0f;
                float b = s == route.Steps.Count - 1 ? route.EndOffset : path.Length;
                AppendPart(points, path, math.clamp(a, 0f, path.Length), math.clamp(b, 0f, path.Length));
            }
        }
    }
}
