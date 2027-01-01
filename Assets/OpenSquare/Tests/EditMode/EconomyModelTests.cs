using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>The economy model on its own: plain C#, a small hand-made catalogue, stand-in services.</summary>
    public class EconomyModelTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        const long Hour = EconomyMath.MsPerHour;

        /// <summary>Grain from farms, bread from bakeries, sold in shops; offices sell business services.</summary>
        static GoodsCatalog SmallCatalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "bread", Cargo = CargoClass.General, WorldPriceCents = 3000_00, HouseholdMicroPerPersonDay = 1000, IncomeElasticityMilli = 300, Necessity = 5 });
            c.Add(new GoodDef { Id = "advice", Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "h", WorldPriceCents = 60_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            c.Add(farm);
            var bakery = new IndustryDef { Id = "bakery", SkillMixMilli = new[] { 500, 500, 0, 0 }, StartWorkers = 4 };
            bakery.Inputs.Add(new GoodRate(0, 400));
            bakery.Inputs.Add(new GoodRate(2, 100));
            bakery.Outputs.Add(new GoodRate(1, 250));
            c.Add(bakery);
            var shop = new IndustryDef { Id = "shop", Kind = IndustryKind.Retail, LandUse = "commercial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, SalesCentsPerWorkerDay = 600_00, StartWorkers = 3 };
            shop.Sells.Add(1);
            c.Add(shop);
            var office = new IndustryDef { Id = "office", Kind = IndustryKind.Office, LandUse = "commercial", SkillMixMilli = new[] { 0, 0, 1000, 0 }, StartWorkers = 2 };
            office.Outputs.Add(new GoodRate(2, 3500));
            c.Add(office);
            return c;
        }

        static EconomyWorld World(GoodsCatalog catalog, int households = 400, bool links = true, uint seed = 11)
        {
            var services = new EconomyServices
            {
                Households = new SyntheticHouseholds(households, new MapPoint(0, 0), 1500, seed),
                Sites = new VirtualSites(),
            };
            if (links)
            {
                var c = new FixedConnections();
                c.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0), RegionId = 0 } });
                services.Connections = c;
            }

            return new EconomyWorld(catalog, new FixedFiscalRules(), services, seed, Start);
        }

        static void RunHours(EconomyWorld w, long hours)
        {
            long now = w.NowMs;
            for (long h = 0; h < hours; h++) w.Step(now += Hour);
        }

        [Test]
        public void MoneyMathIsExactAndBig()
        {
            Assert.That(EconomyMath.Value(2500, 3000_00), Is.EqualTo(7500_00), "2.5 t at 3000 a tonne");
            Assert.That(EconomyMath.MulDiv(long.MaxValue / 2, 4, 8), Is.EqualTo(long.MaxValue / 4));
            Assert.That(EconomyMath.Sqrt(99_999_999L * 99_999_999L), Is.EqualTo(99_999_999L));
            Assert.That(new MapPoint(0, 0).DistanceTo(new MapPoint(3000, 4000)), Is.EqualTo(5000));
            Assert.That(MunicipalBudget.Annuity(1_200_00, 0, 12), Is.EqualTo(100_00));
        }

        [Test]
        public void CatalogRejectsBadIndustries()
        {
            GoodsCatalog c = SmallCatalog();
            Assert.Throws<System.ArgumentException>(() => c.Add(new GoodDef { Id = "grain", WorldPriceCents = 1 }), "duplicate id");
            Assert.Throws<System.ArgumentException>(() => c.Add(new IndustryDef { Id = "nothing", SkillMixMilli = new[] { 1000, 0, 0, 0 } }), "makes nothing");
            var badMix = new IndustryDef { Id = "badmix", SkillMixMilli = new[] { 500, 0, 0, 0 } };
            badMix.Outputs.Add(new GoodRate(0, 1));
            Assert.Throws<System.ArgumentException>(() => c.Add(badMix), "skill shares must add up to 1");
            var serviceShop = new IndustryDef { Id = "serviceshop", Kind = IndustryKind.Retail, SkillMixMilli = new[] { 1000, 0, 0, 0 }, SalesCentsPerWorkerDay = 1 };
            serviceShop.Sells.Add(2);
            Assert.Throws<System.ArgumentException>(() => c.Add(serviceShop), "services are not stocked");
        }

        [Test]
        public void ContentReaderBuildsTheCatalog()
        {
            var root = new Dictionary<string, object>
            {
                ["goods"] = new List<object>
                {
                    new Dictionary<string, object> { ["id"] = "ore", ["sector"] = "primary", ["cargo"] = "bulk", ["price"] = 120.0 },
                    new Dictionary<string, object> { ["id"] = "tools", ["price"] = 9.99, ["household"] = 0.0001 },
                },
                ["industries"] = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "smithy", ["skills"] = new Dictionary<string, object> { ["basic"] = 0.25, ["skilled"] = 0.75 },
                        ["inputs"] = new Dictionary<string, object> { ["ore"] = 0.5 },
                        ["outputs"] = new Dictionary<string, object> { ["tools"] = 0.02 },
                        ["workers"] = new Dictionary<string, object> { ["min"] = 1.0, ["max"] = 9.0, ["start"] = 2.0 },
                    },
                },
            };
            var c = new GoodsCatalog();
            GoodsContentReader.Read(c, root, "test");
            Assert.That(c.Good("tools").WorldPriceCents, Is.EqualTo(999));
            Assert.That(c.Good("tools").HouseholdMicroPerPersonDay, Is.EqualTo(100));
            IndustryDef smithy = c.Industry("smithy");
            Assert.That(smithy.SkillMixMilli, Is.EqualTo(new[] { 250, 750, 0, 0 }));
            Assert.That(smithy.Inputs.Single().MuPerWorkerDay, Is.EqualTo(500));
            Assert.That(smithy.StartWorkers, Is.EqualTo(2));

            root["industries"] = new List<object> { new Dictionary<string, object> { ["id"] = "x", ["outputs"] = new Dictionary<string, object> { ["gold"] = 1.0 } } };
            var ex = Assert.Throws<GoodsContentReader.ContentException>(() => GoodsContentReader.Read(new GoodsCatalog(), root, "test"));
            StringAssert.Contains("gold", ex.Message);
        }

        [Test]
        public void SmallRatesAddUpOverTheDays()
        {
            // Issue #1788: 0.00002 of a unit a worker a day is 1 milli-unit every ten days for five workers.
            GoodRate r = GoodRate.FromMicro(0, 20);
            Assert.That((r.MuPerWorkerDay, r.Mu(5), r.MuKept(5)), Is.EqualTo((0L, 0L, 1L)));
            Assert.That(Enumerable.Range(20_000, 100).Sum(day => r.MuOn(5, day)), Is.EqualTo(10));
            Assert.That(Enumerable.Range(20_000, 100).Sum(day => r.MuOn(5, day, 500)), Is.EqualTo(5), "half a day's work, half as much");
            Assert.That(new GoodRate(0, 400).MuOn(3, 20_001), Is.EqualTo(1200), "whole milli-units: the same every day");
            Assert.That(GoodRate.FromMicro(0, 500).ValuePerWorkerDay(1000_00), Is.EqualTo(50), "0.0005 at 1000 a unit");
        }

        [Test]
        public void AFirmUsesAnInputOfLessThanAMilliUnitADay()
        {
            GoodsCatalog c = SmallCatalog();
            c.Add(new GoodDef { Id = "scales", Cargo = CargoClass.General, WorldPriceCents = 500_00 });
            int scales = c.Good("scales").Index;
            c.Industry("bakery").Inputs.Add(GoodRate.FromMicro(scales, 50)); // for four workers 1 milli-unit in five days
            EconomyWorld w = World(c);
            w.Found(c.Industry("bakery"), new FirmSite { Id = 100_000, Position = new MapPoint(100, 0), FloorAreaM2 = 1000, LandUse = "industrial" });
            RunHours(w, 24 * 90);
            Assert.That(w.Firms.Any(f => f.Industry.Id == "bakery" && f.State == FirmState.Active && f.Stock[scales] + f.InTransit[scales] > 0), Is.True, "a bakery keeps some");
            Assert.That(w.GoodsLastMonth[scales].ConsumedMu, Is.GreaterThan(0), "and uses it");
        }

        [Test]
        public void AShopSellsNoMoreThanItsStaffCan()
        {
            // Issue #1788: 400 households want far more bread a day than three workers at 100 each can sell.
            GoodsCatalog c = SmallCatalog();
            c.Industry("shop").SalesCentsPerWorkerDay = 100_00;
            EconomyWorld w = World(c, links: false);
            Firm shop = w.Found(c.Industry("shop"), new FirmSite { Id = 100_000, Position = new MapPoint(0, 0), FloorAreaM2 = 1000, LandUse = "commercial" });
            int bread = c.Good("bread").Index;
            shop.Stock[bread] = 1_000_000;
            RunHours(w, 23); // to the evening of the first day
            long sold = EconomyMath.Value(shop.SoldToday[bread], shop.Price[bread]);
            Assert.That(sold, Is.InRange(1L, 100_00L * System.Math.Max(1, shop.Workers)));
            Assert.That(w.GoodsThisMonth[bread].ImportCents, Is.GreaterThan(sold), "the others go to the next town");
        }

        [Test]
        public void TheHistoryKeepsTheMoneyOfTradeNotTheShortages()
        {
            // Issue #1788. No links: what firms cannot get is a shortage, no import.
            EconomyWorld w = World(SmallCatalog(), links: false);
            RunHours(w, 24 * (31 + 28) + 2);
            EconomyMonth last = w.History[w.History.Count - 1];
            Assert.That(last.ImportCents, Is.EqualTo(w.GoodsLastMonth.Sum(g => g.ImportCents)));
            Assert.That(last.ImportCents, Is.LessThan(w.GoodsLastMonth.Sum(g => g.ImportValueCents)));
            Assert.That(last.ExportCents, Is.EqualTo(w.GoodsLastMonth.Sum(g => g.ExportCents)));
        }

        [Test]
        public void AHistoryFromBeforeTheExportsStillLoads()
        {
            using var stream = new System.IO.MemoryStream();
            var o = new System.IO.BinaryWriter(stream);
            o.Write(2);
            for (int month = 0; month < 2; month++)
            {
                o.Write(670 + month);
                for (int k = 1; k <= 5; k++) o.Write(k);
                o.Write(900L + month);
            }

            stream.Position = 0;
            EconomyWorld w = World(SmallCatalog());
            w.ReadHistory(new System.IO.BinaryReader(stream), 14);
            Assert.That(w.History.Select(m => (m.Month, m.Seekers, m.ImportCents, m.ExportCents)), Is.EqualTo(new[] { (670, 5, 900L, 0L), (671, 5, 901L, 0L) }));
        }

        [Test]
        public void TooSmallARateIsRefused()
        {
            var root = new Dictionary<string, object>
            {
                ["goods"] = new List<object> { new Dictionary<string, object> { ["id"] = "tools", ["price"] = 10.0 } },
                ["industries"] = new List<object> { new Dictionary<string, object> { ["id"] = "x", ["outputs"] = new Dictionary<string, object> { ["tools"] = 0.0000001 } } },
            };
            var ex = Assert.Throws<GoodsContentReader.ContentException>(() => GoodsContentReader.Read(new GoodsCatalog(), root, "test"));
            StringAssert.Contains("too small", ex.Message);
        }

        [Test]
        public void SameSeedSameEconomy()
        {
            string Run()
            {
                EconomyWorld w = World(SmallCatalog());
                RunHours(w, 24 * 120);
                return string.Join(";", w.Firms.Select(f => $"{f.Industry.Id}{f.Id}:{f.Workers}:{f.Cash}:{string.Join(",", f.Stock)}"))
                       + "|" + w.Budget.BalanceCents + "|" + string.Join(",", w.Labour.Select(l => l.WageCents));
            }

            string first = Run();
            Assert.That(first.Length, Is.GreaterThan(10));
            Assert.That(Run(), Is.EqualTo(first));
        }

        [Test]
        public void HouseholdDemandFoundsShopsAndMakers()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, 24 * 31 * 8);
            List<Firm> firms = w.ActiveFirms.ToList();
            Assert.That(firms.Any(f => f.Industry.Id == "shop"), "bread bought outside is room for a shop");
            Assert.That(firms.Any(f => f.Industry.Id == "bakery"), "bread the shops import is room for a bakery");
            Assert.That(firms.Sum(f => f.Workers), Is.GreaterThan(0));
            Assert.That(w.GoodsLastMonth[1].SoldToHouseholdsMu, Is.GreaterThan(0), "households buy bread locally");
        }

        [Test]
        public void BuyersTakeTheCheapestDeliveredOffer()
        {
            GoodsCatalog c = SmallCatalog();
            EconomyWorld w = World(c, households: 0);
            var sites = (VirtualSites)w.Services.Sites;
            sites.TryFindSite("agricultural", 0, 100, null, new MapPoint(100, 0), out FirmSite farmSite);
            Firm farm = w.Found(c.Industry("farm"), farmSite);
            farm.Stock[0] = 50_000;
            sites.TryFindSite("industrial", 0, 100, null, new MapPoint(200, 0), out FirmSite bakerySite);
            Firm bakery = w.Found(c.Industry("bakery"), bakerySite);
            // Staff the bakery by hand: there are no households.
            for (int i = 0; i < 4; i++) bakery.Employees.Add(new Employee { PersonId = -100 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });

            RunHours(w, 48);
            Assert.That(farm.Stock[0], Is.LessThan(50_000), "the farm next door beats grain from 5 km away");
            Assert.That(w.GoodsThisMonth[0].ImportedMu, Is.EqualTo(0));

            RunHours(w, 24);
            Assert.That(bakery.Stock[0] + bakery.InTransit[0], Is.GreaterThan(0), "the grain arrives");
            Assert.That(w.GoodsThisMonth[2].ImportedMu, Is.GreaterThan(0), "with no office, business services come from outside, without a link");
        }

        [Test]
        public void WagesRiseWhenJobsGoUnfilled()
        {
            GoodsCatalog c = SmallCatalog();
            EconomyWorld w = World(c, households: 30, links: false);
            long before = w.Labour[2].WageCents;
            var sites = (VirtualSites)w.Services.Sites;
            for (int i = 0; i < 6; i++)
            {
                sites.TryFindSite("commercial", 0, 100, null, new MapPoint(0, 0), out FirmSite site);
                Firm office = w.Found(c.Industry("office"), site);
                office.TargetWorkers = 40;
                office.Cash = 1_000_000_000_00;
            }

            RunHours(w, 24 * 70);
            Assert.That(w.Labour[2].Vacancies, Is.GreaterThan(0));
            Assert.That(w.Labour[2].WageCents, Is.GreaterThan(before), "a shortage of graduates raises their wage");
            Assert.That(w.Labour[0].WageCents, Is.GreaterThanOrEqualTo(new FixedFiscalRules().MinimumWageMonthCents), "never below the minimum wage");
        }

        [Test]
        public void TheDifficultyScalesTheMonthlyCosts()
        {
            GameSetup before = GameSetup.Current;
            try
            {
                GameSetup.Current = new GameSetup { UpkeepPercent = 75 };
                var b = new MunicipalBudget(new FixedFiscalRules(), Start);
                b.SetRecurring("upkeep.roads", "Roads", 1_000_00);
                Assert.That(b.RecurringCosts.Single().MonthlyCents, Is.EqualTo(750_00));
                b.SetRecurring("upkeep.roads", "Roads", 1_000_00);
                Assert.That(b.RecurringCosts.Single().MonthlyCents, Is.EqualTo(750_00), "given in full again: scaled once");
                Assert.That(Difficulty.Upkeep(1_000_00), Is.EqualTo(b.RecurringCosts.Single().MonthlyCents), "a panel that works the cost out shows what is booked");
                b.SetRecurring("upkeep.roads", "Roads", 0);
                Assert.That(b.RecurringCosts, Is.Empty);
            }
            finally
            {
                GameSetup.Current = before;
            }
        }

        [Test]
        public void StandardDifficultyIsWhatANewGameStartsFrom()
        {
            GameSetup setup = GameSetup.ForNewGame();
            Assert.That(Difficulty.Of(setup), Is.EqualTo(DifficultyPreset.Standard));
            foreach (DifficultyPreset preset in new[] { DifficultyPreset.Relaxed, DifficultyPreset.Hard, DifficultyPreset.Standard })
            {
                Difficulty.Apply(setup, preset);
                Assert.That(Difficulty.Of(setup), Is.EqualTo(preset));
            }

            Difficulty.Apply(setup, DifficultyPreset.Custom);
            Assert.That(Difficulty.Of(setup), Is.EqualTo(DifficultyPreset.Standard), "custom changes nothing");
            setup.DisasterFrequency = 3f;
            Assert.That(Difficulty.Of(setup), Is.EqualTo(DifficultyPreset.Standard), "with disasters off their frequency does not count");
            setup.UpkeepPercent = 110;
            Assert.That(Difficulty.Of(setup), Is.EqualTo(DifficultyPreset.Custom));
        }

        [Test]
        public void EveryPresetSetsAllFiveAndStaysWithinTheSliders()
        {
            var relaxed = new GameSetup();
            var hard = new GameSetup();
            Difficulty.Apply(relaxed, DifficultyPreset.Relaxed);
            Difficulty.Apply(hard, DifficultyPreset.Hard);
            Assert.That(relaxed.StartMoneyPercent, Is.GreaterThan(hard.StartMoneyPercent));
            Assert.That(relaxed.DemandPercent, Is.GreaterThan(hard.DemandPercent));
            Assert.That(relaxed.UpkeepPercent, Is.LessThan(hard.UpkeepPercent));
            Assert.That(relaxed.ConstructionSpeed, Is.Not.EqualTo(hard.ConstructionSpeed));
            Assert.That(relaxed.Disasters, Is.EqualTo(DisasterSetting.Off));
            Assert.That(hard.Disasters, Is.EqualTo(DisasterSetting.On));
            foreach (GameSetup s in new[] { relaxed, hard })
            {
                Assert.That(Difficulty.Snap(s.StartMoneyPercent, Difficulty.MinStartMoney, Difficulty.MaxStartMoney, Difficulty.StartMoneyStep), Is.EqualTo(s.StartMoneyPercent));
                Assert.That(Difficulty.Snap(s.DemandPercent, Difficulty.MinDemand, Difficulty.MaxDemand, Difficulty.DemandStep), Is.EqualTo(s.DemandPercent));
                Assert.That(Difficulty.Snap(s.UpkeepPercent, Difficulty.MinUpkeep, Difficulty.MaxUpkeep, Difficulty.UpkeepStep), Is.EqualTo(s.UpkeepPercent));
            }

            Assert.That(Difficulty.Snap(112, 50, 200, 5), Is.EqualTo(110));
            Assert.That(Difficulty.Clamp(0, 50, 200), Is.EqualTo(100), "none given");
            Assert.That(Difficulty.Clamp(900, 50, 200), Is.EqualTo(200));
            Assert.That(Difficulty.Scale(5_000_000_00, 50), Is.EqualTo(2_500_000_00));
            Assert.That(Difficulty.Scale(5_000_000_00, 0), Is.EqualTo(5_000_000_00));
        }

        [Test]
        public void APanelsUpkeepFigureTakesTheUpkeepScale()
        {
            int saved = GameSetup.Current.UpkeepPercent;
            try
            {
                GameSetup.Current.UpkeepPercent = 125;
                Assert.That(Difficulty.Upkeep(8_000), Is.EqualTo(10_000), "the figure a panel shows is the one the budget books");
                GameSetup.Current.UpkeepPercent = Difficulty.Usual;
                Assert.That(Difficulty.Upkeep(8_000), Is.EqualTo(8_000));
            }
            finally
            {
                GameSetup.Current.UpkeepPercent = saved;
            }
        }

        [Test]
        public void CreativeBringsItsCheatsAndTakesThemAway()
        {
            var setup = new GameSetup();
            NewGameCard card = NewGameCards.Choose(setup, NewGameCard.Sandbox, NewGameCard.Creative);
            Assert.That(setup.Mode, Is.EqualTo(GameMode.Sandbox));
            Assert.That(setup.Has(Cheats.UnlimitedMoney), Is.True);
            card = NewGameCards.Choose(setup, card, NewGameCard.Scenario);
            Assert.That(setup.Mode, Is.EqualTo(GameMode.Scenario));
            Assert.That(setup.Cheats, Is.EqualTo(Cheats.None));
            setup.Cheats = Cheats.GodModeDisasters;
            card = NewGameCards.Choose(setup, card, NewGameCard.Sandbox);
            Assert.That(setup.Cheats, Is.EqualTo(Cheats.GodModeDisasters), "the player's own cheats stand");
            Assert.That(NewGameCards.Choose(setup, card, NewGameCard.Career), Is.EqualTo(NewGameCard.Career));
            Assert.That(setup.Career, Is.True);
            Assert.That(setup.Mode, Is.EqualTo(GameMode.Sandbox));
            Assert.That(setup.Cheats, Is.EqualTo(Cheats.GodModeDisasters), "the player's own cheats stand");
            card = NewGameCards.Choose(setup, NewGameCard.Career, NewGameCard.Sandbox);
            Assert.That(setup.Career, Is.False, "another card is no career");
        }

        [Test]
        public void TheQuickStartKeepsOnlyWhereThePlayerPlays()
        {
            var last = new GameSetup
            {
                Mode = GameMode.Scenario, ScenarioId = "a/b", Cheats = Cheats.UnlimitedMoney, Seed = 7, StartMoneyPercent = 50,
                RulesetId = "p/rules", EnabledMods = new[] { "p" },
            };
            last.TrafficSides.Road = TrafficSide.Left;
            GameSetup quick = GameSetup.QuickStart(last);
            Assert.That(quick.StarterArea, Is.True);
            Assert.That(quick.Mode, Is.EqualTo(GameMode.Sandbox));
            Assert.That(quick.Cheats, Is.EqualTo(Cheats.None));
            Assert.That(quick.Seed, Is.EqualTo(GameSetup.QuickStartSeed), "its own map, not the last game's");
            Assert.That(Difficulty.Of(quick), Is.EqualTo(DifficultyPreset.Standard));
            Assert.That(quick.RulesetId, Is.EqualTo("p/rules"));
            Assert.That(quick.TrafficSides.Road, Is.EqualTo(TrafficSide.Left));
            Assert.That(quick.EnabledMods, Is.EqualTo(new[] { "p" }));
            Assert.That(quick.EnabledMods, Is.Not.SameAs(last.EnabledMods));
            GameSetup first = GameSetup.QuickStart(null);
            Assert.That(first.StarterArea, Is.True);
            Assert.That(first.Seed, Is.EqualTo(GameSetup.QuickStartSeed));
            Assert.That(new GameSetup().Seed, Is.EqualTo(GameSetup.DefaultSeed), "other games keep theirs");
        }

        [Test]
        public void TaxRatesStayWithinTheRules()
        {
            var b = new MunicipalBudget(new FixedFiscalRules(), Start);
            Assert.That(b.TaxRateBp("income"), Is.EqualTo(300));
            Assert.That(b.SetTaxRate("income", 900), Is.Not.Null, "above the legal maximum");
            Assert.That(b.SetTaxRate("income", 450), Is.Null);
            Assert.That(b.TaxRateBp("income"), Is.EqualTo(450));
            Assert.That(b.SetTaxRate("vat", 100), Is.Not.Null, "no such tax");
            Assert.That(b.SetFee("waste", 40_00), Is.Not.Null);
            Assert.That(b.SetFee("waste", 12_00), Is.Null);
        }

        /// <summary>Issue #1786: raising a rate for the last hour of a month, and lowering it again after, raises nothing.</summary>
        [Test]
        public void ANewRateCountsFromTheNextMonth()
        {
            var b = new MunicipalBudget(new FixedFiscalRules(), Start);
            long now = Start;
            Assert.That(b.SetTaxRate("income", 200), Is.Null);
            Assert.That(b.ChargedTaxRateBp("income"), Is.EqualTo(200), "a new town's first rates count at once");
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 0, _ => true);

            Assert.That(b.SetTaxRate("income", 800), Is.Null);
            Assert.That(b.SetFee("waste", 30_00), Is.Null);
            Assert.That(b.TaxesOn(TaxBase.Income).Single().RateBp, Is.EqualTo(800));
            Assert.That(b.MonthlyTaxesOn(TaxBase.Income).Single().RateBp, Is.EqualTo(200));
            Assert.That(b.ChargedFeeCents("waste"), Is.EqualTo(8_00));
            Assert.That(new OpenSquare.Core.Politics.LocalTaxBill(b).FeesCents, Is.EqualTo(8_00), "voters feel what they pay");

            using var bytes = new System.IO.MemoryStream();
            b.WriteStanding(new System.IO.BinaryWriter(bytes));
            bytes.Position = 0;
            var read = new MunicipalBudget(new FixedFiscalRules(), Start);
            read.ReadStanding(new System.IO.BinaryReader(bytes));
            Assert.That((read.ChargedTaxRateBp("income"), read.ChargedFeeCents("waste")), Is.EqualTo((200, 8_00L)));

            b.CloseMonth(now + 28 * EconomyMath.MsPerDay, 0, _ => true);
            Assert.That((b.ChargedTaxRateBp("income"), b.ChargedFeeCents("waste")), Is.EqualTo((800, 30_00L)));
        }

        [Test]
        public void MonthEndChargesTheRatesTheMonthBeganWith()
        {
            EconomyWorld w = World(SmallCatalog()), same = World(SmallCatalog());
            RunHours(w, FourMonths);
            RunHours(same, FourMonths);
            Assert.That(w.Budget.SetFee("waste", 30_00), Is.Null);
            RunHours(w, 31 * 24);
            RunHours(same, 31 * 24);
            Assert.That(w.Budget.History[4].Income["fee:waste"], Is.EqualTo(same.Budget.History[4].Income["fee:waste"]));
        }

        [Test]
        public void LoansRespectTheDebtLimitAndRepay()
        {
            var rules = new FixedFiscalRules { StartingCashCents = 1_000_000_00 };
            var b = new MunicipalBudget(rules, Start) { MinimumDebtLimitCents = 2_000_000_00 };
            Assert.That(b.TakeLoan(3_000_000_00, 10, Start), Is.Not.Null, "over the limit");
            int cheap = b.OfferedRateBp(100_000_00);
            int dear = b.OfferedRateBp(1_900_000_00);
            Assert.That(dear, Is.GreaterThan(cheap), "banks charge more near the limit");
            Assert.That(b.TakeLoan(1_200_000_00, 2, Start), Is.Null);
            Assert.That(b.BalanceCents, Is.EqualTo(2_200_000_00));
            Assert.That(b.DebtCents, Is.EqualTo(1_200_000_00));

            long now = Start;
            for (int m = 0; m < 24; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 0, _ => true);
            Assert.That(b.Loans, Is.Empty, "repaid after 24 instalments");
            long interest = b.History.Sum(h => h.Expenses.Where(e => e.Key.StartsWith("interest:")).Sum(e => e.Value));
            Assert.That(interest, Is.GreaterThan(0));
        }

        [Test]
        public void TheCreditRatingMovesWithDebtAndBalanceAndSetsTheRate()
        {
            var rules = new FixedFiscalRules { StartingCashCents = 1_000_000_00 };
            var b = new MunicipalBudget(rules, Start) { MinimumDebtLimitCents = 2_000_000_00 };
            Assert.That(b.Rating.Grade, Is.EqualTo(CreditGrade.Aaa), "no debt, money in the bank");
            Assert.That(b.OfferedRateBp(0), Is.EqualTo(rules.Debt.BaseInterestBp));

            CreditGrade last = CreditGrade.Aaa;
            int rate = 0;
            foreach (long debt in new[] { 400_000_00L, 1_000_000_00L, 1_400_000_00L, 1_900_000_00L, 2_600_000_00L })
            {
                CreditGrade grade = b.RatingWithDebt(debt).Grade;
                Assert.That(grade, Is.GreaterThanOrEqualTo(last));
                Assert.That(b.OfferedRateBp(debt), Is.GreaterThanOrEqualTo(rate));
                last = grade;
                rate = b.OfferedRateBp(debt);
            }

            Assert.That(last, Is.EqualTo(CreditGrade.Ccc), "well over the limit");

            Assert.That(b.TakeLoan(1_200_000_00, 10, Start), Is.Null);
            CreditGrade sound = b.Rating.Grade;
            int loanRate = b.Loans[0].RateBp;
            b.Pay("upkeep:test", b.BalanceCents + 10_00);
            Assert.That(b.Rating.BalancePoints, Is.GreaterThan(0));
            Assert.That(b.Rating.Grade, Is.GreaterThan(sound), "an overdraft lowers it");
            Assert.That(b.Loans[0].RateBp, Is.EqualTo(loanRate), "loans running keep their rate");
        }

        [Test]
        public void ARunningDeficitLowersTheRatingAndBuildingDoesNot()
        {
            CreditAssessment Rate(string spending)
            {
                var b = new MunicipalBudget(new FixedFiscalRules { StartingCashCents = 100_000_000_00 }, Start);
                long now = Start;
                for (int m = 0; m < 6; m++)
                {
                    b.Receive("tax:income", 100_000_00);
                    b.Pay(spending, 130_000_00);
                    b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 0, _ => true);
                }

                return b.Rating;
            }

            Assert.That(Rate("upkeep:test").DeficitPoints, Is.GreaterThan(0));
            Assert.That(Rate("construction:roads").DeficitPoints, Is.Zero);
        }

        [Test]
        public void InsolvencyAndOversightHoldTheRatingDown()
        {
            CreditAssessment insolvent = CreditRating.Assess(0, 100, 100, 0, 100, 0, 0, 0, insolvent: true, underOversight: false);
            Assert.That(insolvent.Grade, Is.EqualTo(CreditGrade.B));
            Assert.That(insolvent.HeldDown, Is.True);
            Assert.That(CreditRating.Assess(0, 100, 100, 0, 100, 0, 0, 0, false, true).Grade, Is.EqualTo(CreditGrade.Ccc));
            Assert.That(CreditRating.Letters(CreditGrade.Bbb), Is.EqualTo("BBB"));
        }

        /// <summary>Issue #1786: what a new loan is judged with, repaid or not, until a year has gone by.</summary>
        [Test]
        public void ALoanCountsForAYearInWhatIsBorrowed()
        {
            var b = new MunicipalBudget(new FixedFiscalRules(), Start) { MinimumDebtLimitCents = 10_000_000_00 };
            Assert.That(b.BorrowedLastYearCents, Is.Zero, "a new town's first loan is judged alone (#882)");
            Assert.That(b.TakeLoan(1_000_000_00, 10, Start), Is.Null);
            Assert.That(b.TakeLoan(500_000_00, 10, Start), Is.Null);
            Assert.That(b.RepayLoan(b.Loans[0].Id, 0), Is.Null);
            Assert.That(b.BorrowedLastYearCents, Is.EqualTo(1_500_000_00));
            long now = Start;
            for (int m = 0; m < 12; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Assert.That(b.BorrowedLastYearCents, Is.EqualTo(1_500_000_00));
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Assert.That(b.BorrowedLastYearCents, Is.Zero);
        }

        [Test]
        public void GrantsAreDecidedAndClawedBack()
        {
            var b = new MunicipalBudget(new FixedFiscalRules(), Start);
            long cash = b.BalanceCents;
            Assert.That(b.ApplyForGrant("urban_mobility", 10_000, Start), Is.Null);
            Assert.That(b.ApplyForGrant("urban_mobility", 10_000, Start), Is.Not.Null, "one open application at a time");

            long now = Start;
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Grant g = b.Grants.Single();
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Approved));
            Assert.That(b.History.Last().Income["grant:urban_mobility"], Is.EqualTo(2_000_000_00));

            b.ReportProject("transit", 1_000_000_00);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Approved), "the grant expects 2 000 000 / 60 % spent");
            for (int m = 0; m < 37; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.ClawedBack));

            var b2 = new MunicipalBudget(new FixedFiscalRules(), Start);
            b2.ApplyForGrant("urban_mobility", 10_000, Start);
            now = Start;
            b2.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            b2.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            b2.ReportProject("transit", 3_400_000_00);
            for (int m = 0; m < 2; m++) b2.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true); // spent, then a month in which it could still be undone (#1786)
            Assert.That(b2.Grants.Single().Status, Is.EqualTo(GrantStatus.Completed));
            Assert.That(cash, Is.GreaterThan(0));
        }

        /// <summary>Issue #300: grants named tags no building ever reported, so every one was clawed back.</summary>
        [Test]
        public void BuildingWhatAGrantFundsMeetsIt()
        {
            var rules = new FixedFiscalRules();
            rules.GrantList.Add(new GrantRule { Id = "water_network", Name = "Water and sanitation fund", AmountCents = 3_000_000_00, CoFundingBp = 2500, DeadlineMonths = 48, Requires = "water" });
            var b = new MunicipalBudget(rules, Start);
            Assert.That(b.ApplyForGrant("urban_mobility", 10_000, Start), Is.Null);
            Assert.That(b.ApplyForGrant("water_network", 10_000, Start), Is.Null);
            long now = Start;
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Grant transit = b.Grants.Single(g => g.Rule.Id == "urban_mobility");
            Grant water = b.Grants.Single(g => g.Rule.Id == "water_network");
            Assert.That(transit.Status, Is.EqualTo(GrantStatus.Approved));
            Assert.That(water.Status, Is.EqualTo(GrantStatus.Approved));

            // Car parks, power lines and plain roads are not what either grant funds.
            b.ReportProject(5_000_000_00, ProjectTags.ForTransport(TransportFacilityKind.ParkingGarage));
            b.ReportProject(5_000_000_00, ProjectTags.ForUtility(UtilityLayer.PowerMediumVoltage));
            b.ReportProject(5_000_000_00, ProjectTags.ForRoad(false));
            Assert.That(transit.SpentCents, Is.Zero);
            Assert.That(water.SpentCents, Is.Zero);

            // A bus depot and tram track are transit; a treatment works and a main are water.
            b.ReportProject(2_000_000_00, ProjectTags.ForTransport(TransportFacilityKind.BusDepot));
            b.ReportProject(1_400_000_00, ProjectTags.ForRoad(true));
            b.ReportProject(3_000_000_00, ProjectTags.ForUtility(UtilityLayer.WaterSources));
            b.ReportProject(1_000_000_00, ProjectTags.ForUtility(UtilityLayer.WaterDistribution));
            for (int m = 0; m < 2; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true); // spent, then a month in which it could still be undone (#1786)
            Assert.That(transit.Status, Is.EqualTo(GrantStatus.Completed));
            Assert.That(water.Status, Is.EqualTo(GrantStatus.Completed));
            Assert.That(water.SpentCents, Is.EqualTo(4_000_000_00), "each cost counts once");

            for (int m = 0; m < 50; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Assert.That(b.Grants.Count(g => g.Status == GrantStatus.ClawedBack), Is.Zero, "nothing paid back");
        }

        /// <summary>Issue #1786: a project undone gives the money back, so the grant is not earned; and a grant won waits for years.</summary>
        [Test]
        public void AGrantIsForWhatStands()
        {
            var rules = new FixedFiscalRules();
            rules.GrantList.Add(new GrantRule { Id = "water_network", Name = "Water and sanitation fund", AmountCents = 3_000_000_00, CoFundingBp = 2500, DeadlineMonths = 48, Requires = "water", AgainAfterYears = 5 });
            var b = new MunicipalBudget(rules, Start);
            long now = Start;
            void Months(int n)
            {
                for (int m = 0; m < n; m++) b.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            }

            Assert.That(b.ApplyForGrant("water_network", 10_000, now), Is.Null);
            Months(2);
            Grant g = b.Grants.Single();

            // Built and undone within the minute: nothing counts, and nothing is kept.
            string[] mains = ProjectTags.ForUtility(UtilityLayer.WaterDistribution);
            b.ReportProject(4_000_000_00, mains);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Approved), "it may still be undone");
            b.Refund("refund:utilities", 4_000_000_00, mains);
            Assert.That(b.Current.Income["refund:utilities"], Is.EqualTo(4_000_000_00));
            Assert.That(g.SpentCents, Is.Zero);

            // Undone just after the month closed on it: the same.
            b.ReportProject(4_000_000_00, mains);
            Months(1);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Met));
            Assert.That(b.ApplyForGrant("water_network", 10_000, now), Is.Not.Null, "still open");
            b.Refund("refund:utilities", 1_000_000_00, ProjectTags.ForUtility(UtilityLayer.PowerMediumVoltage));
            Assert.That(g.SpentCents, Is.EqualTo(4_000_000_00), "a power line taken back is not the water grant's");
            b.Refund("refund:utilities", 1_000_000_00, mains);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Approved));
            Months(2);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Approved));

            // Built for good: kept, and not to be had again for five years.
            b.ReportProject(1_000_000_00, mains);
            Months(2);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Completed));
            b.Refund("refund:utilities", 4_000_000_00, mains);
            Assert.That(g.Status, Is.EqualTo(GrantStatus.Completed));
            Assert.That(b.ApplyForGrant("water_network", 10_000, now), Is.Not.Null);
            Assert.That(b.GrantAgainMs(rules.Grants.Single(r => r.Id == "water_network")), Is.EqualTo(g.DecisionMs + 5 * 365L * EconomyMath.MsPerDay));
            now = g.DecisionMs + 5 * 365L * EconomyMath.MsPerDay;
            Assert.That(b.ApplyForGrant("water_network", 10_000, now), Is.Null, "years later");
        }

        /// <summary>Issue #1786: what the partners' shares are worked out from: each month's works, where they are, what a grant covers, less what was undone.</summary>
        [Test]
        public void TheMonthsWorksAreKeptUntilItCloses()
        {
            var b = new MunicipalBudget(new FixedFiscalRules(), Start);
            b.AwardGrant(new GrantRule { Id = "state_roads", Name = "Roads", AmountCents = 700_00, CoFundingBp = 3_000, DeadlineMonths = 24, Requires = ProjectTags.Roads }, Start);
            b.ReportProject(600_00, new ProjectSite(null, 10, 20), ProjectTags.ForRoad(false));
            b.ReportProject(800_00, new ProjectSite(null, 30, 40), ProjectTags.ForRoad(false));
            b.ReportProject(500_00, ProjectTags.ForTransport(TransportFacilityKind.BusDepot));
            Assert.That(b.Works.Select(w => w.GrantedCents), Is.EqualTo(new long[] { 420_00, 280_00, 0 }), "70 % of the first 1 000");
            Assert.That(float.IsNaN(b.Works[2].X), Is.True);
            b.Refund("refund:roads", 400_00, ProjectTags.ForRoad(false));
            Assert.That((b.Works[1].Cents, b.Works[1].GrantedCents), Is.EqualTo((400_00L, 140_00L)), "off the last road built");

            using var bytes = new System.IO.MemoryStream();
            b.WriteStanding(new System.IO.BinaryWriter(bytes));
            bytes.Position = 0;
            var read = new MunicipalBudget(new FixedFiscalRules(), Start);
            read.ReadStanding(new System.IO.BinaryReader(bytes));
            Assert.That(read.Works, Is.EqualTo(b.Works));

            b.Refund("refund:roads", 1_000_00, ProjectTags.ForRoad(false));
            Assert.That(b.Works.Single().Tag, Is.EqualTo(ProjectTags.Transport));
            b.CloseMonth(Start + 31 * EconomyMath.MsPerDay, 10_000, _ => true);
            Assert.That(b.Works, Is.Empty);
            Assert.That(b.ClosedWorks.Single().Cents, Is.EqualTo(500_00));
        }

        [Test]
        public void TaxesAndTransfersReachTheBudget()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, 24 * 31 * 4);
            BudgetMonth m = w.Budget.History.Last();
            Assert.That(m.Income.ContainsKey("transfer:general_fund"));
            Assert.That(m.Income.ContainsKey("tax:property_residential"));
            Assert.That(m.Income.ContainsKey("fee:waste"));
            Assert.That(m.CurrentRevenue, Is.GreaterThan(0));
            Assert.That(w.Budget.DebtLimitCents, Is.GreaterThan(0));
        }

        [Test]
        public void StateTaxesLeaveOnlyTheMunicipalShare()
        {
            var rules = new FixedFiscalRules();
            rules.TaxList.Add(new TaxRate { Id = "vat", Name = "VAT", Base = TaxBase.Sales, RateBp = 2300, MinRateBp = 2300, MaxRateBp = 2300, SetByState = true, MunicipalShareBp = 0 });
            rules.TaxList.Add(new TaxRate { Id = "irs_share", Name = "IRS share", Base = TaxBase.IncomeTaxCollected, RateBp = 500, MaxRateBp = 500, MunicipalShareBp = 10_000 });
            var services = new EconomyServices { Households = new SyntheticHouseholds(300, new MapPoint(0, 0), 1000, 5), Sites = new VirtualSites() };
            var c = new FixedConnections();
            c.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-3000, 0) } });
            services.Connections = c;
            var w = new EconomyWorld(SmallCatalog(), rules, services, 5, Start);
            Assert.That(w.Budget.SetTaxRate("vat", 2000), Is.Not.Null, "the state sets VAT");
            RunHours(w, 24 * 31 * 6);
            Assert.That(w.Budget.History.Any(m => m.Income.ContainsKey("tax:vat")), Is.False, "none of the VAT reaches the municipality");
            Assert.That(w.Budget.History.Any(m => m.Income.ContainsKey("tax:irs_share")), "a share of the state's income tax does");
        }

        [Test]
        public void TheStatesTaxesNeedTheStatesPermission()
        {
            // Issue #329: state.taxes for a rate the state sets, finance.taxes for the municipality's.
            var rules = new FixedFiscalRules();
            rules.TaxList.Add(new TaxRate { Id = "vat", Name = "VAT", Base = TaxBase.Sales, RateBp = 2300, MinRateBp = 0, MaxRateBp = 10_000, SetByState = true });
            rules.TaxList.Add(new TaxRate { Id = "income", Name = "Local income tax", Base = TaxBase.Income, RateBp = 300, MaxRateBp = 800, MunicipalShareBp = 10_000 });
            Assert.That(MunicipalBudget.IsStateTax(rules, "vat"), Is.True);
            Assert.That(MunicipalBudget.IsStateTax(rules, "income"), Is.False);
            Assert.That(MunicipalBudget.IsStateTax(rules, "nothing"), Is.False);
            Assert.That(MunicipalBudget.IsStateTax(null, "vat"), Is.False, "no economy: no state taxes");
            Assert.That(MunicipalBudget.TaxPermission(rules, "vat"), Is.EqualTo(OpenSquare.Core.Politics.Permissions.StateTaxes));
            Assert.That(MunicipalBudget.TaxPermission(rules, "income"), Is.EqualTo(OpenSquare.Core.Politics.Permissions.FinanceTaxes));

            bool god = MunicipalBudget.GodMode;
            try
            {
                MunicipalBudget.GodMode = false;
                Assert.That(MunicipalBudget.PlayerSets(rules, "vat"), Is.False, "the state sets VAT");
                Assert.That(MunicipalBudget.PlayerSets(rules, "income"), Is.True);
                MunicipalBudget.GodMode = true;
                Assert.That(MunicipalBudget.PlayerSets(rules, "vat"), Is.True, "god mode: the player is the state");
            }
            finally
            {
                MunicipalBudget.GodMode = god;
            }

            // The rate the state chose reaches the budget the way a municipal one does.
            var b = new MunicipalBudget(rules, Start);
            b.SyncTaxRate("vat", 2100);
            Assert.That(b.TaxRateBp("vat"), Is.EqualTo(2100));
        }

        [Test]
        public void ASavedEconomyPlaysOnTheSame()
        {
            static byte[] Save(EconomyWorld world)
            {
                using var stream = new System.IO.MemoryStream();
                using (var w = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, true)) world.Write(w);
                return stream.ToArray();
            }

            GoodsCatalog catalog = SmallCatalog();
            EconomyWorld original = World(catalog, households: 300);
            RunHours(original, 24 * 45 + 7);
            byte[] saved = Save(original);

            // Load into a fresh economy whose services are the defaults: the stand-ins come back from the save.
            var loaded = new EconomyWorld(catalog, new FixedFiscalRules(), new EconomyServices(), original.Seed, 0);
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(saved))) loaded.Read(r);
            Assert.That(Save(loaded), Is.EqualTo(saved), "reading and writing again gives the same bytes");
            Assert.That(loaded.Services.Households, Is.TypeOf<SyntheticHouseholds>());

            RunHours(original, 24 * 70);
            RunHours(loaded, 24 * 70);
            Assert.That(Save(loaded), Is.EqualTo(Save(original)), "the loaded game goes on exactly like the original");
            Assert.That(original.ActiveFirms.Count(), Is.GreaterThan(0));
        }

        [Test]
        public void EachClosedMonthIsKeptInTheHistoryAndSaved()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, 24 * (31 + 28 + 31 + 30) + 5); // 1 January to 1 May: four months close
            Assert.That(w.History.Count, Is.EqualTo(4));
            int first = (int)GameCalendar.MonthNumber(Start);
            Assert.That(w.History.Select(m => m.Month), Is.EqualTo(new[] { first, first + 1, first + 2, first + 3 }));
            Assert.That(w.History.Max(m => m.Firms), Is.GreaterThan(0));
            Assert.That(w.History.Max(m => m.Employed + m.InCommuters), Is.GreaterThan(0));

            using var stream = new System.IO.MemoryStream();
            using (var writer = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, true)) w.Write(writer);
            var loaded = new EconomyWorld(SmallCatalog(), new FixedFiscalRules(), new EconomyServices(), w.Seed, 0);
            stream.Position = 0;
            using (var reader = new System.IO.BinaryReader(stream)) loaded.Read(reader);
            Assert.That(loaded.History.Select(m => (m.Month, m.Firms, m.Employed, m.InCommuters, m.Vacancies, m.Seekers, m.ImportCents, m.ExportCents)),
                Is.EqualTo(w.History.Select(m => (m.Month, m.Firms, m.Employed, m.InCommuters, m.Vacancies, m.Seekers, m.ImportCents, m.ExportCents))));
        }

        /// <summary>One worker who can be made to leave, as the people model reports deaths and moves.</summary>
        sealed class OneWorker : IHouseholdDirectory
        {
            public bool Hired;
            public int FirmId = -1;
            public bool Left;
            public int Population => Left ? 0 : 1;
            public void GetHouseholds(List<HouseholdView> into) { }
            public void GetJobSeekers(List<JobSeeker> into)
            {
                if (!Hired && !Left) into.Add(new JobSeeker { PersonId = 7, HouseholdId = 0, Skill = SkillLevel.Professional, Home = new MapPoint(0, 0) });
            }

            public void Credit(int householdId, long cents, MoneyReason reason) { }
            public bool TryDebit(int householdId, long cents, MoneyReason reason) => true;
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents)
            {
                Hired = firmId >= 0;
                FirmId = firmId;
            }

            public void TakeLeavers(List<JobLeaver> into)
            {
                if (Left && Hired)
                {
                    into.Add(new JobLeaver { PersonId = 7, FirmId = FirmId });
                    Hired = false;
                }
            }
        }

        [Test]
        public void JobsOfPeopleWhoLeaveAreFreed()
        {
            GoodsCatalog c = SmallCatalog();
            var people = new OneWorker();
            var w = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices { Households = people, Sites = new VirtualSites() }, 3, Start);
            ((VirtualSites)w.Services.Sites).TryFindSite("commercial", 0, 100, null, new MapPoint(100, 0), out FirmSite site);
            Firm office = w.Found(c.Industry("office"), site);
            RunHours(w, 25);
            Assert.That(office.Employees.Any(e => e.PersonId == 7), "hired on the first day");

            people.Left = true;
            RunHours(w, 24);
            Assert.That(office.Employees.Any(e => e.PersonId == 7), Is.False, "the job is free again the day after they left");
        }

        /// <summary>Professionals looking for work at given homes, hired by the economy.</summary>
        sealed class Seekers : IHouseholdDirectory
        {
            public readonly List<JobSeeker> All = new List<JobSeeker>();
            public readonly HashSet<long> Hired = new HashSet<long>();
            public int Population => All.Count;
            public void GetHouseholds(List<HouseholdView> into) { }
            public void GetJobSeekers(List<JobSeeker> into) => into.AddRange(All.Where(j => !Hired.Contains(j.PersonId)));
            public void Credit(int householdId, long cents, MoneyReason reason) { }
            public bool TryDebit(int householdId, long cents, MoneyReason reason) => true;
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents)
            {
                if (firmId >= 0) Hired.Add(personId);
                else Hired.Remove(personId);
            }

            public void TakeLeavers(List<JobLeaver> into) { }
        }

        /// <summary>Commutes as the stand-in's, but nobody gets out of the block at (0, 0): a quarter cut off from the roads. Counts the questions.</summary>
        sealed class CutOffBlock : ITravelTimes
        {
            public int Calls;
            public int CommuteSeconds(MapPoint from, MapPoint to)
            {
                Calls++;
                return from.Equals(new MapPoint(0, 0)) ? -1 : new StraightLineTravel().CommuteSeconds(from, to);
            }
        }

        /// <summary>
        /// Issue #441: a vacancy tries the nearest seekers first and stops at the
        /// first who can get there, and asks the travel times once per home and
        /// workplace a day. Thirty people next door live in a block cut off from
        /// the roads; five further away can come. The two hired are the nearest
        /// who can come (lowest person ids at equal distance), as before, but the
        /// day asks two questions rather than one per seeker tried per hire.
        /// </summary>
        [Test]
        public void HiringAsksAboutEachHomeOnceAndStopsAtTheFirstWhoCanCome()
        {
            GoodsCatalog c = SmallCatalog();
            var people = new Seekers();
            for (int k = 0; k < 30; k++) people.All.Add(new JobSeeker { PersonId = 100 + k, HouseholdId = k, Skill = SkillLevel.Professional, Home = new MapPoint(0, 0) });
            for (int k = 0; k < 5; k++) people.All.Add(new JobSeeker { PersonId = 200 + k, HouseholdId = 30 + k, Skill = SkillLevel.Professional, Home = new MapPoint(3000, 0) });
            var travel = new CutOffBlock();
            var w = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices { Households = people, Sites = new VirtualSites(), Travel = travel }, 3, Start);
            ((VirtualSites)w.Services.Sites).TryFindSite("commercial", 0, 100, null, new MapPoint(100, 0), out FirmSite site);
            Firm office = w.Found(c.Industry("office"), site);
            RunHours(w, 24); // a firm hires in its own hour of the day (#814)
            Assert.That(office.Employees.Select(e => e.PersonId), Is.EquivalentTo(new long[] { 200, 201 }), "the nearest two who can get there");
            Assert.That(travel.Calls, Is.EqualTo(2), "one question for the cut-off block, one for the block that can come");
            Assert.That(w.CommuteQueries, Is.EqualTo(2));
        }

        /// <summary>The cut-off quarter is now everything west of x = 500, home by home; answers one at a time or many at once.</summary>
        sealed class CutOffQuarter : ITravelTimes, ICommutesTo
        {
            public bool Many = true;
            public int Calls, Batches;
            static int Time(MapPoint from, MapPoint to) => from.X <= 500 ? -1 : new StraightLineTravel().CommuteSeconds(from, to);

            public int CommuteSeconds(MapPoint from, MapPoint to)
            {
                Calls++;
                return Time(from, to);
            }

            public void CommuteSecondsTo(MapPoint to, IReadOnlyList<MapPoint> froms, int maxSeconds, int[] seconds)
            {
                Batches++;
                for (int i = 0; i < froms.Count; i++) seconds[i] = Time(froms[i], to);
            }
        }

        /// <summary>
        /// Issue #550: a workplace refused by its nearest candidates asks about
        /// everyone in reach in one search backwards from it (after
        /// <see cref="EconomyWorld.BatchAfterRefusals"/> refusals), and hires
        /// exactly whom asking one by one hires.
        /// </summary>
        [Test]
        public void AWorkplaceRefusedByItsNeighboursAsksAboutEveryoneInOneSearch()
        {
            Firm Hire(CutOffQuarter travel, out EconomyWorld w)
            {
                GoodsCatalog c = SmallCatalog();
                var people = new Seekers();
                for (int k = 0; k < 20; k++) people.All.Add(new JobSeeker { PersonId = 100 + k, HouseholdId = k, Skill = SkillLevel.Professional, Home = new MapPoint(k * 20, 0) });
                for (int k = 0; k < 5; k++) people.All.Add(new JobSeeker { PersonId = 200 + k, HouseholdId = 30 + k, Skill = SkillLevel.Professional, Home = new MapPoint(3000 + k * 10, 0) });
                ITravelTimes asked = travel.Many ? travel : new OneByOne(travel);
                w = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices { Households = people, Sites = new VirtualSites(), Travel = asked }, 3, Start);
                ((VirtualSites)w.Services.Sites).TryFindSite("commercial", 0, 100, null, new MapPoint(100, 0), out FirmSite site);
                Firm office = w.Found(c.Industry("office"), site);
                RunHours(w, 24); // a firm hires in its own hour of the day (#814)
                return office;
            }

            var batched = new CutOffQuarter();
            Firm a = Hire(batched, out EconomyWorld wa);
            var single = new CutOffQuarter { Many = false };
            Firm b = Hire(single, out _);
            Assert.That(a.Employees.Select(e => e.PersonId), Is.EqualTo(b.Employees.Select(e => e.PersonId)), "the same people");
            Assert.That(a.Employees.Select(e => e.PersonId), Is.EquivalentTo(new long[] { 200, 201 }));
            Assert.That(batched.Batches, Is.EqualTo(1), "one search for the rest");
            Assert.That(batched.Calls, Is.EqualTo(EconomyWorld.BatchAfterRefusals), "the first refusals one by one");
            Assert.That(single.Calls, Is.EqualTo(22), "one by one: each home once, the twenty cut off and the two hired");
            Assert.That(wa.CommuteBatches, Is.EqualTo(1));
        }

        [Test]
        public void ASliceIsDueInTheHoursPassed()
        {
            const long Day = 1000 * EconomyWorld.Slices; // a midnight
            Assert.That(EconomyWorld.SliceDue(5, Day + 4, Day + 5), Is.True, "its own hour");
            Assert.That(EconomyWorld.SliceDue(6, Day + 4, Day + 5), Is.False, "not the next one's");
            Assert.That(EconomyWorld.SliceDue(4, Day + 4, Day + 5), Is.False, "nor the hour already done");
            Assert.That(EconomyWorld.SliceDue(0, Day - 1, Day), Is.True, "midnight");
            Assert.That(EconomyWorld.SliceDue(23, Day - 2, Day + 1), Is.True, "hours skipped over midnight count");
            Assert.That(EconomyWorld.SliceDue(1, Day - 2, Day + 1), Is.True);
            Assert.That(EconomyWorld.SliceDue(2, Day - 2, Day + 1), Is.False);
            Assert.That(Enumerable.Range(0, EconomyWorld.Slices).All(s => EconomyWorld.SliceDue(s, Day + 3, Day + 3 + EconomyWorld.Slices)), "a whole day: all of them");
            Assert.That(EconomyWorld.SliceDue(3, Day + 3, Day + 3), Is.False, "no hour passed");
            Assert.That(EconomyWorld.SliceDue(5, -30, -19), Is.True, "before the calendar's start too");
        }

        /// <summary>
        /// Issue #814: the day's hiring is spread over its hours. Each firm hires
        /// in its own slice's hour (its id modulo <see cref="EconomyWorld.Slices"/>),
        /// as it produces, so no hour asks every commute of the town; a step that
        /// skips hours catches up the slices it passed.
        /// </summary>
        [Test]
        public void EachFirmHiresInItsOwnHourOfTheDay()
        {
            GoodsCatalog c = SmallCatalog();
            EconomyWorld NewWorld(out Firm[] firms)
            {
                var people = new Seekers();
                for (int k = 0; k < 20; k++) people.All.Add(new JobSeeker { PersonId = 100 + k, HouseholdId = k, Skill = SkillLevel.Professional, Home = new MapPoint(500 + k, 0) });
                var w = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices { Households = people, Sites = new VirtualSites() }, 3, Start);
                firms = new Firm[3];
                for (int i = 0; i < firms.Length; i++)
                {
                    ((VirtualSites)w.Services.Sites).TryFindSite("commercial", 0, 100, null, new MapPoint(100 * i, 0), out FirmSite site);
                    firms[i] = w.Found(c.Industry("office"), site);
                }

                return w;
            }

            EconomyWorld hourly = NewWorld(out Firm[] f);
            Assert.That(f.Select(x => x.Id % EconomyWorld.Slices), Is.EqualTo(new[] { 0, 1, 2 }));
            RunHours(hourly, 1); // 01:00
            Assert.That(f.Select(x => x.Employees.Count), Is.EqualTo(new[] { 0, 2, 0 }), "only the 01:00 firm hires at 01:00");
            Assert.That(hourly.Labour[(int)SkillLevel.Professional].Vacancies, Is.EqualTo(4), "the posts of the firms still to hire are open");
            RunHours(hourly, 1); // 02:00
            Assert.That(f.Select(x => x.Employees.Count), Is.EqualTo(new[] { 0, 2, 2 }));
            RunHours(hourly, 22); // midnight
            Assert.That(f.Select(x => x.Employees.Count), Is.EqualTo(new[] { 2, 2, 2 }), "the midnight firm at midnight");
            Assert.That(hourly.Labour[(int)SkillLevel.Professional].Vacancies, Is.EqualTo(0));

            EconomyWorld jump = NewWorld(out Firm[] g);
            jump.Step(Start + 30 * Hour);
            Assert.That(g.Select(x => x.Employees.Count), Is.EqualTo(new[] { 2, 2, 2 }), "a step over a whole day hires for every slice");
        }

        /// <summary>Hides <see cref="ICommutesTo"/>: one question at a time.</summary>
        sealed class OneByOne : ITravelTimes
        {
            readonly ITravelTimes m_Inner;
            public OneByOne(ITravelTimes inner) => m_Inner = inner;
            public int CommuteSeconds(MapPoint from, MapPoint to) => m_Inner.CommuteSeconds(from, to);
        }

        /// <summary>Issue #557: several people leaving one firm on one day all leave it, and nobody else does.</summary>
        [Test]
        public void SeveralLeaversOfOneFirmAllLeave()
        {
            GoodsCatalog c = SmallCatalog();
            var people = new Seekers();
            for (int k = 0; k < 6; k++) people.All.Add(new JobSeeker { PersonId = 300 + k, HouseholdId = k, Skill = SkillLevel.Professional, Home = new MapPoint(500, 0) });
            var leavers = new Leaving(people);
            var w = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices { Households = leavers, Sites = new VirtualSites() }, 3, Start);
            var sites = (VirtualSites)w.Services.Sites;
            sites.TryFindSite("commercial", 0, 100, null, new MapPoint(100, 0), out FirmSite first);
            Firm a = w.Found(c.Industry("office"), first);
            sites.TryFindSite("commercial", 0, 100, null, new MapPoint(200, 0), out FirmSite second);
            Firm b = w.Found(c.Industry("office"), second);
            RunHours(w, 24); // each firm hires in its own hour of the day (#814)
            Assert.That(a.Employees.Count + b.Employees.Count, Is.EqualTo(4), "two each");
            long[] left = a.Employees.Select(e => e.PersonId).ToArray();
            long stays = b.Employees[0].PersonId;
            foreach (long id in left) leavers.Leave(id, a.Id);
            leavers.Leave(stays, a.Id); // a stale report: they work at the other firm
            RunHours(w, 24);
            Assert.That(a.Employees.Select(e => e.PersonId), Has.No.Member(left[0]).And.No.Member(left[1]), "both left the first firm");
            Assert.That(b.Employees.Select(e => e.PersonId), Has.Member(stays), "a report for another firm moves nobody");
        }

        /// <summary><see cref="Seekers"/> that also report leavers.</summary>
        sealed class Leaving : IHouseholdDirectory
        {
            readonly Seekers m_People;
            readonly List<JobLeaver> m_Left = new List<JobLeaver>();
            public Leaving(Seekers people) => m_People = people;

            /// <summary>Reports the person left their job at <paramref name="firmId"/> (they leave town, so they look for no other).</summary>
            public void Leave(long personId, int firmId) => m_Left.Add(new JobLeaver { PersonId = personId, FirmId = firmId });

            public int Population => m_People.Population;
            public void GetHouseholds(List<HouseholdView> into) => m_People.GetHouseholds(into);
            public void GetJobSeekers(List<JobSeeker> into) => m_People.GetJobSeekers(into);

            public void Credit(int householdId, long cents, MoneyReason reason) { }
            public bool TryDebit(int householdId, long cents, MoneyReason reason) => true;
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents) => m_People.SetEmployment(personId, firmId, workplace, monthlyWageCents);
            public void TakeLeavers(List<JobLeaver> into)
            {
                into.AddRange(m_Left); // they stay counted as hired here, so they look for no other job
                m_Left.Clear();
            }
        }

        [Test]
        public void UnlimitedMoneyNeverRunsOut()
        {
            var b = new MunicipalBudget(new FixedFiscalRules { StartingCashCents = 0 }, Start) { UnlimitedMoney = true };
            b.Pay("construction:roads", 1_000_000_000_00);
            Assert.That(b.BalanceCents, Is.EqualTo(0));
            Assert.That(b.CanAfford(long.MaxValue));
            Assert.That(b.Current.Expenses["construction:roads"], Is.EqualTo(1_000_000_000_00), "still shown in the ledger");
        }

        [Test]
        public void FreightTakesTheTripTime()
        {
            var f = new DirectFreight();
            f.Dispatch(new Shipment { Id = 1, From = new MapPoint(0, 0), To = new MapPoint(10_000, 0), Mode = TransportMode.Road, DispatchedMs = 0 });
            var done = new List<long>();
            f.CollectDelivered(DirectFreight.LoadingMs, done);
            Assert.That(done, Is.Empty);
            f.CollectDelivered(2 * EconomyMath.MsPerHour, done);
            Assert.That(done, Is.EqualTo(new[] { 1L }));
        }

        [Test]
        public void NoResourceNoQuarry()
        {
            var sites = new VirtualSites();
            Assert.That(sites.TryFindSite("industrial", 2, 100, "aggregates", new MapPoint(0, 0), out _), Is.False);
            sites.Resources.Add("aggregates");
            Assert.That(sites.TryFindSite("industrial", 2, 100, "aggregates", new MapPoint(0, 0), out _), Is.True);
        }

        // ---------- Trade, closures and the forecast (issues #748, #749, #667) ----------

        /// <summary>Four months and a few hours from 1 January: April has just closed.</summary>
        const long FourMonths = 24 * (31 + 28 + 31 + 30) + 5;

        static EconomyWorld Reloaded(EconomyWorld w)
        {
            using var stream = new System.IO.MemoryStream();
            using (var writer = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, true)) w.Write(writer);
            var loaded = new EconomyWorld(SmallCatalog(), new FixedFiscalRules(), new EconomyServices(), w.Seed, 0);
            stream.Position = 0;
            using (var reader = new System.IO.BinaryReader(stream)) loaded.Read(reader);
            return loaded;
        }

        [Test]
        public void TradeIsCountedByGoodInMoneyAndSaved()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, FourMonths);
            List<TradeLine> lines = EconomyWorld.TradeLines(w.GoodsLastMonth);
            Assert.That(lines.Sum(l => l.ImportCents), Is.GreaterThan(0), "a young town buys outside");
            Assert.That(lines.Select(l => l.ImportCents + l.ExportCents), Is.Ordered.Descending);
            foreach (TradeLine l in lines)
            {
                Assert.That(l.ImportCents, Is.LessThanOrEqualTo(w.GoodsLastMonth[l.Good].ImportValueCents), "shortages are no imports");
                Assert.That(l.BalanceCents, Is.EqualTo(l.ExportCents - l.ImportCents));
                if (l.ExportedMu > 0) Assert.That(l.ExportCents, Is.GreaterThan(0));
            }

            EconomyWorld loaded = Reloaded(w);
            Assert.That(EconomyWorld.TradeLines(loaded.GoodsLastMonth), Is.EqualTo(lines));
            Assert.That(EconomyWorld.TradeLines(loaded.GoodsThisMonth), Is.EqualTo(EconomyWorld.TradeLines(w.GoodsThisMonth)));
        }

        /// <summary>No power, water or broadband anywhere, once switched on.</summary>
        sealed class AllCut : ISiteServices
        {
            public bool Cut;
            public bool TryGetServices(int siteId, out SiteServices services)
            {
                services = Cut ? default : SiteServices.All;
                return true;
            }
        }

        [Test]
        public void TheReasonOfAClosureFollowsTheReview()
        {
            Assert.That(EconomyWorld.ClosureReasonFor(0, 4, 0, 100), Is.EqualTo(ClosureReason.NoStaff));
            Assert.That(EconomyWorld.ClosureReasonFor(3, 4, 5, -100), Is.EqualTo(ClosureReason.NoSales));
            Assert.That(EconomyWorld.ClosureReasonFor(3, 0, 3, -100), Is.EqualTo(ClosureReason.Losses));
            Assert.That(EconomyWorld.ClosureReasonFor(3, 0, 1, -100), Is.EqualTo(ClosureReason.Debts));
        }

        [Test]
        public void ClosuresAreKeptForAYearWithTheirReasonsAndSaved()
        {
            EconomyWorld w = World(SmallCatalog());
            var cut = new AllCut();
            w.Services.Utilities = cut;
            RunHours(w, FourMonths);
            cut.Cut = true;
            RunHours(w, 24 * 200);
            Assert.That(w.Closures, Is.Not.Empty, "shops without power sell nothing and close");
            Assert.That(w.Closures.Count, Is.EqualTo(w.Closed), "every closure of the first year is kept");
            foreach (FirmClosure c in w.Closures) Assert.That(w.Catalog.Industry(c.IndustryId), Is.Not.Null);

            Assert.That(Reloaded(w).Closures.Select(c => (c.Month, c.FirmId, c.IndustryId, c.Reason, c.Position, c.Workers, c.CashCents, c.LastMonth)),
                Is.EqualTo(w.Closures.Select(c => (c.Month, c.FirmId, c.IndustryId, c.Reason, c.Position, c.Workers, c.CashCents, c.LastMonth))));

            RunHours(w, 24 * 500);
            int oldest = (int)GameCalendar.MonthNumber(w.NowMs) - EconomyWorld.ClosureMonths;
            Assert.That(w.Closures.All(c => c.Month >= oldest), "older ones are forgotten");
        }

        [Test]
        public void TheForecastPaysUpkeepAndLoansAsTheBudgetWill()
        {
            EconomyWorld w = World(SmallCatalog());
            Assert.That(w.Budget.Forecast(w.Services.Households.Population, 0), Is.Null, "no month has closed");
            RunHours(w, FourMonths);
            Assert.That(w.Budget.TakeLoan(1_000_000_00, 1, w.NowMs), Is.Null);
            w.Budget.SetRecurring("services.test", "Test", 70_000_00);

            BudgetForecast f = w.Budget.Forecast(w.Services.Households.Population, 0);
            Assert.That(f.Months.Count, Is.EqualTo(BudgetForecast.Length));
            Assert.That(f.Months[0].Month, Is.EqualTo(5), "the month now running");
            Assert.That(f.Months[11].Month, Is.EqualTo(4));
            Assert.That(f.Months[11].Year, Is.EqualTo(f.Months[0].Year + 1));

            RunHours(w, 24 * 31); // May closes
            BudgetMonth may = w.Budget.History[w.Budget.History.Count - 1];
            long loans = may.Expenses.Where(e => e.Key.StartsWith("interest:") || e.Key.StartsWith("principal:")).Sum(e => e.Value);
            Assert.That(f.Months[0].LoanCents, Is.EqualTo(loans));
            Assert.That(f.Months[0].UpkeepCents, Is.EqualTo(may.Expenses.Where(e => e.Key.StartsWith("upkeep:")).Sum(e => e.Value)));
            Assert.That(f.Months[11].LoanCents, Is.GreaterThan(0), "a one-year loan is still being paid in the twelfth month");
        }

        [Test]
        public void TheForecastNamesTheMonthTheMoneyRunsOut()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, FourMonths);
            Assert.That(w.Budget.Forecast(400, 0).RunsOut, Is.EqualTo(-1), "no costs, so the money lasts");

            // Costs that take about a third of the balance a month beyond the income.
            long income = w.Budget.Forecast(400, 0).Months[1].IncomeCents;
            w.Budget.SetRecurring("services.test", "Test", income + w.Budget.BalanceCents * 10 / 35);
            BudgetForecast f = w.Budget.Forecast(400, 0);
            Assert.That(f.RunsOut, Is.InRange(1, 5));
            Assert.That(f.Months[f.RunsOut].ClosingBalanceCents, Is.LessThan(0));
            Assert.That(f.Months.Take(f.RunsOut).All(m => m.ClosingBalanceCents >= 0));
            Assert.That(f.Months[11].OverdraftCents, Is.GreaterThan(0));

            w.Budget.UnlimitedMoney = true;
            Assert.That(w.Budget.Forecast(400, 0).RunsOut, Is.EqualTo(-1));
        }

        [Test]
        public void TheForecastFollowsTodaysRatesAndGrowthAndSurvivesASave()
        {
            EconomyWorld w = World(SmallCatalog());
            RunHours(w, FourMonths);
            long before = w.Budget.Forecast(400, 0).Months[1].IncomeCents;
            long raised = w.Budget.History[w.Budget.History.Count - 1].Income["tax:income"];
            Assert.That(raised, Is.GreaterThan(0));
            Assert.That(w.Budget.SetTaxRate("income", 600), Is.Null);
            Assert.That(w.Budget.Forecast(400, 0).Months[1].IncomeCents, Is.EqualTo(before + raised), "twice the rate, twice that tax");
            Assert.That(w.Budget.Forecast(400, 100).Months[11].IncomeCents, Is.GreaterThan(w.Budget.Forecast(400, 0).Months[11].IncomeCents));
            Assert.That(Reloaded(w).Budget.Forecast(400, 0).Months[1].IncomeCents, Is.EqualTo(before + raised), "the rates the month closed at are saved");
        }

        [Test]
        public void ForecastGrowthFollowsJobsWithinBounds()
        {
            EconomyMonth M(int jobs) => new EconomyMonth { Employed = jobs };
            Assert.That(BudgetForecast.GrowthFrom(new[] { M(100), M(200) }), Is.EqualTo(0), "too little to go by");
            Assert.That(BudgetForecast.GrowthFrom(new[] { M(1000), M(1010), M(1020) }), Is.EqualTo(100));
            Assert.That(BudgetForecast.GrowthFrom(new[] { M(10), M(100), M(1000) }), Is.EqualTo(BudgetForecast.MaxGrowthBp));
            Assert.That(BudgetForecast.GrowthFrom(new[] { M(1000), M(500), M(100) }), Is.EqualTo(-BudgetForecast.MaxGrowthBp));
            Assert.That(BudgetForecast.GrowthFrom(new[] { M(0), M(5), M(10) }), Is.EqualTo(0));
        }

        [Test]
        public void AQuarryOpensSoonOnADepositReadyForIt()
        {
            // #619: nobody in a small town buys gravel, so no import signals a quarry; a permitted deposit
            // with empty premises over it (here: sites that reach aggregates) does.
            // A founding is a draw each month, so one town may miss it: most of twenty must not.
            EconomyWorld Run(bool deposit, int readyBp, uint seed)
            {
                GoodsCatalog c = SmallCatalog();
                c.Add(new GoodDef { Id = "aggregates", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 15_00 });
                var quarry = new IndustryDef { Id = "quarry", Resource = "aggregates", PollutionClass = 2, SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                quarry.Outputs.Add(new GoodRate(c.Goods.Count - 1, 30_000));
                c.Add(quarry);
                EconomyWorld w = World(c, seed: seed);
                w.Tuning.ReadyDepositFoundingBp = readyBp;
                if (deposit) ((VirtualSites)w.Services.Sites).Resources.Add("aggregates");
                RunHours(w, 24 * 92);
                return w;
            }

            int Towns(bool deposit) => Enumerable.Range(1, 20).Count(seed => Run(deposit, 5000, (uint)seed).ActiveFirms.Any(f => f.Industry.Id == "quarry"));
            Assert.That(Towns(deposit: true), Is.GreaterThanOrEqualTo(11), "a quarry within a quarter in most towns");
            Assert.That(Towns(deposit: false), Is.EqualTo(0), "none without a deposit");
        }

        [Test]
        public void UnlimitedResourcesLetAQuarryOpenAnywhere()
        {
            GoodsCatalog c = SmallCatalog();
            c.Add(new GoodDef { Id = "aggregates", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 15_00 });
            var quarry = new IndustryDef { Id = "quarry", Resource = "aggregates", PollutionClass = 2, SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            quarry.Outputs.Add(new GoodRate(3, 30_000));
            c.Add(quarry);
            EconomyWorld w = World(c);

            Assert.That(w.UnlimitedResources, Is.False, "off unless the game chose the cheat");
            Assert.That(w.ResourceNeeded(quarry), Is.EqualTo("aggregates"));
            Assert.That(w.Services.Sites.TryFindSite(quarry.LandUse, quarry.PollutionClass, 100, w.ResourceNeeded(quarry), new MapPoint(0, 0), out _), Is.False, "no deposit on the map");

            w.UnlimitedResources = true;
            Assert.That(w.ResourceNeeded(quarry), Is.Null);
            Assert.That(w.ResourceNeeded(c.Industry("farm")), Is.Null, "industries without a resource are unchanged");
            Assert.That(w.Services.Sites.TryFindSite(quarry.LandUse, quarry.PollutionClass, 100, w.ResourceNeeded(quarry), new MapPoint(0, 0), out _), Is.True);
        }

        [Test]
        public void TheNoDebtLimitCheatLetsLoansPassTheLimitAndTheMoneyGrantCreditsTheBudget()
        {
            // Issue #894.
            var prior = OpenSquare.Core.Setup.GameSetup.Current;
            try
            {
                OpenSquare.Core.Setup.GameSetup.Current = new OpenSquare.Core.Setup.GameSetup();
                var rules = new FixedFiscalRules { StartingCashCents = 1_000_000_00 };
                var b = new MunicipalBudget(rules, Start) { MinimumDebtLimitCents = 2_000_000_00 };
                Assert.That(b.TakeLoan(3_000_000_00, 10, Start), Is.Not.Null, "over the limit without the cheat");

                OpenSquare.Core.Setup.GameSetup.Current.Cheats = OpenSquare.Core.Setup.Cheats.NoDebtLimit;
                Assert.That(b.TakeLoan(3_000_000_00, 10, Start), Is.Null, "the cheat lifts the limit");
                Assert.That(b.DebtCents, Is.EqualTo(3_000_000_00));

                long before = b.BalanceCents;
                b.Grant(500_00);
                Assert.That(b.BalanceCents, Is.EqualTo(before + 500_00));
                b.Grant(-1);
                Assert.That(b.BalanceCents, Is.EqualTo(before + 500_00), "a grant is never negative");
            }
            finally
            {
                OpenSquare.Core.Setup.GameSetup.Current = prior;
            }
        }
    }
}
