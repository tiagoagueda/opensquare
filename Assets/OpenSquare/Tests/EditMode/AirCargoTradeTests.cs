using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The city's trade by airports with and without a cargo shed (issue #1421; docs/ECONOMY.md "Air cargo"), with the real economy and the real book. Plain C#.</summary>
    public class AirCargoTradeTests
    {
        [SetUp, TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        const int RoadId = 1, AirId = 3 << 20;
        const int Cloth = 0, Chips = 1, Acid = 2;

        static readonly AirportPartKind[] Every =
        {
            AirportPartKind.BondedZone, AirportPartKind.ColdRoom, AirportPartKind.DangerousGoodsRoom, AirportPartKind.AnimalCentre, AirportPartKind.Vault,
        };

        /// <summary>Goods by air go through the book, by lorry in no time; any other way they arrive with the next hour.</summary>
        sealed class AirCarrier : IFreightCarrier
        {
            public readonly AirFreightBook Book = new AirFreightBook();
            public readonly List<Shipment> Sent = new List<Shipment>();
            public AirportBook Airports;
            public EconomyWorld World;
            readonly SortedDictionary<long, int> m_Parts = new SortedDictionary<long, int>();
            readonly List<long> m_Arrivals = new List<long>();

            public void Dispatch(in Shipment s)
            {
                Sent.Add(s);
                if (s.ByAir == null) m_Arrivals.Add(s.Id);
                else if (s.FromFirm < 0) m_Parts[s.Id] = Book.ConsignImport(s, World.Catalog.Goods[s.Good]);
                else
                {
                    Assert.IsTrue(Book.TryExport(s, World.Catalog.Goods[s.Good], out Consignment lorry));
                    m_Parts[s.Id] = 1;
                    Book.HandIn(lorry);
                }
            }

            public void CollectDelivered(long calendarMs, List<long> deliveredIds)
            {
                if (Airports != null) Book.Refresh(Airports, World?.Budget, GameCalendar.DayNumber(calendarMs));
                var off = new List<AirGoodsOff>();
                var splits = new List<long>();
                Book.TakeOff(off, splits);
                foreach (long id in splits) m_Parts[id]++;
                foreach (AirGoodsOff o in off)
                {
                    if (--m_Parts[o.Goods.Shipment] > 0) continue;
                    m_Parts.Remove(o.Goods.Shipment);
                    deliveredIds.Add(o.Goods.Shipment);
                }

                deliveredIds.AddRange(m_Arrivals);
                m_Arrivals.Clear();
            }

            public void Write(BinaryWriter w)
            {
                Book.Write(w);
                w.Write(m_Parts.Count);
                foreach (KeyValuePair<long, int> kv in m_Parts)
                {
                    w.Write(kv.Key);
                    w.Write(kv.Value);
                }

                w.Write(m_Arrivals.Count);
                foreach (long id in m_Arrivals) w.Write(id);
            }

            public void Read(BinaryReader r)
            {
                Book.Read(r);
                for (int i = r.ReadInt32(); i > 0; i--)
                {
                    long id = r.ReadInt64();
                    m_Parts[id] = r.ReadInt32();
                }

                for (int i = r.ReadInt32(); i > 0; i--) m_Arrivals.Add(r.ReadInt64());
            }
        }

        static GoodsCatalog Goods()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "cloth", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 6_000_00, Air = new AirShares { ExpressBp = 1_000 } });
            c.Add(new GoodDef { Id = "chips", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 40_000_00, Air = new AirShares { ExpressBp = 2_000, ValuablesBp = 200 } });
            c.Add(new GoodDef { Id = "acid", Sector = GoodSector.Primary, Cargo = CargoClass.Liquid, WorldPriceCents = 1_500_00, UnClass = Core.Freight.UnClass.C3, CargoAircraftOnly = true, Air = new AirShares { DangerousBp = 1_000 } });
            for (int g = 0; g < 3; g++)
            {
                var maker = new IndustryDef { Id = "maker" + g, LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                maker.Outputs.Add(new GoodRate(g, 1_000));
                c.Add(maker);
                var user = new IndustryDef { Id = "user" + g, LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                user.Inputs.Add(new GoodRate(g, 1_000));
                user.Outputs.Add(new GoodRate((g + 1) % 3, 1));
                c.Add(user);
            }

            return c;
        }

        /// <summary>A town with one firm that sells (or buys) one good, a road out and an airport.</summary>
        sealed class Town
        {
            public readonly EconomyWorld World;
            public readonly AirCarrier Carrier = new AirCarrier();
            public readonly Firm Firm;
            readonly FixedConnections m_Links = new FixedConnections();

            public Town(int good, bool sells, AirportBook airports, bool road = true, BinaryReader saved = null, AirportSite? site = null)
            {
                GoodsCatalog c = Goods();
                Carrier.Airports = airports;
                Connect(road, site ?? airports.All[0].ToSite());
                var sites = new VirtualSites();
                World = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices
                {
                    Households = new SyntheticHouseholds(0, new MapPoint(0, 0), 1500, 3), Sites = sites, Connections = m_Links, Freight = Carrier, Air = Carrier.Book,
                }, 3, Start);
                Carrier.World = World;
                Assert.That(sites.TryFindSite("industrial", 0, 100, null, new MapPoint(100, 0), out FirmSite at), Is.True);
                if (saved != null)
                {
                    sites.Occupy(at.Id, 0);
                    World.Read(saved);
                    Connect(road, site ?? airports.All[0].ToSite()); // the game's links are read off the city again, not saved
                    Carrier.Read(saved);
                    Firm = World.Firms[0];
                    return;
                }

                Firm = World.Found(c.Industry((sells ? "maker" : "user") + good), at);
                for (int i = 0; i < 2; i++) Firm.Employees.Add(new Employee { PersonId = -10 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
                Firm.Cash = 1_000_000_000_00;
                if (sells) Firm.Stock[good] = 50_000;
            }

            public void Connect(bool road, AirportSite site)
            {
                var links = new List<ExternalLinkView>();
                if (road) links.Add(new ExternalLinkView { Id = RoadId, Mode = TransportMode.Road, Position = new MapPoint(-3_000, 0) });
                var air = new ExternalLinkView { Id = AirId, Mode = TransportMode.Air, Position = site.Position };
                AirLinkCapacity.Apply(ref air, site);
                links.Add(air);
                m_Links.Set(links);
            }

            public void Hours(int hours, Action<int> each = null)
            {
                for (int h = 0; h < hours; h++)
                {
                    each?.Invoke(h);
                    World.Step(World.NowMs + EconomyMath.MsPerHour);
                }
            }

            /// <summary>Until the firm trades for the first time, within a day.</summary>
            public void FirstTrade()
            {
                for (int h = 0; h < 24 && Carrier.Sent.Count == 0; h++) Hours(1);
            }

            /// <summary>A freighter in and out again that takes all there is.</summary>
            public void Fly(long plane)
            {
                var flight = new AirFlight { PlaneId = plane, Airport = 1, HoldKg = 100_000, StandsFor = 10, Freighter = true };
                Carrier.Book.Board(flight, true);
                Carrier.Book.Unload(flight);
                Carrier.Book.Board(flight, false);
                Carrier.Book.Depart(flight);
            }

            public long Kg(TransportMode mode) => Carrier.Sent.Where(s => s.Mode == mode).Sum(s => s.MassKg);

            public void Write(BinaryWriter w)
            {
                World.Write(w);
                Carrier.Write(w);
            }
        }

        static AirportBook Airports(params AirportPartKind[] rooms) => AirFreightBookTests.City(out _, rooms);

        [Test]
        public void WithoutAShedAnAirportTradesAsBefore()
        {
            var site = new AirportSite { Position = new MapPoint(500, 0), Runways = 1, LongestRunwayM = 3_000 };
            var chips = new Town(Chips, true, new AirportBook(), road: false, site: site);
            chips.Hours(24);
            Assert.Greater(chips.Kg(TransportMode.Air), 0);
            Assert.IsTrue(chips.Carrier.Sent.All(s => s.ByAir == null && s.Terminal == 0), "no book, no treatments");
            Assert.AreEqual(900_000, chips.World.Links.Single().View.CapacityKgPerDay);

            foreach (int good in new[] { Cloth, Acid })
            {
                var cheap = new Town(good, true, new AirportBook(), site: site);
                cheap.Hours(24);
                Assert.AreEqual(0, cheap.Kg(TransportMode.Air), "not worth flying");
                Assert.Greater(cheap.Kg(TransportMode.Road), 0);
            }
        }

        [Test]
        public void ACheapGoodSendsItsShareByAirAndTheRestByRoad()
        {
            foreach (bool sells in new[] { true, false })
            {
                var town = new Town(Cloth, sells, Airports(Every));
                town.Hours(24, h => town.Fly(h));
                List<Shipment> air = town.Carrier.Sent.Where(s => s.Mode == TransportMode.Air).ToList();
                Assert.Greater(air.Count, 0, "sells: " + sells);
                Assert.IsTrue(air.All(s => s.Terminal == 1 && s.ByAir[AirTreatment.Express] == s.MassKg && s.ByAir.TotalKg == s.MassKg));
                double share = town.Kg(TransportMode.Air) / (double)(town.Kg(TransportMode.Air) + town.Kg(TransportMode.Road));
                Assert.That(share, Is.InRange(0.03, 0.101), "a tenth of each trade large enough, never more");
            }
        }

        [Test]
        public void AFirmTooPoorForAShareWorthSendingStillBuysByRoad()
        {
            var town = new Town(Cloth, false, Airports(Every));
            town.Firm.Cash = 2_400_00; // about 400 kg, whose tenth is under the 50 kg worth a lorry
            town.FirstTrade();
            Assert.AreEqual(0, town.Kg(TransportMode.Air));
            Assert.That(town.Kg(TransportMode.Road), Is.InRange(200, 400));
        }

        [Test]
        public void WithNoOtherWayACheapGoodStillFliesOnlyItsShare()
        {
            var town = new Town(Cloth, true, Airports(Every), road: false);
            town.FirstTrade();
            Assert.AreEqual(1, town.Carrier.Sent.Count);
            Assert.Less(town.Kg(TransportMode.Air), 5_001);
        }

        [Test]
        public void ADearGoodFliesWholeWithEachPartInItsRoom()
        {
            var full = new Town(Chips, true, Airports(Every), road: false);
            full.FirstTrade();
            Shipment s = full.Carrier.Sent[0];
            Assert.AreEqual(s.MassKg, s.ByAir.TotalKg);
            Assert.That(s.ByAir[AirTreatment.Express], Is.EqualTo(s.MassKg / 5).Within(1));
            Assert.That(s.ByAir[AirTreatment.Valuables], Is.EqualTo(s.MassKg / 50).Within(1));

            var noVault = new Town(Chips, true, Airports(AirportPartKind.BondedZone), road: false);
            noVault.FirstTrade();
            Assert.AreEqual(0, noVault.Carrier.Sent[0].ByAir[AirTreatment.Valuables]);
            Assert.That(noVault.Kg(TransportMode.Air), Is.EqualTo(s.MassKg * 98 / 100).Within(2), "what needs the vault stays");
        }

        [Test]
        public void AShedWithoutABondedZoneTradesOnlyInsideTheCountry()
        {
            var bonded = new Town(Chips, true, Airports(AirportPartKind.BondedZone), road: false);
            bonded.FirstTrade();
            var town = new Town(Chips, true, Airports(), road: false);
            town.FirstTrade();
            Assert.That(town.Kg(TransportMode.Air), Is.EqualTo(bonded.Kg(TransportMode.Air) / 4).Within(2), "the country's own quarter (#1693)");

            var strict = new Core.Air.AerodromeRules();
            strict.Cargo.DomesticShare = 0;
            Core.Air.AerodromeRules.Set(strict, null);
            try
            {
                var shut = new Town(Chips, true, Airports());
                shut.Hours(24);
                Assert.AreEqual(0, shut.Kg(TransportMode.Air));
                Assert.Greater(shut.Kg(TransportMode.Road), 0);
            }
            finally
            {
                Core.Air.AerodromeRules.Set(null, null);
            }
        }

        [Test]
        public void DangerousGoodsNeedTheirRoomAndAFreighter()
        {
            var without = new Town(Acid, true, Airports(AirportPartKind.BondedZone));
            without.Hours(24);
            Assert.AreEqual(0, without.Kg(TransportMode.Air));

            AirportBook airports = Airports(Every);
            var with = new Town(Acid, true, airports);
            with.FirstTrade();
            Assert.Greater(with.Kg(TransportMode.Air), 0);
            Assert.AreEqual(0, with.Carrier.Book.Waiting(1, false, AirCargoOffer.Belly).TotalKg);
            Assert.AreEqual(with.Kg(TransportMode.Air), with.Carrier.Book.Waiting(1, false, AirCargoOffer.FreighterOnly).TotalKg);

            Airport a = airports.All[0];
            foreach (AirportPart p in a.Plan.Stands().ToList()) a.Plan.Remove(p.Id);
            airports.Touch(a);
            long before = with.Kg(TransportMode.Air);
            with.Hours(24);
            Assert.AreEqual(before, with.Kg(TransportMode.Air), "no freighter stand, no more of it");
        }

        [Test]
        public void ImportsAreInStockWhenTheirLastPartHasLandedAndTheGoodsOnTheWayAddUp()
        {
            var town = new Town(Chips, false, Airports(Every), road: false);
            town.Hours(24);
            long bought = town.Kg(TransportMode.Air);
            Assert.Greater(bought, 0);
            Assert.AreEqual(0, town.Firm.Stock[Chips], "no plane has come");
            Assert.AreEqual(town.Carrier.Sent.Sum(s => s.QuantityMu), town.Firm.InTransit[Chips]);
            Assert.AreEqual(bought, town.Carrier.Book.Waiting(1, true, AirCargoOffer.Freighter).TotalKg);
            town.Fly(1);
            int sent = town.Carrier.Sent.Count;
            town.Hours(1);
            Assert.AreEqual(town.Carrier.Sent.Skip(sent).Sum(s => s.QuantityMu), town.Firm.InTransit[Chips]);
            Assert.Greater(town.Firm.Stock[Chips], 0);
        }

        [Test]
        public void WhenTheShedIsRemovedWhatWaitsIsStillDeliveredAndNothingNewFlies()
        {
            AirportBook airports = Airports(Every);
            var town = new Town(Chips, false, airports);
            town.Hours(24);
            Airport a = airports.All[0];
            foreach (AirportPart p in a.Plan.Parts.Where(p => p.Kind == AirportPartKind.CargoShed).ToList()) a.Plan.Remove(p.Id);
            airports.Touch(a);
            town.Connect(true, a.ToSite());
            int sent = town.Carrier.Sent.Count;
            town.Hours(24 * 5);
            Assert.IsFalse(town.Carrier.Sent.Skip(sent).Any(s => s.Mode == TransportMode.Air), "not the runways' trade again (T11)");
            Assert.AreEqual(0, town.Carrier.Book.WaitingGoods.Count);
            Assert.IsFalse(town.World.ShipmentsOnTheWay.Any(s => s.Mode == TransportMode.Air), "by road after three days");
        }

        [Test]
        public void ASavedTownGoesOnAsIfItHadNotBeenSaved()
        {
            foreach (bool sells in new[] { true, false })
            {
                AirportBook airports = Airports(Every);
                var town = new Town(Cloth, sells, airports);
                void Planes(Town t, int h)
                {
                    if (h % 5 == 0) t.Fly(h);
                }

                town.Hours(31, h => Planes(town, h));
                // Half-way: goods aboard one plane.
                town.Carrier.Book.Board(new AirFlight { PlaneId = 900, Airport = 1, HoldKg = 90, StandsFor = 1 }, sells == false);
                var ms = new MemoryStream();
                town.Write(new BinaryWriter(ms));
                ms.Position = 0;
                var back = new Town(Cloth, sells, airports, saved: new BinaryReader(ms));
                town.Connect(true, airports.All[0].ToSite()); // as the loaded town did
                town.Carrier.Sent.Clear();
                for (int h = 31; h < 105; h++)
                {
                    foreach (Town t in new[] { town, back })
                    {
                        if (h == 71) t.Carrier.Book.Lost(900);
                        t.Hours(1, _ => Planes(t, h));
                    }

                    string Sent(Town t) => string.Join(", ", t.Carrier.Sent.Select(x => $"{x.Id}:{x.Mode}:{x.MassKg}"));
                    Assert.AreEqual(Sent(town), Sent(back), $"sells: {sells}, hour {h}");
                    Assert.AreEqual(town.Firm.Stock[Cloth], back.Firm.Stock[Cloth], $"sells: {sells}, hour {h}");
                }

                byte[] Bytes(Action<BinaryWriter> write)
                {
                    var s = new MemoryStream();
                    write(new BinaryWriter(s));
                    return s.ToArray();
                }

                CollectionAssert.AreEqual(Bytes(town.Carrier.Write), Bytes(back.Carrier.Write), "sells: " + sells);
                CollectionAssert.AreEqual(Bytes(w => town.World.Write(w)), Bytes(w => back.World.Write(w)), "sells: " + sells);
            }
        }

        [Test]
        public void TheCityEarnsTheHandlingAndTheRent()
        {
            var town = new Town(Chips, true, Airports(Every), road: false);
            town.Hours(30, h => town.Fly(h));
            long income = town.World.Budget.Current.Income.TryGetValue(AirCargoCharges.CargoLine, out long v) ? v : 0;
            long flown = town.Carrier.Book.Stats.KgFlown;
            Assert.Greater(flown, 0);
            long rent = AirCargoCharges.RentCentsPerYear(town.Carrier.Airports.All[0]) / 365;
            Assert.That(income, Is.EqualTo(AirCargoCharges.FeeCents(flown) + rent).Within(30), "a cent an hour of rounding");
        }
    }
}
