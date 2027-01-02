using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>The junction test grid's network, fall, tilt and angle checks (issue #1129).</summary>
    public class JunctionGridChecksTests
    {
        const long Node = 1, Arm1End = 11, Arm2End = 12, Arm3End = 13, Stray = 99;

        [Test]
        public void Parts_ArmsMeetingAtOneNodeAreOnePart()
        {
            var links = new List<JoinLink> { new JoinLink(0, Node, Arm1End), new JoinLink(1, Arm2End, Node), new JoinLink(2, Node, Arm3End) };
            JoinReport report = JunctionGridChecks.Parts(links, 3);
            Assert.That(report.Parts, Is.EqualTo(1));
            Assert.That(report.Missing, Is.EqualTo(0));
            Assert.That(JunctionGridChecks.WhyApart(report, true), Is.Empty);
        }

        [Test]
        public void Parts_AnArmEndingAtAPointOfItsOwnIsAPartOfItsOwn()
        {
            var links = new List<JoinLink> { new JoinLink(0, Node, Arm1End), new JoinLink(1, Arm2End, Stray), new JoinLink(2, Node, Arm3End) };
            JoinReport report = JunctionGridChecks.Parts(links, 3);
            Assert.That(report.Parts, Is.EqualTo(2));
            Assert.That(report.PartOfArm, Is.EqualTo(new[] { 0, 1, 0 }));
            string why = JunctionGridChecks.WhyApart(report, false, arm => arm == 1 ? "0.4 kV against 15 kV" : null);
            Assert.That(why, Is.EqualTo("arm 2 not joined to arm 1 (0.4 kV against 15 kV)"));
        }

        [Test]
        public void Parts_AnArmInSeveralPiecesIsOnePartWhereTheyJoin()
        {
            var links = new List<JoinLink> { new JoinLink(0, Node, 50), new JoinLink(0, 50, Arm1End), new JoinLink(1, Node, Arm2End) };
            Assert.That(JunctionGridChecks.Parts(links, 2).Parts, Is.EqualTo(1));
        }

        [Test]
        public void Parts_AnArmWithNoLineIsMissing_AndCountedOnlyWhenAsked()
        {
            var links = new List<JoinLink> { new JoinLink(0, Node, Arm1End), new JoinLink(2, Node, Arm3End) };
            JoinReport report = JunctionGridChecks.Parts(links, 3);
            Assert.That(report.Parts, Is.EqualTo(1));
            Assert.That(report.Missing, Is.EqualTo(1));
            Assert.That(report.PartOfArm[1], Is.EqualTo(-1));
            Assert.That(JunctionGridChecks.WhyApart(report, false), Is.Empty, "a refused line is already listed as refused");
            Assert.That(JunctionGridChecks.WhyApart(report, true, _ => "carries no sewer"), Is.EqualTo("arm 2 has none (carries no sewer)"));
        }

        /// <summary>A pipe from the node at <paramref name="nodeMm"/> to an arm's end, 120 m away, 300 mm.</summary>
        static JoinLink Pipe(int arm, long end, long nodeMm, long endMm) => new JoinLink(arm, Node, end, nodeMm, endMm, 300, 120);

        [Test]
        public void Falls_OnLevelGroundAtTheLeastFall()
        {
            var links = new List<JoinLink> { Pipe(0, Arm1End, 0, 0), Pipe(1, Arm2End, 0, 0), Pipe(2, Arm3End, 0, 0) };
            Assert.That(JunctionGridChecks.Falls(links, 0, out string why), Is.True, why);
        }

        [Test]
        public void Falls_DownATiltThroughTheNode()
        {
            // 15 % along x: the arm east falls 18 m to its end, the arm west rises 18 m, the arm north stays level.
            var links = new List<JoinLink> { Pipe(0, Arm1End, 0, -18_000), Pipe(1, Arm2End, 0, 0), Pipe(2, Arm3End, 0, 18_000) };
            Assert.That(JunctionGridChecks.Falls(links, 0, out string why), Is.True, why);
        }

        [Test]
        public void Falls_NotWhereTheNodeIsAHollow()
        {
            // Both arms climb away from the node: its water would have to rise 15 m to get out.
            var links = new List<JoinLink> { Pipe(0, Arm1End, 0, 15_000), Pipe(1, Arm2End, 0, 15_000) };
            Assert.That(JunctionGridChecks.Falls(links, 0, out string why), Is.False);
            Assert.That(why, Does.Contain("the node"));
        }

        [Test]
        public void Falls_NotWhereAnArmIsCutOffFromTheOutfall()
        {
            // The arm west climbs to its end but ends at a manhole of its own, not at the node.
            var links = new List<JoinLink> { Pipe(0, Arm1End, 0, -18_000), new JoinLink(1, Stray, Arm2End, 0, 18_000, 300, 120) };
            Assert.That(JunctionGridChecks.Falls(links, 0, out string why), Is.False);
            Assert.That(why, Does.Contain("arm 2's end has no way down"));
        }

        /// <summary>A three-arm cell's pipes on ground falling 15 % towards +x, arms 120 m long at 0°, gap1 and gap1 + gap2.</summary>
        static List<JoinLink> TiltedCell(int gap1, int gap2)
        {
            var links = new List<JoinLink>();
            int[] headings = { 0, gap1, gap1 + gap2 };
            for (int k = 0; k < 3; k++)
            {
                double dx = 120.0 * System.Math.Cos(headings[k] * System.Math.PI / 180.0);
                links.Add(Pipe(k, Arm1End + k, 0, (long)System.Math.Round(-dx * 150.0)));
            }

            return links;
        }

        [TestCase(30, 30)]
        [TestCase(30, 60)]
        [TestCase(30, 90)]
        [TestCase(30, 120)]
        [TestCase(30, 150)]
        [TestCase(60, 60)]
        [TestCase(60, 90)]
        [TestCase(60, 120)]
        [TestCase(60, 150)]
        [TestCase(90, 90)]
        [TestCase(90, 120)]
        [TestCase(120, 120)]
        public void Falls_EveryThreeArmShapeOnTheTilt(int gap1, int gap2)
        {
            Assert.That(JunctionGridChecks.Falls(TiltedCell(gap1, gap2), 0, out string why), Is.True, why);
        }

        [Test]
        public void Falls_NotWhereTheNextCellsSlopeRaisedTheDownhillArms()
        {
            // #1129's first tilted run, cell 30_90_240 at 15 %: the next cell's uphill cap had raised the arms at 0° and
            // 30° 11.7 m and 6.2 m above the node, and the arm at 120° climbs 5.3 m. Every end above: the node is a hollow.
            var links = new List<JoinLink> { Pipe(0, Arm1End, 0, 11_700), Pipe(1, Arm2End, 0, 6_200), Pipe(2, Arm3End, 0, 5_300) };
            Assert.That(JunctionGridChecks.Falls(links, 0, out string why), Is.False);
            Assert.That(why, Does.StartWith("the node has no way down to an outfall; arm 1's end has no way down to an outfall (11.7 m above the node); arm 2's end"));
        }

        [Test]
        public void TiltSpacing_LeavesRoomForTheSlopesCapsAlongX()
        {
            // 15 %, arms 120 m: the slope 130 m each way, banks 29.25 m (19.5 m at 1:1.5).
            float half = 130f, bank = 29.25f;
            float across = JunctionGridChecks.TiltSpacing(half, bank, false), along = JunctionGridChecks.TiltSpacing(half, bank, true);
            Assert.That(across, Is.EqualTo(358.5f).Within(1e-3f));
            Assert.That(along, Is.EqualTo(618.5f).Within(1e-3f));
            // The next cell's uphill cap and its bank stop short of this cell's downhill end and its own cap.
            float nextCapReach = along - (2f * half + bank);
            Assert.That(nextCapReach, Is.GreaterThan(2f * half + bank));
            // The old spacing, the same both ways, let the cap reach 54 m from this cell's centre: inside its 120 m arms.
            Assert.That(across - (2f * half + bank), Is.LessThan(120f));
        }

        [Test]
        public void Place_KindsWithFewShapes_ShareRowsWhenAsked()
        {
            var blocks = new[] { 2, 2, 1, 2, 6 };
            // A row (or more) for each kind, as before.
            Assert.That(JunctionGridChecks.Rows(blocks, 5, false), Is.EqualTo(6));
            // Shared: 2 + 2 + 1 fill the first row, 2 stand alone since 6 do not fit after them.
            Assert.That(JunctionGridChecks.Rows(blocks, 6, true), Is.EqualTo(3));
            int row = 0, column = 0;
            var starts = new List<(int, int)>();
            foreach (int cells in blocks)
            {
                JunctionGridChecks.Place(cells, 6, true, ref row, ref column, out int firstRow, out int firstColumn);
                starts.Add((firstRow, firstColumn));
            }

            Assert.That(starts, Is.EqualTo(new[] { (0, 0), (0, 2), (0, 4), (1, 0), (2, 0) }));
            Assert.That(JunctionGridChecks.Rows(Enumerable.Repeat(1, 44), 7, true), Is.EqualTo(7));
        }

        [Test]
        public void Grades_AreReadInOrder_OnceEach()
        {
            Assert.That(JunctionGridChecks.ParseGrades(null, out _), Is.EqualTo(new[] { 0 }));
            Assert.That(JunctionGridChecks.ParseGrades("0,3,6,9,12,15", out _), Is.EqualTo(new[] { 0, 3, 6, 9, 12, 15 }));
            Assert.That(JunctionGridChecks.ParseGrades(" 6, 3,6 ", out _), Is.EqualTo(new[] { 6, 3 }));
            Assert.That(JunctionGridChecks.ParseGrades("3,steep", out string why), Is.Null);
            Assert.That(why, Does.Contain("steep"));
            Assert.That(JunctionGridChecks.ParseGrades("31", out _), Is.Null);
        }

        [Test]
        public void Plane_FallsTowardsPlusX()
        {
            Assert.That(JunctionGridChecks.PlaneHeight(100f, 100f, 15), Is.EqualTo(85f).Within(1e-4f));
            Assert.That(JunctionGridChecks.PlaneHeight(100f, -100f, 15), Is.EqualTo(115f).Within(1e-4f));
            Assert.That(JunctionGridChecks.PlaneHeight(100f, 50f, 0), Is.EqualTo(100f));
        }

        [Test]
        public void Angles_LeastBuiltAndMostRefused()
        {
            var cells = new List<(int[], bool)>
            {
                (new[] { 5, 175, 180 }, false), (new[] { 10, 170, 180 }, false), (new[] { 15, 165, 180 }, true), (new[] { 20, 160, 180 }, true),
            };
            Assert.That(JunctionGridChecks.Angles(cells), Is.EqualTo((15, 10)));
            Assert.That(JunctionGridChecks.Angles(new List<(int[], bool)>()), Is.EqualTo((-1, -1)));
        }

        [Test]
        public void Gauge_IsReadFromItsKindPart()
        {
            Assert.That(JunctionGridChecks.TryParseGauge("gauge:900", out int mm, out string why), Is.True);
            Assert.That((mm, why), Is.EqualTo((900, (string)null)));
            Assert.That(JunctionGridChecks.TryParseGauge("TramTracks:Setts", out _, out _), Is.False, "not a gauge part");
            Assert.That(JunctionGridChecks.TryParseGauge("gauge:narrow", out mm, out why), Is.True);
            Assert.That(mm, Is.EqualTo(OpenSquare.Core.Rail.TrackGauges.Unset));
            Assert.That(why, Does.Contain("gauge:narrow"));
            Assert.That(JunctionGridChecks.TryParseGauge("gauge:0", out mm, out why), Is.True);
            Assert.That((mm, why), Is.EqualTo((OpenSquare.Core.Rail.CentralRail.GaugeMm, (string)null)), "the central guide rail (#1307)");
            Assert.That(JunctionGridChecks.TryParseGauge("gauge:90", out _, out why), Is.True);
            Assert.That(why, Is.Not.Null, "90 mm is no gauge");
        }

        [Test]
        public void TramCorners_TightestAndHowManyTighterThanAllowed()
        {
            float inf = float.PositiveInfinity;
            Assert.That(JunctionGridChecks.TramCorners(new[] { inf, 30f, 12f, 20f, inf }, 18f), Is.EqualTo((12f, 3, 1)));
            Assert.That(JunctionGridChecks.TramCorners(new[] { inf, inf }, 18f), Is.EqualTo((inf, 0, 0)), "no tram turns");
            Assert.That(JunctionGridChecks.TramCornerKinds, Has.Member("core.tram-street+gauge:900"));
        }

        [Test]
        public void AThirdRailPartSaysItsSideAndContact()
        {
            Assert.That(JunctionGridChecks.TryParseThirdRail("thirdrail:inner:side", out ThirdRailPlacement side, out ThirdRailContact? contact, out string why), Is.True);
            Assert.That((side, contact, why), Is.EqualTo((ThirdRailPlacement.Inner, (ThirdRailContact?)ThirdRailContact.Side, (string)null)));
            Assert.That(JunctionGridChecks.TryParseThirdRail("thirdrail:away-from-platform", out side, out contact, out why), Is.True);
            Assert.That((side, contact, why), Is.EqualTo((ThirdRailPlacement.AwayFromPlatform, (ThirdRailContact?)null, (string)null)), "the kind's own contact");
            Assert.That(JunctionGridChecks.TryParseThirdRail("gauge:900", out _, out _, out _), Is.False, "not a third-rail part");
            Assert.That(JunctionGridChecks.TryParseThirdRail("thirdrail:middle", out _, out _, out why), Is.True);
            Assert.That(why, Does.Contain("thirdrail:middle"));
            Assert.That(JunctionGridChecks.TryParseThirdRail("thirdrail:left:under", out _, out _, out why), Is.True);
            Assert.That(why, Does.Contain("contact"));
        }

        /// <summary>An invented map's river runs where it does: a cell with it under an arm goes to the nearest dry place (#1763).</summary>
        [Test]
        public void ACellOverWaterGoesToTheNearestDryPlace()
        {
            var line = new[] { (1f, 0f), (-1f, 0f) };
            bool Pool(float x, float z) => Math.Abs(x + 150f) < 10f && Math.Abs(z) < 30f;   // under the arm towards -x
            Assert.That(JunctionGridChecks.DryPlace(0f, 0f, 500f, 500f, line, 200f, 24f, 8f, Pool, out float x, out float z), Is.True);
            Assert.That(Math.Abs(x) + Math.Abs(z), Is.EqualTo(80f).Within(0.01f), "one step past the pool");
            Assert.That(JunctionGridChecks.DryPlace(0f, 0f, 500f, 500f, line, 200f, 24f, 8f, (_, __) => false, out x, out z), Is.True);
            Assert.That((x, z), Is.EqualTo((0f, 0f)), "a dry cell stays");
            Assert.That(JunctionGridChecks.DryPlace(0f, 0f, 30f, 30f, line, 200f, 24f, 8f, Pool, out x, out z), Is.False, "no room to move");
            Assert.That((x, z), Is.EqualTo((0f, 0f)));
            Assert.That(JunctionGridChecks.DryPlace(0f, 0f, 500f, 500f, line, 200f, 24f, 8f, (_, __) => true, out _, out _), Is.False, "nothing but water");
        }

        [Test]
        public void ThirdRailStandsForEverySideWithEveryContact()
        {
            List<string> kinds = JunctionGridChecks.ThirdRailKinds("core.rail.metro-double-third-rail-750v-dc-standard");
            Assert.That(kinds.Count, Is.EqualTo(12), "four sides, three contacts");
            Assert.That(kinds[0], Is.EqualTo("core.rail.metro-double-third-rail-750v-dc-standard+thirdrail:outer:top"));
            Assert.That(kinds, Has.Member("core.rail.metro-double-third-rail-750v-dc-standard+thirdrail:inner:bottom"));
            foreach (string kind in kinds)
            {
                string part = kind.Substring(kind.IndexOf('+') + 1);
                Assert.That(JunctionGridChecks.TryParseThirdRail(part, out _, out ThirdRailContact? contact, out string why), Is.True, kind);
                Assert.That(why, Is.Null, kind);
                Assert.That(contact.HasValue, Is.True, kind);
            }
        }
    }
}
