using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace OpenSquare.Tests
{
    /// <summary>The central reserve against the road meshes the game draws (#1253, #1238 wave 5): its edges lie on theirs, and no part of it over them.</summary>
    public class CentralReserveMeshTests
    {
        const float Length = 300f, Apart = 22f;

        /// <summary>A one-way carriageway; with the kerb on the left for the lanes to end on the inner side.</summary>
        static CrossSection Motorway(int lanes, LaneDirection way)
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f) };
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, way, 3.5f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f));
            return new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, 120f / 3.6f, strips);
        }

        static void Draw(DrawnSurfaces drawn, long owner, System.Action<RoadMeshBuilder> draw)
        {
            var builder = new RoadMeshBuilder();
            draw(builder);
            var mesh = new RoadMeshPiece();
            builder.ToPiece(mesh);
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (Vector3 v in mesh.Vertices)
            {
                x0 = math.min(x0, v.x);
                z0 = math.min(z0, v.z);
                x1 = math.max(x1, v.x);
                z1 = math.max(z1, v.z);
            }

            drawn.Add(new DrawnSurfaces.Piece(owner, x0, z0, x1, z1, into => CentralReservePresenter.Fill(into, mesh.Vertices, mesh.Normals, mesh.SubMeshes, mesh.Triangles)));
        }

        static CentralReserve.Carriageway Road(long id, float half, float z, bool east)
        {
            var line = new NVector3[61];
            for (int k = 0; k <= 60; k++) line[k] = new NVector3(east ? k * 5f : Length - k * 5f, 0f, z);
            return new CentralReserve.Carriageway { Id = id, Name = "A1", HalfWidth = half, Line = line };
        }

        [TestCase(TrafficSide.Right)]
        [TestCase(TrafficSide.Left)]
        public void TheReserveFollowsATaperDrawnOnTheInnerSide(TrafficSide side)
        {
            // Side by side along x, 22 m between centre lines; the southern one is drawn narrowing from three lanes to two.
            float north = side == TrafficSide.Right ? Apart : -Apart;
            CrossSection three = Motorway(3, LaneDirection.Forward), two = Motorway(2, LaneDirection.Forward), other = Motorway(3, LaneDirection.Backward);
            LaneTaper plan = LaneTaper.Plan(three, two, side);
            var drawn = new DrawnSurfaces();
            Draw(drawn, 1, b =>
            {
                b.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = false, Plan = plan, Length = plan.FittedLength(Length) });
                b.AddSegment(Bezier3.Line(float3.zero, new float3(Length, 0f, 0f)), Length, three);
            });
            Draw(drawn, 2, b => b.AddSegment(Bezier3.Line(new float3(0f, 0f, north), new float3(Length, 0f, north)), Length, other));

            List<CentralReserve.Section> found = CentralReserve.Find(new[] { Road(1, three.HalfWidth, 0f, true), Road(2, other.HalfWidth, north, false) }, drawn);
            Assert.That(found, Has.Count.EqualTo(1), "one reserve all along");
            Assert.That(found[0].Length, Is.EqualTo(Length).Within(1f));
            List<CentralReserve.Sample> s = found[0].Samples;
            float sign = math.sign(north), m = CentralReserve.EdgeMargin;
            Assert.That(sign * s[0].Left.Z, Is.EqualTo(three.HalfWidth + m).Within(0.05f), "the three lanes' edge");
            Assert.That(sign * s[s.Count - 1].Left.Z, Is.EqualTo(two.HalfWidth + m).Within(0.05f), "the two lanes' edge, where the taper ends");
            Assert.That(sign * s[0].Right.Z, Is.EqualTo(Apart - other.HalfWidth - m).Within(0.05f));
            var spans = new List<DrawnSurfaces.Span>();
            foreach (CentralReserve.Sample p in s)
            {
                drawn.Cross(new NVector2(p.Left.X, p.Left.Z), new NVector2(p.Right.X, p.Right.Z), spans);
                Assert.That(spans, Is.Empty, "no part over a road at " + p.Left);
            }
        }

        [Test]
        public void AMeshsSurfaceIsFoundWhereItIsDrawnAndItsPaintIsNot()
        {
            CrossSection road = Motorway(2, LaneDirection.Forward);
            var drawn = new DrawnSurfaces();
            Draw(drawn, 1, b => b.AddSegment(Bezier3.Line(float3.zero, new float3(50f, 0f, 0f)), 50f, road));
            var spans = new List<DrawnSurfaces.Span>();
            drawn.Cross(new NVector2(20.2f, -20f), new NVector2(20.2f, 20f), spans);
            float from = float.MaxValue, to = float.MinValue, sum = 0f;
            foreach (DrawnSurfaces.Span s in spans)
            {
                from = math.min(from, s.From);
                to = math.max(to, s.To);
                sum += s.To - s.From;
            }

            Assert.That(from, Is.EqualTo(20f - road.HalfWidth).Within(0.01f));
            Assert.That(to, Is.EqualTo(20f + road.HalfWidth).Within(0.01f));
            Assert.That(sum, Is.EqualTo(2f * road.HalfWidth).Within(0.02f), "each place once: the paint over it is not a surface");
        }
    }
}
