using NUnit.Framework;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>The fall and flow along a sewer or storm drain being drawn (issue #413).</summary>
    public class GravityFallTests
    {
        [Test]
        public void GroundThatFallsEnoughJustFalls()
        {
            // 300 mm pipe: least fall 1 in 300. 3 m over 100 m is 3 %, 1 in 33.
            GravityFall fall = GravityFall.Judge(10, 7, 100, 300);
            Assert.That(fall.Verdict, Is.EqualTo(FallVerdict.Falls));
            Assert.That(fall.FlowsForward, Is.True);
            Assert.That(fall.Warns, Is.False);
            Assert.That(fall.Grade, Is.EqualTo(0.03).Within(1e-9));
            Assert.That(fall.OneIn, Is.EqualTo(33));
            Assert.That(fall.Lines().Count, Is.EqualTo(1), "nothing to warn of");
        }

        [Test]
        public void LevelGroundIsLaidDeeperAtTheEnd()
        {
            // 200 mm: least fall 1 in 200, so 0.5 m over 100 m of level ground.
            GravityFall fall = GravityFall.Judge(5, 5, 100, 200);
            Assert.That(fall.Verdict, Is.EqualTo(FallVerdict.Deeper));
            Assert.That(fall.DeeperBy, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(fall.FlowsForward, Is.True);
            Assert.That(fall.Lines().Count, Is.EqualTo(2));
        }

        [Test]
        public void AsTheDrainsWorkItOutTheDeepeningMatches()
        {
            var pipe = new DrainPipe { DiameterMm = 400, LengthM = 120 };
            long solver = DrainageSolver.Deepening(pipe, 8_000, 8_600);
            GravityFall fall = GravityFall.Judge(8.0, 8.6, 120, 400);
            Assert.That(fall.DeeperBy * 1000.0, Is.EqualTo(solver).Within(1.0));
        }

        [Test]
        public void TooMuchUphillFlowsBackToTheStart()
        {
            GravityFall fall = GravityFall.Judge(2, 6, 100, 300);
            Assert.That(fall.Verdict, Is.EqualTo(FallVerdict.Back));
            Assert.That(fall.FlowsForward, Is.False);
            Assert.That(fall.OneIn, Is.EqualTo(0));
            Assert.That(fall.Lines()[0], Is.Not.Empty);
        }

        [Test]
        public void SteeperThanTheDrainsGainFromWarns()
        {
            GravityFall fall = GravityFall.Judge(30, 0, 100, 300);
            Assert.That(fall.Verdict, Is.EqualTo(FallVerdict.Steep));
            Assert.That(fall.Warns, Is.True);
            Assert.That(GravityFall.Judge(15, 0, 100, 300).Verdict, Is.EqualTo(FallVerdict.Falls), "15 % is still within");
        }

        [Test]
        public void TheFallIsSaidInPercentAndOneIn()
        {
            UnitSystem was = DisplayUnits.System;
            try
            {
                DisplayUnits.System = UnitSystem.Metric;
                string line = GravityFall.Judge(10, 8.8, 100, 300).Lines()[0];
                Assert.That(line, Does.Contain("1.2").And.Contain("83"));
            }
            finally
            {
                DisplayUnits.System = was;
            }
        }
    }
}
