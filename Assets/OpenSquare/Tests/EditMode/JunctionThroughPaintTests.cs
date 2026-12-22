using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The paint a junction's mesh gets (#1133, #1139), checked on the built mesh: the through road's centre line across a plain joint, none across signals.</summary>
    public class JunctionThroughPaintTests
    {
        static Bezier3 Line(float3 a, float3 b) => new Bezier3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b);

        static NetLane Lane(int segment, int index, LaneDirection direction, float3 from, float3 to, int fromJunction, int toJunction) => new NetLane
        {
            Segment = segment,
            Index = index,
            Type = LaneType.Driving,
            Direction = direction,
            Surface = Surface.Asphalt,
            Width = 3.5f,
            Length = math.distance(from, to),
            Curve = Line(from, to),
            SpeedLimit = 13.9f,
            Class = RoadClass.Local,
            FromJunction = fromJunction,
            ToJunction = toJunction,
            PocketParent = -1,
        };

        /// <summary>Two local streets along the x axis meeting at the origin: the west one ends there, the east one starts there, each trimmed 4 m back.</summary>
        static LaneNetwork Joint(IntersectionControl control) => new LaneNetwork
        {
            Lanes = new[]
            {
                Lane(0, 0, LaneDirection.Backward, new float3(-4f, 0f, 1.75f), new float3(-40f, 0f, 1.75f), 0, -1),
                Lane(0, 1, LaneDirection.Forward, new float3(-40f, 0f, -1.75f), new float3(-4f, 0f, -1.75f), -1, 0),
                Lane(1, 0, LaneDirection.Backward, new float3(40f, 0f, 1.75f), new float3(4f, 0f, 1.75f), -1, 0),
                Lane(1, 1, LaneDirection.Forward, new float3(4f, 0f, -1.75f), new float3(40f, 0f, -1.75f), 0, -1),
            },
            Turns = new NetTurn[0],
            Arms = new[]
            {
                new NetArm { Segment = 0, AtStart = false, Direction = new float2(-1f, 0f), Class = RoadClass.Local, Rule = ApproachRule.Major },
                new NetArm { Segment = 1, AtStart = true, Direction = new float2(1f, 0f), Class = RoadClass.Local, Rule = ApproachRule.Major },
            },
            Junctions = new[] { new NetJunction { ArmStart = 0, ArmCount = 2, Control = control } },
            SegmentLaneStart = new[] { 0, 2, 4 },
        };

        /// <summary>Marking triangles lying between the two roads' ends, on the centre line.</summary>
        static int PaintAcrossTheJunction(LaneNetwork net)
        {
            var builder = new RoadMeshBuilder();
            builder.AddJunctionMarkings(net, 0, deck: false);
            var mesh = new Mesh();
            builder.ToMesh(mesh);
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(RoadMeshBuilder.MarkingSubMesh);
            int count = 0;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                bool inside = true;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 v = vertices[triangles[i + k]];
                    inside &= Mathf.Abs(v.x) <= 4.05f && Mathf.Abs(v.z) <= 0.2f;
                }

                if (inside) count++;
            }

            return count;
        }

        [Test]
        public void ThePlainJointOfTwoStreetsHasItsCentreLineAcrossIt()
        {
            Assert.That(PaintAcrossTheJunction(Joint(IntersectionControl.None)), Is.GreaterThan(0));
        }

        [Test]
        public void ASignalledJunctionHasNoThroughLine()
        {
            Assert.That(PaintAcrossTheJunction(Joint(IntersectionControl.Signal)), Is.EqualTo(0));
        }
    }
}
