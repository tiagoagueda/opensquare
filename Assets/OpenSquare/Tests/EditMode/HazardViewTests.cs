using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>What is shown of dangerous goods (#1363): the lines round them, which are where the checks say, and what the cards and the console say.</summary>
    public class HazardViewTests
    {
        [SetUp]
        public void SetUp()
        {
            FreightFixtures.ResetRules();
            FreightPlaceRules.Set(FreightFixtures.AllKinds());
        }

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static HazardSite Site(float x, float z, uint classes, HazardSiteKind kind = HazardSiteKind.Other, long id = 0, long terminal = 0, TankProduct product = TankProduct.None, float turn = 0f) => new HazardSite
        {
            Id = id, Kind = kind, Terminal = terminal, Classes = classes, Product = product,
            Footprint = new Rect2(new float2(x, z), new float2(math.sin(turn), math.cos(turn)), new float2(5f, 10f)),
        };

        static readonly uint Liquid = UnClassSet.Of(UnClass.C3), Gas = UnClassSet.Of(UnClass.C21), Bangs = UnClassSet.Of(UnClass.C11);

        // ---- the lines ------------------------------------------------------------------

        [Test]
        public void TheLinesAreWhereABuildingIsJudged()
        {
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            Assert.That(zone.Preferred, Is.GreaterThan(zone.Hard));
            var sites = new[] { Site(30f, -20f, Liquid, turn: 0.4f) };
            List<HazardRingPiece> pieces = HazardRings.Pieces(sites);
            Assert.That(pieces.Any(p => p.Limit) && pieces.Any(p => !p.Limit), Is.True, "one line for each");
            foreach (HazardRingPiece p in pieces)
            {
                float metres = p.Limit ? zone.Hard : zone.Preferred;
                Assert.That(HazardZones.Distance(sites[0].Footprint, p.A), Is.EqualTo(metres).Within(0.01f));
                Assert.That(math.distance(p.A, p.B), Is.LessThanOrEqualTo(Math.Max(HazardRings.PieceLength, metres * 0.3f) + 0.01f), "short enough to lie on the ground");
                // A shed with its nearest corner a step inside the line, and one a step outside.
                float2 middle = (p.A + p.B) / 2f;
                float2 outwards = math.normalize(new float2(p.B.y - p.A.y, p.A.x - p.B.x));
                Assert.That(Judged(middle - outwards * 0.4f, sites), Is.EqualTo(p.Limit ? LimitVerdict.Refuse : LimitVerdict.Warn), $"inside {middle}");
                Assert.That(Judged(middle + outwards * 0.4f, sites), Is.EqualTo(p.Limit ? LimitVerdict.Warn : LimitVerdict.Ok), $"outside {middle}");
            }
        }

        static LimitVerdict Judged(float2 at, IReadOnlyList<HazardSite> sites) => HazardZones.Building(new Rect2(at, new float2(0f, 1f), new float2(0.01f, 0.01f)), sites).Verdict;

        [Test]
        public void TheLineRunsAllTheWayRound()
        {
            List<HazardRingPiece> pieces = HazardRings.Pieces(new[] { Site(0f, 0f, Gas) });
            foreach (bool limit in new[] { false, true })
            {
                List<HazardRingPiece> line = pieces.Where(p => p.Limit == limit).ToList();
                for (int i = 0; i < line.Count; i++) Assert.That(math.distance(line[i].B, line[(i + 1) % line.Count].A), Is.LessThan(0.01f), $"{limit} {i}");
            }
        }

        [Test]
        public void ZonesThatMeetHaveOneLineRoundThem()
        {
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            var sites = new[] { Site(0f, 0f, Gas), Site(14f, 0f, Liquid), Site(300f, 0f, Liquid) };
            List<HazardRingPiece> pieces = HazardRings.Pieces(sites);
            foreach (HazardRingPiece p in pieces)
            {
                float2 middle = (p.A + p.B) / 2f;
                float nearest = sites.Min(s => HazardZones.Distance(s.Footprint, middle));
                Assert.That(nearest, Is.EqualTo(p.Limit ? zone.Hard : zone.Preferred).Within(0.35f), $"{middle}: none runs through another's zone");
            }

            Assert.That(pieces.Any(p => p.A.x > 250f), Is.True, "the one far off has its own");
            // Two on the same ground draw it once.
            Assert.That(HazardRings.Pieces(new[] { Site(0f, 0f, Gas), Site(0f, 0f, Gas) }).Count, Is.EqualTo(HazardRings.Pieces(new[] { Site(0f, 0f, Gas) }).Count));
        }

        [Test]
        public void SitesWithoutDangerHaveNoLines()
        {
            Assert.That(HazardRings.Pieces(new[] { Site(0f, 0f, 0) }), Is.Empty);
            Assert.That(HazardRings.Pieces(null), Is.Empty);
            Assert.That(HazardRings.Pieces(new List<HazardSite>()), Is.Empty);
        }

        [Test]
        public void TheLinesForAPartInHandAreItsOwnDistances()
        {
            HazardSite tank = Site(0f, 0f, Liquid, HazardSiteKind.Tank, 7, 3, TankProduct.Oil);
            HazardSite rack = Site(0f, 0f, Liquid, HazardSiteKind.Rack, 0, 3, TankProduct.Oil);
            Assert.That(HazardRings.MetresOf(tank, rack), Is.EqualTo((0f, 0f)), "a rack stands beside its own tank");
            Assert.That(HazardRings.Pieces(new[] { tank }, rack), Is.Empty);
            rack.Terminal = 4;
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            Assert.That(HazardRings.MetresOf(tank, rack), Is.EqualTo((zone.Preferred, zone.Hard)), "another terminal's does not");

            // Explosives keep 24 m from what burns, preferred and limit alike: one line, the limit's.
            HazardSite bangs = Site(0f, 0f, Bangs);
            Assert.That(HazardRings.MetresOf(tank, bangs), Is.EqualTo((24f, 24f)));
            Assert.That(HazardRings.Pieces(new[] { tank }, bangs).All(p => p.Limit), Is.True);
            Assert.That(HazardRings.MetresOf(tank, Site(0f, 0f, 0)), Is.EqualTo((zone.Preferred, zone.Hard)), "goods of no class keep clear too");
            Assert.That(HazardRings.MetresOf(tank, Site(0f, 0f, Liquid, id: 7)), Is.EqualTo((0f, 0f)), "none round itself while its end is dragged");
        }

        [Test]
        public void TheLinesAreKeptUntilTheyChange()
        {
            var sites = new[] { Site(0f, 0f, Liquid, id: 1), Site(40f, 0f, 0, id: 2) };
            ulong mark = HazardRings.MarkOf(sites);
            Assert.That(HazardRings.MarkOf(new[] { Site(0f, 0f, Liquid, id: 1), Site(60f, 0f, 0, id: 2) }), Is.EqualTo(mark), "what has no lines does not matter");
            Assert.That(HazardRings.MarkOf(new[] { Site(1f, 0f, Liquid, id: 1), sites[1] }), Is.Not.EqualTo(mark), "it moved");
            Assert.That(HazardRings.MarkOf(new[] { Site(0f, 0f, Gas, id: 1), sites[1] }), Is.Not.EqualTo(mark), "it holds something else");
            Assert.That(HazardRings.MarkOf(sites, Site(0f, 0f, Bangs)), Is.Not.EqualTo(mark), "something is in hand");
            Assert.That(HazardRings.MarkOf(sites, Site(0f, 0f, Bangs)), Is.EqualTo(HazardRings.MarkOf(sites, Site(90f, 5f, Bangs))), "wherever it is");
        }

        // ---- the classes ----------------------------------------------------------------

        [Test]
        public void EveryClassHasANameAndAPlacardOfItsOwn()
        {
            List<UnClass> all = HazardFacts.In(uint.MaxValue);
            Assert.That(all.Count, Is.EqualTo((int)UnClass.C9));
            Assert.That(all.Select(HazardFacts.ClassName), Is.Unique.And.All.Not.Empty);
            Assert.That(all.Select(FreightGlyphs.Of), Is.Unique.And.All.Not.Empty);
            Assert.That(HazardFacts.ClassName(UnClass.None), Is.Empty);
            Assert.That(FreightGlyphs.Of(UnClass.None), Is.Empty);
            Assert.That(HazardFacts.In(0), Is.Empty);
        }

        [Test]
        public void APlacardNamesItsGoodsAndItsDistances()
        {
            string text = HazardFacts.Placard(UnClass.C3, FreightFixtures.Goods.Goods);
            Assert.That(text, Does.StartWith("Class 3: flammable liquids"));
            Assert.That(text, Does.Contain("Fuel (UN 1203)").And.Contain("Crude oil (UN 1267)"));
            Assert.That(text, Does.Not.Contain("Natural gas"));
            Assert.That(text, Does.Contain("24 m from goods of class 1.1, 1.2, 1.3, 1.5"));
            Assert.That(HazardFacts.Placard(UnClass.C9, null), Is.EqualTo("Class 9: other dangerous goods"), "nothing keeps far from it");
            Assert.That(HazardFacts.Distances(), Does.Contain("15 m").And.Contain("7.6 m"));
        }

        // ---- racks and tanks ------------------------------------------------------------

        [Test]
        public void ARackSaysWhatItIsForAndTurnsTheOthersAway()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            TerminalPlace oil = FreightFixtures.Place(LoadingPlaceKind.TankRack, 4, product: TankProduct.Oil), food = FreightFixtures.Place(LoadingPlaceKind.TankRack, 1, product: TankProduct.Food);
            Assert.That(HazardFacts.TakenBy(oil, goods).Select(g => g.Id), Is.EquivalentTo(new[] { "crude_oil", "fuel" }));
            string text = HazardFacts.Takes(oil, goods);
            Assert.That(text, Does.StartWith("For oil and fuel\n4 wagons at once\nUp to "));
            Assert.That(text, Does.EndWith("Takes: Crude oil, Fuel"));
            string not = HazardFacts.Refused(oil, goods).Single().text;
            Assert.That(not, Does.Contain("Milk").And.Contain("Chemicals").And.Contain("Natural gas"));
            Assert.That(not, Does.Not.Contain("Fuel"));
            Assert.That(HazardFacts.TakenBy(food, goods).Select(g => g.Id), Has.Member("milk"));
            Assert.That(HazardFacts.TakenBy(food, goods).Any(g => g.IsDangerous), Is.False);
            TerminalPlace gas = FreightFixtures.Place(LoadingPlaceKind.GasRack, 1, product: TankProduct.Gas);
            Assert.That(HazardFacts.TakenBy(gas, goods).Select(g => g.Id), Is.EqualTo(new[] { "natural_gas" }));
        }

        [Test]
        public void ATankSaysWhatLiesThere()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            TerminalStore tank = FreightFixtures.Store(FreightStorageKind.Tank, 850, product: TankProduct.Oil);
            var stock = new TerminalStock();
            stock.AddStock(5, StockClass.Oil, "fuel", 240_000);
            stock.AddStock(5, StockClass.Bulk, "clay", 30_000);
            stock.AddStock(6, StockClass.Oil, "crude_oil", 90_000);
            List<(GoodDef good, long kg)> there = HazardFacts.LyingAt(5, stock, goods);
            Assert.That(there.Select(l => (l.good.Id, l.kg)), Is.EquivalentTo(new[] { ("fuel", 240_000L), ("clay", 30_000L) }), "this terminal's");
            string text = HazardFacts.Takes(tank, goods, there);
            Assert.That(text, Does.Contain("Room for 850 t").And.Contain("At the terminal now: Fuel: 240 t"));
            Assert.That(text, Does.Not.Contain("Clay"));
            Assert.That(HazardFacts.Takes(tank, goods, null), Does.Not.Contain("now"));
        }

        [Test]
        public void EveryProductHasANameAndAPicture()
        {
            var products = new[] { TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food, TankProduct.Gas };
            Assert.That(products.Select(HazardFacts.Product), Is.Unique.And.All.Not.Empty);
            Assert.That(products.Select(HazardFacts.GlyphOf), Is.Unique.And.All.Not.Empty);
        }

        // ---- the marks ------------------------------------------------------------------

        [Test]
        public void WithoutAMarkItSaysWhatItTurnsAwayAndWhy()
        {
            GoodDef paint = FreightFixtures.Made("paint", CargoClass.General, UnClass.C3, boxed: true), fish = FreightFixtures.Made("fish", CargoClass.Refrigerated, boxed: true);
            GoodDef paper = FreightFixtures.Made("paper", CargoClass.General, boxed: true), powder = FreightFixtures.Made("powder", CargoClass.Bulk, UnClass.C51);
            var goods = new[] { paint, fish, paper, powder };

            TerminalPlace bare = FreightFixtures.Place(LoadingPlaceKind.ContainerPad), full = FreightFixtures.Place(LoadingPlaceKind.ContainerPad, 1, PlaceFlags.DangerousGoods | PlaceFlags.Reefer);
            Assert.That(HazardFacts.TakenBy(bare, goods), Is.EqualTo(new[] { paper }));
            List<(string glyph, string text)> refused = HazardFacts.Refused(bare, goods);
            Assert.That(refused.Select(r => r.glyph), Is.EqualTo(new[] { "os-freight-dangerous", "os-freight-reefer" }));
            Assert.That(refused[0].text, Does.Contain("does not have the mark").And.EndsWith("paint"));
            Assert.That(refused[1].text, Does.EndWith("fish"));
            Assert.That(HazardFacts.TakenBy(full, goods), Is.EqualTo(new[] { paint, fish, paper }));
            Assert.That(HazardFacts.Refused(full, goods), Is.Empty);

            // The same for the stack behind it.
            TerminalStore stack = FreightFixtures.Store(FreightStorageKind.ContainerStack, 100), marked = FreightFixtures.Store(FreightStorageKind.ContainerStack, 100, PlaceFlags.DangerousGoods);
            Assert.That(HazardFacts.Refused(stack, goods).Count, Is.EqualTo(2));
            Assert.That(HazardFacts.Refused(marked, goods).Single().glyph, Is.EqualTo("os-freight-reefer"));
            Assert.That(HazardFacts.TakenBy(marked, goods), Is.EqualTo(new[] { paint, paper }));

            // A pit has no such mark: it says so only when there are such goods.
            TerminalPlace pit = FreightFixtures.Place(LoadingPlaceKind.BulkPit);
            Assert.That(HazardFacts.Refused(pit, goods).Single().text, Does.Contain("never").And.EndsWith("powder"));
            Assert.That(HazardFacts.Refused(pit, new[] { paper }), Is.Empty);
        }

        [Test]
        public void AShedForParcelsTakesWhatGoesAsParcels()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            TerminalStore shed = FreightFixtures.Store(FreightStorageKind.Shed, 100);
            List<GoodDef> kept = HazardFacts.TakenBy(shed, goods, parcels: true);
            Assert.That(kept, Is.EqualTo(goods.Where(g => ParcelTraffic.ShareBp(g) > 0)));
            Assert.That(kept, Is.Not.Empty.And.Not.EqualTo(HazardFacts.TakenBy(shed, goods)));
            Assert.That(HazardFacts.Refused(shed, goods), Is.Not.Empty);
            Assert.That(HazardFacts.Refused(shed, goods, parcels: true), Is.Empty, "a mark changes nothing there");
        }

        [Test]
        public void WhatACardSaysIsTakenIsWhatTheTerminalTakes()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                if (!LoadingPlaceKinds.WorksTrains(kind)) continue;
                foreach (TankProduct product in kind == LoadingPlaceKind.TankRack ? new[] { TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food } : new[] { kind == LoadingPlaceKind.GasRack ? TankProduct.Gas : TankProduct.None })
                {
                    foreach (PlaceFlags flags in new[] { PlaceFlags.None, PlaceFlags.DangerousGoods, PlaceFlags.Reefer })
                    {
                        TerminalPlace place = FreightFixtures.Place(kind, 2, flags, product);
                        TerminalModel t = FreightFixtures.Terminal(1, default, 500f, place);
                        if (kind == LoadingPlaceKind.LivestockRamp) t.Stores.Add(FreightFixtures.Store(FreightStorageKind.Pen, 100));
                        List<GoodDef> said = HazardFacts.TakenBy(place, goods, t);
                        foreach (GoodDef g in goods)
                            Assert.That(said.Contains(g), Is.EqualTo(t.Takes(g, FreightDirection.Export) || t.Takes(g, FreightDirection.Import)), $"{kind} {product} {flags}: {g.Id}");
                    }
                }
            }
        }

        [Test]
        public void ALorryDockNeedsNoMarkAndTakesTheLooseGoodsTheTerminalTakes()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            TerminalPlace dock = FreightFixtures.Place(LoadingPlaceKind.GoodsDockRoad, 2);
            foreach (PlaceFlags flags in new[] { PlaceFlags.None, PlaceFlags.Reefer })
            {
                TerminalPlace rail = FreightFixtures.Place(LoadingPlaceKind.GoodsDockRail, 2, flags);
                TerminalModel t = FreightFixtures.Terminal(1, default, 500f, rail, dock);
                List<GoodDef> said = HazardFacts.TakenBy(dock, goods, t);
                Assert.That(said, Is.Not.Empty.And.EqualTo(HazardFacts.TakenBy(rail, goods, t)), $"{flags}");
                Assert.That(said.Any(g => g.Cargo == CargoClass.Refrigerated), Is.EqualTo(flags == PlaceFlags.Reefer));
            }

            Assert.That(HazardFacts.Refused(dock, goods), Is.Empty);
            TerminalModel boxes = FreightFixtures.Terminal(1, default, 500f, FreightFixtures.Place(LoadingPlaceKind.ContainerPad), dock);
            Assert.That(HazardFacts.TakenBy(dock, goods, boxes), Is.Empty, "nothing loose there");
        }

        [Test]
        public void APlaceForParcelsAndItsLorryDockTakeWhatGoesAsParcels()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            TerminalPlace place = FreightFixtures.Place(LoadingPlaceKind.ParcelPlatform), dock = FreightFixtures.Place(LoadingPlaceKind.GoodsDockRoad, 2);
            TerminalModel t = FreightFixtures.Terminal(1, default, 200f, place, dock);
            t.Parcels = true;
            foreach (TerminalPlace p in new[] { place, dock })
            {
                Assert.That(HazardFacts.TakenBy(p, goods, t), Is.Not.Empty.And.EqualTo(goods.Where(g => ParcelTraffic.ShareBp(g) > 0)), $"{p.Kind}");
                Assert.That(HazardFacts.Refused(p, goods, parcels: true), Is.Empty);
                Assert.That(HazardFacts.NoStore(p, goods, t), Is.Null);
            }
        }

        [Test]
        public void AMarkedPlaceSaysWhenItsStoresLackTheMark()
        {
            GoodDef paint = FreightFixtures.Made("paint", CargoClass.General, UnClass.C3, boxed: true), paper = FreightFixtures.Made("paper", CargoClass.General, boxed: true);
            var goods = new[] { paint, paper };
            TerminalPlace pad = FreightFixtures.Place(LoadingPlaceKind.ContainerPad, 1, PlaceFlags.DangerousGoods);
            TerminalModel t = FreightFixtures.Terminal(1, default, 500f, pad);
            Assert.That(HazardFacts.TakenBy(pad, goods, t), Is.EqualTo(goods), "no store: what stands beside it is enough");
            t.Stores.Add(FreightFixtures.Store(FreightStorageKind.ContainerStack, 100));
            Assert.That(t.Takes(paint, FreightDirection.Export), Is.False);
            Assert.That(HazardFacts.TakenBy(pad, goods, t), Is.EqualTo(new[] { paper }));
            Assert.That(HazardFacts.Takes(pad, goods, t), Does.Not.Contain("paint"));
            Assert.That(HazardFacts.NoStore(pad, goods, t), Does.Contain("Not taken: paint").And.Contain("do not have the marks"));
            t.Stores.Add(FreightFixtures.Store(FreightStorageKind.ContainerStack, 100, PlaceFlags.DangerousGoods));
            Assert.That(HazardFacts.TakenBy(pad, goods, t), Is.EqualTo(goods));
            Assert.That(HazardFacts.NoStore(pad, goods, t), Is.Null);
        }

        [Test]
        public void ADockTurnsAnimalsAwayAndARampWithoutPensSaysSo()
        {
            GoodDef cattle = FreightFixtures.Made("cattle", CargoClass.Livestock), paper = FreightFixtures.Made("paper", CargoClass.General);
            var goods = new[] { cattle, paper };
            TerminalPlace dock = FreightFixtures.Place(LoadingPlaceKind.GoodsDockRail), ramp = FreightFixtures.Place(LoadingPlaceKind.LivestockRamp);
            List<string> Animals(GoodDef[] of) => HazardFacts.Refused(dock, of).Where(r => r.glyph == "os-freight-store-pen").Select(r => r.text).ToList();
            Assert.That(Animals(goods).Single(), Does.Contain("cattle").And.Contain("ramp and pens").And.Not.Contain("paper"));
            Assert.That(Animals(new[] { paper }), Is.Empty, "only where there are such goods");

            TerminalModel t = FreightFixtures.Terminal(1, default, 500f, dock, ramp);
            Assert.That(HazardFacts.TakenBy(ramp, goods, t), Is.Empty);
            Assert.That(HazardFacts.NoStore(ramp, goods, t), Does.Contain("Not taken: cattle").And.Contain("no pens"));
            t.Stores.Add(FreightFixtures.Store(FreightStorageKind.Pen, 100));
            Assert.That(HazardFacts.TakenBy(ramp, goods, t), Is.EqualTo(new[] { cattle }));
            Assert.That(HazardFacts.NoStore(ramp, goods, t), Is.Null);
        }

        // ---- the rolling road and sidings -----------------------------------------------

        [Test]
        public void TheRollingRoadNeedsBothMarks()
        {
            TerminalModel Of(PlaceFlags ramp, PlaceFlags? park)
            {
                TerminalModel t = FreightFixtures.Terminal(1, default, 500f, FreightFixtures.Place(LoadingPlaceKind.RollingRoadRamp, 1, ramp));
                if (park is PlaceFlags flags) t.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 8, Flags = flags });
                return t;
            }

            TerminalModel both = Of(PlaceFlags.DangerousGoods, PlaceFlags.DangerousGoods);
            Assert.That(both.RollingRoadTakesDangerous, Is.True);
            Assert.That(HazardFacts.RollingRoad(both), Does.Contain("explosives"));
            foreach ((TerminalModel t, string why, int lines) in new[]
            {
                (Of(PlaceFlags.None, PlaceFlags.DangerousGoods), "ramp", 2), (Of(PlaceFlags.DangerousGoods, PlaceFlags.None), "waiting area does not have", 2),
                (Of(PlaceFlags.DangerousGoods, null), "no lorry waiting area", 2), (Of(PlaceFlags.None, null), "ramp", 3),
            })
            {
                Assert.That(t.RollingRoadTakesDangerous, Is.False);
                Assert.That(HazardFacts.RollingRoad(t), Does.StartWith("Lorries with dangerous goods go by road").And.Contain(why));
                Assert.That(HazardFacts.RollingRoad(t).Split('\n').Length, Is.EqualTo(lines));
            }
        }

        [Test]
        public void ASidingSaysWhichDangerousGoodsRide()
        {
            GoodsCatalog catalog = FreightFixtures.Goods;
            GoodDef fuel = catalog.Good("fuel"), milk = catalog.Good("milk"), chemicals = catalog.Good("chemicals");
            var industry = new IndustryDef { Id = "test", Name = "Test" };
            industry.Sells.AddRange(new[] { fuel.Index, milk.Index, chemicals.Index });
            TerminalModel siding = FreightFixtures.Terminal(1, default, 200f, FreightFixtures.Place(LoadingPlaceKind.TankRack, 1, product: TankProduct.Oil));
            string text = HazardFacts.Siding(siding, industry, catalog.Goods, out bool all);
            Assert.That(all, Is.False);
            Assert.That(text, Does.Contain("by train: Fuel (UN 1203)").And.Contain("Chemicals and plastics (UN 1992)"));
            Assert.That(text, Does.Not.Contain("Milk"));
            Assert.That(text, Does.Contain("no place here takes them: Chemicals"));
            siding.Wagons &= ~(1u << (int)StockClass.Oil);
            Assert.That(HazardFacts.Siding(siding, industry, catalog.Goods, out _), Does.Contain("no wagon on this track carries them: Fuel").And.Contain("no place here takes them: Chemicals"), "each for its own reason");
            siding.Wagons = uint.MaxValue;
            siding.TooLong = 1u << (int)StockClass.Oil;
            Assert.That(HazardFacts.Siding(siding, industry, catalog.Goods, out all).Split('\n'), Has.Member("Fuel (UN 1203): the track is too short for a train with their wagons").And.None.Contains("no wagon on this track"));
            Assert.That(all, Is.False);
            siding.TooLong = 0;
            industry.Sells.Clear();
            industry.Sells.Add(fuel.Index);
            Assert.That(HazardFacts.Siding(siding, industry, catalog.Goods, out all), Is.EqualTo("Dangerous goods by train: Fuel (UN 1203)"));
            Assert.That(all, Is.True);
            industry.Sells.Clear();
            industry.Sells.Add(milk.Index);
            Assert.That(HazardFacts.Siding(siding, industry, catalog.Goods, out _), Is.Null, "none to speak of");
        }

        // ---- loads and the console ------------------------------------------------------

        [Test]
        public void ALoadShowsItsDangerousGoodsOnce()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            var load = new List<(string, long)> { ("fuel", 20_000), ("milk", 5_000), ("chemicals", 10_000), ("fuel", 30_000), (null, 1_000), ("gone", 1_000) };
            List<(GoodDef good, long kg)> dangerous = HazardFacts.Dangerous(load, goods);
            Assert.That(dangerous.Select(d => (d.good.Id, d.kg)), Is.EquivalentTo(new[] { ("fuel", 50_000L), ("chemicals", 10_000L) }));
            Assert.That(HazardFacts.Load(FreightFixtures.Good("chemicals"), 10_000), Is.EqualTo("Chemicals and plastics: 10 t\nUN 1992\nClass 3: flammable liquids\nClass 6.1: toxic goods"));
            Assert.That(HazardFacts.Dangerous(load, null), Is.Empty);
        }

        [Test]
        public void ATrainSaysWhatIsAboardIt()
        {
            const int line = RailFreight.LineNumberBase + 5;
            const long yard = 77, edge = -(1L << 40) - line;
            var book = new RailFreightBook();
            book.SetRoutes(new[] { new FreightRoute { Line = line, YardKey = yard, Yard = new MapPoint(100, 200), EdgeKey = edge, Edge = new MapPoint(-4_990, 12), Trains = 2 } });
            foreach ((string good, long kg) in new[] { ("fuel", 40_000L), ("chemicals", 30_000L) })
            {
                book.Consign(new Consignment
                {
                    Shipment = kg, MassKg = kg, Cargo = CargoClass.Liquid, Good = good, Stock = good == "fuel" ? StockClass.Oil : StockClass.Chemicals, ToFirm = -1, LinkId = 1 << 20,
                    Yard = new MapPoint(100, 200), Line = line, BoardKey = yard, AlightKey = edge,
                });
            }

            var aboard = new List<(string id, long kg)>();
            book.Aboard(line, 0, aboard);
            Assert.That(aboard, Is.Empty, "it all waits");
            book.Load(line, 0, yard, 1, 50_000);
            book.Aboard(line, 0, aboard);
            Assert.That(aboard, Is.EqualTo(new[] { ("fuel", 40_000L), ("chemicals", 10_000L) }), "what fitted, not what still waits");
            aboard.Clear();
            book.Aboard(line, 1, aboard);
            Assert.That(aboard, Is.Empty, "its other train is empty");
        }

        [Test]
        public void TheConsoleListsOnlyWhatKeepsOthersAway()
        {
            var sites = new[] { Site(120f, -40f, Liquid | Gas, id: 1), Site(0f, 0f, 0, id: 2), Site(9f, 9f, Bangs, id: 3) };
            string[] lines = HazardFacts.Zones(sites, s => s.Id == 1 ? "Terminal 1, Storage tank" : null).Split('\n');
            Assert.That(lines.Length, Is.EqualTo(3));
            Assert.That(lines[0], Is.EqualTo("Terminal 1, Storage tank · class 2.1, 3 · at 120, -40"));
            Assert.That(lines[1], Does.Contain("port").And.Contain("class 1.1"));
            Assert.That(lines[2], Is.EqualTo(HazardFacts.Distances()));
            Assert.That(HazardFacts.Zones(new[] { Site(0f, 0f, Liquid, id: 4), Site(0f, 20f, Liquid, id: 4), Site(0f, 0f, Liquid), Site(0f, 20f, Liquid) }, _ => null).Split('\n').Length, Is.EqualTo(4),
                "a rack on a bend is one; two of a port, which have no id, are two");
            Assert.That(HazardFacts.Zones(new HazardSite[0], _ => null), Does.StartWith("There are no dangerous goods"));
        }
    }
}
