using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The surfaces at imported motorway junctions (issue #1209): where an asphalt slip road joins a concrete motorway
    /// the plate is concrete, the strip along a road cut back far is that road's own surface (it was a long dark slab
    /// across the concrete), and a pavement mapped as grass is a green verge, not a brown strip. No map is open.
    /// </summary>
    public class RoadPlateSurfaceTests
    {
        static float3 Dir(float degrees)
        {
            float r = math.radians(degrees);
            return new float3(math.cos(r), 0f, math.sin(r));
        }

        /// <summary>One way, <paramref name="lanes"/> lanes of 3.75 m with a 3 m and a 1 m shoulder, in <paramref name="surface"/>.</summary>
        static CrossSection Carriageway(int lanes, Surface surface)
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f, surface) };
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.75f, surface));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 3f, surface));
            return new CrossSection("test.carriageway", "Carriageway", RoadClass.Motorway, 33f, strips);
        }

        static RoadMeshBuilder.JunctionArm Arm(CrossSection section, float degrees, float trim)
        {
            float2 carriageway = section.CarriagewayEdges();
            return new RoadMeshBuilder.JunctionArm
            {
                End = Dir(degrees) * trim,
                Direction = Dir(degrees),
                Carriageway = carriageway,
                Outer = new float2(-section.HalfWidth, section.HalfWidth),
                Surface = RoadMeshBuilder.CarriagewaySurface(section),
                Section = section,
            };
        }

        static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;

        static bool Covers(RoadMeshBuilder builder, int subMesh, float2 p)
        {
            IReadOnlyList<Vector3> vertices = builder.Vertices;
            IReadOnlyList<int> triangles = builder.TrianglesOf(subMesh);
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                float2 a = ((float3)vertices[triangles[i]]).xz, b = ((float3)vertices[triangles[i + 1]]).xz, c = ((float3)vertices[triangles[i + 2]]).xz;
                float ab = Cross(b - a, p - a), bc = Cross(c - b, p - b), ca = Cross(a - c, p - c);
                const float e = 1e-4f;
                if (math.abs(Cross(b - a, c - a)) < 1e-6f) continue;
                if ((ab >= -e && bc >= -e && ca >= -e) || (ab <= e && bc <= e && ca <= e)) return true;
            }

            return false;
        }

        [Test]
        public void AnAsphaltSlipRoadJoiningAConcreteMotorwayMeetsAConcretePlate()
        {
            var arms = new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(Carriageway(4, Surface.Concrete), 180f, 3f),
                Arm(Carriageway(3, Surface.Concrete), 0f, 3f),
                Arm(Carriageway(1, Surface.Asphalt), 20f, 3f),
            };
            Assert.That(RoadMeshBuilder.JunctionSurface(arms), Is.EqualTo(Surface.Concrete));
        }

        [Test]
        public void AStripAlongAnArmCutBackFarIsInItsOwnSurface()
        {
            CrossSection motorway = Carriageway(3, Surface.Concrete), slip = Carriageway(1, Surface.Asphalt);
            // A slip road leaving at 8°: both pieces cut back 80 m, beyond the fan's reach, so each runs on as a strip.
            float reach = JunctionPlate.Reach(motorway.HalfWidth);
            Assume.That(reach, Is.LessThan(60f));
            var builder = new RoadMeshBuilder();
            builder.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(Carriageway(4, Surface.Concrete), 180f, 3f),
                Arm(motorway, 0f, 80f),
                Arm(slip, 8f, 80f),
            });

            // 60 m out along the motorway, on the side away from the slip road.
            float2 onMotorway = new float2(60f, -4f);
            Assert.That(Covers(builder, RoadMeshBuilder.ConcreteSubMesh, onMotorway), Is.True, "the motorway's strip is concrete");
            Assert.That(Covers(builder, RoadMeshBuilder.AsphaltSubMesh, onMotorway), Is.False, "no asphalt slab across the motorway");
        }

        [Test]
        public void AGrassPavementIsAGreenVerge()
        {
            var section = new CrossSection("test.verge", "Verge", RoadClass.Trunk, 20f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f),
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f, Surface.Grass),
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f, Surface.Dirt),
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f),
            });
            Assert.That(RoadMeshBuilder.StripSubMesh(section, 1), Is.EqualTo(RoadMeshBuilder.GrassSubMesh));
            Assert.That(RoadMeshBuilder.StripSubMesh(section, 2), Is.EqualTo(RoadMeshBuilder.DirtSubMesh));
            Assert.That(RoadMeshBuilder.StripSubMesh(section, 3), Is.EqualTo(RoadMeshBuilder.PavementSubMesh));
        }
    }
}
