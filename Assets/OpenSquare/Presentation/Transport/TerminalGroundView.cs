using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Surfaces;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the ground of the goods terminals (#2068): what <see cref="TerminalGround"/> lays under their parts, and the
    /// lorries' way from the gate. One mesh for each terminal, of the roads' own materials, left out when it is small on the
    /// screen. It is worked out when a terminal changes, and looked at again some seconds after something else in the city did:
    /// built only when what stands round the terminal, or the ground under it, is not as it was. One terminal at a time: what
    /// stands there and a copy of the ground are taken on the main thread, the ground's over some frames, the pieces, the way and their triangles are worked out
    /// on a worker (<see cref="LatestJob{T}"/>), and the mesh is made when they are ready; until then the old one stays. Reads
    /// the simulation only; with the terminal its mesh goes and the grass is back.
    /// </summary>
    public sealed class TerminalGroundView : MonoBehaviour
    {
        /// <summary>Seconds between two looks at the terminals because of something else in the city, because of the ground, and because of water that rises or falls.</summary>
        const float CityEvery = 5f, GroundEvery = 0.5f, WaterEvery = 5f;

        /// <summary>Milliseconds a frame for the copy of the ground: that of a large terminal on finely graded ground takes some frames.</summary>
        const double CopyMilliseconds = 1.5;

        /// <summary>The share of the screen's height below which a terminal's ground is not drawn.</summary>
        const float LeastScreenHeight = 0.01f;

        sealed class Floor
        {
            public GameObject Object;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public LODGroup Lod;
            public ulong Key;
            public GroundWatch Ground = new GroundWatch();
            public readonly List<List<float2>> Ways = new List<List<float2>>();
            public readonly List<Rect2> Fronts = new List<Rect2>();
            public GroundSnapshot.Water Water;
        }

        /// <summary>What the worker gives back.</summary>
        sealed class Laid
        {
            public TerminalGround Ground;
            public SurfaceMesher Mesh;
            public float2 Origin;
        }

        readonly Dictionary<Entity, Floor> m_Floors = new Dictionary<Entity, Floor>();
        readonly Queue<Entity> m_Ask = new Queue<Entity>();
        readonly List<Entity> m_Gone = new List<Entity>();

        // The terminal being worked out: what it was when that began, the ground under it, and the copy of that while it is taken.
        readonly LatestJob<Laid> m_Job = new LatestJob<Laid>();
        Entity m_Working;
        ulong m_WorkingKey;
        PavingObstacles m_WorkingAround;
        GroundWatch m_WorkingGround;
        GroundSnapshot.Water m_WorkingWater;
        TerminalSite m_WorkingSite;
        GroundSnapshot m_Copy;

        /// <summary>What stands in the city, read once for a round of looks at the terminals; null before the first look of one and after the last.</summary>
        PavingObstacles m_Around;

        /// <summary>Terminals whose water is still to be compared, one a frame.</summary>
        readonly Queue<Entity> m_Wet = new Queue<Entity>();
        uint m_Water;

        /// <summary>A way was laid or taken up that <see cref="WaysVersion"/> does not tell of yet: it does once all terminals are done, for the whole map's trees are worked out again then.</summary>
        bool m_WaysChanged;

        bool Busy => m_Copy != null || m_Job.Pending;
        World m_World;
        TerrainMap m_Map;
        Transform m_Root;
        int m_Version;
        ulong m_City;
        uint m_Ground;
        float m_NextCity, m_NextGround, m_NextWater;

        static TerminalGroundView s_Current;

        /// <summary>Changes when a lorries' way was laid or taken up: no wild tree is drawn on one.</summary>
        public static int WaysVersion { get; private set; }

        /// <summary>Clears the ways of the wild trees drawn. The stands of wood themselves stay as they are: a way is only drawn.</summary>
        public static void ClearWays(GroundClearing into)
        {
            if (s_Current == null) return;
            foreach (Floor f in s_Current.m_Floors.Values)
            {
                foreach (List<float2> way in f.Ways)
                {
                    for (int i = 1; i < way.Count; i++) into.AddSegment(way[i - 1].x, way[i - 1].y, way[i].x, way[i].y, TerminalGround.WayWidth * 0.5f + 1f);
                }
            }
        }

        /// <summary>
        /// What a lorry beside the road at a place is lifted by: on the paving of a terminal's gate or dock by the road, or before
        /// it, as much as that lies over the ground; 0 elsewhere. <paramref name="half"/>: from its middle to its front.
        /// </summary>
        public static float LiftAt(float2 at, float2 half)
        {
            if (s_Current == null) return 0f;
            foreach (Floor f in s_Current.m_Floors.Values)
            {
                foreach (Rect2 r in f.Fronts)
                {
                    if (r.Contains(at) || r.Contains(at + half) || r.Contains(at - half)) return TerminalGround.Lift;
                }
            }

            return 0f;
        }

        void OnEnable() => s_Current = this;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                if (m_Job.Pending) m_Job.Stop();
                return;
            }

            EntityManager em = world.EntityManager;
            TerrainMap map = MapSession.Current;
            if (world != m_World || map != m_Map)
            {
                ClearAll();
                m_World = world;
                m_Map = map;
                m_Version = FreightQueries.Version - 1;
            }

            if (!Busy && m_Ask.Count == 0)
            {
                m_Around = null;
                TellOfWays();
            }

            if (m_Floors.Count == 0 && m_Ask.Count == 0 && !Busy && m_Version == FreightQueries.Version) return;
            if (RoadImport.Holding(em)) return;   // the streets are still coming: once, when they are all there
            float now = Time.unscaledTime;
            if (m_Version != FreightQueries.Version)
            {
                m_Version = FreightQueries.Version;
                AskAll(em, now);
            }
            else if (now >= m_NextCity)
            {
                m_NextCity = now + CityEvery;
                if (FreightQueries.PavingVersion(em) != m_City) AskAll(em, now);
            }

            uint ground = map?.DeltaRevision ?? 0u;
            if (ground != m_Ground && now >= m_NextGround)
            {
                m_Ground = ground;
                m_NextGround = now + GroundEvery;
                foreach (KeyValuePair<Entity, Floor> f in m_Floors)
                {
                    if (!f.Value.Ground.Moved(map)) continue;
                    f.Value.Key = 0;
                    if (!m_Ask.Contains(f.Key)) m_Ask.Enqueue(f.Key);
                }
            }

            if (m_Job.TryTake(out Laid laid, out Exception error)) Finish(em, map, laid, error);
            if (m_Copy != null) Copy();
            else if (!Busy && m_Ask.Count > 0) Look(em, m_Ask.Dequeue(), map);
            else if (!Busy && map != null) LookAtWater(map, now);
        }

        void TellOfWays()
        {
            if (!m_WaysChanged) return;
            m_WaysChanged = false;
            WaysVersion++;
        }

        /// <summary>
        /// Water of the game rises and falls without the ground changing (a reservoir that fills): every few seconds while it does,
        /// each terminal's is compared with what its way was laid by, one a frame, and only one with other places wet is worked out again.
        /// </summary>
        void LookAtWater(TerrainMap map, float now)
        {
            if (m_Wet.Count == 0)
            {
                if (map.WaterRevision == m_Water || now < m_NextWater) return;
                m_Water = map.WaterRevision;
                m_NextWater = now + WaterEvery;
                foreach (Entity e in m_Floors.Keys) m_Wet.Enqueue(e);
                return;
            }

            Entity terminal = m_Wet.Dequeue();
            if (!m_Floors.TryGetValue(terminal, out Floor floor) || floor.Water == null || floor.Water.IsStill(p => FreightQueries.IsClosed(map, p))) return;
            floor.Key = 0;
            m_Ask.Enqueue(terminal);
        }

        void AskAll(EntityManager em, float now)
        {
            m_City = FreightQueries.PavingVersion(em);
            m_NextCity = now + CityEvery;
            m_Ask.Clear();
            m_Around = null;
            var there = new HashSet<Entity>();
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                there.Add(e);
                m_Ask.Enqueue(e);
            }

            m_Gone.Clear();
            foreach (Entity e in m_Floors.Keys)
            {
                if (!there.Contains(e)) m_Gone.Add(e);
            }

            foreach (Entity e in m_Gone) Remove(e);
        }

        /// <summary>Looks at one terminal, and has its ground worked out anew when it is not as it was.</summary>
        void Look(EntityManager em, Entity terminal, TerrainMap map)
        {
            TerminalSite site = FreightQueries.PavingOf(em, terminal, Around(em));
            if (site == null)
            {
                Remove(terminal);
                return;
            }

            ulong key = site.Key() | 1UL;   // never the 0 of one whose ground moved
            if (m_Floors.TryGetValue(terminal, out Floor floor) && floor.Key == key) return;
            m_Working = terminal;
            m_WorkingKey = key;
            m_WorkingAround = m_Around;
            m_WorkingWater = null;
            m_WorkingGround = new GroundWatch();
            m_WorkingGround.Building(map);
            m_WorkingGround.Footprint.AddBox(site.Box.x, site.Box.y, site.Box.z, site.Box.w);
            m_WorkingSite = site;
            if (map != null) m_Copy = FreightQueries.GroundIn(map, site.Box);   // from the next frame on
            else Start();
        }

        /// <summary>Takes more of the copy of the ground, and hands all of it over when it is whole. Ground that moves meanwhile shows at the end (<see cref="Finish"/>).</summary>
        void Copy()
        {
            if (!m_Copy.Take(CopyMilliseconds)) return;
            m_WorkingSite.StandOn(m_Copy);
            m_WorkingWater = m_Copy.WaterThen;
            m_Copy = null;
            Start();
        }

        void Start()
        {
            TerminalSite site = m_WorkingSite;
            m_WorkingSite = null;   // the worker's alone from here on
            m_Job.Run(stop =>
            {
                TerminalGround ground = TerminalGround.Build(site, stop);
                // Near the terminal, on a whole metre: the pattern of its surfaces is measured from there.
                float2 origin = ground.Patches.Count > 0 ? math.round(ground.Patches[0].Ring[0]) : float2.zero;
                return new Laid { Ground = ground, Mesh = ground.Lay(origin), Origin = origin };
            });
        }

        /// <summary>Draws what the worker made, unless its terminal is gone or no longer as it was: then that is looked at again.</summary>
        void Finish(EntityManager em, TerrainMap map, Laid laid, Exception error)
        {
            Entity terminal = m_Working;
            if (!em.Exists(terminal))
            {
                Remove(terminal);
                return;
            }

            bool changed = m_WorkingGround.Moved(map), another = m_WorkingAround != m_Around;
            m_WorkingAround = null;   // a copy of the whole city: not kept longer than it is needed
            if (!changed && another)
            {
                // Another round began, for something in the city did: mostly nothing near the terminal.
                TerminalSite now = FreightQueries.PavingOf(em, terminal, Around(em));
                changed = now == null || (now.Key() | 1UL) != m_WorkingKey;
            }

            if (changed)
            {
                if (!m_Ask.Contains(terminal)) m_Ask.Enqueue(terminal);
                return;
            }

            if (error != null) Debug.LogException(error);   // and no second try until something changes
            if (!m_Floors.TryGetValue(terminal, out Floor floor)) m_Floors[terminal] = floor = Create();
            floor.Key = m_WorkingKey;
            floor.Ground = m_WorkingGround;
            floor.Water = m_WorkingWater;
            if (laid == null) return;
            floor.Object.transform.position = new Vector3(laid.Origin.x, 0f, laid.Origin.y);
            SurfaceMeshes.Fill(floor.Mesh, floor.Renderer, laid.Mesh);
            m_WaysChanged |= !TerminalGround.SameWays(floor.Ways, laid.Ground.Ways);
            floor.Ways.Clear();
            floor.Ways.AddRange(laid.Ground.Ways);
            floor.Fronts.Clear();
            floor.Fronts.AddRange(laid.Ground.Fronts);
            floor.Lod.RecalculateBounds();
        }

        PavingObstacles Around(EntityManager em) => m_Around ??= FreightQueries.ObstaclesOf(em);

        Floor Create()
        {
            if (m_Root == null)
            {
                m_Root = new GameObject("Terminal ground").transform;
                m_Root.SetParent(transform, false);
            }

            var go = new GameObject("Ground");
            go.transform.SetParent(m_Root, false);
            var mesh = new Mesh { name = "Terminal ground" };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // flat on the ground
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(LeastScreenHeight, new Renderer[] { renderer }) });
            return new Floor { Object = go, Mesh = mesh, Renderer = renderer, Lod = lod };
        }

        void Remove(Entity terminal)
        {
            if (!m_Floors.TryGetValue(terminal, out Floor floor)) return;
            m_WaysChanged |= floor.Ways.Count > 0;
            Destroy(floor.Mesh);
            Destroy(floor.Object);
            m_Floors.Remove(terminal);
        }

        void ClearAll()
        {
            m_Job.Stop();   // nothing runs on for a city that is closed
            m_Copy = null;
            m_WorkingSite = null;
            m_WorkingAround = m_Around = null;
            m_Wet.Clear();
            m_Gone.Clear();
            m_Gone.AddRange(m_Floors.Keys);
            foreach (Entity e in m_Gone) Remove(e);
            m_Ask.Clear();
        }

        void OnDestroy()
        {
            ClearAll();
            TellOfWays();
            if (s_Current == this) s_Current = null;
        }
    }
}
