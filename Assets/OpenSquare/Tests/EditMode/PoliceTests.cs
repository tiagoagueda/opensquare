using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>Police stations, incidents, arrests and patrols, pure part (issue #285, docs/design/SERVICES.md "Police").</summary>
    public class PoliceTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        static ServiceRegistry Registry(int cars = 4)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory(PoliceRules.Category, "Police"));
            r.Register(new ServiceType
            {
                Id = "police.station", CategoryId = PoliceRules.Category, Capacity = 20000, RangeMetres = 1500,
                Effects = { new ServiceEffect(PoliceRules.SafetyEffect, 70) },
                Vehicles = new ServiceVehicles { Count = cars, Kind = "police", LengthMetres = 4.8f, SpeedKmh = 72f, ServiceSeconds = 60 },
            });
            return r;
        }

        static ServicePoint Station(ServiceRegistry r, int id, float x, float z) =>
            new ServicePoint { Id = id, TypeKey = r.Find("police.station").Key, X = x, Z = z, StaffingBp = 10_000, Open = true };

        static NumberLayer CrimeLayer(out NumberLayerSet set)
        {
            set = new NumberLayerSet(0f, 0f, 4096f, 4096f, 32f);
            return set.GetOrCreateMetres(PoliceRules.CrimeLayer, NumberLayerKind.Saved, 32f, 0f, 0f, 100f);
        }

        static void Run(ServiceDispatcher d, ulong from, ulong to, IServiceRoads roads = null)
        {
            for (ulong t = from; t <= to; t++) d.Update(t, roads);
        }

        [Test]
        public void ArrestsAreLikelierTheFasterTheCarGetsThere()
        {
            Assert.That(PoliceRules.ArrestChanceBp(10), Is.EqualTo(PoliceRules.FastArrestBp));
            Assert.That(PoliceRules.ArrestChanceBp(PoliceRules.SlowResponseSeconds + 100), Is.EqualTo(PoliceRules.SlowArrestBp));
            int mid = PoliceRules.ArrestChanceBp((PoliceRules.FastResponseSeconds + PoliceRules.SlowResponseSeconds) / 2);
            Assert.That(mid, Is.EqualTo((PoliceRules.FastArrestBp + PoliceRules.SlowArrestBp) / 2));
            Assert.That(PoliceRules.ArrestChanceBp(200), Is.GreaterThan(PoliceRules.ArrestChanceBp(300)));
        }

        [Test]
        public void IncidentsComeOnlyFromCrimeAndMoreWhereItIsWorse()
        {
            Assert.That(PoliceRules.IncidentChancePpm(0f, 32f), Is.Zero);
            Assert.That(PoliceRules.IncidentChancePpm(80f, 32f), Is.GreaterThan(PoliceRules.IncidentChancePpm(20f, 32f)));
            Assert.That(PoliceRules.IncidentChancePpm(500f, 32f), Is.EqualTo(PoliceRules.IncidentChancePpm(100f, 32f)), "the index is capped");

            NumberLayer crime = CrimeLayer(out _);
            Assert.That(PoliceDepartment.Draw(crime, 7, 100), Is.Empty, "no crime, no incidents");

            crime.Splat(1000f, 1000f, 400f, 100f, NumberFalloff.Flat, NumberCombine.Replace);
            int total = 0;
            for (long hour = 0; hour < 200; hour++)
            {
                List<(float x, float z, IncidentSeverity severity)> drawn = PoliceDepartment.Draw(crime, 7, hour);
                Assert.That(drawn, Is.EqualTo(PoliceDepartment.Draw(crime, 7, hour)), "the same draws every time");
                foreach ((float x, float z, IncidentSeverity _) in drawn)
                {
                    float dx = x - 1000f, dz = z - 1000f;
                    Assert.That(dx * dx + dz * dz, Is.LessThan(440f * 440f), "only where there is crime");
                }

                total += drawn.Count;
            }

            // About 490 cells of 0.1 ha at 100: 0.007 x 0.1 x 490, some 0.35 an hour.
            Assert.That(total, Is.InRange(40, 110));
        }

        [Test]
        public void IncidentsAreEmergencyCallsAnsweredByThePoliceAndEndInArrests()
        {
            ServiceRegistry r = Registry(cars: 2);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 11 };
            police.Attach(d);
            var arrests = new List<PoliceArrest>();
            police.Arrested += a => arrests.Add(a);
            d.SetBuildings(new[] { Station(r, 5, 0f, 0f) }, r);

            ulong tick = 0;
            for (int k = 0; k < 100; k++)
            {
                long id = police.Report(d, 50f, 0f, IncidentSeverity.Serious, tick);
                ServiceJob job = null;
                foreach (ServiceJob j in d.Jobs) job = j;
                Assert.That(job.Call.Emergency, Is.True);
                Assert.That(job.Call.Category, Is.EqualTo(PoliceRules.Category));
                Assert.That(job.Call.Target, Is.EqualTo(id));
                Run(d, tick, tick + 90 * Second);
                tick += 90 * Second + 1;
            }

            Assert.That(police.Stats.Incidents, Is.EqualTo(100));
            Assert.That(police.Stats.Answered, Is.EqualTo(100));
            Assert.That(police.OpenCount, Is.Zero);
            Assert.That(police.Stats.MeanResponseSeconds, Is.LessThan(PoliceRules.FastResponseSeconds), "50 m away");
            Assert.That(arrests.Count, Is.EqualTo(police.Stats.Arrests));
            Assert.That(arrests.Count, Is.InRange(55, 85), "about 70 % at a fast response");
            Assert.That(arrests[0].Building, Is.EqualTo(5));
            Assert.That(arrests[0].Severity, Is.EqualTo(IncidentSeverity.Serious));
        }

        [Test]
        public void WithoutPoliceIncidentsGoUnanswered()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment();
            police.Attach(d);
            d.SetBuildings(new ServicePoint[0], r);
            police.Report(d, 10f, 10f, IncidentSeverity.Minor, 0);
            d.Update(1, null);
            Assert.That(police.Stats.Unanswered, Is.EqualTo(1));
            Assert.That(police.OpenCount, Is.Zero);
        }

        [Test]
        public void HourlyRollsStartAtTheFirstHourAndCatchUpALittle()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 3 };
            police.Attach(d);
            d.SetBuildings(new[] { Station(r, 1, 1000f, 1000f) }, r);
            NumberLayer crime = CrimeLayer(out _);
            crime.Splat(1000f, 1000f, 1500f, 100f, NumberFalloff.Flat, NumberCombine.Replace);

            Assert.That(police.RollIncidents(d, crime, 500, 0), Is.Zero, "the first call only sets the hour");
            Assert.That(police.LastHour, Is.EqualTo(500));
            int one = police.RollIncidents(d, crime, 501, 0);
            Assert.That(one, Is.EqualTo(PoliceDepartment.Draw(crime, 3, 501).Count));
            int many = police.RollIncidents(d, crime, 601, 0);
            int expected = 0;
            for (long h = 601 - PoliceRules.MaxHoursCaughtUp + 1; h <= 601; h++) expected += PoliceDepartment.Draw(crime, 3, h).Count;
            Assert.That(many, Is.EqualTo(expected), "only the last few hours are caught up");
            Assert.That(police.Stats.Incidents, Is.EqualTo(one + many));
        }

        [Test]
        public void SpareCarsPatrolTheWorstStreetsAndLeavePresence()
        {
            ServiceRegistry r = Registry(cars: 4);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 5 };
            police.Attach(d);
            ServicePoint station = Station(r, 1, 1000f, 1000f);
            d.SetBuildings(new[] { station }, r);
            d.Update(0, null);
            NumberLayer crime = CrimeLayer(out NumberLayerSet set);
            crime.Splat(1500f, 1000f, 60f, 90f, NumberFalloff.Flat, NumberCombine.Replace);
            crime.Splat(1000f, 1600f, 60f, 40f, NumberFalloff.Flat, NumberCombine.Replace);
            crime.Splat(3900f, 3900f, 60f, 100f, NumberFalloff.Flat, NumberCombine.Replace); // out of its range
            police.Presence = set.GetOrCreateMetres(PoliceRules.PresenceLayer, NumberLayerKind.Saved, PoliceRules.PresenceCellMetres, 0f, 0f, 100f, 0.5f);

            Assert.That(police.PlanPatrols(d, new[] { station }, crime, 1, 0), Is.EqualTo(2), "four cars, two kept back");
            var targets = new List<(float, float)>();
            foreach (ServiceJob j in d.Jobs)
            {
                Assert.That(j.Call.Kind, Is.EqualTo(PoliceRules.PatrolKind));
                Assert.That(j.Call.Emergency, Is.False);
                targets.Add((j.Call.X, j.Call.Z));
            }

            Assert.That(targets[0].Item1, Is.EqualTo(1500f).Within(40f), "the worst spot first");
            Assert.That(targets[1].Item2, Is.EqualTo(1600f).Within(40f), "then the next, far enough from the first");

            Run(d, 1, 200 * Second);
            Assert.That(police.Stats.Patrols, Is.EqualTo(2));
            Assert.That(police.Presence.Sample(1500f, 1000f), Is.GreaterThan(30f));
            float before = police.Presence.Sample(1500f, 1000f);
            police.FadePresence();
            Assert.That(police.Presence.Sample(1500f, 1000f), Is.EqualTo(before * PoliceRules.PresenceKeptPerDay).Within(0.5f));

        }

        [Test]
        public void NoPatrolsWhileIncidentsWaitAndABeatWithoutCrime()
        {
            ServiceRegistry r = Registry(cars: 2);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 9 };
            police.Attach(d);
            ServicePoint station = Station(r, 1, 1000f, 1000f);
            d.SetBuildings(new[] { station }, r);
            police.Report(d, 1100f, 1000f, IncidentSeverity.Minor, 0);
            Assert.That(police.PlanPatrols(d, new[] { station }, null, 1, 0), Is.Zero, "an incident is waiting");

            d.Update(0, null); // one car to the incident, one at home
            Assert.That(police.PlanPatrols(d, new[] { station }, null, 1, 0), Is.Zero, "the one car left is the reserve");

            Run(d, 1, 120 * Second);
            Assert.That(police.PlanPatrols(d, new[] { station }, null, 7, 0), Is.EqualTo(1));
            foreach (ServiceJob j in d.Jobs)
            {
                if (j.Call.Kind != PoliceRules.PatrolKind) continue;
                float dx = j.Call.X - 1000f, dz = j.Call.Z - 1000f;
                Assert.That(dx * dx + dz * dz, Is.LessThanOrEqualTo(1501f * 1501f), "a beat within its range");
            }
        }

        /// <summary>No road leads east of x = 1400.</summary>
        sealed class CutOffEast : IServiceRoads
        {
            int m_Agents;

            public int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick) =>
                toX > 1400f ? ServiceDispatcher.NoRoute : m_Agents++;
        }

        [Test]
        public void AStreetNoRoadLeadsToHoldsNoPatrolBack()
        {
            ServiceRegistry r = Registry(cars: 2);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 5 };
            police.Attach(d);
            ServicePoint station = Station(r, 1, 1000f, 1000f);
            d.SetBuildings(new[] { station }, r);
            NumberLayer crime = CrimeLayer(out _);
            crime.Splat(1500f, 1000f, 60f, 90f, NumberFalloff.Flat, NumberCombine.Replace);
            crime.Splat(1000f, 1600f, 60f, 40f, NumberFalloff.Flat, NumberCombine.Replace);
            var roads = new CutOffEast();
            ulong round = (ulong)PoliceRules.PatrolRoundSeconds * Second;
            d.Update(0, roads);
            Assert.That(police.PlanPatrols(d, new[] { station }, crime, 1, 0), Is.EqualTo(1));
            Run(d, 1, round, roads);
            Assert.That(d.VehiclesOut, Is.Zero, "the worst spot is over the water");
            Assert.That(police.PlanPatrols(d, new[] { station }, crime, 2, round), Is.EqualTo(1));
            Run(d, round + 1, round + 2, roads);
            Assert.That(d.VehiclesOut, Is.EqualTo(1));
            Assert.That(d.Vehicle(1).ToZ, Is.EqualTo(1600f).Within(40f), "the next worst");
        }

        [TestCase(1, 3600)]
        [TestCase(7, 514)]
        [TestCase(30, 120)]
        [TestCase(90, 40)]
        public void AtEveryPaceEveryIncidentIsCountedAndTheCarsKeepUp(int weight, int secondsPerDay)
        {
            ServiceRegistry r = Registry(cars: 6);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 4 };
            police.Attach(d);
            int taken = 0;
            police.Arrested += a => taken += a.Weight;
            d.SetBuildings(new[] { Station(r, 1, 1000f, 1000f) }, r);
            NumberLayer crime = CrimeLayer(out _);
            crime.Splat(1000f, 1000f, 900f, 40f, NumberFalloff.Flat, NumberCombine.Replace);
            police.RollIncidents(d, crime, 0, 0, weight);
            int drawn = 0, hours = System.Math.Max(240, 4 * 3600 * 24 / secondsPerDay);
            for (int h = 1; h <= hours; h++)
            {
                ulong tick = (ulong)h * (ulong)secondsPerDay * Second / 24;
                police.RollIncidents(d, crime, h, tick, weight);
                drawn += PoliceDepartment.Draw(crime, 4, h).Count;
                for (ulong t = tick; t < tick + (ulong)secondsPerDay * Second / 24; t += Second) d.Update(t, null);
            }

            Assert.That(police.Stats.Incidents, Is.InRange(drawn - weight + 1, drawn), "none lost, none twice");
            Assert.That(d.Stats.Calls, Is.InRange(drawn / weight - 1, drawn / weight + 1), "one call for so many");
            int over = police.Stats.Answered + police.Stats.Unanswered;
            Assert.That(police.Stats.Unanswered, Is.LessThanOrEqualTo(over / 20));
            Assert.That(police.Stats.Arrests, Is.InRange(police.Stats.Answered / 2, police.Stats.Answered * 4 / 5));
            Assert.That(taken, Is.EqualTo(police.Stats.Arrests));
        }

        [Test]
        public void APaceChangeKeepsTheIncidentsHeldAndOldSavesReadAsOneEach()
        {
            ServiceRegistry r = Registry();
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 3 };
            police.Attach(d);
            d.SetBuildings(new[] { Station(r, 1, 1000f, 1000f) }, r);
            NumberLayer crime = CrimeLayer(out _);
            crime.Splat(1000f, 1000f, 1500f, 100f, NumberFalloff.Flat, NumberCombine.Replace);
            police.RollIncidents(d, crime, 0, 0, 1000);
            int drawn = 0;
            for (int h = 1; h <= 20; h++)
            {
                police.RollIncidents(d, crime, h, 0, 1000);
                drawn += PoliceDepartment.Draw(crime, 3, h).Count;
            }

            Assert.That(police.OpenCount, Is.Zero, "held for a call to come");
            var ms = new MemoryStream();
            police.Write(new BinaryWriter(ms));
            ms.Position = 0;
            var copy = new PoliceDepartment { Seed = 3 };
            copy.Read(new BinaryReader(ms));
            copy.Attach(d);
            int hour = 20;
            while (copy.OpenCount == 0)
            {
                copy.RollIncidents(d, crime, ++hour, 0, 1);
                drawn += PoliceDepartment.Draw(crime, 3, hour).Count;
            }

            Assert.That(copy.Stats.Incidents, Is.EqualTo(drawn), "at the slow pace again the first call takes them all");

            // Version 1: one open incident, no weights.
            ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(8L);
            w.Write(99L);
            for (int i = 1; i <= 5; i++) w.Write(i);
            w.Write(600UL);
            w.Write(1);
            w.Write(7L);
            w.Write(1f);
            w.Write(2f);
            w.Write((byte)IncidentSeverity.Serious);
            w.Write(5L);
            w.Write(44UL);
            ms.Position = 0;
            var old = new PoliceDepartment();
            old.Read(new BinaryReader(ms), 1);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            foreach (PoliceIncident i in old.Open) Assert.That(i.Weight, Is.EqualTo(1));
            old.Reconcile(new ServiceDispatcher());
            Assert.That(old.Stats.Unanswered, Is.EqualTo(5), "the four before, and the open one");
        }

        [Test]
        public void SavedAndReadBack()
        {
            ServiceRegistry r = Registry(cars: 1);
            var d = new ServiceDispatcher();
            var police = new PoliceDepartment { Seed = 1, LastHour = 42 };
            police.Attach(d);
            d.SetBuildings(new[] { Station(r, 1, 0f, 0f) }, r);
            police.Report(d, 2000f, 0f, IncidentSeverity.Violent, 0);
            police.Report(d, 2100f, 0f, IncidentSeverity.Minor, 0);
            d.Update(1, null);

            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) police.Write(w);
            var copy = new PoliceDepartment();
            ms.Position = 0;
            using (var rd = new BinaryReader(ms)) copy.Read(rd);
            Assert.That(copy.LastHour, Is.EqualTo(42));
            Assert.That(copy.OpenCount, Is.EqualTo(2));
            Assert.That(copy.Stats.Incidents, Is.EqualTo(2));
            var a = new List<PoliceIncident>(police.Open);
            var b = new List<PoliceIncident>(copy.Open);
            Assert.That(b[0].Id, Is.EqualTo(a[0].Id));
            Assert.That(b[0].Job, Is.EqualTo(a[0].Job));
            Assert.That(b[0].Severity, Is.EqualTo(IncidentSeverity.Violent));

            // A dispatcher that lost its jobs: the incidents are given up.
            copy.Reconcile(new ServiceDispatcher());
            Assert.That(copy.OpenCount, Is.Zero);
            Assert.That(copy.Stats.Unanswered, Is.EqualTo(2));
        }
    }
}
