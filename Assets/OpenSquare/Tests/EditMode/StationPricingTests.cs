using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Station and station-track prices as pure functions (#1395, #1378 station part): platforms by level, turnouts at 2.5 times track plus a point end, signalling counted from the layout, markups, upkeep and regions.</summary>
    public class StationPricingTests
    {
        GameSetup m_Setup;
        readonly PriceFactors m_Eu = new PriceFactors();

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            PriceFactors.Current = null;
            StationPartCosts.Current = null;
            SignallingCosts.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            PriceFactors.Current = null;
            StationPartCosts.Current = null;
            SignallingCosts.Current = null;
        }

        [Test]
        public void ATurnoutIsItsTrackAtTwoAndAHalfTimesPlusAPointEnd()
        {
            RailRules rules = RailRules.Default();
            byte size = 4;
            long perMetre = rules.Kind(RailKind.Heavy).CostPerTrackMetreCents;
            long track = (long)System.Math.Round(RailSwitches.Of(size).Value.Length * 2.5 * perMetre);
            Assert.That(StationPricing.TurnoutTrackCents(size, RailKind.Heavy, rules), Is.EqualTo(track), "X5: 2.5 times, not 3");
            Assert.That(StationPricing.TurnoutCents(size, RailKind.Heavy, false, false, m_Eu, rules), Is.EqualTo(track + 30_000_000L), "point end €250 k + 20 % design");
            Assert.That(StationPricing.TurnoutCents(size, RailKind.Heavy, true, false, m_Eu, rules), Is.EqualTo(track + 30_000_000L + 4_800_000L), "overhead over the turnout €40 k + 20 %");
            Assert.That(StationPricing.TurnoutCents(size, RailKind.Heavy, false, true, m_Eu, rules), Is.EqualTo(track + 37_500_000L), "+30 % on a live line");
            Assert.That(StationPricing.TurnoutCents(0, RailKind.Heavy, false, false, m_Eu, rules), Is.EqualTo(0), "no switch, no price");
        }

        [Test]
        public void ATurnoutKeepsAThreePercentUpkeepOnItsTrackAndTheItemsOwnOnTheRest()
        {
            RailRules rules = RailRules.Default();
            long track = StationPricing.TurnoutTrackCents(4, RailKind.Heavy, rules);
            long upkeep = StationPricing.TurnoutUpkeepCentsPerYear(4, RailKind.Heavy, false, m_Eu, rules);
            Assert.That(upkeep, Is.EqualTo(track * 3 / 100 + 25_000_000L * 4 / 100), "S5: 3 % of the track; the point end 4 % of €250 k");
            Assert.That(StationPricing.TurnoutUpkeepCentsPerYear(0, RailKind.Heavy, false, m_Eu, rules), Is.EqualTo(0));
        }

        [Test]
        public void TheTurnoutFactorComesFromTheRuleset()
        {
            SignallingCosts s = SignallingCosts.Default();
            s.TurnoutTrackFactorBp = 30_000;
            SignallingCosts.Current = s;
            RailRules rules = RailRules.Default();
            Assert.That(RailSwitches.PriceTrackMetresPerMetre, Is.EqualTo(3f));
            Assert.That(RailSwitches.PriceCents(4, RailKind.Heavy, rules),
                Is.EqualTo((long)System.Math.Round(RailSwitches.Of(4).Value.Length * 3.0 * rules.Kind(RailKind.Heavy).CostPerTrackMetreCents)));
        }

        [Test]
        public void APlatformCostsMoreOnAViaductAndMostUnderground()
        {
            // The research's small station: 160 m by 3.5 m at 760 mm.
            long surface = StationPricing.PlatformCents(160f, 3.5f, 760, StationLevel.Surface, factors: m_Eu);
            Assert.That(surface, Is.EqualTo(110_400_000L));
            long viaduct = StationPricing.PlatformCents(160f, 3.5f, 760, StationLevel.Elevated, factors: m_Eu);
            Assert.That(viaduct - surface, Is.EqualTo((long)System.Math.Round(160 * 3.5 * 375_000)), "viaduct widening €3 750 a m² of deck");
            long deep = StationPricing.PlatformCents(160f, 3.5f, 760, StationLevel.Underground, 12f, m_Eu);
            long box = (long)System.Math.Round(160 * 3.5 * 12 * 60_000);
            long systems = 160L * 4_500_000;
            Assert.That(deep - surface, Is.EqualTo(box + systems), "the box per m³ and the systems per m, nothing for signalling (X6)");
            Assert.That(StationPricing.StationSystemsCents(100f, m_Eu), Is.EqualTo(450_000_000L), "€45 000 a metre");
        }

        [Test]
        public void PartsTakeTheirMeasureTheHeightFactorAndTheRegion()
        {
            Assert.That(StationPricing.PartCents(StationPartKeys.Lift, new PartMeasure(rise: 6f), 0, m_Eu), Is.EqualTo((350_000 + 6 * 60_000) * 100L));
            Assert.That(StationPricing.PartCents(StationPartKeys.Stairs, new PartMeasure(rise: 4f), 0, m_Eu), Is.EqualTo(4 * 6_400 * 100L));
            long low = StationPricing.PartCents(StationPartKeys.Platform, new PartMeasure(length: 100f, area: 350f), 300, m_Eu);
            long high = StationPricing.PartCents(StationPartKeys.Platform, new PartMeasure(length: 100f, area: 350f), 920, m_Eu);
            Assert.That(high * 6_000, Is.EqualTo(low * 12_500).Within(12_500), "height factors 0.6 and 1.25");
            long lift = StationPricing.PartCents(StationPartKeys.Lift, new PartMeasure(rise: 6f), 0, m_Eu);
            long india = StationPricing.PartCents(StationPartKeys.Lift, new PartMeasure(rise: 6f), 0, new PriceFactors { CivilBp = 3_000, EquipmentBp = 6_000 });
            Assert.That(india, Is.LessThan(lift / 2), "regional factors on civil and equipment");
            Assert.That(StationPricing.PartUpkeepCentsPerYear(StationPartKeys.Lift, lift, m_Eu), Is.EqualTo(1_500_000L), "€15 000 a year");
        }

        [Test]
        public void SpreadingTracksForAnIslandCostsTheTrackAndWireAgain()
        {
            RailRules rules = RailRules.Default();
            RailKindRules k = rules.Kind(RailKind.Heavy);
            long expected = (long)System.Math.Round((k.CostPerTrackMetreCents + k.OverheadPerTrackMetreCents) * 200.0 * 2 * 1.2);
            Assert.That(StationPricing.SpreadTrackCents(200f, RailKind.Heavy, 2, rules), Is.EqualTo(expected));
        }

        [Test]
        public void TheCounterMatchesTheRulesTheSignalsAreDrawnBy()
        {
            var lanes = new List<SignalLane>
            {
                // A lane after a junction: an entrance signal; it splits at its end: a home signal, and the main signal behind is too near for a distant-free approach.
                new SignalLane { Length = 120f, RailKind = (byte)(RailKind.Heavy + 1), RailTurnIn = true, AfterJunction = true, RailTurnsOut = 2, LineMetresPerSecond = 40f, MetresToMainSignal = 80f, Wired = true },
                // A siding's exit: a shunting signal.
                new SignalLane { Length = 300f, RailKind = (byte)(RailKind.Heavy + 1), RailTurnIn = false, RailTurnsOut = 1, LineMetresPerSecond = 5f, MetresToMainSignal = float.PositiveInfinity },
            };
            SignalCounts c = StationPricing.Count(lanes, turnouts: 2);
            Assert.That(c.MainSignals, Is.EqualTo(2), "entrance and home");
            Assert.That(c.DistantSignals, Is.EqualTo(1), "80 m is less than the braking distance at 40 m/s");
            Assert.That(c.ShuntingSignals, Is.EqualTo(1));
            Assert.That(c.PointEnds, Is.EqualTo(2));
            Assert.That(c.OhleTurnouts, Is.EqualTo(1));
            Assert.That(c.Sections, Is.EqualTo(c.Signals + 2), "one section per signal and per point end");
            Assert.That(c.Interlockings, Is.EqualTo(1));
            Assert.That(StationPricing.Count(new List<SignalLane>()).Interlockings, Is.EqualTo(0), "nothing signalled, no interlocking");
        }

        [Test]
        public void MetroTrackRunsOnMovingBlocksWithNoDistantSignalsOrPlainRunSignals()
        {
            var lanes = new List<SignalLane>
            {
                new SignalLane { Length = 400f, RailKind = (byte)(RailKind.Metro + 1), RailTurnIn = true, AfterJunction = false, SinceLastSignal = 5_000f, LineMetresPerSecond = 20f, MetresToMainSignal = 50f },
            };
            SignalCounts c = StationPricing.Count(lanes);
            Assert.That(c.MainSignals, Is.EqualTo(0));
            Assert.That(c.DistantSignals, Is.EqualTo(0));
        }

        [Test]
        public void ALoopStationsSignallingCostsWhatTheResearchSays()
        {
            // 4 main signals, 2 point ends, 6 sections, one interlocking: 1.5 M + 0.8 M + 0.5 M + 0.24 M = €3.04 M; +20 % design.
            var n = new SignalCounts { MainSignals = 4, PointEnds = 2, Interlockings = 1 };
            Assert.That(n.Sections, Is.EqualTo(6));
            Assert.That(StationPricing.SignallingCents(n, false, false, m_Eu), Is.EqualTo(304_000_000L * 12 / 10));
            Assert.That(StationPricing.SignallingCents(n, true, false, m_Eu), Is.EqualTo(304_000_000L * 15 / 10), "+30 % on a live line");
            long relay = StationPricing.SignallingCents(n, false, true, m_Eu);
            Assert.That(relay - StationPricing.SignallingCents(n, false, false, m_Eu), Is.EqualTo(150_000_000L * 12 / 10 * 3 / 10), "a relay interlocking costs 1.3 times");
            // India: the civil factor takes the signalling (X7).
            Assert.That(StationPricing.SignallingCents(n, false, false, new PriceFactors { CivilBp = 3_000, EquipmentBp = 6_000 }), Is.EqualTo(304_000_000L * 12 / 10 * 3 / 10));
            Assert.That(StationPricing.SignallingCents(default, true, false, m_Eu), Is.EqualTo(0));
        }

        [Test]
        public void SignallingUpkeepIsAShareOfThePriceWithoutMarkups()
        {
            var n = new SignalCounts { MainSignals = 2, Interlockings = 1 };
            // interlocking 3 % of €1.5 M, 2 signals 3 % of €200 k, 2 sections 3 % of €40 k.
            Assert.That(StationPricing.SignallingUpkeepCentsPerYear(n, false, m_Eu), Is.EqualTo((150_000_000L + 2 * 20_000_000L + 2 * 4_000_000L) * 3 / 100));
        }

        [Test]
        public void TrainProtectionAndCbtcArePricedPerMetre()
        {
            Assert.That(StationPricing.TrainProtectionCents(2, 1000f, 1, false, m_Eu), Is.EqualTo((11_000L * 1000 + 50_000_000L) * 12 / 10));
            Assert.That(StationPricing.TrainProtectionCents(0, 1000f, 1, false, m_Eu), Is.EqualTo(0));
            Assert.That(StationPricing.CbtcCents(1000f, false, m_Eu), Is.EqualTo(75_000L * 1000 * 12 / 10));
            Assert.That(StationPricing.WithMarkups(1_000, true), Is.EqualTo(1_500));
        }

        [Test]
        public void APresetNeverIncludesTheThroat()
        {
            foreach (string key in new[] { SignallingKeys.Interlocking, SignallingKeys.MainSignal, SignallingKeys.PointEnd, SignallingKeys.Section, SignallingKeys.ShuntingSignal })
            {
                Assert.That(StationPricing.IsThroatItem(key), Is.True, key);
            }

            Assert.That(StationPricing.IsThroatItem(StationPartKeys.Platform), Is.False);
            Assert.That(StationPricing.IsThroatItem(SignallingKeys.LevelCrossingHalf), Is.False);
        }
    }
}
