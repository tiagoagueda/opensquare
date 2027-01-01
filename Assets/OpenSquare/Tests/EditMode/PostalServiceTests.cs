using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>The post, pure part (issue #296, docs/design/SERVICES.md "Post"): mail, rounds, reliability and the ledger.</summary>
    public class PostalServiceTests
    {
        static ServicePoint Office(int id, float x, float z) => new ServicePoint { Id = id, X = x, Z = z, StaffingBp = 10_000, Open = true };

        static MailStop Stop(float x, float z, int items, int office) =>
            new MailStop { Key = ServiceSite.KeyOf(x, z), X = x, Z = z, Items = items, Office = office };

        [Test]
        public void MailComesFromHouseholdsAndFirms()
        {
            Assert.That(PostalRules.HouseholdItems(4), Is.EqualTo(4 * PostalRules.ItemsPerHouseholdMonth));
            Assert.That(PostalRules.FirmItems(0), Is.EqualTo(PostalRules.ItemsPerFirmMonth), "even a firm with nobody gets its bills");
            Assert.That(PostalRules.FirmItems(10), Is.EqualTo(10 * PostalRules.ItemsPerWorkerMonth));
        }

        [Test]
        public void SortingShareIsCapacityOverMailAtMostAll()
        {
            Assert.That(PostalRules.SortedShareBp(0, 1000), Is.Zero);
            Assert.That(PostalRules.SortedShareBp(500, 1000), Is.EqualTo(5000));
            Assert.That(PostalRules.SortedShareBp(5000, 1000), Is.EqualTo(10_000));
        }

        [Test]
        public void ReliabilityCountsDeliveredMailAndRegionalSortingAtSixtyPercent()
        {
            Assert.That(PostalRules.ReliabilityBp(0, 0, 0), Is.EqualTo(10_000), "nothing due: nothing late");
            Assert.That(PostalRules.ReliabilityBp(1000, 1000, 10_000), Is.EqualTo(10_000));
            Assert.That(PostalRules.ReliabilityBp(1000, 500, 10_000), Is.EqualTo(5000));
            Assert.That(PostalRules.ReliabilityBp(1000, 1000, 0), Is.EqualTo(PostalRules.RegionalOnTimePercent * 100), "no sorting centre");
            Assert.That(PostalRules.ReliabilityBp(1000, 1000, 5000), Is.EqualTo(8000));
        }

        [Test]
        public void QualityBonusIsAShareOfThePostScoreTimesReliability()
        {
            Assert.That(PostalRules.QualityBonus(100, 10_000), Is.EqualTo(PostalRules.QualityWeightPercent));
            Assert.That(PostalRules.QualityBonus(100, 0), Is.Zero);
            Assert.That(PostalRules.QualityBonus(0, 10_000), Is.Zero);
            Assert.That(PostalRules.QualityBonus(80, 5000), Is.EqualTo(2));
        }

        [Test]
        public void RoundsSweepEachOfficesStopsAndRespectTheLimits()
        {
            var stops = new List<MailStop>();
            // 100 buildings round office 1, 3 round office 2, 2 with no office.
            for (int i = 0; i < 100; i++)
            {
                stops.Add(Stop(1000 + (i % 10) * 30 - 135, 1000 + (i / 10) * 30 - 135, 300, 1));
            }

            stops.Add(Stop(-500, -500, 3000, 2));
            stops.Add(Stop(-520, -500, 3000, 2));
            stops.Add(Stop(-540, -500, 3000, 2));
            stops.Add(Stop(0, 0, 500, 0));
            stops.Add(Stop(10, 0, 500, 0));
            int next = 1;
            List<PostRound> rounds = PostalRules.Plan(stops, new[] { Office(1, 1000, 1000), Office(2, -500, -490) }, 30, ref next);

            int stopsOf1 = 0;
            long itemsOf1 = 0;
            foreach (PostRound r in rounds)
            {
                Assert.That(r.Stops, Is.LessThanOrEqualTo(PostalRules.MaxStopsPerRound));
                Assert.That(r.DailyItems, Is.LessThanOrEqualTo(PostalRules.MaxDailyItemsPerRound));
                Assert.That(r.ServiceSeconds, Is.EqualTo(PostalRules.BaseRoundSeconds + r.Stops * PostalRules.SecondsPerStop));
                Assert.That(new[] { 1, 2 }, Has.Member(r.Office), "stops with no office are not delivered by the city");
                if (r.Office == 1)
                {
                    stopsOf1 += r.Stops;
                    itemsOf1 += r.MonthlyItems;
                }
            }

            Assert.That(stopsOf1, Is.EqualTo(100));
            Assert.That(itemsOf1, Is.EqualTo(30_000));
            // 10 items a day a stop, 600 a round: 60 stops by items, but 40 by stops: 3 rounds.
            Assert.That(rounds.FindAll(r => r.Office == 1).Count, Is.EqualTo(3));
            // Office 2: 100 items a day per stop, three stops: one round.
            Assert.That(rounds.FindAll(r => r.Office == 2).Count, Is.EqualTo(1));
            Assert.That(next, Is.EqualTo(rounds.Count + 1), "round ids are handed out in order");
            Assert.That(rounds[0].Id, Is.EqualTo(1));

            // The same mail plans the same rounds, whatever order it came in.
            stops.Reverse();
            int again = 1;
            List<PostRound> twice = PostalRules.Plan(stops, new[] { Office(2, -500, -490), Office(1, 1000, 1000) }, 30, ref again);
            Assert.That(twice.Count, Is.EqualTo(rounds.Count));
            for (int i = 0; i < rounds.Count; i++)
            {
                Assert.That((twice[i].Office, twice[i].X, twice[i].Z, twice[i].Stops, twice[i].MonthlyItems),
                    Is.EqualTo((rounds[i].Office, rounds[i].X, rounds[i].Z, rounds[i].Stops, rounds[i].MonthlyItems)));
            }
        }

        [Test]
        public void RoundsParkAtOneOfTheirStops()
        {
            int next = 1;
            List<PostRound> rounds = PostalRules.Plan(new[] { Stop(0, 0, 30, 1), Stop(100, 0, 30, 1), Stop(48, 0, 30, 1) }, new[] { Office(1, 50, 200) }, 30, ref next);
            Assert.That(rounds.Count, Is.EqualTo(1));
            Assert.That((rounds[0].X, rounds[0].Z), Is.EqualTo((48f, 0f)), "the stop nearest the round's middle");
            Assert.That(rounds[0].DailyItems, Is.EqualTo(3));
        }

        [Test]
        public void TheLedgerCountsDailyRoundsAndWorksOutReliabilityAtMonthEnd()
        {
            var ledger = new PostalLedger();
            var rounds = new List<PostRound>
            {
                new PostRound { Id = 1, Office = 7, DailyItems = 100, MonthlyItems = 3000, Stops = 10 },
                new PostRound { Id = 2, Office = 7, DailyItems = 100, MonthlyItems = 3000, Stops = 10 },
            };
            Assert.That(ledger.StartMonth(rounds, 6000, 0, 10_000), Is.Empty);

            // Two vans free: a round each.
            List<PostCall> day1 = ledger.ReleaseDay(1, o => 2, o => 2);
            Assert.That(day1.Count, Is.EqualTo(2));
            Assert.That(day1[0].Items, Is.EqualTo(100));
            Assert.That(day1[0].Round, Is.Not.EqualTo(day1[1].Round));
            ledger.Released(day1[0], 501);
            ledger.Released(day1[1], 502);
            Assert.That(ledger.Delivered(501), Is.True);
            Assert.That(ledger.Delivered(501), Is.False, "once");
            Assert.That(ledger.DueThisMonth(7), Is.EqualTo(100), "counted when the van is done: the other is still out");

            // Day 2: one van free, both rounds go with it.
            List<PostCall> day2 = ledger.ReleaseDay(1, o => 2, o => 1);
            Assert.That(day2.Count, Is.EqualTo(1));
            Assert.That(day2[0].Rounds, Is.EqualTo(2));
            ledger.Released(day2[0], 503);
            ledger.Failed(503);
            Assert.That(ledger.RoundsMissed, Is.EqualTo(2));
            Assert.That(ledger.DueThisMonth(7), Is.EqualTo(300));
            Assert.That(ledger.DeliveredThisMonth(7), Is.EqualTo(100));
            Assert.That(ledger.ReliabilityBp(7), Is.EqualTo(10_000), "no month behind it yet");

            List<long> late = ledger.StartMonth(rounds, 6000, 0, 10_000);
            Assert.That(late, Is.Empty, "the van still out goes on");
            Assert.That(ledger.ReliabilityBp(7), Is.EqualTo(3333));
            Assert.That(ledger.Delivered(502), Is.True);
            Assert.That(ledger.DeliveredThisMonth(7), Is.EqualTo(100), "and counts in the new month");

            // A month no van came back in keeps the reliability.
            ledger.StartMonth(rounds, 6000, 0, 10_000);
            Assert.That(ledger.ReliabilityBp(7), Is.EqualTo(10_000));
            ledger.StartMonth(rounds, 6000, 0, 10_000);
            Assert.That(ledger.ReliabilityBp(7), Is.EqualTo(10_000));
        }

        [Test]
        public void MailWaitsForAVanAtAFastPace()
        {
            var ledger = new PostalLedger();
            var rounds = new List<PostRound>();
            for (int i = 1; i <= 25; i++) rounds.Add(new PostRound { Id = i, Office = 7, DailyItems = 10, MonthlyItems = 300, Stops = 1 });
            ledger.StartMonth(rounds, 7500, 0, 10_000);

            // A call stands for seven vans, seventy rounds: two days are fifty, the third day sends a full one.
            Assert.That(ledger.ReleaseDay(7, o => 1, o => 0), Is.Empty);
            Assert.That(ledger.ReleaseDay(7, o => 1, o => 0), Is.Empty);
            List<PostCall> third = ledger.ReleaseDay(7, o => 1, o => 0);
            Assert.That(third.Count, Is.EqualTo(1));
            Assert.That(third[0].Rounds, Is.EqualTo(70));
            Assert.That(third[0].Items, Is.EqualTo(700));
            Assert.That(ledger.RoundsWaiting(7), Is.EqualTo(5));

            // A van comes back: it takes what there is. An office without vans calls at once.
            Assert.That(ledger.ReleaseDay(7, o => 1, o => 1)[0].Rounds, Is.EqualTo(30));
            Assert.That(ledger.ReleaseDay(7, o => 0, o => 0)[0].Rounds, Is.EqualTo(25));

            // Held at a fast pace, sent at a slow one: by as many vans as it was held for, and the next day's by one.
            ledger.ReleaseDay(7, o => 1, o => 0);
            List<PostCall> slower = ledger.ReleaseDay(1, o => 1, o => 1);
            Assert.That(slower.Count, Is.EqualTo(1));
            Assert.That((slower[0].Rounds, slower[0].Weight), Is.EqualTo((50, 7)));
            Assert.That(ledger.ReleaseDay(1, o => 1, o => 1)[0].Weight, Is.EqualTo(1));

            // The office closes with mail waiting: it is late.
            ledger.ReleaseDay(7, o => 1, o => 0);
            ledger.StartMonth(new List<PostRound>(), 0, 0, 0);
            Assert.That(ledger.ReleaseDay(7, o => 0, o => 0), Is.Empty);
            Assert.That(ledger.RoundsMissed, Is.EqualTo(25));
            Assert.That(ledger.RoundsWaiting(7), Is.Zero);
        }

        [Test]
        public void TheLedgerSavesAndLoads()
        {
            var ledger = new PostalLedger { NextRoundId = 3 };
            ledger.StartMonth(new List<PostRound>
            {
                new PostRound { Id = 1, Office = 7, X = 10.5f, Z = -3f, DailyItems = 100, MonthlyItems = 3000, Stops = 10, ServiceSeconds = 270 },
                new PostRound { Id = 2, Office = 8, X = 1f, Z = 2f, DailyItems = 50, MonthlyItems = 1500, Stops = 4, ServiceSeconds = 180 },
            }, 4500, 200, 7000);
            List<PostCall> calls = ledger.ReleaseDay(1, o => 1, o => 1);
            ledger.Released(calls[0], 11);
            ledger.Released(calls[1], 12);
            ledger.ReleaseDay(7, o => 1, o => 0); // held
            ledger.Delivered(11);

            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) ledger.Write(w);
            ms.Position = 0;
            PostalLedger back;
            using (var r = new BinaryReader(ms)) back = PostalLedger.Read(r);

            Assert.That(back.NextRoundId, Is.EqualTo(3));
            Assert.That(back.RoundCount, Is.EqualTo(2));
            Assert.That(back.MailThisMonth, Is.EqualTo(4500));
            Assert.That(back.UnservedThisMonth, Is.EqualTo(200));
            Assert.That(back.SortedShareBp, Is.EqualTo(7000));
            Assert.That(back.OpenJobs, Is.EqualTo(new long[] { 12 }));
            Assert.That(back.OfficeOf(12), Is.EqualTo(8));
            Assert.That(back.RoundsWaiting(7), Is.EqualTo(1));
            Assert.That(back.DueThisMonth(7), Is.EqualTo(100));
            Assert.That(back.DeliveredThisMonth(7), Is.EqualTo(100));
            Assert.That(back.TotalDelivered, Is.EqualTo(100));

            var again = new MemoryStream();
            using (var w = new BinaryWriter(again, System.Text.Encoding.UTF8, true)) back.Write(w);
            Assert.That(again.ToArray(), Is.EqualTo(ms.ToArray()), "the same bytes again");
            Assert.That(back.Delivered(12), Is.True, "the van out when saved still delivers");
        }

        /// <summary>A place coverage did not assign takes the nearest post office, never a nearer sorting centre: it has no rounds (#1868).</summary>
        [Test]
        public void ASortingCentreIsNobodysPostOffice()
        {
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory(PostalRules.Category, "Post"));
            registry.Register(new ServiceType { Id = "post.office", CategoryId = PostalRules.Category, Demand = ServiceDemand.Households, Capacity = 5000, RangeMetres = 2000 });
            registry.Register(new ServiceType { Id = "post.sorting", CategoryId = PostalRules.Category, Demand = ServiceDemand.Mail, Capacity = 100_000, RangeMetres = 5000 });
            ServicePoint office = Office(1, 0, 0);
            office.TypeKey = registry.Find("post.office").Key;
            ServicePoint sorting = Office(2, 900, 0);
            sorting.TypeKey = registry.Find("post.sorting").Key;
            ServiceCoverageMap map = ServiceCoverageMap.Assign(registry, new ServiceSite[0], new[] { office, sorting });
            Assert.That(map.ServedBy(800, 0, PostalRules.Category), Is.EqualTo(1), "a firm beside the sorting centre");
            Assert.That(map.ServedBy(3000, 0, PostalRules.Category), Is.Zero, "only the sorting centre reaches it");
        }

        /// <summary>Rounds through the generic dispatcher (#281): a post office's vans do them and the ledger hears it.</summary>
        [Test]
        public void VansDoTheRoundsThroughTheDispatcher()
        {
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory(PostalRules.Category, "Post"));
            registry.Register(new ServiceType
            {
                Id = "post.office", CategoryId = PostalRules.Category, Demand = ServiceDemand.Households, Capacity = 5000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = 1, Kind = "van", LengthMetres = 5.9f, SpeedKmh = 90f, ServiceSeconds = 600 },
            });
            registry.Register(new ServiceType { Id = "post.sorting", CategoryId = PostalRules.Category, Demand = ServiceDemand.Mail, Capacity = 100_000, RangeMetres = 5000 });
            Assert.That(new ServiceSite { Households = 3, Residents = 7 }.DemandFor(ServiceDemand.Mail), Is.Zero, "a sorting centre serves no home");

            var d = new ServiceDispatcher();
            var ledger = new PostalLedger();
            d.Handle(PostalRules.RoundKind, new Hear(ledger));
            ServicePoint office = Office(1, 0, 0);
            office.TypeKey = registry.Find("post.office").Key;
            d.SetBuildings(new[] { office }, registry);

            int next = 1;
            List<PostRound> rounds = PostalRules.Plan(new[] { Stop(200, 0, 300, 1), Stop(-200, 0, 300, 1) }, new[] { office }, 30, ref next);
            ledger.StartMonth(rounds, 600, 0, 10_000);
            ulong day = 3600 * SimConstants.TicksPerSecond;
            Send(ledger, d, 1, 0);

            for (ulong t = 0; t <= day; t++) d.Update(t, null);
            Assert.That(ledger.DeliveredThisMonth(1), Is.EqualTo(ledger.DueThisMonth(1)), "one van, done well within the day");
            Assert.That(ledger.OpenJobs, Is.Empty);
            Assert.That(d.Stats.Completed, Is.EqualTo(rounds.Count));
        }

        static void Send(PostalLedger ledger, ServiceDispatcher d, int weight, ulong tick)
        {
            foreach (PostCall r in ledger.ReleaseDay(weight, d.Fleet, o => d.Free(o) - d.Waiting))
            {
                ledger.Released(r, d.Call(new ServiceCall
                {
                    Category = PostalRules.Category, Kind = PostalRules.RoundKind, X = r.X, Z = r.Z,
                    ServiceSeconds = r.ServiceSeconds, Target = r.Round, Amount = r.Items, Weight = r.Weight, ExpiresAfterTicks = PostalRules.CallExpiresTicks,
                }, tick));
            }
        }

        /// <summary>The post office of the content, four vans, with its 5 000 households in houses of their own: the most walking.</summary>
        [TestCase(1, 3600)]
        [TestCase(7, 514)]
        [TestCase(30, 120)]
        [TestCase(90, 40)]
        public void AFullyStaffedPostOfficeServesItsHouseholdsAtEveryPace(int weight, int secondsPerDay)
        {
            PostalLedger ledger = RunOffice(day => (weight, secondsPerDay), System.Math.Max(61, 6 * 3600 / secondsPerDay + 1));
            Assert.That(ledger.TotalDelivered, Is.GreaterThan(ledger.TotalDue * 95 / 100));
            Assert.That(ledger.ReliabilityBp(1), Is.GreaterThan(9_500));
        }

        [Test]
        public void ThePaceMayChangeWhileTheVansAreOut()
        {
            PostalLedger ledger = RunOffice(day => day % 20 < 10 ? (90, 40) : day % 20 < 12 ? (1, 3600) : (30, 120), 121);
            Assert.That(ledger.TotalDelivered, Is.GreaterThan(ledger.TotalDue * 90 / 100));
        }

        static PostalLedger RunOffice(System.Func<int, (int weight, int seconds)> pace, int days)
        {
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory(PostalRules.Category, "Post"));
            registry.Register(new ServiceType
            {
                Id = "post.office", CategoryId = PostalRules.Category, Demand = ServiceDemand.Households, Capacity = 5000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = 4, Kind = "van", SpeedKmh = 90f, ServiceSeconds = 600 },
            });
            var d = new ServiceDispatcher();
            var ledger = new PostalLedger();
            d.Handle(PostalRules.RoundKind, new Hear(ledger));
            ServicePoint office = Office(1, 0, 0);
            office.TypeKey = registry.Find("post.office").Key;
            d.SetBuildings(new[] { office }, registry);
            var stops = new List<MailStop>();
            for (int i = 0; i < 5000; i++) stops.Add(Stop(35 * (i % 71) - 1225, 35 * (i / 71) - 1225, PostalRules.HouseholdItems(1), 1));
            int next = 1;
            ulong tick = 0;
            long mail = 0;
            for (int day = 0; day < days; day++)
            {
                if (day % 30 == 0) ledger.StartMonth(PostalRules.Plan(stops, new[] { office }, 30, ref next), 125_000, 0, 10_000);
                foreach (PostRound r in ledger.Rounds) mail += r.DailyItems;
                (int weight, int seconds) = pace(day);
                Send(ledger, d, weight, tick);
                for (ulong end = tick + (ulong)seconds * SimConstants.TicksPerSecond; tick < end; tick += SimConstants.TicksPerSecond) d.Update(tick, null);
            }

            long open = 0;
            foreach (ServiceJob j in d.Jobs)
            {
                if (ledger.OfficeOf(j.Id) != 0) open += j.Call.Amount;
            }

            Assert.That(ledger.TotalDue + open, Is.LessThanOrEqualTo(mail), "nothing counted twice");
            Assert.That(mail - ledger.TotalDue - open, Is.LessThan(mail / 5), "and only what waits for a van left");
            return ledger;
        }

        [Test]
        public void AnOldSavesRoundsAreCountedWhenTheirVansAreDone()
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(3); // next round
            w.Write(6000L); // mail
            w.Write(0L); // unserved
            w.Write(10_000); // sorted
            w.Write(500L); // due
            w.Write(200L); // delivered
            w.Write(1); // missed
            w.Write(1); // rounds
            w.Write(2);
            w.Write(7);
            w.Write(1f);
            w.Write(2f);
            w.Write(10);
            w.Write(3000);
            w.Write(100);
            w.Write(270);
            w.Write(1); // calls out
            w.Write(55L);
            w.Write(2);
            w.Write(1); // months
            w.Write(7);
            w.Write(500L);
            w.Write(200L);
            w.Write(0); // reliability
            ms.Position = 0;
            PostalLedger ledger = PostalLedger.Read(new BinaryReader(ms), 1);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(ledger.DueThisMonth(7), Is.EqualTo(400));
            Assert.That(ledger.Delivered(55), Is.True);
            Assert.That(ledger.DueThisMonth(7), Is.EqualTo(500));
            Assert.That(ledger.DeliveredThisMonth(7), Is.EqualTo(300));
            Assert.That(ledger.TotalDue, Is.EqualTo(500));
        }

        sealed class Hear : ServiceJobHandler
        {
            readonly PostalLedger m_Ledger;
            public Hear(PostalLedger ledger) => m_Ledger = ledger;
            public override void Completed(ServiceDispatcher d, ServiceJob job, ulong tick) => m_Ledger.Delivered(job.Id);
            public override void Failed(ServiceDispatcher d, ServiceJob job, ServiceJobEnd why, ulong tick) => m_Ledger.Failed(job.Id);
        }
    }
}
