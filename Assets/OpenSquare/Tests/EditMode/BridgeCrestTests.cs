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
            List<(float along, float height)> bends = BridgeCrest.Plan(stations, water, 12f, default, 0.06f, 9f, Rules);
            Assert.That(bends.Count, Is.GreaterThanOrEqualTo(2));
            foreach ((float along, float height) in bends)
            {
                Assert.That(along < channel.From - Rules.PierMargin || along > channel.To + Rules.PierMargin, Is.True, "no support in the channel");
                Assert.That(height, Is.GreaterThanOrEqualTo(3.99f), "on its straight line, or over it");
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
            Assert.That(BridgeCrest.Plan(high, Water(high), 12f, default, 0.06f, 9f, Rules), Is.Empty);
            Assert.That(BridgeCrest.Plan(near, Water(near), 12f, default, 0.06f, 9f, Rules), Is.Empty);
        }

        /// <summary>Flat land at 0 with a road drawn along it, half a metre up.</summary>
        static List<BridgeStation> Flat(float length)
        {
            var stations = new List<BridgeStation>();
            for (float s = 0f; s <= length; s += 4f) stations.Add(new BridgeStation(s, 0.5f, 0f, float.NaN));
            return stations;
        }

        static float HeightAt(List<(float along, float height)> bends, float length, float s)
        {
            var line = new List<(float along, float height)> { (0f, 0.5f) };
            line.AddRange(bends);
            line.Add((length, 0.5f));
            int i = 1;
            while (i < line.Count - 1 && s > line[i].along) i++;
            return line[i - 1].height + (line[i].height - line[i - 1].height) * (s - line[i - 1].along) / (line[i].along - line[i - 1].along);
        }

        [Test]
        public void ARoadClimbsOverARailwayAsLateAsItCan()
        {
            var railway = new[] { new BridgeObstacle(ObstacleKind.Rail, 595f, 605f, 7f, noPiers: true) };
            List<(float along, float height)> bends = BridgeCrest.Plan(Flat(1200f), railway, 10f, default, 0.06f, 9f, Rules);
            Assert.That(bends.Count, Is.EqualTo(4), "a foot and a head each side");
            Assert.That(bends[0].height, Is.EqualTo(0.5f).Within(0.01f), "on the ground until the ramp begins");
            Assert.That(bends[0].along, Is.GreaterThan(400f));
            Assert.That((bends[1].height - bends[0].height) / (bends[1].along - bends[0].along), Is.EqualTo(0.06f).Within(0.001f), "as steep as it may");
            Assert.That(HeightAt(bends, 1200f, 600f), Is.GreaterThanOrEqualTo(8.54f));
            foreach ((float along, float _) in bends) Assert.That(along <= 595f - Rules.PierMargin || along >= 605f + Rules.PierMargin, Is.True, "no support on the track");

            // A railway climbs less steeply, so its ramp is longer; with no room for it there is no crest.
            List<(float along, float height)> gentle = BridgeCrest.Plan(Flat(1200f), railway, 10f, default, 0.02f, 9f, Rules);
            Assert.That(gentle[0].along, Is.LessThan(bends[0].along - 100f));
            Assert.That(BridgeCrest.Plan(Flat(1200f), railway, 10f, default, 0.01f, 9f, Rules), Is.Empty);
        }

        [Test]
        public void BendsStandClearOfTheRoadsBesideAndTheJoints()
        {
            // A street 12 m past the railway: no support between its kerbs either.
            var both = new[] { new BridgeObstacle(ObstacleKind.Rail, 595f, 605f, 7f, noPiers: true), new BridgeObstacle(ObstacleKind.Road, 606f, 622f, 5.5f, noPiers: true) };
            List<(float along, float height)> bends = BridgeCrest.Plan(Flat(1200f), both, 10f, default, 0.06f, 9f, Rules);
            Assert.That(bends, Is.Not.Empty);
            foreach ((float along, float _) in bends) Assert.That(along <= 595f - Rules.PierMargin || along >= 622f + Rules.PierMargin, Is.True);

            // A street it joins on the level where its ramp would begin: the foot keeps a piece of road from it.
            List<(float along, float height)> alone = BridgeCrest.Plan(Flat(1200f), both, 10f, default, 0.06f, 9f, Rules);
            float joint = alone[0].along + 2f;
            List<(float along, float height)> kept = BridgeCrest.Plan(Flat(1200f), both, 10f, default, 0.06f, 9f, Rules, new[] { joint });
            foreach ((float along, float _) in kept) Assert.That(Math.Abs(along - joint), Is.GreaterThanOrEqualTo(8.98f));
        }

        [Test]
        public void ABridgeTooLowOverARoofRisesOverIt()
        {
            var stations = new List<BridgeStation>();
            for (float s = 0f; s <= 1200f; s += 4f) stations.Add(new BridgeStation(s, 10f, 0f, float.NaN));
            var roof = new[] { new BridgeObstacle(ObstacleKind.Building, 580f, 620f, 14.5f, noPiers: true) };
            List<(float along, float height)> bends = BridgeCrest.Plan(stations, roof, 12f, default, 0.06f, 9f, Rules);
            Assert.That(bends.Count, Is.EqualTo(4));
            Assert.That(bends[1].height, Is.GreaterThan(16f));
            Assert.That(bends[0].height, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void ACrossingThatTurnsDownALakeAsksMoreOfTheBridgeItGoesOnFrom()
        {
            // The lake of BridgeConnectionTests: water at 40 m, a first bridge at z 40 from x -400 to 60 with its deck at 56 m.
            static List<(float x, float z)> Go(params (float x, float z)[] corners)
            {
                var way = new List<(float x, float z)> { corners[0] };
                for (int i = 1; i < corners.Length; i++)
                {
                    float dx = corners[i].x - corners[i - 1].x, dz = corners[i].z - corners[i - 1].z;
                    int steps = (int)Math.Round((Math.Abs(dx) + Math.Abs(dz)) / 4f);
                    for (int k = 1; k <= steps; k++) way.Add((corners[i - 1].x + dx * k / steps, corners[i - 1].z + dz * k / steps));
                }

                return way;
            }

            static List<BridgeStation> Over(List<(float x, float z)> way)
            {
                var stations = new List<BridgeStation>();
                for (int i = 0; i < way.Count; i++)
                {
                    float ground = 44f - 17.2f * (float)Math.Exp(-(way[i].x * way[i].x + way[i].z * way[i].z) / 14400f);
                    stations.Add(new BridgeStation(i * 4f, 56f, ground, ground < 40f ? 40f : float.NaN));
                }

                return stations;
            }

            WaterCrossing Crossing(params (float x, float z)[] corners)
            {
                List<(float x, float z)> way = Go(corners);
                return new WaterCrossing(way, Over(way), Rules);
            }

            BridgeObstacle Channel(WaterCrossing crossing) => crossing.Water.Find(o => o.Kind == ObstacleKind.Channel);
            WaterCrossing alone = Crossing((-400f, 40f), (60f, 40f), (400f, 40f)), turned = Crossing((-400f, 40f), (60f, 40f), (60f, -400f));
            Assert.That(alone.Water[0].To - alone.Water[0].From, Is.EqualTo(276f).Within(5f));
            Assert.That(Channel(alone).Top, Is.EqualTo(49.1f).Within(0.01f));
            Assert.That(Channel(alone).To - Channel(alone).From, Is.EqualTo(80f).Within(0.1f));
            Assert.That(turned.Water[0].To - turned.Water[0].From, Is.EqualTo(368f).Within(5f));
            Assert.That(Channel(turned).Top, Is.EqualTo(65f).Within(0.01f));
            Assert.That(Channel(turned).To - Channel(turned).From, Is.EqualTo(147f).Within(3f));
            Assert.That(Channel(turned).From, Is.LessThan(340f), "well onto the first bridge, which ends at 460 m");

            // The first bridge under each of them.
            List<BridgeStation> first = Over(Go((-400f, 40f), (60f, 40f)));
            List<BridgeObstacle> On(WaterCrossing crossing) => crossing.On(-400f, 40f, 60f, 40f, 460f, Rules.PierMargin);
            BridgeDesign built = BridgeDesigner.Design(first, null, 12f, BridgeStyle.Auto, Rules, null, new BridgeEnds(BridgeEnd.New, BridgeEnd.New), On(alone));
            Assert.That(built.Valid, Is.True);
            Assert.That(BridgeDesigner.Recheck(first, On(alone), built, Rules), Is.Empty);
            Assert.That(BridgeDesigner.Recheck(first, On(turned), built, Rules).Exists(i => i.Kind == BridgeIssueKind.LowClearance && i.Over == ObstacleKind.Channel && i.Short > 9f), Is.True);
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
