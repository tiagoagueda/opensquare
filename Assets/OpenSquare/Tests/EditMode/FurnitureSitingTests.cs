using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Where street lamp poles and signal posts stand across a road (#1132): never in a lane, from the road's own width. Unity-free.</summary>
    public class FurnitureSitingTests
    {
        static List<SitingStrip> Strips(params (LaneType type, float width)[] strips)
        {
            var list = new List<SitingStrip>();
            foreach ((LaneType type, float width) in strips) list.Add(new SitingStrip(type, width));
            return list;
        }

        /// <summary>A street: a 2 m walk, two 3.5 m lanes, a 2 m walk.</summary>
        static List<SitingStrip> Street() => Strips((LaneType.Sidewalk, 2f), (LaneType.Driving, 3.5f), (LaneType.Driving, 3.5f), (LaneType.Sidewalk, 2f));

        [Test]
        public void ThePoleOfAStreetStandsOnItsWalkHalfAMetreFromTheOuterEdge()
        {
            List<SitingStrip> street = Street();
            Assert.That(FurnitureSiting.PoleOffset(street, true), Is.EqualTo(5.5f - 0.5f).Within(1e-4f));
            Assert.That(FurnitureSiting.PoleOffset(street, false), Is.EqualTo(5.5f - 0.5f).Within(1e-4f));
            Assert.That(FurnitureSiting.InTrafficStrip(street, 5f), Is.False);
            Assert.That(FurnitureSiting.InTrafficStrip(street, -5f), Is.False);
        }

        [Test]
        public void AMotorwayHasItsPolesOnTheShoulderNotInTheLanes()
        {
            // The built-in motorway: 3 m shoulder, two lanes, 1 m shoulder, 3 m median, 1 m shoulder, two lanes, 3 m shoulder.
            List<SitingStrip> motorway = Strips(
                (LaneType.Shoulder, 3f), (LaneType.Driving, 3.75f), (LaneType.Driving, 3.75f), (LaneType.Shoulder, 1f), (LaneType.Median, 3f),
                (LaneType.Shoulder, 1f), (LaneType.Driving, 3.75f), (LaneType.Driving, 3.75f), (LaneType.Shoulder, 3f));
            float half = FurnitureSiting.Total(motorway) * 0.5f;
            foreach (bool right in new[] { true, false })
            {
                float offset = FurnitureSiting.PoleOffset(motorway, right);
                Assert.That(offset, Is.EqualTo(half - 0.5f).Within(1e-4f));
                Assert.That(FurnitureSiting.InTrafficStrip(motorway, right ? offset : -offset), Is.False);
            }
        }

        [Test]
        public void ARoadWithNoWalkOrVergeGetsItsPolesJustOutsideTheAsphalt()
        {
            List<SitingStrip> bare = Strips((LaneType.Driving, 3.5f), (LaneType.Driving, 3.5f));
            Assert.That(FurnitureSiting.PoleOffset(bare, true), Is.EqualTo(3.5f + FurnitureSiting.Verge).Within(1e-4f));
            Assert.That(FurnitureSiting.InTrafficStrip(bare, FurnitureSiting.PoleOffset(bare, true)), Is.False);
            Assert.That(FurnitureSiting.InTrafficStrip(bare, -FurnitureSiting.PoleOffset(bare, false)), Is.False);
        }

        [Test]
        public void ANarrowKerbStripIsNotWideEnoughForAPole()
        {
            List<SitingStrip> kerb = Strips((LaneType.Buffer, 0.5f), (LaneType.Driving, 3.5f), (LaneType.Driving, 3.5f), (LaneType.Buffer, 0.5f));
            float offset = FurnitureSiting.PoleOffset(kerb, true);
            Assert.That(offset, Is.EqualTo(3.5f + FurnitureSiting.Verge).Within(1e-4f));
            Assert.That(FurnitureSiting.InTrafficStrip(kerb, offset), Is.False);
        }

        [Test]
        public void PolesOfAPathStandOnThePathNotOutInTheGrass()
        {
            // The fixed 5.4 m offset put them 4.2 m past a footpath's edge, 2.9 m past a shared path's.
            List<SitingStrip> footpath = Strips((LaneType.Sidewalk, 2.4f));
            Assert.That(FurnitureSiting.SingleRow(footpath), Is.True);
            Assert.That(FurnitureSiting.PoleOffset(footpath, true), Is.EqualTo(1.2f - 0.5f).Within(1e-4f));

            List<SitingStrip> shared = Strips((LaneType.Sidewalk, 2f), (LaneType.Biking, 3f));
            // The walk is on its left, the cycle lane on its right: the one row goes on the walk.
            Assert.That(FurnitureSiting.RowOnRight(shared), Is.False);
            float offset = FurnitureSiting.PoleOffset(shared, false);
            Assert.That(offset, Is.LessThanOrEqualTo(FurnitureSiting.Total(shared) * 0.5f));
            Assert.That(FurnitureSiting.InTrafficStrip(shared, -offset), Is.False);
            Assert.That(FurnitureSiting.RowOnRight(footpath), Is.True);
        }

        [Test]
        public void OnlyPathsGetOneRow()
        {
            Assert.That(FurnitureSiting.SingleRow(Strips((LaneType.Biking, 3f))), Is.True);
            Assert.That(FurnitureSiting.SingleRow(Street()), Is.False);
        }

        [Test]
        public void OneSidedRoadsPutPolesWhereTheirStripsAre()
        {
            // Lanes on the left, a walk on the right: the left pole goes just outside the lanes, the right on the walk.
            List<SitingStrip> lopsided = Strips((LaneType.Driving, 3.5f), (LaneType.Driving, 3.5f), (LaneType.Sidewalk, 2f));
            float half = FurnitureSiting.Total(lopsided) * 0.5f;
            Assert.That(FurnitureSiting.PoleOffset(lopsided, true), Is.EqualTo(half - 0.5f).Within(1e-4f));
            Assert.That(FurnitureSiting.PoleOffset(lopsided, false), Is.EqualTo(half + FurnitureSiting.Verge).Within(1e-4f));
            Assert.That(FurnitureSiting.InTrafficStrip(lopsided, -FurnitureSiting.PoleOffset(lopsided, false)), Is.False);
        }

        [Test]
        public void TheCheckFindsABaseInALane()
        {
            List<SitingStrip> street = Street();
            Assert.That(FurnitureSiting.InTrafficStrip(street, 0f), Is.True, "the centre line");
            Assert.That(FurnitureSiting.InTrafficStrip(street, 3.2f), Is.True, "in the right lane");
            Assert.That(FurnitureSiting.InTrafficStrip(street, 3.4f), Is.True, "at the lane's edge, within the base's margin");
            Assert.That(FurnitureSiting.InTrafficStrip(street, 5.4f), Is.False, "the old fixed offset, on this road's walk");

            // The old offset on a motorway stood in its lanes.
            List<SitingStrip> motorway = Strips(
                (LaneType.Shoulder, 3f), (LaneType.Driving, 3.75f), (LaneType.Driving, 3.75f), (LaneType.Shoulder, 1f), (LaneType.Median, 3f),
                (LaneType.Shoulder, 1f), (LaneType.Driving, 3.75f), (LaneType.Driving, 3.75f), (LaneType.Shoulder, 3f));
            Assert.That(FurnitureSiting.InTrafficStrip(motorway, 5.4f), Is.True);
        }

        // ---------- signal approaches ----------

        static ApproachLane Lane(float x, float z, float hx, float hz) => new ApproachLane(x, z, hx, hz);

        [Test]
        public void FourLanesArrivingSideBySideAreOneApproach()
        {
            // Heading east (+x), stop lines level, lanes 3.5 m apart across the road (z).
            var lanes = new List<ApproachLane>();
            for (int i = 0; i < 4; i++) lanes.Add(Lane(-8f, 3.5f * i, 1f, 0f));
            int[] group = SignalApproaches.Group(lanes);
            Assert.That(group, Is.EqualTo(new[] { 0, 0, 0, 0 }));
        }

        [Test]
        public void TheArmsOfAJunctionAreApproachesOfTheirOwn()
        {
            var lanes = new List<ApproachLane>
            {
                Lane(-8f, 0f, 1f, 0f), Lane(-8f, 3.5f, 1f, 0f),     // from the west
                Lane(8f, 0f, -1f, 0f), Lane(8f, -3.5f, -1f, 0f),    // from the east
                Lane(0f, 8f, 0f, -1f), Lane(3.5f, 8f, 0f, -1f),     // from the north
            };
            int[] group = SignalApproaches.Group(lanes);
            Assert.That(group, Is.EqualTo(new[] { 0, 0, 2, 2, 4, 4 }));
        }

        [Test]
        public void LanesWithStopLinesFarApartAlongTheRoadAreNotOneApproach()
        {
            var lanes = new List<ApproachLane> { Lane(-8f, 0f, 1f, 0f), Lane(-40f, 3.5f, 1f, 0f) };
            Assert.That(SignalApproaches.Group(lanes), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void ALaneThatBendsAFewDegreesStaysInItsApproach()
        {
            float c = (float)System.Math.Cos(5.0 * System.Math.PI / 180.0), s = (float)System.Math.Sin(5.0 * System.Math.PI / 180.0);
            var lanes = new List<ApproachLane> { Lane(-8f, 0f, 1f, 0f), Lane(-8f, 3.5f, c, s) };
            Assert.That(SignalApproaches.Group(lanes), Is.EqualTo(new[] { 0, 0 }));
        }

        [Test]
        public void NoLanesGiveNoGroups()
        {
            Assert.That(SignalApproaches.Group(new List<ApproachLane>()), Is.Empty);
        }

        [Test]
        public void ARoadWithAMedianGetsASecondPostOnIt()
        {
            // Two lanes arriving at 1.75 and 5.25, the opposing carriageway leaving at -5.25 and -8.75: 10.5 m centre to centre.
            SignalPostPlan plan = SignalPosts.Plan(new[] { 1.75f, 5.25f }, new[] { -5.25f, -8.75f });
            Assert.That(plan.KerbAcross, Is.EqualTo(5.25f + 2.6f).Within(1e-4f));
            Assert.That(plan.HasMedian, Is.True);
            Assert.That(plan.MedianAcross, Is.EqualTo((1.75f - 5.25f) * 0.5f).Within(1e-4f));
            Assert.That(plan.HasArm, Is.False);
        }

        [Test]
        public void ARoadWithNoRoomBetweenItsCarriagewaysHasNoMedianPost()
        {
            // An ordinary two-way street: the opposing lane is one lane width away, so a post there would stand in it.
            SignalPostPlan plan = SignalPosts.Plan(new[] { 1.75f }, new[] { -1.75f });
            Assert.That(plan.HasMedian, Is.False);
            Assert.That(SignalPosts.Plan(new[] { 1.75f }, new float[0]).HasMedian, Is.False);
        }

        [Test]
        public void TheMedianPostStandsClearOfBothCarriageways()
        {
            SignalPostPlan plan = SignalPosts.Plan(new[] { 1.75f, 5.25f }, new[] { -3.2f });
            Assert.That(plan.HasMedian, Is.True);
            Assert.That(plan.MedianAcross, Is.GreaterThan(-3.2f + SignalPosts.LaneWidth * 0.5f));
            Assert.That(plan.MedianAcross, Is.LessThan(1.75f - SignalPosts.LaneWidth * 0.5f));
        }

        [Test]
        public void AWideApproachIsHungFromAMastArmOverItsLanes()
        {
            SignalPostPlan plan = SignalPosts.Plan(new[] { 1.75f, 5.25f, 8.75f }, new float[0]);
            Assert.That(plan.HasArm, Is.True);
            Assert.That(plan.ArmFrom, Is.EqualTo(plan.KerbAcross));
            Assert.That(plan.ArmTo, Is.EqualTo(1.75f).Within(1e-4f));
            Assert.That(SignalPosts.Plan(new[] { 1.75f, 5.25f }, new float[0]).HasArm, Is.False);
        }
    }
}
