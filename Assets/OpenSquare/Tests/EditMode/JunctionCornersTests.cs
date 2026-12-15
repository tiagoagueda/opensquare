using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The corners of a junction's surface and pavements (#1126, #1127, #1131),
    /// without Unity: a nose inside a sharp angle, the inner pavements meeting
    /// at a bend of two unlike roads, and the kerb and pavement running round
    /// the outside of a wide gap.
    /// </summary>
    public class JunctionCornersTests
    {
        static Vector2 Dir(float degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new Vector2((float)Math.Cos(r), (float)Math.Sin(r));
        }

        static float Rad(float degrees) => degrees * (float)Math.PI / 180f;

        // A local street: carriageway 3.5 m, pavement to 6 m, each side of the centre line.
        const float Kerb = 3.5f, Back = 6f;

        static (List<Vector2> kerb, List<Vector2> back) Corner(float fromDegrees, float trimA, float toDegrees, float trimB, bool nose,
            float kerbB = Kerb, float backB = Back)
        {
            var kerb = new List<Vector2>();
            var back = new List<Vector2>();
            Vector2 a = Dir(fromDegrees), b = Dir(toDegrees);
            JunctionCorners.Side left = JunctionCorners.LeftSide(a * trimA, a, -Kerb, -Back);
            JunctionCorners.Side right = JunctionCorners.RightSide(b * trimB, b, kerbB, backB);
            JunctionCorners.Corner(left, right, Vector2.Zero, JunctionCorners.Gap(a, b), nose, kerb, back);
            return (kerb, back);
        }

        [Test]
        public void ASharpAngleHasANoseOfPavementBetweenItsRoads()
        {
            // Two arms 40 degrees apart, cut back to where their pavements part (6 m / tan 20 degrees).
            float trim = Back / (float)Math.Tan(Rad(20f));
            (List<Vector2> kerb, List<Vector2> back) = Corner(0f, trim, 40f, trim, nose: true);

            Assert.That(kerb.Count, Is.EqualTo(3), "the kerbs run on to a nose");
            Vector2 tip = kerb[1];
            Assert.That(tip.Length(), Is.EqualTo(Kerb / (float)Math.Sin(Rad(20f))).Within(0.01f), "the nose is where the kerbs meet, on the line halving the angle");
            Assert.That(Math.Atan2(tip.Y, tip.X), Is.EqualTo(Rad(20f)).Within(1e-3f));
            Assert.That(Vector2.Distance(back[1], back[0]), Is.LessThan(0.05f), "the pavements meet where the arms end");
        }

        [Test]
        public void TheInnerPavementsOfABendOfUnlikeRoadsMeet()
        {
            // A local street east, a wider road north: each is cut back to where the backs of their pavements cross.
            const float kerbB = 7f, backB = 9.5f;
            (List<Vector2> kerb, List<Vector2> back) = Corner(0f, backB, 90f, Back, nose: true, kerbB, backB);

            Assert.That(kerb.Count, Is.EqualTo(3));
            Assert.That(Vector2.Distance(kerb[1], new Vector2(kerbB, Kerb)), Is.LessThan(0.01f), "the kerbs meet at the corner of the two carriageways");
            Assert.That(Vector2.Distance(back[1], new Vector2(backB, Back)), Is.LessThan(0.01f), "the pavement reaches the corner of the backs");
        }

        [Test]
        public void AWideGapIsRoundedBehindTheNodeAtTheRoadsWidth()
        {
            // Arms at 90 and 0 degrees with three quarters of a turn and more between them (45, 45, 270 and wider).
            foreach (float span in new[] { 270f, 300f, 330f })
            {
                float to = 90f + span;
                (List<Vector2> kerb, List<Vector2> back) = Corner(90f, 8f, to, 8f, nose: false);
                Vector2 outward = Dir(90f + span * 0.5f);
                float farthestKerb = float.MinValue, farthestBack = float.MinValue;
                for (int j = 0; j < kerb.Count; j++)
                {
                    farthestKerb = Math.Max(farthestKerb, Vector2.Dot(kerb[j], outward));
                    farthestBack = Math.Max(farthestBack, Vector2.Dot(back[j], outward));
                    // Round the node the pavement is as wide as along the arms (#1131: it was narrower, along a chord).
                    if (kerb.Count > 3 && j > 0 && j < kerb.Count - 1)
                    {
                        Assert.That(Vector2.Distance(kerb[j], back[j]), Is.EqualTo(Back - Kerb).Within(0.05f), $"{span}: pavement width at point {j}");
                    }
                }

                // The kerb and pavement pass behind the node, so the surface inside them reaches no further.
                Assert.That(farthestKerb, Is.GreaterThanOrEqualTo(Kerb - 0.05f), $"{span}: kerb behind the node");
                Assert.That(farthestBack, Is.GreaterThanOrEqualTo(Back - 0.05f), $"{span}: pavement behind the node");
            }
        }

        [Test]
        public void AnOrdinaryCornerOfACrossroadsKeepsAStraightKerb()
        {
            (List<Vector2> kerb, List<Vector2> back) = Corner(0f, 6.5f, 90f, 6.5f, nose: Rad(90f) < Rad(JunctionCorners.NoseGapDegrees));
            Assert.That(kerb.Count, Is.EqualTo(2));
            Assert.That(back.Count, Is.EqualTo(2));
        }

        [Test]
        public void EdgesThatMeetAheadOfTheEndsDoNotMeet()
        {
            // Two kerbs that cross 5 m out beyond the ends, not behind them.
            Assert.That(JunctionCorners.Meet(new Vector2(0f, 1f), Dir(-10f), new Vector2(0f, -1f), Dir(10f), 20f, out _), Is.False);
            Assert.That(JunctionCorners.Meet(new Vector2(5f, 1f), Dir(10f), new Vector2(5f, -1f), Dir(-10f), 20f, out Vector2 behind), Is.True);
            Assert.That(behind.X, Is.LessThan(5f));
        }
    }
}
