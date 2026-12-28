using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Road lorries' loads (#943, #944): the timber lorries logs go in, and how full a lorry is.</summary>
    public class LorryLoadsTests
    {
        [Test]
        public void LogsGoOnATimberLorryAndOtherGoodsDoNot()
        {
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.RigidLorry, CargoClass.Timber), Is.EqualTo(LorryLoads.TimberRigidAsset));
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.ArticulatedLorry, CargoClass.Timber), Is.EqualTo(LorryLoads.TimberArticulatedAsset));
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.Van, CargoClass.Timber), Is.Null, "a van takes no logs' crane");
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.RigidLorry, CargoClass.General), Is.Null);
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.ArticulatedLorry, CargoClass.Bulk), Is.Null);
        }

        /// <summary>A lorry stands beside the road for what its model can do, not for its name (#1365).</summary>
        [TestCase("load-25", true)]
        [TestCase("hinge-x-110", true)]
        [TestCase("hinge-z90", true)]
        [TestCase("door+z", true)]
        [TestCase("door-z.001", true)]
        [TestCase("door+y", true)]
        [TestCase("wheel_front", false)]
        [TestCase("headlight+z", false)]
        [TestCase("mirror+z", false)]
        [TestCase("body", false)]
        public void ALorryShowsItsWorkByItsLoadAndWhatOpens(string node, bool shows) =>
            Assert.That(LorryLoads.ShowsWork(ModelMotion.FromNodeName(node)), Is.EqualTo(shows));

        /// <summary>A livestock lorry's ramp (#1365) is wholly down whenever its load is changing, and shut before and after.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheRampIsDownBeforeAnAnimalWalksAndUpAfterTheLast(bool unloading)
        {
            float before = LorryLoads.Handled(0f, unloading);
            for (int i = 1; i <= 1000; i++)
            {
                float progress = i / 1000f, now = LorryLoads.Handled(progress, unloading);
                if (now != before) Assert.That(LorryLoads.CraneWork(progress), Is.GreaterThan(0.98f), $"at {progress}");
                before = now;
            }

            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, -110f, 0f, LorryLoads.CraneWork(0.5f), 0), Is.EqualTo(-110f), "down");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, -110f, 0f, LorryLoads.CraneWork(-0.5f), 0), Is.EqualTo(0f), "waiting for its bay");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, -110f, 0f, LorryLoads.CraneWork(1.5f), 0), Is.EqualTo(0f), "waiting to leave");
        }

        static AssetDefinition Lorry(string id, string kind, double metres, bool food = false) =>
            new AssetDefinition { Id = id, DepthMetres = metres, Spec = new VehicleSpec { CargoKind = kind, FoodGrade = food } };

        /// <summary>The ids of those of <paramref name="lorries"/> a load of a road length may be drawn as.</summary>
        static string[] Drawn(IEnumerable<AssetDefinition> lorries, StockClass load, double metres)
        {
            List<AssetDefinition> left = lorries.ToList();
            LorryCargo.Keep(left, a => a, load, metres);
            return left.Select(a => a.Id).ToArray();
        }

        /// <summary>Lorries were picked by size alone, so machine parts went in a fuel tanker or a tipper (#1358).</summary>
        [Test]
        public void ALorryBuiltForOneKindOfGoodsIsDrawnWithThoseAlone()
        {
            AssetDefinition[] lorries =
            {
                Lorry("box", "general", 10), Lorry("fuel", "liquid", 10), Lorry("milk", "liquid", 10, true), Lorry("tipper", "bulk", 9), Lorry("flat", "", 9),
                Lorry("containers", "container", 16.5), Lorry("cattle", "livestock", 9), Lorry("cattle-artic", "livestock", 16.5), Lorry("water", "water", 9), Lorry("van", "parcels", 6),
            };
            string[] any = { "box", "flat", "containers", "van" };
            Assert.That(Drawn(lorries, StockClass.General, 16.5), Is.EqualTo(any), "in the catalog's order");
            Assert.That(Drawn(lorries, StockClass.None, 16.5), Is.EqualTo(any));
            Assert.That(Drawn(lorries, StockClass.Chilled, 16.5), Is.EqualTo(any), "no cold lorry here");
            Assert.That(Drawn(lorries, StockClass.Bulk, 10), Is.EqualTo(new[] { "tipper" }));
            Assert.That(Drawn(lorries, StockClass.Bulk, 16.5), Is.EqualTo(new[] { "tipper" }), "the right kind before the right size");
            Assert.That(Drawn(lorries, StockClass.Oil, 10), Is.EqualTo(new[] { "fuel" }));
            Assert.That(Drawn(lorries, StockClass.FoodLiquid, 10), Is.EqualTo(new[] { "milk" }));
            Assert.That(Drawn(lorries, StockClass.Livestock, 16.5), Is.EqualTo(new[] { "cattle-artic" }));
            Assert.That(Drawn(lorries.Where(l => l.Id != "cattle-artic"), StockClass.Livestock, 16.5), Is.EqualTo(new[] { "cattle" }));
            Assert.That(Drawn(lorries.Where(l => l.Id != "milk"), StockClass.FoodLiquid, 10), Is.EqualTo(any), "milk never goes in the fuel tanker");
            Assert.That(Drawn(lorries.Where(l => l.Id == "fuel" || l.Id == "tipper"), StockClass.General, 10), Is.EqualTo(new[] { "fuel", "tipper" }), "with nothing better, some lorry");
            Assert.That(Drawn(new AssetDefinition[0], StockClass.Oil, 10), Is.Empty);
        }

        [Test]
        public void ALoadIsKnownByItsGoodUnlessItGoesAsAnotherCargo()
        {
            var milk = new GoodDef { Id = "milk", Cargo = CargoClass.Liquid, FoodGrade = true };
            Assert.That(LorryCargo.Of(milk, CargoClass.Liquid), Is.EqualTo(StockClass.FoodLiquid));
            Assert.That(LorryCargo.Of(milk, CargoClass.General), Is.EqualTo(StockClass.General), "packed for a plane");
            Assert.That(LorryCargo.Of(null, CargoClass.Bulk), Is.EqualTo(StockClass.Bulk), "an older save knows only the cargo");
        }

        /// <summary>The shipped lorries: a tanker says so, and in every package ordinary goods have a lorry left.</summary>
        [Test]
        public void NoShippedTankerIsDrawnWithOrdinaryGoods()
        {
            int tankers = 0;
            foreach (string folder in Directory.GetDirectories(PackagesFolder(), "core.*").OrderBy(f => f, System.StringComparer.Ordinal))
            {
                using ModPackage package = ModPackage.Open(folder);
                List<AssetDefinition> lorries = AssetDefinition.ReadAll(package, new List<string>()).Where(a => a.Role == "lorry" && a.Spec != null).ToList();
                if (lorries.Count == 0) continue;
                tankers += lorries.Count(a => a.Id.Contains("tank"));
                foreach (string id in Drawn(lorries.Where(a => !a.Spec.FoodGrade), StockClass.General, 16.5)) Assert.That(id, Does.Not.Contain("tank"), folder);
            }

            Assert.That(tankers, Is.GreaterThanOrEqualTo(8), "the regions' tankers are read");
        }

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.europe-vehicles"))) return candidate;
                }
            }

            Assert.Fail("the packages are not found");
            return null;
        }

        [Test]
        public void ALorryIsAsFullAsItsPayload()
        {
            long rigid = Deliveries.PayloadKg(DeliveryVehicle.RigidLorry);
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, rigid), Is.EqualTo(1f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, rigid / 2), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, 0), Is.EqualTo(0f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, -5), Is.EqualTo(0f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.ArticulatedLorry, rigid * 10), Is.EqualTo(1f), "never more than full");
        }

        [Test]
        public void TheCraneUnfoldsWorksAndFoldsAgain()
        {
            Assert.That(LorryLoads.CraneWork(-0.5f), Is.EqualTo(0f), "before");
            Assert.That(LorryLoads.CraneWork(0f), Is.EqualTo(0f));
            Assert.That(LorryLoads.CraneWork(LorryLoads.CraneEase / 2f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.CraneWork(0.5f), Is.EqualTo(1f));
            Assert.That(LorryLoads.CraneWork(1f - LorryLoads.CraneEase / 2f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.CraneWork(1f), Is.EqualTo(0f), "folded again");
            Assert.That(LorryLoads.CraneWork(1.5f), Is.EqualTo(0f), "after");
        }

        [Test]
        public void TheLogsGoOnWhileTheCraneIsOutAndComeOffWhenUnloading()
        {
            Assert.That(LorryLoads.Handled(0f, false), Is.EqualTo(0f), "empty as the crane unfolds");
            Assert.That(LorryLoads.Handled(LorryLoads.CraneEase, false), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(0.5f, false), Is.EqualTo(0.5f).Within(1e-5f), "half way");
            Assert.That(LorryLoads.Handled(1f - LorryLoads.CraneEase, false), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(1.5f, false), Is.EqualTo(1f), "full once loaded");
            Assert.That(LorryLoads.Handled(-0.5f, false), Is.EqualTo(0f), "empty before");
            Assert.That(LorryLoads.Handled(0f, true), Is.EqualTo(1f), "unloading: full to start with");
            Assert.That(LorryLoads.Handled(0.5f, true), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(1f, true), Is.EqualTo(0f), "and empty at the end");
            for (float p = 0.1f; p < 1f; p += 0.1f)
            {
                Assert.That(LorryLoads.Handled(p, false), Is.GreaterThanOrEqualTo(LorryLoads.Handled(p - 0.1f, false)), "never fewer logs as it loads");
            }
        }

        [Test]
        public void LorriesAtOneFirmStandBehindEachOther()
        {
            Assert.That(LorryLoads.SlotAlong(0), Is.EqualTo(0f), "the first at the firm");
            Assert.That(LorryLoads.SlotAlong(1), Is.EqualTo(-LorryLoads.BaySlotMetres), "then one behind it");
            Assert.That(LorryLoads.SlotAlong(2), Is.EqualTo(LorryLoads.BaySlotMetres), "and one ahead");
            Assert.That(LorryLoads.BaySlotMetres, Is.GreaterThan(Deliveries.LengthMetres(DeliveryVehicle.ArticulatedLorry)), "clear of each other");

            Assert.That(LorryLoads.FreeSlot(0, 50f, 100f), Is.EqualTo(0));
            Assert.That(LorryLoads.FreeSlot(0b001, 50f, 100f), Is.EqualTo(1));
            Assert.That(LorryLoads.FreeSlot(0b011, 50f, 100f), Is.EqualTo(2));
            Assert.That(LorryLoads.FreeSlot(0b101, 50f, 100f), Is.EqualTo(1), "a place left is taken again");
            Assert.That(LorryLoads.FreeSlot(0b111, 50f, 100f), Is.EqualTo(-1), "no more than three are shown");
        }

        [Test]
        public void ALorryStandsBesideItsLaneNotInTheJunction()
        {
            Assert.That(LorryLoads.FreeSlot(0, 2f, 5f), Is.EqualTo(0), "the first is always shown");
            Assert.That(LorryLoads.FreeSlot(0b001, 30f, 100f), Is.EqualTo(2), "too near the lane's start for one behind");
            Assert.That(LorryLoads.FreeSlot(0b001, 90f, 100f), Is.EqualTo(1));
            Assert.That(LorryLoads.FreeSlot(0b011, 90f, 100f), Is.EqualTo(-1), "too near its end for one ahead");
        }

        [Test]
        public void HowFarThroughTheHandlingItIs()
        {
            Assert.That(LorryLoads.Progress(50, 100, 200), Is.LessThan(0f), "not started");
            Assert.That(LorryLoads.Progress(100, 100, 200), Is.EqualTo(0f));
            Assert.That(LorryLoads.Progress(150, 100, 200), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.Progress(200, 100, 200), Is.GreaterThan(1f), "done");
            Assert.That(LorryLoads.Progress(100, 100, 100), Is.GreaterThan(1f), "nothing to do is done");
            Assert.That(LorryLoads.Progress(99, 100, 100), Is.LessThan(0f));
        }
    }
}
