using System.Collections.Generic;
using NUnit.Framework;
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
    }
}
