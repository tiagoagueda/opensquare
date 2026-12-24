using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>Switch sizes, bends and service-track limits without Unity (#1147, #1154, #1116, #1111).</summary>
    public class RailSwitchTests
    {
        static SwitchSize Size(byte index) => RailSwitches.Of(index).Value;

        [Test]
        public void FasterLinesGetLongerSwitches()
        {
            RailRules rules = RailRules.Default();
            byte metro = RailSwitches.ForLine(RailKind.Metro, 90f / 3.6f, rules: rules);
            byte commuter = RailSwitches.ForLine(RailKind.Commuter, 120f / 3.6f, rules: rules);
            byte main = RailSwitches.ForLine(RailKind.Heavy, 160f / 3.6f, rules: rules);
            byte high = RailSwitches.ForLine(RailKind.HighSpeed, 300f / 3.6f, rules: rules);
            Assert.That(Size(commuter).Name, Is.EqualTo("1:12"));
            Assert.That(Size(main).Name, Is.EqualTo("1:18.5"));
            Assert.That(Size(high).Name, Is.EqualTo("1:42"));
            Assert.That(Size(metro).Length, Is.LessThanOrEqualTo(Size(commuter).Length));
            Assert.That(Size(high).Length, Is.GreaterThan(Size(main).Length));
            Assert.That(Size(high).Radius, Is.GreaterThanOrEqualTo(rules.Kind(RailKind.HighSpeed).AbsoluteMinRadius), "no tighter than the line's least radius");
            Assert.That(Size(RailSwitches.ForLine(RailKind.LightRail, 50f / 3.6f, tram: true, rules: rules)).Tram, Is.True, "trams in the street get tram switches");
        }

        [Test]
        public void ALongSwitchKeepsMoreSpeedOnTheBranch()
        {
            RailRules rules = RailRules.Default();
            float previous = 0f;
            for (byte s = 3; s <= RailSwitches.Sizes.Length; s++)
            {
                float speed = RailSwitches.DivergingSpeed(s, RailKind.Heavy, rules);
                Assert.That(speed, Is.GreaterThan(previous), RailSwitches.Sizes[s - 1].Name);
                Assert.That(speed, Is.LessThanOrEqualTo(RailSwitches.Sizes[s - 1].DivergingKmh / 3.6f + 1e-3f));
                Assert.That(speed, Is.LessThanOrEqualTo(rules.LevelCurveSpeed(RailKind.Heavy, RailSwitches.Sizes[s - 1].Radius) + 1e-3f), "no faster than its curve with no cant");
                previous = speed;
            }

            Assert.That(RailSwitches.DivergingSpeed(4, RailKind.Heavy, rules) * 3.6f, Is.EqualTo(40f).Within(0.5f), "a 1:9 switch at 40 km/h");
            Assert.That(RailSwitches.DivergingSpeed(0, RailKind.Heavy, rules), Is.EqualTo(float.PositiveInfinity), "no switch, no limit");
        }

        [Test]
        public void ASwitchLaysItsBladesBeforeItsFrog()
        {
            foreach (SwitchSize size in RailSwitches.Sizes)
            {
                byte index = (byte)(System.Array.IndexOf(RailSwitches.Sizes, size) + 1);
                SwitchLayout layout = RailSwitches.Layout(index, RailRules.StandardGaugeMm);
                Assert.That(layout.Toe, Is.EqualTo(0f));
                Assert.That(layout.BladeHeel, Is.GreaterThan(0f).And.LessThan(layout.FrogNose), size.Name);
                Assert.That(layout.CheckRailFrom, Is.LessThan(layout.FrogNose).And.GreaterThanOrEqualTo(layout.BladeHeel), size.Name);
                Assert.That(layout.CheckRailTo, Is.GreaterThan(layout.FrogNose).And.LessThanOrEqualTo(layout.End), size.Name);
                Assert.That(layout.End, Is.EqualTo(size.Length));
            }

            // A 1:9 switch's frog about 23 m from its toe: where the roads, spreading as x² / 2R, are a gauge apart.
            Assert.That(RailSwitches.Layout(4, RailRules.StandardGaugeMm).FrogNose, Is.EqualTo(23.35f).Within(0.5f));
            Assert.That(RailSwitches.Layout(0, RailRules.StandardGaugeMm).End, Is.EqualTo(0f));
        }

        [Test]
        public void ABendNeedsRoomAlongBothArms()
        {
            Assert.That(RailBends.TangentLength(90f, 190f), Is.EqualTo(190f).Within(0.01f));
            Assert.That(RailBends.TangentLength(0f, 190f), Is.EqualTo(0f));
            Assert.That(RailBends.RadiusFor(RailBends.TangentLength(40f, 300f), 40f), Is.EqualTo(300f).Within(0.01f));
            Assert.That(RailBends.RadiusFor(10f, 0f), Is.EqualTo(float.PositiveInfinity));

            // At 30° exactly, as just under (#1154).
            Assert.That(RailBends.WithinSwitch(30f), Is.True);
            Assert.That(RailBends.WithinSwitch(30.0001f), Is.True);
            Assert.That(RailBends.WithinSwitch(31f), Is.False);
            Assert.That(RailBends.WideEnough(188f, 190f), Is.True, "float noise and track offsets");
            Assert.That(RailBends.WideEnough(150f, 190f), Is.False);

            // A tram takes a street corner, not a hairpin (#1142).
            Assert.That(90f, Is.LessThanOrEqualTo(RailBends.TramMaxTurnDegrees));
            Assert.That(125f, Is.GreaterThan(RailBends.TramMaxTurnDegrees));
        }

        [Test]
        public void AShortImportedTurnoutPieceIsJudgedByItsMeanRadius()
        {
            // #1116: 10 m of track turning 3° is a 190 m curve on average, whatever kink its few points make.
            Assert.That(RailBends.AverageRadius(10f, 3f), Is.EqualTo(191f).Within(1f));
            Assert.That(RailBends.AverageRadius(10f, 0f), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void StationAndYardTracksCurveTighterAndRunSlower()
        {
            RailRules rules = RailRules.Default();
            Assert.That(RailRules.IsServiceTrack("yard"), Is.True);
            Assert.That(RailRules.IsServiceTrack("siding"), Is.True);
            Assert.That(RailRules.IsServiceTrack("crossover"), Is.True);
            Assert.That(RailRules.IsServiceTrack("spur"), Is.True);
            Assert.That(RailRules.IsServiceTrack(null), Is.False);
            Assert.That(RailRules.IsServiceTrack("tourism"), Is.False);

            // A main line's service limit is 100 m (#1363, Tiago's choice), far under the open line's 190 m; Alcântara-Terra's
            // tightest station track, 99 m, is imported a metre wider.
            float service = rules.ServiceMinRadius(RailKind.Heavy, RailRules.IberianGaugeMm);
            Assert.That(service, Is.EqualTo(100f));
            Assert.That(service, Is.LessThan(rules.MinCurveRadius(RailKind.Heavy, 0f, RailRules.IberianGaugeMm)));
            Assert.That(rules.ServiceMinRadius(RailKind.LightRail), Is.LessThanOrEqualTo(rules.MinCurveRadius(RailKind.LightRail, 0f)));

            float line = 160f / 3.6f;
            Assert.That(rules.TrackSpeed(line, serviceTrack: true), Is.EqualTo(rules.ServiceTrackSpeed));
            Assert.That(rules.TrackSpeed(line, serviceTrack: false), Is.EqualTo(line));
            Assert.That(rules.TrackSpeed(line, serviceTrack: true, maxspeedKmh: 60f), Is.EqualTo(60f / 3.6f).Within(1e-4f), "OSM's maxspeed when it has one");
            Assert.That(rules.TrackSpeed(line, serviceTrack: false, maxspeedKmh: 300f), Is.EqualTo(line), "never above the line's");
            Assert.That(rules.Clone().ServiceTrackSpeed, Is.EqualTo(rules.ServiceTrackSpeed));
        }

        [Test]
        public void TrainsChangingEndsJoinBothWaysOfATrack()
        {
            // Two pieces of double track, 0 → 1 one way (vertices 0, 2) and 3 → 1 the other (vertices 3, 1); vertex 4 is not track.
            var segment = new List<int> { 0, 0, 1, 1, -1 };
            var ahead = new List<bool> { true, false, true, false, true };
            var from = new List<int> { 0, 3 };
            var to = new List<int> { 2, 1 };
            int added = TrackReversals.Add(segment, ahead, from, to);
            Assert.That(added, Is.EqualTo(4));
            new DirectedGraph(5, from, to).StronglyConnected(out int parts);
            Assert.That(parts, Is.EqualTo(2), "the four track vertices are one part; the road vertex is alone");
        }

        [Test]
        public void ABranchGetsTheLongestSwitchThatFitsBeforeTheNextJunction()
        {
            // #1147: a high-speed line wants a 1:42 (155 m); with 120 m of room it gets a 1:26.5 (95 m), with 60 m none.
            RailRules rules = RailRules.Default();
            byte wanted = RailSwitches.ForLine(RailKind.HighSpeed, 300f / 3.6f, rules: rules);
            Assert.That(Size(wanted).Name, Is.EqualTo("1:42"));
            Assert.That(RailSwitches.Fitting(wanted, 400f, RailKind.HighSpeed, out _, rules), Is.EqualTo(wanted), "room enough for the line's own");
            byte fits = RailSwitches.Fitting(wanted, 120f, RailKind.HighSpeed, out byte smallest, rules);
            Assert.That(Size(fits).Name, Is.EqualTo("1:26.5"));
            Assert.That(RailSwitches.Fitting(wanted, 60f, RailKind.HighSpeed, out _, rules), Is.EqualTo(0), "the track tool refuses");
            Assert.That(Size(smallest).Radius, Is.GreaterThanOrEqualTo(rules.Kind(RailKind.HighSpeed).AbsoluteMinRadius), "never a curve the line may not take");

            // A commuter line's 1:9 fits in 30 m; never a tram switch.
            byte commuter = RailSwitches.Fitting(RailSwitches.ForLine(RailKind.Commuter, 120f / 3.6f, rules: rules), 30f, RailKind.Commuter, out _, rules);
            Assert.That(commuter, Is.GreaterThan(0));
            Assert.That(Size(commuter).Tram, Is.False);
        }

        [Test]
        public void LongerSwitchesCostMore()
        {
            RailRules rules = RailRules.Default();
            long previous = 0;
            for (byte s = 3; s <= RailSwitches.Sizes.Length; s++)
            {
                long price = RailSwitches.PriceCents(s, RailKind.Heavy, rules);
                Assert.That(price, Is.GreaterThan(previous), RailSwitches.Sizes[s - 1].Name);
                previous = price;
            }

            Assert.That(RailSwitches.PriceCents(0, RailKind.Heavy, rules), Is.EqualTo(0));
            Assert.That(RailSwitches.PriceCents(4, RailKind.Heavy, rules),
                Is.EqualTo((long)System.Math.Round(Size(4).Length * RailSwitches.PriceTrackMetresPerMetre * rules.Kind(RailKind.Heavy).CostPerTrackMetreCents)));
        }

        [Test]
        public void TheTrackToolsSwitchChoiceRunsThroughTheSizesTheLineMayTake()
        {
            // #1147: the game's (0), then each size the kind may take, shortest first, then the game's again.
            RailRules rules = RailRules.Default();
            var seen = new System.Collections.Generic.List<byte>();
            byte choice = 0;
            do
            {
                choice = RailSwitches.NextChoice(choice, RailKind.Heavy, rules);
                seen.Add(choice);
            }
            while (choice != 0 && seen.Count < 20);

            Assert.That(seen[seen.Count - 1], Is.EqualTo((byte)0), "back to the game's");
            Assert.That(seen.Count, Is.GreaterThan(2));
            for (int i = 0; i + 1 < seen.Count - 1; i++) Assert.That(seen[i + 1], Is.GreaterThan(seen[i]), "shortest first");
            foreach (byte s in seen)
            {
                if (s == 0) continue;
                Assert.That(Size(s).Tram, Is.False, "no tram switch on a railway");
            }

            Assert.That(seen, Has.Member(RailSwitches.ForLine(RailKind.Heavy, 160f / 3.6f, false, rules)), "the line's own is among them");
        }
    }
}
