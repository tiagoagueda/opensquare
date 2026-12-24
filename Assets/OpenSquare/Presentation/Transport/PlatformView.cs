using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the platforms drawn with the station tool (#1389, plan P3): each as a swept solid along its edge at its
    /// height (<see cref="PlatformSweep"/>), concrete with a light coping strip, instead of the 20 m model sections the
    /// old stations keep (<see cref="TransportView"/>; their legacy platforms are not drawn here). Where the deck stands
    /// a metre or more above the ground (beside a viaduct or a maglev's guideway in the air) concrete columns carry it,
    /// as the old stations' raised platforms have; a platform whose offer widened a viaduct's deck (#1398) stands on a
    /// slab as deep as the viaduct's deck, so the deck reads as widened. Beside a maglev the platform stands at the cars' floor. It also gives
    /// <see cref="TransportView"/> the middle of every 20 m of drawn platform, where trains open their doors (#1192) and
    /// third rail keeps away (#1177). Built again only when a platform, the track or the ground under them changes.
    /// </summary>
    public sealed class PlatformView : MonoBehaviour
    {
        /// <summary>How deep the sides reach below the deck's top, besides its height: down below the rails.</summary>
        const float BelowRails = 0.3f;

        /// <summary>The top of a platform whose height is its vehicle's floor (monorail, tube, funicular) and none is known, m above the rails.</summary>
        const float VehicleFloorTop = 1.0f;

        /// <summary>The top of a platform of height 0 ("its kind's") on ordinary track, m.</summary>
        const float DefaultTop = 0.55f;

        /// <summary>Columns under a raised deck, every this many metres, and the least clear height that gets them, m.</summary>
        const float ColumnSpacing = 10f, ColumnFrom = 1f;

        static readonly Color ConcreteColor = new(0.70f, 0.69f, 0.66f), CopingColor = new(0.86f, 0.85f, 0.80f), ColumnColor = new(0.66f, 0.66f, 0.64f);

        readonly PlatformSweep m_Sweep = new PlatformSweep(2);
        readonly List<Matrix4x4> m_Columns = new();
        readonly List<float3> m_Edge = new(), m_Back = new();
        readonly List<Vector3> m_Vertices = new(), m_Normals = new();
        Mesh m_Mesh, m_Cube;
        Material[] m_Materials;
        ulong m_Built = ulong.MaxValue;

        /// <summary>The ground the walls and columns reach down to (#1538): laid again when it moves.</summary>
        readonly GroundWatch m_Ground = new();

        static readonly List<(float x, float z)> s_Middles = new();

        /// <summary>The middle of every 20 m of drawn platform on the ground plane (as <see cref="TransportView.PlatformMiddles"/>).</summary>
        public static IReadOnlyList<(float x, float z)> Middles => s_Middles;

        /// <summary>Counts up each time the drawn platforms are laid again.</summary>
        public static int Version { get; private set; }

        void Awake()
        {
            m_Mesh = new Mesh { name = "Drawn platforms", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            m_Materials = new[] { CityMaterials.Lit(ConcreteColor), CityMaterials.Lit(CopingColor) };
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            ulong signature = Signature(em);
            if (signature != m_Built || m_Ground.Moved(MapSession.Current))
            {
                m_Built = signature;
                using (m_Ground.Watching(MapSession.Current)) Lay(em);
            }

            if (m_Mesh.vertexCount > 0)
            {
                for (int i = 0; i < m_Materials.Length; i++) Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Mesh, i, Matrix4x4.identity);
            }

            if (m_Columns.Count > 0 && m_Cube != null)
            {
                var parameters = new RenderParams(CityMaterials.Lit(ColumnColor));
                foreach (Matrix4x4 m in m_Columns) Graphics.RenderMesh(parameters, m_Cube, 0, m);
            }
        }

        /// <summary>What the drawn platforms look like now, as one number: the track's version, the map and every platform's shape.</summary>
        static ulong Signature(EntityManager em)
        {
            ulong h = 1469598103934665603UL;
            void Mix(ulong v) => h = (h ^ v) * 1099511628211UL;
            Mix(Simulation.Roads.RoadNetworkEditor.GetVersion(em));
            Mix((ulong)(MapSession.Current?.GetHashCode() ?? 0));
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>());
            using NativeArray<Platform> all = q.ToComponentDataArray<Platform>(Allocator.Temp);
            Mix((ulong)all.Length);
            using EntityQuery carried = em.CreateEntityQuery(ComponentType.ReadOnly<PlatformStructure>());   // #1398
            using NativeArray<PlatformStructure> carriers = carried.ToComponentDataArray<PlatformStructure>(Allocator.Temp);
            foreach (PlatformStructure c in carriers) Mix((ulong)c.Carrier + 1);
            foreach (Platform p in all)
            {
                Mix((ulong)p.Segment.Index << 32 | (uint)p.Segment.Version);
                Mix(math.asuint(p.From));
                Mix(math.asuint(p.To));
                Mix(math.asuint(p.Width));
                Mix(math.asuint(p.EndWidth));
                Mix((ulong)p.HeightMm << 8 | (byte)p.Side | (ulong)p.Flags << 32);
            }

            return h;
        }

        /// <summary>How far a platform's sides reach below the rails, m: as deep as the deck beside a viaduct (#1398), just below the rails elsewhere.</summary>
        public static float Below(PlatformCarrier? carrier) => carrier == PlatformCarrier.Viaduct ? math.max(BelowRails, RoadEngineering.DeckDepth) : BelowRails;

        void Lay(EntityManager em)
        {
            m_Sweep.Clear();
            m_Columns.Clear();
            s_Middles.Clear();
            foreach (Entity e in StationQueries.Platforms(em))
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Legacy || p.Segment == Entity.Null || !em.Exists(p.Segment)) continue;
                Bezier3 curve;
                CrossSection section = null;
                float edge;
                if (MonorailStations.IsBeam(em, p.Segment))
                {
                    // #1400: beside a monorail station's beam; the platforms it was built with are its model's.
                    if (MonorailStations.IsBuiltWithStation(em, e)) continue;
                    StationQueries.CurveOf(em, p.Segment, p.Side, out curve, out edge);
                }
                else
                {
                    if (!em.HasComponent<RoadSegment>(p.Segment)) continue;
                    curve = em.GetComponentData<RoadSegment>(p.Segment).Curve;
                    section = SegmentCrossSection.Read(em, p.Segment);
                    edge = PlatformGeometry.EdgeOffset(section, p.Side);
                    if (float.IsNaN(edge)) continue;
                }

                float top = Top(p, section);
                var arc = new ArcLength(curve);
                PlatformGeometry.Lines(curve, arc, p.From, p.To, p.Side, edge, p.Width, p.EndWidth, top, m_Edge, m_Back, null);
                // #1398: beside a viaduct the widened deck under it, as deep as the viaduct's.
                PlatformCarrier? carrier = PlatformSites.CarrierOf(em, e);
                float below = Below(carrier);
                m_Sweep.Add(m_Edge, m_Back, top + below);
                // #1538: beside track on the ground the sides go down to it, as a retaining wall on an embankment; columns are a structure's.
                bool filled = section != null && (carrier == PlatformCarrier.Ground || carrier == PlatformCarrier.Cutting) && MapSession.HasMap;
                if (filled) m_Sweep.AddFooting(m_Edge, m_Back, top + below, at => MapSession.GroundHeight(at.x, at.z));
                else AddColumns(curve, arc, p, edge, top, below);
                AddMiddles(curve, arc, p, edge);
            }

            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (float3 v in m_Sweep.Vertices) m_Vertices.Add(v);
            foreach (float3 n in m_Sweep.Normals) m_Normals.Add(n);
            m_Mesh.Clear();
            m_Mesh.SetVertices(m_Vertices);
            m_Mesh.SetNormals(m_Normals);
            m_Mesh.subMeshCount = m_Sweep.Buckets;
            for (int i = 0; i < m_Sweep.Buckets; i++) m_Mesh.SetTriangles(m_Sweep.Triangles[i], i, false);
            m_Mesh.RecalculateBounds();
            Version++;
        }

        /// <summary>
        /// The deck's top above the track's line, m: its height, else its kind's look (beside a maglev the cars' floor,
        /// #1178; a kind whose height is the vehicle's floor a metre; otherwise an ordinary platform's 0.55 m).
        /// </summary>
        public static float Top(in Platform p, CrossSection section) => Top(p.HeightMm, p.Kind, section);

        /// <summary>As <see cref="Top(in Platform, CrossSection)"/>, for a platform of a kind and height not built yet (the tool's preview).</summary>
        public static float Top(int heightMm, PlatformKind kind, CrossSection section)
        {
            if (heightMm > 0) return heightMm / 1000f;
            if (section != null && Roads.RoadMeshBuilder.IsMaglevGuideway(section)) return MaglevGuideway.CarFloorHeight;
            return PlatformRules.Current.Kind(kind).HeightsFromVehicle ? VehicleFloorTop : DefaultTop;
        }

        /// <summary>Columns under the deck's middle line every <see cref="ColumnSpacing"/> m where its underside is <see cref="ColumnFrom"/> m or more above the ground.</summary>
        void AddColumns(in Bezier3 curve, ArcLength arc, in Platform p, float edge, float top, float below = BelowRails)
        {
            if (!MapSession.HasMap) return;
            int count = math.max(1, (int)math.floor(p.Length / ColumnSpacing));
            float s = p.Side < 0 ? -1f : 1f;
            for (int i = 0; i < count; i++)
            {
                float along = p.From + (i + 0.5f) * p.Length / count;
                float t = arc.TAt(along);
                float w = PlatformGeometry.WidthAt(along, p.From, p.To, p.Width, p.EndWidth);
                float3 at = PlatformGeometry.Beside(curve, t, s * (edge + w * 0.5f));
                float bottom = at.y - below; // the sides' lowest point: the track's line less the margin (the deck's depth beside a viaduct)
                float ground = MapSession.GroundHeight(at.x, at.z);
                if (bottom - ground < ColumnFrom) continue;
                float3 dir = curve.Derivative(t);
                Quaternion turn = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z).normalized, Vector3.up);
                m_Columns.Add(Matrix4x4.TRS(new Vector3(at.x, (ground + bottom) * 0.5f, at.z), turn, new Vector3(math.min(2.4f, w * 0.6f), bottom - ground + 0.3f, 0.8f)));
            }
        }

        /// <summary>A point every 20 m along the deck's middle line, for the doors and the third rail (as the old stations' sections).</summary>
        static void AddMiddles(in Bezier3 curve, ArcLength arc, in Platform p, float edge)
        {
            float section = (float)Core.Transport.StationPlatforms.SectionMetres;
            int count = math.max(1, (int)math.round(p.Length / section));
            float s = p.Side < 0 ? -1f : 1f;
            for (int i = 0; i < count; i++)
            {
                float along = p.From + (i + 0.5f) * p.Length / count;
                float3 at = PlatformGeometry.Beside(curve, arc.TAt(along), s * (edge + p.Width * 0.5f));
                s_Middles.Add((at.x, at.z));
            }
        }
    }
}
