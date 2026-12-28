using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Tests
{
    /// <summary>A bridge as one crossing (#1765): the water of the whole river for each piece, and a crest over its channel.</summary>
    public class BridgeCrestTests
    {
        static readonly BridgeRules Rules = BridgeRules.Default();

        /// <summary>A river from <paramref name="from"/> to <paramref name="to"/>, 10 m deep in its middle, its surface at 0; banks at 2 m.</summary>
        static List<BridgeStation> River(float length, float from, float to, float deck)
        {
            var stations = new List<BridgeStation>();
            for (float s = 0f; s <= length; s += 4f)
            {
                bool wet = s > from && s < to;
                stations.Add(new BridgeStation(s, deck, wet ? -10f + 8f * Math.Abs(2f * (s - from) / (to - from) - 1f) : 2f, wet ? 0f : float.NaN));
            }

            return stations;
        }

        static List<BridgeObstacle> Water(List<BridgeStation> stations)
        {
            var water = new List<BridgeObstacle>();
            BridgeDesigner.AddWater(stations, Rules, water);
            return water;
        }

        [Test]
        public void ARoadBetweenLowBanksClimbsOverTheChannelAndComesDown()
        {
            List<BridgeStation> stations = River(1600f, 600f, 1000f, 4f);
            List<BridgeObstacle> water = Water(stations);
            BridgeObstacle channel = water.Find(o => o.Kind == ObstacleKind.Channel);
            Assert.That(channel.Top, Is.EqualTo(25f), "a river 400 m wide");
            List<(float along, float height)> bends = BridgeCrest.Plan(stations, water, 12f, BridgeStyle.Auto, 0.06f, 9f, Rules);
            Assert.That(bends.Count, Is.GreaterThanOrEqualTo(2));
            foreach ((float along, float height) in bends)
            {
                Assert.That(along < channel.From - Rules.PierMargin || along > channel.To + Rules.PierMargin, Is.True, "no support in the channel");
                Assert.That(height, Is.GreaterThan(4f));
            }

            var line = new List<(float along, float height)> { (0f, 4f) };
            line.AddRange(bends);
            line.Add((1600f, 4f));
            for (int i = 1; i < line.Count; i++)
            {
                Assert.That(Math.Abs(line[i].height - line[i - 1].height) / (line[i].along - line[i - 1].along), Is.LessThanOrEqualTo(0.0601f));
                if (line[i - 1].along < channel.To && line[i].along > channel.From) Assert.That(Math.Min(line[i].height, line[i - 1].height), Is.GreaterThan(26.4f));
            }
        }

        [Test]
        public void AHighRoadStaysStraightAndOneWithNoRoomToClimbKeepsItsRefusal()
        {
            List<BridgeStation> high = River(1600f, 600f, 1000f, 45f), near = River(480f, 40f, 440f, 4f);
            Assert.That(BridgeCrest.Plan(high, Water(high), 12f, BridgeStyle.Auto, 0.06f, 9f, Rules), Is.Empty);
            Assert.That(BridgeCrest.Plan(near, Water(near), 12f, BridgeStyle.Auto, 0.06f, 9f, Rules), Is.Empty);
        }

        [Test]
        public void EachPieceOfACrossingReadsTheWholeRiver()
        {
            List<BridgeStation> stations = River(1600f, 600f, 1000f, 45f);
            var points = new List<(float x, float z)>();
            foreach (BridgeStation s in stations) points.Add((s.Along, 0f));
            var whole = new WaterCrossing(points, stations, Rules);

            // The first 100 m of the river alone would be a channel for barges.
            List<BridgeObstacle> on = whole.On(500f, 0f, 700f, 0f, 200f, Rules.PierMargin);
            Assert.That(on.Exists(o => o.Kind == ObstacleKind.Channel), Is.False, "the channel lies further out");
            on = whole.On(500f, 0f, 800f, 0f, 300f, Rules.PierMargin);
            BridgeObstacle channel = on.Find(o => o.Kind == ObstacleKind.Channel);
            Assert.That(channel.Top, Is.EqualTo(25f), "the class of the whole width");
            Assert.That(channel.To, Is.GreaterThan(300f), "and the joint would stand in it");
            var piece = new List<BridgeStation>();
            foreach (BridgeStation s in stations) if (s.Along >= 500f && s.Along <= 800f) piece.Add(new BridgeStation(s.Along - 500f, s.Deck, s.Ground, s.Water));
            BridgeDesign design = BridgeDesigner.Design(piece, null, 12f, BridgeStyle.Auto, Rules, null, new BridgeEnds(BridgeEnd.New, BridgeEnd.New), on);
            Assert.That(design.Issues.Exists(i => i.Kind == BridgeIssueKind.EndOnObstacle && i.Over == ObstacleKind.Channel), Is.True);

            // Drawn from the other bank it is the same channel.
            BridgeObstacle back = whole.On(800f, 0f, 500f, 0f, 300f, Rules.PierMargin).Find(o => o.Kind == ObstacleKind.Channel);
            Assert.That(back.From, Is.EqualTo(300f - channel.To).Within(0.01f));
        }
    }
}
