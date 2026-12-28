using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Presentation.Sky
{
    /// <summary>
    /// The festive lights (issue #785): in the periods of the region's calendar
    /// (<see cref="FestiveLighting.Now"/>), motifs hang on the lamp columns
    /// (<see cref="StreetLampPresenter.Columns"/>) of shopping streets and of the
    /// streets round the town squares, and strings of lights, lanterns or bunting
    /// span those streets between them. The models are the calendar's, drawn
    /// instanced from map chunks; their <c>light_*</c> materials glow after dusk
    /// with the street lamps. Only looks: reads the city, never writes it, and
    /// works nothing out outside a period.
    /// </summary>
    public sealed class FestiveLightPresenter : MonoBehaviour
    {
        /// <summary>Farther than this from the camera they are not drawn, metres: as the lamp columns (issue #1124).</summary>
        const float DetailDistance = StreetLampPresenter.DetailDistance;

        /// <summary>From the street's edge to where the zone beside it is read, metres: inside its first plots.</summary>
        const float BesideStreet = 10f;

        /// <summary>How often it looks for changes, seconds.</summary>
        const float LookEvery = 1f;

        /// <summary>One model and where each of it hangs.</summary>
        sealed class Batch
        {
            public readonly List<Matrix4x4> Places = new List<Matrix4x4>();
            public readonly List<ChunkedInstances> Parts = new List<ChunkedInstances>();
            public AssetModel Model;
        }

        readonly Dictionary<string, Batch> m_Batches = new Dictionary<string, Batch>();
        readonly Dictionary<Entity, bool> m_Decorated = new Dictionary<Entity, bool>();
        readonly List<float2> m_Squares = new List<float2>();
        readonly List<Matrix4x4> m_Scratch = new List<Matrix4x4>();
        StreetLampPresenter m_Lamps;
        float m_NextLook;
        (FestivePeriod period, int lamps, uint services, uint zoning, World world, int catalog) m_Built;

        /// <summary>The period whose lights hang now; null for none.</summary>
        public FestivePeriod Hanging => m_Built.period;

        /// <summary>How many motifs and strings hang (for the console and tests).</summary>
        public int Count
        {
            get
            {
                int n = 0;
                foreach (Batch b in m_Batches.Values) n += b.Places.Count;
                return n;
            }
        }

        void LateUpdate()
        {
            if (Time.unscaledTime >= m_NextLook)
            {
                m_NextLook = Time.unscaledTime + LookEvery;
                Look();
            }

            foreach (KeyValuePair<string, Batch> kv in m_Batches) Draw(kv.Key, kv.Value);
        }

        void Look()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            TerrainMap map = MapSession.Current;
            FestivePeriod period = null;
            if (world != null && world.IsCreated && map != null && AssetCatalog.Current != null)
            {
                using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                if (q.TryGetSingleton(out SimClock clock)) period = FestiveLighting.Now((int)clock.DayNumber, CityEventSystem.Southern);
            }

            if (m_Lamps == null) m_Lamps = FindAnyObjectByType<StreetLampPresenter>();
            if (period == null || m_Lamps == null)
            {
                if (m_Built.period != null) m_Batches.Clear();
                m_Built = default;
                return;
            }

            EntityManager em = world.EntityManager;
            var now = (period, m_Lamps.ColumnsVersion, ServiceBuildings.Version(em), map.Zoning.Revision, world, AssetCatalog.Generation);
            if (now.Equals(m_Built)) return;
            m_Built = now;
            Hang(em, map, period);
        }

        void Hang(EntityManager em, TerrainMap map, FestivePeriod period)
        {
            m_Batches.Clear();
            m_Decorated.Clear();
            m_Squares.Clear();
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                if (Core.Services.ServiceRegistry.Current.Find(b.TypeKey)?.Holds == EventPlaces.Square) m_Squares.Add(b.Position);
            }

            // A motif on every column of a decorated street, facing along it.
            IReadOnlyList<Matrix4x4> columns = m_Lamps.Columns;
            IReadOnlyList<(Entity road, int along)> sites = m_Lamps.ColumnSites;
            for (int i = 0; i < columns.Count && i < sites.Count; i++)
            {
                (Entity road, int along) = sites[i];
                if (!Decorated(em, map, road)) continue;
                string motif = FestiveLighting.MotifAt(period.Motifs, (int)(Simulation.Roads.RoadNetworkEditor.OrderKey(em, road) % 1000), along);
                if (motif.Length > 0) Batched(motif).Places.Add(columns[i] * Matrix4x4.Translate(new Vector3(0f, FestiveLighting.MotifHeight, FestiveLighting.MotifDepth * 0.5f)));
            }

            if (period.Strings.Length == 0) return;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> roads = q.ToEntityArray(Allocator.Temp);
            foreach (Entity road in roads)
            {
                if (Decorated(em, map, road)) HangStrings(em, road, period.Strings);
            }
        }

        Batch Batched(string model)
        {
            if (!m_Batches.TryGetValue(model, out Batch batch)) m_Batches[model] = batch = new Batch();
            return batch;
        }

        /// <summary>Strings over a street, every <see cref="FestiveLighting.StringSpacing"/> metres, between its lamps.</summary>
        void HangStrings(EntityManager em, Entity road, string prefix)
        {
            RoadSegment segment = em.GetComponentData<RoadSegment>(road);
            if (segment.Vertical.Tunnels()) return;
            CrossSection section = SegmentCrossSection.Read(em, road);
            if (section.Overhead != OverheadWires.None) return; // the contact wires have the room
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type.IsTrack()) return;
            }

            float2 edges = section.CarriagewayEdges();
            int span = FestiveLighting.SpanFor(2f * math.max(math.abs(edges.x), math.abs(edges.y)), section.TotalWidth);
            if (span == 0) return;
            Batch batch = Batched(FestiveLighting.StringModel(prefix, span));
            Bezier3 curve = segment.TrimmedCurve;
            // The lamps stand in the middle of each half spacing (StreetLampPresenter.AddLamps): a string hangs at every other boundary.
            int halves = Mathf.FloorToInt(curve.Length() / (FestiveLighting.StringSpacing * 0.5f));
            for (int i = 1; i < halves; i += 2)
            {
                float t = i / (float)halves;
                float3 at = curve.Position(t), along = curve.Direction(t);
                bool onDeck = KeptBridges.OnStructure(em, road, segment, segment.StartT + t * (segment.EndT - segment.StartT), MapSession.GroundHeight(at.x, at.z));
                if (onDeck) continue;
                float3 post = Bezier3.RightOf(along) * (span * 0.5f);
                // Level across the street: on a cross slope its foot on the higher side is in the ground.
                float ground = math.min(MapSession.GroundHeight(at.x + post.x, at.z + post.z), MapSession.GroundHeight(at.x - post.x, at.z - post.z));
                batch.Places.Add(Matrix4x4.TRS(new Vector3(at.x, ground, at.z), Quaternion.LookRotation(new Vector3(along.x, 0f, along.z), Vector3.up), Vector3.one));
            }
        }

        /// <summary>Whether a road is decorated: a town's street with shops along it, or by a square. Worked out once each time the lights are hung.</summary>
        bool Decorated(EntityManager em, TerrainMap map, Entity road)
        {
            if (m_Decorated.TryGetValue(road, out bool known)) return known;
            return m_Decorated[road] = Decorate(em, map, road);
        }

        bool Decorate(EntityManager em, TerrainMap map, Entity road)
        {
            if (!em.Exists(road) || !em.HasComponent<RoadSegment>(road)) return false;
            CrossSection section = SegmentCrossSection.Read(em, road);
            if (!section.Lit || section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk || section.Class == RoadClass.Rural) return false;
            RoadSegment segment = em.GetComponentData<RoadSegment>(road);
            int shops = 0;
            for (int i = 0; i < 3; i++)
            {
                float t = 0.25f + 0.25f * i;
                float3 at = segment.Curve.Position(t);
                foreach (float2 square in m_Squares)
                {
                    if (math.distance(at.xz, square) <= FestiveLighting.SquareReach) return true;
                }

                float2 beside = Bezier3.RightOf(segment.Curve.Direction(t)).xz * (section.HalfWidth + BesideStreet);
                if (FestiveLighting.IsShopping(ZoningMap.ZoneAt(map, at.xz + beside)?.Group)) shops++;
                if (FestiveLighting.IsShopping(ZoningMap.ZoneAt(map, at.xz - beside)?.Group)) shops++;
            }

            return shops >= 2;
        }

        void Draw(string id, Batch batch)
        {
            if (batch.Places.Count == 0 || !AssetModels.TryGet(id, out AssetModel model)) return;
            if (model != batch.Model)
            {
                batch.Model = model;
                batch.Parts.Clear();
                foreach (AssetModel.Part part in model.Parts)
                {
                    m_Scratch.Clear();
                    foreach (Matrix4x4 place in batch.Places) m_Scratch.Add(place * part.Local);
                    var chunks = new ChunkedInstances();
                    chunks.Set(part.Mesh, m_Scratch);
                    batch.Parts.Add(chunks);
                }
            }

            for (int i = 0; i < model.Parts.Count && i < batch.Parts.Count; i++)
            {
                AssetModel.Part part = model.Parts[i];
                if (part.Mesh == null || part.Material == null) continue;
                batch.Parts[i].Draw(new RenderParams(part.Material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, part.Mesh, part.SubMesh, DetailDistance);
            }
        }
    }
}
