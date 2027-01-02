using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The flights and the air trade together (issue #1421): the goods of the
    /// airport's own sheds on the planes that really come, at every pace of the
    /// calendar, through a save, a diversion and an airport that goes; and the
    /// planes of an airport without cargo parts, which are what they always were
    /// (docs/AVIATION.md "Air cargo"). Plain C#.
    /// </summary>
    public class AirCargoFlightsTests
    {
        const long FirstDay = 800;

        static readonly FlightBounds Bounds = new FlightBounds(-6000, -6000, 6000, 6000);

        static readonly AirportPartKind[] Rooms = { AirportPartKind.BondedZone, AirportPartKind.DangerousGoodsRoom };

        static AircraftType Jet() => new AircraftType { Key = 1, FullId = "test/jet", Seats = 180, Wingspan = 35.8, Length = 37.6 };

        static AircraftType Wide() => new AircraftType { Key = 3, FullId = "test/freighter", CargoTonnes = 100, Wingspan = 60.3, Length = 63.8 };

        static AircraftType Narrow() => new AircraftType { Key = 4, FullId = "test/narrow", CargoTonnes = 22, Wingspan = 35.8, Length = 44.5 };

        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        /// <summary>An airport, its flights and its trade on one clock: the planes keep the movement clock, the calendar runs <see cref="Pace"/> times as fast.</summary>
        sealed class City
        {
            static readonly double[] s_Profile = DailyTraffic.Profile();

            public readonly AirportBook Airports;
            public readonly Airport First;
            public readonly int Pace;
            public AirFreightBook Book;
            public AirTraffic Traffic;
            public List<AircraftType> Types = new List<AircraftType> { Wide() };
            public long Seconds;

            /// <summary>Goods given to the book, and what came off it.</summary>
            public long GivenKg, OffKg, ReleasedKg;

            /// <summary>The parts of each shipment still to arrive.</summary>
            public readonly SortedDictionary<long, int> Parts = new SortedDictionary<long, int>();
            long m_Next = 1;

            public City(int pace)
            {
                Pace = pace;
                Airports = AirFreightBookTests.City(out First, Rooms);
                First.Plan.Add(new AirportPart { Kind = AirportPartKind.FireStation, Value = 10, Points = { (450f, 150f) } });
                Airports.Touch(First);
                Use(new AirFreightBook(), new AirTraffic { Seed = 5 });
            }

            City(City other, AirFreightBook book, AirTraffic traffic)
            {
                Pace = other.Pace;
                Airports = other.Airports;
                First = other.First;
                Types = other.Types;
                Seconds = other.Seconds;
                GivenKg = other.GivenKg;
                OffKg = other.OffKg;
                ReleasedKg = other.ReleasedKg;
                m_Next = other.m_Next;
                foreach (KeyValuePair<long, int> kv in other.Parts) Parts[kv.Key] = kv.Value;
                Use(book, traffic);
            }

            void Use(AirFreightBook book, AirTraffic traffic)
            {
                Book = book;
                Traffic = traffic;
                Book.Clock = () => (ulong)Seconds * 30;
                Book.StandsFor = Traffic.StandsFor = Pace;
                Traffic.ArrivalShare = id => s_Profile[Hour];
            }

            /// <summary>The same city saved and loaded.</summary>
            public City Loaded()
            {
                var book = new AirFreightBook();
                var traffic = new AirTraffic();
                byte[] saved = Bytes();
                using (var r = new BinaryReader(new MemoryStream(saved)))
                {
                    book.Read(r);
                    traffic.Read(r, AirTraffic.FormatVersion);
                    Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length));
                }

                book.KeepPlanes(plane => traffic.Aircraft.Any(a => a.Id == plane));
                var c = new City(this, book, traffic);
                Assert.That(c.Bytes(), Is.EqualTo(saved), "written again it is the same");
                return c;
            }

            public byte[] Bytes()
            {
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream))
                {
                    Book.Write(w);
                    Traffic.Write(w);
                }

                return stream.ToArray();
            }

            public double Days => Seconds * (double)Pace / 86_400;

            int Hour => (int)(Seconds * Pace / 3_600 % 24);

            /// <summary>Everything the book was given is with it still or came off, and the planes have aboard what it says.</summary>
            public void Check()
            {
                Assert.That(OffKg + ReleasedKg + Book.OffKg + Book.AboardKg + Book.WaitingGoods.Sum(g => g.MassKg), Is.EqualTo(GivenKg), "nothing lost, nothing doubled");
                Assert.That(Traffic.Aircraft.Sum(a => a.Cargo.Load.TotalKg), Is.EqualTo(Book.AboardKg), "what the planes say is what the trade says");
            }

            void Trade(string id)
            {
                GoodDef good = FreightFixtures.Good(id);
                foreach (bool import in new[] { true, false })
                {
                    const long Wanted = 10_000_000;
                    long kg = Book.RoomKg(First.Number, good, true, import, Wanted, false);
                    if (kg <= 0) continue;
                    var s = new Shipment
                    {
                        Id = m_Next++, LinkId = 9, MassKg = kg, Mode = TransportMode.Air, Terminal = First.Number, ByAir = Book.Book(First.Number, good, true, import, kg, Wanted, false),
                        FromFirm = import ? -1 : 4, ToFirm = import ? 4 : -1,
                    };
                    GivenKg += kg;
                    if (import)
                    {
                        Parts[s.Id] = Book.ConsignImport(s, good);
                        continue;
                    }

                    Assert.That(Book.TryExport(s, good, out Consignment lorry), Is.True);
                    Parts[s.Id] = 1;
                    Book.HandIn(lorry);
                }
            }

            /// <summary>Runs some calendar days; every calendar hour the firms trade all that the sheds take, dangerous goods first.</summary>
            public void Run(double days, bool trades = true, IRunwayGate gate = null, Func<bool> until = null)
            {
                AirFreight.Current = Book;
                Traffic.RunwayGate = gate;
                var fields = new List<Airfield>();
                Airports.GetAirfields(fields);
                for (double end = Days + days; Days < end && !(until?.Invoke() ?? false); Seconds++)
                {
                    long hours = Seconds * Pace / 3_600;
                    if (Seconds == 0 || hours != (Seconds - 1) * Pace / 3_600)
                    {
                        Book.Refresh(Airports, null, FirstDay + hours / 24);
                        if (trades && Airports.Find(First.Number) != null)
                        {
                            Trade("chemicals");
                            Trade("electronics");
                        }

                        Take();
                        Check();
                    }

                    Traffic.HourOfDay = Hour;
                    Traffic.Step(1, fields, Types, Bounds);
                }
            }

            public void Take()
            {
                var off = new List<AirGoodsOff>();
                var splits = new List<long>();
                Book.TakeOff(off, splits);
                foreach (long id in splits) Parts[id]++;
                foreach (AirGoodsOff o in off)
                {
                    Parts[o.Goods.Shipment]--;
                    if (o.Released) ReleasedKg += o.Goods.MassKg;
                    else OffKg += o.Goods.MassKg;
                }
            }
        }

        // ---------------------------------------------------------------- the paces

        /// <summary>A day, a week and a month an hour: the drawn planes come further apart in calendar days, each with the goods of more flights.</summary>
        [TestCase(24, 60)]
        [TestCase(168, 420)]
        [TestCase(720, 1_800)]
        [Category(TestCategories.Slow)]
        public void TheGoodsFlyAndFillTheShedsAtEveryPace(int pace, int days)
        {
            var c = new City(pace);
            long capacity = AirportCargo.CapacityOf(c.First).KgPerDay;
            c.Run(days);
            AirFreightStats s = c.Book.Stats;
            Assert.That(c.Traffic.Landings, Is.GreaterThan(5));
            Assert.That(s.KgByRoad, Is.LessThan((s.KgFlown + s.KgByRoad) / 10), "goods wait for the planes that come, not for days on a calendar");
            Assert.That(s.KgFlown / (double)days, Is.InRange(0.7 * capacity, 1.05 * capacity), "with all the goods it can want, near what its card says");
            AirCargoUse use = c.Book.UseOf(c.First.Number);
            Assert.That(use.KgPerDay, Is.InRange(capacity / 4, capacity * 2), "the card's day is a day's part of the planes', not one plane's load");
        }

        // ---------------------------------------------------------------- a save, a diversion, an airport that goes

        sealed class Fog : IRunwayGate
        {
            public RunwayWeather Weather(long airfieldId, int runway, bool fromA) => RunwayWeather.BelowLanding;

            public double ArrivalGapS(long airfieldId, int runway, bool fromA) => FlightPlans.ArrivalSpacingS;
        }

        [Test]
        public void NothingIsLostOrDoubledThroughASaveADiversionAndAnAirportThatGoes()
        {
            var c = new City(24);
            bool BothWays() => c.Traffic.Aircraft.Any(a => a.Cargo.Stage == CargoStage.Outbound && !a.Cargo.Load.IsEmpty);
            bool Coming() => c.Traffic.Aircraft.Any(a => (a.Phase == FlightPhase.Stack || a.Phase == FlightPhase.Approach) && !a.Cargo.Load.IsEmpty);
            c.Run(3);
            c.Run(30, until: BothWays);
            Assert.That(BothWays(), Is.True, "goods out aboard");
            Assert.That(c.Book.Stats.KgFlown, Is.GreaterThan(0));

            // Half-way, with goods aboard: the loaded city goes on as the other does.
            City loaded = c.Loaded();
            c.Run(6);
            loaded.Run(6);
            Assert.That(loaded.Bytes(), Is.EqualTo(c.Bytes()));

            // Fog while a plane with goods is on its way in: it flies elsewhere, off the map, and its goods wait again.
            c = loaded;
            c.Run(30, until: Coming);
            Assert.That(Coming(), Is.True);
            c.Traffic.DivertAfterS = 60;
            long gone = c.Traffic.DivertedAway;
            c.Run(30, gate: new Fog(), until: () => c.Traffic.DivertedAway > gone);
            Assert.That(c.Traffic.DivertedAway, Is.GreaterThan(gone));
            c.Check();
            c = c.Loaded();
            long flown = c.Book.Stats.KgFlown;
            c.Run(10);
            Assert.That(c.Book.Stats.KgFlown, Is.GreaterThan(flown), "it flies again when the fog lifts");

            // The airport goes with goods waiting and aboard: all of them are handed on, once.
            c.Run(30, until: () => c.Book.AboardKg > 0);
            Assert.That(c.Book.AboardKg, Is.GreaterThan(0));
            c.Airports.Remove(c.First.Number);
            c.Run(1);
            c.Run(1);
            c.Take();
            Assert.That((c.Book.AboardKg, c.Book.OffKg, c.Book.WaitingGoods.Count), Is.EqualTo((0L, 0L, 0)));
            Assert.That(c.ReleasedKg, Is.GreaterThan(0));
            Assert.That(c.OffKg + c.ReleasedKg, Is.EqualTo(c.GivenKg));
            Assert.That(c.Parts.Values.All(n => n == 0), Is.True, "every shipment arrived in as many parts as were told");
        }

        // ---------------------------------------------------------------- an airport without cargo parts

        static Airport Passengers(params CodeLetter[] stands)
        {
            Airport a = AirportCargoTests.Field();
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.FireStation, Value = 10, Points = { (300f, 150f) } });
            for (int i = 0; i < stands.Length; i++)
            {
                a.Plan.Add(new AirportPart { Kind = AirportPartKind.Stand, Stand = StandKind.Remote, Letter = stands[i], HeadingDeg = 180f, Points = { (100f + 120f * i, -520f) } });
            }

            a.Today = 10;
            a.Invalidate();
            return a;
        }

        static byte[] Flown(Airfield f, params AircraftType[] types)
        {
            var t = new AirTraffic { Seed = 11 };
            var fields = new[] { f };
            for (int s = 0; s < 6 * 3600; s++) t.Step(1, fields, types, Bounds);
            Assert.That(t.Landings, Is.GreaterThan(3));
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void AnAirportWithoutCargoPartsFliesAsItDidBeforeTheNarrowFreighter()
        {
            Airport a = Passengers(CodeLetter.C, CodeLetter.E, CodeLetter.C);
            Airfield f = a.ToAirfield();
            Assert.That((f.Takes(Jet()), f.Takes(Wide()), f.Takes(Narrow())), Is.EqualTo((true, true, false)));
            Assert.That(Flown(f, Jet(), Wide(), Narrow()), Is.EqualTo(Flown(f, Jet(), Wide())), "the same planes, by the same draws");

            // Once it works cargo the narrow one comes too.
            a.Plan.Cargo.ShedOpened = true;
            a.Invalidate();
            Assert.That(a.ToAirfield().Takes(Narrow()), Is.True);
        }

        // ---------------------------------------------------------------- a freighter on its way when the stands change

        /// <summary>Two runways, and a wide freighter on its way in; then <paramref name="change"/>, and it must not circle for ever.</summary>
        static void ComesDown(Airport a, Action change)
        {
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f, Letter = CodeLetter.E, Points = { (-1500f, 1_200f), (1500f, 1_200f) } });
            a.Plan.First(AirportPartKind.FireStation).Set(AirportPart.LegacySize, true);   // it covers the far runway too
            a.Invalidate();
            AirportCargo.Step(a);
            Airfield f = a.ToAirfield();
            Assert.That(f.Runways.Count, Is.EqualTo(2));
            Assert.That(f.Takes(Wide()), Is.True);
            var t = new AirTraffic { Seed = 3 };
            AircraftType[] types = { Wide() };
            var fields = new[] { f };
            Aircraft Coming() => t.Aircraft.FirstOrDefault(p => p.Phase == FlightPhase.Stack || p.Phase == FlightPhase.Approach);
            for (int s = 0; s < 12 * 3600 && Coming() == null; s++) t.Step(1, fields, types, Bounds);
            Aircraft plane = Coming();
            Assert.That(plane, Is.Not.Null);
            change();
            a.Invalidate();
            AirportCargo.Step(a);
            fields[0] = a.ToAirfield();
            Assert.That(fields[0].Takes(Wide()), Is.False, "no more of them come");
            for (int s = 0; s < 6 * 3600; s++) t.Step(1, fields, types, Bounds);
            Assert.That(t.Aircraft.Any(p => p.Id == plane.Id && p.Airborne), Is.False, "it has landed, or gone");
            Assert.That(t.Landings + t.DivertedAway + t.Diversions, Is.GreaterThan(0));
        }

        [Test]
        public void AWideFreighterInTheStackLandsThoughASmallFreighterStandOpens()
        {
            Airport a = Passengers(CodeLetter.E, CodeLetter.E);
            ComesDown(a, () => AirportCargoTests.FreighterStand(a, 480f, letter: CodeLetter.C));
        }

        [Test]
        public void AFreighterInTheStackLandsThoughTheOnlyFreighterStandCloses()
        {
            Airport a = Passengers(CodeLetter.C);
            AirportPart own = AirportCargoTests.FreighterStand(a, 480f);
            AirFreight.Current = new Plenty();
            ComesDown(a, () => own.Letter = CodeLetter.C);
        }

        /// <summary>Goods for every freighter; none are ever boarded.</summary>
        sealed class Plenty : IAirFreight
        {
            public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer)
            {
                var load = new AirCargoLoad();
                load[AirTreatment.General] = 1_000_000_000;
                return load;
            }

            public AirCargoLoad Board(in AirFlight flight, bool inbound) => new AirCargoLoad();

            public void Unload(in AirFlight flight)
            {
            }

            public void Depart(in AirFlight flight)
            {
            }

            public void Lost(long planeId)
            {
            }

            /// <summary>The last day's goods, both ways, kilograms.</summary>
            public long DayKg;

            public AirCargoUse UseOf(int airport)
            {
                var use = new AirCargoUse();
                use.In[AirTreatment.General] = DayKg;
                return use;
            }
        }

        // ---------------------------------------------------------------- the runway, the contours

        [Test]
        public void ManyFreighterStandsFlyNoMoreThanTheRunwayTakes()
        {
            Airport a = Passengers();
            for (int i = 0; i < 40; i++) AirportCargoTests.FreighterStand(a, 10f * i, letter: CodeLetter.C);
            double perHour = a.Capacity.RunwayMovementsPerHour;
            Assert.That(perHour, Is.GreaterThan(0));
            AirLift lift = AirportCargo.LiftOf(a);
            Assert.That(lift.PassengerMovementsPerDay, Is.EqualTo(0));
            double day = perHour * AerodromeRules.Current.Cargo.AirsideHours;
            Assert.That(lift.FreighterMovementsPerDay, Is.InRange(day - 1, day), "the stands alone would turn many more");
        }

        [Test]
        public void TheContoursOfALoadedGameHearTheSameFreighters()
        {
            Airport a = Passengers(CodeLetter.C);
            AirportCargoTests.FreighterStand(a, 480f);
            AirportCargo.Step(a);
            Airfield f = a.ToAirfield();
            var goods = new Plenty { DayKg = f.FreighterKgPerDay / 2 };
            AirFreight.Current = goods;
            AircraftType[] types = { Jet(), Wide() };
            var t = new AirTraffic { Seed = 3, HourOfDay = 12 };
            var fields = new[] { f };
            for (int s = 0; s < 48 * 3600 && t.LogsPublished == 0; s++) t.Step(1, fields, types, Bounds);
            Assert.That(t.LogsPublished, Is.GreaterThan(0));
            double[] flat = DailyTraffic.Profile(0);
            string Heard(AirTraffic traffic) => string.Join(";", AirportMovements.Sources(f, types, null, flat, traffic.StateOf(f.Id))
                .SelectMany(s => s.Movements.Select(m => m.Type.Key + ":" + string.Join(",", m.TakeOffs.Concat(m.Landings).Select(n => n.ToString("R", System.Globalization.CultureInfo.InvariantCulture))))));
            string before = Heard(t);
            goods.DayKg = 0;   // another day's goods, or another player's machine
            Assert.That(Heard(t), Is.EqualTo(before));
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) t.Write(w);
            stream.Position = 0;
            var loaded = new AirTraffic();
            using (var r = new BinaryReader(stream)) loaded.Read(r, AirTraffic.FormatVersion);
            Assert.That(Heard(loaded), Is.EqualTo(before));
        }
    }
}
