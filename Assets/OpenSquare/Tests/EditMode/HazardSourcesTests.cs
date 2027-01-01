using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>What the danger zones know of ports' and airports' dangerous sites, and of ground in pieces (#1363).</summary>
    public class HazardSourcesTests
    {
        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        static PortSpec Port(PortKind kind, PortCargo handles, bool food = false) => new PortSpec { Kind = kind, Handles = handles, FoodGrade = food };

        [Test]
        public void APortsTankFarmHasTheClassesOfWhatItHandles()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            uint oil = FreightFixtures.Good("fuel").UnClasses, gas = FreightFixtures.Good("natural_gas").UnClasses;
            Assert.That(oil, Is.Not.Zero);
            (uint classes, bool food) farm = HazardSources.OfPort(Port(PortKind.TankFarm, PortCargo.Liquid), goods);
            Assert.That(farm.classes & oil, Is.EqualTo(oil));
            Assert.That(farm.classes & gas, Is.Zero, "no gas comes there");
            Assert.That(farm.food, Is.False);
            Assert.That(HazardSources.OfPort(Port(PortKind.Jetty, PortCargo.Gas), goods).classes, Is.EqualTo(gas));
            Assert.That(HazardSources.OfPort(Port(PortKind.Jetty, PortCargo.Liquid | PortCargo.Gas), goods).classes, Is.EqualTo(farm.classes | gas));
        }

        [Test]
        public void AFoodFarmIsFoodAndAQuayIsNoDanger()
        {
            IReadOnlyList<GoodDef> goods = FreightFixtures.Goods.Goods;
            Assert.That(HazardSources.OfPort(Port(PortKind.TankFarm, PortCargo.Liquid, food: true), goods), Is.EqualTo((0u, true)));
            Assert.That(HazardSources.OfPort(Port(PortKind.Quay, PortCargo.General), goods), Is.EqualTo((0u, false)));
            Assert.That(HazardSources.OfPort(Port(PortKind.TankFarm, PortCargo.Liquid), null), Is.EqualTo((0u, false)), "no goods yet");
            Assert.That(HazardSources.OfPort(null, goods), Is.EqualTo((0u, false)));
        }

        static Rect2 Box(float x, float halfWidth = 5f, float halfDepth = 5f) => new Rect2(new float2(x, 0f), new float2(0f, 1f), new float2(halfWidth, halfDepth));

        static HazardSite Rack(float x, long terminal = 1, TankProduct product = TankProduct.Oil, HazardSiteKind kind = HazardSiteKind.Rack) =>
            new HazardSite { Kind = kind, Terminal = terminal, Product = product, Classes = HazardSources.JetFuel, Footprint = Box(x) };

        [Test]
        public void TooNearIsUnderTheLimitAndNeverForARackAndItsOwnTank()
        {
            float hard = Segregation.RequiredMetres(Rack(0f), Rack(50f), limit: true);
            Assert.That(hard, Is.GreaterThan(0f));
            Assert.That(HazardSources.TooNear(Rack(0f), Rack(10f + hard - 0.5f)), Is.True);
            Assert.That(HazardSources.TooNear(Rack(0f), Rack(10f + hard)), Is.False, "right at it");
            HazardSite tank = Rack(11f, kind: HazardSiteKind.Tank);
            Assert.That(HazardSources.TooNear(Rack(0f), tank), Is.False, "the pair of one terminal and product");
            tank.Terminal = 2;
            Assert.That(HazardSources.TooNear(Rack(0f), tank), Is.True, "another terminal's");
            tank.Terminal = 1;
            tank.Product = TankProduct.Chemicals;
            Assert.That(HazardSources.TooNear(Rack(0f), tank), Is.True, "another product's");
        }

        [Test]
        public void AStraightStripIsOnePieceAndABentOneIsNot()
        {
            // Beside a track a piece runs along its forward.
            Rect2 Piece(float2 at, float2 forward) => new Rect2(at, forward, new float2(4f, 5f));
            var east = new float2(1f, 0f);
            var whole = new List<Rect2>();
            HazardSources.AddWhole(new List<Rect2> { Piece(new float2(5f, 0f), east), Piece(new float2(15f, 0f), east), Piece(new float2(25f, 0f), east) }, whole);
            Assert.That(whole.Count, Is.EqualTo(1));
            Assert.That(math.distance(whole[0].Centre, new float2(15f, 0f)), Is.LessThan(0.01f));
            Assert.That(whole[0].HalfSize.x, Is.EqualTo(4f).Within(0.01f));
            Assert.That(whole[0].HalfSize.y, Is.EqualTo(15f).Within(0.01f));

            whole.Clear();
            HazardSources.AddWhole(new List<Rect2> { Piece(new float2(5f, 0f), east), Piece(new float2(14f, 3f), math.normalize(new float2(1f, 0.6f))) }, whole);
            Assert.That(whole.Count, Is.EqualTo(2));
            whole.Clear();
            HazardSources.AddWhole(new List<Rect2> { Piece(new float2(5f, 0f), east) }, whole);
            Assert.That(whole.Count, Is.EqualTo(1));
        }
    }
}
