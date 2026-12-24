using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightCity;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A firm's own railway siding in trade (#1363): its goods get on and off there without a lorry at the cheaper handling,
    /// nobody else's do, the firm pays for it, and closing it loses no goods.
    /// </summary>
    public class FirmSidingTradeTests
    {
        const int Grain = 0, Coal = 1;
        const long Gate = 11, FarmsOwn = 21, MillsOwn = 22;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        /// <summary>The town with a terminal for all, and a siding at the farm and at the mill; each has its line.</summary>
        sealed class Town
        {
            public readonly TerminalModel Public = Bulk(Gate, 200, 100_000), Farms, Mills;
            public readonly FreightCity City;
            public RailFreightBook Book => City.Carrier.Book;
            readonly Dictionary<long, FreightRoute> m_Routes = new Dictionary<long, FreightRoute>();
            List<FreightRoute> m_Running;

            public Town(long farmsTonnes = 100_000, bool withPublic = true, BinaryReader saved = null, long[] running = null)
            {
                Farms = Bulk(FarmsOwn, 120, farmsTonnes);
                Mills = Bulk(MillsOwn, 130, 100_000);
                m_Routes[Gate] = Route(1, NearEnd, Public);
                m_Routes[FarmsOwn] = Route(2, NearEnd, Farms);
                m_Routes[MillsOwn] = Route(3, NearEnd, Mills);
                Farms.Firm = Mills.Firm = 9_999; // nobody's until the town is there
                running ??= withPublic ? new[] { Gate, FarmsOwn, MillsOwn } : new[] { FarmsOwn, MillsOwn };
                m_Running = running.Select(k => m_Routes[k]).ToList();
                City = new FreightCity(new[] { Rail(1, NearEnd) }, m_Running, true, saved);
                // The buildings' ids are not the premises' the economy asks by: here each is the other firm's, which must not matter.
                Farms.Firm = City.Mill.SiteId;
                Mills.Firm = City.Farm.SiteId;
                Farms.FirmSite = City.Farm.SiteId;
                Mills.FirmSite = City.Mill.SiteId;
            }

            /// <summary>These terminals alone are served from now on.</summary>
            public void Serve(params long[] keys)
            {
                m_Running = keys.Select(k => m_Routes[k]).ToList();
                Book.SetRoutes(m_Running);
            }

            /// <summary>A 100 t train a line, at the yard one hour and at the edge the next: which, the clock alone says.</summary>
            void Trains(ulong now)
            {
                City.Carrier.LorriesIn(now);
                bool atEdge = now / (ulong)TicksPerHour % 2 == 1;
                foreach (FreightRoute r in m_Running)
                {
                    long here = atEdge ? r.EdgeKey : r.YardKey;
                    Book.Unload(r.Line, 0, here, now);
                    Book.Load(r.Line, 0, here, now, 100_000);
                }
            }

            public void Run(int hours) => City.Hours(hours, Trains);

            public long AboardKg() => m_Running.Sum(r => Book.AboardKg(r.Line, 0));

            public void CheckNothingLost()
            {
                BookCarrier c = City.Carrier;
                Assert.That(c.OutKg + c.ReleasedKg + AboardKg() + Book.Waiting.Sum(w => w.MassKg) + c.OnLorriesKg(), Is.EqualTo(c.InKg));
            }

            public bool Underway(Shipment s) => City.World.TryGetShipment(s.Id, out _);

            public byte[] Save()
            {
                var stream = new MemoryStream();
                City.Write(new BinaryWriter(stream));
                return stream.ToArray();
            }
        }

        static long Sent(FreightCity c, long terminal, int good) => c.Carrier.Sent.Where(s => s.Terminal == terminal && s.Good == good).Sum(s => s.MassKg);

        [Test]
        public void GoodsGoAboardAndComeInAtItsOwnSidingWithoutALorry()
        {
            var t = new Town();
            t.City.Farm.Stock[Grain] = 500_000;
            t.Run(48);
            Assert.That(Sent(t.City, FarmsOwn, Grain), Is.GreaterThan(400_000));
            Assert.That(Sent(t.City, MillsOwn, Coal), Is.GreaterThan(0));
            Assert.That(Sent(t.City, Gate, Grain) + Sent(t.City, Gate, Coal), Is.Zero);
            Assert.That(t.City.Carrier.Lorries, Is.Zero);
            Assert.That(t.City.Carrier.OutKg, Is.GreaterThan(400_000));
            Assert.That(t.City.World.GoodsThisMonth[Coal].ConsumedMu, Is.GreaterThan(0), "the mill had its coal");
            t.CheckNothingLost();
        }

        [Test]
        public void AFullSidingSendsTheRestToATerminalAtItsPrice()
        {
            // The same grain with room in the siding, with a full siding, and with none.
            var paid = new List<long>();
            foreach (long tonnes in new[] { 100_000L, 100L, 0L })
            {
                var t = new Town(Math.Max(tonnes, 100));
                if (tonnes == 0) t.Serve(Gate, MillsOwn);
                if (tonnes == 100) t.Book.Consign(new Consignment { Line = 2, BoardKey = FarmsOwn, AlightKey = 1_002, Stock = StockClass.Bulk, Cargo = CargoClass.Bulk, Good = "grain", MassKg = 200_000, ToFirm = -1 });
                t.City.Farm.Stock[Grain] = 100_000;
                t.City.Hours(24);
                Assert.That(Sent(t.City, FarmsOwn, Grain), tonnes > 100 ? Is.GreaterThan(0L) : (NUnit.Framework.Constraints.Constraint)Is.EqualTo(0L));
                long sent = Sent(t.City, FarmsOwn, Grain) + Sent(t.City, Gate, Grain);
                Assert.That(sent, Is.GreaterThan(90_000));
                Assert.That(t.City.Carrier.Lorries, tonnes > 100 ? Is.EqualTo(0) : (NUnit.Framework.Constraints.Constraint)Is.GreaterThan(0));
                paid.Add(t.City.Farm.ThisMonth.Freight * 1_000 / sent);
            }

            Assert.That(FreightPlaceRules.Current.SidingHandlingCents, Is.EqualTo(250));
            Assert.That(paid[1] - paid[0], Is.EqualTo(250).Within(1), "5.00 at the terminal, 2.50 at its own");
            Assert.That(paid[1], Is.EqualTo(paid[2]).Within(1));
        }

        [Test]
        public void AnotherFirmCannotUseIt()
        {
            var t = new Town();
            t.Serve(Gate, MillsOwn);
            t.City.Farm.Stock[Grain] = 300_000;
            t.Run(24);
            Assert.That(Sent(t.City, Gate, Grain), Is.GreaterThan(200_000));
            Assert.That(Sent(t.City, MillsOwn, Grain), Is.Zero);
            Assert.That(t.City.Carrier.Lorries, Is.GreaterThan(0));

            // With no terminal for all the other firm trades as in a town without terminals, and still not by the siding.
            t = new Town(withPublic: false);
            t.Serve(MillsOwn);
            t.City.Farm.Stock[Grain] = 300_000;
            t.Run(24);
            Assert.That(t.City.Carrier.Sent.Where(s => s.Good == Grain).Select(s => s.Terminal).Distinct(), Is.EqualTo(new[] { 0L }));
            Assert.That(t.Book.Waiting.Any(c => c.Good == "grain"), Is.False);
            Assert.That(t.City.Carrier.InKg, Is.EqualTo(Sent(t.City, MillsOwn, Coal)));
        }

        [Test]
        public void TheNextFirmInTheBuildingHasTheSiding()
        {
            var t = new Town();
            t.City.Farm.Stock[Grain] = 200_000;
            t.Run(24);
            Assert.That(Sent(t.City, FarmsOwn, Grain), Is.GreaterThan(0));

            // The farm has left it: closed, and its goods go by the terminal.
            t.Farms.FirmGone = true;
            t.Serve(Gate, MillsOwn);
            long before = Sent(t.City, FarmsOwn, Grain);
            t.City.Farm.Stock[Grain] = 200_000;
            t.Run(24);
            Assert.That(Sent(t.City, FarmsOwn, Grain), Is.EqualTo(before));
            Assert.That(Sent(t.City, Gate, Grain), Is.GreaterThan(0));

            // The mill has moved into that building: its coal comes there now, and the farm's grain does not go there.
            t.Farms.FirmGone = false;
            t.Farms.FirmSite = t.City.Mill.SiteId;
            t.Mills.FirmSite = -1;
            t.Mills.FirmGone = true;
            t.Serve(Gate, FarmsOwn);
            t.City.Farm.Stock[Grain] = 200_000;
            t.Run(72);
            Assert.That(Sent(t.City, FarmsOwn, Coal), Is.GreaterThan(0));
            Assert.That(Sent(t.City, FarmsOwn, Grain), Is.EqualTo(before));
            t.CheckNothingLost();
        }

        [Test]
        public void WithNothingButItsOwnFullSidingTheGoodsWait()
        {
            var t = new Town(100, withPublic: false);
            t.City.Farm.Stock[Grain] = 900_000;
            t.City.Hours(24);
            Assert.That(Sent(t.City, FarmsOwn, Grain), Is.GreaterThan(0).And.LessThanOrEqualTo(200_000));
            Assert.That(t.City.Carrier.Sent.Where(s => s.Good == Grain).All(s => s.Terminal == FarmsOwn), Is.True);
            Assert.That(t.City.Farm.Stock[Grain], Is.GreaterThanOrEqualTo(700_000));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GoodsOnTheirWayWhenItGoesAreNotLost(bool withPublic)
        {
            var t = new Town(withPublic: withPublic);
            bool Ready() => t.AboardKg() > 0 && t.Book.Waiting.Any(c => c.AtSiding && !c.IsImport) && t.City.Carrier.Sent.Any(s => s.Good == Coal && t.Underway(s));
            t.City.Farm.Stock[Grain] = 900_000;
            // Until there is grain aboard and waiting, and coal on its way.
            for (int h = 0; h < 240 && !Ready(); h++)
            {
                t.City.Farm.Stock[Grain] = Math.Max(t.City.Farm.Stock[Grain], 900_000);
                t.Run(1);
            }

            Assert.That(Ready(), Is.True, $"aboard {t.AboardKg()}, " + string.Join("; ", t.Book.Waiting.Select(c => $"{c.Good} {c.MassKg}")) + ", sent " + string.Join("; ", t.City.Carrier.Sent.Select(x => $"{x.Good} {x.MassKg} at {x.Terminal}").Take(12)));
            List<Shipment> underway = t.City.Carrier.Sent.Where(t.Underway).ToList();
            int lorries = t.City.Carrier.Lorries;
            t.Serve(withPublic ? new[] { Gate } : new long[0]);
            t.Run(1);
            t.CheckNothingLost();
            t.Run(72);
            t.CheckNothingLost();
            Assert.That(underway.Where(t.Underway), Is.Empty, "all came in");
            if (withPublic)
            {
                Assert.That(t.City.Carrier.ReleasedKg, Is.Zero, "they went by the terminal");
                Assert.That(t.City.Carrier.Lorries, Is.GreaterThan(lorries));
            }
            else
            {
                Assert.That(t.City.Carrier.ReleasedKg, Is.GreaterThan(0));
            }
        }

        [Test]
        public void ASavedTownGoesOnAlike()
        {
            var one = new Town(300);
            one.City.Farm.Stock[Grain] = 3_000_000;
            for (int h = 0; h < 96 && !(one.AboardKg() > 0 && one.Book.Waiting.Any(c => c.AtSiding)); h++) one.Run(1);
            Assert.That(one.AboardKg() > 0 && one.Book.Waiting.Any(c => c.AtSiding), Is.True);
            byte[] half = one.Save();
            var two = new Town(300, saved: new BinaryReader(new MemoryStream(half)));
            Assert.That(two.Save(), Is.EqualTo(half));
            for (int day = 0; day < 40; day++)
            {
                if (day == 20)
                {
                    one.Serve(Gate, MillsOwn);
                    two.Serve(Gate, MillsOwn);
                }

                one.Run(24);
                two.Run(24);
                Assert.That(two.Save(), Is.EqualTo(one.Save()), $"day {day}");
            }

            one.CheckNothingLost();
            // Saved in the very hour its siding went, with its goods just sent on.
            one.City.Farm.Stock[Grain] = 1_000_000;
            one.Serve(Gate, FarmsOwn);
            for (int h = 0; h < 96 && !one.Book.Waiting.Any(c => c.AtSiding && !c.IsImport); h++) one.Run(1);
            one.Serve(Gate);
            half = one.Save();
            two = new Town(300, saved: new BinaryReader(new MemoryStream(half)), running: new[] { Gate });
            for (int h = 0; h < 72; h++)
            {
                one.Run(1);
                two.Run(1);
                Assert.That(two.Save(), Is.EqualTo(one.Save()), $"hour {h}");
            }
        }

        [Test]
        public void ABuyerThatMovedAwayGetsItsGoodsByLorry()
        {
            var t = new Town();
            Consignment c = RailDispatch.Goods(new Shipment { Id = 4, FromFirm = -1, ToFirm = t.City.Mill.Id, LinkId = 1, MassKg = 5_000, From = NearEnd, To = t.City.Mill.Position, Mode = TransportMode.Rail, Terminal = MillsOwn },
                Catalog.Goods[Coal], CargoClass.Bulk, Route(3, NearEnd, t.Mills), 0);
            Assert.That((c.AtSiding, c.IsImport, c.Firm), Is.EqualTo((true, true, t.City.Mill.Id)));
            Assert.That(RailDispatch.AtItsDoor(t.Book, c, t.City.Mill.SiteId), Is.True);
            Assert.That(RailDispatch.AtItsDoor(t.Book, c, -1), Is.False);
            Assert.That(RailDispatch.AtItsDoor(t.Book, c, t.City.Farm.SiteId), Is.False);
        }

        [Test]
        public void GoodsOfAClosedSidingAreNotSentWhereNobodyTakesThem()
        {
            var grain = new Consignment { Line = 9, BoardKey = FarmsOwn, AlightKey = 1_009, Stock = StockClass.Bulk, Cargo = CargoClass.Bulk, Good = "grain", MassKg = 1_000, ToFirm = Consignment.FromSiding(0) };
            GoodDef good = Catalog.Goods[Grain];
            var book = new RailFreightBook();
            bool Onward(params FreightRoute[] routes)
            {
                book.SetRoutes(routes);
                return RailDispatch.TryOnward(book, grain, good, new MapPoint(0, 0), NearEnd, 5, out _);
            }

            TerminalModel pad = Terminal(31, new MapPoint(50, 0), 410f, Place(LoadingPlaceKind.ContainerPad)), others = Bulk(MillsOwn, 60, 1_000);
            others.Firm = 501;
            Assert.That(Onward(Route(1, NearEnd, pad)), Is.False, "a container pad");
            Assert.That(Onward(Route(1, NearEnd, others)), Is.False, "another firm's siding");
            Assert.That(Onward(Route(1, FarEnd, Bulk(Gate, 200, 1_000))), Is.False, "another railway end");
            Assert.That(Onward(Route(1, NearEnd, pad), Route(2, NearEnd, Bulk(Gate, 200, 1_000))), Is.True);
        }

        [Test]
        public void GoodsMoveOnlyToAServiceOfTheirKind()
        {
            TerminalModel work = Bulk(Gate, 200, 100_000);
            FreightRoute goods = Route(1, NearEnd, work), parcels = Route(2, NearEnd, work), later = Route(4, NearEnd, work);
            FreightRoute mail = goods;
            mail.Service = parcels.Service = TerminalServiceKind.Parcels;
            foreach ((StockClass stock, int line) in new[] { (StockClass.Bulk, 4), (StockClass.Parcels, 2) })
            {
                var book = new RailFreightBook();
                book.SetRoutes(new[] { stock == StockClass.Parcels ? mail : goods });
                book.Consign(new Consignment { Line = 1, BoardKey = Gate, AlightKey = goods.EdgeKey, Stock = stock, Good = "grain", MassKg = 1_000, ToFirm = -1 });
                book.SetRoutes(new[] { parcels, later });
                Assert.That(book.Waiting.Single().Line, Is.EqualTo(line));
            }
        }

        // ---- who pays -------------------------------------------------------------------

        const int Post = TerminalBudget.PostIdBase + 21, CitysPost = TerminalBudget.PostIdBase + 11;
        const long SidingUpkeep = 12_000_00, CitysUpkeep = 24_000_00, Wage = 2_000_00;

        static long CityPays(FreightCity c) => c.World.Budget.RecurringCosts.Where(r => r.Id == TerminalBudget.UpkeepId).Sum(r => r.MonthlyCents);

        static FreightCity WithBills(int payingSite, bool staffed = true)
        {
            var c = new FreightCity(new ExternalLinkView[0], new FreightRoute[0]);
            c.World.SetPublicPosts(new[] { CitysPost, Post }.Select(id => new PublicPost { Id = id, Posts = new[] { 1, 0, 0, 0 }, Hours = TerminalBudget.DefaultHours }).ToList());
            if (staffed) c.World.PublicStaff.Find(Post).Employees.Add(new Employee { PersonId = -999, HouseholdId = -1, RegionId = -1, MonthlyWageCents = Wage });
            Bill(c, payingSite);
            return c;
        }

        static void Bill(FreightCity c, int payingSite) => c.World.Services.Sidings = new FirmSidingBook(_ => new[]
        {
            new TerminalBill { PayingSite = -1, PostId = CitysPost, UpkeepCentsPerYear = CitysUpkeep },
            new TerminalBill { PayingSite = payingSite, PostId = Post, UpkeepCentsPerYear = SidingUpkeep },
        });

        [Test]
        public void TheFirmPaysItsSidingAndTheCityTheRest()
        {
            FreightCity with = WithBills(-1), own = WithBills(-1);
            Bill(own, own.Farm.SiteId);
            foreach (FreightCity c in new[] { with, own }) c.World.Services.Sidings.CloseMonth(c.World);
            Assert.That(own.World.Services.Sidings.MonthlyCents(own.Farm.SiteId), Is.EqualTo(SidingUpkeep / 12 + Wage));
            Assert.That(own.World.Services.Sidings.MonthlyCents(own.Mill.SiteId), Is.Zero);
            Assert.That(CityPays(own), Is.EqualTo(CitysUpkeep / 12));
            Assert.That(CityPays(with), Is.EqualTo(CitysUpkeep / 12 + SidingUpkeep / 12 + Wage), "with no firm there the city pays it all");
        }

        [Test]
        public void AMonthsCloseChargesItOnceWithTheFirmsFreight()
        {
            FreightCity none = WithBills(-1, staffed: false), own = WithBills(-1, staffed: false);
            Bill(own, own.Farm.SiteId);
            none.Hours(31 * 24 + 1);
            own.Hours(31 * 24 + 1);
            Assert.That(own.Farm.LastMonth.Freight - none.Farm.LastMonth.Freight, Is.EqualTo(SidingUpkeep / 12));
            Assert.That(own.Farm.Cash, Is.LessThan(none.Farm.Cash));
            Assert.That(own.Mill.LastMonth.Freight, Is.EqualTo(none.Mill.LastMonth.Freight));
            Assert.That(own.Farm.ThisMonth.Freight, Is.EqualTo(none.Farm.ThisMonth.Freight));
            Assert.That(CityPays(none) - CityPays(own), Is.EqualTo(SidingUpkeep / 12));
        }

        [Test]
        public void WhenItsFirmLeavesTheCityPaysUntilTheNextTakesOver()
        {
            FreightCity c = WithBills(-1);
            long all = CitysUpkeep / 12 + SidingUpkeep / 12 + Wage;
            foreach (int site in new[] { c.Farm.SiteId, -1, c.Mill.SiteId, 12_345 }) // the last: premises where no firm trades
            {
                Bill(c, site);
                IFirmSidings book = c.World.Services.Sidings;
                book.CloseMonth(c.World);
                long firms = book.MonthlyCents(c.Farm.SiteId) + book.MonthlyCents(c.Mill.SiteId);
                bool someone = site == c.Farm.SiteId || site == c.Mill.SiteId;
                Assert.That(firms, Is.EqualTo(someone ? SidingUpkeep / 12 + Wage : 0));
                Assert.That(firms + CityPays(c), Is.EqualTo(all), "never twice, never by nobody");
            }
        }

        [Test]
        public void TheFirmInTheBuildingPaysAndWithoutOneTheCity()
        {
            var siding = new TerminalModel { Firm = 501, FirmSite = 3 };
            Assert.That(FirmSidingBook.PayingSite(siding), Is.EqualTo(3), "the premises, not the building");
            siding.FirmGone = true;
            Assert.That(FirmSidingBook.PayingSite(siding), Is.EqualTo(-1), "also where the firm there has no goods");
            Assert.That(FirmSidingBook.PayingSite(new TerminalModel { FirmSite = 3 }), Is.EqualTo(-1), "a terminal for all");
        }

        [Test]
        public void ATownWithoutSidingsKeepsItsBudgetLine()
        {
            var c = new FreightCity(new ExternalLinkView[0], new FreightRoute[0]);
            c.World.Budget.SetRecurring(TerminalBudget.UpkeepId, "x", 7_00);
            var book = new FirmSidingBook(_ => null);
            book.CloseMonth(c.World);
            Assert.That(CityPays(c), Is.EqualTo(7_00));
            Assert.That(book.MonthlyCents(c.Farm.SiteId), Is.Zero);
        }

        [Test]
        public void ASidingWhoseFirmLeftIsNotServed()
        {
            TerminalModel siding = Bulk(FarmsOwn, 120, 1_000);
            siding.Firm = 5;
            siding.FirmSite = 3;
            siding.GateLanes = 0; // it needs no gate
            var places = new[] { new FreightPlace { Key = FarmsOwn, At = siding.Gate, Work = siding } };
            List<FreightLinePlan> Lines() => FreightServicePlan.Lines(places, new FreightPlace[0], new[] { (100L, NearEnd) }, new HashSet<int>(), (y, e) => true);
            Assert.That(Lines().Single().Yard, Is.EqualTo(FarmsOwn));
            siding.FirmGone = true;
            Assert.That(Lines(), Is.Empty);
        }
    }
}
