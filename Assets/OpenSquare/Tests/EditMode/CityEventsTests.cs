using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>
    /// City events (issue #761): their data, where they are held, how many come and
    /// when, a run's route, and the saved log. The ECS side (CityEventSystem) is in
    /// CityEventSystemTests. Pure: runs in .NET too.
    /// </summary>
    public class CityEventsTests
    {
        static int Day(int year, int month, int day) => (int)GameCalendar.DaysFromCivil(year, month, day);

        static CityEventSpec Spec(string more = "", string kind = "festival")
        {
            var errors = new List<string>();
            RegionCalendar c = RegionCalendar.Parse("p", "t", $"id = \"t\"\n[[event]]\nid = \"e\"\nname = \"E\"\nkind = \"{kind}\"\nday = \"main_rest\"\nstart = \"10:00\"\n" + more, errors);
            Assert.That(errors, Is.Empty);
            return c.Events.Single();
        }

        [Test]
        public void AnEventReadsItsData()
        {
            CityEventSpec e = Spec("hours = 6.5\nstay = 60\ndraw = 120\nvisitors = 15\ncapacity = 9000\ncatchment = 3000\npopulation = 500\nplaces = [\"park\"]\ncloses = 80\nneeds = [\"police\", \"health\"]\ncost = 300\ncost_per_head = 0.3\nincome_per_head = 1.25\n", "market");
            Assert.That(e.Kind, Is.EqualTo(CityEventKind.Market));
            Assert.That(e.StartMinute, Is.EqualTo(600));
            Assert.That(e.DurationMinutes, Is.EqualTo(390));
            Assert.That(e.StayMinutes, Is.EqualTo(60));
            Assert.That((e.DrawPermille, e.VisitorsPercent, e.Capacity, e.CatchmentMetres, e.MinPopulation, e.ClosesMetres), Is.EqualTo((120, 15, 9000, 3000, 500, 80)));
            Assert.That(e.Places, Is.EqualTo(new[] { "park" }));
            Assert.That(e.Needs, Is.EqualTo(new[] { "police", "health" }));
            Assert.That((e.CostCents, e.CostCentsPerHead, e.IncomeCentsPerHead), Is.EqualTo((30_000L, 30L, 125L)));
            Assert.That(e.Regular, Is.True, "held each week");
            Assert.That(Spec("season = \"summer\"\nweek_of_season = 2\n").Regular, Is.False);
            CityEventSpec concert = Spec("hours = 3\n", "concert");
            Assert.That(concert.StayMinutes, Is.EqualTo(concert.DurationMinutes), "a concert is heard to its end");
        }

        [Test]
        public void ItIsDueOnItsDaysInACityLargeEnough()
        {
            CityEventSpec e = Spec("population = 1000\n");
            int sunday = Day(2026, 10, 4);
            Assert.That(CityEvents.IsDue(e, sunday, false, null, 1000), Is.True);
            Assert.That(CityEvents.IsDue(e, sunday, false, null, 999), Is.False);
            Assert.That(CityEvents.IsDue(e, sunday + 1, false, null, 5000), Is.False);
            Assert.That(CityEvents.NextDay(e, sunday, false, null, 5000), Is.EqualTo(sunday + 7));
            Assert.That(CityEvents.NextDay(e, sunday, false, null, 10), Is.EqualTo(-1));
        }

        [Test]
        public void TheLargestFreePlaceOfItsFirstKindHoldsIt()
        {
            CityEventSpec e = Spec("places = [\"square\", \"park\"]\n");
            var hosts = new List<EventHost>
            {
                new EventHost { Id = 1, Place = "park", Capacity = 900 }, new EventHost { Id = 2, Place = "square", Capacity = 100 },
                new EventHost { Id = 4, Place = "square", Capacity = 300 }, new EventHost { Id = 3, Place = "square", Capacity = 300 },
            };
            Assert.That(CityEvents.ChooseHost(e, hosts, 0, null), Is.EqualTo(3), "of two alike the lower id");
            Assert.That(CityEvents.ChooseHost(e, hosts, 0, new[] { 3 }), Is.EqualTo(4));
            Assert.That(CityEvents.ChooseHost(e, hosts, 0, new[] { 2, 3, 4 }), Is.EqualTo(1), "a free park before a busy square");
            Assert.That(CityEvents.ChooseHost(e, hosts, 0, new[] { 1, 2, 3, 4 }), Is.EqualTo(3), "all busy: they share");
            Assert.That(CityEvents.ChooseHost(e, hosts, 1, new[] { 1 }), Is.EqualTo(1), "the player's choice stands");
            Assert.That(CityEvents.ChooseHost(e, hosts, 77, null), Is.EqualTo(3), "a place demolished since");
            Assert.That(CityEvents.ChooseHost(Spec("places = [\"square\"]\n"), hosts, 1, null), Is.EqualTo(3), "not of a kind that holds it");
            Assert.That(CityEvents.ChooseHost(e, new List<EventHost>(), 0, null), Is.EqualTo(0));
        }

        [Test]
        public void TheCrowdIsTheDrawCutByWeatherAndByMissingServices()
        {
            CityEventSpec e = Spec("draw = 100\nvisitors = 20\ncapacity = 1100\n");
            Assert.That(CityEvents.Attendance(e, 10_000, 100, true), Is.EqualTo((1000, 100)), "residents first, up to its capacity");
            Assert.That(CityEvents.Attendance(e, 10_000, 60, true), Is.EqualTo((800, 160)), "half of the weather's cut");
            Assert.That(CityEvents.Attendance(e, 10_000, 100, false), Is.EqualTo((500, 100)));
            Assert.That(CityEvents.Attendance(e, 0, 100, true), Is.EqualTo((0, 0)));
            Assert.That(CityEvents.Attendance(e, 1_000_000_000, 100, true), Is.EqualTo((1100, 0)));
        }

        [Test]
        public void PeopleComeAndGoWithinTheEvent()
        {
            CityEventSpec market = Spec("hours = 6\nstay = 60\n", "market"), concert = Spec("hours = 3\n", "concert");
            for (ulong i = 0; i < 200; i++)
            {
                ulong draw = i * 0x9E3779B97F4A7C15UL;
                Assert.That(CityEvents.ArriveMinute(market, draw), Is.InRange(600, 600 + 300));
                Assert.That(CityEvents.BackMinute(market, draw), Is.EqualTo(CityEvents.ArriveMinute(market, draw) + 60));
                Assert.That(CityEvents.LeaveMinute(market, 601, draw), Is.EqualTo(CityEvents.ArriveMinute(market, draw) - 11));
                Assert.That(CityEvents.ArriveMinute(concert, draw), Is.InRange(570, 600), "before it starts");
                Assert.That(CityEvents.BackMinute(concert, draw), Is.InRange(780, 804), "after it ends");
            }
        }

        [Test]
        public void VisitorsComeInWaves()
        {
            List<(int startMinute, int people)> waves = CityEvents.VisitorWaves(600, 360, 90, 10);
            Assert.That(waves.Select(w => w.startMinute), Is.EqualTo(new[] { 600, 690, 780, 870 }));
            Assert.That(waves.Sum(w => w.people), Is.EqualTo(10));
            Assert.That(CityEvents.VisitorWaves(600, 180, 180, 10), Is.EqualTo(new List<(int, int)> { (600, 10) }));
            Assert.That(CityEvents.VisitorWaves(600, 180, 180, 0), Is.Empty);
        }

        [Test]
        public void EventsAreToldApartByTheirIds()
        {
            Assert.That(CityEvents.Salt("market"), Is.EqualTo(CityEvents.Salt("market")));
            Assert.That(CityEvents.Salt("market"), Is.Not.EqualTo(CityEvents.Salt("festival")));
            Assert.That(CityEvents.Salt(null), Is.GreaterThanOrEqualTo(1000));
        }

        // ---------- A run's route ----------

        [Test]
        public void ARunIsALoopOfAboutItsLength()
        {
            // Five by five corners, 250 m apart.
            const int N = 5;
            var streets = new List<RaceRoute.Street>();
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    int at = y * N + x;
                    if (x + 1 < N) streets.Add(new RaceRoute.Street(at, at + 1, 250, (ulong)streets.Count + 1));
                    if (y + 1 < N) streets.Add(new RaceRoute.Street(at, at + N, 250, (ulong)streets.Count + 1));
                }
            }

            RaceRoute route = RaceRoute.Find(N * N, streets, 0, 2000);
            Assert.That(route, Is.Not.Null);
            Assert.That(route.Metres, Is.EqualTo(2000));
            Assert.That(route.OutAndBack, Is.False);
            Assert.That(route.Streets, Is.Unique);
            int corner = 0;
            foreach (ulong id in route.Streets)
            {
                RaceRoute.Street s = streets[(int)id - 1];
                Assert.That(corner == s.A || corner == s.B, Is.True, "each street starts where the last ended");
                corner = corner == s.A ? s.B : s.A;
            }

            Assert.That(corner, Is.EqualTo(0), "it ends where it started");
            Assert.That(RaceRoute.Find(N * N, streets, 0, 2000).Streets, Is.EqualTo(route.Streets));
        }

        [Test]
        public void WithNoLoopItRunsOutAndBack()
        {
            var line = new List<RaceRoute.Street>();
            for (int i = 0; i < 9; i++) line.Add(new RaceRoute.Street(i, i + 1, 100, (ulong)i + 1));
            RaceRoute route = RaceRoute.Find(10, line, 0, 1000);
            Assert.That(route.OutAndBack, Is.True);
            Assert.That(route.Metres, Is.EqualTo(1000));
            Assert.That(route.Streets, Is.EqualTo(new ulong[] { 1, 2, 3, 4, 5 }));
            Assert.That(RaceRoute.Find(2, new List<RaceRoute.Street> { new RaceRoute.Street(0, 1, 10, 1) }, 0, 1000), Is.Null, "too short a street");
            Assert.That(RaceRoute.Find(0, new List<RaceRoute.Street>(), 0, 1000), Is.Null);
        }

        // ---------- The log ----------

        static CityEventRecord Record(int day, params ulong[] roads) => new CityEventRecord
        {
            Day = day, EventId = "market", Name = "Weekly market", Kind = CityEventKind.Market, HostId = 7, StartMinute = 600, DurationMinutes = 120, StayMinutes = 60,
            Residents = 80, Visitors = 20, Trips = 11, CostCents = 5000, IncomeCents = 7000, Covered = false, RouteMetres = 0, Roads = roads,
        };

        [Test]
        public void StreetsShutBeforeItOpensAndOpenAfterItEnds()
        {
            var log = new CityEventLog();
            const int D = 20_000;
            log.Add(Record(D, 3, 5));
            log.Add(Record(D));
            long At(int minute) => D * GameCalendar.MsPerDay + minute * GameCalendar.MsPerMinute;
            Assert.That(log.Update(At(539)), Is.False);
            Assert.That(log.Update(At(540)), Is.True, "an hour before it opens");
            Assert.That(log.Recent[0].Shut, Is.True);
            Assert.That(log.Recent[1].Shut, Is.False, "it closes no street");
            Assert.That(log.Update(At(700)), Is.False);
            Assert.That(log.Recent[0].OnAt(At(700)), Is.True);
            Assert.That(log.Update(At(749)), Is.False);
            Assert.That(log.Update(At(750)), Is.True, "half an hour after it ends");
            Assert.That(log.Recent[0].Shut, Is.False);
        }

        [Test]
        public void AnEventWithItsStreetsShutIsNotForgotten()
        {
            var log = new CityEventLog();
            CityEventRecord shut = Record(1, 9);
            shut.Shut = true;
            log.Add(shut);
            for (int i = 0; i < CityEventLog.RecentCount + 5; i++) log.Add(Record(2 + i));
            Assert.That(log.Recent[0], Is.SameAs(shut));
            shut.Shut = false;
            log.Add(Record(100));
            Assert.That(log.Recent.Count, Is.EqualTo(CityEventLog.RecentCount));
            Assert.That(log.Find("market", 1), Is.Null);
            Assert.That(log.Find("market", 100), Is.Not.Null);
        }

        [Test]
        public void TheLogIsSavedWhole()
        {
            var log = new CityEventLog { LastDay = 20_001 };
            CityEventRecord r = Record(20_000, 3, 5, ulong.MaxValue);
            r.Shut = true;
            log.Add(r);
            log.SetOn("park-concert", false);
            log.SetHost("market", 42);
            log.SetHost("festival", 5);
            log.SetHost("festival", 0);

            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) log.Write(w);
            ms.Position = 0;
            CityEventLog back;
            using (var reader = new BinaryReader(ms, System.Text.Encoding.UTF8, true)) back = CityEventLog.Read(reader);
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(back.LastDay, Is.EqualTo(20_001));
            Assert.That((back.Events, back.Attendance, back.CostCents, back.IncomeCents), Is.EqualTo((1, 100L, 5000L, 7000L)));
            Assert.That(back.IsOn("park-concert"), Is.False);
            Assert.That(back.IsOn("market"), Is.True);
            Assert.That(back.HostOf("market"), Is.EqualTo(42));
            Assert.That(back.HostOf("festival"), Is.EqualTo(0));
            CityEventRecord b = back.Recent.Single();
            Assert.That((b.Day, b.EventId, b.Name, b.Kind, b.HostId, b.StartMinute, b.DurationMinutes), Is.EqualTo((r.Day, r.EventId, r.Name, r.Kind, r.HostId, r.StartMinute, r.DurationMinutes)));
            Assert.That((b.StayMinutes, b.Residents, b.Visitors, b.Trips, b.Covered, b.Shut), Is.EqualTo((60, 80, 20, 11, false, true)));
            Assert.That(b.Roads, Is.EqualTo(r.Roads));

            ms.Position = 0;
            ms.WriteByte(99);
            ms.Position = 0;
            using (var reader = new BinaryReader(ms)) Assert.That(() => CityEventLog.Read(reader), Throws.InstanceOf<InvalidDataException>());
        }
    }
}
