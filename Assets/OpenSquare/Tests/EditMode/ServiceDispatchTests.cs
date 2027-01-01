using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>Service vehicles' dispatch layer, pure part (issue #281, docs/design/SERVICES.md "Service vehicles").</summary>
    public class ServiceDispatchTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        static ServiceRegistry Registry(int count = 1)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("waste", "Waste"));
            r.Register(new ServiceCategory("health", "Healthcare"));
            r.Register(new ServiceType
            {
                Id = "waste.depot", CategoryId = "waste", Capacity = 1000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = count, Kind = "refuse", LengthMetres = 9f, SpeedKmh = 36f, ServiceSeconds = 30 },
            });
            r.Register(new ServiceType { Id = "health.clinic", CategoryId = "health", Capacity = 100, RangeMetres = 1000 });
            return r;
        }

        static ServicePoint Depot(ServiceRegistry r, int id, float x, float z, int staffingBp = 10_000, bool open = true) =>
            new ServicePoint { Id = id, TypeKey = r.Find("waste.depot").Key, X = x, Z = z, StaffingBp = staffingBp, Open = open };

        sealed class Log : ServiceJobHandler
        {
            public readonly List<string> Lines = new List<string>();
            public override void Arrived(ServiceDispatcher d, ServiceJob job, ulong tick) => Lines.Add($"{tick} arrived {job.Id} from {job.Building}");
            public override void Completed(ServiceDispatcher d, ServiceJob job, ulong tick) => Lines.Add($"{tick} completed {job.Id}");
            public override void Returned(ServiceDispatcher d, ServiceJob job, ulong tick) => Lines.Add($"{tick} returned {job.Id}");
            public override void Failed(ServiceDispatcher d, ServiceJob job, ServiceJobEnd why, ulong tick) => Lines.Add($"{tick} failed {job.Id} {why}");
        }

        /// <summary>Traffic stand-in: every drive is an agent, ended by hand.</summary>
        sealed class FakeRoads : IServiceRoads
        {
            public readonly List<(int agent, bool emergency, float toX, float toZ)> Drives = new List<(int, bool, float, float)>();
            public int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick)
            {
                Drives.Add((Drives.Count, emergency, toX, toZ));
                return Drives.Count - 1;
            }
        }

        static ServiceCall Call(float x, float z, bool emergency = false) => new ServiceCall { Category = "waste", X = x, Z = z, Emergency = emergency };

        static void Run(ServiceDispatcher d, ulong from, ulong to, IServiceRoads roads = null)
        {
            for (ulong t = from; t <= to; t++) d.Update(t, roads);
        }

        [Test]
        public void TheNearestBuildingAnswersAndTheRunGoesOutWorksAndComesBack()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("waste", log);
            d.SetBuildings(new[] { Depot(r, 1, 0, 0), Depot(r, 2, 900, 0) }, r);
            long job = d.Call(Call(1000, 0), 0);
            d.Update(0, null);
            Assert.That(d.Job(job).Building, Is.EqualTo(2), "the depot 100 m away, not the one 1 km away");
            Assert.That(d.Free(2), Is.Zero);
            Assert.That(d.Free(1), Is.EqualTo(1));

            // 100 m at 10 m/s, times 1.3: 13 s out; 30 s on site; 13 s back.
            ulong outTicks = ServiceDispatcher.EstimateTicks(r.Find("waste.depot").Vehicles, 900, 0, 1000, 0);
            Assert.That(outTicks, Is.EqualTo(13 * Second));
            Run(d, 1, 13 * Second + 30 * Second + 13 * Second);
            Assert.That(log.Lines, Is.EqualTo(new[]
            {
                $"{13 * Second} arrived {job} from 2",
                $"{43 * Second} completed {job}",
                $"{56 * Second} returned {job}",
            }));
            Assert.That(d.VehiclesOut, Is.Zero);
            Assert.That(d.Job(job), Is.Null);
            Assert.That(d.Stats.Completed, Is.EqualTo(1));
            Assert.That(d.Stats.ResponseTicks, Is.EqualTo(13 * Second));
        }

        [Test]
        public void CallsWaitForAFreeVehicleEmergenciesFirst()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            long first = d.Call(Call(10, 0), 0);
            d.Update(0, null);
            long ordinary = d.Call(Call(10, 0), 1);
            long urgent = d.Call(Call(10, 0, emergency: true), 2);
            d.Update(2, null);
            Assert.That(d.Job(first).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            Assert.That(d.Waiting, Is.EqualTo(2));

            Run(d, 3, 200 * Second);
            Assert.That(d.Job(first), Is.Null);
            Assert.That(d.Stats.Dispatched, Is.EqualTo(3));
            Assert.That(d.Job(ordinary), Is.Null);
            Assert.That(d.Job(urgent), Is.Null);
        }

        [Test]
        public void TheUrgentCallTakesTheVehicleThatComesBack()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            d.Call(Call(10, 0), 0);
            d.Update(0, null);
            long ordinary = d.Call(Call(10, 0), 1);
            long urgent = d.Call(Call(10, 0, emergency: true), 2);
            ulong t = 2;
            while (d.Job(urgent).Status == ServiceJobStatus.Waiting) d.Update(++t, null);
            Assert.That(d.Job(ordinary).Status, Is.EqualTo(ServiceJobStatus.Waiting));
        }

        [Test]
        public void FleetFollowsCountStaffingAndOpening()
        {
            ServiceRegistry r = Registry(count: 4);
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0, 10_000), Depot(r, 2, 0, 0, 5_100), Depot(r, 3, 0, 0, 0), Depot(r, 4, 0, 0, 10_000, open: false) }, r);
            Assert.That(d.Fleet(1), Is.EqualTo(4));
            Assert.That(d.Fleet(2), Is.EqualTo(3), "rounded up");
            Assert.That(d.Fleet(3), Is.Zero);
            Assert.That(d.Fleet(4), Is.Zero);
        }

        [Test]
        public void ACallWithNoFleetFailsAndOneThatWaitsTooLongExpires()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("waste", log);
            d.SetBuildings(Array.Empty<ServicePoint>(), r);
            long none = d.Call(Call(0, 0), 0);
            d.Update(0, null);
            Assert.That(log.Lines, Is.EqualTo(new[] { $"0 failed {none} NoFleet" }));

            log.Lines.Clear();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0, open: false) }, r);
            ServiceCall c = Call(0, 0);
            c.ExpiresAfterTicks = 10;
            long late = d.Call(c, 1);
            Run(d, 1, 20);
            Assert.That(log.Lines, Is.EqualTo(new[] { $"11 failed {late} Expired" }), "a closed depot is still a fleet: the call waits, then expires");
        }

        [Test]
        public void VehiclesDriveThroughTrafficAndRunBlueLightsOnlyToEmergencies()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("fire.call", log);
            var roads = new FakeRoads();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            ServiceCall c = Call(500, 0, emergency: true);
            c.Kind = "fire.call";
            c.ServiceSeconds = 2;
            long job = d.Call(c, 0);
            d.Update(0, roads);
            Assert.That(roads.Drives, Has.Count.EqualTo(1));
            Assert.That(roads.Drives[0].emergency, Is.True);
            Assert.That(d.IsEmergency(0), Is.True);
            Assert.That(d.VehicleOfAgent(0).Job, Is.EqualTo(job));

            Run(d, 1, 1000, roads);
            Assert.That(log.Lines, Is.Empty, "it is still driving: only traffic ends a leg");
            d.DriveEnded(0, 1000);
            d.Update(1001, roads);
            Assert.That(log.Lines, Is.EqualTo(new[] { $"1001 arrived {job} from 1" }));
            Assert.That(d.IsEmergency(0), Is.False);

            Run(d, 1002, 1001 + 2 * Second, roads);
            Assert.That(roads.Drives, Has.Count.EqualTo(2));
            Assert.That(roads.Drives[1].emergency, Is.False, "back at normal speed");
            Assert.That((roads.Drives[1].toX, roads.Drives[1].toZ), Is.EqualTo((0f, 0f)));
            d.DriveEnded(1, 5000);
            d.Update(5000, roads);
            Assert.That(log.Lines[log.Lines.Count - 1], Is.EqualTo($"5000 returned {job}"));
            Assert.That(d.VehiclesOut, Is.Zero);
        }

        [Test]
        public void ACancelledCallTurnsItsVehicleBack()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("waste", log);
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            long job = d.Call(Call(100, 0), 0);
            d.Update(0, null);
            Assert.That(d.Cancel(job, 5), Is.True);
            Run(d, 1, 200 * Second);
            Assert.That(log.Lines, Is.EqualTo(new[] { $"5 failed {job} Cancelled" }));
            Assert.That(d.VehiclesOut, Is.Zero);
            Assert.That(d.Free(1), Is.EqualTo(1));
        }

        [Test]
        public void AVehicleWhoseBuildingWentEndsItsRun()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("waste", log);
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            long job = d.Call(Call(100, 0), 0);
            d.Update(0, null);
            d.SetBuildings(Array.Empty<ServicePoint>(), r);
            Run(d, 1, 200 * Second);
            Assert.That(log.Lines, Has.Count.EqualTo(2), "arrived and completed, never returned");
            Assert.That(d.VehiclesOut, Is.Zero);
            Assert.That(d.Job(job), Is.Null);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ASavedDispatchGoesOnExactlyAsTheRunningOne()
        {
            ServiceRegistry r = Registry(count: 2);
            ServicePoint[] buildings = { Depot(r, 1, 0, 0), Depot(r, 2, 700, 300) };

            ServiceDispatcher Make(Log log)
            {
                var d = new ServiceDispatcher();
                d.Handle("waste", log);
                d.SetBuildings(buildings, r);
                return d;
            }

            void Calls(ServiceDispatcher d, ulong t)
            {
                if (t % (7 * Second) == 0) d.Call(Call(t % 900, (t / 3) % 500, emergency: t % (21 * Second) == 0), t);
            }

            var a = new Log();
            ServiceDispatcher running = Make(a);
            var b = new Log();
            ServiceDispatcher saved = Make(b);
            for (ulong t = 0; t <= 300 * Second; t++)
            {
                Calls(running, t);
                running.Update(t, null);
                Calls(saved, t);
                saved.Update(t, null);
            }

            var stream = new MemoryStream();
            saved.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var loaded = Make(b);
            loaded.Read(new BinaryReader(stream));
            b.Lines.Clear();
            int before = a.Lines.Count;
            for (ulong t = 300 * Second + 1; t <= 900 * Second; t++)
            {
                Calls(running, t);
                running.Update(t, null);
                Calls(loaded, t);
                loaded.Update(t, null);
            }

            Assert.That(b.Lines, Is.EqualTo(a.Lines.GetRange(before, a.Lines.Count - before)));
            Assert.That(b.Lines, Is.Not.Empty);
            Assert.That(loaded.Stats.Completed, Is.EqualTo(running.Stats.Completed));
        }

        /// <summary>Roads with a way or none to each place, how long each takes from each building, and drives ended by hand.</summary>
        sealed class RoadsWithWays : IServiceRoads, IServiceTravelTimes
        {
            /// <summary>Whether there is a way from one x to another.</summary>
            public Func<float, float, bool> Way = (from, to) => true;
            public Func<float, float, float> Seconds = (from, to) => Math.Abs(to - from) / 10f;
            public readonly List<(float from, float to)> Drives = new List<(float, float)>();
            public int Asked;

            public int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick)
            {
                if (!Way(fromX, toX)) return ServiceDispatcher.NoRoute;
                Drives.Add((fromX, toX));
                return Drives.Count - 1;
            }

            public bool TravelTime(ServiceVehicles vehicles, float fromX, float fromZ, float toX, float toZ, out float seconds)
            {
                Asked++;
                seconds = Seconds(fromX, toX);
                return Way(fromX, toX);
            }
        }

        [Test]
        public void AVehicleTrafficLostGoesOnFromWhereItWas()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var roads = new RoadsWithWays();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            long job = d.Call(Call(1000, 0), 0);
            d.Update(0, roads);

            // Stuck in a jam and taken off the road 400 m on.
            d.DriveLost(0, 400, 0, 10);
            d.Update(10, roads);
            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.EnRoute), "it is not there yet");
            Assert.That(roads.Drives[1], Is.EqualTo((400f, 1000f)));

            // A road edit the traffic could not follow, its place known; then one with it unknown: the leg again.
            d.LoseAgents(a => false, 20, a => (700f, 0f));
            d.Update(20, roads);
            Assert.That(roads.Drives[2], Is.EqualTo((700f, 1000f)));
            d.LoseAgents(a => false, 30);
            d.Update(30, roads);
            Assert.That(roads.Drives[3], Is.EqualTo((700f, 1000f)));
            Assert.That(d.Stats.Resumed, Is.EqualTo(3));
            Assert.That(d.Stats.Estimated, Is.Zero, "nothing is timed by an estimate while there is traffic");
            d.DriveEnded(3, 40);
            d.Update(40, roads);
            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.OnSite));
        }

        [Test]
        public void AVehicleLostTooOftenGivesItsCallToAnotherAndAlwaysGetsHome()
        {
            ServiceRegistry r = Registry(count: 1);
            var d = new ServiceDispatcher();
            var roads = new RoadsWithWays();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0), Depot(r, 2, 5000, 0) }, r);
            long job = d.Call(Call(1000, 0), 0);
            d.Update(0, roads);
            Assert.That(d.Job(job).Building, Is.EqualTo(1));
            ulong t = 0;
            for (int k = 0; k <= ServiceDispatcher.MaxRestarts; k++)
            {
                d.DriveLost(roads.Drives.Count - 1, 500, 0, ++t);
                d.Update(t, roads);
            }

            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.Waiting));
            Assert.That(d.Vehicle(1).Leg, Is.EqualTo(ServiceVehicleLeg.Returning));
            Run(d, t + 1, t + ServiceDispatcher.RetrySeconds * Second, roads);
            Assert.That(d.Job(job).Building, Is.EqualTo(2), "the other depot's vehicle");

            // On its way home it is lost again and again: in the end it is timed, and gets there.
            t += ServiceDispatcher.RetrySeconds * Second;
            for (int k = 0; k <= ServiceDispatcher.MaxRestarts; k++)
            {
                d.DriveLost(d.Vehicle(1).Agent, 500, 0, ++t);
                d.Update(t, roads);
            }

            Assert.That(d.Vehicle(1).Agent, Is.EqualTo(-1));
            Run(d, t + 1, t + 100 * Second, roads);
            Assert.That(d.Vehicle(1), Is.Null);
            Assert.That(d.Free(1), Is.EqualTo(1));
        }

        [Test]
        public void ABuildingWithNoWayToACallHasNoVehicleForIt()
        {
            ServiceRegistry r = Registry(count: 1);
            var d = new ServiceDispatcher();
            var log = new Log();
            d.Handle("waste", log);
            bool ferry = false;
            var roads = new RoadsWithWays { Way = (from, to) => ferry || (from < 5000) == (to < 5000) };
            d.SetBuildings(new[] { Depot(r, 1, 0, 0), Depot(r, 2, 12_000, 0) }, r);

            // The nearer depot is over the water; the other is on its side.
            long there = d.Call(Call(5500, 0), 0);
            long here = d.Call(Call(4800, 0), 0);
            d.Update(0, roads);
            Assert.That(d.Job(there).Building, Is.EqualTo(2));
            Assert.That(d.Job(here).Building, Is.EqualTo(1));

            // Nobody can get there: it waits, and gives up in time, never served by an estimate.
            d = new ServiceDispatcher();
            d.Handle("waste", log);
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            ServiceCall c = Call(6000, 0);
            c.ExpiresAfterTicks = 100 * Second;
            long lost = d.Call(c, 0);
            Run(d, 0, 99 * Second, roads);
            Assert.That(d.Job(lost).Status, Is.EqualTo(ServiceJobStatus.Waiting));
            Assert.That(d.VehiclesOut, Is.Zero);
            d.Update(100 * Second, roads);
            Assert.That(log.Lines, Has.Member($"{100 * Second} failed {lost} Expired"));

            // A way opens: the calls go out by themselves, with nothing else happening, an emergency's sooner.
            c.ExpiresAfterTicks = 0;
            long later = d.Call(c, 101 * Second);
            c.Emergency = true;
            long urgent = d.Call(c, 101 * Second);
            Run(d, 101 * Second, 110 * Second, roads);
            ferry = true;
            Run(d, 111 * Second, 140 * Second, roads);
            Assert.That(d.Job(urgent).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            Assert.That(d.Job(later).Status, Is.EqualTo(ServiceJobStatus.Waiting), "asked for less often");
            d.SetBuildings(new[] { Depot(r, 1, 0, 0), Depot(r, 3, 100, 0) }, r);
            Run(d, 141 * Second, (101 + ServiceDispatcher.OrdinaryRetrySeconds) * Second, roads);
            Assert.That(d.Job(later).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            Assert.That(d.Stats.Estimated, Is.Zero);
        }

        [Test]
        public void TheVehicleThatIsThereFirstByRoadIsSentOfTheFewNearest()
        {
            ServiceRegistry r = Registry(count: 1);
            var d = new ServiceDispatcher();
            // The nearest is across a river: half an hour round by the bridge.
            var roads = new RoadsWithWays { Seconds = (from, to) => from == 900 ? 1800 : Math.Abs(to - from) / 10f };
            var depots = new List<ServicePoint> { Depot(r, 1, 0, 0), Depot(r, 2, 900, 0), Depot(r, 3, 2500, 0) };
            for (int i = 0; i < 40; i++) depots.Add(Depot(r, 10 + i, 20_000 + i, 0));
            d.SetBuildings(depots, r);
            ServiceCall urgent = Call(1000, 0);
            urgent.Emergency = true;
            long job = d.Call(urgent, 0);
            d.Update(0, roads);
            Assert.That(d.Job(job).Building, Is.EqualTo(1), "1 km away, before 1.5 km and before the one behind the river");
            Assert.That(roads.Asked, Is.EqualTo(ServiceDispatcher.NearestTimed), "the ways of the few nearest only");

            long round = d.Call(Call(1000, 0), 1);
            d.Update(1, roads);
            Assert.That(d.Job(round).Building, Is.EqualTo(2), "what is not urgent goes by the nearest");
            Assert.That(roads.Asked, Is.EqualTo(ServiceDispatcher.NearestTimed), "and asks for no other way");
        }

        [Test]
        public void ARoundPassesOverAStopNoRoadLeadsTo()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("waste", "Waste"));
            r.Register(new ServiceType
            {
                Id = "waste.depot", CategoryId = "waste", Capacity = 1000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = 1, Kind = "refuse", SpeedKmh = 36f, ServiceSeconds = 1, Stops = 10, RoundMetres = 500f },
            });
            var d = new ServiceDispatcher();
            var roads = new RoadsWithWays { Way = (from, to) => to != 210f };
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            d.Call(Call(200, 0), 0);
            long cutOff = d.Call(Call(210, 0), 0);
            long next = d.Call(Call(300, 0), 0);
            d.Update(0, roads);
            d.DriveEnded(0, 1);
            Run(d, 1, 1 + Second, roads);
            Assert.That(d.Job(next).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            Assert.That(d.Job(cutOff).Status, Is.EqualTo(ServiceJobStatus.Waiting));
        }

        [Test]
        public void ASaveKeepsALostVehicleAndACallThatWaitsForAWay()
        {
            ServiceRegistry r = Registry(count: 1);
            var d = new ServiceDispatcher();
            var roads = new RoadsWithWays { Way = (from, to) => to < 5000 };
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            long blocked = d.Call(Call(6000, 0), 0);
            d.Update(0, roads);
            long job = d.Call(Call(1000, 0), 1);
            d.Update(1, roads);
            d.DriveLost(0, 400, 0, 5);
            var stream = new MemoryStream();
            d.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var loaded = new ServiceDispatcher();
            loaded.Read(new BinaryReader(stream));
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            Assert.That(loaded.Job(blocked).RetryTick, Is.EqualTo(ServiceDispatcher.OrdinaryRetrySeconds * Second));
            loaded.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            loaded.Update(5, roads);
            Assert.That(roads.Drives[roads.Drives.Count - 1], Is.EqualTo((400f, 1000f)));
            Assert.That(loaded.Job(job).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
        }

        // ---------------------------------------------------------------- calls that stand for several (#1862)

        [Test]
        public void ACallThatStandsForSeveralHasTheRoomAndTheReachOfThatManyVehicles()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("waste", "Waste"));
            r.Register(new ServiceType
            {
                Id = "waste.depot", CategoryId = "waste", Capacity = 1000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = 1, Kind = "refuse", SpeedKmh = 36f, ServiceSeconds = 30, Stops = 10, Capacity = 100, RoundMetres = 200f },
            });
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            ServiceCall c = Call(100, 0);
            c.Amount = 700;
            c.Weight = 9;
            long first = d.Call(c, 0);
            c.X = 600; // 500 m on: past 200 m, within the 600 m of a call that stands for nine
            c.Amount = 900;
            long second = d.Call(c, 0);
            c.X = 1300; // 700 m on: too far
            long third = d.Call(c, 0);
            ulong t = 0;
            while (d.Job(first).Status != ServiceJobStatus.Done) d.Update(t++, null);
            Assert.That(d.Job(first).Loaded, Is.EqualTo(700), "the room of nine trucks");
            Assert.That(d.Vehicle(d.Job(first).Vehicle).Load, Is.EqualTo(78), "a ninth each, rounded up");
            Assert.That(d.Job(second).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            while (d.Job(second).Status != ServiceJobStatus.OnSite) d.Update(t++, null);
            Assert.That(d.Job(second).Loaded, Is.EqualTo((100 - 78) * 9), "the room left, nine times");
            Assert.That(d.Job(third).Status, Is.EqualTo(ServiceJobStatus.Waiting));
            Assert.That(d.Stats.Chained, Is.EqualTo(1));
            Assert.That(new ServiceCall().Stands, Is.EqualTo(1), "a call that names no weight is one call");
        }

        [Test]
        public void TheWeightIsSavedAndOldSavesReadAsOneCallEach()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { Depot(r, 1, 0, 0) }, r);
            ServiceCall c = Call(100, 0);
            c.Weight = 30;
            long job = d.Call(c, 0);
            var stream = new MemoryStream();
            d.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var loaded = new ServiceDispatcher();
            loaded.Read(new BinaryReader(stream));
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            Assert.That(loaded.Job(job).Call.Weight, Is.EqualTo(30));

            ServiceDispatcher old = ReadVersion4();
            Assert.That(old.Job(3).Call.Stands, Is.EqualTo(1));
            Assert.That(old.Job(3).Call.Amount, Is.EqualTo(12));
            Assert.That(old.Vehicle(2).Job, Is.EqualTo(3));
        }

        /// <summary>Version 4 of services.dispatch, by hand: one call with its vehicle on the way, driven by agent 8.</summary>
        static ServiceDispatcher ReadVersion4()
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(4L); // next job
            w.Write(3); // next vehicle
            for (int i = 0; i < 7; i++) w.Write(i + 1); // calls ... estimated
            w.Write(900UL); // response ticks
            w.Write(2); // arrivals
            w.Write(0); // chained
            w.Write(0); // flights
            w.Write(1); // jobs
            w.Write(3L); // id
            w.Write((byte)ServiceJobStatus.EnRoute);
            w.Write(10UL); // called
            w.Write(0UL); // arrived
            w.Write(2); // vehicle
            w.Write(1); // building
            w.Write("waste");
            w.Write(string.Empty);
            w.Write(500f);
            w.Write(0f);
            w.Write(false); // emergency
            w.Write(0); // service seconds
            w.Write(77L); // target
            w.Write(12); // amount
            w.Write(0UL); // expires
            w.Write(0); // loaded
            w.Write(1); // vehicles
            w.Write(2); // id
            w.Write(1); // building
            w.Write("waste.depot");
            w.Write(3L); // job
            w.Write((byte)ServiceVehicleLeg.Outbound);
            w.Write(8); // agent
            w.Write(0UL); // until
            w.Write(500f);
            w.Write(0f); // to
            w.Write(0f);
            w.Write(0f); // home
            w.Write(0); // load
            w.Write(0); // stops
            w.Write(0); // carried
            w.Write(0f);
            w.Write(0f); // from
            w.Write(11UL); // departed
            new ResponseLog().Write(w);
            stream.Position = 0;
            var d = new ServiceDispatcher();
            d.Read(new BinaryReader(stream), 4);
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            return d;
        }

        [Test]
        public void ContentDeclaresVehicles()
        {
            var r = new ServiceRegistry();
            var root = new Dictionary<string, object>
            {
                ["categories"] = new List<object> { new Dictionary<string, object> { ["id"] = "police" } },
                ["services"] = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "police.station", ["category"] = "police",
                        ["vehicles"] = new Dictionary<string, object> { ["count"] = 3.0, ["kind"] = "police", ["length"] = 4.8, ["speed"] = 90.0, ["service_time"] = 600.0 },
                    },
                },
            };
            ServiceContentReader.Read(r, root, "test.lua");
            ServiceVehicles v = r.Find("police.station").Vehicles;
            Assert.That(v.Count, Is.EqualTo(3));
            Assert.That(v.Kind, Is.EqualTo("police"));
            Assert.That(v.LengthMetres, Is.EqualTo(4.8f));
            Assert.That(v.SpeedKmh, Is.EqualTo(90f));
            Assert.That(v.ServiceSeconds, Is.EqualTo(600));

            ((Dictionary<string, object>)((Dictionary<string, object>)((List<object>)root["services"])[0])["vehicles"])["kind"] = "spaceship";
            Assert.Throws<ServiceContentReader.ContentException>(() => ServiceContentReader.Read(new ServiceRegistry(), root, "test.lua"));
        }
    }
}
