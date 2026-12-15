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
    }
}
