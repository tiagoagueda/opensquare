using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The schematic network diagram's layout (issue #675).</summary>
    public class NetworkDiagramTests
    {
        static readonly DiagramStop[] NoStops = Array.Empty<DiagramStop>();

        /// <summary>A line there and back over these stops.</summary>
        static DiagramLine TwoWay(int id, params long[] stops) => new DiagramLine(id, stops.Concat(stops.Skip(1).Take(Math.Max(0, stops.Length - 2)).Reverse()));

        static DiagramStop At(long key, float x, float z, int hub = 0) => new DiagramStop(key, x, z, hub);

        static DiagramStation Of(NetworkDiagram d, long key) => d.Stations.Single(s => s.Keys.Contains(key));

        static int IndexOf(NetworkDiagram d, long key) => d.Stations.ToList().FindIndex(s => s.Keys.Contains(key));

        /// <summary>A made-up city: radial and ring lines and many crossing bus lines, from a fixed seed.</summary>
        internal static (List<DiagramStop> stops, List<DiagramLine> lines) City(int buses, int seed = 7)
        {
            var random = new Random(seed);
            var stops = new List<DiagramStop>();
            var lines = new List<DiagramLine>();
            long key = 1;
            int id = 1;

            long Stop(double x, double z)
            {
                stops.Add(At(key, (float)x, (float)z));
                return key++;
            }

            // Metro: four lines through the middle, bending a little; a ring.
            for (int m = 0; m < 4; m++)
            {
                double angle = m * Math.PI / 4 + 0.15;
                var on = new List<long>();
                for (int i = -8; i <= 8; i++)
                {
                    double r = i * 700.0, bend = 0.03 * i * (m % 2 == 0 ? 1 : -1);
                    on.Add(i == 0 ? Stop(m * 20, 0) : Stop(Math.Cos(angle + bend) * r, Math.Sin(angle + bend) * r));
                }

                lines.Add(TwoWay(id++, on.ToArray()));
            }

            var ring = new List<long>();
            for (int i = 0; i < 16; i++) ring.Add(Stop(Math.Cos(i * Math.PI / 8 + 0.15) * 2800, Math.Sin(i * Math.PI / 8 + 0.15) * 2800));
            lines.Add(new DiagramLine(id++, ring));

            // Buses over a street grid of 400 m, stops on both sides of the street.
            for (int b = 0; b < buses; b++)
            {
                int x = random.Next(-12, 13), z = random.Next(-12, 13), dx = random.Next(2) == 0 ? 1 : -1, dz = 0;
                if (random.Next(2) == 0) (dx, dz) = (0, dx);
                var there = new List<long>();
                var back = new List<long>();
                int length = random.Next(8, 22);
                for (int i = 0; i < length; i++)
                {
                    there.Add(GridStop(x, z, 0));
                    back.Add(GridStop(x, z, 1));
                    if (random.Next(5) == 0) (dx, dz) = dx == 0 ? (random.Next(2) * 2 - 1, 0) : (0, random.Next(2) * 2 - 1);
                    x += dx;
                    z += dz;
                }

                back.Reverse();
                lines.Add(new DiagramLine(id++, there.Concat(back)));
            }

            return (stops, lines);

            long GridStop(int x, int z, int side)
            {
                long k = 100_000 + (x + 100) * 1000 + (z + 100) * 2 + side;
                if (stops.All(s => s.Key != k)) stops.Add(At(k, x * 400 + side * 14, z * 400 + side * 9));
                return k;
            }
        }

        static void AssertOctilinear(NetworkDiagram d)
        {
            foreach (DiagramChain c in d.Chains)
            {
                Assert.That(c.Points.Count, Is.InRange(2, 3));
                for (int i = 1; i < c.Points.Count; i++)
                {
                    float dx = Math.Abs(c.Points[i].x - c.Points[i - 1].x), dy = Math.Abs(c.Points[i].y - c.Points[i - 1].y);
                    Assert.That(dx + dy, Is.GreaterThan(0f));
                    Assert.That(dx < 1e-4f || dy < 1e-4f || Math.Abs(dx - dy) < 1e-4f, Is.True, $"a stretch of {dx} by {dy} cells");
                }
            }
        }

        static void AssertStationsApart(NetworkDiagram d)
        {
            for (int i = 0; i < d.Stations.Count; i++)
            {
                for (int j = i + 1; j < d.Stations.Count; j++)
                {
                    DiagramStation a = d.Stations[i], b = d.Stations[j];
                    Assert.That(Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y), Is.GreaterThan(1e-3f), $"stations {a.Keys[0]} and {b.Keys[0]} on one spot");
                }
            }
        }

        [Test]
        public void NothingGivesAnEmptyDiagram()
        {
            NetworkDiagram d = NetworkDiagram.Build(NoStops, Array.Empty<DiagramLine>());
            Assert.That(d.Stations, Is.Empty);
            Assert.That(d.Chains, Is.Empty);
            Assert.That(NetworkDiagram.Build(null, null).Stations, Is.Empty);
            Assert.That(NetworkDiagram.Build(new[] { At(1, 0, 0) }, Array.Empty<DiagramLine>()).Stations, Is.Empty, "a stop no line calls at");
        }

        [Test]
        public void AStraightLineIsOneStretchWithItsStationsInOrder()
        {
            var stops = Enumerable.Range(1, 6).Select(i => At(i, i * 500f, i * 12f)).ToList();
            NetworkDiagram d = NetworkDiagram.Build(stops, new[] { TwoWay(1, 1, 2, 3, 4, 5, 6) });
            Assert.That(d.Chains.Count, Is.EqualTo(1));
            Assert.That(d.Chains[0].Points.Count, Is.EqualTo(2), "no bend");
            float[] x = Enumerable.Range(1, 6).Select(k => Of(d, k).X).ToArray();
            for (int i = 2; i < 6; i++) Assert.That(x[i] - x[i - 1], Is.EqualTo(x[1] - x[0]).Within(1e-3f), "evenly spaced");
            Assert.That(x[1], Is.GreaterThan(x[0]), "east stays east");
            Assert.That(d.Stations.All(s => !s.Interchange), Is.True);
        }

        [Test]
        public void TheTwoSidesOfAStreetAreOneStation()
        {
            var stops = new[] { At(1, 0, 0), At(2, 600, 0), At(3, 1200, 0), At(12, 615, 18), At(13, 1210, 16) };
            NetworkDiagram d = NetworkDiagram.Build(stops, new[] { new DiagramLine(1, new long[] { 1, 2, 3, 13, 12 }) });
            Assert.That(d.Stations.Count, Is.EqualTo(3));
            Assert.That(Of(d, 2).Keys, Is.EqualTo(new long[] { 2, 12 }));
        }

        [Test]
        public void AHubIsOneStationHoweverFarItsStopsAre()
        {
            var stops = new[] { At(1, 0, 0), At(2, 1000, 0, hub: 5), At(3, 1150, 100, hub: 5), At(4, 2000, 900) };
            NetworkDiagram d = NetworkDiagram.Build(stops, new[] { TwoWay(1, 1, 2), TwoWay(2, 3, 4) });
            Assert.That(d.Stations.Count, Is.EqualTo(3));
            DiagramStation hub = Of(d, 2);
            Assert.That(hub.Keys, Is.EqualTo(new long[] { 2, 3 }));
            Assert.That(hub.Interchange, Is.True);
            Assert.That(hub.Lines, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void LinesSharingATrunkLieSideBySideAndPartWithoutCrossing()
        {
            // 1-2-3 shared; line 1 goes on to the north-east (left), line 2 to the south-east (right).
            var stops = new[] { At(1, 0, 0), At(2, 500, 0), At(3, 1000, 0), At(4, 1500, 500), At(5, 1500, -500) };
            foreach (bool swapped in new[] { false, true })
            {
                int north = swapped ? 2 : 1, south = swapped ? 1 : 2;
                NetworkDiagram d = NetworkDiagram.Build(stops, new[] { TwoWay(north, 1, 2, 3, 4), TwoWay(south, 1, 2, 3, 5) });
                int fork = IndexOf(d, 3), start = IndexOf(d, 1);
                DiagramChain trunk = d.Chains.Single(c => c.Lines.Count == 2);
                Assert.That(new[] { trunk.Stations.First(), trunk.Stations.Last() }, Is.EquivalentTo(new[] { start, fork }));
                bool towardsFork = trunk.Stations.Last() == fork;
                Assert.That(trunk.Lines, Is.EqualTo(towardsFork ? new[] { north, south } : new[] { south, north }));
                Assert.That(d.Stations[fork].Interchange, Is.True);
                Assert.That(Of(d, 2).Interchange, Is.False, "between the ends of a shared way nothing is gained by changing");

                Dictionary<int, List<List<(float x, float y)>>> strokes = d.Strokes(0.2f);
                float yNorth = strokes[north][0][0].y, ySouth = strokes[south][0][0].y;
                Assert.That(yNorth - ySouth, Is.EqualTo(0.2f).Within(1e-3f));
            }
        }

        [Test]
        public void TwoLinesThatNeverPartKeepOneOrderAllAlong()
        {
            // A branch line meets them half way, so their way is two stretches.
            var stops = new[] { At(1, 0, 0), At(2, 1000, 0), At(3, 2000, 0), At(4, 1000, 1000) };
            NetworkDiagram d = NetworkDiagram.Build(stops, new[] { TwoWay(1, 1, 2, 3), TwoWay(2, 1, 2, 3), TwoWay(3, 4, 2) });
            var shared = d.Chains.Where(c => c.Lines.Count == 2).ToList();
            Assert.That(shared.Count, Is.EqualTo(2));
            Dictionary<int, List<List<(float x, float y)>>> strokes = d.Strokes(0.2f);
            foreach (List<(float x, float y)> stroke in strokes[1])
            {
                Assert.That(stroke.All(p => Math.Abs(p.y - stroke[0].y) < 1e-3f), Is.True, "no jump to the other side at the middle station");
            }
        }

        [Test]
        public void ARingClosesAndIsNotFlat()
        {
            var ring = Enumerable.Range(0, 12).Select(i => At(i + 1, (float)Math.Cos(i * Math.PI / 6) * 2000f, (float)Math.Sin(i * Math.PI / 6) * 2000f)).ToList();
            NetworkDiagram d = NetworkDiagram.Build(ring, new[] { new DiagramLine(1, ring.Select(s => s.Key)) });
            AssertOctilinear(d);
            AssertStationsApart(d);
            Assert.That(d.Chains.Sum(c => c.Stations.Count - 1), Is.EqualTo(12), "every stretch of the ring, the last back to the first");
            Assert.That(d.MaxX - d.MinX, Is.GreaterThan(1f));
            Assert.That(d.MaxY - d.MinY, Is.GreaterThan(1f));
        }

        [Test]
        public void AnExpressRunsThroughTheStationsItPasses()
        {
            var stops = Enumerable.Range(1, 7).Select(i => At(i, i * 500f, i % 2 * 20f)).ToList();
            NetworkDiagram d = NetworkDiagram.Build(stops, new[] { TwoWay(1, 1, 2, 3, 4, 5, 6, 7), TwoWay(2, 1, 4, 7) });
            Assert.That(d.Chains.Count, Is.EqualTo(1));
            Assert.That(d.Chains[0].Lines, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(Of(d, 2).Lines, Is.EqualTo(new[] { 1 }), "it does not call there");
            Assert.That(Of(d, 4).Lines, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void ABigCityIsDrawnInTheEightDirectionsWithEveryStationInOrder()
        {
            (List<DiagramStop> stops, List<DiagramLine> lines) = City(30);
            NetworkDiagram d = NetworkDiagram.Build(stops, lines);
            AssertOctilinear(d);
            var cells = new HashSet<(float, float)>();
            foreach (int end in d.Chains.SelectMany(c => new[] { c.Stations.First(), c.Stations.Last() }).Distinct())
            {
                Assert.That(cells.Add((d.Stations[end].X, d.Stations[end].Y)), Is.True, "two ends on one cell");
            }

            // Every hop of every line is on the drawing, along chains that carry the line.
            var station = d.Stations.SelectMany((s, i) => s.Keys.Select(k => (k, i))).ToDictionary(p => p.k, p => p.i);
            foreach (DiagramLine line in lines)
            {
                var next = new Dictionary<int, HashSet<int>>();
                foreach (DiagramChain c in d.Chains.Where(c => c.Lines.Contains(line.Id)))
                {
                    for (int i = 1; i < c.Stations.Count; i++)
                    {
                        if (!next.TryGetValue(c.Stations[i], out HashSet<int> a)) next[c.Stations[i]] = a = new HashSet<int>();
                        if (!next.TryGetValue(c.Stations[i - 1], out HashSet<int> b)) next[c.Stations[i - 1]] = b = new HashSet<int>();
                        a.Add(c.Stations[i - 1]);
                        b.Add(c.Stations[i]);
                    }
                }

                var reached = new HashSet<int>();
                var open = new Stack<int>(new[] { station[line.Round[0]] });
                while (open.Count > 0)
                {
                    int at = open.Pop();
                    if (reached.Add(at) && next.TryGetValue(at, out HashSet<int> on)) foreach (int n in on) open.Push(n);
                }

                foreach (long key in line.Round) Assert.That(reached.Contains(station[key]), Is.True, $"line {line.Id} in one piece");
            }
        }

        [Test]
        public void TheSameNetworkGivesTheSameDiagramWhateverTheOrder()
        {
            (List<DiagramStop> stops, List<DiagramLine> lines) = City(20);
            NetworkDiagram a = NetworkDiagram.Build(stops, lines);
            NetworkDiagram b = NetworkDiagram.Build(Enumerable.Reverse(stops), Enumerable.Reverse(lines));
            Assert.That(b.Stations.Select(s => (s.Keys[0], s.X, s.Y)), Is.EqualTo(a.Stations.Select(s => (s.Keys[0], s.X, s.Y))));
            Assert.That(b.Chains.Select(c => string.Join(",", c.Lines)), Is.EqualTo(a.Chains.Select(c => string.Join(",", c.Lines))));
        }

        [Test]
        public void ADraggedStationStaysWhereItWasPutAndTheRestFollows()
        {
            var stops = Enumerable.Range(1, 5).Select(i => At(i, i * 500f, 0f)).ToList();
            var line = new[] { TwoWay(1, 1, 2, 3, 4, 5) };
            NetworkDiagram before = NetworkDiagram.Build(stops, line);
            Assert.That(before.Chains.Count, Is.EqualTo(1));

            // The middle station, four cells up.
            DiagramStation middle = Of(before, 3);
            (float x, float z) place = before.PlaceOf(middle.X, middle.Y + 4f);
            NetworkDiagram after = NetworkDiagram.Build(stops, line, new Dictionary<long, (float x, float z)> { [3] = place });
            Assert.That(after.CellMetres, Is.EqualTo(before.CellMetres), "places do not change the grid");
            DiagramStation moved = Of(after, 3);
            Assert.That(moved.Pinned, Is.True);
            Assert.That(after.PlaceOf(moved.X, moved.Y), Is.EqualTo(place));
            Assert.That(after.Chains.Count, Is.EqualTo(2), "it is an end now, so the line bends there");
            AssertOctilinear(after);
            AssertStationsApart(after);
        }

        [Test]
        public void AWayShiftedToTheLeftKeepsItsDistanceRoundTheBend()
        {
            var way = new List<(float x, float y)> { (0, 0), (4, 0), (4, 4) };
            List<(float x, float y)> left = NetworkDiagram.Shifted(way, 1f);
            Assert.That(left[0].x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(left[0].y, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(left[1].x, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(left[1].y, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(left[2].x, Is.EqualTo(3f).Within(1e-4f));
        }
    }
}
