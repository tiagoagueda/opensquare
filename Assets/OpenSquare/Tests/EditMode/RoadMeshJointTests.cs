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
    /// The road meshes at nodes (#1125, #1130, #1141): a bend of a divided road
    /// keeps its median through the node, a level crossing carries the road's
    /// pavements over the track, and a road in a fork is pushed off its partner.
    /// No map is open, so the ground is flat at 0.
    /// </summary>
    public class RoadMeshJointTests
    {
        static float3 Dir(float degrees)
        {
            float r = math.radians(degrees);
            return new float3(math.cos(r), 0f, math.sin(r));
        }

        /// <summary>An arm as RoadMeshPresenter makes it: the segment starts at the node (or ends there), cut back by trim.</summary>
        static RoadMeshBuilder.JunctionArm Arm(CrossSection section, float degrees, float trim, bool atStart)
        {
            float2 carriageway = section.CarriagewayEdges();
            return new RoadMeshBuilder.JunctionArm
            {
                End = Dir(degrees) * trim,
                Direction = Dir(degrees),
                Carriageway = atStart ? carriageway : -carriageway.yx,
                Outer = new float2(-section.HalfWidth, section.HalfWidth),
                Track = section.Network != TrackNetwork.Road,
                Surface = RoadMeshBuilder.CarriagewaySurface(section),
                Section = atStart ? section : section.Reversed(),
            };
        }

        static Mesh Build(System.Action<RoadMeshBuilder> draw)
        {
            var builder = new RoadMeshBuilder();
            draw(builder);
            var mesh = new Mesh();
            builder.ToMesh(mesh);
            return mesh;
        }

        static int CountNear(Mesh mesh, int subMesh, float3 at, float radius)
        {
            Vector3[] vertices = mesh.vertices;
            int count = 0;
            foreach (int i in mesh.GetTriangles(subMesh))
            {
                if (math.distance(((float3)vertices[i]).xz, at.xz) <= radius) count++;
            }

            return count;
        }

        /// <summary>Whether a triangle of the submesh covers the point, seen from above (edges included).</summary>
        static bool Covers(Mesh mesh, int subMesh, float3 at)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(subMesh);
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                float2 a = ((float3)vertices[triangles[i]]).xz, b = ((float3)vertices[triangles[i + 1]]).xz, c = ((float3)vertices[triangles[i + 2]]).xz, p = at.xz;
                float ab = Cross(b - a, p - a), bc = Cross(c - b, p - b), ca = Cross(a - c, p - c);
                const float e = 1e-4f;
                if ((ab >= -e && bc >= -e && ca >= -e) || (ab <= e && bc <= e && ca <= e)) return true;
            }

            return false;
        }

        static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;

        [Test]
        public void AMotorwayBentAtANodeKeepsItsMedianThroughIt()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway);
            Assume.That(motorway.Has(LaneType.Median), "the motorway has a median");
            Mesh mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 3f, atStart: false),
                Arm(motorway, 10f, 3f, atStart: true),
            }));

            // The median is pavement (raised) and runs over the node itself: no opening of plain asphalt.
            float2 median = default;
            for (int k = 0; k < motorway.Lanes.Count; k++)
            {
                if (motorway.Lanes[k].Type == LaneType.Median) median = motorway.LaneEdges(k);
            }

            // Probed a metre out along each arm, inside the node's trim, where only the joint draws: the
            // median's corners lie on its edges, 1.5 m out (a little more at the mitre), never near its middle.
            float middle = (median.x + median.y) * 0.5f;
            float3 outOnMedian = Dir(10f) + Bezier3.RightOf(Dir(10f)) * middle;
            float3 inOnMedian = Dir(180f) - Bezier3.RightOf(Dir(180f)) * middle;
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, outOnMedian), Is.True, "the median runs on beyond the node");
            Assert.That(Covers(mesh, RoadMeshBuilder.PavementSubMesh, inOnMedian), Is.True, "the median comes in to the node");
            Assert.That(Covers(mesh, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(motorway)), outOnMedian), Is.False, "no plate under the median");
            Assert.That(mesh.GetTriangles(RoadMeshBuilder.MarkingSubMesh).Length, Is.GreaterThan(0), "lane lines run on through the bend");
        }

        [Test]
        public void ALevelCrossingCarriesThePavementsOverTheTrack()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            CrossSection track = RoadPresets.Get(RoadPresets.TramTrack);
            Assume.That(street.Has(LaneType.Sidewalk) && track.Network == TrackNetwork.Tram);
            float roadTrim = track.HalfWidth + 0.5f, trackTrim = street.HalfWidth + 0.5f;
            Mesh mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(street, 0f, roadTrim, atStart: true),
                Arm(street, 180f, roadTrim, atStart: false),
                Arm(track, 90f, trackTrim, atStart: true),
                Arm(track, 270f, trackTrim, atStart: false),
            }));

            // Over the track the pavements come down, in concrete; either side of it they stand raised; the track's bed is under the node.
            float3 sidewalk = new float3(0f, 0f, street.HalfWidth - 1f);
            Assert.That(CountNear(mesh, RoadMeshBuilder.ConcreteSubMesh, sidewalk, 1.5f), Is.GreaterThan(0));
            Assert.That(CountNear(mesh, RoadMeshBuilder.PavementSubMesh, sidewalk + new float3(roadTrim, 0f, 0f), 1.5f), Is.GreaterThan(0));
            Assert.That(mesh.GetTriangles(RoadMeshBuilder.BallastSubMesh).Length, Is.GreaterThan(0));
        }

        [Test]
        public void TwoUnlikeRoadsKeepTheirPlate()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway);
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Mesh mesh = Build(b => b.AddJunction(float3.zero, new List<RoadMeshBuilder.JunctionArm>
            {
                Arm(motorway, 180f, 3f, atStart: false),
                Arm(street, 0f, 3f, atStart: true),
            }));

            // The plate's fan meets at the node.
            Assert.That(CountNear(mesh, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(street)), float3.zero, 0.01f), Is.GreaterThan(0));
        }

        [Test]
        public void ARoadInAForkIsPushedOffItsPartner()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float half = street.HalfWidth;
            RoadForks.Side[] sides = RoadForks.Plan(new[]
            {
                new RoadForks.Arm { Direction = new System.Numerics.Vector2(math.cos(math.radians(5f)), math.sin(math.radians(5f))), LeftHalf = half, RightHalf = half, Length = 120f, CanFork = true },
                new RoadForks.Arm { Direction = new System.Numerics.Vector2(math.cos(math.radians(-5f)), math.sin(math.radians(-5f))), LeftHalf = half, RightHalf = half, Length = 120f, CanFork = true },
            });
            Assume.That(sides[0].InFork);

            // The arm at +5 degrees lies left of the bisector (+z): none of it may reach across to -z.
            Mesh mesh = Build(b =>
            {
                b.ForkWarps.Add(new RoadMeshBuilder.ForkWarp { Node = float2.zero, Along = Dir(5f).xz, Side = sides[0] });
                b.AddSegment(Bezier3.Line(Dir(5f) * 2f, Dir(5f) * 120f), 118f, street);
            });

            foreach (Vector3 v in mesh.vertices)
            {
                if (v.x < 80f) Assert.That(v.z, Is.GreaterThan(-0.3f), $"at x {v.x:0.0}");
            }
        }
    }
}
