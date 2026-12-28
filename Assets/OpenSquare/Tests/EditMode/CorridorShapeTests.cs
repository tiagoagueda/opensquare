using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ground a road's grading leaves (issue #1207): flat across its bed, and past its ends no flat half-disc
    /// at the end's level that would cut a round step into the next piece's bed (a lens of grass through the asphalt).
    /// </summary>
    public class CorridorShapeTests
    {
        const float Flat = 8f;

        // A road along +x from (0, 0) to (40, 0), its end at x = 40.
        static float Locate(float x, float z, out float t, out float past, out float across) =>
            CorridorShape.Locate(x, z, 0f, 0f, 40f, 0f, first: true, last: true, out t, out past, out across);

        [Test]
        public void TheBedIsFlatAcrossTheRoadUpToItsEnd()
        {
            for (float x = 0f; x <= 40f; x += 2.5f)
            {
                for (float z = -Flat; z <= Flat; z += 2f)
                {
                    float distance = Locate(x, z, out _, out float past, out float across);
                    Assert.That(CorridorShape.OnBed(distance, past, Flat), Is.True, $"({x}, {z})");
                    Assert.That(CorridorShape.Slack(distance, across, past, Flat), Is.EqualTo(0f), $"({x}, {z})");
                    Assert.That(CorridorShape.Height(55f, 50f, 0f, false, 0f), Is.EqualTo(50f));
                }
            }
        }

        [Test]
        public void PastTheEndTheNextPiecesBedIsLeftAlone()
        {
            // The next piece leaves the node at x = 40 climbing or falling at 10 %, the steepest a road is built on the ground.
            const float level = 50f;
            foreach (float grade in new[] { -0.1f, -0.06f, 0.06f, 0.1f })
            {
                for (float past = 0.5f; past <= 40f; past += 0.5f)
                {
                    for (float z = -Flat; z <= Flat; z += 2f)
                    {
                        float bed = level + grade * past;
                        float distance = Locate(40f + past, z, out _, out float beyond, out float across);
                        Assert.That(beyond, Is.EqualTo(past).Within(1e-4f));
                        Assert.That(CorridorShape.OnBed(distance, beyond, Flat), Is.False);
                        float slack = CorridorShape.Slack(distance, across, beyond, Flat);
                        Assert.That(CorridorShape.Height(bed, level, slack, false, 0f), Is.EqualTo(bed).Within(1e-5f),
                            $"grade {grade}, {past} m past the end, {z} m aside: the next piece's bed was moved");
                    }
                }
            }
        }

        [Test]
        public void GroundFarOffTheEndsLevelStillComesToIt()
        {
            // A bank 4 m above the node, 2 m past the end: brought down to within 0.4 m of the road's level.
            float distance = Locate(42f, 0f, out _, out float past, out float across);
            float slack = CorridorShape.Slack(distance, across, past, Flat);
            Assert.That(slack, Is.EqualTo(2f * CorridorShape.EndGrade).Within(1e-5f));
            Assert.That(CorridorShape.Height(54f, 50f, slack, false, 0f), Is.EqualTo(50.4f).Within(1e-4f));
            Assert.That(CorridorShape.Height(46f, 50f, slack, false, 0f), Is.EqualTo(49.6f).Within(1e-4f));
        }

        [Test]
        public void ItNeverReachesFurtherThanTheRoundSlope()
        {
            // The slack is never less than before (the flat half-disc and its 1:1.5 slope round the end), so a corridor
            // moves no ground the old one left, and the cells the grading skips as quiet stay quiet.
            for (float x = 40f; x <= 120f; x += 1.7f)
            {
                for (float z = -60f; z <= 60f; z += 1.3f)
                {
                    float distance = Locate(x, z, out _, out float past, out float across);
                    float round = System.Math.Max(0f, distance - Flat) * CorridorShape.EmbankmentSlope;
                    Assert.That(CorridorShape.Slack(distance, across, past, Flat), Is.GreaterThanOrEqualTo(round), $"({x}, {z})");
                }
            }
        }

        [Test]
        public void OnlyTheRoadsOwnEndsAreEnds()
        {
            // A piece in the middle of a road's line: past its end is the next piece, not open ground.
            float distance = CorridorShape.Locate(45f, 0f, 0f, 0f, 40f, 0f, first: true, last: false, out float t, out float past, out float across);
            Assert.That(t, Is.EqualTo(1f));
            Assert.That(distance, Is.EqualTo(5f).Within(1e-5f));
            Assert.That(past, Is.EqualTo(0f));
            Assert.That(across, Is.EqualTo(5f).Within(1e-5f));

            CorridorShape.Locate(-5f, 3f, 0f, 0f, 40f, 0f, first: true, last: false, out t, out past, out across);
            Assert.That(t, Is.EqualTo(0f));
            Assert.That(past, Is.EqualTo(5f).Within(1e-5f), "before its first point");
            Assert.That(across, Is.EqualTo(3f).Within(1e-5f));
        }

        [Test]
        public void TheHillOverAMouthIsHeldBehindIt()
        {
            // A mouth at (40, 0) whose tunnel goes on along +x.
            var hill = new HillOverMouth(40f, 0f, 1f, 0f);
            Assert.That(hill.Holds(39f, 0f), Is.False, "the road before it");
            Assert.That(hill.Holds(41f, 0f), Is.False, "the first samples behind it, or they would rise across the opening");
            Assert.That(hill.Holds(43f, 0f), Is.True);
            Assert.That(hill.Holds(60f, 30f), Is.True, "beside the bore too");
            Assert.That(hill.Holds(40f + HillOverMouth.Reach + 1f, 0f), Is.False);
            Assert.That(HillOverMouth.Holds(null, 43f, 0f), Is.False);
            Assert.That(HillOverMouth.Holds(new[] { new HillOverMouth(0f, 0f, -1f, 0f), hill }, 43f, 0f), Is.True, "any of them");
        }

        [Test]
        public void GroundDugAwayPastAnEndIsKnownByItsSlope()
        {
            const float level = 50f;
            for (float past = 0.5f; past <= 30f; past += 3.5f)
            {
                for (float z = -20f; z <= 20f; z += 5f)
                {
                    float distance = Locate(40f + past, z, out _, out float beyond, out float across);
                    float dug = CorridorShape.Height(100f, level, CorridorShape.Slack(distance, across, beyond, Flat), false, 0f);
                    Assert.That(CorridorShape.CutPastEnd(dug, level, across, beyond, Flat), Is.True, $"{past} m past the end, {z} m aside");
                    Assert.That(CorridorShape.CutPastEnd(dug + 1f, level, across, beyond, Flat), Is.False, "ground above it stands as it was");
                    Assert.That(CorridorShape.CutPastEnd(dug - 1f, level, across, beyond, Flat), Is.False, "and so does what something else dug deeper");
                }
            }
        }

        [Test]
        public void UnderAViaductItOnlyCuts()
        {
            Assert.That(CorridorShape.Height(40f, 50f, 0f, true, 2f), Is.EqualTo(40f), "ground under a deck is never raised");
            Assert.That(CorridorShape.Height(52f, 50f, 0f, true, 2f), Is.EqualTo(48f), "but cut to the deck's depth under it");
        }
    }
}
