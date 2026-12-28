using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every bridge design is seen from outside (issue #1765): a face wound the wrong way is not drawn at all, and one lit from
    /// behind is black. Each solid of a mesh, its triangles that hang together by their edges, must hold a volume more than nothing
    /// by the way its faces wind. No map is open, so the ground is flat at 0.
    /// </summary>
    public class BridgeWindingTests
    {
        const float Half = 6f, Height = 30f;

        static RoadMeshBuilder Draw(params BridgeSpan[] spans)
        {
            float length = spans[spans.Length - 1].To;
            var points = new float3[33];
            for (int k = 0; k < points.Length; k++) points[k] = new float3(0f, Height, length * k / (points.Length - 1));
            var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadEngineering.DeckDepth };
            mesh.AddBridges(new BridgePath(points), spans, Half);
            return mesh;
        }

        [Test]
        public void EveryDesignsFacesLookOutwards()
        {
            foreach (BridgeFormSpec form in BridgeRules.Current.Forms)
            {
                float length = math.min(form.MaxSpan, form.MainSpan);
                var span = new BridgeSpan(30f, 30f + length, form.Family, form.Place == BridgeArchPlace.Over, form.Form);
                Look(Draw(new BridgeSpan(0f, 30f, BridgeType.Viaduct), span, new BridgeSpan(30f + length, 60f + length, BridgeType.Viaduct)), form.Key);
            }
        }

        [Test]
        public void EveryPiersFacesLookOutwards()
        {
            foreach (BridgePierForm pier in (BridgePierForm[])System.Enum.GetValues(typeof(BridgePierForm)))
            {
                Look(Draw(new BridgeSpan(0f, 30f, BridgeType.Viaduct, pier: pier), new BridgeSpan(30f, 60f, BridgeType.Viaduct, pier: pier)), pier.ToString());
            }
        }

        static void Look(RoadMeshBuilder mesh, string what)
        {
            int solids = 0;
            for (int s = 0; s <= RoadMeshBuilder.WaterSubMesh; s++)
            {
                IReadOnlyList<int> triangles = mesh.TrianglesOf(s);
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    Vector3 a = mesh.Vertices[triangles[i]], b = mesh.Vertices[triangles[i + 1]], c = mesh.Vertices[triangles[i + 2]];
                    Vector3 winds = Vector3.Cross(b - a, c - a);
                    if (winds.sqrMagnitude < 1e-8f) continue;
                    Assert.That(Vector3.Dot(winds.normalized, mesh.Normals[triangles[i]]), Is.GreaterThan(-0.01f), $"{what}: a face at {a} in submesh {s} is lit from behind");
                }

                foreach ((List<int> faces, int[] welded, List<Vector3> points) in Solids(mesh, triangles))
                {
                    if (!Volume(faces, welded, points, out float volume, out float area)) continue;
                    solids++;
                    Assert.That(volume, Is.GreaterThan(-1e-3f * area), $"{what}: a solid of {faces.Count} faces at {points[welded[faces[0] * 3]]} in submesh {s} is inside out");
                }
            }

            Assert.That(solids, Is.GreaterThan(0), what);
        }

        /// <summary>The triangles that hang together by whole edges, their corners welded to the millimetre.</summary>
        static List<(List<int> faces, int[] welded, List<Vector3> points)> Solids(RoadMeshBuilder mesh, IReadOnlyList<int> triangles)
        {
            var points = new List<Vector3>();
            var at = new Dictionary<int3, int>();
            var welded = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                Vector3 p = mesh.Vertices[triangles[i]];
                var key = new int3((int)math.round(p.x * 1000f), (int)math.round(p.y * 1000f), (int)math.round(p.z * 1000f));
                if (!at.TryGetValue(key, out int index))
                {
                    at[key] = index = points.Count;
                    points.Add(p);
                }

                welded[i] = index;
            }

            var parent = new int[triangles.Count / 3];
            for (int f = 0; f < parent.Length; f++) parent[f] = f;
            var edges = new Dictionary<(int, int), int>();
            for (int f = 0; f < parent.Length; f++)
            {
                for (int k = 0; k < 3; k++)
                {
                    int a = welded[f * 3 + k], b = welded[f * 3 + (k + 1) % 3];
                    if (a == b) continue;
                    (int, int) edge = a < b ? (a, b) : (b, a);
                    if (edges.TryGetValue(edge, out int other)) parent[Root(parent, f)] = Root(parent, other);
                    else edges[edge] = f;
                }
            }

            var groups = new Dictionary<int, List<int>>();
            var result = new List<(List<int> faces, int[] welded, List<Vector3> points)>();
            for (int f = 0; f < parent.Length; f++)
            {
                int root = Root(parent, f);
                if (!groups.TryGetValue(root, out List<int> faces))
                {
                    groups[root] = faces = new List<int>();
                    result.Add((faces, welded, points));
                }

                faces.Add(f);
            }

            return result;
        }

        static int Root(int[] parent, int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }

        /// <summary>
        /// The volume the faces hold, less than nothing when they look inwards; where some are left out (the end of a beam, a top under
        /// the deck) the hole is closed first. False for a sheet, whose faces all look one way: it holds nothing.
        /// </summary>
        static bool Volume(List<int> faces, int[] welded, List<Vector3> points, out float volume, out float area)
        {
            volume = area = 0f;
            Vector3 lean = Vector3.zero, origin = points[welded[faces[0] * 3]];
            var open = new Dictionary<(int, int), int>();
            foreach (int f in faces)
            {
                int a = welded[f * 3], b = welded[f * 3 + 1], c = welded[f * 3 + 2];
                Vector3 pa = points[a] - origin, pb = points[b] - origin, pc = points[c] - origin, normal = Vector3.Cross(pb - pa, pc - pa) * 0.5f;
                area += normal.magnitude;
                lean += normal;
                volume += Vector3.Dot(pa, Vector3.Cross(pb, pc)) / 6f;
                Open(a, b);
                Open(b, c);
                Open(c, a);
            }

            if (area < 1e-4f || lean.magnitude > 0.3f * area) return false;

            // Every edge no other face goes back along is the rim of a hole; each hole is closed from its middle.
            var rims = new Dictionary<int, int>();
            foreach (KeyValuePair<(int a, int b), int> e in open)
            {
                if (e.Value > 0) rims[Rim(e.Key.a)] = Rim(e.Key.b);
            }

            var middles = new Dictionary<int, (Vector3 sum, int count)>();
            foreach (KeyValuePair<(int a, int b), int> e in open)
            {
                if (e.Value <= 0) continue;
                middles.TryGetValue(Rim(e.Key.a), out (Vector3 sum, int count) m);
                middles[Rim(e.Key.a)] = (m.sum + points[e.Key.a] + points[e.Key.b] - 2f * origin, m.count + 2);
            }

            foreach (KeyValuePair<(int a, int b), int> e in open)
            {
                if (e.Value <= 0) continue;
                (Vector3 sum, int count) = middles[Rim(e.Key.a)];
                volume += e.Value * Vector3.Dot(points[e.Key.b] - origin, Vector3.Cross(points[e.Key.a] - origin, sum / count)) / 6f;
            }

            return true;

            void Open(int a, int b)
            {
                if (a == b) return;
                open.TryGetValue((b, a), out int back);
                if (back > 0)
                {
                    open[(b, a)] = back - 1;
                    return;
                }

                open.TryGetValue((a, b), out int there);
                open[(a, b)] = there + 1;
            }

            int Rim(int p)
            {
                if (!rims.TryGetValue(p, out int up)) rims[p] = up = p;
                while (rims[up] != up) up = rims[up];
                return up;
            }
        }
    }
}
