using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Lane-change neighbours where a fork trims a piece's lanes at a skew, and on ordinary pieces (#1249).</summary>
    public class LaneNeighbourTests
    {
        /// <summary>A lane from <paramref name="x0"/> to <paramref name="x1"/> east, <paramref name="z"/> metres north of the axis.</summary>
        static int Strip(TrafficNetworkBuilder b, LaneKind kind, int from, int to, float x0, float x1, float z) =>
            b.AddLane(kind, from, to, new Polyline(new float3(x0, 0, z), new float3(x1, 0, z)), 14f, 1);

        static TrafficNetwork Skewed(float mirror, out int[] ids)
        {
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0));
            int j = b.AddIntersection(new float3(300, 0, 0));
            // Three car lanes trimmed at different places: their middles are 20 m and 45 m apart along the road.
            ids = new[]
            {
                Strip(b, LaneKind.Driving, a, j, 0f, 300f, -3.5f * mirror),
                Strip(b, LaneKind.Driving, a, j, 40f, 220f, 0f),
                Strip(b, LaneKind.Driving, a, j, 90f, 300f, 3.5f * mirror),
            };
            return b.Build();
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void SkewedTrimKeepsEveryPairOfAdjacentLanesNeighbours(float mirror)
        {
            TrafficNetwork n = Skewed(mirror, out int[] ids);
            Lane right = n.Lanes[ids[0]], mid = n.Lanes[ids[1]], left = n.Lanes[ids[2]];
            // Mirrored (the other side of the axis) the geometry runs the other way round: left and right swap.
            int nearSide(Lane l) => mirror > 0f ? l.LeftLane : l.RightLane;
            int farSide(Lane l) => mirror > 0f ? l.RightLane : l.LeftLane;
            Assert.That(nearSide(right), Is.EqualTo(ids[1]));
            Assert.That(nearSide(mid), Is.EqualTo(ids[2]));
            Assert.That(farSide(mid), Is.EqualTo(ids[0]));
            Assert.That(farSide(left), Is.EqualTo(ids[1]));
            Assert.That(farSide(right), Is.EqualTo(-1));
            Assert.That(nearSide(left), Is.EqualTo(-1), "no jumping a lane");
            Assert.That(n.HasLaneChanges, Is.True);
        }

        [Test]
        public void LanesThatDoNotOverlapAlongTheRoadAreNotNeighbours()
        {
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0));
            int j = b.AddIntersection(new float3(300, 0, 0));
            int x = Strip(b, LaneKind.Driving, a, j, 0f, 60f, 0f);
            int y = Strip(b, LaneKind.Driving, a, j, 200f, 300f, 3.5f);
            TrafficNetwork n = b.Build();
            Assert.That(n.Lanes[x].LeftLane, Is.EqualTo(-1));
            Assert.That(n.Lanes[y].RightLane, Is.EqualTo(-1));
        }

        /// <summary>The rule as it was before #1249: middle to middle, level within 3 m.</summary>
        static void OldNeighbours(TrafficNetwork network, Dictionary<int, (int, int)> result)
        {
            foreach (Lane lane in network.LaneList)
            {
                if (lane.Kind != LaneKind.Driving && lane.Kind != LaneKind.Bus)
                {
                    continue;
                }

                float3 mid = lane.Path.PointAt(lane.Length * 0.5f);
                float3 dir = lane.Path.DirectionAt(lane.Length * 0.5f);
                float bl = float.PositiveInfinity, br = float.PositiveInfinity;
                int left = -1, right = -1;
                foreach (Lane o in network.LaneList)
                {
                    if (o.Id == lane.Id || o.From != lane.From || o.To != lane.To || o.Kind != LaneKind.Driving && o.Kind != LaneKind.Bus)
                    {
                        continue;
                    }

                    if (math.dot(o.Path.DirectionAt(o.Length * 0.5f).xz, dir.xz) < 0.9f)
                    {
                        continue;
                    }

                    float3 rel = o.Path.PointAt(o.Length * 0.5f) - mid;
                    float along = math.abs(math.dot(rel.xz, dir.xz));
                    float across = dir.x * rel.z - dir.z * rel.x;
                    float side = math.abs(across);
                    if (along > 3f || side < 0.5f || side > 5.5f)
                    {
                        continue;
                    }

                    if (across > 0f && side < bl)
                    {
                        bl = side;
                        left = o.Id;
                    }
                    else if (across < 0f && side < br)
                    {
                        br = side;
                        right = o.Id;
                    }
                }

                result[lane.Id] = (left, right);
            }
        }

        [Test]
        public void OrdinaryRoadsGiveTheSameNeighboursAsBefore()
        {
            int roads = 0;
            foreach (int lanes in new[] { 1, 2, 3, 4, 6 })
            foreach (float width in new[] { 3f, 3.5f, 3.75f })
            foreach (float length in new[] { 12f, 80f, 300f })
            foreach (float angle in new[] { 0f, 0.4f, 1.5708f, 2.9f, -2.2f })
            foreach (float bend in new[] { 0f, 0.3f, -0.5f })
            foreach (float side in new[] { 1f, -1f })
            {
                var b = new TrafficNetworkBuilder();
                float2 u = new float2(math.cos(angle), math.sin(angle));
                float2 v = new float2(-u.y, u.x) * side;
                int p = b.AddIntersection(new float3(0, 0, 0));
                int q = b.AddIntersection(new float3(u.x * length, 0, u.y * length));
                for (int i = 0; i < lanes; i++)
                {
                    float off = (i - (lanes - 1) * 0.5f) * width;
                    var pts = new List<float3>();
                    for (int k = 0; k <= 8; k++)
                    {
                        float t = k / 8f;
                        // A bend: the road swings sideways by up to bend * length / 4 in the middle, lanes offset across it.
                        float swing = bend * length * 0.25f * 4f * t * (1f - t);
                        float2 d = u + (v * side) * (bend * (1f - 2f * t));
                        d = math.normalize(d);
                        float2 n = new float2(-d.y, d.x);
                        float2 pos = u * (length * t) + v * side * swing + n * off;
                        pts.Add(new float3(pos.x, 0, pos.y));
                    }

                    b.AddLane(i == 1 && lanes > 3 ? LaneKind.Bus : LaneKind.Driving, p, q, new Polyline(pts.ToArray()), 14f, 1);
                }

                TrafficNetwork net = b.Build();
                var old = new Dictionary<int, (int, int)>();
                OldNeighbours(net, old);
                foreach (Lane l in net.LaneList)
                {
                    if (!old.TryGetValue(l.Id, out (int, int) o) || l.Length < 1f)
                    {
                        continue;
                    }

                    Assert.That((l.LeftLane, l.RightLane), Is.EqualTo(o), $"lanes {lanes} width {width} length {length} angle {angle} bend {bend}: lane {l.Id}");
                }

                roads++;
            }

            Assert.That(roads, Is.EqualTo(5 * 3 * 3 * 5 * 3 * 2));
        }

        [Test]
        public void ABusLaneBesideCarLanesIsANeighbourButParkingIsNot()
        {
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0));
            int j = b.AddIntersection(new float3(200, 0, 0));
            // From the right: parking, bus lane, car lane, car lane (the car lanes trimmed at a skew).
            int park = Strip(b, LaneKind.Parking, a, j, 0f, 200f, -5f);
            int bus = Strip(b, LaneKind.Bus, a, j, 0f, 200f, -2f);
            int car1 = Strip(b, LaneKind.Driving, a, j, 30f, 200f, 1.5f);
            int car2 = Strip(b, LaneKind.Driving, a, j, 70f, 200f, 5f);
            TrafficNetwork n = b.Build();
            Assert.That(n.Lanes[park].LeftLane, Is.EqualTo(-1));
            Assert.That(n.Lanes[park].RightLane, Is.EqualTo(-1));
            Assert.That(n.Lanes[bus].RightLane, Is.EqualTo(-1), "the parking lane is not to change into");
            Assert.That(n.Lanes[bus].LeftLane, Is.EqualTo(car1));
            Assert.That(n.Lanes[car1].RightLane, Is.EqualTo(bus));
            Assert.That(n.Lanes[car1].LeftLane, Is.EqualTo(car2));
            Assert.That(n.Lanes[car2].RightLane, Is.EqualTo(car1));
            Assert.That(n.Lanes[car2].LeftLane, Is.EqualTo(-1));
        }
    }
}
