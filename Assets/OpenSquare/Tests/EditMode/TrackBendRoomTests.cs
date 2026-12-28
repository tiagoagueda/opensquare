using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The track tool's refusal of a bend or branch with no room for its curve (#1154).</summary>
    public class TrackBendRoomTests
    {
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
        public void AShallowBranchOffALineIsATurnoutNotAHairpin([Values(1f, 9f, 30f)] float angle, [Values(0f, 180f)] float along, [Values(-1f, 1f)] float side)
        {
            // #1414: read against the arm it leaves alongside, a branch at 9° is a bend of 171° that would need 2.4 km. No train takes it.
            var arms = new List<IntersectionGeometry.Arm> { Arm(180f, 300f), Arm(0f, 200f), Arm(along + side * angle, 300f) };
            Assert.That(TrackJunctionRoom.NoRoom(arms, 2, out float turn, out _, out _), Is.False, $"a {turn}° turn");

            // Its switch is still looked at by its own rule, along the arm it leaves beside.
            Assert.That(TrackJunctionRoom.Branches(arms, 2, out int beside, out _), Is.True);
            Assert.That(beside, Is.EqualTo(along == 0f ? 1 : 0));
        }

        [Test]
        public void ASecondBranchFromTheSameSwitchIsNoHairpinWithTheFirst()
        {
            var arms = new List<IntersectionGeometry.Arm> { Arm(180f, 300f), Arm(0f, 300f), Arm(9f, 300f), Arm(-9f, 300f) };
            Assert.That(TrackJunctionRoom.NoRoom(arms, 3, out float turn, out _, out _), Is.False, $"a {turn}° turn");
        }

        [Test]
        public void AHairpinBetweenTwoArmsIsStillRefused()
        {
            // The only way through is that bend, whatever roads meet there too.
            var arms = new List<IntersectionGeometry.Arm> { Arm(0f, 300f), Arm(9f, 300f) };
            Assert.That(TrackJunctionRoom.NoRoom(arms, 1, out float turn, out float need, out float have), Is.True);
            Assert.That(turn, Is.EqualTo(171f).Within(0.5f));
            Assert.That(need, Is.GreaterThan(have));

            IntersectionGeometry.Arm road = Arm(180f, 300f);
            road.TrackRadius = 0f;
            Assert.That(TrackJunctionRoom.NoRoom(new List<IntersectionGeometry.Arm> { Arm(0f, 300f), road, Arm(9f, 300f) }, 2, out _, out _, out _), Is.True, "a road is no way for its trains");

            // Three tracks all to one side: none runs through a switch to another, so each is a hairpin.
            Assert.That(TrackJunctionRoom.NoRoom(new List<IntersectionGeometry.Arm> { Arm(0f, 300f), Arm(20f, 300f), Arm(10f, 300f) }, 2, out _, out _, out _), Is.True);
        }

        [Test]
        public void ASharperBranchIsStillJudgedByTheRoomForItsCurves([Values(31f, 40f, 60f, 90f, 149f)] float angle)
        {
            // Past the switch's angle a branch curves on beyond its switch, and needs the room for it.
            List<IntersectionGeometry.Arm> Line(float length) => new List<IntersectionGeometry.Arm> { Arm(180f, length), Arm(0f, length), Arm(angle, length) };
            Assert.That(TrackJunctionRoom.NoRoom(Line(100f), 2, out _, out float need, out float have), Is.True);
            Assert.That(need, Is.GreaterThan(have));
            Assert.That(TrackJunctionRoom.NoRoom(Line(2000f), 2, out _, out _, out _), Is.False, "with room for every curve");
        }

        [Test]
        public void ATrackDrawnOffALineBranchesAlongTheNearestArm()
        {
            // #1147: a line through the node and a track drawn 15° off it: a branch, its switch along the 0° arm.
            var arms = new List<IntersectionGeometry.Arm> { Arm(180f, 300f), Arm(0f, 80f), Arm(15f, 200f) };
            Assert.That(TrackJunctionRoom.Branches(arms, 2, out int along, out float room), Is.True);
            Assert.That(along, Is.EqualTo(1));
            Assert.That(room, Is.EqualTo(80f).Within(2.5f), "the shorter of the two arms the switch lies in");

            // Track drawn on from a line's end is no branch.
            Assert.That(TrackJunctionRoom.Branches(new List<IntersectionGeometry.Arm> { Arm(180f, 300f), Arm(10f, 200f) }, 1, out _, out _), Is.False);
        }
    }
}
