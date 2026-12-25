using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn street stop laid along its street (#1550, #1561, RoadMeshBuilder.StreetStops.cs): every face wound the way
    /// its normal looks, at its place and height. No map is open, so the ground is flat.
    /// </summary>
    public class StreetStopMeshTests
    {
        static CrossSection Street() => new CrossSection("test.street", "Street", RoadClass.Local, 50f / 3.6f, new[]
        {
            new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 3f), new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.25f),
            new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.25f), new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 3f),
        });

        static RoadMeshBuilder Draw(Bezier3 curve, int side)
        {
            var builder = new RoadMeshBuilder();
            builder.AddStreetStops(curve, Street(), new List<StreetStopLook>
            {
                new StreetStopLook
                {
                    Layout = StreetStopLayout.Kerbside, Serves = StreetStopServes.Buses, Strip = side > 0 ? 2 : 1, Side = side, Runs = side, From = 50f, To = 80f,
                    PlatformWidth = 3f, Height = 0.18f, RampMetres = 2.16f, KerbWidth = 1.5f, ParkingStrip = -1,
                },
            }, false);
            return builder;
        }

        [Test]
        public void EveryFaceLooksTheWayItsNormalDoes([Values(1, -1)] int side)
        {
            RoadMeshBuilder builder = Draw(new Bezier3(float3.zero, new float3(50f, 0f, 0f), new float3(100f, 0f, 20f), new float3(140f, 0f, 60f)), side);
            int faces = 0;
            for (int sub = 0; sub < 13; sub++)
            {
                IReadOnlyList<int> t = builder.TrianglesOf(sub);
                for (int i = 0; i < t.Count; i += 3)
                {
                    Vector3 a = builder.Vertices[t[i]], b = builder.Vertices[t[i + 1]], c = builder.Vertices[t[i + 2]];
                    Vector3 front = Vector3.Cross(b - a, c - a);
                    if (front.sqrMagnitude < 1e-10f) continue;
                    faces++;
                    Assert.That(Vector3.Dot(front.normalized, builder.Normals[t[i]]), Is.GreaterThan(0.9f), "submesh " + sub);
                }
            }

            Assert.That(faces, Is.GreaterThan(100));
        }

        [Test]
        public void TheRaisedKerbStandsOverThePavementOnItsSide([Values(1, -1)] int side)
        {
            // A street running east: its right is south.
            RoadMeshBuilder builder = Draw(Bezier3.Line(float3.zero, new float3(150f, 0f, 0f)), side);
            float top = 0f;
            foreach (int v in builder.TrianglesOf(RoadMeshBuilder.PavementSubMesh))
            {
                Vector3 p = builder.Vertices[v];
                top = math.max(top, p.y);
                Assert.That(p.z * -side, Is.InRange(3.24f, 4.76f));
                Assert.That(p.x, Is.InRange(47.8f, 82.2f));
            }

            Assert.That(top, Is.EqualTo(0.25f + 0.18f).Within(1e-3f));
            Assert.That(builder.TrianglesOf(RoadMeshBuilder.MarkingSubMesh).Count, Is.GreaterThan(0), "the box");
            foreach (int v in builder.TrianglesOf(RoadMeshBuilder.MarkingSubMesh))
            {
                Assert.That(builder.Vertices[v].y, Is.EqualTo(0.26f).Within(1e-3f), "on the road");
                Assert.That(builder.Vertices[v].z * -side, Is.InRange(-0.01f, 3.26f), "on the lane beside it");
            }
        }
    }
}
