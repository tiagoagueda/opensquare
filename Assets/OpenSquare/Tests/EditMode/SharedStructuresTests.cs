using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Structures carrying more than one kind of transport (issue #34): decks
    /// side by side and on two levels, the strictest limits of what they
    /// carry, their price, room for a lower deck, and wires in road tunnels.
    /// </summary>
    public class SharedStructuresTests
    {
        static readonly BridgeRules Rules = BridgeRules.Default();

        // A 12 m avenue (4.5 m headroom, 8 % grade) and a 10 m double-track main line under wire (6 m, 1.25 %, 1,000 m curves).
        static readonly DeckUse Road = new DeckUse(false, 12f, 4.5f, 0.08f);
        static readonly DeckUse Rail = new DeckUse(true, 10f, 6f, 0.0125f, 1000f);

        [Test]
        public void DecksSideBySideKeepABarrierBetween()
        {
            Assert.That(SharedStructures.SideOffset(12f, 10f), Is.EqualTo(6f + SharedStructures.Barrier + 5f).Within(1e-4f));
            Assert.That(SharedStructures.Rise(Road, Rail, StructureLevel.Beside, 1.5f), Is.EqualTo(0f));
        }

        [Test]
        public void ADoubleDeckLeavesTheLowerDecksHeadroomAndTheUpperDecksDepth()
        {
            // The railway under the road: its 6 m under wire and the road deck's 1.5 m.
            Assert.That(SharedStructures.Rise(Road, Rail, StructureLevel.Below, 1.5f), Is.EqualTo(-7.5f).Within(1e-4f));
            // A road over a railway viaduct: the railway's 6 m under it.
            Assert.That(SharedStructures.Rise(Rail, Road, StructureLevel.Above, 1.5f), Is.EqualTo(7.5f).Within(1e-4f));
            // A railway over a road: the road's 4.5 m.
            Assert.That(SharedStructures.Rise(Road, Rail, StructureLevel.Above, 1.5f), Is.EqualTo(6f).Within(1e-4f));
        }

        [Test]
        public void AStructureKeepsToTheStrictestOfWhatItCarries()
        {
            Assert.That(SharedStructures.GradeLimit(Road, Rail), Is.EqualTo(0.0125f));
            Assert.That(SharedStructures.LeastRadius(Road, Rail), Is.EqualTo(1000f));
            Assert.That(SharedStructures.CheckLine(Road, Rail, 0.01f, 2000f), Is.EqualTo(ShareProblem.None));
            // A road bridge climbing 4 %: fine for the road, too steep for the railway.
            Assert.That(SharedStructures.CheckLine(Road, Road, 0.04f, 300f), Is.EqualTo(ShareProblem.None));
            Assert.That(SharedStructures.CheckLine(Road, Rail, 0.04f, 2000f), Is.EqualTo(ShareProblem.TooSteep));
            Assert.That(SharedStructures.CheckLine(Road, Rail, 0.01f, 300f), Is.EqualTo(ShareProblem.TooTight));
        }

        [Test]
        public void NoDeckIsBuiltOntoAnEdgeWhereArchesOrTrussesStand()
        {
            bool Holds(BridgeType type, BridgeForm form, bool above = false) => Rules.FormOf(type, form).HoldsEdge(above);
            Assert.That(Holds(BridgeType.Viaduct, BridgeForm.Standard), Is.False);
            Assert.That(Holds(BridgeType.Girder, BridgeForm.DeckTruss), Is.False, "its trusses are under the deck");
            Assert.That(Holds(BridgeType.Arch, BridgeForm.Standard), Is.False, "under the deck");
            Assert.That(Holds(BridgeType.Arch, BridgeForm.Standard, above: true), Is.True);
            Assert.That(Holds(BridgeType.Arch, BridgeForm.NetworkArch, above: true), Is.True);
            Assert.That(Holds(BridgeType.Girder, BridgeForm.ThroughTruss), Is.True);
            Assert.That(Holds(BridgeType.Girder, BridgeForm.HalfThroughGirder), Is.True);
        }

        [Test]
        public void OnlySomeSpansTakeASecondLevel()
        {
            foreach (BridgeType type in new[] { BridgeType.Viaduct, BridgeType.Girder, BridgeType.Arch, BridgeType.CableStayed, BridgeType.Suspension })
            {
                Assert.That(SharedStructures.CanCarry(type, false, StructureLevel.Beside), Is.True, type.ToString());
            }

            // Under the deck: a suspension bridge's truss takes a railway (Lisbon); an arch's ribs and columns fill the space.
            Assert.That(SharedStructures.CanCarry(BridgeType.Suspension, false, StructureLevel.Below), Is.True);
            Assert.That(SharedStructures.CanCarry(BridgeType.Arch, false, StructureLevel.Below), Is.False);
            Assert.That(SharedStructures.CanCarry(BridgeType.Arch, true, StructureLevel.Below), Is.True);

            // Over it: nothing may stand above the deck.
            Assert.That(SharedStructures.CanCarry(BridgeType.Girder, false, StructureLevel.Above), Is.True);
            Assert.That(SharedStructures.CanCarry(BridgeType.CableStayed, false, StructureLevel.Above), Is.False);
            Assert.That(SharedStructures.CanCarry(BridgeType.Arch, true, StructureLevel.Above), Is.False);
        }

        [Test]
        public void ASecondLevelGoesByTheDesignOfTheBridge()
        {
            bool Can(string key, StructureLevel level, float span = 120f, float needs = 8f, float width = 20f) =>
                SharedStructures.CanCarry(Rules.FormByKey(key), false, level, span, needs, width);

            // Nothing over trusses or girders beside the deck; under them there is room.
            foreach (string key in new[] { "through_truss", "pony_truss", "cantilever_truss", "covered_bridge", "panel_bridge", "glulam_truss" })
            {
                Assert.That(Can(key, StructureLevel.Above), Is.False, key);
                Assert.That(Can(key, StructureLevel.Below), Is.True, key);
            }

            // Under the deck of a deck truss the trusses fill the space; its road is open above.
            Assert.That((Can("deck_truss", StructureLevel.Below), Can("deck_truss", StructureLevel.Above)), Is.EqualTo((false, true)));
            Assert.That((Can("steel_trestle", StructureLevel.Below), Can("steel_trestle", StructureLevel.Above)), Is.EqualTo((false, true)));

            // Two decks: the second goes inside, where the trusses are deep enough for it, and nowhere else.
            Assert.That(Can("double_deck_truss", StructureLevel.Below), Is.True);
            Assert.That(Can("double_deck_truss", StructureLevel.Below, span: 60f), Is.False, "5.5 m deep trusses do not hold two decks 8 m high");
            Assert.That(Can("double_deck_truss", StructureLevel.Above), Is.False);

            foreach (string key in new[] { "stress_ribbon", "floating", "stone_arch" }) Assert.That(Can(key, StructureLevel.Below), Is.False, key);
            Assert.That((Can("stress_ribbon", StructureLevel.Above), Can("floating", StructureLevel.Above)), Is.EqualTo((false, false)));

            // Beside: no wider in all than the design carries.
            Assert.That((Can("pony_truss", StructureLevel.Beside, width: 15f), Can("pony_truss", StructureLevel.Beside, width: 16f)), Is.EqualTo((true, false)));
            Assert.That(Can("viaduct", StructureLevel.Beside, width: 60f), Is.True);

            // The types' first designs, which every older bridge has, take what they took.
            foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
            {
                foreach (StructureLevel level in (StructureLevel[])Enum.GetValues(typeof(StructureLevel)))
                {
                    foreach (bool above in new[] { false, true })
                    {
                        Assert.That(SharedStructures.CanCarry(Rules.FormOf(type), above, level, 40f, 8f, 60f), Is.EqualTo(SharedStructures.CanCarry(type, above, level)), $"{type} {level}");
                    }
                }
            }
        }

        [Test]
        public void ASharedDeckCostsLessThanABridgeOfItsOwn()
        {
            const float span = 40f, width = 10f, high = 20f;
            double alone = Rules.SpanCost(BridgeType.Girder, span, width + SharedStructures.Barrier, high);
            double beside = SharedStructures.SpanCost(Rules, BridgeType.Girder, span, width, high, StructureLevel.Beside);
            double deckOnly = Rules.SpanCost(BridgeType.Girder, span, width + SharedStructures.Barrier, 0f);
            Assert.That(beside, Is.LessThan(alone));
            Assert.That(beside, Is.GreaterThan(deckOnly));

            // A second level: its deck and the bracing, no piers, whatever the height.
            double below = SharedStructures.SpanCost(Rules, BridgeType.Girder, span, width, high, StructureLevel.Below);
            Assert.That(below, Is.EqualTo(Rules.SpanCost(BridgeType.Girder, span, width, 0f) * SharedStructures.SecondDeckFactor).Within(1e-6));
            Assert.That(SharedStructures.SpanCost(Rules, BridgeType.Girder, span, width, 60f, StructureLevel.Below), Is.EqualTo(below).Within(1e-6));
            Assert.That(SharedStructures.SpanCost(Rules, BridgeType.Girder, 0f, width, high, StructureLevel.Beside), Is.EqualTo(0.0));

            // A second cell of a tunnel: three quarters of its own dig, none of the fit-out.
            Assert.That(SharedStructures.TunnelCost(100e6, 20e6), Is.EqualTo(60e6).Within(1e-3));
        }

        [Test]
        public void ALowerDeckRunsOnlyWhereItClearsTheGroundAndTheWater()
        {
            // A bridge 400 m long, its deck 40 m up over a valley whose sides rise to 30 m within 100 m of each end,
            // and a river 5 m deep in the middle (surface at 0).
            var stations = new List<BridgeStation>();
            for (int k = 0; k <= 100; k++)
            {
                float x = k * 4f;
                float ground = x < 100f ? 30f * (1f - x / 100f) : x > 300f ? 30f * ((x - 300f) / 100f) : -5f;
                float water = x >= 180f && x <= 220f ? 0f : float.NaN;
                stations.Add(new BridgeStation(x, 40f, x >= 180f && x <= 220f ? -5f : ground, water));
            }

            // 7.5 m under the deck, 6 m clear of the ground: the lowered deck at 32.5 m needs ground under 26.5 m.
            Assert.That(SharedStructures.LowerDeckReach(stations, 0f, 400f, 7.5f, 6f, out float start, out float end), Is.True);
            Assert.That(start, Is.EqualTo(12f).Within(4.01f));
            Assert.That(end, Is.EqualTo(388f).Within(4.01f));

            // Too deep a gap for the valley's floor: no room at all.
            Assert.That(SharedStructures.LowerDeckReach(stations, 0f, 400f, 40f, 6f, out _, out _), Is.False);
        }

        [Test]
        public void WiresInARoadTunnelNeedRoomOverTheRoad()
        {
            Assert.That(TunnelProfiles.WiredClearance(4.5f, false, false), Is.EqualTo(4.5f));
            Assert.That(TunnelProfiles.WiredClearance(4.5f, true, false), Is.EqualTo(TunnelProfiles.TrolleyWireInTunnel + TunnelProfiles.WireSuspension).Within(1e-4f));
            Assert.That(TunnelProfiles.WiredClearance(4.5f, false, true), Is.EqualTo(TunnelProfiles.TramWireInTunnel + TunnelProfiles.WireSuspension).Within(1e-4f));
            Assert.That(TunnelProfiles.WiredClearance(5.5f, true, false), Is.EqualTo(5.5f));

            // The bore grows for them.
            var plain = new RoadTunnelNeeds { Lanes = 2, LaneWidth = 3.5f, Clearance = 4.5f };
            RoadTunnelNeeds wired = plain;
            wired.Clearance = TunnelProfiles.WiredClearance(plain.Clearance, true, false);
            var rules = new TunnelRules();
            TunnelSection a = TunnelProfiles.Road(plain, TunnelShape.Box, TunnelLayout.SingleBore, 500f, DigClass.Soil, rules);
            TunnelSection b = TunnelProfiles.Road(wired, TunnelShape.Box, TunnelLayout.SingleBore, 500f, DigClass.Soil, rules);
            Assert.That(b.InnerHeight, Is.GreaterThan(a.InnerHeight + 0.5f));
        }
    }
}
