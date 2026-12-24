using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Prices, upkeep, posts and noise of freight parts (#1363), and the shipped table against the code.</summary>
    public class FreightPartCostsTests
    {
        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        static FreightPartCosts Costs => FreightPartCosts.Current;

        [Test]
        public void APlaceIsTheSumOfItsParts()
        {
            long pad = Costs.PlaceCents(LoadingPlaceKind.ContainerPad, 200f, 20f, PlaceFlags.None);
            long stackers = 2 * Costs.Part(FreightPartKeys.ReachStacker).PriceCents(PartMeasure.One);
            long ground = Costs.Part(FreightPartKeys.ContainerPad).PriceCents(new PartMeasure(area: 4_000f));
            Assert.That(pad, Is.EqualTo(stackers + ground));
            Assert.That(ground, Is.GreaterThan(0));
            Assert.That(Costs.PlaceCents(LoadingPlaceKind.GoodsDockRoad, 16f, 45f, 4), Is.EqualTo(4 * Costs.Part(FreightPartKeys.DockDoor).PriceCents(PartMeasure.One)));
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                Assert.That(Costs.PlaceCents(kind, 100f, 20f, 1), Is.GreaterThan(0), kind.ToString());
                Assert.That(Costs.PlaceUpkeepCents(kind, 100f, 20f, 1), Is.GreaterThan(0), kind.ToString());
            }
        }

        [Test]
        public void StoresCostByGroundOrBySize()
        {
            Assert.That(Costs.StorageCents(FreightStorageKind.Silo, 10f, 1_000, TankProduct.None), Is.EqualTo(Costs.StorageCents(FreightStorageKind.Silo, 90f, 1_000, TankProduct.None)));
            Assert.That(Costs.StorageCents(FreightStorageKind.Tank, 0f, 1_000, TankProduct.Food), Is.GreaterThan(4 * Costs.StorageCents(FreightStorageKind.Tank, 0f, 1_000, TankProduct.Oil)), "stainless");
            Assert.That(Costs.StorageCents(FreightStorageKind.Shed, 200f, 0, TankProduct.None), Is.EqualTo(2 * Costs.StorageCents(FreightStorageKind.Shed, 100f, 0, TankProduct.None)));
            foreach (FreightStorageKind kind in FreightPlaceRules.Stores)
            {
                Assert.That(Costs.StorageCents(kind, 100f, 1_000, TankProduct.Oil), Is.GreaterThan(0), kind.ToString());
                Assert.That(Costs.StorageUpkeepCents(kind, 100f, 1_000, TankProduct.Oil), Is.GreaterThan(0), kind.ToString());
            }
        }

        [Test]
        public void TheMarkupIsSignallingsOwn()
        {
            SignallingCosts s = SignallingCosts.Current;
            Assert.That(FreightPartCosts.Marked(1_000_000, false), Is.EqualTo(1_000_000 + 100 * s.DesignMarkupBp));
            Assert.That(FreightPartCosts.Marked(1_000_000, true), Is.EqualTo(1_000_000 + 100 * (s.DesignMarkupBp + s.LiveLineMarkupBp)));
        }

        [Test]
        public void PostsAndNoiseFollowThePositions()
        {
            Assert.That(Costs.PostsOf(LoadingPlaceKind.ContainerPad, 2), Is.EqualTo(2f));
            Assert.That(Costs.PostsOf(LoadingPlaceKind.GoodsDockRoad, 4), Is.EqualTo(2f));
            Assert.That(Costs.PostsOf(LoadingPlaceKind.GoodsDockRail, 4), Is.Zero, "its people stand at the doors");
            Assert.That(Costs.NoiseOf(LoadingPlaceKind.ContainerPad, 1), Is.EqualTo(107f).Within(0.01f));
            Assert.That(Costs.NoiseOf(LoadingPlaceKind.ContainerPad, 10), Is.EqualTo(117f).Within(0.01f));
            Assert.That(Costs.NoiseOf(LoadingPlaceKind.VehicleRamp, 3), Is.Zero);
            Assert.That(FreightPartCosts.AddNoise(new[] { 100f, 100f, 0f }), Is.EqualTo(103.01f).Within(0.01f));
            Assert.That(FreightPartCosts.AddNoise(Array.Empty<float>()), Is.Zero);
        }

        [Test]
        public void TheShippedTableIsTheCodesDefaults()
        {
            IDictionary<string, object> table = FreightFixtures.DefaultRules("freight_part_costs");
            FreightPartCosts code = FreightPartCosts.Default();
            Assert.That(table.Keys, Is.EquivalentTo(code.Keys.Append("small_gate_posts")));
            Assert.That((double)table["small_gate_posts"] * 1_000, Is.EqualTo(code.SmallGatePostsMilli));
            foreach (string key in code.Keys)
            {
                PartCost p = code.Part(key);
                var t = (IDictionary<string, object>)table[key];
                var expected = new Dictionary<string, double>
                {
                    ["cost"] = p.FixedCents / 100.0, ["per_m"] = p.PerMetreCents / 100.0, ["per_m2"] = p.PerSquareMetreCents / 100.0, ["per_m3"] = p.PerCubicMetreCents / 100.0,
                    ["equipment"] = p.EquipmentShareBp / 10_000.0, ["upkeep"] = p.UpkeepBp / 10_000.0, ["posts"] = p.Posts, ["noise"] = p.NoiseDb,
                };
                foreach (KeyValuePair<string, double> e in expected)
                    Assert.That(t.TryGetValue(e.Key, out object v) ? (double)v : 0.0, Is.EqualTo(e.Value).Within(1e-6), $"{key}.{e.Key}");
                Assert.That(t.Keys.Except(expected.Keys), Is.Empty, key);
            }
        }
    }
}
