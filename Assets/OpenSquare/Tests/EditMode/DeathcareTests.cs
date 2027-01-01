using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>Cemeteries, crematoria and hearses, pure part (issue #291, docs/design/SERVICES.md "Deathcare").</summary>
    public class DeathcareTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        static ServiceRegistry Registry(int graves = 2, int cremations = 1, int hearses = 1)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory(Deathcare.Category, "Deathcare"));
            r.Register(new ServiceType
            {
                Id = "deathcare.cemetery", CategoryId = Deathcare.Category, Demand = ServiceDemand.Graves, Capacity = graves, RangeMetres = 5000,
                Vehicles = hearses > 0 ? new ServiceVehicles { Count = hearses, Kind = "car", LengthMetres = 5f, SpeedKmh = 90f, ServiceSeconds = 10 } : null,
            });
            r.Register(new ServiceType
            {
                Id = "deathcare.crematorium", CategoryId = Deathcare.Category, Demand = ServiceDemand.Cremations, Capacity = cremations, RangeMetres = 5000,
            });
            return r;
        }

        static ServicePoint Point(ServiceRegistry r, string type, int id, float x, float z, int staffingBp = 10_000, bool open = true) =>
            new ServicePoint { Id = id, TypeKey = r.Find(type).Key, X = x, Z = z, StaffingBp = staffingBp, Open = open };

        static (DeathcareLedger ledger, ServiceDispatcher dispatcher) City(ServiceRegistry r, params ServicePoint[] buildings)
        {
            var ledger = new DeathcareLedger();
            var dispatcher = new ServiceDispatcher();
            dispatcher.Handle(Deathcare.CallKind, ledger);
            dispatcher.SetBuildings(buildings, r);
            ledger.SetBuildings(buildings, r);
            return (ledger, dispatcher);
        }

        static void Run(ServiceDispatcher d, ulong from, ulong to)
        {
            for (ulong t = from; t <= to; t++) d.Update(t, null);
        }

        [Test]
        public void ACityWithoutDeathcareLeavesItsDeadToTheRegionAtOnce()
        {
            var ledger = new DeathcareLedger();
            ledger.SetBuildings(null, Registry());
            Assert.That(ledger.Died(10, 10, 5, 1), Is.Zero);
            Assert.That(ledger.Stats.Elsewhere, Is.EqualTo(1));
            Assert.That(ledger.Stats.Overdue, Is.Zero);
            Assert.That(ledger.Uncollected, Is.Zero);
            Assert.That(ledger.PenaltyAt(10, 10), Is.Zero);
        }

        [Test]
        public void HearsesCollectTheDeceasedAndTheCemeteryFillsUp()
        {
            ServiceRegistry r = Registry(graves: 2);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            for (uint h = 1; h <= 3; h++) ledger.Died(100, 0, 1, h);
            ledger.Day(1, d, 0);
            Assert.That(d.Waiting, Is.EqualTo(3), "a hearse called for each");
            Run(d, 0, 300 * Second);

            Assert.That(ledger.Stats.Buried, Is.EqualTo(2));
            Assert.That(ledger.GravesUsed(1), Is.EqualTo(2));
            Assert.That(ledger.GravesLeft(), Is.Zero);
            Assert.That(ledger.Uncollected, Is.Zero, "the third was collected too");
            Deceased kept = null;
            foreach (Deceased x in ledger.Deceased) kept = x;
            Assert.That(kept.State, Is.EqualTo(DeceasedState.Stored), "kept in the cold room: the cemetery is full");

            // Nobody waits for ever: the region's undertakers take them.
            ledger.Day(1 + Deathcare.MaxWaitDays, d, 301 * Second);
            Assert.That(ledger.Stats.Elsewhere, Is.EqualTo(1));
            Assert.That(ledger.Stats.Overdue, Is.EqualTo(1));
            Assert.That(ledger.Deceased, Is.Empty);
        }

        [Test]
        public void WithEveryGraveTakenTheDeceasedWaitAtHomeAndTheNeighboursSuffer()
        {
            ServiceRegistry r = Registry(graves: 0);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            ledger.Died(500, 0, 1, 7);
            ledger.Day(1, d, 0);
            Assert.That(d.Waiting, Is.Zero, "no hearse while nowhere has room");
            Assert.That(ledger.PenaltyAt(500, 0), Is.Zero, "not on the day they died");

            ledger.Day(2, d, 0);
            Assert.That(ledger.PenaltyAt(500, 0), Is.EqualTo(Deathcare.PenaltyPerBody));
            Assert.That(ledger.PenaltyAt(500 + Deathcare.NuisanceRadiusMetres - 1, 0), Is.EqualTo(Deathcare.PenaltyPerBody));
            Assert.That(ledger.PenaltyAt(500 + Deathcare.NuisanceRadiusMetres + 1, 0), Is.Zero, "out of reach");
            Assert.That(Deathcare.HealthPenalty(Deathcare.PenaltyPerBody), Is.EqualTo(Deathcare.PenaltyPerBody * Deathcare.HealthSharePercent / 100));
            Assert.That(Deathcare.Penalty(100), Is.EqualTo(Deathcare.MaxPenalty));

            // Expansion: a second cemetery with room, and the hearse comes.
            r.Register(new ServiceType
            {
                Id = "deathcare.cemetery2", CategoryId = Deathcare.Category, Demand = ServiceDemand.Graves, Capacity = 10, RangeMetres = 5000,
                Vehicles = new ServiceVehicles { Count = 1, Kind = "car", ServiceSeconds = 10 },
            });
            ServicePoint[] both = { Point(r, "deathcare.cemetery", 1, 0, 0), Point(r, "deathcare.cemetery2", 2, 1000, 0) };
            d.SetBuildings(both, r);
            ledger.SetBuildings(both, r);
            ledger.Day(3, d, 0);
            Run(d, 0, 300 * Second);
            Assert.That(ledger.Stats.Buried, Is.EqualTo(1));
            Assert.That(ledger.GravesUsed(2), Is.EqualTo(1), "the full cemetery's hearse brought them to the one with room");
            Assert.That(ledger.Stats.Overdue, Is.Zero);
        }

        [Test]
        public void CrematoriaCremateTheirMonthsCapacityTimesStaffing()
        {
            ServiceRegistry r = Registry(cremations: 4, hearses: 0);
            ServicePoint crematorium = Point(r, "deathcare.crematorium", 1, 0, 0, staffingBp: 5_000);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, crematorium);
            Assert.That(Deathcare.CremationsPerMonth(r.Find("deathcare.crematorium"), 5_000), Is.EqualTo(2));
            for (uint h = 1; h <= 3; h++) ledger.Died(50, 0, 1, h);

            // No hearses: families bring them straight to the crematorium.
            ledger.Day(1, d, 0);
            Assert.That(ledger.Stats.Cremated, Is.EqualTo(2));
            Assert.That(ledger.CremationsThisMonth(1), Is.EqualTo(2));
            Assert.That(ledger.Uncollected, Is.EqualTo(1));

            ledger.NewMonth();
            ledger.Day(2, d, 0);
            Assert.That(ledger.Stats.Cremated, Is.EqualTo(3));
            Assert.That(ledger.Deceased, Is.Empty);
        }

        /// <summary>Three quarters of the content's crematorium: 2 hearses, 20 minutes at each home, 150 cremations a month.</summary>
        [TestCase(1, 3600)]
        [TestCase(7, 514)]
        [TestCase(30, 120)]
        [TestCase(90, 40)]
        public void AFullyStaffedCrematoriumLaysACitysDeadToRestAtEveryPace(int weight, int secondsPerDay)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory(Deathcare.Category, "Deathcare"));
            r.Register(new ServiceType
            {
                Id = "deathcare.crematorium", CategoryId = Deathcare.Category, Demand = ServiceDemand.Cremations, Capacity = 150, RangeMetres = 5000,
                Vehicles = new ServiceVehicles { Count = 2, Kind = "car", SpeedKmh = 90f, ServiceSeconds = 1200 },
            });
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.crematorium", 1, 0, 0));
            ulong tick = 0;
            int days = System.Math.Max(60, 6 * 3600 / secondsPerDay), died = 0;
            for (int day = 1; day <= days; day++)
            {
                if (day % 30 == 1) ledger.NewMonth();
                for (; died < day * 110 / 30; died++) ledger.Died(died * 37 % 1500, died * 91 % 1500, day, 1);
                ledger.Day(day, d, tick, weight);
                for (ulong end = tick + (ulong)secondsPerDay * Second; tick < end; tick += Second) d.Update(tick, null);
            }

            int open = 0;
            foreach (Deceased _ in ledger.Deceased) open++;
            Assert.That(ledger.Stats.Cremated + ledger.Stats.Elsewhere + open, Is.EqualTo(died), "nobody lost or counted twice");
            Assert.That(ledger.Stats.Elsewhere, Is.LessThanOrEqualTo(died / 50));
            Assert.That(ledger.CareShare, Is.GreaterThanOrEqualTo(95));
        }

        [Test]
        public void OneCallCollectsSeveralAndTheHearseComesForTheOthersWhenOneGoes()
        {
            ServiceRegistry r = Registry(graves: 100);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            long first = ledger.Died(100, 0, 1, 1);
            for (uint h = 2; h <= 4; h++) ledger.Died(100, 0, 5, h);
            ledger.Day(5, d, 0, 3);
            Assert.That(d.Waiting, Is.EqualTo(2), "four of the dead, three to a call");

            // The first has waited its ten days with a hearse called: the region takes them, the call stays for the others.
            ledger.Day(1 + Deathcare.MaxWaitDays, d, 0, 3);
            Assert.That(ledger.Find(first), Is.Null);
            Assert.That(ledger.Stats.Overdue, Is.EqualTo(1));
            Assert.That(d.Waiting, Is.EqualTo(2));
            Run(d, 0, 300 * Second);
            Assert.That(ledger.Stats.Buried, Is.EqualTo(3));
            Assert.That(ledger.Deceased, Is.Empty);
        }

        /// <summary>Roads that lead everywhere but to the far side of a river.</summary>
        sealed class OneBank : IServiceRoads
        {
            public int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick) =>
                toX > 5000f ? ServiceDispatcher.NoRoute : ServiceDispatcher.NoTraffic;
        }

        [Test]
        public void AHomeNoRoadLeadsToKeepsNoOtherHearseWaiting()
        {
            ServiceRegistry r = Registry(graves: 100);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            var roads = new OneBank();
            long cutOff = ledger.Died(6000, 0, 1, 1);
            ledger.Died(100, 0, 1, 2); // the same day: joins the call before anybody knows
            ulong now = 0;
            for (int day = 1; day <= 8; day++)
            {
                if (day > 1) ledger.Died(100, 0, day, (uint)(10 + day));
                ledger.Day(day, d, now, 30);
                for (ulong end = now + 120 * Second; now < end; now++) d.Update(now, roads);
            }

            Assert.That(ledger.Stats.Buried, Is.EqualTo(8), "everyone a road leads to");
            Assert.That(ledger.Find(cutOff), Is.Not.Null);
            Assert.That(ledger.Uncollected, Is.EqualTo(1));
            ledger.Day(1 + Deathcare.MaxWaitDays, d, now, 30);
            Assert.That(ledger.Stats.Overdue, Is.EqualTo(1), "only the one no road leads to");
            Assert.That(d.Waiting, Is.Zero, "and their call is over");
        }

        [Test]
        public void TheDaysInTheHearseAreNoWait()
        {
            ServiceRegistry r = Registry(graves: 1);
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            ledger.Died(100, 0, 1, 1);
            long second = ledger.Died(100, 0, 1, 2);
            ledger.Day(1, d, 0, 2);
            Run(d, 0, 6 * Second); // there, collecting both
            Assert.That(ledger.Find(second).State, Is.EqualTo(DeceasedState.InHearse));
            for (int day = 2; day <= 30; day++) ledger.Day(day, d, 6 * Second, 90); // a month passes meanwhile
            Run(d, 7 * Second, 300 * Second);
            Assert.That(ledger.Find(second).State, Is.EqualTo(DeceasedState.Stored), "one grave");
            ledger.Day(29 + Deathcare.MaxWaitDays, d, 301 * Second);
            Assert.That(ledger.Find(second), Is.Not.Null, "nine days of its own");
            ledger.Day(30 + Deathcare.MaxWaitDays, d, 301 * Second);
            Assert.That(ledger.Find(second), Is.Null);
            Assert.That(ledger.Stats.Overdue, Is.EqualTo(1));
        }

        [Test]
        public void TheRegionsUndertakersArePaidAndTheCityGainsFromItsOwn()
        {
            ServiceRegistry r = Registry(graves: 100, hearses: 0);
            var paid = new System.Collections.Generic.List<string>();
            var none = new DeathcareLedger { Pay = (line, cents) => paid.Add($"{line} {cents}") };
            none.SetBuildings(null, r);
            none.Died(0, 0, 1, 1);
            Assert.That(paid, Is.EqualTo(new[] { $"{Deathcare.RegionLine} {Deathcare.RegionCentsPerBody}" }));
            none.NewMonth();
            Assert.That(Deathcare.QualityBonus(none.CareShare), Is.Zero);

            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, Point(r, "deathcare.cemetery", 1, 0, 0));
            ledger.Pay = (line, cents) => Assert.Fail("nothing to pay");
            ledger.Died(0, 0, 1, 1);
            ledger.Day(1, d, 0);
            ledger.NewMonth();
            Assert.That(Deathcare.QualityBonus(ledger.CareShare), Is.EqualTo(Deathcare.CareQuality));
            ledger.NewMonth();
            Assert.That(ledger.CareShare, Is.EqualTo(100), "a month without deaths changes nothing");
        }

        [Test]
        public void AnOldSaveReadsItsShareFromTheTotals()
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(9L);
            w.Write(40);
            foreach (int n in new[] { 8, 4, 2, 2, 1 }) w.Write(n); // deaths, buried, cremated, elsewhere, overdue
            w.Write(0);
            w.Write(0);
            w.Write(0);
            ms.Position = 0;
            var ledger = new DeathcareLedger();
            ledger.Read(new BinaryReader(ms), 1);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(ledger.CareShare, Is.EqualTo(75));
        }

        [Test]
        public void SavedAndLoadedTheLedgerGoesOnTheSame()
        {
            ServiceRegistry r = Registry(graves: 1);
            ServicePoint[] buildings = { Point(r, "deathcare.cemetery", 1, 0, 0) };
            (DeathcareLedger ledger, ServiceDispatcher d) = City(r, buildings);
            ledger.Died(100, 0, 1, 1);
            ledger.Died(200, 0, 1, 2);
            ledger.Day(1, d, 0);
            Run(d, 0, 6 * Second);

            byte[] ledgerBytes, dispatchBytes;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                ledger.Write(w);
                ledgerBytes = ms.ToArray();
            }

            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                d.Write(w);
                dispatchBytes = ms.ToArray();
            }

            (DeathcareLedger loaded, ServiceDispatcher d2) = City(r, buildings);
            using (var br = new BinaryReader(new MemoryStream(ledgerBytes))) loaded.Read(br);
            using (var br = new BinaryReader(new MemoryStream(dispatchBytes))) d2.Read(br);

            Run(d, 7 * Second, 300 * Second);
            Run(d2, 7 * Second, 300 * Second);
            ledger.Day(2, d, 301 * Second);
            loaded.Day(2, d2, 301 * Second);
            Assert.That(loaded.Stats.Buried, Is.EqualTo(ledger.Stats.Buried));
            Assert.That(loaded.Stats.Buried, Is.EqualTo(1));
            Assert.That(loaded.GravesUsed(1), Is.EqualTo(1));
            Assert.That(loaded.Uncollected, Is.EqualTo(ledger.Uncollected));

            using var a = new MemoryStream();
            using var b = new MemoryStream();
            using (var wa = new BinaryWriter(a, System.Text.Encoding.UTF8, true)) ledger.Write(wa);
            using (var wb = new BinaryWriter(b, System.Text.Encoding.UTF8, true)) loaded.Write(wb);
            Assert.That(b.ToArray(), Is.EqualTo(a.ToArray()));
        }
    }
}
