using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A lane dropped along an imported motorway drawn as a taper (#1251, RoadMeshBuilder.Tapers.cs): the wider
    /// piece narrows to the other's strips before the node, the lane line beside the lane that ends stops where the
    /// taper starts, and the edge line runs out along it. No map is open, so the ground is flat at 0; the road runs
    /// along +x, so its right is -z.
    /// </summary>
    public class LaneTaperMeshTests
    {
        const float Length = 300f;

        static CrossSection Motorway(int lanes)
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f) };
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f));
            return new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, 120f / 3.6f, strips);
        }

        static RoadMeshBuilder Draw(CrossSection wide, LaneTaper plan)
        {
            var builder = new RoadMeshBuilder();
            builder.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = false, Plan = plan, Length = plan.FittedLength(Length) });
            builder.AddSegment(Bezier3.Line(float3.zero, new float3(Length, 0f, 0f)), Length, wide);
            return builder;
        }

        /// <summary>The furthest any vertex of the submesh lies to the right (-z) and left (+z) of the road within a metre of x.</summary>
        static float2 Extent(RoadMeshBuilder mesh, int subMesh, float x)
        {
            IReadOnlyList<Vector3> vertices = mesh.Vertices;
            float right = float.NegativeInfinity, left = float.NegativeInfinity;
            foreach (int i in mesh.TrianglesOf(subMesh))
            {
                Vector3 v = vertices[i];
                if (math.abs(v.x - x) > 1f) continue;
                right = math.max(right, -v.z);
                left = math.max(left, v.z);
            }

            return new float2(right, left);
        }

        /// <summary>Paint vertices within <paramref name="along"/> metres of x and 0.3 m of the line <paramref name="offset"/> to the right of the road.</summary>
        static int PaintNear(RoadMeshBuilder mesh, float x, float offset, float along)
        {
            IReadOnlyList<Vector3> vertices = mesh.Vertices;
            int count = 0;
            foreach (int i in mesh.TrianglesOf(RoadMeshBuilder.MarkingSubMesh))
            {
                Vector3 v = vertices[i];
                if (math.abs(v.x - x) <= along && math.abs(-v.z - offset) <= 0.3f) count++;
            }

            return count;
        }

        [Test]
        public void TheWiderPieceNarrowsToTheOtherAtTheNode()
        {
            CrossSection three = Motorway(3), two = Motorway(2);
            LaneTaper plan = LaneTaper.Plan(three, two, TrafficSide.Right);
            RoadMeshBuilder mesh = Draw(three, plan);
            int asphalt = RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(three));
            float2 start = Extent(mesh, asphalt, 1f), end = Extent(mesh, asphalt, Length - 0.5f);
            Assert.That(start.x, Is.EqualTo(three.HalfWidth).Within(0.05f), "full width where the taper has not started");
            Assert.That(end.x, Is.EqualTo(two.HalfWidth).Within(0.05f), "the other piece's width at the node: no step");
            Assert.That(end.y, Is.EqualTo(two.HalfWidth).Within(0.05f));
        }

        [Test]
        public void TheLaneLineEndsAndTheEdgeLineRunsOut()
        {
            CrossSection three = Motorway(3), two = Motorway(2);
            LaneTaper plan = LaneTaper.Plan(three, two, TrafficSide.Right);
            RoadMeshBuilder mesh = Draw(three, plan);
            float taper = plan.FittedLength(Length), middle = Length - taper * 0.5f;

            // Before the taper: the lane line between the second and the third lane, at the third lane's left edge.
            Assert.That(PaintNear(mesh, 40f, three.LaneEdges(3).x, 15f), Is.GreaterThan(0), "the lane line before the taper");
            // Half way along the taper that line would lie half way to the other piece's edge: it has stopped.
            float laneLine = (three.LaneEdges(3).x + plan.Target[3].x) * 0.5f;
            Assert.That(PaintNear(mesh, middle, laneLine, 15f), Is.EqualTo(0), "no lane line beside the lane that ends");
            // The edge line beyond the lane that ends runs across the taper with its edge.
            float edgeLine = (three.LaneEdges(4).x + plan.Target[4].x) * 0.5f;
            Assert.That(PaintNear(mesh, middle, edgeLine, 3f), Is.GreaterThan(0), "the edge line runs out along the taper");
        }

        [Test]
        public void WithoutATaperTheRoadIsDrawnAsBefore()
        {
            CrossSection three = Motorway(3);
            var builder = new RoadMeshBuilder();
            builder.AddSegment(Bezier3.Line(float3.zero, new float3(Length, 0f, 0f)), Length, three);
            int asphalt = RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(three));
            Assert.That(Extent(builder, asphalt, Length - 0.5f).x, Is.EqualTo(three.HalfWidth).Within(0.05f));
            Assert.That(PaintNear(builder, Length - 20f, three.LaneEdges(3).x, 15f), Is.GreaterThan(0));
        }
    }
}
