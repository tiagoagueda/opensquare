using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Core;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;
using TrafficNet = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficLane = OpenSquare.Core.Traffic.Lane;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.UI
{
    /// <summary>
    /// The audit's drive pass (#1240), with <c>-osnetauditdrive N</c>: after the route pass, N cars are put on the
    /// game's own traffic between the exit-to-entry routes the route pass sampled, the simulation runs at its fastest speed
    /// for a bounded game time, and drive.tsv says how each car fared. The sampling, stuck detection and writing are
    /// Unity-free (<see cref="DrivePairs"/>, <see cref="DriveStuckWatch"/>, <see cref="DriveTsv"/>, <see cref="DriveSummary"/>);
    /// this adds the trips to the running traffic and watches them. docs/ROADS.md, "The drive pass".
    /// </summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>Game minutes driven unless <c>-osnetauditdrivetime minutes</c> says otherwise.</summary>
        const double DriveMinutesDefault = 30.0;

        /// <summary>A car not moving for this long, game seconds, is stuck.</summary>
        const double DriveStuckSeconds = 120.0;

        /// <summary>The cars leave within this many game seconds of the start, so they do not all stand on one lane at once.</summary>
        const int DriveSpreadSeconds = 300;

        /// <summary>The pass stops after this many minutes of real time, whatever the game time reached.</summary>
        const double DriveWallMinutes = 120.0;

        /// <summary>The player log gets a line this often, in minutes of real time: a stalled pass shows there.</summary>
        const double DriveReportMinutes = 5.0;

        /// <summary>Metres in from a lane's ends that a car starts and ends its trip.</summary>
        const float DriveEndInset = 2f;

        /// <summary>The traffic is looked at this often, in ticks.</summary>
        const int DrivePollTicks = 15;

        static bool DrivePassWanted => DriveCount() > 0;

        /// <summary><c>-osnetauditdrive N</c>: how many cars; 0 for none.</summary>
        static int DriveCount()
        {
            string value = DevCommandLine.Value("-osnetauditdrive");
            return value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : 0;
        }

        /// <summary><c>-osnetauditdrivetime minutes</c>: game minutes to drive.</summary>
        static double DriveMinutes()
        {
            string value = DevCommandLine.Value("-osnetauditdrivetime");
            return value != null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double m) && m > 0 ? m : DriveMinutesDefault;
        }

        /// <summary>One car being watched: what the report says of it, and the agent that is it.</summary>
        sealed class DriveRun
        {
            public DriveCar Report;
            public TrafficAgent Agent;
            public Route LastRoute;
            public int RouteSerial;
        }

        IEnumerator DrivePass()
        {
            int wanted = DriveCount();
            m_DriveSegments = null;
            var watch = Stopwatch.StartNew();
            TrafficSim sim = TrafficSystem.Of(m_Em.World);
            if (sim == null)
            {
                Line("Drive pass (#1240): no traffic running, no cars driven");
                yield break;
            }

            TrafficNet network = sim.Network;
            uint seed = 1u;
            using (EntityQuery query = m_Em.CreateEntityQuery(typeof(SimClock)))
            {
                if (query.TryGetSingleton(out SimClock clock)) seed = clock.WorldSeed;
            }

            // The pairs are the exit-to-entry routes the route pass sampled and found OSM joins, so the cars measure the
            // network and not random lanes. Without a route pass, the old way: random pairs of motorway and trunk lanes.
            List<DrivePair> pairs = DrivePairs.FromRoutes(m_RouteSamples, wanted, seed ^ 0x1240u, DriveSpreadSeconds * SimConstants.TicksPerSecond);
            string drawn = "sampled exit-to-entry routes that OSM joins";
            if (pairs.Count == 0)
            {
                drawn = "random pairs of motorway and trunk lanes (the route pass sampled no routes)";
                var origins = new List<int>();
                for (int pass = 0; pass < 2 && origins.Count < 2; pass++)
                {
                    bool mainOnly = pass == 0;
                    drawn = mainOnly ? drawn : "random pairs of car lanes (the route pass sampled no routes)";
                    origins.Clear();
                    foreach (TrafficLane lane in network.Lanes)
                    {
                        if (lane.PocketOf >= 0 || lane.Length < 4f * DriveEndInset || !TrafficNet.Allows(lane, TravelMode.Car)) continue;
                        if (mainOnly && lane.RoadClass != Core.Roads.Lanes.RoadClass.Motorway && lane.RoadClass != Core.Roads.Lanes.RoadClass.Trunk) continue;
                        origins.Add(lane.Id);
                    }
                }

                pairs = DrivePairs.Sample(origins, origins, wanted, seed ^ 0x1240u, DriveSpreadSeconds * SimConstants.TicksPerSecond);
            }

            if (pairs.Count == 0)
            {
                Line("Drive pass (#1240): no sampled routes and fewer than two car lanes, no cars driven");
                yield break;
            }

            // The cars, on the live traffic: a trip each, from just inside the start of one lane to just inside the end of another.
            ulong startTick = sim.Tick;
            var runs = new List<DriveRun>(pairs.Count);
            for (int i = 0; i < pairs.Count; i++)
            {
                DrivePair pair = pairs[i];
                TrafficLane from = network.Lanes[pair.Origin], to = network.Lanes[pair.Destination];
                float startAlong = math.min(DriveEndInset, from.Length * 0.5f), endAlong = math.max(0f, to.Length - math.min(DriveEndInset, to.Length * 0.5f));
                float3 a = from.Path.PointAt(startAlong), b = to.Path.PointAt(endAlong);
                var report = new DriveCar
                {
                    Index = i + 1,
                    OriginLane = pair.Origin,
                    DestinationLane = pair.Destination,
                    BreakRank = pair.BreakRank,
                    OriginX = a.x,
                    OriginZ = a.z,
                    DestinationX = b.x,
                    DestinationZ = b.z,
                    DepartSeconds = pair.DepartTicks / (double)SimConstants.TicksPerSecond,
                };
                int id = sim.AddTrip(TravelMode.Car, pair.Origin, startAlong, pair.Destination, endAlong, startTick + (ulong)pair.DepartTicks);
                var run = new DriveRun { Report = report };
                if (id < 0)
                {
                    report.Outcome = DriveOutcome.NoRoute;
                }
                else
                {
                    run.Agent = sim.Agents[id];
                    report.RouteFound = true;
                    report.FreeFlowSeconds = run.Agent.Route.Seconds;
                    report.RouteMetres = DriveRouteMetres(network, run.Agent.Route);
                    run.LastRoute = run.Agent.Route;
                    report.Outcome = DriveOutcome.NotLeft;
                }

                runs.Add(run);
            }

            int active = 0;
            foreach (DriveRun run in runs) if (run.Agent != null) active++;
            Debug.Log(LogPrefix + $"drive pass: {pairs.Count} cars on {drawn}, {active} with a route; driving {DriveMinutes():0} game min");
            Phase("drive", pairs.Count);

            // Run the simulation at its fastest speed, looking at it every few ticks.
            int speedBefore = GameSpeed.Multiplier;
            ulong limit = (ulong)(DriveMinutes() * 60.0 * SimConstants.TicksPerSecond);
            var still = new DriveStuckWatch(DriveStuckSeconds);
            TrafficStats stats = sim.Stats;
            int stuck0 = stats.StuckRemovals, grid0 = stats.GridlockRemovals, edit0 = stats.EditRemovals, flood0 = stats.FloodRemovals;
            var pace = new DrivePace(limit, DrivePollTicks, DriveWallMinutes, DriveReportMinutes);
            string stopped = null;
            var wall = Stopwatch.StartNew();
            var removedNow = new List<DriveRun>();
            try
            {
                GameSpeed.Multiplier = GameSpeed.Fastest;
                GameSpeed.Paused = false;
                while (true)
                {
                    yield return null;
                    if (!ReferenceEquals(TrafficSystem.Of(m_Em.World), sim))
                    {
                        stopped = "the traffic was rebuilt";
                        break;
                    }

                    // The real time is asked on every frame, ticks or none: a stalled simulation still ends the pass (#1238).
                    ulong ran = sim.Tick - startTick;
                    double real = wall.Elapsed.TotalMinutes;
                    double now = ran / (double)SimConstants.TicksPerSecond;
                    if (pace.ReportDue(real))
                    {
                        Debug.Log(LogPrefix + $"drive pass: {m_PhaseDone} of {pairs.Count} cars done, {ran} ticks run ({now / 60.0:0.0} of {DriveMinutes():0} game min) after {real:0} min of real time");
                    }

                    DriveStep step = pace.Next(ran, real);
                    if (step == DriveStep.Wait) continue;
                    removedNow.Clear();
                    int open = 0;
                    foreach (DriveRun run in runs)
                    {
                        TrafficAgent agent = run.Agent;
                        if (agent == null || run.Report.Outcome == DriveOutcome.Arrived || run.Report.Outcome == DriveOutcome.Removed) continue;
                        if (agent.Finished)
                        {
                            if (agent.Arrived)
                            {
                                run.Report.Outcome = DriveOutcome.Arrived;
                                run.Report.Seconds = (agent.FinishTick - agent.SpawnTick) / (double)SimConstants.TicksPerSecond;
                            }
                            else
                            {
                                run.Report.Outcome = DriveOutcome.Removed;
                                removedNow.Add(run);
                            }

                            continue;
                        }

                        open++;
                        if (!agent.Spawned) continue;
                        if (!ReferenceEquals(agent.Route, run.LastRoute))
                        {
                            run.LastRoute = agent.Route;
                            run.RouteSerial++;
                        }

                        still.Update(run.Report.Index, agent.Step + 4096 * run.RouteSerial, sim.CurrentDistance(agent), now);
                    }

                    if (removedNow.Count > 0)
                    {
                        List<string> reasons = DriveReasons.Assign(removedNow.Count, stats.StuckRemovals - stuck0, stats.GridlockRemovals - grid0,
                            stats.EditRemovals - edit0, stats.FloodRemovals - flood0);
                        for (int i = 0; i < removedNow.Count; i++) removedNow[i].Report.Reason = reasons[i];
                        stuck0 = stats.StuckRemovals;
                        grid0 = stats.GridlockRemovals;
                        edit0 = stats.EditRemovals;
                        flood0 = stats.FloodRemovals;
                    }

                    m_PhaseDone = pairs.Count - open;
                    if (open == 0) break;
                    if (step == DriveStep.End)
                    {
                        if (pace.OutOfRealTime) stopped = $"stopped after {DriveWallMinutes:0} min of real time, {now / 60.0:0.0} game min driven";
                        break;
                    }
                }
            }
            finally
            {
                GameSpeed.Paused = true; // the pictures that follow must not move
                GameSpeed.Multiplier = speedBefore;
            }

            // What is left: stuck, or still moving; take the cars off so the pictures show an empty road.
            double end = (sim.Tick - startTick) / (double)SimConstants.TicksPerSecond;
            var cars = new List<DriveCar>(runs.Count);
            foreach (DriveRun run in runs)
            {
                DriveCar report = run.Report;
                TrafficAgent agent = run.Agent;
                if (agent != null && report.Outcome == DriveOutcome.NotLeft && agent.Spawned && !agent.Finished)
                {
                    report.Outcome = still.IsStuck(report.Index, end) && !agent.Standing ? DriveOutcome.Stuck : DriveOutcome.Moving;
                    NoteLastPlace(report, agent, sim);
                }

                report.StillSeconds = Math.Max(still.StillFor(report.Index), still.StillSince(report.Index, end));
                if (agent != null && !agent.Finished) sim.Remove(agent);
                cars.Add(report);
            }

            using (var tsv = new StreamWriter(Path.Combine(m_Folder, "drive.tsv"), false, new UTF8Encoding(false), 1 << 16))
            {
                tsv.WriteLine(DriveTsv.Header);
                foreach (DriveCar car in cars) tsv.WriteLine(DriveTsv.Line(car));
            }

            foreach (string line in DriveSummary.Lines(cars, end, DriveStuckSeconds)) Line(line);
            Line("  drive.tsv has one line a car; the pairs are drawn from {1} by the world seed (same game, same cars); no-route cars carry the break id of breaks.tsv where the route pass named one; {0}",
                stopped ?? "ran to the game time asked (-osnetauditdrivetime) or until every car was done", drawn);
            Line("  the reasons a car was removed are the traffic's own counters (traffic stats); with two kinds in one look, which car got which is a guess");
            Timed("drive", watch);
        }

        /// <summary>Where a car still on the road at the end is: its place, lane or turn, and road segment.</summary>
        void NoteLastPlace(DriveCar report, TrafficAgent agent, TrafficSim sim)
        {
            if (agent.Route == null || agent.Step < 0 || agent.Step >= agent.Route.Steps.Count) return;
            TrafficNet network = sim.Network;
            int on = agent.Route.Steps[agent.Step].Traversable;
            float3 at = network.PathOf(on).PointAt(math.clamp(sim.CurrentDistance(agent), 0f, network.LengthOf(on)));
            report.OnRoad = true;
            report.OnTurn = network.IsTurnTraversable(on);
            report.LastX = at.x;
            report.LastY = at.y;
            report.LastZ = at.z;
            report.LastLane = report.OnTurn ? network.Turns[on - network.LaneTraversable(network.Lanes.Count)].ToLane : on;
            report.LastSegment = SegmentEntityOf(report.LastLane, network.Lanes.Count);
        }

        // The road segment of each traffic lane, read when the first car left on the road asks.
        int[] m_DriveSegments;

        /// <summary>The road segment a traffic lane is of, as audit.tsv numbers them; -1 when the roads have changed since the traffic was built.</summary>
        int SegmentEntityOf(int lane, int lanes)
        {
            if (m_DriveSegments == null)
            {
                LaneNetworkSingleton singleton = LaneNetworkSystem.Get(m_Em);
                int[] roadLanes = singleton?.Network == null ? Array.Empty<int>() : TrafficNetworkAdapter.Build(singleton.Network).RoadLane;
                m_DriveSegments = new int[roadLanes.Length];
                for (int i = 0; i < roadLanes.Length; i++)
                {
                    int segment = roadLanes[i] < 0 ? -1 : singleton.Network.Lanes[roadLanes[i]].Segment;
                    m_DriveSegments[i] = segment >= 0 && segment < singleton.Segments.Length ? singleton.Segments[segment].Index : -1;
                }
            }

            return lane >= 0 && m_DriveSegments.Length == lanes ? m_DriveSegments[lane] : -1;
        }

        /// <summary>Metres a route drives, from where it starts on its first step to where it ends on its last.</summary>
        static double DriveRouteMetres(TrafficNet network, Route route)
        {
            if (route == null || route.Steps.Count == 0) return 0;
            double metres = 0;
            foreach (RouteStep step in route.Steps) metres += network.LengthOf(step.Traversable);
            RouteStep last = route.Steps[route.Steps.Count - 1];
            return Math.Max(0.0, metres - route.StartOffset - (network.LengthOf(last.Traversable) - route.EndOffset));
        }
    }
}
