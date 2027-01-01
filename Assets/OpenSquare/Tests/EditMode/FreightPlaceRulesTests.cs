using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>What loading places work, what stores hold and which goods each takes (#1363), and the shipped tables against the code.</summary>
    public class FreightPlaceRulesTests
    {
        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        static FreightPlaceRules Rules => FreightPlaceRules.Current;

        [Test]
        public void EveryKindHasItsRuleKeyAndName()
        {
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                PlaceRule r = Rules.Of(kind);
                Assert.That(r, Is.Not.Null, kind.ToString());
                Assert.That(LoadingPlaceKinds.Parse(r.Key), Is.EqualTo(kind));
                Assert.That(LoadingPlaceKinds.Name(kind), Is.Not.Empty);
                Assert.That(r.Width.Hard, Is.LessThanOrEqualTo(r.Width.Preferred).And.LessThanOrEqualTo(r.WidestWidth), kind.ToString());
                Assert.That(r.Positions(r.MinLength), Is.GreaterThanOrEqualTo(1));
            }

            foreach (FreightStorageKind kind in FreightPlaceRules.Stores)
            {
                Assert.That(FreightStorageKinds.Parse(Rules.Of(kind).Key), Is.EqualTo(kind));
                Assert.That(FreightStorageKinds.Name(kind), Is.Not.Empty);
            }

            Assert.That(LoadingPlaceKinds.Parse("nothing"), Is.EqualTo(LoadingPlaceKind.None));
            Assert.That(FreightStorageKinds.Parse(null), Is.EqualTo(FreightStorageKind.None));
        }

        [Test]
        public void EveryPlaceAndStoreCanBeDrawn()
        {
            Assert.That(LoadingPlaceKinds.Drawn.Where(k => !Rules.Of(k).Enabled), Is.Empty);
            Assert.That(FreightPlaceRules.Stores.Where(k => !Rules.Of(k).Enabled), Is.Empty);
            Assert.That(LoadingPlaceKinds.Drawn, Has.Member(LoadingPlaceKind.LivestockRamp), "since #1365");
            Assert.That(FreightPlaceRules.Stores, Has.Member(FreightStorageKind.Pen));
        }

        [Test]
        public void PlacesWorkAtTheirRates()
        {
            Assert.That(Rules.Of(LoadingPlaceKind.ContainerPad).KgPerHour(true), Is.EqualTo(480_000));
            Assert.That(Rules.Of(LoadingPlaceKind.ContainerPad).Positions(199f), Is.EqualTo(1));
            Assert.That(Rules.Of(LoadingPlaceKind.ContainerPad).Positions(200f), Is.EqualTo(2));
            Assert.That(Rules.Of(LoadingPlaceKind.BulkLoader).KgPerHour(true), Is.EqualTo(2_000_000));
            Assert.That(Rules.Of(LoadingPlaceKind.BulkLoader).KgPerHour(false), Is.Zero, "it only loads");
            Assert.That(Rules.Of(LoadingPlaceKind.BulkPit).KgPerHour(true), Is.Zero, "it only empties wagons");
            Assert.That(Rules.Of(LoadingPlaceKind.TankRack).KgPerHour(true, TankProduct.Food), Is.EqualTo(78 * 1_030));
            Assert.That(Rules.Of(LoadingPlaceKind.TankRack).KgPerHour(false, TankProduct.Oil), Is.EqualTo(78 * 850));
            Assert.That(Rules.Of(LoadingPlaceKind.GasRack).KgPerHour(true, TankProduct.Gas), Is.EqualTo(90 * 450));
            Assert.That(Rules.ShuntSeconds(LoadingPlaceKind.ContainerPad), Is.EqualTo(RailFreight.ShuntMinutes * 60), "as the old yards");
            Assert.That(Rules.ShuntSeconds(LoadingPlaceKind.ParcelPlatform), Is.EqualTo(120));
        }

        [Test]
        public void StoresHoldByAreaOrBySize()
        {
            const LoadingPlaceKind none = LoadingPlaceKind.None;
            Assert.That(Rules.StorageKg(FreightStorageKind.ContainerStack, 100f, 0, LoadingPlaceKind.ContainerGantry), Is.EqualTo(120_000));
            Assert.That(Rules.StorageKg(FreightStorageKind.ContainerStack, 100f, 0, LoadingPlaceKind.ContainerPad), Is.EqualTo(60_000));
            Assert.That(Rules.StorageKg(FreightStorageKind.ContainerStack, 100f, 0, LoadingPlaceKind.ContainerPlatform), Is.Zero, "that keeps its boxes on itself");
            Assert.That(Rules.StorageKg(FreightStorageKind.Silo, 9_999f, 2_500, none), Is.EqualTo(2_500_000), "its size, not its ground");
            Assert.That(Rules.StorageKg(FreightStorageKind.Tank, 0f, 1_000, none, TankProduct.Food), Is.EqualTo(927_000));
            Assert.That(Rules.StorageKg(FreightStorageKind.GasTank, 0f, 1_000, none), Is.EqualTo(405_000));
            Assert.That(Rules.StorageKg(FreightStorageKind.LorryPark, 1_000f, 0, none), Is.Zero);
            Assert.That(Rules.LorryBays(1_000f), Is.EqualTo(8));
            Assert.That(Rules.StorageKg(FreightStorageKind.TrailerPark, 10_000f, 0, none), Is.EqualTo(80 * 25_000));
            Assert.That(Rules.ParcelShedKg(100f), Is.EqualTo(15_000));
            Assert.That(Rules.StorageKg(FreightStorageKind.Stockpile, -5f, 0, none), Is.Zero);
        }

        [Test]
        public void PlacesTakeTheGoodsTheyAreFor()
        {
            bool Takes(LoadingPlaceKind kind, string good, PlaceFlags flags = PlaceFlags.None, TankProduct product = TankProduct.None) =>
                Rules.Of(kind).Takes(FreightFixtures.Good(good), flags, product);

            Assert.That(Takes(LoadingPlaceKind.ContainerPad, "textiles"), Is.True);
            Assert.That(Takes(LoadingPlaceKind.ContainerPad, "livestock"), Is.False, "animals are not boxed");
            Assert.That(Takes(LoadingPlaceKind.ContainerPad, "fish"), Is.False, "no sockets");
            Assert.That(Takes(LoadingPlaceKind.ContainerPad, "fish", PlaceFlags.Reefer), Is.True);
            Assert.That(Takes(LoadingPlaceKind.ContainerPad, "grain"), Is.False);
            Assert.That(Takes(LoadingPlaceKind.BulkPit, "grain"), Is.True);
            Assert.That(Takes(LoadingPlaceKind.TankRack, "milk", product: TankProduct.Food), Is.True);
            Assert.That(Takes(LoadingPlaceKind.TankRack, "milk", product: TankProduct.Oil), Is.False);
            Assert.That(Takes(LoadingPlaceKind.TankRack, "fuel", product: TankProduct.Oil), Is.True, "a rack is made for it, no flag needed");
            Assert.That(Takes(LoadingPlaceKind.TankRack, "chemicals", product: TankProduct.Oil), Is.False);
            Assert.That(Takes(LoadingPlaceKind.TankRack, "fuel"), Is.False, "a rack for nothing");
            Assert.That(Takes(LoadingPlaceKind.GasRack, "natural_gas", product: TankProduct.Gas), Is.True);
            Assert.That(Takes(LoadingPlaceKind.SteelHall, "metals"), Is.True);
            Assert.That(Takes(LoadingPlaceKind.SteelHall, "paper"), Is.False);
            Assert.That(LoadingPlaceKinds.Drawn.Where(k => Takes(k, "livestock", (PlaceFlags)255)), Is.EqualTo(new[] { LoadingPlaceKind.LivestockRamp }), "animals only walk up a ramp");
            Assert.That(FreightFixtures.Goods.Goods.Where(g => Takes(LoadingPlaceKind.LivestockRamp, g.Id)).Select(g => g.Id), Is.EqualTo(new[] { "livestock" }));

            GoodDef fireworks = FreightFixtures.Made("fireworks", CargoClass.General, UnClass.C13, boxed: true);
            Assert.That(Rules.Of(LoadingPlaceKind.ContainerPad).Takes(fireworks, PlaceFlags.None, TankProduct.None), Is.False);
            Assert.That(Rules.Of(LoadingPlaceKind.ContainerPad).Takes(fireworks, PlaceFlags.DangerousGoods, TankProduct.None), Is.True);
        }

        [Test]
        public void OnlyWhatCanHoldDangerousGoodsHasTheirClasses()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            uint oil = UnClassSet.Of(UnClass.C3);
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.TankRack, PlaceFlags.None, TankProduct.Oil, goods), Is.EqualTo(oil));
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.TankRack, PlaceFlags.None, TankProduct.Food, goods), Is.Zero, "milk");
            Assert.That(Rules.ClassesOf(FreightStorageKind.Tank, PlaceFlags.None, TankProduct.Chemicals, goods), Is.EqualTo(oil | UnClassSet.Of(UnClass.C61)));
            Assert.That(Rules.ClassesOf(FreightStorageKind.GasTank, PlaceFlags.None, TankProduct.Gas, goods), Is.EqualTo(UnClassSet.Of(UnClass.C21)));
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.ContainerPad, PlaceFlags.DangerousGoods, TankProduct.None, goods), Is.Zero, "no boxed good of the base game is dangerous");

            var more = new List<GoodDef>(goods) { FreightFixtures.Made("fireworks", CargoClass.General, UnClass.C13, boxed: true) };
            uint explosives = UnClassSet.Of(UnClass.C13);
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.ContainerPad, PlaceFlags.DangerousGoods, TankProduct.None, more), Is.EqualTo(explosives), "a mod's does");
            Assert.That(Rules.ClassesOf(FreightStorageKind.ContainerStack, PlaceFlags.DangerousGoods, TankProduct.None, more), Is.EqualTo(explosives));
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None, more), Is.Zero, "not without the flag");
            Assert.That(Rules.ClassesOf(LoadingPlaceKind.RollingRoadRamp, PlaceFlags.DangerousGoods, TankProduct.None, more) & UnClassSet.Class1, Is.Zero, "explosives never ride with their drivers");
        }

        static readonly (string key, Func<PlaceRule, object> value)[] s_PlaceFields =
        {
            ("rates", r => (r.LoadKgPerHour, r.UnloadKgPerHour, r.CubicMetresPerHour, r.Direction)), ("lengths", r => (r.MetresPerPosition, r.MinLength)),
            ("widths", r => (r.Width.Hard, r.Width.Preferred, r.WidestWidth)), ("grade", r => (r.Grade.IsNone, r.Grade.Preferred, r.Grade.Hard)), ("straight", r => r.Straight),
        };

        [Test]
        public void TheShippedTableIsTheCodesDefaults()
        {
            IDictionary<string, object> table = FreightFixtures.DefaultRules("freight_places");
            FreightPlaceRules code = FreightPlaceRules.Default(), shipped = FreightRulesReader.ReadPlaces(table);
            Assert.That((shipped.DangerousZone.Hard, shipped.DangerousZone.Preferred), Is.EqualTo((code.DangerousZone.Hard, code.DangerousZone.Preferred)));
            Assert.That((shipped.SidingHandlingCents, shipped.TrailerDropSeconds, shipped.ParcelKgPerSquareMetre, shipped.ShuntSecondsGoods, shipped.ShuntSecondsParcels),
                Is.EqualTo((code.SidingHandlingCents, code.TrailerDropSeconds, code.ParcelKgPerSquareMetre, code.ShuntSecondsGoods, code.ShuntSecondsParcels)));
            RollingRoadRule a = code.RollingRoad, b = shipped.RollingRoad;
            Assert.That((b.TrainLength, b.StandSeconds, b.FareCents, b.LorryCentsPerKm, b.BeyondKmh, b.LaneBufferMetres),
                Is.EqualTo((a.TrainLength, a.StandSeconds, a.FareCents, a.LorryCentsPerKm, a.BeyondKmh, a.LaneBufferMetres)));
            Assert.That((b.LorryCentsPerHour, b.LorryWaitingCentsPerHour, b.BeyondKm), Is.EqualTo((a.LorryCentsPerHour, a.LorryWaitingCentsPerHour, a.BeyondKm)));

            var places = (IDictionary<string, object>)table["places"];
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                Assert.That(places.ContainsKey(LoadingPlaceKinds.Key(kind)), Is.True, kind.ToString());
                foreach ((string key, Func<PlaceRule, object> value) in s_PlaceFields) Assert.That(value(shipped.Of(kind)), Is.EqualTo(value(code.Of(kind))), $"{kind} {key}");
            }

            var stores = (IDictionary<string, object>)table["storage"];
            foreach (FreightStorageKind kind in FreightPlaceRules.Stores)
            {
                StorageRule x = code.Of(kind), y = shipped.Of(kind);
                Assert.That(stores.ContainsKey(x.Key), Is.True, x.Key);
                Assert.That((y.KgPerSquareMetre, y.KgPerSquareMetrePad, y.BayMetres2, y.Fill), Is.EqualTo((x.KgPerSquareMetre, x.KgPerSquareMetrePad, x.BayMetres2, x.Fill)), x.Key);
                Assert.That(y.Steps, Is.EqualTo(x.Steps), x.Key);
            }
        }

        [TestCase("{ danger_zone = 5 }", "danger_zone")]
        [TestCase("{ preferred_dangerous_zone = 5 }", "dangerous_zone")]
        [TestCase("{ places = { crane = {} } }", "crane")]
        [TestCase("{ places = { container_pad = { rate = 5 } } }", "rate")]
        [TestCase("{ places = { container_pad = { max_width = 16 } } }", "max_width")]
        [TestCase("{ places = { container_pad = { min_width = 25 } } }", "min_width")]
        [TestCase("{ places = { container_pad = { straight = 1 } } }", "straight")]
        [TestCase("{ storage = { silo = { steps = { 500, 400 } } } }", "steps")]
        [TestCase("{ storage = { silo = { steps = {} } } }", "steps")]
        [TestCase("{ rolling_road = { fare = -1 } }", "fare")]
        [TestCase("{ rolling_road = { beyond_km = 4 } }", "beyond_km")]
        public void WrongTablesAreRefusedWithTheReason(string table, string says) =>
            Assert.That(Assert.Throws<FormatException>(() => FreightRulesReader.ReadPlaces(FreightFixtures.LuaText(table))).Message, Does.Contain(says));

        [Test]
        public void ARateOfNothingStopsThatWay()
        {
            FreightPlaceRules r = FreightRulesReader.ReadPlaces(FreightFixtures.LuaText("{ places = { bulk_grab = { load_tph = 0 }, bulk_pit = { load_tph = 100 } } }"));
            Assert.That(r.Of(LoadingPlaceKind.BulkGrab).KgPerHour(true), Is.Zero);
            Assert.That(r.Of(LoadingPlaceKind.BulkGrab).KgPerHour(false), Is.EqualTo(250_000));
            Assert.That(r.Of(LoadingPlaceKind.BulkPit).KgPerHour(true), Is.EqualTo(100_000));
            Assert.That(FreightPlaceRules.Default().Of(LoadingPlaceKind.BulkGrab).KgPerHour(true), Is.EqualTo(250_000), "the defaults stay");
        }
    }
}
