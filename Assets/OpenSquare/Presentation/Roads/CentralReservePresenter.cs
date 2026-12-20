using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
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
    /// Display only: the network is read, never changed. A road drawn anew or ground that changes
    /// brings up to date only what lies beside it (<see cref="CentralReserve.Book"/>), a few milliseconds a frame, and
    /// only the squares of the map where the strips differ are drawn again; a city import's roads wait for its last batch.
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

        /// <summary>The work a frame, milliseconds: for an edit, and while much is waiting (a map loaded or imported).</summary>
        const double FrameMs = 4.0, BacklogFrameMs = 12.0;

        /// <summary>With more pieces than this waiting, it is a backlog.</summary>
        const int Backlog = 200;

        /// <summary>A road as last read.</summary>
        sealed class Known
        {
            public Entity Entity;
            public uint Revision;
            public int Seen;

            /// <summary>Its carriageway; null for a road that is none (<see cref="Read"/>).</summary>
            public CentralReserve.Carriageway Road;
        }

        RoadMeshPresenter m_Roads;
        TerrainMap m_Map;
        uint m_GroundRevision, m_Version, m_Names;
        bool m_ReadRoads, m_Settled;
        int m_Seen;
        CentralReserve.Book m_Book = new CentralReserve.Book();
        readonly Dictionary<int, Known> m_Known = new Dictionary<int, Known>();
        readonly List<(Entity Entity, bool Segment, RoadMeshPiece Piece)> m_Drawn = new List<(Entity Entity, bool Segment, RoadMeshPiece Piece)>();
        readonly List<ChangedArea> m_Changed = new List<ChangedArea>();
        readonly List<int> m_Gone = new List<int>();
        readonly System.Diagnostics.Stopwatch m_Clock = new System.Diagnostics.Stopwatch();

        /// <summary>The squares of the map to draw again, and each one's meshes (by bucket, null for none).</summary>
        readonly HashSet<(int X, int Z)> m_Dirty = new HashSet<(int X, int Z)>();
        readonly List<(int X, int Z)> m_Done = new List<(int X, int Z)>();
        readonly Dictionary<(int X, int Z), Mesh[]> m_Tiles = new Dictionary<(int X, int Z), Mesh[]>();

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
            }
        }

        void OnDestroy() => DropTiles();

        void DropTiles()
        {
            foreach (Mesh[] meshes in m_Tiles.Values) Drop(meshes);
            m_Tiles.Clear();
            m_Dirty.Clear();
        }

        static void Drop(Mesh[] meshes)
        {
            foreach (Mesh m in meshes)
            {
                if (m != null) Destroy(m);
            }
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
            // Waits for a city import's last batch of streets (issue #1100): its roads are drawn over and over till then.
            if (!OpenSquare.Simulation.Roads.RoadImport.Holding(em)) Follow(em, MapSession.Current);

            foreach (Mesh[] meshes in m_Tiles.Values)
            {
                for (int i = 0; i < Buckets; i++)
                {
                    if (meshes[i] != null) Graphics.RenderMesh(new RenderParams(m_Materials[i]), meshes[i], 0, Matrix4x4.identity);
                }
            }
        }

        /// <summary>Takes in what changed since the last frame, and does this frame's share of the work.</summary>
        void Follow(EntityManager em, TerrainMap map)
        {
            m_Clock.Restart();
            bool goesOn = m_Roads.TakeDrawn(m_Drawn);
            if (!goesOn)
            {
                m_Book = new CentralReserve.Book();
                m_Known.Clear();
                DropTiles();
                m_ReadRoads = false;
                m_Settled = false;
            }

            // The ground: the strips on it are laid again, and which stretches are bridges and tunnels is read again.
            bool ground = map != m_Map || map.DeltaRevision != m_GroundRevision, all = !m_ReadRoads || map != m_Map;
            if (ground)
            {
                m_Changed.Clear();
                all |= !map.Changes.Since(m_GroundRevision, map.DeltaRevision, m_Changed);
                m_Map = map;
                m_GroundRevision = map.DeltaRevision;
                foreach ((int X, int Z) tile in m_Tiles.Keys)
                {
                    float x = tile.X * CentralReserve.Book.TileMetres, z = tile.Z * CentralReserve.Book.TileMetres;
                    if (all || TerrainChanges.AnyMeets(m_Changed, x, z, x + CentralReserve.Book.TileMetres, z + CentralReserve.Book.TileMetres)) m_Dirty.Add(tile);
                }
            }

            uint version = RoadNetworkEditor.GetVersion(em);
            if (ground || !m_ReadRoads || version != m_Version || m_Names != StreetNameEditor.Changes)
            {
                ReadRoads(em, map, ground, all);
                m_ReadRoads = true;
                m_Version = version;
                m_Names = StreetNameEditor.Changes;
                m_Settled = false;
            }

            if (m_Drawn.Count > 0)
            {
                // First what is gone: an entity built since may have its number.
                foreach ((Entity entity, bool segment, RoadMeshPiece mesh) in m_Drawn)
                {
                    if (mesh == null || mesh.Empty) m_Book.RemoveSurface(Owner(entity, segment));
                }

                foreach ((Entity entity, bool segment, RoadMeshPiece mesh) in m_Drawn)
                {
                    if (mesh != null && !mesh.Empty) m_Book.SetSurface(SurfaceOf(Owner(entity, segment), mesh));
                }

                m_Drawn.Clear();
                m_Settled = false;
            }

            double budget = m_Book.Waiting > Backlog ? BacklogFrameMs : FrameMs;
            bool GoOn() => m_Clock.Elapsed.TotalMilliseconds < budget;
            if (!m_Settled)
            {
                // Until it is done the strips stay as drawn.
                if (!m_Book.Work(GoOn)) return;
                m_Settled = true;
                m_Book.TakeChangedTiles(m_Dirty);
            }

            if (m_Dirty.Count == 0) return;
            m_Done.Clear();
            foreach ((int X, int Z) tile in m_Dirty)
            {
                DrawTile(tile, map);
                m_Done.Add(tile);
                if (!GoOn()) break;
            }

            foreach ((int X, int Z) tile in m_Done) m_Dirty.Remove(tile);
        }

        /// <summary>Hands the book the carriageways that are new, gone or otherwise than when last read.</summary>
        void ReadRoads(EntityManager em, TerrainMap map, bool ground, bool all)
        {
            m_Seen++;
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadCrossSectionInfo));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                if (m_Known.TryGetValue(e.Index, out Known known) && known.Entity == e && known.Revision == segments[i].Revision)
                {
                    known.Seen = m_Seen;
                    if (known.Road == null) continue;
                    bool moved = ground && (all || OnChangedGround(known.Road));
                    if (!moved && known.Road.Name == StreetNameEditor.Get(em, e)) continue;
                }
                else
                {
                    if (known == null) m_Known[e.Index] = known = new Known();
                    known.Entity = e;
                    known.Revision = segments[i].Revision;
                    known.Seen = m_Seen;
                }

                CentralReserve.Carriageway road = Read(em, map, e);
                if (road == null)
                {
                    if (known.Road != null) m_Book.RemoveRoad(e.Index);
                }
                else if (known.Road == null || !Same(road, known.Road))
                {
                    m_Book.SetRoad(road);
                }
                else
                {
                    continue;
                }

                known.Road = road;
            }

            m_Gone.Clear();
            foreach (KeyValuePair<int, Known> pair in m_Known)
            {
                if (pair.Value.Seen != m_Seen) m_Gone.Add(pair.Key);
            }

            foreach (int index in m_Gone)
            {
                m_Known.Remove(index);
                m_Book.RemoveRoad(index);
            }
        }

        bool OnChangedGround(CentralReserve.Carriageway road)
        {
            foreach (System.Numerics.Vector3 p in road.Line)
            {
                if (TerrainChanges.AnyMeets(m_Changed, p.X - SampleMetres, p.Z - SampleMetres, p.X + SampleMetres, p.Z + SampleMetres)) return true;
            }

            return false;
        }

        static bool Same(CentralReserve.Carriageway a, CentralReserve.Carriageway b)
        {
            if (a.Name != b.Name || a.FromNode != b.FromNode || a.ToNode != b.ToNode || a.Link != b.Link || a.HalfWidth != b.HalfWidth || a.Line.Length != b.Line.Length) return false;
            for (int k = 0; k < a.Line.Length; k++)
            {
                if (a.Line[k] != b.Line[k] || a.Deck[k] != b.Deck[k] || a.Hidden[k] != b.Hidden[k]) return false;
            }

            return true;
        }

        static long Owner(Entity entity, bool segment) => segment ? entity.Index : CentralReserve.NodeOwner(entity.Index);

        /// <summary>A drawn road or junction as a surface seen from above (its mesh's arrays are never written again: drawn anew, it gets others).</summary>
        static DrawnSurfaces.Piece SurfaceOf(long owner, RoadMeshPiece mesh)
        {
            Vector3[] vertices = mesh.Vertices, normals = mesh.Normals;
            int[] parts = mesh.SubMeshes;
            int[][] triangles = mesh.Triangles;
            Bounds b = mesh.Bounds;
            return new DrawnSurfaces.Piece(owner, b.min.x, b.min.z, b.max.x, b.max.z, into => Fill(into, vertices, normals, parts, triangles));
        }

        /// <summary>The walls that hold a road up beside a lower one (#1205).</summary>
        readonly RoadShelf m_Held = new RoadShelf();

        /// <summary>
        /// A cross-section where a wall stands between the two carriageways (#1205, <see cref="SideWalls"/>): the strip lies at its foot, at
        /// the lower one's height, not aslant through it.
        /// </summary>
        CentralReserve.Sample AtFoot(CentralReserve.Sample s)
        {
            if (m_Held.Count == 0 || s.Deck || Mathf.Abs(s.Left.Y - s.Right.Y) < SideWalls.GoesOnTo) return s;
            System.Numerics.Vector3 high = s.Left.Y > s.Right.Y ? s.Left : s.Right;
            var at = new Unity.Mathematics.float2(high.X, high.Z);
            if (m_Held.Under(at).Equals(at)) return s;
            s.Left.Y = s.Right.Y = Mathf.Min(s.Left.Y, s.Right.Y);
            return s;
        }

        /// <summary>Draws one square of the map's strips anew.</summary>
        void DrawTile((int X, int Z) tile, TerrainMap map)
        {
            for (int i = 0; i < Buckets; i++)
            {
                m_Vertices[i].Clear();
                m_Normals[i].Clear();
                m_Triangles[i].Clear();
            }

            m_Held.Clear();
            foreach (WaterWall wall in WaterworksSession.Current?.Walls ?? (IReadOnlyList<WaterWall>)System.Array.Empty<WaterWall>())
            {
                if (wall.RoadId != 0 && wall.Kind == WallKind.Retaining) m_Held.Add(wall.Xs, wall.Zs, wall.HighSideLeft);
            }

            foreach (CentralReserve.Run run in m_Book.Tile(tile)) Draw(run, map);
            bool any = false;
            m_Tiles.TryGetValue(tile, out Mesh[] meshes);
            for (int i = 0; i < Buckets; i++)
            {
                if (m_Vertices[i].Count == 0)
                {
                    if (meshes != null && meshes[i] != null)
                    {
                        Destroy(meshes[i]);
                        meshes[i] = null;
                    }

                    continue;
                }

                any = true;
                if (meshes == null) m_Tiles[tile] = meshes = new Mesh[Buckets];
                if (meshes[i] == null) meshes[i] = new Mesh { name = "Central reserve " + i };
                Mesh mesh = meshes[i];
                mesh.Clear();
                mesh.indexFormat = m_Vertices[i].Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(m_Vertices[i]);
                mesh.SetNormals(m_Normals[i]);
                mesh.SetTriangles(m_Triangles[i], 0, calculateBounds: false);
                mesh.RecalculateBounds();
            }

            if (!any) m_Tiles.Remove(tile);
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

        /// <summary>One stretch of a section, its barriers closed only where the section itself ends.</summary>
        void Draw(CentralReserve.Run run, TerrainMap map)
        {
            CentralReserve.Section section = run.Section;
            List<CentralReserve.Sample> s = section.Samples.GetRange(run.From, run.To - run.From + 1);
            int n = s.Count;
            for (int k = 0; k < n; k++) s[k] = AtFoot(s[k]);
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

            for (int b = 0; b < 2; b++) DrawBarrier(s, profiles, cross, b, run.From == 0, run.To == section.Samples.Count - 1);
        }

        static Vector3 Pt(in CentralReserve.Sample sample, (float Across, float Y) at)
        {
            System.Numerics.Vector3 p = CentralReserve.PointAt(sample, at.Across, at.Y);
            return new Vector3(p.X, p.Y, p.Z);
        }

        /// <summary>One barrier (the first or second of each sample's profile) along a stretch of the section, a box from sample to sample, closed where the section starts and ends.</summary>
        void DrawBarrier(List<CentralReserve.Sample> s, CentralReserve.Profile[] profiles, (float Across, float Y)[][] cross, int which, bool starts, bool ends)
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
                if (k == 0 ? starts : !have[k - 1]) Cap(profiles[k], left[k], right[k], up(k), true);
                if (k + 2 == n ? ends : !have[k + 2]) Cap(profiles[k + 1], left[k + 1], right[k + 1], up(k + 1), false);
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
