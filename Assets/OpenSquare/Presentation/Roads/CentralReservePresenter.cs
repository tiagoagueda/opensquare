using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The central reserve between two close one-way carriageways of one motorway or trunk road
    /// (#1253, #1206, #1207): the strip between their inner edges (paving or a graded verge), a barrier
    /// or a rail along each edge on it, and a slab under it on a bridge, so there is no grass sliver or
    /// hole between them. Which carriageways pair, and the strip's outline, is <see cref="CentralReserve"/>,
    /// which bounds it by the road meshes as <see cref="RoadMeshPresenter"/> drew them, so it never lies over one.
    /// Display only: the network is read, never changed. Rebuilt when a road is drawn anew or the ground changes.
    /// Players' two-way roads and any road that is not a one-way motorway or trunk carriageway are left alone.
    /// </summary>
    public sealed class CentralReservePresenter : MonoBehaviour
    {
        /// <summary>One vertex about every this many metres along a carriageway.</summary>
        public const float SampleMetres = 5f;

        /// <summary>How thick a bridge's slab under the reserve is, metres; how far a barrier's foot goes into the ground.</summary>
        const float SlabMetres = 0.9f, Footing = 0.1f;

        const int Paved = 0, Verge = 1, Concrete = 2, Rail = 3, Buckets = 4;

        readonly List<Vector3>[] m_Vertices = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
        readonly List<Vector3>[] m_Normals = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
        readonly List<int>[] m_Triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        readonly Material[] m_Materials = new Material[Buckets];
        readonly Mesh[] m_Meshes = new Mesh[Buckets];
        RoadMeshPresenter m_Roads;
        uint m_BuiltStamp;
        bool m_Built;

        /// <summary>The drawn roads' surfaces, by owner, kept while their mesh is the same one.</summary>
        Dictionary<long, (Vector3[] Mesh, DrawnSurfaces.Piece Surface)> m_Surfaces = new Dictionary<long, (Vector3[] Mesh, DrawnSurfaces.Piece Surface)>();
        readonly GroundWatch m_Ground = new GroundWatch();

        void Awake()
        {
            var colours = new[]
            {
                new Color(0.50f, 0.50f, 0.49f),
                new Color(0.33f, 0.45f, 0.22f),
                new Color(0.72f, 0.72f, 0.70f),
                new Color(0.62f, 0.65f, 0.68f),
            };
            for (int i = 0; i < Buckets; i++)
            {
                m_Materials[i] = CityMaterials.Lit(colours[i]);
                m_Meshes[i] = new Mesh { name = "Central reserve " + i };
                m_Meshes[i].MarkDynamic();
            }
        }

        void OnDestroy()
        {
            foreach (Mesh m in m_Meshes) Destroy(m);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            if (m_Roads == null) m_Roads = FindAnyObjectByType<RoadMeshPresenter>();
            if (m_Roads == null) return;
            TerrainMap map = MapSession.Current;
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if ((!m_Built || m_Roads.DrawnStamp != m_BuiltStamp || m_Ground.Moved(map)) && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
            {
                m_Built = true;
                m_BuiltStamp = m_Roads.DrawnStamp;
                using (m_Ground.Watching(map)) Rebuild(em, map);
            }

            for (int i = 0; i < Buckets; i++)
            {
                if (m_Meshes[i].vertexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Meshes[i], 0, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em, TerrainMap map)
        {
            for (int i = 0; i < Buckets; i++)
            {
                m_Vertices[i].Clear();
                m_Normals[i].Clear();
                m_Triangles[i].Clear();
            }

            var roads = new List<CentralReserve.Carriageway>();
            using (EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadCrossSectionInfo)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    CentralReserve.Carriageway road = Read(em, map, entities[i]);
                    if (road != null) roads.Add(road);
                }
            }

            foreach (CentralReserve.Section section in CentralReserve.Find(roads, Surfaces())) Draw(section, map);

            for (int i = 0; i < Buckets; i++)
            {
                Mesh mesh = m_Meshes[i];
                mesh.Clear();
                if (m_Vertices[i].Count == 0) continue;
                mesh.indexFormat = m_Vertices[i].Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(m_Vertices[i]);
                mesh.SetNormals(m_Normals[i]);
                mesh.SetTriangles(m_Triangles[i], 0, calculateBounds: false);
                mesh.RecalculateBounds();
            }
        }

        /// <summary>Every road and junction as drawn, as surfaces seen from above.</summary>
        DrawnSurfaces Surfaces()
        {
            var surfaces = new DrawnSurfaces();
            var kept = new Dictionary<long, (Vector3[] Mesh, DrawnSurfaces.Piece Surface)>(m_Surfaces.Count);
            foreach ((Entity entity, bool isSegment, RoadMeshPiece mesh) in m_Roads.Drawn())
            {
                if (mesh.Empty) continue;
                long owner = isSegment ? entity.Index : CentralReserve.NodeOwner(entity.Index);
                if (!m_Surfaces.TryGetValue(owner, out (Vector3[] Mesh, DrawnSurfaces.Piece Surface) known) || known.Mesh != mesh.Vertices)
                {
                    Vector3[] vertices = mesh.Vertices, normals = mesh.Normals;
                    int[] parts = mesh.SubMeshes;
                    int[][] triangles = mesh.Triangles;
                    Bounds b = mesh.Bounds;
                    known = (vertices, new DrawnSurfaces.Piece(owner, b.min.x, b.min.z, b.max.x, b.max.z, into => Fill(into, vertices, normals, parts, triangles)));
                }

                kept[owner] = known;
                surfaces.Add(known.Surface);
            }

            m_Surfaces = kept;
            return surfaces;
        }

        /// <summary>A road mesh's upward triangles, its paint and rails left out (they lie on the surface under them).</summary>
        public static void Fill(DrawnSurfaces.Piece into, Vector3[] vertices, Vector3[] normals, int[] parts, int[][] triangles)
        {
            for (int part = 0; part < parts.Length; part++)
            {
                if (parts[part] == RoadMeshBuilder.MarkingSubMesh || parts[part] == RoadMeshBuilder.YellowMarkingSubMesh || parts[part] == RoadMeshBuilder.RailSubMesh) continue;
                int[] list = triangles[part];
                for (int i = 0; i + 2 < list.Length; i += 3)
                {
                    if (normals[list[i]].y <= 0.5f) continue;
                    into.Add(ToCore(vertices[list[i]]), ToCore(vertices[list[i + 1]]), ToCore(vertices[list[i + 2]]));
                }
            }
        }

        static System.Numerics.Vector3 ToCore(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);

        /// <summary>A motorway or trunk segment with traffic one way only, as a carriageway going the way its traffic goes; null for any other.</summary>
        static CentralReserve.Carriageway Read(EntityManager em, TerrainMap map, Entity e)
        {
            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(e);
            if (info.Class != RoadClass.Motorway && info.Class != RoadClass.Trunk) return null;
            CrossSection section = SegmentCrossSection.Read(em, e);
            if (!section.IsOneWay) return null;
            bool forward = section.Count(LaneType.Driving, LaneDirection.Forward) > 0;
            RoadSegment segment = em.GetComponentData<RoadSegment>(e);
            float length = segment.Length;
            if (!(length > 0.1f) || segment.Start == segment.End) return null;

            float tunnelFrom = UndergroundTunnels.TunnelFrom(em, e);
            int pieces = Mathf.Clamp(Mathf.CeilToInt(length / SampleMetres), 1, 400);
            var line = new System.Numerics.Vector3[pieces + 1];
            var deck = new bool[pieces + 1];
            var hidden = new bool[pieces + 1];
            for (int k = 0; k <= pieces; k++)
            {
                // In the direction of travel: from the end back to the start for traffic that runs backward.
                // Node to node: the pieces join there, and what is drawn over the junction's trims bounds the reserve.
                float t = (forward ? k : pieces - k) / (float)pieces;
                Unity.Mathematics.float3 p = segment.Curve.Position(t);
                float ground = map.HeightAt(p.xz);
                line[k] = new System.Numerics.Vector3(p.x, p.y, p.z);
                deck[k] = segment.OnStructureAt(t, ground);
                hidden[k] = segment.InTunnelAt(t, ground, tunnelFrom);
            }

            return new CentralReserve.Carriageway
            {
                Id = e.Index,
                Name = StreetNameEditor.Get(em, e),
                FromNode = (forward ? segment.Start : segment.End).Index,
                ToNode = (forward ? segment.End : segment.Start).Index,
                Link = info.Link,
                HalfWidth = info.HalfWidth,
                Line = line,
                Deck = deck,
                Hidden = hidden,
            };
        }

        void Draw(CentralReserve.Section section, TerrainMap map)
        {
            List<CentralReserve.Sample> s = section.Samples;
            int n = s.Count;
            System.Func<float, float, float> ground = null;
            if (!section.Deck) ground = (x, z) => map.HeightAt(new Unity.Mathematics.float2(x, z));
            var profiles = new CentralReserve.Profile[n];
            var cross = new (float Across, float Y)[n][];
            for (int k = 0; k < n; k++)
            {
                profiles[k] = CentralReserve.ProfileFor(s[k].Gap, section.Deck, section.Wide);
                cross[k] = CentralReserve.Cross(s[k], profiles[k], ground);
            }

            for (int k = 0; k + 1 < n; k++)
            {
                // The surface: the cross-section's pieces, strip by strip along the road.
                int pieces = Mathf.Min(cross[k].Length, cross[k + 1].Length) - 1;
                int bucket = profiles[k].Surface == CentralReserve.Surface.Verge ? Verge : Paved;
                for (int c = 0; c < pieces; c++)
                {
                    Quad(bucket, Pt(s[k], cross[k][c]), Pt(s[k], cross[k][c + 1]), Pt(s[k + 1], cross[k + 1][c + 1]), Pt(s[k + 1], cross[k + 1][c]), Vector3.up);
                }

                // A bridge's slab under it.
                if (s[k].Deck && s[k + 1].Deck)
                {
                    Vector3 down = Vector3.down * SlabMetres;
                    Quad(Paved, Pt(s[k], cross[k][0]) + down, Pt(s[k + 1], cross[k + 1][0]) + down,
                        Pt(s[k + 1], cross[k + 1][cross[k + 1].Length - 1]) + down, Pt(s[k], cross[k][cross[k].Length - 1]) + down, Vector3.down);
                }
            }

            for (int b = 0; b < 2; b++) DrawBarrier(s, profiles, cross, b);
        }

        static Vector3 Pt(in CentralReserve.Sample sample, (float Across, float Y) at)
        {
            System.Numerics.Vector3 p = CentralReserve.PointAt(sample, at.Across, at.Y);
            return new Vector3(p.X, p.Y, p.Z);
        }

        /// <summary>One barrier (the first or second of each sample's profile) along the whole section, a box from sample to sample, closed at both ends.</summary>
        void DrawBarrier(List<CentralReserve.Sample> s, CentralReserve.Profile[] profiles, (float Across, float Y)[][] cross, int which)
        {
            int n = s.Count;
            var left = new Vector3[n];
            var right = new Vector3[n];
            var height = new float[n];
            var have = new bool[n];
            for (int k = 0; k < n; k++)
            {
                CentralReserve.Profile p = profiles[k];
                if (p.Barriers <= which) continue;
                have[k] = true;
                float across = which == 0 ? p.Barrier0 : p.Barrier1;
                float y = CentralReserve.HeightAt(cross[k], across);
                System.Numerics.Vector3 a = CentralReserve.PointAt(s[k], across - p.BarrierWidth * 0.5f, y);
                System.Numerics.Vector3 c = CentralReserve.PointAt(s[k], across + p.BarrierWidth * 0.5f, y);
                left[k] = new Vector3(a.X, y - Footing, a.Z);
                right[k] = new Vector3(c.X, y - Footing, c.Z);
                height[k] = p.BarrierHeight + Footing;
            }

            Vector3 up(int k) => Vector3.up * height[k];
            for (int k = 0; k + 1 < n; k++)
            {
                if (!have[k] || !have[k + 1]) continue;
                Quad(Bucket(profiles[k]), left[k] + up(k), right[k] + up(k), right[k + 1] + up(k + 1), left[k + 1] + up(k + 1), Vector3.up);
                SideOf(profiles[k], left[k], left[k + 1], up(k), up(k + 1), true);
                SideOf(profiles[k], right[k], right[k + 1], up(k), up(k + 1), false);
                if (k == 0 || !have[k - 1]) Cap(profiles[k], left[k], right[k], up(k), true);
                if (k + 2 == n || !have[k + 2]) Cap(profiles[k + 1], left[k + 1], right[k + 1], up(k + 1), false);
            }
        }

        /// <summary>Concrete for a solid barrier, steel for a rail.</summary>
        static int Bucket(in CentralReserve.Profile p) => p.BarrierHeight == CentralReserve.RailHeight ? Rail : Concrete;

        void SideOf(in CentralReserve.Profile p, Vector3 a0, Vector3 a1, Vector3 h0, Vector3 h1, bool leftSide)
        {
            int bucket = Bucket(p);
            Vector3 along = (a1 - a0).normalized;
            Vector3 normal = Vector3.Cross(along, Vector3.up) * (leftSide ? 1f : -1f);
            Quad(bucket, a0, a1, a1 + h1, a0 + h0, normal);
        }

        void Cap(in CentralReserve.Profile p, Vector3 a, Vector3 b, Vector3 h, bool start)
        {
            int bucket = Bucket(p);
            Vector3 across = (b - a).normalized;
            Quad(bucket, a, b, b + h, a + h, Vector3.Cross(across, Vector3.up) * (start ? 1f : -1f));
        }

        /// <summary>A quad, wound so its front face points along <paramref name="normal"/> (Unity's front faces wind clockwise seen from the front).</summary>
        void Quad(int bucket, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
        {
            normal = normal.normalized;
            Triangle(bucket, p0, p1, p2, normal);
            Triangle(bucket, p0, p2, p3, normal);
        }

        void Triangle(int bucket, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) < 0f) (p1, p2) = (p2, p1);
            List<Vector3> v = m_Vertices[bucket];
            int i = v.Count;
            v.Add(p0);
            v.Add(p1);
            v.Add(p2);
            m_Normals[bucket].Add(normal);
            m_Normals[bucket].Add(normal);
            m_Normals[bucket].Add(normal);
            m_Triangles[bucket].Add(i);
            m_Triangles[bucket].Add(i + 1);
            m_Triangles[bucket].Add(i + 2);
        }
    }
}
