using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The trains to and from a sorting yard (#1364): made up of the wagons that wait, worked at a terminal and only shunted at the yard, and a day of them between two terminals, the yard and the map's edge.</summary>
    public class YardTrainTests
    {
        const int Trip = 200, SidingTrip = 201, Through = 300;
        const long Pad = 5, Siding = 6, Yard = 50, End = -300;
        const float Metres = 300f;
        const int Shunt = 300;
        static readonly MapPoint PadGate = new MapPoint(4_000, 0), SidingGate = new MapPoint(4_500, 0), YardAt = new MapPoint(3_000, 0), Edge = new MapPoint(0, 0);

        ModPackage m_Germany;
        AssetCatalog m_Catalog;
        WagonloadTrains m_Trains;
        TerminalModel m_Pad, m_Siding;
        RailFreightBook m_Book;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            m_Germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            m_Catalog = AssetCatalog.Build(new[] { m_Germany }, new List<string>());
            m_Trains = WagonloadTrains.Of(m_Catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), null);
            m_Pad = Terminal(Pad, PadGate, 410f, Place(LoadingPlaceKind.ContainerPad, 2), Place(LoadingPlaceKind.BulkPit), Place(LoadingPlaceKind.BulkLoader));
            m_Siding = Terminal(Siding, SidingGate, 410f, Place(LoadingPlaceKind.BulkPit), Place(LoadingPlaceKind.BulkLoader));
            m_Siding.Firm = 9;
            m_Book = new RailFreightBook { Terms = new WagonloadTerms { WagonKg = (y, s) => m_Trains.WagonKg(s) } };
            m_Book.SetYards(new[] { new SortingYard { Key = Yard, Number = 50, At = YardAt, Open = true, WagonsPerDay = 500, TrainsHeld = 3, WagonsHeld = 200, TrainWagons = m_Trains.UsualWagons(Metres) } });
            m_Book.SetRoutes(new[]
            {
                new FreightRoute { Line = Trip, YardKey = Pad, Yard = PadGate, EdgeKey = Yard, Edge = YardAt, Trains = 1, Work = m_Pad, Leg = WagonloadLeg.Trip },
                new FreightRoute { Line = SidingTrip, YardKey = Siding, Yard = SidingGate, EdgeKey = Yard, Edge = YardAt, Trains = 1, Work = m_Siding, Leg = WagonloadLeg.Trip },
                new FreightRoute { Line = Through, YardKey = Yard, Yard = YardAt, EdgeKey = End, Edge = Edge, Trains = 2, Leg = WagonloadLeg.Through },
            });
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
            m_Germany?.Dispose();
        }

        long m_Shipment;

        // Handed in at a terminal, or beyond the map for it: an order of its own, or part of the one named.
        void Wait(long terminal, bool import, StockClass stock, long kg, ulong ready = 0, long order = 0)
        {
            Assert.That(m_Book.TryRoute(Edge, terminal, out FreightRoute way), Is.True);
            m_Book.Consign(new Consignment
            {
                Shipment = order != 0 ? order : ++m_Shipment, Line = way.Line, BoardKey = import ? way.EdgeKey : way.YardKey, AlightKey = import ? way.YardKey : way.EdgeKey, Yard = way.Yard,
                Stock = stock, Cargo = CargoClass.General, MassKg = kg, ToFirm = import ? 1 : -1, To = new MapPoint(9, 9), ReadyTick = ready,
            });
        }

        WagonloadVisit Call(int line, TerminalModel work, long here, ulong tick, TransitVehicleType train, StockClass stock, int real = 1, int pace = 1, int closed = 0) =>
            WagonloadVisits.Call(m_Book, m_Trains, work, line, 0, here, tick, train, stock, Metres, real, pace, closed);

        // ---- made up -----------------------------------------------------------------------

        [Test]
        public void EveryClassHasAWagon()
        {
            foreach (StockClass s in new[] { StockClass.Box, StockClass.General, StockClass.Bulk, StockClass.Oil, StockClass.Gas, StockClass.Livestock, StockClass.Vehicles })
            {
                Assert.That(m_Trains.WagonKg(s), Is.GreaterThan(1_000), s.ToString());
                Assert.That(m_Trains.WagonMm(s), Is.InRange(8_000, 40_000), s.ToString());
            }

            TransitVehicleType usual = m_Trains.Usual(Metres);
            Assert.That(usual.LengthMetres, Is.InRange(Metres - 30f, Metres));
            Assert.That(TerminalCalls.WagonsOf(usual), Is.EqualTo(m_Trains.UsualWagons(Metres)));
            Assert.That(WagonloadTrains.Of(null, default, null), Is.Null, "no stock, no trains");
            Assert.That(WagonloadTrains.Of(m_Catalog, new YardTrack(600, false, false), null), Is.Null);
        }

        [Test]
        public void ATrainIsMadeOfTheWagonsThatWait()
        {
            long coal = m_Trains.WagonKg(StockClass.Bulk);
            Wait(Pad, false, StockClass.Bulk, 2 * coal + 1);
            Wait(Pad, false, StockClass.Box, 5_000);
            WagonloadVisit v = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock);
            Assert.That(v.Train.WagonGroups.Select(g => (g.Stock, g.Wagons)), Is.EqualTo(new[] { (StockClass.Box, 1), (StockClass.Bulk, 3) }));
            Assert.That(v.Stock, Is.EqualTo(StockClass.Box));
            Assert.That(v.Calls.Select(c => (c.BeforeKg, c.OffKg, c.OnKg)), Is.EqualTo(new[] { (0L, 0L, 5_000L), (0L, 0L, 2 * coal + 1) }));
            Assert.That(v.Seconds, Is.GreaterThan(Shunt), "shunted, and loaded at the terminal's places");

            // At the yard the wagons are uncoupled and none are there to take: it goes back with its own, empty.
            WagonloadVisit y = Call(Trip, null, Yard, 9_000, v.Train, v.Stock);
            Assert.That((y.Train.Id, y.Seconds, m_Book.AboardKg(Trip, 0)), Is.EqualTo((v.Train.Id, Shunt, 0L)));
            Assert.That(y.Calls.All(c => c.AfterKg == 0 && c.IsSet), Is.True);
            Assert.That(m_Book.Waiting.All(c => c.BoardKey == Yard && c.Line == Through), Is.True);
        }

        [Test]
        public void AtTheYardItTakesLoadedWagonsAtOnce()
        {
            Wait(Siding, true, StockClass.Bulk, 100_000);
            WagonloadVisit edge = WagonloadVisits.Call(m_Book, m_Trains, null, Through, 0, End, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, Metres);
            Assert.That((edge.Stock, edge.Train.WagonGroups, edge.Seconds), Is.EqualTo((StockClass.Bulk, (WagonGroup[])null, Shunt)), "one class: an ordinary train");
            WagonloadVisits.Call(m_Book, m_Trains, null, Through, 0, Yard, 1_000, edge.Train, edge.Stock, Metres);
            ulong sorted = m_Book.Waiting.Single().ReadyTick;
            Assert.That(sorted, Is.GreaterThan((ulong)(1_000 + Shunt * SimConstants.TicksPerSecond)));
            WagonloadVisit v = Call(SidingTrip, null, Yard, sorted, m_Trains.Usual(Metres), m_Trains.UsualStock);
            Assert.That((v.Seconds, m_Book.AboardKg(SidingTrip, 0)), Is.EqualTo((Shunt, 100_000L)));
            Assert.That(v.Calls.Sum(c => c.BeforeKg), Is.EqualTo(100_000), "drawn full from the start: nobody loads coal there");
            Assert.That(v.Calls.Sum(c => c.OnKg), Is.Zero);
            WagonloadVisit home = Call(SidingTrip, m_Siding, Siding, sorted + 5_000, v.Train, v.Stock);
            Assert.That(home.Calls.Sum(c => c.OffKg), Is.EqualTo(100_000), "seen going off");
            Assert.That(home.Seconds, Is.EqualTo(TerminalCalls.LeadSeconds(m_Siding, v.Train) + RailFreight.SecondsAt(100_000, m_Siding.KgPerHour(StockClass.Bulk, false, TerminalCalls.WagonsOf(v.Train)))));
        }

        [Test]
        public void NoTrainIsLongerThanItMayBe()
        {
            for (int i = 0; i < 40; i++) Wait(Pad, false, i % 3 == 0 ? StockClass.Bulk : i % 3 == 1 ? StockClass.Box : StockClass.Oil, 30_000);
            WagonloadVisit v = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock);
            Assert.That(v.Train.LengthMetres, Is.InRange(Metres - 30f, Metres));
            Assert.That(m_Book.Waiting.Count(c => c.BoardKey == Pad), Is.GreaterThan(0), "the rest waits");
            // The tracks have become shorter: an empty train is, too.
            WagonloadVisit y = WagonloadVisits.Call(m_Book, m_Trains, null, Trip, 0, Yard, 10, v.Train, v.Stock, 150f);
            Assert.That(y.Train.LengthMetres, Is.LessThanOrEqualTo(150f));
        }

        [Test]
        public void OneThatStandsForManyIsDrawnAsOneOfThem()
        {
            long coal = m_Trains.WagonKg(StockClass.Bulk), box = m_Trains.WagonKg(StockClass.Box);
            Wait(Pad, false, StockClass.Bulk, 60 * coal);
            Wait(Pad, false, StockClass.Box, 20 * box);
            WagonloadVisit v = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, pace: 30);
            Assert.That((v.RealTrains, m_Book.AboardKg(Trip, 0)), Is.EqualTo((30, 60 * coal + 20 * box)), "all of it at once");
            Assert.That(v.Train.LengthMetres, Is.LessThanOrEqualTo(Metres));
            Assert.That(v.Train.WagonGroups.Select(g => g.Stock), Is.EqualTo(new[] { StockClass.Box, StockClass.Bulk }));
            foreach (WagonGroup g in v.Train.WagonGroups)
            {
                long drawn = WagonloadTrains.DrawnKg(g, m_Book.AboardKg(Trip, 0, g.Stock));
                Assert.That(drawn, Is.InRange(g.WagonKg * g.Wagons / 2, g.WagonKg * g.Wagons), g.ToString());
            }

            TransitVehicleType one = Call(Trip, m_Pad, Pad, 5, v.Train, v.Stock, v.RealTrains, 1).Train;
            Assert.That(one.Id, Is.EqualTo(v.Train.Id), "loaded, it stays what it is");
        }

        [Test]
        public void LateGoodsRideInTheWagonsThatAreFree()
        {
            long coal = m_Trains.WagonKg(StockClass.Bulk);
            Wait(Pad, false, StockClass.Bulk, 3 * coal);
            WagonloadVisit full = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock);
            Wait(Pad, false, StockClass.Bulk, coal);
            Assert.That(WagonloadVisits.LoadLate(m_Book, m_Trains, Trip, 0, Pad, 5, full.Train, full.Stock), Is.Zero, "every wagon is taken");
            Call(Trip, null, Yard, 10, full.Train, full.Stock);
            Wait(Pad, false, StockClass.Oil, 1_000);
            // Back empty with three coal wagons, before anything is loaded.
            Assert.That(WagonloadVisits.LoadLate(m_Book, m_Trains, Trip, 0, Pad, 20, full.Train, full.Stock), Is.EqualTo(coal), "coal, but no oil in a coal wagon");
        }

        [Test]
        public void AnEmptyTrainDoesNotTurnBackAtTheYardAtOnce()
        {
            TransitVehicleType usual = m_Trains.Usual(Metres);
            Assert.That(Call(Trip, null, Yard, 0, usual, m_Trains.UsualStock).Seconds, Is.EqualTo(Shunt), "its locomotive goes round");
            Assert.That(Call(Trip, m_Pad, Pad, 0, usual, m_Trains.UsualStock).Seconds, Is.Zero, "at the terminal it rests by the timetable");
        }

        [Test]
        public void AtTheYardItStandsForAsManyAsTheCalendarSaysThen()
        {
            long wagon = m_Trains.WagonKg(StockClass.Box), kg = 10L * m_Trains.UsualWagons(Metres) * wagon;
            Wait(Pad, false, StockClass.Box, kg);
            WagonloadVisit out_ = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, 30, 30);
            Assert.That((out_.RealTrains, m_Book.AboardKg(Trip, 0)), Is.EqualTo((30, kg)));
            // The pace has gone down since: all its wagons are uncoupled, and it goes back as one train.
            WagonloadVisit yard = Call(Trip, null, Yard, 9_000, out_.Train, out_.Stock, out_.RealTrains, 1);
            Assert.That((yard.RealTrains, m_Book.AboardKg(Trip, 0)), Is.EqualTo((1, 0L)));
            Assert.That(m_Book.Waiting.Sum(c => c.MassKg), Is.EqualTo(kg), "all of it waits at the yard");
            // The yard's own train takes what one real train holds, and the rest waits for the next.
            ulong ready = m_Book.Waiting.Max(c => c.ReadyTick);
            WagonloadVisit on = WagonloadVisits.Call(m_Book, m_Trains, null, Through, 0, Yard, ready, m_Trains.Usual(Metres), m_Trains.UsualStock, Metres);
            Assert.That((on.RealTrains, m_Book.AboardKg(Through, 0)), Is.EqualTo((1, m_Trains.UsualWagons(Metres) * wagon)));
            Assert.That(m_Book.AboardKg(Through, 0) + m_Book.Waiting.Sum(c => c.MassKg), Is.EqualTo(kg));
        }

        [Test]
        public void AClosedTerminalKeepsItWaiting()
        {
            Wait(Pad, false, StockClass.Box, 5_000);
            int open = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock).Seconds;
            SetUp();
            Wait(Pad, false, StockClass.Box, 5_000);
            Assert.That(Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, closed: 7_200).Seconds, Is.EqualTo(open + 7_200));
            Assert.That(Call(SidingTrip, m_Siding, Siding, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, closed: 7_200).Seconds, Is.Zero, "with nothing to do it need not wait");
        }

        [Test]
        public void OnAShortTrackATrainStillTakesAWagonOfEveryClass([Values(1, 24, 720)] int pace)
        {
            // Room for one container wagon, and for none of the longest there is.
            StockClass longest = StockClass.Box;
            for (StockClass s = StockClass.Box; s < StockClass.Parcels; s++)
            {
                if (m_Trains.WagonMm(s) > m_Trains.WagonMm(longest)) longest = s;
            }

            Assert.That(m_Trains.WagonMm(longest), Is.GreaterThan(m_Trains.WagonMm(m_Trains.UsualStock) + 1_000));
            float metres = m_Trains.LocoMetres + m_Trains.WagonMm(m_Trains.UsualStock) / 1000f + 0.5f;
            long kg = pace * m_Trains.WagonKg(longest);
            Wait(Siding, false, longest, kg);
            WagonloadVisit v = WagonloadVisits.Call(m_Book, m_Trains, m_Siding, SidingTrip, 0, Siding, 0, m_Trains.Usual(metres), m_Trains.UsualStock, metres, pace, pace);
            Assert.That(m_Book.AboardKg(SidingTrip, 0), Is.EqualTo(kg), "a wagon on each real train");
            Assert.That((v.Stock, TerminalCalls.WagonsOf(v.Train)), Is.EqualTo((longest, 1)));
            WagonloadVisits.Call(m_Book, m_Trains, null, SidingTrip, 0, Yard, 9_000, v.Train, v.Stock, metres, v.RealTrains, pace);
            Assert.That(m_Book.BlocksAt(Yard).Sum(b => b.Kg), Is.EqualTo(kg));
        }

        [Test]
        public void AClassIsTooLongWhereItsWagonAndTheLocomotiveDoNotFit()
        {
            Assert.That(m_Trains.TooLong(Metres), Is.Zero);
            for (StockClass s = StockClass.Box; s < StockClass.Parcels; s++)
            {
                float metres = m_Trains.LocoMetres + m_Trains.WagonMm(s) / 1000f;
                Assert.That(m_Trains.TooLong(metres) & (1u << (int)s), Is.Zero, s.ToString());
                Assert.That(m_Trains.TooLong(metres - 0.1f) & (1u << (int)s), Is.Not.Zero, s.ToString());
            }
        }

        [Test]
        public void TheSameTrafficIsSortedAlikeAtEveryPace([Values(1, 24, 168, 720)] int pace)
        {
            m_Book.Terms.Pace = () => pace;
            long coal = m_Trains.WagonKg(StockClass.Bulk);
            int half = (int)Math.Ceiling(m_Trains.UsualWagons(Metres) * (double)FreightTrackRules.Current.WagonloadDirectShare);
            // On every real train a few wagons for the siding, and half a train of them for the other terminal, each of an order of its own.
            for (int i = 0; i < 3 * pace; i++) Wait(Siding, true, StockClass.Bulk, coal);
            for (int i = 0; i < half * pace; i++) Wait(Pad, true, StockClass.Bulk, coal);
            WagonloadVisit v = WagonloadVisits.Call(m_Book, m_Trains, null, Through, 0, End, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, Metres, pace, pace);
            Assert.That(m_Book.AboardKg(Through, 0), Is.EqualTo((3L + half) * pace * coal));
            WagonloadVisits.Call(m_Book, m_Trains, null, Through, 0, Yard, 1_000, v.Train, v.Stock, Metres, v.RealTrains, pace);
            Assert.That(m_Book.Sorting.Sorted(Yard), Is.EqualTo(3L * pace), "the few are sorted, the half train is not");
        }

        [Test]
        public void AnOrderOfManyLorryLoadsIsOneCut([Values(1, 24, 168, 720)] int pace, [Values] bool one)
        {
            m_Book.Terms.Pace = () => pace;
            // Half a wagon a lorry, half a real train together.
            long coal = m_Trains.WagonKg(StockClass.Bulk), box = m_Trains.WagonKg(StockClass.Box);
            int half = (int)Math.Ceiling(m_Trains.UsualWagons(Metres) * (double)FreightTrackRules.Current.WagonloadDirectShare);
            Assert.That(half, Is.GreaterThan(3));
            for (int i = 0; i < 2 * half; i++) Wait(Pad, false, StockClass.Bulk, coal / 2, order: one ? 900 : 0);
            Wait(Pad, false, StockClass.Box, box);
            WagonloadVisit v = Call(Trip, m_Pad, Pad, 0, m_Trains.Usual(Metres), m_Trains.UsualStock, pace, pace);
            int loads = m_Book.WagonsAboard(Trip, 0, StockClass.Bulk, coal);
            Assert.That(loads, Is.GreaterThanOrEqualTo(half));
            Call(Trip, null, Yard, 1_000, v.Train, v.Stock, v.RealTrains, pace);
            // At pace 1 they fill half of the only train whoever sent them, and the box is for the same end.
            Assert.That(m_Book.Sorting.Sorted(Yard), Is.EqualTo(pace == 1 ? 0 : one ? 1 : loads + 1));
        }

        // ---- a day of trains ------------------------------------------------------------------

        sealed class Shuttle
        {
            public int Line, Run;
            public TerminalModel Work;
            public long Near, Far;
            public bool AtFar, Standing;
            public ulong Next;
            public TransitVehicleType Train;
            public StockClass Stock;
            public int Real = 1;
        }

        List<Shuttle> Shuttles() => new List<Shuttle>
        {
            new Shuttle { Line = Trip, Work = m_Pad, Near = Pad, Far = Yard, Next = 0, Train = m_Trains.Usual(Metres), Stock = m_Trains.UsualStock },
            new Shuttle { Line = SidingTrip, Work = m_Siding, Near = Siding, Far = Yard, Next = 50, Train = m_Trains.Usual(Metres), Stock = m_Trains.UsualStock },
            new Shuttle { Line = Through, Near = Yard, Far = End, Next = 100, Train = m_Trains.Usual(Metres), Stock = m_Trains.UsualStock },
            new Shuttle { Line = Through, Run = 1, Near = Yard, Far = End, AtFar = true, Next = 150, Train = m_Trains.Usual(Metres), Stock = m_Trains.UsualStock },
        };

        void RunTrains(List<Shuttle> shuttles, ulong until, int pace)
        {
            while (true)
            {
                Shuttle s = shuttles.OrderBy(x => x.Next).ThenBy(x => x.Line).ThenBy(x => x.Run).First();
                if (s.Next > until) return;
                long here = s.AtFar ? s.Far : s.Near;
                if (!s.Standing)
                {
                    WagonloadVisit v = WagonloadVisits.Call(m_Book, m_Trains, s.AtFar ? null : s.Work, s.Line, s.Run, here, s.Next, s.Train, s.Stock, Metres, s.Real, pace);
                    (s.Train, s.Stock, s.Real, s.Standing) = (v.Train, v.Stock, v.RealTrains, true);
                    Assert.That(s.Train.LengthMetres, Is.LessThanOrEqualTo(Metres));
                    Assert.That(v.Calls.Length, Is.EqualTo(s.Train.WagonGroups?.Length ?? 1));
                    s.Next += (ulong)Math.Max(v.Seconds, 60) * SimConstants.TicksPerSecond;
                    continue;
                }

                WagonloadVisits.LoadLate(m_Book, m_Trains, s.Line, s.Run, here, s.Next, s.Train, s.Stock, s.Real);
                (s.Standing, s.AtFar) = (false, !s.AtFar);
                s.Next += 600 * (ulong)SimConstants.TicksPerSecond;
            }
        }

        [Test]
        public void EverythingHandedInComesOutAtItsEnd([Values(1, 30)] int pace)
        {
            m_Book.Terms.Pace = () => pace;
            Assert.That(m_Book.TryYard(Yard, out SortingYard yard), Is.True);
            List<Shuttle> shuttles = Shuttles();
            var random = new Random(1364);
            StockClass[] classes = { StockClass.Box, StockClass.General, StockClass.Bulk, StockClass.Oil };
            var sent = new long[3];
            var came = new long[3];
            void Count()
            {
                var off = new List<FreightUnloaded>();
                m_Book.TakeUnloaded(off, null);
                foreach (FreightUnloaded u in off)
                {
                    Assert.That((u.Released, u.Goods.ByYard), Is.EqualTo((false, false)));
                    came[!u.Goods.IsImport ? 0 : u.Goods.Line == SidingTrip ? 2 : 1] += u.Goods.MassKg;
                }
            }

            const ulong hour = 3_600 * (ulong)SimConstants.TicksPerSecond;
            for (int h = 0; h < 48; h++)
            {
                for (int i = 0; h < 24 && i < 2; i++)
                {
                    int what = random.Next(3);
                    long kg = random.Next(5_000, 90_000);
                    Wait(what == 0 ? random.Next(2) == 0 ? Pad : Siding : what == 1 ? Pad : Siding, what > 0, classes[random.Next(classes.Length)], kg, (ulong)h * hour);
                    sent[what] += kg;
                }

                RunTrains(shuttles, ((ulong)h + 1) * hour, pace);
                Count();
                long under = m_Book.Waiting.Sum(c => c.MassKg) + shuttles.Sum(s => m_Book.AboardKg(s.Line, s.Run));
                Assert.That(came.Sum() + under, Is.EqualTo(sent.Sum()), $"nothing lost in hour {h}");

                // The yard's room as the book has kept count of it, and as one that counts afresh finds it.
                using var saved = new MemoryStream();
                m_Book.Write(new BinaryWriter(saved), RailFreightBook.BookLayout);
                saved.Position = 0;
                var fresh = new RailFreightBook { Terms = m_Book.Terms };
                fresh.SetYards(new[] { yard });
                fresh.SetRoutes(m_Book.Routes);
                fresh.Read(new BinaryReader(saved), RailFreightBook.BookLayout);
                ulong now = ((ulong)h + 1) * hour;
                Assert.That(m_Book.YardRoomKg(Yard, StockClass.Bulk, now), Is.EqualTo(fresh.YardRoomKg(Yard, StockClass.Bulk, now)), $"hour {h}");
            }

            Assert.That(came, Is.EqualTo(sent), "all there after the second day");
            Assert.That(m_Book.Stats.KgCarried, Is.EqualTo(sent.Sum()), "each once, though it took two trains");
            Assert.That(m_Book.Sorting.Sorted(Yard), Is.GreaterThan(48));
        }

        [Test]
        public void ThePlantsWholeTrainsDoNotWaitForTheSingleWagons([Values(1, 24, 168, 720)] int pace)
        {
            // Its only train runs to the yard, which is busy with the wagons of a week of the trains' clock. The order is of one
            // real train, however fast the calendar runs.
            m_Book.Terms.Pace = () => pace;
            m_Book.Sorting.Sort(Yard, 3_500 * pace, 500 * pace, 0);
            long train = m_Trains.UsualWagons(Metres) * m_Trains.WagonKg(StockClass.Bulk);
            Wait(Siding, true, StockClass.Bulk, train);
            RunTrains(Shuttles(), 12 * 3_600 * (ulong)SimConstants.TicksPerSecond, pace);
            var off = new List<FreightUnloaded>();
            m_Book.TakeUnloaded(off, null);
            Assert.That(off.Sum(u => u.Goods.MassKg), Is.GreaterThan(train * 9 / 10), "there the same day");
        }
    }
}
