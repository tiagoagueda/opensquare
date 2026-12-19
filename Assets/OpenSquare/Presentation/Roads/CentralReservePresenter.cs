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
    /// hole between them. Which carriageways pair, and the strip's outline, is <see cref="CentralReserve"/>.
    /// Display only: the network is read, never changed. Rebuilt when the roads or the ground change.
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
        uint m_BuiltVersion = uint.MaxValue;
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
            uint version = RoadNetworkEditor.GetVersion(em);
            TerrainMap map = MapSession.Current;
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if ((version != m_BuiltVersion || m_Ground.Moved(map)) && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
            {
                m_BuiltVersion = version;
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

            foreach (CentralReserve.Section section in CentralReserve.Find(roads)) Draw(section);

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

        /// <summary>A motorway or trunk segment with traffic one way only, as a carriageway going the way its traffic goes; null for any other.</summary>
        static CentralReserve.Carriageway Read(EntityManager em, TerrainMap map, Entity e)
        {
            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(e);
            if (info.Class != RoadClass.Motorway && info.Class != RoadClass.Trunk) return null;
            CrossSection section = SegmentCrossSection.Read(em, e);
            if (!section.IsOneWay) return null;
            bool forward = section.Count(LaneType.Driving, LaneDirection.Forward) > 0;
            RoadSegment segment = em.GetComponentData<RoadSegment>(e);
            float t0 = segment.StartT, t1 = segment.EndT;
            float length = segment.Length * (t1 - t0);
            if (!(length > 1f)) return null;

            float tunnelFrom = UndergroundTunnels.TunnelFrom(em, e);
            int pieces = Mathf.Clamp(Mathf.CeilToInt(length / SampleMetres), 1, 400);
            var line = new System.Numerics.Vector3[pieces + 1];
            var deck = new bool[pieces + 1];
            var hidden = new bool[pieces + 1];
            for (int k = 0; k <= pieces; k++)
            {
                // In the direction of travel: from the end back to the start for traffic that runs backward.
                float t = Mathf.Lerp(t0, t1, (forward ? k : pieces - k) / (float)pieces);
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
                HalfWidth = info.HalfWidth,
                Line = line,
                Deck = deck,
                Hidden = hidden,
            };
        }

        void Draw(CentralReserve.Section section)
        {
            List<CentralReserve.Sample> s = section.Samples;
            int n = s.Count;
            var profiles = new CentralReserve.Profile[n];
            var cross = new (float Across, float Y)[n][];
            for (int k = 0; k < n; k++)
            {
                profiles[k] = CentralReserve.ProfileFor(s[k].Gap, s[k].Deck);
                cross[k] = CentralReserve.Cross(s[k], profiles[k]);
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

            for (int b = 0; b < 2; b++) DrawBarrier(s, profiles, b);
        }

        static Vector3 Pt(in CentralReserve.Sample sample, (float Across, float Y) at)
        {
            System.Numerics.Vector3 p = CentralReserve.PointAt(sample, at.Across, at.Y);
            return new Vector3(p.X, p.Y, p.Z);
        }

        /// <summary>One barrier (the first or second of each sample's profile) along the whole section, a box from sample to sample, closed at both ends.</summary>
        void DrawBarrier(List<CentralReserve.Sample> s, CentralReserve.Profile[] profiles, int which)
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
                float gap = s[k].Gap;
                float f = gap > 1e-4f ? across / gap : 0.5f;
                float y = Mathf.Lerp(s[k].Left.Y, s[k].Right.Y, f) - (p.Dip > 0f ? p.Dip * (1f - Mathf.Abs(2f * f - 1f)) : 0f);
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
