using NUnit.Framework;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What hangs under a tunnel's roof, as the mesh has it (#1757): a conductor rail over each of two tracks is a
    /// closed body whose triangles face out, so it shows from below and from both sides; the open line's span is
    /// two bands that face up and to one side only, which is why one track's rail looked like two thin lines.
    /// Unity only: it reads the mesh the wires are drawn from.
    /// </summary>
    public class OverheadWireMeshTests
    {
        /// <summary>The bar over each track, drawn the way the track runs: one away, one back.</summary>
        static readonly (float3 a, float3 b)[] Tracks =
        {
            (new float3(-2f, 5f, 0f), new float3(-2f, 5f, 50f)),
            (new float3(2f, 5f, 50f), new float3(2f, 5f, 0f)),
        };

        /// <summary>Which ways the mesh's triangles face, by Unity's rule: wound clockwise seen from the front.</summary>
        static (bool down, bool up, bool left, bool right) Facing(Mesh mesh, float3 a, bool mustFaceOut)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            int[] t = mesh.triangles;
            bool down = false, up = false, left = false, right = false;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 p0 = v[t[i]], p1 = v[t[i + 1]], p2 = v[t[i + 2]];
                Vector3 front = Vector3.Cross(p1 - p0, p2 - p0).normalized;
                Assert.That(Vector3.Dot(front, n[t[i]]), Is.GreaterThan(0.99f), "lit from the side it shows from");
                Vector3 middle = (p0 + p1 + p2) / 3f;
                // Along z: the bar's middle line at the triangle's own place along it.
                var axis = new Vector3(a.x, a.y, middle.z);
                if (mustFaceOut && Mathf.Abs(front.z) < 0.5f) Assert.That(Vector3.Dot(front, middle - axis), Is.GreaterThan(0f), "faces out of the bar");
                down |= front.y < -0.9f;
                up |= front.y > 0.9f;
                left |= front.x < -0.9f;
                right |= front.x > 0.9f;
            }

            return (down, up, left, right);
        }

        [Test]
        public void TheConductorRailOverEachTrackIsAClosedBodyFacingOut()
        {
            var builder = new UtilityMeshBuilder(1);
            var mesh = new Mesh();
            try
            {
                foreach ((float3 a, float3 b) in Tracks)
                {
                    builder.Clear();
                    builder.AddBar(0, a, b, 0.045f, 0.06f, ends: true);
                    builder.ToMesh(mesh);
                    Assert.That(mesh.triangles.Length, Is.EqualTo(6 * 2 * 3), "four sides and two ends");
                    Assert.That(Facing(mesh, a, mustFaceOut: true), Is.EqualTo((true, true, true, true)), "seen from below, above and both sides");
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void AWireUnderTheRoofHasFacesBelowAndToBothSidesAndTheOpenLinesSpanHasNot()
        {
            var builder = new UtilityMeshBuilder(1);
            var mesh = new Mesh();
            try
            {
                foreach ((float3 a, float3 b) in Tracks)
                {
                    builder.Clear();
                    builder.AddBar(0, a, b, 0.02f, 0.02f);
                    builder.ToMesh(mesh);
                    Assert.That(mesh.triangles.Length, Is.EqualTo(4 * 2 * 3), "a wire runs on: no ends");
                    Assert.That(Facing(mesh, a, mustFaceOut: true), Is.EqualTo((true, true, true, true)));

                    // The span drawn in the open: a band facing up and one facing the right of the way it runs.
                    builder.Clear();
                    builder.AddSpan(0, a, b, 0.02f, true);
                    builder.ToMesh(mesh);
                    (bool down, bool up, bool left, bool right) = Facing(mesh, a, mustFaceOut: false);
                    Assert.That(down, Is.False, "nothing from below");
                    Assert.That(up, Is.True);
                    Assert.That(left != right, Is.True, "one side only");
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void WhatHangsOverheadHasAnUnderside()
        {
            var builder = new UtilityMeshBuilder(1);
            var mesh = new Mesh();
            try
            {
                builder.AddBoxAt(0, new float3(0f, 0f, 0f), 5f, 0.3f, new float3(0.26f, 0.05f, 0.1f), bottom: true);
                builder.ToMesh(mesh);
                Assert.That(mesh.triangles.Length, Is.EqualTo(6 * 2 * 3));
                Assert.That(Facing(mesh, new float3(0f, 5.025f, 0f), mustFaceOut: false).down, Is.True, "a clamp seen from the track");

                builder.Clear();
                builder.AddBoxAt(0, new float3(0f, 0f, 0f), 5f, 0.3f, new float3(0.26f, 0.05f, 0.1f));
                builder.ToMesh(mesh);
                Assert.That(mesh.triangles.Length, Is.EqualTo(5 * 2 * 3), "a mast on the ground needs none");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
