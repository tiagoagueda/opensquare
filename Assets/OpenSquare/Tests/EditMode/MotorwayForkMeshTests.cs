using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The mesh of an imported motorway's fork (#1250, <see cref="RoadMeshBuilder.AddMotorwayFork"/>, <see cref="RoadMeshBuilder.Ribbon"/>):
    /// the pieces' meshes end on the same points, nothing of the slip road lies over the carriageway's lanes, the gore is
    /// painted, and on a deck it has a deck under it. Read from the builder's vertices, with no Unity mesh.
    /// </summary>
    public class MotorwayForkMeshTests
    {
        const float Lane = 3.5f;

        static CrossSection Road(int lanes, bool link = false, Surface surface = Surface.Asphalt)
        {
            var strips = new List<LaneSpec>();
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane, surface));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, link ? 1.5f : 2.5f, surface));
            return new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, 30f, strips) { Link = link };
        }

        /// <summary>A 3+1 diverge, traffic running north, at a height: piece 0 the four lanes, 1 and 2 the three, 3 the slip road to the east; the first piece after the node is 12 m long.</summary>
        static MotorwayRibbons Diverge(float height = 0f, Surface surface = Surface.Asphalt)
        {
            var ribbons = new MotorwayRibbons();
            foreach (float2 p in new[] { new float2(0f, -200f), new float2(0f, 0f), new float2(0f, 12f), new float2(0f, 300f), new float2(18f, 250f) })
            {
                ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = new float3(p.x, height, p.y) });
            }

            void Piece(int from, int to, CrossSection section)
            {
                Bezier3 curve = Bezier3.Line(ribbons.Nodes[from].Position, ribbons.Nodes[to].Position);
                ribbons.Pieces.Add(new MotorwayRibbons.Piece { Start = from, End = to, Curve = curve, Length = curve.Length(), Section = section });
            }

            Piece(0, 1, Road(4, surface: surface));
            Piece(1, 2, Road(3, surface: surface));
            Piece(2, 3, Road(3, surface: surface));
            Piece(1, 4, Road(1, link: true));
            ribbons.Solve();
            return ribbons;
        }

        /// <summary>The asphalt of one piece, as triangles.</summary>
        static List<Vector3> Asphalt(MotorwayRibbons ribbons, int piece, int subMesh = RoadMeshBuilder.AsphaltSubMesh)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            var builder = new RoadMeshBuilder { Ribbon = r };
            if (r.StartTaper != null) builder.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = true, Plan = r.StartTaper, Length = r.StartTaperLength });
            if (r.EndTaper != null) builder.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = false, Plan = r.EndTaper, Length = r.EndTaperLength });
            builder.AddSegment(p.Curve, p.Length, p.Section);
            var corners = new List<Vector3>();
            IReadOnlyList<int> triangles = builder.TrianglesOf(subMesh);
            for (int i = 0; i < triangles.Count; i++) corners.Add(builder.Vertices[triangles[i]]);
            return corners;
        }

        /// <summary>The lowest and highest x of the asphalt within a centimetre of a line across at <paramref name="z"/>.</summary>
        static float2 Across(List<Vector3> corners, float z)
        {
            var range = new float2(float.MaxValue, float.MinValue);
            foreach (Vector3 v in corners)
            {
                if (math.abs(v.z - z) > 0.01f) continue;
                range = new float2(math.min(range.x, v.x), math.max(range.y, v.x));
            }

            return range;
        }

        [Test]
        public void TheThreeRoadsMeshesMeetOnTheNodesLine()
        {
            MotorwayRibbons ribbons = Diverge();
            float2 stem = Across(Asphalt(ribbons, 0), 0f), main = Across(Asphalt(ribbons, 1), 0f), link = Across(Asphalt(ribbons, 3), 0f);
            Assert.That(main.x, Is.EqualTo(stem.x).Within(0.01f), "the edge away from the slip road runs on");
            Assert.That(link.y, Is.EqualTo(stem.y).Within(0.01f), "the slip road's hard shoulder starts as wide as the carriageway's");
            Assert.That(link.x, Is.LessThan(main.y), "no gap between the two");
            float2 before = Across(Asphalt(ribbons, 1), 12f), after = Across(Asphalt(ribbons, 2), 12f);
            Assert.That(after.x, Is.EqualTo(before.x).Within(0.01f));
            Assert.That(after.y, Is.EqualTo(before.y).Within(0.01f));
        }

        [Test]
        public void NothingOfTheSlipRoadLiesOverTheCarriagewaysLanes()
        {
            MotorwayRibbons ribbons = Diverge();
            List<MotorwayRibbons.Station> stations = ribbons.Forks[1].Stations;
            List<Vector3> link = Asphalt(ribbons, 3);
            Assert.That(link, Is.Not.Empty);
            foreach (Vector3 v in link)
            {
                for (int i = 1; i < stations.Count; i++)
                {
                    float3 a = stations[i - 1].Edge, b = stations[i].Edge;
                    if (v.z < a.z || v.z > b.z) continue;
                    float edge = math.lerp(a.x, b.x, (v.z - a.z) / math.max(1e-4f, b.z - a.z));
                    Assert.That(v.x, Is.GreaterThan(edge - MotorwayRibbons.Lap - 0.03f), $"at z {v.z}");
                }
            }
        }

        [Test]
        public void AnAsphaltSlipRoadIsLaidInConcreteUntilItHasLeftAConcreteCarriageway()
        {
            MotorwayRibbons ribbons = Diverge(surface: Surface.Concrete), plain = Diverge();
            List<MotorwayRibbons.Station> stations = ribbons.Forks[1].Stations;
            float nose = stations[stations.Count - 1].Edge.z;
            List<Vector3> asphalt = Asphalt(ribbons, 3), concrete = Asphalt(ribbons, 3, RoadMeshBuilder.ConcreteSubMesh), whole = Asphalt(plain, 3);
            float first = float.MaxValue, last = float.MinValue;
            foreach (Vector3 v in asphalt) first = math.min(first, v.z);
            foreach (Vector3 v in concrete) last = math.max(last, v.z);
            Assert.That(first, Is.GreaterThan(nose - 0.01f), "no asphalt beside or under the concrete paving of the gore");
            Assert.That(asphalt, Is.Not.Empty);
            // One clean line across the slip road: the two parts end on the same points, with nothing missing and nothing twice.
            Assert.That(last - first, Is.LessThan(1.5f), "the line lies square to a road that runs out at a slant");
            Assert.That(Area(asphalt) + Area(concrete), Is.EqualTo(Area(whole)).Within(0.05f));
            foreach (MotorwayRibbons.Station station in stations) Assert.That(station.Surface, Is.EqualTo(Surface.Concrete));
            Assert.That(plain.Ribbons[3].Patches, Is.Empty, "asphalt on asphalt is left as it is");
        }

        /// <summary>The area of triangles on the ground plane.</summary>
        static float Area(List<Vector3> corners)
        {
            double sum = 0.0;
            for (int i = 0; i + 2 < corners.Count; i += 3)
            {
                Vector3 a = corners[i + 1] - corners[i], b = corners[i + 2] - corners[i];
                sum += math.abs(a.x * b.z - a.z * b.x) * 0.5;
            }

            return (float)sum;
        }

        static RoadMeshBuilder Fork(MotorwayRibbons ribbons, bool deck)
        {
            var decks = new List<bool>();
            foreach (MotorwayRibbons.Station _ in ribbons.Forks[1].Stations) decks.Add(deck);
            var builder = new RoadMeshBuilder();
            builder.AddMotorwayFork(ribbons.Forks[1], decks);
            return builder;
        }

        [Test]
        public void TheGoreIsPavedAndPaintedUntilTheNose()
        {
            MotorwayRibbons ribbons = Diverge();
            List<MotorwayRibbons.Station> stations = ribbons.Forks[1].Stations;
            Assert.That(stations[stations.Count - 1].Near, Is.GreaterThan(MotorwayRibbons.NoseWidth - 0.3f).And.LessThan(MotorwayRibbons.NoseWidth + 0.5f));
            RoadMeshBuilder builder = Fork(ribbons, deck: false);
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.AsphaltSubMesh).Count, Is.GreaterThan(0));
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.MarkingSubMesh).Count, Is.GreaterThan(0), "the lane line and the chevrons");
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.EqualTo(0), "no kerb, no island, no deck on the ground");
            foreach (Vector3 v in builder.Vertices) Assert.That(v.z, Is.GreaterThan(-0.5f).And.LessThan(stations[stations.Count - 1].Edge.z + 0.5f));
        }

        [Test]
        public void OnADeckTheGoreHasADeckUnderIt()
        {
            RoadMeshBuilder builder = Fork(Diverge(12f), deck: true);
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.GreaterThan(0), "the deck's underside");
            float low = float.MaxValue, high = float.MinValue;
            foreach (Vector3 v in builder.Vertices)
            {
                low = math.min(low, v.y);
                high = math.max(high, v.y);
            }

            Assert.That(low, Is.EqualTo(12f - RoadEngineering.DeckDepth).Within(0.1f));
            Assert.That(high, Is.LessThan(12.5f), "at the deck's height, not on the ground");
        }

        [Test]
        public void AForkGoreWhoseEdgesHaveCrossedIsNotDrawn()
        {
            // A fork's gore out along +z: the right-hand road's inner edge on the right (east), the other's on the left.
            var right = new List<float3>();
            var left = new List<float3>();
            for (int k = 0; k <= 10; k++)
            {
                right.Add(new float3(0.3f * k, 0f, 2f * k));
                left.Add(new float3(-0.3f * k, 0f, 2f * k));
            }

            var open = new RoadMeshBuilder();
            open.AddForkGore(right, left, false, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(open.TrianglesOf(RoadMeshBuilder.PavementSubMesh).Count, Is.GreaterThan(0), "an island once it is 2 m wide");

            // The same edges swapped: they have crossed, the roads overlap, and nothing is drawn over their lanes.
            var crossed = new RoadMeshBuilder();
            crossed.AddForkGore(left, right, false, RoadMeshBuilder.AsphaltSubMesh);
            Assert.That(crossed.Vertices.Count, Is.EqualTo(0));
        }
    }
}
