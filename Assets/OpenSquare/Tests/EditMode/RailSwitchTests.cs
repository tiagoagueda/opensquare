using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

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

        static IntersectionGeometry.Arm Arm(float degrees, float length) => new IntersectionGeometry.Arm
        {
            // From the node outwards at the angle given, in 2 m steps.
            Centre = Enumerable.Range(0, (int)(length / 2f) + 1)
                .Select(i => new float2(math.cos(math.radians(degrees)), math.sin(math.radians(degrees))) * (i * 2f)).ToArray(),
            LeftHalfWidth = 2f,
            RightHalfWidth = 2f,
            TrackRadius = 190f,
        };

        [Test]
        public void ADrawnRailBendWithNoRoomForItsCurveIsRefusedWithTheNumbers()
        {
            // #1154: a right-angle bend of 190 m track needs about 190 m on each arm; 100 m arms give 45 m.
            var tooShort = new List<IntersectionGeometry.Arm> { Arm(0f, 100f), Arm(90f + 180f, 100f) };
            Assert.That(TrackJunctionRoom.NoRoom(tooShort, 1, out float turn, out float need, out float have), Is.True);
            Assert.That(turn, Is.EqualTo(90f).Within(0.5f));
            Assert.That(need, Is.GreaterThan(have));
            Assert.That(have, Is.EqualTo(45f).Within(0.1f));

            // Long arms, a straight line, and a branch within the switch limit need no refusal.
            Assert.That(TrackJunctionRoom.NoRoom(new List<IntersectionGeometry.Arm> { Arm(0f, 800f), Arm(270f, 800f) }, 1, out _, out _, out _), Is.False);
            Assert.That(TrackJunctionRoom.NoRoom(new List<IntersectionGeometry.Arm> { Arm(0f, 100f), Arm(180f, 100f) }, 1, out _, out _, out _), Is.False);
            Assert.That(TrackJunctionRoom.NoRoom(new List<IntersectionGeometry.Arm> { Arm(0f, 100f), Arm(180f - 30f, 100f) }, 1, out _, out _, out _), Is.False);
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

            // Alcântara-Terra's station tracks of 99-162 m are within a main line's service limit; the open line's 190 m is not.
            float service = rules.ServiceMinRadius(RailKind.Heavy, RailRules.IberianGaugeMm);
            Assert.That(service, Is.LessThan(99f));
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
    }
}
