using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>A lane for the turn across the oncoming traffic: painted, or built down the middle (issue #728). Plain .NET.</summary>
    public sealed class TurningLaneEditsTests
    {
        static LaneSpec Car(LaneDirection direction, TurnMask turns = TurnMask.None) => new LaneSpec(LaneType.Driving, direction, turns: turns);

        /// <summary>As the game lays a road: where traffic keeps right the lanes going back are on the left.</summary>
        static CrossSection Road(TrafficSide side, int each, params LaneSpec[] middle)
        {
            LaneDirection left = side == TrafficSide.Right ? LaneDirection.Backward : LaneDirection.Forward;
            LaneDirection right = side == TrafficSide.Right ? LaneDirection.Forward : LaneDirection.Backward;
            var road = new CrossSection { Name = "Test", SpeedLimit = 50f / 3.6f };
            road.Lanes.Add(new LaneSpec(LaneType.Sidewalk, LaneDirection.Both));
            for (int i = 0; i < each; i++) road.Lanes.Add(Car(left));
            road.Lanes.AddRange(middle);
            for (int i = 0; i < each; i++) road.Lanes.Add(Car(right));
            road.Lanes.Add(new LaneSpec(LaneType.Sidewalk, LaneDirection.Both));
            return road;
        }

        [Test]
        public void TheInnerLaneIsPaintedForTheTurnAcross([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side,
            [Values(LaneDirection.Forward, LaneDirection.Backward)] LaneDirection direction)
        {
            CrossSection road = Road(side, 2);
            CrossSection painted = road.WithAcrossArrows(direction, side);
            TurnMask across = side == TrafficSide.Right ? TurnMask.Left : TurnMask.Right;
            TurnMask near = side == TrafficSide.Right ? TurnMask.Right : TurnMask.Left;
            int inner = TurningLaneEdits.InnerLane(road, direction, side, out int lanes);
            Assert.That(lanes, Is.EqualTo(2));
            Assert.That(inner, Is.EqualTo(road.Lanes[2].Direction == direction ? 2 : 3), "beside the oncoming traffic");
            for (int i = 1; i <= 4; i++)
            {
                TurnMask expected = road.Lanes[i].Direction != direction ? TurnMask.None : i == inner ? across : TurnMask.Straight | near;
                Assert.That(painted.Lanes[i].Turns, Is.EqualTo(expected), $"lane {i}");
            }

            Assert.That(road.Lanes.All(l => l.Turns == TurnMask.None), Is.True, "the input is left alone");
        }

        [Test]
        public void OneLaneOrPaintedLanesAreNotPainted()
        {
            Assert.That(Road(TrafficSide.Right, 1).WithAcrossArrows(LaneDirection.Forward, TrafficSide.Right), Is.Null);
            CrossSection own = Road(TrafficSide.Right, 2);
            own.Lanes[3] = Car(LaneDirection.Forward, TurnMask.Straight);
            Assert.That(own.WithAcrossArrows(LaneDirection.Forward, TrafficSide.Right), Is.Null, "the player's own arrows stay");
        }

        [Test]
        public void ATurningLaneGoesBetweenTheTwoDirections([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side)
        {
            CrossSection road = Road(side, 1);
            CrossSection wider = road.WithTurningLane();
            Assert.That(wider.Lanes.Select(l => l.Type),
                Is.EqualTo(new[] { LaneType.Sidewalk, LaneType.Driving, LaneType.SharedLeftTurn, LaneType.Driving, LaneType.Sidewalk }));
            Assert.That(wider.TotalWidth, Is.EqualTo(road.TotalWidth + LaneType.SharedLeftTurn.DefaultWidth()).Within(1e-3f));
            Assert.That(road.Lanes.Count, Is.EqualTo(4));
        }

        [Test]
        public void ANarrowMedianIsWidenedAndAWideOneIsRoomAlready()
        {
            CrossSection narrow = Road(TrafficSide.Right, 1, new LaneSpec(LaneType.Median, LaneDirection.Both, 1.5f)).WithTurningLane();
            Assert.That(narrow.Lanes[2].Type, Is.EqualTo(LaneType.Median));
            Assert.That(narrow.Lanes[2].Width, Is.EqualTo(3f).Within(1e-3f));
            Assert.That(Road(TrafficSide.Right, 1, new LaneSpec(LaneType.Median, LaneDirection.Both, 4f)).WithTurningLane(), Is.Null);
        }

        [Test]
        public void NoTurningLaneOverTramTrackOrOnAOneWayRoad()
        {
            var tracks = new[] { new LaneSpec(LaneType.LightRail, LaneDirection.Backward), new LaneSpec(LaneType.LightRail, LaneDirection.Forward) };
            Assert.That(Road(TrafficSide.Right, 1, tracks).WithTurningLane(), Is.Null);
            var oneWay = new CrossSection { Name = "One way", SpeedLimit = 10f };
            oneWay.Lanes.Add(Car(LaneDirection.Forward));
            oneWay.Lanes.Add(Car(LaneDirection.Forward));
            Assert.That(oneWay.WithTurningLane(), Is.Null);
        }
    }
}
