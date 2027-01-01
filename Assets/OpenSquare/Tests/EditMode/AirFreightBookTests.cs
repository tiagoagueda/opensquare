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
    /// <summary>The shares goods fly in and the book of air cargo (issue #1421; docs/ECONOMY.md "Air cargo"). Plain C#.</summary>
    public class AirFreightBookTests
    {
        [SetUp, TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        const long Day = 800;

        /// <summary>A finished airport with a shed, a bonded zone and other rooms of 400 m², side by side, and its book on <see cref="Day"/>.</summary>
        internal static AirportBook City(out Airport airport, params AirportPartKind[] rooms)
        {
            airport = AirportCargoTests.Finished(out AirportPart shed);
            float across = -35f;
            foreach (AirportPartKind room in rooms) AirportCargoTests.Room(airport, shed, room, 400, across += 11f);
            var book = new AirportBook();
            book.Add(airport);
            book.Advance(Day);
            Assert.IsTrue(airport.Plan.Cargo.ShedOpened);
            return book;
        }

        static readonly AirportPartKind[] Every =
        {
            AirportPartKind.BondedZone, AirportPartKind.ColdRoom, AirportPartKind.DangerousGoodsRoom, AirportPartKind.AnimalCentre, AirportPartKind.Vault,
        };

        static GoodDef Good(string id) => FreightFixtures.Good(id);

        static string Slices(string id) =>
            string.Join(" ", AirFreightShares.Of(Good(id)).Select(s => $"{s.Treatment}:{s.Bp}{(s.Rest ? "+" : "")}{(s.FreighterOnly ? "F" : "")}"));

        static Shipment Import(long id, long kg, AirCargoLoad by, int airport = 1) => new Shipment
        {
            Id = id, FromFirm = -1, ToFirm = 4, LinkId = 9, MassKg = kg, To = new MapPoint(900, 900), Mode = TransportMode.Air, Terminal = airport, ByAir = by,
        };

        static Shipment Export(long id, long kg, AirCargoLoad by) => new Shipment
        {
            Id = id, FromFirm = 4, ToFirm = -1, LinkId = 9, MassKg = kg, From = new MapPoint(900, 900), Mode = TransportMode.Air, Terminal = 1, ByAir = by,
        };

        static AirCargoLoad Load(params (AirTreatment t, long kg)[] parts)
        {
            var load = new AirCargoLoad();
            foreach ((AirTreatment t, long kg) in parts) load[t] = kg;
            return load;
        }

        static AirFlight Flight(long plane, long kg, bool freighter = false, int airport = 1) => new AirFlight { PlaneId = plane, Airport = airport, HoldKg = kg, StandsFor = 1, Freighter = freighter };

        static AirFreightBook Copy(AirFreightBook book)
        {
            var ms = new MemoryStream();
            book.Write(new BinaryWriter(ms));
            byte[] bytes = ms.ToArray();
            var back = new AirFreightBook { Clock = book.Clock };
            ms.Position = 0;
            back.Read(new BinaryReader(ms));
            Assert.AreEqual(ms.Length, ms.Position, "all of it read");
            var again = new MemoryStream();
            back.Write(new BinaryWriter(again));
            CollectionAssert.AreEqual(bytes, again.ToArray(), "the same bytes again");
            return back;
        }

        // ---------------------------------------------------------------- shares

        [TestCase("electronics", "Express:2000 Valuables:200 General:7800+")]
        [TestCase("chemicals", "Dangerous:200F")]
        [TestCase("machinery", "Outsize:1000F")]
        [TestCase("fish", "Perishables:1000")]
        [TestCase("livestock", "LiveAnimals:100")]
        [TestCase("textiles", "Express:1000")]
        [TestCase("paper", "Mail:500")]
        [TestCase("medicines", "Express:2000 Valuables:200 Pharma:7800+")]
        [TestCase("grain", "")]
        [TestCase("fuel", "")]
        public void AGoodFliesInItsListedSharesOrWhole(string id, string expected) => Assert.AreEqual(expected, Slices(id));

        [Test]
        public void EveryGoodsSlicesAreAtMostTheWholeAndAllOfItWhenItFliesWhole()
        {
            foreach (GoodDef g in FreightFixtures.Goods.Goods)
            {
                List<AirSlice> slices = AirFreightShares.Of(g);
                int sum = slices.Sum(s => s.Bp);
                if (g.IsService || g.Cargo == CargoClass.None) Assert.AreEqual(0, slices.Count, g.Id);
                else if (AirFreightShares.FliesWhole(g)) Assert.AreEqual(10_000, sum, g.Id);
                else Assert.LessOrEqual(sum, 10_000, g.Id);
                if (g.IsDangerous) Assert.IsTrue(slices.All(s => s.Whole == AirTreatment.Dangerous), g.Id);
            }
        }

        // ---------------------------------------------------------------- what the sheds take

        [Test]
        public void EachTreatmentNeedsItsRoomAndTradeAbroadTheBondedZone()
        {
            var book = new AirFreightBook();
            AirportBook bare = City(out _);
            book.Refresh(bare, null, Day);
            Assert.IsTrue(book.Carries(1, Good("electronics"), true), "no bonded zone: the country's own share flies");
            Assert.AreEqual(245, book.RoomKg(1, Good("electronics"), true, false, 1_000, false), "a quarter, all but its valuables");
            Assert.AreEqual(245, book.RoomKg(1, Good("electronics"), true, true, 1_000, false), "and as much in");
            var strict = new AerodromeRules();
            strict.Cargo.DomesticShare = 0;
            AerodromeRules.Set(strict, null);
            Assert.IsFalse(book.Carries(1, Good("electronics"), true), "a country without air trade of its own");
            Assert.AreEqual(0, book.RoomKg(1, Good("electronics"), true, false, 1_000, false));
            AerodromeRules.Set(null, null);
            Assert.IsTrue(book.Carries(1, Good("electronics"), false), "not over a border");
            Assert.IsFalse(book.Carries(1, Good("fish"), false));
            Assert.IsFalse(book.Carries(2, Good("electronics"), false), "no such airport");
            Assert.AreEqual(980, book.RoomKg(1, Good("electronics"), false, false, 1_000, false), "all but the valuables, which need a vault");
            var rules = new AerodromeRules();
            rules.Cargo.NeedsBonded = false;
            AerodromeRules.Set(rules, null);
            Assert.IsTrue(book.Carries(1, Good("electronics"), true), "as the rules say");
            AerodromeRules.Set(null, null);

            AirportBook whole = City(out _, Every);
            var full = new AirFreightBook();
            full.Refresh(whole, null, Day);
            foreach (string id in new[] { "electronics", "medicines", "fish", "livestock", "chemicals", "machinery", "textiles", "paper" }) Assert.IsTrue(full.Carries(1, Good(id), true), id);
            foreach (string id in new[] { "grain", "fuel" }) Assert.IsFalse(full.Carries(1, Good(id), true), id);
            Assert.AreEqual(1_000, full.RoomKg(1, Good("medicines"), true, false, 1_000, false));
            Assert.AreEqual(220, full.RoomKg(1, Good("medicines"), true, false, 1_000, true), "only the listed shares");
            Assert.AreEqual(1_000, full.RoomKg(1, Good("fish"), true, false, 10_000, false));
            Assert.AreEqual(0, full.RoomKg(1, Good("fish"), true, false, 100, false), "10 kg are not worth a lorry");
        }

        [Test]
        public void OutsizeAndCargoAircraftOnlyGoodsNeedAFreighter()
        {
            AirportBook airports = City(out Airport a, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            Assert.IsTrue(book.Carries(1, Good("machinery"), true));
            foreach (AirportPart s in a.Plan.Stands().ToList()) a.Plan.Remove(s.Id);
            airports.Touch(a);
            Assert.IsTrue(a.Plan.Cargo.FreighterStandOpened);
            book.Refresh(airports, null, Day);
            Assert.AreEqual(0, AirFreightBook.FreighterRoomOf(a), "its freighter stand is gone, and they use no other (T13)");
            Assert.IsFalse(book.Carries(1, Good("machinery"), true));
            Assert.IsFalse(book.Carries(1, Good("chemicals"), true));
        }

        [Test]
        public void BookingsFillTheFloorsAndNeverMoreThanADayOfThem()
        {
            AirportBook airports = City(out Airport a, Every);
            AirCargoCapacity c = AirportCargo.CapacityOf(a);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            GoodDef fish = Good("fish");
            long booked = 0;
            for (int i = 0; i < 100; i++)
            {
                long room = book.RoomKg(1, fish, true, false, 50_000, false);
                if (room == 0) break;
                AirCargoLoad load = book.Book(1, fish, true, false, room, 50_000, false);
                Assert.AreEqual(room, load[AirTreatment.Perishables]);
                Assert.AreEqual(room, load.TotalKg);
                booked += room;
            }

            Assert.That(booked, Is.InRange(c.PoolKg(AirCargoPool.ColdRoom) - AirFreightBook.LeastShareKg, c.PoolKg(AirCargoPool.ColdRoom)), "the cold room's day");
            Assert.IsTrue(book.RoomKg(1, Good("electronics"), true, false, 1_000, false) > 0, "the general floor is free");
            long all = book.RoomKg(1, Good("electronics"), true, false, 10_000_000, false);
            Assert.LessOrEqual(all + booked, c.KgPerDay);
            AirFreightBook back = Copy(book);
            back.Refresh(airports, null, Day);
            Assert.AreEqual(all, back.RoomKg(1, Good("electronics"), true, false, 10_000_000, false), "a loaded game has as much left today");
            book.Refresh(airports, null, Day + 1);
            Assert.Greater(book.RoomKg(1, fish, true, false, 50_000, false), 0, "a new day");
        }

        [Test]
        public void ABookingForLessKeepsEveryKilogram()
        {
            AirportBook airports = City(out _, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            foreach (long kg in new long[] { 1, 7, 333, 999, 1_000 })
            {
                AirCargoLoad load = book.Book(1, Good("medicines"), true, false, kg, 1_000, false);
                Assert.AreEqual(kg, load.TotalKg);
            }
        }

        // ---------------------------------------------------------------- goods on planes

        sealed class Tally
        {
            public readonly SortedDictionary<long, int> Parts = new SortedDictionary<long, int>();
            public long OffKg;
            public int Released;

            public void Take(AirFreightBook book)
            {
                var off = new List<AirGoodsOff>();
                var splits = new List<long>();
                book.TakeOff(off, splits);
                foreach (long id in splits) Parts[id]++;
                foreach (AirGoodsOff o in off)
                {
                    Parts[o.Goods.Shipment]--;
                    OffKg += o.Goods.MassKg;
                    if (o.Released) Released++;
                }
            }
        }

        [Test]
        public void EveryKilogramArrivesOnceThroughFullPlanesLostPlanesAndASaveAtEachStep()
        {
            AirportBook airports = City(out _, Every);
            ulong tick = 10;
            var book = new AirFreightBook { Clock = () => tick };
            book.Refresh(airports, null, Day);
            var tally = new Tally();
            GoodDef medicines = Good("medicines");
            tally.Parts[1] = book.ConsignImport(Import(1, 9_000, Load((AirTreatment.Pharma, 7_000), (AirTreatment.Express, 2_000))), medicines);
            Assert.AreEqual(2, tally.Parts[1]);

            // An export: two lorries, one with goods of both treatments.
            Assert.IsTrue(book.TryExport(Export(2, 5_000, Load((AirTreatment.General, 4_000), (AirTreatment.Express, 1_000))), Good("electronics"), out Consignment lorry));
            tally.Parts[2] = 2;
            Assert.IsTrue(AirFreightBook.IsAirLine(lorry.Line));
            Assert.AreEqual(24, book.Landside.LorryGatesAt(lorry.Yard));
            foreach ((int agent, long kg) in new[] { (5, 3_500L), (6, 1_500L) })
            {
                Consignment part = lorry;
                part.MassKg = kg;
                book.Landside.AddLorry(agent, part);
            }

            foreach (int agent in new[] { 5, 6 })
            {
                book = Copy(book);
                Assert.IsTrue(book.Landside.TakeLorry(agent, out Consignment there));
                there.ReadyTick = 20;
                book.HandIn(there);
            }

            book = Copy(book);
            Assert.AreEqual(0, book.Waiting(1, false, AirCargoOffer.Belly).TotalKg, "still on the docks");
            tick = 30;
            AirCargoLoad waits = book.Waiting(1, false, AirCargoOffer.Belly);
            Assert.AreEqual((4_000L, 1_000L), (waits[AirTreatment.General], waits[AirTreatment.Express]));
            Assert.AreEqual(5_000, book.UseOf(1).Waiting.TotalKg, "in the sheds");

            long Everywhere() => tally.OffKg + book.OffKg + book.AboardKg + book.WaitingGoods.Sum(g => g.MassKg);
            for (int plane = 1; Everywhere() == 14_000 && tally.OffKg < 14_000; plane++)
            {
                Assert.Less(plane, 40);
                AirCargoLoad on = book.Board(Flight(plane, 1_300), true);
                Assert.LessOrEqual(on.TotalKg, 1_300);
                book = Copy(book);
                if (plane % 4 == 0)
                {
                    book.Lost(plane);
                    continue;
                }

                book.Unload(Flight(plane, 1_300));
                Assert.LessOrEqual(book.Board(Flight(plane, 1_300), false).TotalKg, 1_300);
                Assert.AreEqual(0, book.Board(Flight(plane, 1_300), false).TotalKg, "full, or nothing left");
                book = Copy(book);
                if (plane % 5 == 0) book.KeepPlanes(_ => false);
                else book.Depart(Flight(plane, 1_300));
                tally.Take(book);
            }

            Assert.AreEqual(14_000, tally.OffKg);
            Assert.AreEqual(14_000, Everywhere());
            Assert.AreEqual(new[] { 0, 0 }, tally.Parts.Values.ToArray(), "as many parts arrived as were told");
            Assert.AreEqual(0, tally.Released);
            Assert.AreEqual(14_000, book.Stats.KgFlown);
        }

        [Test]
        public void ExpressGoesFirstAndBelliesLeaveWhatOnlyFreightersTake()
        {
            AirportBook airports = City(out _, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            book.ConsignImport(Import(1, 1_000, Load((AirTreatment.General, 1_000))), Good("electronics"));
            book.ConsignImport(Import(2, 1_000, Load((AirTreatment.Outsize, 1_000))), Good("machinery"));
            book.ConsignImport(Import(3, 500, Load((AirTreatment.Dangerous, 500))), Good("chemicals"));
            book.ConsignImport(Import(4, 400, Load((AirTreatment.Express, 400))), Good("textiles"));
            Assert.AreEqual(1_500, book.Waiting(1, true, AirCargoOffer.FreighterOnly).TotalKg);
            Assert.AreEqual(1_400, book.Waiting(1, true, AirCargoOffer.Belly).TotalKg);
            Assert.AreEqual(2_900, book.Waiting(1, true, AirCargoOffer.Freighter).TotalKg);
            AirCargoLoad belly = book.Board(Flight(1, 600), true);
            Assert.AreEqual((400L, 200L), (belly[AirTreatment.Express], belly[AirTreatment.General]));
            Assert.AreEqual(800, book.Board(Flight(2, 9_000), true).TotalKg);
            AirCargoLoad freighter = book.Board(Flight(3, 9_000, true), true);
            Assert.AreEqual((1_000L, 500L), (freighter[AirTreatment.Outsize], freighter[AirTreatment.Dangerous]));
        }

        [Test]
        public void ADivertedPlaneUnloadsWhereItIsAndAnAirportThatWentHandsItsGoodsOn()
        {
            AirportBook airports = City(out Airport first, Every);
            City(out Airport second, Every);
            second.Number = 0;
            airports.Add(second);
            airports.Advance(Day + 1);
            var budget = new MunicipalBudget(new FixedFiscalRules(), 0);
            var book = new AirFreightBook();
            book.Refresh(airports, budget, Day + 1);
            Assert.IsTrue(book.HasDesk(second.Number));
            book.ConsignImport(Import(1, 1_000, Load((AirTreatment.Express, 1_000))), Good("textiles"));
            book.Board(Flight(1, 5_000), true);
            book.Unload(Flight(1, 5_000, airport: second.Number));
            var tally = new Tally { Parts = { [1] = 1 } };
            tally.Take(book);
            Assert.AreEqual((1_000L, 0), (tally.OffKg, tally.Released));

            // Waiting, aboard and on a lorry when the airport goes: all handed on.
            book.ConsignImport(Import(2, 1_000, Load((AirTreatment.Express, 1_000))), Good("textiles"));
            book.ConsignImport(Import(3, 600, Load((AirTreatment.General, 600))), Good("electronics"));
            Assert.IsTrue(book.TryExport(Export(4, 700, Load((AirTreatment.General, 700))), Good("electronics"), out Consignment lorry));
            book.Landside.AddLorry(8, lorry);
            book.Board(Flight(2, 1_000), true);
            airports.Remove(first.Number);
            book.Refresh(airports, budget, Day + 1);
            Assert.IsFalse(book.HasDesk(1));
            book.Lost(2);
            Assert.IsTrue(book.Landside.TakeLorry(8, out Consignment late));
            book.HandIn(late);
            book.Refresh(airports, budget, Day + 1);
            tally.Parts[2] = tally.Parts[3] = tally.Parts[4] = 1;
            tally.Take(book);
            Assert.AreEqual((3_300L, 3), (tally.OffKg, tally.Released));
            Assert.IsTrue(tally.Parts.Values.All(n => n == 0));
            Assert.AreEqual(0, book.WaitingGoods.Count);
            Assert.IsFalse(book.TryExport(Export(5, 700, null), Good("electronics"), out _));
        }

        [Test]
        public void GoodsNoPlaneTakesGoByRoadAfterThreeDays()
        {
            AirportBook airports = City(out _, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            book.ConsignImport(Import(1, 1_000, Load((AirTreatment.Outsize, 1_000))), Good("machinery"));
            var tally = new Tally { Parts = { [1] = 1 } };
            book.Refresh(airports, null, Day + AirFreightBook.RoadFeederDays);
            tally.Take(book);
            Assert.AreEqual(0, tally.OffKg);
            book = Copy(book);
            book.Refresh(airports, null, Day + AirFreightBook.RoadFeederDays + 1);
            tally.Take(book);
            Assert.AreEqual((1_000L, 0, 0), (tally.OffKg, tally.Released, tally.Parts[1]));
            Assert.AreEqual(1_000, book.Stats.KgByRoad);
            book.Refresh(airports, null, Day + AirFreightBook.RoadFeederDays + 2);
            AirCargoUse use = Copy(book).UseOf(1);
            Assert.AreEqual((1_000L, 1_000L, 0L), (use.In.TotalKg, use.ByRoadKg, use.FlownKgPerDay), "the airport handled them, but no plane was heard");
        }

        [Test]
        public void GoodsInARoomThatIsRemovedStillFlyAndNoMoreCome()
        {
            AirportBook airports = City(out Airport a, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            book.ConsignImport(Import(1, 1_000, Load((AirTreatment.Perishables, 1_000))), Good("fish"));
            foreach (AirportPart p in a.Plan.Parts.Where(p => p.Kind == AirportPartKind.ColdRoom).ToList()) a.Plan.Remove(p.Id);
            airports.Touch(a);
            book.Refresh(airports, null, Day);
            Assert.IsFalse(book.Carries(1, Good("fish"), true));
            Assert.AreEqual(1_000, book.Board(Flight(1, 5_000), true).TotalKg);
        }

        // ---------------------------------------------------------------- money

        static long Income(MunicipalBudget budget, string line) => budget.Current.Income.TryGetValue(line, out long cents) ? cents : 0;

        [Test]
        public void TheCityEarnsTheFeeOnceAndAYearsRentToTheCentAndOfAConcessionItsFeeOnly()
        {
            foreach (bool concession in new[] { false, true })
            {
                AirportBook airports = City(out Airport a, Every);
                a.Plan.Ownership = concession ? AirportOwnership.Concession : AirportOwnership.City;
                var budget = new MunicipalBudget(new FixedFiscalRules(), 0);
                var book = new AirFreightBook();
                string line = concession ? AirportCharges.ConcessionLine : AirCargoCharges.CargoLine;
                long Of(long cents) => concession ? cents / 4 : cents;
                book.Refresh(airports, budget, Day);
                Assert.AreEqual(0, budget.Current.TotalIncome, "no rent before the first whole day");
                book.ConsignImport(Import(1, 40_000, Load((AirTreatment.General, 40_000))), Good("electronics"));
                book.Board(Flight(1, 40_000), true);
                book.Unload(Flight(1, 40_000));
                book.Unload(Flight(1, 40_000));
                book = Copy(book);
                book.Refresh(airports, budget, Day);
                book.Refresh(airports, budget, Day);
                Assert.AreEqual(Of(40 * 25_00), Income(budget, line), "25 euros a tonne, once");
                Assert.AreEqual(budget.Current.TotalIncome, Income(budget, line), "and on no other line");

                long fee = Income(budget, line);
                for (int d = 1; d <= 365; d++)
                {
                    book.Refresh(airports, budget, Day + d);
                    if (d % 100 == 0) book = Copy(book);
                }

                long rent = AirCargoCharges.RentCentsPerYear(a);
                Assert.AreEqual(3_240 * 60_00, rent);
                Assert.That(Income(budget, line) - fee, concession ? Is.InRange(rent / 4 - 365, rent / 4) : Is.EqualTo(rent));
            }
        }

        [Test]
        public void GoodsThatLeaveByRoadPayNoHandlingFeeAndThoseThatFlyDo()
        {
            foreach (bool concession in new[] { false, true })
            foreach (bool save in new[] { false, true })
            {
                AirportBook airports = City(out Airport a, Every);
                a.Plan.Ownership = concession ? AirportOwnership.Concession : AirportOwnership.City;
                var budget = new MunicipalBudget(new FixedFiscalRules(), 0);
                string line = concession ? AirportCharges.ConcessionLine : AirCargoCharges.CargoLine;
                var book = new AirFreightBook();
                void Hour(long day)
                {
                    if (save) book = Copy(book);
                    book.Refresh(airports, budget, day);
                    if (save) book = Copy(book);
                }

                // 40 t in and 40 t out that nobody takes, and 10 t of the same day that fly.
                Hour(Day);
                book.ConsignImport(Import(1, 10_000, Load((AirTreatment.Express, 10_000))), Good("textiles"));
                book.ConsignImport(Import(2, 40_000, Load((AirTreatment.General, 40_000))), Good("electronics"));
                Assert.IsTrue(book.TryExport(Export(3, 40_000, Load((AirTreatment.General, 40_000))), Good("electronics"), out Consignment lorry));
                book.HandIn(lorry);
                Assert.AreEqual(10_000, book.Board(Flight(1, 10_000), true).TotalKg);
                book.Unload(Flight(1, 10_000));
                const long After = Day + AirFreightBook.RoadFeederDays + 1;
                for (long d = Day; d <= After + 2; d++)
                {
                    Hour(d);
                    Hour(d);
                    if (d != After + 1) continue;
                    AirCargoUse use = book.UseOf(1);
                    Assert.AreEqual((80_000L, 80_000L, 0L), (use.KgPerDay, use.ByRoadKg, use.FlownKgPerDay), "what the sheds handled still fills them");
                }

                Assert.AreEqual((10_000L, 80_000L), (book.Stats.KgFlown, book.Stats.KgByRoad));
                Assert.AreEqual(0, book.WaitingGoods.Count);

                // The rent alone, by a book without goods.
                var empty = new MunicipalBudget(new FixedFiscalRules(), 0);
                var bare = new AirFreightBook();
                for (long d = Day; d <= After + 2; d++) bare.Refresh(airports, empty, d);
                Assert.AreEqual((concession ? 1 : 4) * 10 * 25_00 / 4, Income(budget, line) - Income(empty, line), "25 euros a tonne of the 10 t that flew");
            }
        }

        [Test]
        public void TheLastDaysFiguresAreTheYesterdaysOfTheCalendar()
        {
            AirportBook airports = City(out _, Every);
            var book = new AirFreightBook();
            book.Refresh(airports, null, Day);
            book.ConsignImport(Import(1, 1_000, Load((AirTreatment.Express, 1_000))), Good("textiles"));
            book.Board(Flight(1, 5_000), true);
            book.Unload(Flight(1, 5_000));
            Assert.AreEqual(0, book.UseOf(1).KgPerDay, "today is not over");
            book.Refresh(airports, null, Day + 1);
            Assert.AreEqual((1_000L, 0L), (Copy(book).UseOf(1).In[AirTreatment.Express], book.UseOf(1).Out.TotalKg));
            book.Refresh(airports, null, Day + 2);
            Assert.AreEqual(0, book.UseOf(1).KgPerDay);
            Assert.AreEqual(0, book.UseOf(77).KgPerDay, "an airport nobody knows");
        }
    }
}
