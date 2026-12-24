using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Buildings
{
    /// <summary>
    /// Shows how well homes are looked after (issue #660, <see cref="HomeLevel"/>),
    /// each level adding to the one below: a hedge along the front garden from
    /// level 2, flowers at the windows from level 3, trees in the garden and
    /// balconies on blocks of flats from level 4, planted roof terraces on flat
    /// roofs at level 5. A building from a package's model keeps its own front
    /// and roof and gets only what stands on its plot, and so does one with an
    /// outline of its own shape. Built by square of the map near the camera,
    /// one square a frame, and again only when something in it changed. Reads
    /// the simulation, never writes it.
    /// </summary>
    public sealed class HomeImprovementsView : MonoBehaviour
    {
        const int Leaves = 0, Flowers = 1, Wood = 2, Stone = 3, Metal = 4, Buckets = 5;

        /// <summary>The squares' side, and how far from the camera they are drawn, metres.</summary>
        const float ChunkSize = 128f, Range = 500f;

        /// <summary>The most window boxes and balconies on one front: a tower's upper floors are too far to see them.</summary>
        const int MaxWindowBoxes = 24, MaxBalconies = 12;

        struct Item
        {
            public Building Building;
            public HomeLevel Level;

            /// <summary>Its front and roof are the generated ones, so things can be put on them.</summary>
            public bool Plain;
            public bool Solar;
        }

        sealed class Chunk
        {
            public readonly List<Item> Items = new List<Item>();
            public uint Stamp, BuiltStamp;
            public Mesh Mesh;
        }

        readonly Dictionary<int2, Chunk> m_Chunks = new Dictionary<int2, Chunk>();
        readonly List<int2> m_Gone = new List<int2>();
        readonly PropMesh m_Props = new PropMesh(Buckets);
        Material[] m_Materials;
        World m_World;
        TerrainMap m_Map;
        (uint buildings, uint standards) m_Read = (uint.MaxValue, uint.MaxValue);

        void Awake()
        {
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.24f, 0.40f, 0.18f)), // leaves
                CityMaterials.Lit(new Color(0.80f, 0.30f, 0.34f)), // flowers
                CityMaterials.Lit(new Color(0.42f, 0.32f, 0.24f)), // wood
                CityMaterials.Lit(new Color(0.78f, 0.77f, 0.74f)), // stone
                CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f), 0.4f), // railings
            };
        }

        void OnDestroy() => Clear();

        void Clear()
        {
            foreach (Chunk c in m_Chunks.Values)
            {
                if (c.Mesh != null) Destroy(c.Mesh);
            }

            m_Chunks.Clear();
            m_Read = (uint.MaxValue, uint.MaxValue);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            Camera camera = Camera.main;
            if (world == null || !world.IsCreated || camera == null) return;
            if (m_World != world || m_Map != MapSession.Current)
            {
                Clear();
                m_World = world;
                m_Map = MapSession.Current;
            }

            EntityManager em = world.EntityManager;
            var read = (BuildingPlacement.Version(em), HomeStandardSystem.Revision);
            if (read != m_Read)
            {
                m_Read = read;
                Read(em);
            }

            Vector3 eye = camera.transform.position;
            bool built = false;
            foreach (KeyValuePair<int2, Chunk> e in m_Chunks)
            {
                Chunk c = e.Value;
                float2 middle = ((float2)e.Key + 0.5f) * ChunkSize;
                float ground = c.Items.Count > 0 ? c.Items[0].Building.GroundLevel : 0f;
                float away = Vector3.Distance(eye, new Vector3(middle.x, ground, middle.y));
                if (away > Range + ChunkSize)
                {
                    if (c.Mesh != null) Destroy(c.Mesh);
                    c.Mesh = null;
                    continue;
                }

                if (!built && (c.Mesh == null || c.BuiltStamp != c.Stamp))
                {
                    built = true;
                    Build(c);
                }

                if (c.Mesh != null) PropMesh.Draw(c.Mesh, m_Materials);
            }
        }

        /// <summary>Sorts the improved buildings into the squares; a square whose buildings are as they were keeps its mesh.</summary>
        void Read(EntityManager em)
        {
            foreach (Chunk c in m_Chunks.Values)
            {
                c.Items.Clear();
                c.Stamp = 1;
            }

            using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<HomeStandard>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<HomeStandard> standards = query.ToComponentDataArray<HomeStandard>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (standards[i].State.Level < HomeLevel.Everyday || HomeSurroundings.Neglected(em, entities[i])) continue;
                Building b = buildings[i];
                var key = (int2)math.floor(b.Footprint.Centre / ChunkSize);
                if (!m_Chunks.TryGetValue(key, out Chunk chunk)) m_Chunks[key] = chunk = new Chunk { Stamp = 1 };
                var item = new Item
                {
                    Building = b,
                    Level = standards[i].State.Level,
                    Plain = b.AssetKey == 0 && !em.HasBuffer<FootprintPoint>(entities[i]),
                    Solar = em.HasComponent<RooftopPanels>(entities[i]),
                };
                chunk.Items.Add(item);
                chunk.Stamp = unchecked(chunk.Stamp * 31u + math.hash(b.Footprint.Centre) + (uint)item.Level * 7919u + math.asuint(b.GroundLevel)
                    + (item.Plain ? 1u : 0u) + (item.Solar ? 2u : 0u));
            }

            m_Gone.Clear();
            foreach (KeyValuePair<int2, Chunk> e in m_Chunks)
            {
                if (e.Value.Items.Count == 0) m_Gone.Add(e.Key);
            }

            foreach (int2 key in m_Gone)
            {
                if (m_Chunks[key].Mesh != null) Destroy(m_Chunks[key].Mesh);
                m_Chunks.Remove(key);
            }
        }

        void Build(Chunk c)
        {
            m_Props.Clear();
            foreach (Item item in c.Items) AddTo(m_Props, item.Building, item.Level, item.Plain, item.Solar, MapSession.GroundHeight);
            if (c.Mesh == null) c.Mesh = new Mesh { name = "Home improvements" };
            m_Props.Fill(c.Mesh);
            c.BuiltStamp = c.Stamp;
        }

        /// <summary>One building's props, by its level.</summary>
        internal static void AddTo(PropMesh props, in Building b, HomeLevel level, bool plain, bool solar, System.Func<float, float, float> ground)
        {
            Garden(props, b, level >= HomeLevel.Green, ground);
            if (!plain) return;
            if (level >= HomeLevel.Connected) Flowerboxes(props, b);
            if (level >= HomeLevel.Green && b.Floors >= 3) Balconies(props, b);
            if (level >= HomeLevel.Fine && b.Roof == RoofKind.Flat && !solar) Terrace(props, b);
        }

        /// <summary>A hedge along the plot's front with a gap at the door, and a tree in each front corner where the garden is deep enough.</summary>
        static void Garden(PropMesh props, in Building b, bool trees, System.Func<float, float, float> ground)
        {
            float yard = Yard(b);
            float half = b.Plot.HalfSize.x - 0.3f;
            // A shop's door, or a building straight on the pavement, has no front garden.
            if (yard < 1.5f || half < 1.5f || b.ShopsArea > 0f) return;
            float line = b.Plot.HalfSize.y - 0.4f;
            const float Piece = 1.5f, Gap = 1.2f;
            for (float x = Gap; x + Piece * 0.5f <= half; x += Piece)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float2 at = b.Plot.Point(new float2(side * (x + Piece * 0.5f), line));
                    props.Box(Leaves, new float3(at.x, ground(at.x, at.y) + 0.4f, at.y), b.Plot.Forward, new float3(Piece, 0.9f, 0.5f));
                }
            }

            if (!trees || yard < 3f || half < 3f) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float2 at = b.Plot.Point(new float2(side * (half - 1f), line - 1.2f));
                float y = ground(at.x, at.y);
                props.Box(Wood, new float3(at.x, y + 0.9f, at.y), b.Plot.Forward, new float3(0.15f, 1.9f, 0.15f));
                props.Crown(Leaves, new float3(at.x, y + 2.9f, at.y), 1.1f, 2.4f);
            }
        }

        /// <summary>How deep the front garden is: from the building's front to the plot's, metres.</summary>
        static float Yard(in Building b)
        {
            float2 front = b.Footprint.Point(new float2(0f, b.Footprint.HalfSize.y));
            return b.Plot.HalfSize.y - math.dot(front - b.Plot.Centre, b.Plot.Forward);
        }

        /// <summary>The floor level of a storey above the ground floor (1 and up), world height.</summary>
        static float FloorLevel(in Building b, int floor) => b.GroundLevel + b.GroundFloorHeight + (floor - 1) * b.UpperFloorHeight;

        /// <summary>Boxes of flowers under the front windows of the upper floors (or a house's only one).</summary>
        static void Flowerboxes(PropMesh props, in Building b)
        {
            int bays = math.max(1, (int)(b.Footprint.HalfSize.x * 2f / 3f));
            float step = b.Footprint.HalfSize.x * 2f / bays;
            int left = MaxWindowBoxes;
            int first = b.Floors > 1 || b.ShopsArea > 0f ? 1 : 0;
            for (int floor = first; floor < b.Floors && left > 0; floor++)
            {
                float level = floor == 0 ? b.GroundLevel : FloorLevel(b, floor);
                float sill = level + (floor == 0 ? b.GroundFloorHeight : b.UpperFloorHeight) * 0.3f;
                for (int i = 0; i < bays && left > 0; i++)
                {
                    // Every other window, floors taking turns.
                    if ((i + floor) % 2 != 0) continue;
                    float x = -b.Footprint.HalfSize.x + (i + 0.5f) * step;
                    if (floor == 0 && math.abs(x) < 1.2f) continue; // the front door
                    left--;
                    float2 at = b.Footprint.Point(new float2(x, b.Footprint.HalfSize.y + 0.16f));
                    props.Box(Wood, new float3(at.x, sill - 0.12f, at.y), b.Footprint.Forward, new float3(1.1f, 0.18f, 0.22f));
                    props.Box(Flowers, new float3(at.x, sill + 0.04f, at.y), b.Footprint.Forward, new float3(1f, 0.16f, 0.18f));
                }
            }
        }

        /// <summary>Balconies on the front of a block of flats: a slab and a railing, on the bays without flowers.</summary>
        static void Balconies(PropMesh props, in Building b)
        {
            int bays = math.max(1, (int)(b.Footprint.HalfSize.x * 2f / 3f));
            float step = b.Footprint.HalfSize.x * 2f / bays;
            const float Deep = 1.1f, Wide = 2f, Rail = 1f;
            int left = MaxBalconies;
            for (int floor = 1; floor < b.Floors && left > 0; floor++)
            {
                float y = FloorLevel(b, floor);
                for (int i = 0; i < bays && left > 0; i++)
                {
                    if ((i + floor) % 2 == 0 || step < Wide + 0.2f) continue;
                    left--;
                    float x = -b.Footprint.HalfSize.x + (i + 0.5f) * step, wall = b.Footprint.HalfSize.y;
                    float2 slab = b.Footprint.Point(new float2(x, wall + Deep * 0.5f));
                    float2 edge = b.Footprint.Point(new float2(x, wall + Deep - 0.03f));
                    props.Box(Stone, new float3(slab.x, y - 0.06f, slab.y), b.Footprint.Forward, new float3(Wide, 0.14f, Deep));
                    props.Box(Metal, new float3(edge.x, y + Rail, edge.y), b.Footprint.Forward, new float3(Wide, 0.05f, 0.05f));
                    for (int post = 0; post <= 6; post++)
                    {
                        float2 at = b.Footprint.Point(new float2(x + (post / 6f - 0.5f) * (Wide - 0.05f), wall + Deep - 0.03f));
                        props.Box(Metal, new float3(at.x, y + Rail * 0.5f, at.y), b.Footprint.Forward, new float3(0.03f, Rail, 0.03f));
                    }

                    for (int side = -1; side <= 1; side += 2)
                    {
                        float2 at = b.Footprint.Point(new float2(x + side * (Wide * 0.5f - 0.03f), wall + Deep * 0.5f));
                        props.Box(Metal, new float3(at.x, y + Rail, at.y), b.Footprint.Forward, new float3(0.05f, 0.05f, Deep));
                    }
                }
            }
        }

        /// <summary>A terrace on a flat roof: a wooden deck with planters round it and small trees in tubs.</summary>
        static void Terrace(PropMesh props, in Building b)
        {
            float2 half = math.min(b.Footprint.HalfSize * 0.55f, new float2(6f, 4f));
            if (math.cmin(half) < 1.5f) return;
            // A generated flat roof is a solid box up to the parapet's top: the deck lies on it.
            float y = b.GroundLevel + b.WallHeight + b.RoofHeight + 0.06f;
            float2 middle = b.Footprint.Centre;
            float2 forward = b.Footprint.Forward;
            props.Box(Wood, new float3(middle.x, y, middle.y), forward, new float3(half.x * 2f, 0.12f, half.y * 2f));
            for (int side = -1; side <= 1; side += 2)
            {
                float2 edge = b.Footprint.Point(new float2(0f, side * (half.y - 0.25f)));
                props.Box(Stone, new float3(edge.x, y + 0.3f, edge.y), forward, new float3(half.x * 2f, 0.5f, 0.5f));
                props.Box(Leaves, new float3(edge.x, y + 0.75f, edge.y), forward, new float3(half.x * 2f - 0.1f, 0.5f, 0.4f));
                float2 tub = b.Footprint.Point(new float2(side * (half.x - 0.5f), 0f));
                props.Box(Stone, new float3(tub.x, y + 0.35f, tub.y), forward, new float3(0.8f, 0.6f, 0.8f));
                props.Crown(Leaves, new float3(tub.x, y + 1.6f, tub.y), 0.8f, 1.9f);
            }
        }
    }
}
