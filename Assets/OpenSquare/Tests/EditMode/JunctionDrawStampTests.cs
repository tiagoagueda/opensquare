using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A junction is drawn again after a road edit only when what it draws from the lanes changed (issue #1124):
    /// its stamp reads the lanes' and turns' contents, not their places in the network.
    /// </summary>
    public class JunctionDrawStampTests
    {
        static Bezier3 Line(float3 a, float3 b) => new Bezier3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b);

        /// <summary>
        /// A two-arm junction at the origin (segments <paramref name="first"/> and <paramref name="first"/> + 1), one lane in
        /// and one out and a turn between them; <paramref name="first"/> other segments of one lane each come before it,
        /// as roads elsewhere on the map would.
        /// </summary>
        static LaneNetwork Network(int first, float turnBend = 0f, ApproachRule rule = ApproachRule.Major)
        {
            int segments = first + 2;
            var lanes = new NetLane[segments];
            var starts = new int[segments + 1];
            for (int s = 0; s < segments; s++)
            {
                starts[s] = s;
                float3 a = new float3(1000f + s * 50f, 0f, 0f);
                lanes[s] = new NetLane { Segment = s, Type = LaneType.Driving, Width = 3.5f, Length = 40f, Curve = Line(a, a + new float3(40f, 0f, 0f)), FromJunction = -1, ToJunction = -1 };
            }

            starts[segments] = segments;
            lanes[first] = new NetLane { Segment = first, Type = LaneType.Driving, Width = 3.5f, Length = 40f, Curve = Line(new float3(-40f, 0f, 0f), float3.zero), FromJunction = -1, ToJunction = 0 };
            lanes[first + 1] = new NetLane { Segment = first + 1, Type = LaneType.Driving, Width = 3.5f, Length = 40f, Curve = Line(float3.zero, new float3(40f, 0f, 0f)), FromJunction = 0, ToJunction = -1 };
            var turn = new NetTurn { Junction = 0, From = first, To = first + 1, Type = TurnType.Straight, Curve = Line(new float3(-1f, 0f, 0f), new float3(1f, 0f, turnBend)), Length = 2f };
            return new LaneNetwork
            {
                Lanes = lanes,
                Turns = new[] { turn },
                Arms = new[] { new NetArm { Segment = first, Rule = rule }, new NetArm { Segment = first + 1, Rule = ApproachRule.Major } },
                Junctions = new[] { new NetJunction { ArmStart = 0, ArmCount = 2, TurnStart = 0, TurnCount = 1 } },
                SegmentLaneStart = starts,
            };
        }

        [Test]
        public void RoadsAddedElsewhereLeaveAJunctionsStampAlone()
        {
            Assert.AreEqual(JunctionDrawStamp.Of(Network(0), 0), JunctionDrawStamp.Of(Network(5), 0), "its lanes and turn moved down the arrays, unchanged");
        }

        [Test]
        public void AChangedTurnOrRuleChangesTheStamp()
        {
            ulong plain = JunctionDrawStamp.Of(Network(2), 0);
            Assert.AreNotEqual(plain, JunctionDrawStamp.Of(Network(2, turnBend: 0.5f), 0), "the track or paint through it moved");
            Assert.AreNotEqual(plain, JunctionDrawStamp.Of(Network(2, rule: ApproachRule.Stop), 0), "a stop line now");
        }

        [Test]
        public void NoJunctionHasNoStamp()
        {
            Assert.AreEqual(0UL, JunctionDrawStamp.Of(null, 0));
            Assert.AreEqual(0UL, JunctionDrawStamp.Of(Network(0), 3));
            Assert.AreNotEqual(0UL, JunctionDrawStamp.Of(Network(0), 0));
        }
    }
}
