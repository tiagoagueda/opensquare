using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// How deep a built bridge's and a monorail's foundations go in the soil and rock under them (issue #1716,
    /// <see cref="PileDepths"/>), and what of new works below ground they then stop. The figures are those of
    /// docs/design/UNDERGROUND.md.
    /// </summary>
    public class PileDepthTests
    {
        /// <summary>The ground in the middle of a unit, every layer of its usual thickness, surface at 30 m.</summary>
        static GroundColumn Ground(GeologyUnit unit, float surface = 30f) =>
            new GeologyModel(1, 0f, (x, z) => unit, (x, z) => 30f, (x, z) => surface) { StrataScaleAt = (x, z) => 1f }.ColumnAt(0f, 0f);

        static BridgeStand On(GeologyUnit unit, bool water = false) => new BridgeStand(8f, water, Ground(unit));

        static float Depth(BridgeSupport support, float width, float span, BridgeStand stand, bool rail) =>
            BridgeFoundations.Size(support, width, span, stand, rail, BridgeFoundations.IsSpread(width, span, stand, rail)).Depth;

        /// <summary>The pier of a double-track railway with 30 m spans: 21 m deep in even ground.</summary>
        static float Railway(BridgeStand stand) => Depth(BridgeSupport.Pier, 12f, 30f, stand, true);

        [TestCase(GeologyUnit.Limestone, 2.5f)]
        [TestCase(GeologyUnit.Granite, 4.3f)]
        [TestCase(GeologyUnit.Volcanic, 8.4f)]
        [TestCase(GeologyUnit.Chalk, 8.7f)]
        [TestCase(GeologyUnit.MarlBasin, 10.25f)]
        [TestCase(GeologyUnit.PeatBog, 12f)]
        [TestCase(GeologyUnit.Alluvium, 14.2f)]
        [TestCase(GeologyUnit.GlacialTill, 14.8f)]
        [TestCase(GeologyUnit.DuneSand, 18.1f)]
        [TestCase(GeologyUnit.SaltFlat, 20.1f)]
        [TestCase(GeologyUnit.CoastalMarsh, 22f)]
        [TestCase(GeologyUnit.ClayVale, 22.5f)]
        [TestCase(GeologyUnit.Laterite, 23.3f)]
        public void ARailwaysPierGoesAsDeepAsItsGroundAsks(GeologyUnit unit, float deep) =>
            Assert.That(Railway(On(unit)), Is.EqualTo(deep).Within(0.1f));

        [Test]
        public void WhereTheGroundIsNotKnownItIsEven()
        {
            Assert.That(Railway(new BridgeStand(8f, false)), Is.EqualTo(21f).Within(1e-3f));
            Assert.That(Railway(new BridgeStand(8f, true)), Is.EqualTo(26f).Within(1e-3f));
            Assert.That(PileDepths.Piles(null, 21f, 5f), Is.EqualTo(26f));
            Assert.That(BridgeFoundations.Monorail(new BridgeStand(8f, false)).Depth, Is.EqualTo(15f));
        }

        [Test]
        public void ARiverWashesSoilAwayButNotRock()
        {
            Assert.That(Railway(On(GeologyUnit.ClayVale, water: true)), Is.GreaterThan(Railway(On(GeologyUnit.ClayVale)) + 2f));
            Assert.That(Railway(On(GeologyUnit.Limestone, water: true)), Is.EqualTo(Railway(On(GeologyUnit.Limestone))));
        }

        [Test]
        public void FillHoldsNothingAndIsPiledThrough()
        {
            // The same ground under 10 m of fill.
            float bare = PileDepths.Piles(Ground(GeologyUnit.DuneSand), 21f, 0f), filled = PileDepths.Piles(Ground(GeologyUnit.DuneSand, 40f), 21f, 0f);
            Assert.That(filled, Is.GreaterThan(bare + 5f));
            Assert.That(filled, Is.LessThanOrEqualTo(PileDepths.MaxDepth));
        }

        [Test]
        public void ASmallRoadPierStandsOnAFootingOnlyWhereTheGroundCarriesIt()
        {
            foreach (GeologyUnit firm in new[] { GeologyUnit.Granite, GeologyUnit.Limestone, GeologyUnit.GlacialTill })
            {
                Assert.That(BridgeFoundations.IsSpread(10f, 30f, On(firm), false), Is.True, firm.ToString());
                Assert.That(Depth(BridgeSupport.Pier, 10f, 30f, On(firm), false), Is.LessThanOrEqualTo(PileDepths.MaxDig + PileDepths.FootingIn), firm.ToString());
            }

            // Dug through 4 m of peat to the till; a marsh's peat ends too far down.
            Assert.That(Depth(BridgeSupport.Pier, 10f, 30f, On(GeologyUnit.PeatBog), false), Is.EqualTo(5f).Within(1e-3f));
            Assert.That(BridgeFoundations.IsSpread(10f, 30f, On(GeologyUnit.CoastalMarsh), false), Is.False);
            Assert.That(Depth(BridgeSupport.Pier, 10f, 30f, On(GeologyUnit.CoastalMarsh), false), Is.GreaterThan(10f), "on piles");
        }

        [Test]
        public void EveryFoundationIsWithinReasonInEveryGround()
        {
            foreach (GeologyUnit unit in System.Enum.GetValues(typeof(GeologyUnit)))
            {
                foreach (BridgeSupport support in System.Enum.GetValues(typeof(BridgeSupport)))
                {
                    foreach (float span in new[] { 10f, 80f, 600f, 2000f })
                    {
                        foreach (bool water in new[] { false, true })
                        {
                            float deep = Depth(support, 20f, span, On(unit, water), false);
                            Assert.That(deep, Is.InRange(2.5f, PileDepths.MaxDepth), $"{support} of {span} m on {unit}");
                            Assert.That(Depth(support, 20f, span, On(unit, water), false), Is.EqualTo(deep), "the same every time");
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ in the way or not

        static readonly UndergroundOwner Works = new UndergroundOwner(UndergroundKind.Tunnel, -1);

        /// <summary>Whether a tunnel 10 m wide and 7 m high along the map's x at <paramref name="z"/>, its middle <paramref name="deep"/> metres down, is refused.</summary>
        static bool Refused(UndergroundVolume foundation, float z, float deep) => ClashCheck.Judge(
            new[] { new UndergroundVolume(Works, new Vector3(-300f, -deep, z), new Vector3(300f, -deep, z), 5f, 3.5f) },
            new List<UndergroundVolume> { foundation }, UndergroundKind.Tunnel).Blocked;

        static UndergroundVolume Under(BridgeFoundationSize size, int detail = BridgeUnderground.BuiltDetail) =>
            BridgeUnderground.Volume(9, 0f, 0f, new Vector2(0f, 1f), size, null, detail);

        [Test]
        public void ATunnelPassesUnderAPierOnRockWhereOneInClayStopsIt()
        {
            UndergroundVolume rock = Under(BridgeFoundations.Size(BridgeSupport.Pier, 12f, 30f, On(GeologyUnit.Granite), true, false));
            UndergroundVolume clay = Under(BridgeFoundations.Size(BridgeSupport.Pier, 12f, 30f, On(GeologyUnit.ClayVale), true, false));
            Assert.That(Refused(rock, 0f, 14f), Is.False, "under the footing");
            Assert.That(Refused(rock, 0f, 3f), Is.True, "through the footing");
            Assert.That(Refused(clay, 0f, 14f), Is.True, "through the piles");
            Assert.That(Refused(clay, 15f, 14f), Is.False, "beside them");
        }

        [Test]
        public void ATunnelIsRefusedInAMonorailsPierAndPassesBesideIt()
        {
            UndergroundVolume pier = Under(BridgeFoundations.Monorail(On(GeologyUnit.ClayVale)), BridgeUnderground.MonorailDetail);
            Assert.That(BridgeUnderground.IsMonorail(pier.Owner) && BridgeUnderground.IsBuilt(pier.Owner), Is.True);
            Assert.That(AssetUnderground.IsNamed(pier.Owner), Is.True);
            Assert.That(BridgeUnderground.IsMonorail(Under(BridgeFoundations.Monorail(On(GeologyUnit.ClayVale))).Owner), Is.False, "a bridge's");
            Assert.That(Refused(pier, 0f, 10f), Is.True);
            Assert.That(Refused(pier, 15f, 10f), Is.False, "between two piers 30 m apart");
            Assert.That(Refused(Under(BridgeFoundations.Monorail(On(GeologyUnit.Limestone)), BridgeUnderground.MonorailDetail), 0f, 10f), Is.False, "under a footing on rock");
        }

        [Test]
        public void ATunnelIsRefusedInASwingBridgesPivotPierAndPassesBesideIt()
        {
            var footings = new List<BridgeFooting>();
            BridgeFoundations.Footings(new[] { new BridgeSpan(0f, 76f, BridgeType.Swing) }, footings);
            BridgeFooting pivot = footings.Find(f => f.Support == BridgeSupport.Pivot);
            Assert.That(pivot.Along, Is.EqualTo(38f), "under the middle of the span");

            // Tacoma's 11th Street bridge of 1894: 76 m long and 10.4 m wide, on a cylinder 10.4 m across.
            BridgeFoundationSize size = BridgeFoundations.Size(pivot.Support, 10.4f, pivot.Span, On(GeologyUnit.Alluvium, water: true), false, false);
            Assert.That(size.Across, Is.EqualTo(10.4f).Within(0.1f));
            Assert.That(size.Along, Is.EqualTo(size.Across));
            Assert.That(Refused(Under(size), 0f, 10f), Is.True);
            Assert.That(Refused(Under(size), 19f, 10f), Is.False, "between it and the end of the span");
        }
    }
}
