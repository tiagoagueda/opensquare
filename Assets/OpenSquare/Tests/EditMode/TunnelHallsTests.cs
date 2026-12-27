using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Tunnels widened for bus stations, tram stops and rescue platforms (#1679).</summary>
    public class TunnelHallsTests
    {
        /// <summary>Soil down to a depth, rock below.</summary>
        sealed class Ground : IGroundModel
        {
            readonly float m_Soil;
            public Ground(float soil) => m_Soil = soil;
            public DigClass DigClassAt(float x, float z, float depth) => depth < m_Soil ? DigClass.Soil : DigClass.HardRock;
            public float WaterTableDepth(float x, float z) => 100f;
        }

        static TunnelHallShape Shape(TunnelHallKind kind, float length = 40f, float spacing = 0f) => new TunnelHallShape
        {
            Kind = kind, Length = length, WayHalf = 5f, BoreHalf = 5.5f, Spacing = spacing, Bottom = -1.5f, Top = 6f, PlatformLeft = true, PlatformRight = true,
        };

        static Vector3[] Way(float length, float y, float slope = 0f, float bend = 0f) => new[]
        {
            new Vector3(0f, y - slope * length * 0.5f, -length * 0.5f), new Vector3(bend, y, 0f), new Vector3(0f, y + slope * length * 0.5f, length * 0.5f),
        };

        static TunnelHallPlan Plan(TunnelHallShape shape, float depth, float soil, bool fromSurface = false, bool sea = false, float slope = 0f, float bend = 0f) =>
            TunnelHalls.Plan(shape, Way(shape.Length, -depth, slope, bend), fromSurface, 2f, new Ground(soil), (x, z) => 0f, (x, z) => sea ? 20f : float.NaN,
                DigRates.Current, new TunnelRules());

        [Test]
        public void AStopHasAPlatformEachSideAndBaysMakeItWider()
        {
            TunnelHallPart lanes = TunnelHalls.Parts(Shape(TunnelHallKind.StopLanes)).Single(), bays = TunnelHalls.Parts(Shape(TunnelHallKind.StopBays)).Single();
            Assert.That(lanes.Right, Is.EqualTo(5f + TunnelHalls.PlatformWidth).Within(1e-3f));
            Assert.That(lanes.Left, Is.EqualTo(-lanes.Right).Within(1e-3f));
            Assert.That(bays.Width, Is.EqualTo(lanes.Width + 2f * TunnelHalls.BayWidth).Within(1e-3f));
            Assert.That(lanes.PlatformLeft, Is.EqualTo(TunnelHalls.PlatformWidth));
        }

        [Test]
        public void AOneWayRoadHasAPlatformOnItsKerbSideAlone()
        {
            TunnelHallShape s = Shape(TunnelHallKind.StopLanes);
            s.PlatformLeft = false;
            TunnelHallPart part = TunnelHalls.Parts(s).Single();
            Assert.That(part.Left, Is.EqualTo(-s.BoreHalf));
            Assert.That(part.PlatformLeft, Is.Zero);
            Assert.That(part.PlatformRight, Is.GreaterThan(0f));
        }

        [Test]
        public void TwinBoresInRockKeepTheRockBetweenThem()
        {
            List<TunnelHallPart> parts = TunnelHalls.Parts(Shape(TunnelHallKind.StopLanes, spacing: 20f));
            Assert.That(parts.Count, Is.EqualTo(2));
            Assert.That(parts[1].Left - parts[0].Right, Is.EqualTo(9f).Within(1e-3f));
            Assert.That(parts[0].PlatformLeft > 0f && parts[0].PlatformRight == 0f && parts[1].PlatformRight > 0f, Is.True, "platforms on the outer sides");
            TunnelHallShape box = Shape(TunnelHallKind.StopLanes, spacing: 20f);
            box.Box = true;
            Assert.That(TunnelHalls.Parts(box).Count, Is.EqualTo(1), "a pit is dug whole");
        }

        [Test]
        public void RescuePlatformsLieBetweenTheBores()
        {
            List<TunnelHallPart> parts = TunnelHalls.Parts(Shape(TunnelHallKind.Rescue, 450f, 40f));
            Assert.That(parts.Count, Is.EqualTo(2));
            Assert.That(parts[0].PlatformRight, Is.EqualTo(TunnelHalls.RescueWidth));
            Assert.That(parts[1].PlatformLeft, Is.EqualTo(TunnelHalls.RescueWidth));
            Assert.That(parts[0].Right, Is.GreaterThanOrEqualTo(-20f + TunnelHalls.TrainHalf + TunnelHalls.RescueWidth));
        }

        [Test]
        public void DeepInRockItIsACavernAndNearTheSurfaceInSoilABox()
        {
            TunnelHallPlan rock = Plan(Shape(TunnelHallKind.StopLanes), 40f, 3f), soil = Plan(Shape(TunnelHallKind.StopLanes), 12f, 50f);
            Assert.That(rock.Problem, Is.Null);
            Assert.That(rock.Shape.Box, Is.False);
            Assert.That(soil.Problem, Is.Null);
            Assert.That(soil.Shape.Box, Is.True);
            foreach (TunnelHallPlan p in new[] { rock, soil })
            {
                Assert.That(p.BuildCents, Is.GreaterThan(0));
                Assert.That(p.EquipmentCents, Is.GreaterThan(0));
                Assert.That(p.UpkeepPerYearCents, Is.GreaterThan(0));
                Assert.That(p.Days, Is.GreaterThan(0));
            }

            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 12f, 3f, fromSurface: true).Shape.Box, Is.True, "a tunnel dug from the surface is widened so too");
        }

        [Test]
        public void ItSaysPlainlyWhyItCannotStandThere()
        {
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 60f, 200f).Problem, Is.EqualTo("The ground is too soft here for platforms this deep."));
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 7f, 50f).Problem, Is.EqualTo("There is too little ground over the tunnel here for platforms."));
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 60f, 48f).Problem, Is.EqualTo("There is too little rock over the tunnel here for platforms."));
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 90f, 3f, sea: true).Problem, Is.EqualTo("Under water a stop has no way up to a street. Build it under land."));
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 40f, 3f, slope: 0.07f).Problem, Is.EqualTo("The tunnel is too steep here for a stop."));
            Assert.That(Plan(Shape(TunnelHallKind.StopLanes), 40f, 3f, bend: 2f).Problem, Is.EqualTo("The tunnel bends too much here for a stop."));
        }

        [Test]
        public void RescuePlatformsMayLieUnderTheSeaAndInABend()
        {
            Assert.That(Plan(Shape(TunnelHallKind.Rescue, 450f, 40f), 90f, 3f, sea: true, bend: 8f).Problem, Is.Null);
        }

        [Test]
        public void TheCavernsEncloseTheWayFromEndToEnd()
        {
            TunnelHallShape s = Shape(TunnelHallKind.Rescue, 450f);
            Vector3[] way = Way(450f, -40f, 0.01f, 8f);
            List<JunctionChamber> chambers = TunnelHalls.Chambers(s, way);
            Assert.That(chambers.Count, Is.EqualTo(2), "a piece for each of the way's");
            foreach (Vector3 p in way)
            {
                Assert.That(chambers.Any(c => c.Covers(new Vector2(p.X, p.Z)) && c.Floor <= p.Y + s.Bottom + 1e-3f && c.Roof >= p.Y + s.Top - 1e-3f), Is.True, p.ToString());
            }
        }

        [Test]
        public void StairsAddToThePriceByTheirNumberAndDepth()
        {
            TunnelHallPlan one = Plan(Shape(TunnelHallKind.StopLanes), 40f, 3f), two = one, deep = one;
            long before = one.TotalCents;
            TunnelHalls.AddWaysOut(ref one, 1, 40f, new TunnelRules());
            TunnelHalls.AddWaysOut(ref two, 2, 40f, new TunnelRules());
            TunnelHalls.AddWaysOut(ref deep, 1, 80f, new TunnelRules());
            Assert.That(two.TotalCents - before, Is.EqualTo(2 * (one.TotalCents - before)).Within(2));
            Assert.That(deep.TotalCents, Is.GreaterThan(one.TotalCents));
            Assert.That(TunnelHalls.InsideSeconds(20f, 5f, 40f, 40f), Is.GreaterThan(TunnelHalls.InsideSeconds(20f, 5f, 40f, 10f)));
        }

        [Test]
        public void LengthsComeInWholeBerths()
        {
            var rules = new TunnelRules();
            Assert.That(TunnelHalls.ClampLength(TunnelHallKind.StopLanes, 0f, rules), Is.EqualTo(40f));
            Assert.That(TunnelHalls.ClampLength(TunnelHallKind.StopLanes, 57f, rules), Is.EqualTo(60f));
            Assert.That(TunnelHalls.ClampLength(TunnelHallKind.StopLanes, 900f, rules), Is.EqualTo(TunnelHalls.MostLength));
            Assert.That(TunnelHalls.ClampLength(TunnelHallKind.StopLanes, float.NaN, rules), Is.EqualTo(40f));
            Assert.That(TunnelHalls.ClampLength(TunnelHallKind.Rescue, 60f, rules), Is.EqualTo(450f));
            Assert.That(TunnelHalls.Berths(60f), Is.EqualTo(3));
        }

        // ---- rescue platforms

        [Test]
        public void ATunnelWithoutRescuePlatformsIsAsBefore()
        {
            var rules = new TunnelRules();
            Assert.That(RescuePlatforms.Covered(57_000.0, Array.Empty<double>(), 20_000.0), Is.Zero);
            Assert.That(RescuePlatforms.Minutes(rules, TunnelUse.MainLine, 57_000f, 0.0), Is.EqualTo(TunnelEvacuation.Minutes(rules.For(TunnelUse.MainLine), 57_000f)));
            Assert.That(RescuePlatforms.Lessened(500.0, 0.5, 0.0), Is.EqualTo(500.0));
        }

        [Test]
        public void TwoPairsCoverTheGotthardAndOneNearAnEndDoesNot()
        {
            Assert.That(RescuePlatforms.Covered(57_000.0, new[] { 19_000.0, 38_000.0 }, 20_000.0), Is.EqualTo(1.0).Within(1e-9));
            Assert.That(RescuePlatforms.Covered(57_000.0, new[] { 5_000.0 }, 20_000.0), Is.EqualTo(25.0 / 57.0).Within(1e-9));
        }

        [Test]
        public void AFireInReachOfAPlatformHarmsLessAndPeopleAreOutSooner()
        {
            var rules = new TunnelRules();
            double plain = RescuePlatforms.Minutes(rules, TunnelUse.MainLine, 57_000f, 0.0), covered = RescuePlatforms.Minutes(rules, TunnelUse.MainLine, 57_000f, 1.0);
            Assert.That(covered, Is.LessThan(plain));
            Assert.That(covered, Is.GreaterThan(TunnelEvacuation.StartMinutes));
            Assert.That(RescuePlatforms.Minutes(rules, TunnelUse.MainLine, 57_000f, 0.5), Is.EqualTo((plain + covered) * 0.5).Within(1e-6));
            Assert.That(RescuePlatforms.Lessened(500.0, 0.5, 1.0), Is.EqualTo(250.0));
        }

        [Test]
        public void TheyAreOfferedOnLongMainLinesByTheRules()
        {
            var rules = new TunnelRules();
            Assert.That(RescuePlatforms.Offered(rules, TunnelUse.MainLine, 34_600f), Is.True, "the Loetschberg base tunnel");
            Assert.That(RescuePlatforms.Offered(rules, TunnelUse.HighSpeed, 19_000f), Is.False);
            Assert.That(RescuePlatforms.Offered(rules, TunnelUse.Metro, 40_000f), Is.False);
            Assert.That(rules.Running.Set("rescue_platform_from", 5_000.0), Is.True);
            Assert.That(RescuePlatforms.Offered(rules, TunnelUse.HighSpeed, 19_000f), Is.True);
        }
    }
}
