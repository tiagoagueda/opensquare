using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using NVector3 = System.Numerics.Vector3;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The wires over streets that carry them (<see cref="CrossSection.Overhead"/>):
    /// tram contact wires over each tram track and twin trolleybus wires over
    /// the kerbside lane each way, hung from span wires between pairs of masts
    /// on the pavements. A street with tram wires only hangs them from tram
    /// poles where those reach: a centre pole on a reservation between two
    /// tracks, otherwise a side pole at the kerb for each track, its bracket
    /// arm stretched or shortened a little to the track (span wires where the
    /// track lies too far from either kerb for a bracket). The wires sag a little between masts, and where the
    /// street rises between two mast pairs so far that a wire would come
    /// nearer than <see cref="OverheadSpans.TractionClearance"/> to the
    /// carriageway, another pair is put up where it comes closest. Display
    /// only; rebuilt when the roads, the lanes or the ground change.
    /// <para>
    /// Every contact wire follows the track or lane below it (#1135): through
    /// a bend at a junction along the turn the track takes, and on any curve
    /// with pull-offs wherever a straight wire would stray from the track
    /// further than the pantograph's sweep (<see cref="ContactWireLine"/>);
    /// a pull-off in a junction hangs from a pole on the outside of the bend
    /// or at the junction's corners. Through a junction of tram or railway
    /// track a wire hangs over every way the track goes (#1136, #1149), with
    /// frogs, crossings and neutral sections. The zigzag alternates at every
    /// support of a whole line and is drawn larger than life, with a
    /// registration arm at each support (#1143).
    /// </para>
    /// </summary>
    public sealed partial class OverheadWirePresenter : MonoBehaviour
    {
        /// <summary>Usual distance between mast pairs along a street, metres.</summary>
        public const float MastSpacing = 30f;

        /// <summary>
        /// Usual distance between a railway's masts, metres (#989): real lines
        /// span 50 to 65 m, so the contact wire's zigzag sweeps across at that
        /// pace, not a street's. Shortened, down to <see cref="MastSpacing"/>,
        /// along a line whose curves would carry the wire more than
        /// <see cref="RailMaxSweep"/> off the track between two masts.
        /// </summary>
        public const float RailMastSpacing = 55f;

        /// <summary>How far a railway's curve may bend away from the straight wire between two masts, metres.</summary>
        public const float RailMaxSweep = 0.4f;

        /// <summary>Heights above the carriageway, metres: tram contact wire, trolleybus wires, the span wire across, the masts.</summary>
        public const float TramWireHeight = 6.0f, TrolleyWireHeight = 5.8f, SpanWireHeight = 7.0f, MastHeight = 8.5f;

        /// <summary>
        /// How far a tram contact wire is pulled to either side of the track's
        /// centre at each mast, alternately, metres: the zigzag (stagger) that
        /// sweeps the wire across the pantograph's carbon strip so it wears
        /// evenly. Trolleybus wires run straight: their shoes slide along them.
        /// </summary>
        public const float TramStagger = 0.2f;

        /// <summary>Railway catenary: contact wire and messenger above the rail, and the contact wire's zigzag either side, metres.</summary>
        public const float RailContactHeight = 5.5f, RailMessengerHeight = 6.7f, RailStagger = 0.3f;

        /// <summary>Half the gap between the two trolleybus wires (positive and negative feed), metres.</summary>
        public const float TrolleyWireHalfGap = 0.3f;

        /// <summary>How far outside the kerb a mast stands, metres.</summary>
        const float MastFromKerb = 0.6f;

        /// <summary>
        /// The mast model (core.europe-catenary): its +Z faces the street, the
        /// mast stands 0.125 m behind the model's origin and the span wire's
        /// eye is 0.6 m in front of the mast at <see cref="SpanWireHeight"/>.
        /// Plain boxes when the pack is missing. Trolleybus streets, and tram
        /// streets whose track no tram pole reaches.
        /// </summary>
        const string MastModel = "core.europe-catenary/trolleybus-span-pole";

        /// <summary>
        /// The tram poles (core.europe-catenary). The side pole stands
        /// <see cref="SidePoleBehindOrigin"/> behind its model's origin with its
        /// bracket arm along +Z, the contact wire <see cref="SideReach"/> out from
        /// the pole; the centre pole stands on its origin, its two arms along
        /// ±Z holding the wires <see cref="CentreArm"/> either side.
        /// </summary>
        const string TramSidePoleModel = "core.europe-catenary/tram-side-pole", TramCentrePoleModel = "core.europe-catenary/tram-centre-pole";
        const float SidePoleBehindOrigin = 1.975f, SideReach = 4.0f, CentreArm = 1.6f;

        /// <summary>How much a tram pole's arms may be stretched or shortened along their length to reach the track.</summary>
        const float SideStretchMin = 0.6f, SideStretchMax = 1.6f, CentreStretchMin = 0.75f, CentreStretchMax = 1.5f;

        /// <summary>
        /// A railway's masts: an H-beam beside each track, its cantilever
        /// reaching <see cref="CantileverReach"/> over to the wires; the mast
        /// stands <see cref="CantileverMastBehindOrigin"/> behind the model's origin.
        /// </summary>
        const string RailMastModel = "core.europe-catenary/rail-cantilever-mast";
        const float CantileverReach = 3f, CantileverMastBehindOrigin = 1.45f;
        const float MastBehindOrigin = 0.125f, EyeBeforeMast = 0.6f;

        /// <summary>
        /// Supports shared by several tracks (#436, attachment points in
        /// Tools/assets/europe_catenary.py): a twin cantilever mast between two
        /// tracks <see cref="TwinSpacing"/> apart, portals over two tracks that
        /// far apart and over four (<see cref="Portal4Spread"/> between the outer
        /// ones), each stretched across to the tracks it stands over.
        /// </summary>
        const string TwinMastModel = "core.europe-catenary/rail-twin-cantilever-mast";
        const string Portal2Model = "core.europe-catenary/rail-portal-2-track", Portal4Model = "core.europe-catenary/rail-portal-4-track";
        const float TwinSpacing = 4.5f, Portal4Spread = 13.5f;
        const float TwinStretchMin = 0.8f, TwinStretchMax = 1.5f, PortalStretchMin = 0.6f, PortalStretchMax = 2.2f;

        /// <summary>
        /// The mast where a wire section ends (#436): every
        /// <see cref="TensionLength"/> metres along a line and at the line's
        /// ends and junctions, beside each track like a cantilever mast, the
        /// mast <see cref="TensionMastBeforeOrigin"/> in front of the model's origin.
        /// </summary>
        const string TensionMastModel = "core.europe-catenary/rail-tension-mast";
        public const float TensionLength = 1400f;
        const float TensionMastBeforeOrigin = 0.975f;

        /// <summary>
        /// A trolleybus street with one wire pair, along one side (#436): bracket
        /// poles at that kerb, their arm reaching <see cref="BracketReach"/> to
        /// the middle of the pair, the pole <see cref="BracketPoleBehindOrigin"/> behind the model's origin.
        /// </summary>
        const string BracketPoleModel = "core.europe-catenary/trolleybus-bracket-pole";
        const float BracketReach = 4.5f, BracketPoleBehindOrigin = 2.275f, BracketStretchMin = 0.6f, BracketStretchMax = 1.6f;

        /// <summary>
        /// Lisbon-style fixings (#1264; attachment points in Tools/assets/europe_catenary.py).
        /// Where a street with tram wires has a pavement too narrow for a pole
        /// (<see cref="OpenSquare.Core.Rail.TramWireAnchors"/>), its span wires and
        /// pull-off wires are fixed to the building's front by a rosette at span-wire
        /// height, its wall face <see cref="RosetteWallBehindOrigin"/> behind the
        /// model's origin and its eye <see cref="RosetteEyeBeforeOrigin"/> in front,
        /// +Z out to the street. Where a pull-off wire holds a tram's contact wire
        /// round a curve, a pull-off fitting clamps the wire, its clamp
        /// <see cref="PullOffClampBehindOrigin"/> behind the origin, pulled along +Z.
        /// Both are drawn about their fixing, not the ground.
        /// </summary>
        const string WallRosetteModel = "core.europe-catenary/tram-wall-rosette", CurvePullOffModel = "core.europe-catenary/tram-curve-pull-off";
        const float RosetteWallBehindOrigin = 0.29f, RosetteEyeBeforeOrigin = 0.31f, PullOffClampBehindOrigin = 0.367f;

        const int Wire = 0, Mast = 1, Buckets = 2;
        const int WirePieces = 4;
        const int MaxAddedMasts = 16;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        Mesh m_Mesh;
        Material m_WireMaterial;
        Material m_MastMaterial;
        uint m_BuiltVersion = uint.MaxValue;
        int m_BuiltOpenings; // the movable spans that were open (#1765)
        readonly GroundWatch m_Ground = new GroundWatch();
        int m_BuiltCatalog = -1;
        uint m_MastKey;
        uint m_RailMastKey;
        uint m_TramSideKey, m_TramCentreKey;
        uint m_TwinKey, m_Portal2Key, m_Portal4Key, m_TensionKey, m_BracketKey;
        uint m_RosetteKey, m_PullOffKey;
        readonly List<(uint key, Matrix4x4 world)> m_TramPoles = new List<(uint, Matrix4x4)>();
        readonly List<(Vector3 position, float yaw)> m_Masts = new List<(Vector3, float)>();
        readonly List<(uint key, Vector3 position, float yaw)> m_RailMasts = new List<(uint, Vector3, float)>();

        /// <summary>The railway mast models of each family (#967), by family and part: the family's own, or the original set's where its pack lacks it.</summary>
        readonly uint[,] m_FamilyKeys = new uint[5, 5];

        /// <summary>The family whose masts the railway now being drawn hangs from (#967).</summary>
        OpenSquare.Core.Rail.CatenaryFamily m_Family;

        /// <summary>Railway portals, twin and tension masts and trolleybus bracket poles (#436).</summary>
        readonly List<(uint key, Matrix4x4 world)> m_Placed = new List<(uint, Matrix4x4)>();

        /// <summary>Every mast, pole and portal as models, cached until the wires are rebuilt (#555).</summary>
        readonly ModelSet m_Supports = new ModelSet();

        /// <summary>How many railway segments with catenary meet at each node: 2 where a line runs on, anything else an end or a junction.</summary>
        readonly Dictionary<Entity, int> m_CatenaryDegree = new Dictionary<Entity, int>();

        /// <summary>Nodes a line of wires runs straight on through (#837): no support and no trolleybus junction wiring of their own.</summary>
        readonly HashSet<Entity> m_Through = new HashSet<Entity>();

        /// <summary>The lane network the junction wires were strung from (#1136, #1149): they follow its track turns, so a new one rebuilds them.</summary>
        LaneNetwork m_BuiltLanes;

        /// <summary>Waits for the lanes to follow a road edit before the wires are strung again (issue #1124).</summary>
        readonly LaneLag m_LaneLag = new LaneLag();

        /// <summary>Where a pole may stand at each node: beyond the carriageway (or beside the outer track) at both corners of every arm's mouth.</summary>
        readonly Dictionary<Entity, List<float3>> m_Corners = new Dictionary<Entity, List<float3>>();

        /// <summary>Nodes where a railway with overhead wires crosses a street or path on the level (#1141): no railway mast stands there, in the road or on its pavement, so the wires span the crossing.</summary>
        readonly HashSet<Entity> m_LevelCrossings = new HashSet<Entity>();

        /// <summary>The streets and paths over each level crossing (<see cref="m_LevelCrossings"/>), their whole width: the railway's masts stand clear of them.</summary>
        readonly Dictionary<Entity, List<ContactWireLine.Road>> m_CrossingRoads = new Dictionary<Entity, List<ContactWireLine.Road>>();

        /// <summary>Corners of a node on a pavement too narrow for a pole, by node and corner (#1264): the corner is on the building's front and takes a wall rosette.</summary>
        readonly HashSet<(Entity node, int corner)> m_WallCorners = new HashSet<(Entity, int)>();

        /// <summary>The buildings' fronts along the streets whose wires want a wall (#1281), as they stood when the wires were strung.</summary>
        BuildingFronts m_Fronts = new BuildingFronts();

        /// <summary>The box round those streets, and every place asked for a front, with how far off it stands (infinite for none).</summary>
        float4 m_FrontBounds;
        readonly List<(float2 edge, float2 outward, float height, float distance)> m_WallAsks = new List<(float2, float2, float, float)>();

        /// <summary>The buildings the fronts were read from; whether one that wires hang from has gone or come since; when to look again.</summary>
        (uint, uint) m_FrontsVersion;
        bool m_FrontsMoved;
        float m_NextFrontCheck;

        /// <summary>Seconds between two looks at the buildings: a growing city changes them all the time.</summary>
        const float FrontCheckSeconds = 1f;

        /// <summary>Corner poles put up so far, by node and corner, with the eye their pull-off wires start from.</summary>
        readonly Dictionary<(Entity node, int corner), float3> m_CornerPoles = new Dictionary<(Entity, int), float3>();

        /// <summary>Every support's foot, by metre cell: a corner pole where a mast already stands uses that mast.</summary>
        readonly HashSet<long> m_Feet = new HashSet<long>();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Overhead wires" };
            m_Mesh.MarkDynamic();
            m_WireMaterial = CityMaterials.Lit(new Color(0.16f, 0.16f, 0.17f));
            m_MastMaterial = CityMaterials.Lit(new Color(0.42f, 0.45f, 0.46f));
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Wires);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = RoadNetworkEditor.GetVersion(em);
            TerrainMap map = MapSession.Current;
            // The junction wires follow the lanes' track turns, which lag a road edit by a tick.
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            // A road edit builds once, when its lanes have followed it, not again a tick later (issue #1124).
            bool build = m_LaneLag.ShouldBuild(version != m_BuiltVersion, lanes?.Network != m_BuiltLanes,
                lanes?.Network != null && lanes.Network.RoadVersion != version, Time.frameCount)
                         || AssetCatalog.Generation != m_BuiltCatalog || m_Ground.Moved(map) // the ground, where it was read (issue #1028)
                         || m_BuiltOpenings != MovableOpenings.Stamp // wires part at a movable span that opens
                         || FrontsMoved(em) // a building its wires hang from, or could (#1281)
                         || (m_InTunnels && TunnelBoreRegistry.Version != m_BuiltBores); // the roofs its tunnel wires are fixed to (#1757)
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if (build && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
            {
                m_BuiltVersion = version;
                m_BuiltOpenings = MovableOpenings.Stamp;
                m_Builder.LeaveOut = MovableOpenings.Any ? MovableOpenings.Covers : null;
                m_BuiltCatalog = AssetCatalog.Generation;
                m_BuiltLanes = lanes?.Network;
                using (m_Ground.Watching(map)) Rebuild(em, lanes);
            }

            m_Supports.Draw();

            if (m_Mesh.subMeshCount < Buckets) return;
            if (m_Mesh.GetSubMesh(Wire).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_WireMaterial), m_Mesh, Wire, Matrix4x4.identity);
            if (m_Mesh.GetSubMesh(Mast).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_MastMaterial), m_Mesh, Mast, Matrix4x4.identity);
        }

        /// <summary>
        /// Whether a building has gone up or come down where a wire asked for a front (#1281): only then are the wires
        /// strung again, not for every building of the city.
        /// </summary>
        bool FrontsMoved(EntityManager em)
        {
            if (m_FrontsMoved || m_WallAsks.Count == 0 || Time.unscaledTime < m_NextFrontCheck) return m_FrontsMoved;
            (uint, uint) version = StandingFronts.Version(em);
            if (version.Equals(m_FrontsVersion)) return false;
            m_NextFrontCheck = Time.unscaledTime + FrontCheckSeconds;
            m_FrontsVersion = version;
            BuildingFronts now = StandingFronts.Near(em, m_FrontBounds);
            foreach ((float2 edge, float2 outward, float height, float distance) in m_WallAsks)
            {
                bool front = OpenSquare.Core.Rail.TramWireAnchors.FrontInReach(now, edge, outward, height, out float at);
                if (front == float.IsInfinity(distance) || (front && math.abs(at - distance) > 0.05f))
                {
                    m_FrontsMoved = true;
                    break;
                }
            }

            return m_FrontsMoved;
        }

        /// <summary>Reads the fronts along the streets whose wires want a wall (#1281); none where there are no such streets.</summary>
        void ReadFronts(EntityManager em, NativeArray<RoadSegment> segments, CrossSection[] sections)
        {
            m_WallAsks.Clear();
            m_FrontsMoved = false;
            m_FrontsVersion = StandingFronts.Version(em);
            var bounds = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            bool any = false;
            for (int i = 0; i < sections.Length; i++)
            {
                if (sections[i] == null || !(WantsWall(sections[i], -1f) || WantsWall(sections[i], 1f))) continue;
                float4 b = segments[i].Curve.BoundsXZ();
                float margin = sections[i].HalfWidth + OpenSquare.Core.Rail.TramWireAnchors.WallReach;
                bounds = new float4(math.min(bounds.xy, b.xy - margin), math.max(bounds.zw, b.zw + margin));
                any = true;
            }

            m_FrontBounds = bounds;
            m_Fronts = any ? StandingFronts.Near(em, bounds) : new BuildingFronts();
        }

        void Rebuild(EntityManager em, LaneNetworkSingleton lanes)
        {
            m_InTunnels = false;
            m_BuiltBores = TunnelBoreRegistry.Version;
            m_Builder.Clear();
            m_Masts.Clear();
            m_RailMasts.Clear();
            m_TramPoles.Clear();
            m_Placed.Clear();
            m_Corners.Clear();
            m_CornerPoles.Clear();
            m_WallCorners.Clear();
            m_LevelCrossings.Clear();
            m_Feet.Clear();
            AssetCatalog catalog = AssetCatalog.Current;
            m_TramSideKey = catalog?.Find(TramSidePoleModel)?.Key ?? 0;
            m_TramCentreKey = catalog?.Find(TramCentrePoleModel)?.Key ?? 0;
            CatalogAsset mast = catalog?.Find(MastModel);
            m_MastKey = mast?.Key ?? 0;
            // Each family's railway masts (#967); a family the pack lacks a part of takes the original set's.
            foreach (OpenSquare.Core.Rail.CatenaryFamily family in (OpenSquare.Core.Rail.CatenaryFamily[])System.Enum.GetValues(typeof(OpenSquare.Core.Rail.CatenaryFamily)))
            {
                foreach (OpenSquare.Core.Rail.CatenaryPart part in (OpenSquare.Core.Rail.CatenaryPart[])System.Enum.GetValues(typeof(OpenSquare.Core.Rail.CatenaryPart)))
                {
                    string id = OpenSquare.Core.Rail.CatenaryFamilies.Resolve(family, part, model => catalog?.Find(model) != null);
                    m_FamilyKeys[(int)family, (int)part] = catalog?.Find(id)?.Key ?? 0;
                }
            }

            UseFamily(OpenSquare.Core.Rail.CatenaryFamily.Ac50Hz);
            m_BracketKey = catalog?.Find(BracketPoleModel)?.Key ?? 0;
            m_RosetteKey = catalog?.Find(WallRosetteModel)?.Key ?? 0;
            m_PullOffKey = catalog?.Find(CurvePullOffModel)?.Key ?? 0;
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            var sections = new CrossSection[entities.Length];
            // A landmark's decks (#591) carry the wires its model draws: no masts of the game's own on them.
            for (int i = 0; i < entities.Length; i++) sections[i] = RoadNetworkEditor.IsLandmarkDeck(em, entities[i]) ? null : SegmentCrossSection.Read(em, entities[i]);
            ReadFronts(em, segments, sections);
            var lines = new List<(float offset, float height, float stagger)>[entities.Length];
            for (int i = 0; i < entities.Length; i++)
            {
                if (sections[i] == null || sections[i].Overhead == OverheadWires.None) continue;
                // Wires only over track that is drawn (#1119): none over a piece its junctions trim away.
                if (!ContactWireLine.Strung(segments[i].Length, segments[i].StartTrim, segments[i].EndTrim)) continue;
                List<(float offset, float height, float stagger)> wires = WireLines(sections[i]);
                if (wires.Count > 0) lines[i] = wires;
            }

            ReadStopShapes(lanes);
            CountCatenary(segments, sections, lines);
            FindLevelCrossings(segments, sections);
            List<WireLine> wireLines = FindLines(em, entities, segments, sections, lines);
            var junctions = new Dictionary<Entity, List<TrolleyArm>>();
            var order = new List<Entity>();
            // Poles may stand at the corners of nodes where wires meet (#1135).
            var wiredNodes = new HashSet<Entity>();
            for (int i = 0; i < entities.Length; i++)
            {
                if (lines[i] == null) continue;
                wiredNodes.Add(segments[i].Start);
                wiredNodes.Add(segments[i].End);
            }

            for (int i = 0; i < entities.Length; i++)
            {
                CrossSection section = sections[i];
                if (section == null)
                {
                    continue;
                }

                Bezier3 curve = segments[i].TrimmedCurve;
                AddArm(junctions, order, segments[i].Start, curve, section, atEnd: false);
                AddArm(junctions, order, segments[i].End, curve, section, atEnd: true);
                bool start = wiredNodes.Contains(segments[i].Start), end = wiredNodes.Contains(segments[i].End);
                if (!start && !end) continue;
                float tunnelFrom = UndergroundTunnels.TunnelFrom(em, entities[i]);
                if (start) AddCorners(em, entities[i], segments[i].Start, segments[i], curve, section, tunnelFrom, atEnd: false);
                if (end) AddCorners(em, entities[i], segments[i].End, segments[i], curve, section, tunnelFrom, atEnd: true);
            }

            foreach (WireLine line in wireLines)
            {
                AddLine(em, line, entities, segments, sections, lines);
            }

            foreach (Entity node in order)
            {
                // Where a street's wires simply run on into the next segment, they are drawn with the line.
                if (!m_Through.Contains(node)) AddTrolleyJunction(node, junctions[node]);
            }

            AddTrackJunctions(em, lanes, entities, segments, sections);

            m_Builder.ToMesh(m_Mesh);

            if (MovableOpenings.Any)
            {
                m_Masts.RemoveAll(m => MovableOpenings.Covers(m.position));
                m_RailMasts.RemoveAll(m => MovableOpenings.Covers(m.position));
                m_TramPoles.RemoveAll(m => MovableOpenings.Covers(m.world.GetPosition()));
                m_Placed.RemoveAll(m => MovableOpenings.Covers(m.world.GetPosition()));
            }

            m_Supports.Clear();
            foreach ((Vector3 position, float yaw) in m_Masts) m_Supports.Add(m_MastKey, position, yaw);
            foreach ((uint key, Vector3 position, float yaw) in m_RailMasts) m_Supports.Add(key, position, yaw);
            foreach ((uint key, Matrix4x4 pole) in m_TramPoles) m_Supports.Add(key, pole);
            foreach ((uint key, Matrix4x4 world) in m_Placed) m_Supports.Add(key, world);
        }

        /// <summary>
        /// Counts the railway segments with catenary at each node (<see cref="m_CatenaryDegree"/>):
        /// only those strung with wires of their own, so a line whose track ends,
        /// or runs into a piece with no track drawn, ends at a tension mast (#1119).
        /// </summary>
        void CountCatenary(NativeArray<RoadSegment> segments, CrossSection[] sections, List<(float offset, float height, float stagger)>[] lines)
        {
            m_CatenaryDegree.Clear();
            for (int i = 0; i < segments.Length; i++)
            {
                CrossSection s = sections[i];
                if (s == null || lines[i] == null || s.Network != TrackNetwork.Rail || (s.Overhead & OverheadWires.RailCatenary) == 0) continue;
                foreach (Entity node in new[] { segments[i].Start, segments[i].End })
                {
                    if (node == Entity.Null) continue;
                    m_CatenaryDegree.TryGetValue(node, out int n);
                    m_CatenaryDegree[node] = n + 1;
                }
            }
        }

        /// <summary>Finds the nodes where wired railway track meets a street or path (<see cref="m_LevelCrossings"/>).</summary>
        void FindLevelCrossings(NativeArray<RoadSegment> segments, CrossSection[] sections)
        {
            var pieces = new List<(Entity start, Entity end, bool wiredRailway, bool street)>(segments.Length);
            for (int i = 0; i < segments.Length; i++)
            {
                CrossSection s = sections[i];
                if (s == null) continue;
                bool catenary = s.Network == TrackNetwork.Rail && (s.Overhead & OverheadWires.RailCatenary) != 0;
                pieces.Add((segments[i].Start, segments[i].End, catenary, s.Network != TrackNetwork.Rail));
            }

            foreach (Entity node in ContactWireLine.LevelCrossingNodes(pieces)) m_LevelCrossings.Add(node);

            // The roads over each crossing, pavements and all, for the masts to keep clear of (#1141).
            m_CrossingRoads.Clear();
            if (m_LevelCrossings.Count == 0) return;
            for (int i = 0; i < segments.Length; i++)
            {
                CrossSection s = sections[i];
                if (s == null || s.Network == TrackNetwork.Rail) continue;
                bool start = m_LevelCrossings.Contains(segments[i].Start), end = m_LevelCrossings.Contains(segments[i].End);
                if (!start && !end) continue;
                var road = new ContactWireLine.Road(Sample(segments[i].Curve, false), s.HalfWidth);
                foreach ((bool at, Entity node) in new[] { (start, segments[i].Start), (end, segments[i].End) })
                {
                    if (!at) continue;
                    if (!m_CrossingRoads.TryGetValue(node, out List<ContactWireLine.Road> roads)) m_CrossingRoads[node] = roads = new List<ContactWireLine.Road>();
                    roads.Add(road);
                }
            }
        }

        int CatenaryDegree(Entity node) => node != Entity.Null && m_CatenaryDegree.TryGetValue(node, out int n) ? n : 0;

        // ------------------------------------------------------ lines of wires

        /// <summary>
        /// Segments whose wires run on one into the next (#837), in order along
        /// the line, each run forward (start to end) or backward; the nodes at
        /// its two ends, and whether it closes on itself.
        /// </summary>
        sealed class WireLine
        {
            public readonly List<int> Segments = new List<int>();
            public readonly List<bool> Reversed = new List<bool>();
            public Entity First, Last;
            public bool Closed;
        }

        /// <summary>
        /// Joins the wired segments into lines: a line runs on through a node
        /// where only its two segments meet and they carry the same wires across
        /// them (seen along the line). Junctions, ends and changes of wires
        /// (tracks, electrification, a railway's power system, a street's
        /// lanes) end it. Nodes it runs through go in <see cref="m_Through"/>.
        /// </summary>
        List<WireLine> FindLines(EntityManager em, NativeArray<Entity> entities, NativeArray<RoadSegment> segments, CrossSection[] sections,
            List<(float offset, float height, float stagger)>[] lines)
        {
            m_Through.Clear();
            var index = new Dictionary<Entity, int>();
            for (int i = 0; i < entities.Length; i++)
            {
                if (lines[i] != null) index[entities[i]] = i;
            }

            // The segment segment i's line runs on into at the node, or -1 where it ends there.
            int Next(Entity node, int i)
            {
                if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return -1;
                DynamicBuffer<NodeSegment> at = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                if (at.Length != 2) return -1;
                Entity other = at[0].Segment == entities[i] ? at[1].Segment : at[0].Segment;
                if (other == entities[i] || !index.TryGetValue(other, out int j)) return -1;
                // Where the power changes the line ends: a neutral section goes over the node (#1149).
                if (!SamePower(sections[i], sections[j])) return -1;
                // Arriving at the node along segment i, leaving along j.
                return SameWires(lines[i], segments[i].End == node, lines[j], segments[j].Start == node) ? j : -1;
            }

            var found = new List<WireLine>();
            var done = new HashSet<int>();
            void Walk(Entity from, int i)
            {
                var line = new WireLine { First = from };
                Entity node = from;
                while (true)
                {
                    done.Add(i);
                    bool reversed = segments[i].Start != node;
                    line.Segments.Add(i);
                    line.Reversed.Add(reversed);
                    node = reversed ? segments[i].Start : segments[i].End;
                    int next = Next(node, i);
                    if (next < 0) break;
                    if (done.Contains(next))
                    {
                        // Round a loop back to where the walk began.
                        if (next == line.Segments[0] && node == from)
                        {
                            line.Closed = true;
                            m_Through.Add(node);
                        }

                        break;
                    }

                    m_Through.Add(node);
                    i = next;
                }

                line.Last = node;
                found.Add(line);
            }

            // From every end first, then round any loop with none.
            for (int i = 0; i < entities.Length; i++)
            {
                if (lines[i] == null) continue;
                if (!done.Contains(i) && Next(segments[i].Start, i) < 0) Walk(segments[i].Start, i);
                if (!done.Contains(i) && Next(segments[i].End, i) < 0) Walk(segments[i].End, i);
            }

            for (int i = 0; i < entities.Length; i++)
            {
                if (lines[i] != null && !done.Contains(i)) Walk(segments[i].Start, i);
            }

            return found;
        }

        /// <summary>Whether two railway sections are fed by the same power system (anything else counts as the same).</summary>
        static bool SamePower(CrossSection a, CrossSection b)
        {
            if (a == null || b == null || a.Network != TrackNetwork.Rail || b.Network != TrackNetwork.Rail) return true;
            OpenSquare.Core.Rail.RailCrossSection ra = RailSections.RailOf(a), rb = RailSections.RailOf(b);
            return ra == null || rb == null || ra.Power.Equals(rb.Power);
        }

        /// <summary>Whether two segments carry the same wires, each seen along the line (a segment run backward has them mirrored).</summary>
        static bool SameWires(List<(float offset, float height, float stagger)> a, bool aForward, List<(float offset, float height, float stagger)> b, bool bForward)
        {
            if (a.Count != b.Count) return false;
            List<(float offset, float height, float stagger)> x = Along(a, aForward), y = Along(b, bForward);
            for (int k = 0; k < x.Count; k++)
            {
                if (math.abs(x[k].offset - y[k].offset) > 0.05f || math.abs(x[k].height - y[k].height) > 0.01f || math.abs(x[k].stagger - y[k].stagger) > 0.01f) return false;
            }

            return true;
        }

        /// <summary>A segment's wires across the line's direction (mirrored where the line runs backward), in order across.</summary>
        static List<(float offset, float height, float stagger)> Along(List<(float offset, float height, float stagger)> wires, bool forward)
        {
            var result = new List<(float offset, float height, float stagger)>(wires.Count);
            foreach ((float offset, float height, float stagger) in wires) result.Add((forward ? offset : -offset, height, stagger));
            result.Sort((p, q) => p.offset != q.offset ? p.offset.CompareTo(q.offset) : p.height.CompareTo(q.height));
            return result;
        }

        // ------------------------------------------------- trolleybus junctions

        /// <summary>Metres from the junction's mouth to a turnout or merge, and the length of a pole funnel.</summary>
        const float FrogSetBack = 1.5f, FunnelLength = 4f, FunnelHalfWidth = 1.6f, FunnelDrop = 0.4f;

        /// <summary>A street at a junction, for the trolleybus wires: where its wires come in and go out, and which way it leaves.</summary>
        struct TrolleyArm
        {
            public bool Wired, HasIn, HasOut;
            public float3 Mouth, Outward, InPoint, OutPoint;
        }

        /// <summary>
        /// Notes one end of a street at its junction: every street that
        /// trolleybuses could use counts, wired or not, so wires end (and pole
        /// funnels start) where a wired street meets one without wires.
        /// </summary>
        static void AddArm(Dictionary<Entity, List<TrolleyArm>> junctions, List<Entity> order, Entity node, in Bezier3 curve, CrossSection section, bool atEnd)
        {
            if (node == Entity.Null || section.Network == TrackNetwork.Rail)
            {
                return;
            }

            float t = atEnd ? 1f : 0f;
            // Forward lanes run Start to End: at the End they come in, at the Start they go out.
            int inLane = Kerbside(section, atEnd ? LaneDirection.Forward : LaneDirection.Backward);
            int outLane = Kerbside(section, atEnd ? LaneDirection.Backward : LaneDirection.Forward);
            if (inLane < 0 && outLane < 0)
            {
                return;
            }

            float3 mouth = curve.Position(t), right = curve.Right(t);
            var arm = new TrolleyArm
            {
                Wired = (section.Overhead & OverheadWires.Trolleybus) != 0,
                HasIn = inLane >= 0,
                HasOut = outLane >= 0,
                Mouth = mouth,
                Outward = atEnd ? -curve.Direction(1f) : curve.Direction(0f),
                InPoint = inLane >= 0 ? mouth + right * section.LaneOffset(inLane) : mouth,
                OutPoint = outLane >= 0 ? mouth + right * section.LaneOffset(outLane) : mouth,
            };

            if (!junctions.TryGetValue(node, out List<TrolleyArm> arms))
            {
                junctions[node] = arms = new List<TrolleyArm>();
                order.Add(node);
            }

            arms.Add(arm);
        }

        /// <summary>
        /// The trolleybus wires through one junction (<see cref="TrolleyWires"/>):
        /// a pair from each wired approach to each other wired exit, turnouts
        /// where an approach's wires split, merges where they join, crossing
        /// pieces where two pairs cross, and where wired streets meet unwired
        /// ones an end to the wires coming in and a pole funnel on those going out.
        /// Each pair runs in straight pieces between pull-offs hung from poles at
        /// the junction's corners, close enough that it follows its turn (#1135).
        /// </summary>
        void AddTrolleyJunction(Entity node, List<TrolleyArm> geometry)
        {
            bool anyWired = false;
            float3 centre = float3.zero;
            foreach (TrolleyArm a in geometry)
            {
                anyWired |= a.Wired;
                centre += a.Mouth;
            }

            if (!anyWired)
            {
                return;
            }

            centre /= geometry.Count;
            var arms = new List<TrolleyWires.Arm>(geometry.Count);
            foreach (TrolleyArm a in geometry)
            {
                float3 i = a.InPoint - centre, o = a.OutPoint - centre;
                arms.Add(new TrolleyWires.Arm
                {
                    Wired = a.Wired,
                    HasIn = a.HasIn,
                    InAngle = math.atan2(i.z, i.x),
                    HasOut = a.HasOut,
                    OutAngle = math.atan2(o.z, o.x),
                });
            }

            TrolleyWires.Plan plan = TrolleyWires.PlanJunction(arms);
            var up = new float3(0f, TrolleyWireHeight, 0f);
            var runs = new List<Bezier3>(plan.Runs.Count);
            foreach (TrolleyWires.Run run in plan.Runs)
            {
                TrolleyArm from = geometry[run.From], to = geometry[run.To];
                float3 p0 = from.InPoint + up, p1 = to.OutPoint + up;
                float reach = math.max(1f, math.distance(p0, p1) * 0.45f);
                var path = new Bezier3(p0, p0 - from.Outward * reach, p1 - to.Outward * reach, p1);
                runs.Add(path);
                // The run's centre at street level, so the pair hangs TrolleyWireHeight above it.
                HangTurn(node, Sample(new Bezier3(path.A - up, path.B - up, path.C - up, path.D - up), false), s_TrolleyTurnWires, ContactWireLine.TrolleySweep, false, Mount.Ground);
            }

            foreach ((int arm, int _) in plan.Turnouts)
            {
                TrolleyArm a = geometry[arm];
                AddFrog(a.InPoint - a.Outward * FrogSetBack, a.Outward, new float3(0.9f, 0.12f, 1.6f));
            }

            foreach ((int arm, int _) in plan.Merges)
            {
                TrolleyArm a = geometry[arm];
                AddFrog(a.OutPoint - a.Outward * FrogSetBack, a.Outward, new float3(0.9f, 0.12f, 1.6f));
            }

            foreach ((int a, int b) in plan.Crossings)
            {
                if (Intersect(runs[a], runs[b], out float3 at))
                {
                    AddFrog(at - up, runs[a].Direction(0.5f), new float3(1.2f, 0.1f, 1.2f));
                }
            }

            foreach (int arm in plan.WireEnds)
            {
                // The wires coming in end at an insulated terminal: the poles come down here.
                TrolleyArm a = geometry[arm];
                AddFrog(a.InPoint, a.Outward, new float3(TrolleyWireHalfGap * 2f + 0.3f, 0.2f, 0.3f));
            }

            foreach (int arm in plan.PoleFunnels)
            {
                // The pole funnel: the wires going out splay back into the junction so the poles find them going up.
                TrolleyArm a = geometry[arm];
                float3 across = Bezier3.RightOf(a.Outward);
                float3 start = a.OutPoint + up, mouth = a.OutPoint - a.Outward * FunnelLength + up - new float3(0f, FunnelDrop, 0f);
                foreach (float side in new[] { -1f, 1f })
                {
                    m_Builder.AddSpan(Wire, start + across * (side * TrolleyWireHalfGap), mouth + across * (side * FunnelHalfWidth), 0.025f, true);
                }

                AddFrog(a.OutPoint, a.Outward, new float3(0.8f, 0.15f, 0.5f));
            }
        }

        /// <summary>A small fitting hung in the wires (turnout, merge, crossing, terminal), its top at the wire height.</summary>
        void AddFrog(float3 at, float3 along, float3 size) => AddFitting(at, along, size, TrolleyWireHeight);

        /// <summary>A fitting hung in the wires <paramref name="height"/> above <paramref name="at"/>, its top at the wire, lying along <paramref name="along"/>.</summary>
        void AddFitting(float3 at, float3 along, float3 size, float height)
        {
            float3 across = Bezier3.RightOf(math.normalizesafe(new float3(along.x, 0f, along.z), new float3(0f, 0f, 1f)));
            m_Builder.AddBoxAt(Wire, at, at.y + height - size.y, math.atan2(across.z, -across.x), size, bottom: true);   // it hangs overhead: seen from below
        }

        /// <summary>Where two runs' centre lines cross, seen from above (the height between them), if they do.</summary>
        static bool Intersect(in Bezier3 a, in Bezier3 b, out float3 at)
        {
            const int Steps = 12;
            for (int i = 0; i < Steps; i++)
            {
                float3 a0 = a.Position(i / (float)Steps), a1 = a.Position((i + 1) / (float)Steps);
                for (int j = 0; j < Steps; j++)
                {
                    float3 b0 = b.Position(j / (float)Steps), b1 = b.Position((j + 1) / (float)Steps);
                    float2 r = a1.xz - a0.xz, s = b1.xz - b0.xz;
                    float denom = r.x * s.y - r.y * s.x;
                    if (math.abs(denom) < 1e-6f) continue;
                    float2 q = b0.xz - a0.xz;
                    float u = (q.x * s.y - q.y * s.x) / denom, v = (q.x * r.y - q.y * r.x) / denom;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                    at = (math.lerp(a0, a1, u) + math.lerp(b0, b1, v)) * 0.5f;
                    return true;
                }
            }

            at = default;
            return false;
        }

        /// <summary>The kerbside driving or bus lane of a direction, the one trolleybus wires hang over; -1 when the street has none that way.</summary>
        static int Kerbside(CrossSection section, LaneDirection direction)
        {
            int kerbside = -1;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if ((lane.Type == LaneType.Driving || lane.Type == LaneType.Bus) && lane.Direction == direction &&
                    (kerbside < 0 || math.abs(section.LaneOffset(i)) > math.abs(section.LaneOffset(kerbside))))
                {
                    kerbside = i;
                }
            }

            return kerbside;
        }

        /// <summary>What the wires of a street hang from at one point (#34): masts on the ground, masts on a bridge's parapets, the roof of a tunnel, the struts of the trusses a road runs through (#1765).</summary>
        enum Mount
        {
            Ground,
            Deck,
            Tunnel,
            Truss,
        }

        /// <summary>How far in from a deck's edge its masts stand, on the parapet, metres.</summary>
        const float MastFromDeckEdge = 0.3f;

        /// <summary>
        /// What a point of a segment's wires hangs from: a tunnel's roof where it is in its tunnel (at least
        /// <paramref name="tunnelFrom"/> under the ground, <see cref="UndergroundTunnels.TunnelFrom(EntityManager, Entity)"/>),
        /// a deck's parapet where on a structure.
        /// </summary>
        static Mount MountAt(EntityManager em, Entity entity, in RoadSegment segment, float tunnelFrom, float3 p)
        {
            float ground = MapSession.GroundHeight(p.x, p.z);
            if (segment.Vertical.Tunnels() && ground - p.y >= tunnelFrom)
            {
                return Mount.Tunnel;
            }

            return segment.Vertical.Elevates() && KeptBridges.OnStructure(em, entity, segment, segment.Curve.ClosestT(p), ground) ? Mount.Deck : Mount.Ground;
        }

        /// <summary>
        /// A wire's height in a tunnel: trolleybus and tram wires as low as in an
        /// underpass (<see cref="TunnelProfiles.TrolleyWireInTunnel"/>, <see cref="TunnelProfiles.TramWireInTunnel"/>),
        /// railway catenary lowered by the tunnel rules' reduction.
        /// </summary>
        static float TunnelHeight(float streetHeight) =>
            streetHeight == TrolleyWireHeight ? TunnelProfiles.TrolleyWireInTunnel
            : streetHeight == TramWireHeight ? TunnelProfiles.TramWireInTunnel
            : streetHeight - TunnelRules.Current.OverheadReductionInTunnel;

        /// <summary>
        /// The wires of one line of segments (#837): its supports evenly along the
        /// whole line, whatever its segments, and the wires straight between
        /// them, across the nodes it runs through. Where the line bends through a
        /// junction its path follows the track's turn, and on any curve pull-offs
        /// go in so no wire strays further from its track or lane than the
        /// pantograph's sweep (#1135, <see cref="ContactWireLine"/>). On a bridge
        /// the masts stand on its parapets; in a tunnel there are none: the wires
        /// hang lower, from brackets fixed to the roof (#34).
        /// </summary>
        void AddLine(EntityManager em, WireLine line, NativeArray<Entity> entities, NativeArray<RoadSegment> segments, CrossSection[] sections,
            List<(float offset, float height, float stagger)>[] lines)
        {
            int count = line.Segments.Count;
            var pieces = new NVector3[count][];
            var tunnelFrom = new float[count];
            for (int p = 0; p < count; p++)
            {
                int i = line.Segments[p];
                pieces[p] = Sample(segments[i].TrimmedCurve, line.Reversed[p]);
                tunnelFrom[p] = UndergroundTunnels.TunnelFrom(em, entities[i]);   // a stretch is in its tunnel end to end
            }

            var path = new ContactWireLine(pieces, line.Closed);
            int first = line.Segments[0];
            // The same wires run along every segment of the line: across its own direction of travel, as the first segment has them.
            List<(float offset, float height, float stagger)> wires = Along(lines[first], !line.Reversed[0]);
            List<(float start, float from, float to, float end)> stops = FollowStops(path, line, entities, segments, sections, lines); // #1322
            float lowest = float.MaxValue;
            foreach ((float _, float h, float _) in wires) lowest = math.min(lowest, h);
            bool rail = sections[first].Network == TrackNetwork.Rail;
            // In its tunnels the supports are the roof's, at the design's own spacing, and the open line's keep clear of the mouths (#1757).
            var tunnelWires = new List<TunnelWires>();
            List<(float from, float to, float spacing)> tunnels = TunnelsAlong(em, path, line, entities, segments, sections, tunnelFrom, tunnelWires);
            List<float> open = path.AroundStops(path.Stations(rail ? RailSpacing(path) : MastSpacing, lowest, MaxAddedMasts), stops, MastSpacing);
            var struts = new List<float[]>();
            List<BridgeWires.Truss> trusses = TrussesAlong(em, path, line, entities, segments, struts);
            List<float> supports = TunnelOverheads.Stations(open, tunnels, path.Length, path.Closed, TunnelRules.Current.Overhead.Transition);
            if (trusses.Count > 0) supports = BridgeWires.Stations(supports, trusses, rail ? RailMastSpacing : MastSpacing, path.Length, path.Closed);
            List<float> stations = path.PullOffs(supports, Contact(wires), Sweep(sections[first]));
            // At a level crossing the masts nearest the road stand just clear of it and its pavements, the wires spanning it (#1141).
            List<float> feet = rail && !line.Closed ? MastFeet(sections[first], line.Reversed[0]) : null;
            bool clearAtFirst = true, clearAtLast = true;
            if (feet != null && m_CrossingRoads.TryGetValue(line.First, out List<ContactWireLine.Road> firstRoads))
            {
                stations = path.ClearOfRoads(stations, true, feet, firstRoads);
                clearAtFirst = path.ClearAt(0f, feet, firstRoads);
            }

            if (feet != null && m_CrossingRoads.TryGetValue(line.Last, out List<ContactWireLine.Road> lastRoads))
            {
                stations = path.ClearOfRoads(stations, false, MastFeet(sections[line.Segments[count - 1]], line.Reversed[count - 1]), lastRoads);
                clearAtLast = path.ClearAt(path.Length, MastFeet(sections[line.Segments[count - 1]], line.Reversed[count - 1]), lastRoads);
            }

            var hangs = new Hang[stations.Count];
            (int start, int end) anchors = rail ? Anchors(line, stations) : (-1, -1);
            for (int k = 0; k < stations.Count; k++)
            {
                float along = stations[k];
                int p = path.PieceAt(along);
                int i = line.Segments[p];
                float3 centre = F(path.PositionAt(along));
                float3 right = Flat(path.RightAt(along));
                int tunnel = TunnelAt(tunnels, along);
                Mount mount = tunnel >= 0 ? Mount.Tunnel : MountAt(em, entities[i], segments[i], tunnelFrom[p], centre);
                int truss = mount == Mount.Tunnel ? -1 : BridgeWires.TrussAt(trusses, along);
                hangs[k] = truss >= 0 ? TrussHang(trusses[truss], struts[truss], along) : mount != Mount.Tunnel ? mount
                    : TunnelHang(tunnel >= 0 ? tunnelWires[tunnel] : TunnelWiresOf(em, entities[i], sections[i]), centre, right, wires);
                if (path.InJunction(along))
                {
                    AddPullOff(centre, right, Flat(path.OutsideAt(along)), sections[i], line.Reversed[p], hangs[k], wires, WirePoints(path, stations, k, wires, hangs[k]));
                    continue;
                }

                // Nor where the line ends at a truss's end post: its first strut holds the wires (#1765).
                if (!line.Closed && (k == 0 || k == stations.Count - 1) && hangs[k].Mount == Mount.Deck && BridgeWires.AtEndPost(trusses, along)) continue;

                // No mast at a line's end on a level crossing where it would stand on the road or its pavement (#1141).
                if (rail && !line.Closed && ((k == 0 && m_LevelCrossings.Contains(line.First) && !clearAtFirst) ||
                                             (k == stations.Count - 1 && m_LevelCrossings.Contains(line.Last) && !clearAtLast))) continue;

                // A segment's own cross-section lies across its own direction: the line's left where it runs the segment backward.
                AddSupport(sections[i], centre, line.Reversed[p] ? -right : right, hangs[k], rail && TensionAt(line, stations, k, anchors), lines[i],
                    StopShapeOf(entities[i]), StreetMetres(path, line, p, segments[i], StopShapeOf(entities[i]), along));
            }

            DrawWires(path, stations, wires, hangs);
        }

        /// <summary>The shapes of the streets rebuilt round their tram stops (#1286), by segment; none for the others.</summary>
        readonly Dictionary<Entity, OpenSquare.Core.Transit.TramStopShape> m_StopShapes = new();

        OpenSquare.Core.Transit.TramStopShape StopShapeOf(Entity segment) => m_StopShapes.TryGetValue(segment, out OpenSquare.Core.Transit.TramStopShape shape) ? shape : null;

        void ReadStopShapes(LaneNetworkSingleton lanes)
        {
            m_StopShapes.Clear();
            OpenSquare.Core.Transit.TramStopShape[] shapes = lanes?.Network?.StopShapes;
            for (int s = 0; shapes != null && s < shapes.Length && s < lanes.Segments.Length; s++)
            {
                if (shapes[s] != null) m_StopShapes[lanes.Segments[s]] = shapes[s];
            }
        }

        /// <summary>Metres along a street's centre line, as its stops' shape counts them, at a distance along the wires' line on its piece <paramref name="p"/>.</summary>
        static float StreetMetres(ContactWireLine path, WireLine line, int p, in RoadSegment segment, OpenSquare.Core.Transit.TramStopShape shape, float along)
        {
            if (shape == null || !path.PieceSpan(p, out float start, out float end)) return 0f;
            float share = math.saturate((along - start) / math.max(1e-3f, end - start));
            return math.lerp(shape.MetresAt(segment.StartT), shape.MetresAt(segment.EndT), line.Reversed[p] ? 1f - share : share);
        }

        /// <summary>
        /// Has a line's wires keep over their tracks and lanes where those run aside round a tram stop (#1322):
        /// a central platform's tracks, a trolleybus's lane past an island or a cape. Returns where they do, metres along the line.
        /// </summary>
        List<(float start, float from, float to, float end)> FollowStops(ContactWireLine path, WireLine line, NativeArray<Entity> entities, NativeArray<RoadSegment> segments,
            CrossSection[] sections, List<(float offset, float height, float stagger)>[] lines)
        {
            if (m_StopShapes.Count == 0) return null;
            List<(float start, float from, float to, float end)> stops = null;
            var strips = new Dictionary<int, List<int>>(); // the wired strips that move, by piece
            var streets = new Dictionary<int, RoadSegment>();
            for (int p = 0; p < line.Segments.Count; p++)
            {
                int i = line.Segments[p];
                OpenSquare.Core.Transit.TramStopShape shape = StopShapeOf(entities[i]);
                if (shape == null || shape.StripCount != sections[i].Lanes.Count || !path.PieceSpan(p, out float start, out float end)) continue;
                float m0 = shape.MetresAt(segments[i].StartT), m1 = shape.MetresAt(segments[i].EndT);
                if (m1 - m0 < 1f) continue;
                float Along(float metres)
                {
                    float share = math.saturate((metres - m0) / (m1 - m0));
                    return math.lerp(start, end, line.Reversed[p] ? 1f - share : share);
                }

                foreach ((float offset, float _, float _) in lines[i])
                {
                    int strip = StripAt(shape, offset);
                    if (strip < 0) continue;
                    foreach ((float s, float from, float to, float e) in shape.Bends(strip))
                    {
                        if (!strips.TryGetValue(p, out List<int> moved)) strips[p] = moved = new List<int>();
                        if (!moved.Contains(strip)) moved.Add(strip);
                        streets[p] = segments[i];
                        (float, float, float, float) stop = line.Reversed[p] ? (Along(e), Along(to), Along(from), Along(s)) : (Along(s), Along(from), Along(to), Along(e));
                        stops ??= new List<(float start, float from, float to, float end)>();
                        if (!stops.Contains(stop)) stops.Add(stop);
                    }
                }
            }

            if (stops == null) return null;
            path.Aside = (along, offset) =>
            {
                int p = path.PieceAt(along);
                if (!strips.TryGetValue(p, out List<int> moved)) return 0f;
                OpenSquare.Core.Transit.TramStopShape shape = StopShapeOf(entities[line.Segments[p]]);
                float own = line.Reversed[p] ? -offset : offset; // across the street's own way
                int strip = StripAt(shape, own);
                if (strip < 0 || !moved.Contains(strip)) return 0f;
                float shift = shape.PathShift(strip, StreetMetres(path, line, p, streets[p], shape, along));
                return line.Reversed[p] ? -shift : shift;
            };
            return stops;
        }

        /// <summary>The strip a wire hangs over where no stop moves it.</summary>
        static int StripAt(OpenSquare.Core.Transit.TramStopShape shape, float offset)
        {
            for (int strip = 0; strip < shape.StripCount; strip++)
            {
                float2 edges = shape.Usual(strip);
                if (offset > edges.x && offset < edges.y) return strip;
            }

            return -1;
        }

        /// <summary>
        /// Where a railway's masts stand across its line, right of the centre in
        /// the line's direction: a cantilever's reach beyond the outer tracks on
        /// either side (a portal's or twin mast's feet stand within that).
        /// </summary>
        static List<float> MastFeet(CrossSection section, bool reversed)
        {
            Reach(section, Mount.Ground, out float2 reach);
            return reversed ? new List<float> { -reach.y, -reach.x } : new List<float> { reach.x, reach.y };
        }

        /// <summary>
        /// The wires along a path between its supports, each sagging a little
        /// from support to support, zigzagged larger than life; at each support a
        /// short registration arm holds a zigzagged wire off the track's centre (#1143).
        /// </summary>
        /// <remarks>
        /// <paramref name="startShift"/> and <paramref name="endShift"/> move every
        /// wire at an open path's first and last support across (x, z), and its
        /// contact wire up (y): a turnout's branch wire at its switch (#1149).
        /// </remarks>
        void DrawWires(ContactWireLine path, List<float> stations, List<(float offset, float height, float stagger)> wires, Hang[] hangs,
            float3 startShift = default, float3 endShift = default)
        {
            int n = stations.Count;
            int spans = path.Closed ? n : n - 1;
            foreach ((float offset, float height, float stagger) in wires)
            {
                var wire = new ContactWireLine.Wire(offset, stagger);
                // Only the contact wire is lifted; the messenger above it moves across with it.
                float3 Shifted(int k, float3 at)
                {
                    if (path.Closed || (k != 0 && k != n - 1)) return at;
                    float3 shift = k == 0 ? startShift : endShift;
                    // Under a tunnel's roof a branch wire is not lifted: there is no room over it (#1757).
                    return at + new float3(shift.x, stagger > 0f && !hangs[k].Fixed ? shift.y : 0f, shift.z);
                }

                for (int k = 0; k < spans; k++)
                {
                    int next = (k + 1) % n;
                    NVector3 from = N(Shifted(k, WirePoint(path, stations, k, wire, height, hangs[k])));
                    NVector3 to = N(Shifted(next, WirePoint(path, stations, next, wire, height, hangs[next])));
                    if (hangs[k].Fixed && hangs[next].Fixed)
                    {
                        // Fixed to a tunnel's roof at both ends (#1757): straight under it, by the tunnel's design.
                        DrawFixedSpan(F(from), F(to), height, hangs[k], hangs[next]);
                        continue;
                    }

                    // Under a tunnel's roof at either end (a street's wires in a road tunnel, the span at a mouth): seen from below.
                    bool roofed = hangs[k].Mount == Mount.Tunnel || hangs[next].Mount == Mount.Tunnel;
                    float3 previous = F(from);
                    for (int p = 1; p <= WirePieces; p++)
                    {
                        float3 point = F(OverheadSpans.WireAt(from, to, p / (float)WirePieces, OverheadSpans.TractionTautness));
                        if (roofed) RoofWire(Wire, previous, point);
                        else m_Builder.AddSpan(Wire, previous, point, 0.02f, true);
                        previous = point;
                    }
                }

                if (stagger <= 0f) continue;
                for (int k = 0; k < n; k++)
                {
                    if (path.Side(k, n) == 0 || hangs[k].Fixed) continue;   // no arm under a tunnel's roof: the wire runs over its track there (#1757)
                    float3 at = WirePoint(path, stations, k, wire, height, hangs[k]);
                    float3 over = F(path.WireAt(stations[k], offset));
                    over.y = at.y + RegistrationRise;
                    m_Builder.AddSpan(Mast, over, at, 0.015f, true);
                }
            }
        }

        /// <summary>How far above the contact wire a registration arm starts, over the track's centre, metres.</summary>
        const float RegistrationRise = 0.35f;

        /// <summary>
        /// Where a wire meets support <paramref name="k"/>: zigzagged larger than life (<see cref="ContactWireLine.DrawnStagger"/>), lower in a tunnel.
        /// A railway's wire fixed to a tunnel's roof (#1757) is over its own track there, at the height its design and the roof give it.
        /// </summary>
        static float3 WirePoint(ContactWireLine path, List<float> stations, int k, ContactWireLine.Wire wire, float height, in Hang hang) =>
            hang.Fixed
                ? F(path.WireAt(stations[k], wire.Offset)) + new float3(0f, FixedHeight(height, hang), 0f)
                : F(path.Registered(stations, k, wire, ContactWireLine.DrawnStagger)) + new float3(0f, hang.Mount == Mount.Tunnel ? TunnelHeight(height) : hang.Mount == Mount.Truss ? TrussHeight(height, hang) : height, 0f);

        /// <summary>Every wire's point at support <paramref name="k"/>.</summary>
        static List<float3> WirePoints(ContactWireLine path, List<float> stations, int k, List<(float offset, float height, float stagger)> wires, in Hang hang)
        {
            var points = new List<float3>(wires.Count);
            foreach ((float offset, float height, float stagger) in wires) points.Add(WirePoint(path, stations, k, new ContactWireLine.Wire(offset, stagger), height, hang));
            return points;
        }

        static List<ContactWireLine.Wire> Contact(List<(float offset, float height, float stagger)> wires)
        {
            var result = new List<ContactWireLine.Wire>(wires.Count);
            foreach ((float offset, float _, float stagger) in wires) result.Add(new ContactWireLine.Wire(offset, stagger));
            return result;
        }

        /// <summary>How far a section's wires may stray from their tracks or lanes: a railway's pantograph, else a tram's (trolleybus wires keep as close).</summary>
        static float Sweep(CrossSection section) =>
            section.Network == TrackNetwork.Rail ? ContactWireLine.RailSweep
            : (section.Overhead & OverheadWires.TramCatenary) != 0 ? ContactWireLine.TramSweep
            : ContactWireLine.TrolleySweep;

        /// <summary>A curve sampled about every <see cref="ContactWireLine.SampleStep"/>, from its end to its start where <paramref name="reversed"/>.</summary>
        static NVector3[] Sample(in Bezier3 curve, bool reversed)
        {
            int steps = math.clamp((int)math.ceil(curve.Length() / ContactWireLine.SampleStep), 2, 512);
            var points = new NVector3[steps + 1];
            for (int s = 0; s <= steps; s++) points[reversed ? steps - s : s] = N(curve.Position(s / (float)steps));
            return points;
        }

        static float3 Flat(System.Numerics.Vector2 v) => new float3(v.X, 0f, v.Y);

        /// <summary>
        /// A railway line's mast spacing (#989): <see cref="RailMastSpacing"/>,
        /// or shorter in 5 m steps (down to <see cref="MastSpacing"/>) until no
        /// span's curve bends more than <see cref="RailMaxSweep"/> away from the
        /// straight wire between its masts.
        /// </summary>
        public static float RailSpacing(OverheadRun run)
        {
            for (float spacing = RailMastSpacing; spacing > MastSpacing; spacing -= 5f)
            {
                if (LargestSweep(run, spacing) <= RailMaxSweep) return spacing;
            }

            return MastSpacing;
        }

        /// <summary>As <see cref="RailSpacing(OverheadRun)"/>, for a line's path through its junction bends.</summary>
        public static float RailSpacing(ContactWireLine path)
        {
            for (float spacing = RailMastSpacing; spacing > MastSpacing; spacing -= 5f)
            {
                if (path.LargestSweep(spacing) <= RailMaxSweep) return spacing;
            }

            return MastSpacing;
        }

        /// <summary>How far, at most, a line's path strays sideways from the straight chord of any of its spans at this spacing, metres.</summary>
        public static float LargestSweep(OverheadRun run, float spacing)
        {
            List<float> along = OverheadRun.Even(run.Length, spacing, run.Closed);
            if (run.Closed) along.Add(run.Length);
            float largest = 0f;
            for (int i = 0; i + 1 < along.Count; i++)
            {
                float2 a = run.PositionAt(along[i]).xz, b = run.PositionAt(along[i + 1]).xz;
                float2 chord = b - a;
                float length = math.length(chord);
                if (length < 1e-3f) continue;
                for (int k = 1; k < 4; k++)
                {
                    float2 p = run.PositionAt(math.lerp(along[i], along[i + 1], k / 4f)).xz - a;
                    largest = math.max(largest, math.abs(chord.x * p.y - chord.y * p.x) / length);
                }
            }

            return largest;
        }

        /// <summary>
        /// Where a line that runs into a junction anchors its wires (#1149):
        /// not at the junction, over the switches, but at the first support at
        /// least a street's mast spacing back from it, at either end; -1 where
        /// the line does not end at a junction.
        /// </summary>
        (int start, int end) Anchors(WireLine line, List<float> stations)
        {
            int n = stations.Count, start = -1, end = -1;
            if (line.Closed) return (start, end);
            if (CatenaryDegree(line.First) > 2)
            {
                for (int k = 1; k < n - 1 && start < 0; k++)
                {
                    if (stations[k] - stations[0] >= MastSpacing) start = k;
                }
            }

            if (CatenaryDegree(line.Last) > 2)
            {
                for (int k = n - 2; k > 0 && end < 0; k--)
                {
                    if (stations[n - 1] - stations[k] >= MastSpacing) end = k;
                }
            }

            return (start, end);
        }

        /// <summary>
        /// Whether a railway's wire section ends at a station: at the line's own
        /// ends where the track ends, a span back from a junction (the wires run
        /// on over its switches, #1149), and wherever the line has run another
        /// <see cref="TensionLength"/> since its last end.
        /// </summary>
        bool TensionAt(WireLine line, List<float> stations, int k, (int start, int end) anchors)
        {
            if (!line.Closed && k == 0) return CatenaryDegree(line.First) < 2;
            if (!line.Closed && k == stations.Count - 1) return CatenaryDegree(line.Last) < 2;
            if (k == anchors.start || k == anchors.end) return true;
            return k > 0 && math.floor(stations[k] / TensionLength) != math.floor(stations[k - 1] / TensionLength);
        }

        /// <summary>
        /// What holds a segment's wires up at one station: a railway's masts or
        /// portals; a street's tram poles, trolleybus bracket pole or a pair of
        /// masts with a span wire between them; a bracket on a tunnel's roof.
        /// <paramref name="across"/> is the segment's own right there.
        /// </summary>
        void AddSupport(CrossSection section, float3 centre, float3 across, in Hang hang, bool tension, List<(float offset, float height, float stagger)> lines,
            OpenSquare.Core.Transit.TramStopShape shape = null, float metres = 0f)
        {
            Mount mount = hang.Mount;
            if (mount == Mount.Tunnel)
            {
                AddRoofSupport(centre, across, lines, hang);
                return;
            }

            if (mount == Mount.Truss)
            {
                AddTrussSupport(centre, across, lines, hang);
                return;
            }

            if (section.Network == TrackNetwork.Rail)
            {
                // A railway hangs its wires from its own masts, no span wires.
                AddRailMast(centre, across, section, mount, tension);
                return;
            }

            float2 kerbs = section.CarriagewayEdges();
            float left = kerbs.x - MastFromKerb, right = kerbs.y + MastFromKerb;
            // Tram wires alone hang from tram poles; with trolleybus wires as well, everything hangs from span wires.
            bool tramPoles = (section.Overhead & OverheadWires.TramCatenary) != 0 && (section.Overhead & OverheadWires.Trolleybus) == 0;
            // Trolleybus wires one way only, without tram wires: bracket poles on that side (#436).
            float bracketOffset = 0f;
            bool bracketPoles = m_BracketKey != 0 && (section.Overhead & OverheadWires.Trolleybus) != 0 && (section.Overhead & OverheadWires.TramCatenary) == 0
                                && OneWirePair(section, out bracketOffset);
            float yaw = math.atan2(across.z, -across.x);
            bool deck = mount == Mount.Deck;
            float footLeft = deck ? -section.HalfWidth + MastFromDeckEdge : left, footRight = deck ? section.HalfWidth - MastFromDeckEdge : right;
            // A side whose pavement is too narrow for a pole has its span wire fixed to the building's front (#1264), where one stands (#1281).
            bool wallLeft = WallAnchored(section, mount, -1f, centre - across * section.HalfWidth, -across, out float3 frontLeft);
            bool wallRight = WallAnchored(section, mount, 1f, centre + across * section.HalfWidth, across, out float3 frontRight);
            if (tramPoles && !wallLeft && !wallRight && AddTramPoles(centre, across, section, footLeft, footRight, shape, metres))
            {
                return;
            }

            if (bracketPoles && AddBracketPole(centre, across, bracketOffset, footLeft, footRight))
            {
                return;
            }

            float3 a = centre + across * footLeft;
            float3 b = centre + across * footRight;
            var up = new float3(0f, SpanWireHeight, 0f);
            float3 eyeA, eyeB;
            if (wallLeft)
            {
                eyeA = AddRosette(frontLeft, across, centre.y);
            }
            else
            {
                AddMast(a, across, centre.y, yaw);
                eyeA = a + across * (m_MastKey != 0 ? EyeBeforeMast : 0f) + up;
            }

            if (wallRight)
            {
                eyeB = AddRosette(frontRight, -across, centre.y);
            }
            else
            {
                AddMast(b, -across, centre.y, yaw);
                eyeB = b - across * (m_MastKey != 0 ? EyeBeforeMast : 0f) + up;
            }

            m_Builder.AddSpan(Wire, eyeA, eyeB, 0.02f, true);
        }

        /// <summary>
        /// A railway's masts at one station: one beside every track, on the
        /// outside of the formation (the right of a single track), its
        /// cantilever reaching back over the track to the wires.
        /// </summary>
        void AddRailMast(float3 centre, float3 across, CrossSection section, Mount mount, bool tension)
        {
            // The masts of the family the line's power system, or its kind's rules, give it (#967).
            UseFamily(RailSections.RailOf(section)?.MastFamily ?? OpenSquare.Core.Rail.CatenaryFamily.Ac50Hz);
            var tracks = new List<float>();
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Rail) tracks.Add(section.LaneOffset(i));
            }

            tracks.Sort();
            // Where a wire section ends, a tension mast beside each track anchors its wires (#436).
            if (tension && m_TensionKey != 0 && mount == Mount.Ground)
            {
                foreach (float offset in tracks)
                {
                    float side = offset >= 0f ? 1f : -1f;
                    float3 toward = -across * side;
                    float3 origin = centre + across * (offset + side * CantileverReach) - toward * TensionMastBeforeOrigin;
                    m_Placed.Add((m_TensionKey, Matrix4x4.TRS(new Vector3(origin.x, centre.y, origin.z), Quaternion.Euler(0f, AssetModels.YawOf(toward.xz), 0f), Vector3.one)));
                }
            }

            // Two tracks share a twin mast between them, three or more a portal over them all (#436).
            if (mount == Mount.Ground && AddSharedSupport(centre, across, tracks)) return;
            foreach (float offset in tracks)
            {
                float side = offset >= 0f ? 1f : -1f;
                // On a bridge the mast stands on the parapet, however near the track that is.
                float reach = offset + side * CantileverReach;
                if (mount == Mount.Deck) reach = math.clamp(reach, -section.HalfWidth + MastFromDeckEdge, section.HalfWidth - MastFromDeckEdge);
                float3 foot = centre + across * reach;
                float3 toward = -across * side;
                AddFoot(foot);
                if (m_RailMastKey != 0)
                {
                    // The model's mast stands behind its origin: the origin goes that far towards the track, so the cantilever ends over it.
                    float3 origin = foot + toward * CantileverMastBehindOrigin;
                    m_RailMasts.Add((m_RailMastKey, new Vector3(origin.x, centre.y, origin.z), AssetModels.YawOf(toward.xz)));
                }
                else
                {
                    m_Builder.AddBoxAt(Mast, foot, centre.y, math.atan2(across.z, -across.x), new float3(0.3f, MastHeight, 0.3f));
                }
            }
        }

        /// <summary>Takes a family's railway mast models (#967) for the masts placed next.</summary>
        void UseFamily(OpenSquare.Core.Rail.CatenaryFamily family)
        {
            m_Family = family;
            int f = (int)family;
            m_RailMastKey = m_FamilyKeys[f, (int)OpenSquare.Core.Rail.CatenaryPart.Cantilever];
            m_TwinKey = m_FamilyKeys[f, (int)OpenSquare.Core.Rail.CatenaryPart.TwinCantilever];
            m_Portal2Key = m_FamilyKeys[f, (int)OpenSquare.Core.Rail.CatenaryPart.Portal2];
            m_Portal4Key = m_FamilyKeys[f, (int)OpenSquare.Core.Rail.CatenaryPart.Portal4];
            m_TensionKey = m_FamilyKeys[f, (int)OpenSquare.Core.Rail.CatenaryPart.Tension];
        }

        /// <summary>
        /// One support for all of a railway's tracks at a station on the ground:
        /// two tracks a twin cantilever mast between them (a portal where they
        /// lie too close for a mast between), three tracks the two-track portal
        /// stretched over the outer ones, four or more the four-track portal.
        /// False, with nothing added, for a single track, a missing model or
        /// tracks too far apart: each track then gets its own mast.
        /// </summary>
        bool AddSharedSupport(float3 centre, float3 across, List<float> tracks)
        {
            int n = tracks.Count;
            if (n < 2) return false;
            float spread = tracks[n - 1] - tracks[0];
            float3 at = centre + across * ((tracks[0] + tracks[n - 1]) * 0.5f);
            at.y = centre.y;
            uint key = 0;
            float stretch = 0f;
            // A family that hangs two tracks from a portal (#967: Japan's beam portals, the US corridor's bridges) takes it where it fits.
            bool portalFirst = OpenSquare.Core.Rail.CatenaryFamilies.PrefersPortal(m_Family) && m_Portal2Key != 0 && spread / TwinSpacing >= PortalStretchMin && spread / TwinSpacing <= PortalStretchMax;
            if (n == 2 && !portalFirst && m_TwinKey != 0 && spread / TwinSpacing >= TwinStretchMin && spread / TwinSpacing <= TwinStretchMax)
            {
                key = m_TwinKey;
                stretch = spread / TwinSpacing;
            }
            else if (n >= 4 && m_Portal4Key != 0)
            {
                key = m_Portal4Key;
                stretch = spread / Portal4Spread;
            }
            else if (m_Portal2Key != 0)
            {
                key = m_Portal2Key;
                stretch = spread / TwinSpacing;
            }

            if (key == 0 || (key != m_TwinKey && (stretch < PortalStretchMin || stretch > PortalStretchMax))) return false;
            // The model's +Z runs across the tracks, its wires either side of the origin.
            m_Placed.Add((key, Matrix4x4.TRS(at, Quaternion.Euler(0f, AssetModels.YawOf(across.xz), 0f), new Vector3(1f, 1f, stretch))));
            return true;
        }

        /// <summary>Whether a street's trolleybus wires are one pair only (one way, or a kerbside lane one way only), and the pair's middle across the street.</summary>
        static bool OneWirePair(CrossSection section, out float offset)
        {
            int forward = Kerbside(section, LaneDirection.Forward), backward = Kerbside(section, LaneDirection.Backward);
            offset = forward >= 0 ? section.LaneOffset(forward) : backward >= 0 ? section.LaneOffset(backward) : 0f;
            return (forward >= 0) != (backward >= 0);
        }

        /// <summary>
        /// A trolleybus bracket pole at the kerb nearer the one wire pair, its
        /// arm stretched along its length to reach the pair. False, with nothing
        /// added, when it would stretch too far: span-wire masts then.
        /// </summary>
        bool AddBracketPole(float3 centre, float3 across, float pair, float footLeft, float footRight)
        {
            float foot = math.abs(pair - footLeft) <= math.abs(pair - footRight) ? footLeft : footRight;
            float stretch = math.abs(pair - foot) / BracketReach;
            if (stretch < BracketStretchMin || stretch > BracketStretchMax) return false;
            float3 toward = across * math.sign(pair - foot);
            float3 at = centre + across * foot;
            at.y = centre.y;
            AddFoot(at);
            m_Placed.Add((m_BracketKey, Matrix4x4.TRS(at, Quaternion.Euler(0f, AssetModels.YawOf(toward.xz), 0f), new Vector3(1f, 1f, stretch))
                                        * Matrix4x4.Translate(new Vector3(0f, 0f, BracketPoleBehindOrigin))));
            return true;
        }

        /// <summary>
        /// A bracket fixed to a tunnel's roof (#34): a cross beam
        /// <see cref="TunnelProfiles.WireSuspension"/> above the highest wire,
        /// and a hanger down to each wire at its tunnel height.
        /// </summary>
        void AddRoofBracket(float3 centre, float3 across, List<(float offset, float height, float stagger)> lines)
        {
            float lo = float.MaxValue, hi = float.MinValue, top = 0f;
            foreach ((float offset, float height, float _) in lines)
            {
                lo = math.min(lo, offset);
                hi = math.max(hi, offset);
                top = math.max(top, TunnelHeight(height) + TunnelProfiles.WireSuspension);
            }

            var up = new float3(0f, top, 0f);
            // Closed all round and upright boxes: they are looked at from below, and a span has no faces that way (#1757).
            m_Builder.AddBar(Mast, centre + across * (lo - 0.5f) + up, centre + across * (hi + 0.5f) + up, 0.06f, 0.06f, ends: true);
            float yaw = math.atan2(across.z, -across.x);
            foreach ((float offset, float height, float _) in lines)
            {
                float3 at = centre + across * offset;
                Post(Mast, at, at.y + TunnelHeight(height), at.y + top, 0.06f, yaw);
            }
        }

        /// <summary>
        /// Tram poles at one station of a street with tram wires only: a centre
        /// pole between two tracks on a reservation (a median, planting or buffer
        /// between them, or track of its own with nothing else on it), its arms
        /// stretched to the tracks; otherwise a side pole for each track at the
        /// nearer of the two feet (offsets across the street), its bracket
        /// stretched to reach it. False, with nothing added, when the pole
        /// models are missing or a bracket would have to stretch too far: the
        /// station then gets span-wire masts.
        /// </summary>
        bool AddTramPoles(float3 centre, float3 across, CrossSection section, float footLeft, float footRight, OpenSquare.Core.Transit.TramStopShape shape, float metres)
        {
            // Where a track runs aside round a platform, the arms reach it there (#1322).
            float OffsetOf(int track) => section.LaneOffset(track) + (shape?.PathShift(track, metres) ?? 0f);
            var tracks = new List<int>();
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.LightRail) tracks.Add(i);
            }

            if (tracks.Count == 0) return false;
            float yawAcross = AssetModels.YawOf(across.xz);
            if (m_TramCentreKey != 0 && tracks.Count == 2 && OnReservation(section, tracks[0], tracks[1]))
            {
                float o0 = OffsetOf(tracks[0]), o1 = OffsetOf(tracks[1]);
                float stretch = math.abs(o1 - o0) * 0.5f / CentreArm;
                if (stretch >= CentreStretchMin && stretch <= CentreStretchMax)
                {
                    float3 at = centre + across * ((o0 + o1) * 0.5f);
                    at.y = centre.y;
                    m_TramPoles.Add((m_TramCentreKey, Matrix4x4.TRS(at, Quaternion.Euler(0f, yawAcross, 0f), new Vector3(1f, 1f, stretch))));
                    return true;
                }
            }

            if (m_TramSideKey == 0) return false;
            var poles = new List<(float foot, float offset)>(tracks.Count);
            bool leftTaken = false, rightTaken = false;
            foreach (int track in tracks)
            {
                float o = OffsetOf(track);
                bool nearerLeft = math.abs(o - footLeft) <= math.abs(o - footRight);
                // One bracket per pole: a second track on the same side takes the far pole if it reaches.
                if (nearerLeft ? leftTaken : rightTaken) nearerLeft = !nearerLeft;
                if (nearerLeft ? leftTaken : rightTaken) return false;
                float foot = nearerLeft ? footLeft : footRight;
                float stretch = math.abs(o - foot) / SideReach;
                if (stretch < SideStretchMin || stretch > SideStretchMax) return false;
                if (nearerLeft) leftTaken = true;
                else rightTaken = true;
                poles.Add((foot, o));
            }

            foreach ((float foot, float o) in poles)
            {
                float3 toward = across * math.sign(o - foot);
                float3 at = centre + across * foot;
                at.y = centre.y;
                AddFoot(at);
                float stretch = math.abs(o - foot) / SideReach;
                // The pole on the foot, its bracket (+Z) over the track, stretched along its length to reach it.
                Matrix4x4 world = Matrix4x4.TRS(at, Quaternion.Euler(0f, AssetModels.YawOf(toward.xz), 0f), new Vector3(1f, 1f, stretch))
                                  * Matrix4x4.Translate(new Vector3(0f, 0f, SidePoleBehindOrigin));
                m_TramPoles.Add((m_TramSideKey, world));
            }

            return true;
        }

        /// <summary>Whether two tram tracks lie on a reservation a centre pole may stand on: nothing that moves between them, and a median, planting or buffer there, or track of its own.</summary>
        static bool OnReservation(CrossSection section, int a, int b)
        {
            bool reserved = section.Network == TrackNetwork.Tram;
            for (int i = math.min(a, b) + 1; i < math.max(a, b); i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type.IsForMovingVehicles()) return false;
                reserved |= type == LaneType.Median || type == LaneType.Planting || type == LaneType.Buffer;
            }

            return reserved;
        }

        /// <summary>A mast at the foot <paramref name="foot"/>, its arm facing the street along <paramref name="towardStreet"/>.</summary>
        void AddMast(float3 foot, float3 towardStreet, float baseY, float boxYaw)
        {
            AddFoot(foot);
            if (m_MastKey != 0)
            {
                float3 origin = foot + towardStreet * MastBehindOrigin;
                m_Masts.Add((new Vector3(origin.x, baseY, origin.z), AssetModels.YawOf(towardStreet.xz)));
            }
            else
            {
                m_Builder.AddBoxAt(Mast, foot, baseY, boxYaw, new float3(0.28f, MastHeight, 0.28f));
            }
        }

        /// <summary>
        /// The wires across a street, as (offset from the centre line, height, zigzag either side):
        /// a contact wire over each tram track; a pair over the kerbside
        /// driving or bus lane each way for trolleybuses.
        /// </summary>
        static List<(float offset, float height, float stagger)> WireLines(CrossSection section)
        {
            var lines = new List<(float, float, float)>();
            if ((section.Overhead & OverheadWires.TramCatenary) != 0)
            {
                for (int i = 0; i < section.Lanes.Count; i++)
                {
                    if (section.Lanes[i].Type == LaneType.LightRail) lines.Add((section.LaneOffset(i), TramWireHeight, TramStagger));
                }
            }

            if ((section.Overhead & OverheadWires.RailCatenary) != 0)
            {
                for (int i = 0; i < section.Lanes.Count; i++)
                {
                    if (section.Lanes[i].Type != LaneType.Rail) continue;
                    lines.Add((section.LaneOffset(i), RailContactHeight, RailStagger));
                    lines.Add((section.LaneOffset(i), RailMessengerHeight, 0f));
                }
            }

            if ((section.Overhead & OverheadWires.Trolleybus) != 0)
            {
                foreach (LaneDirection direction in new[] { LaneDirection.Forward, LaneDirection.Backward })
                {
                    int kerbside = Kerbside(section, direction);
                    if (kerbside >= 0)
                    {
                        float o = section.LaneOffset(kerbside);
                        lines.Add((o - TrolleyWireHalfGap, TrolleyWireHeight, 0f));
                        lines.Add((o + TrolleyWireHalfGap, TrolleyWireHeight, 0f));
                    }
                }
            }

            return lines;
        }

        // ------------------------------------------------ wires through junctions

        /// <summary>The wires over one tram track, one railway track (contact wire and messenger) and one trolleybus run, across its own direction.</summary>
        static readonly List<(float offset, float height, float stagger)> s_TramTurnWires = new List<(float, float, float)> { (0f, TramWireHeight, TramStagger) };
        static readonly List<(float offset, float height, float stagger)> s_RailTurnWires = new List<(float, float, float)> { (0f, RailContactHeight, RailStagger), (0f, RailMessengerHeight, 0f) };
        static readonly List<(float offset, float height, float stagger)> s_TrolleyTurnWires = new List<(float, float, float)> { (-TrolleyWireHalfGap, TrolleyWireHeight, 0f), (TrolleyWireHalfGap, TrolleyWireHeight, 0f) };

        /// <summary>How far apart two tracks' wires are where a frog hangs at a turnout or merge, metres.</summary>
        const float FrogApart = 0.5f;

        /// <summary>
        /// Notes where poles may stand at a node for one segment's end: beyond
        /// the carriageway's edges on both sides of its mouth (on a railway, a
        /// cantilever's reach beyond its outer tracks), on a deck's parapets.
        /// </summary>
        void AddCorners(EntityManager em, Entity entity, Entity node, in RoadSegment segment, in Bezier3 curve, CrossSection section, float tunnelFrom, bool atEnd)
        {
            if (node == Entity.Null) return;
            // A railway crossing a street on the level puts no pole at its mouth, in the road (#1141).
            if (section.Network == TrackNetwork.Rail && m_LevelCrossings.Contains(node)) return;
            float t = atEnd ? 1f : 0f;
            float3 mouth = curve.Position(t), right = curve.Right(t);
            Mount mount = MountAt(em, entity, segment, tunnelFrom, mouth);
            if (mount == Mount.Tunnel || !Reach(section, mount, out float2 reach)) return;
            if (!m_Corners.TryGetValue(node, out List<float3> corners)) m_Corners[node] = corners = new List<float3>();
            // On a pavement too narrow for a pole the corner is on the building's front, for a wall rosette (#1264).
            bool wallLeft = WallAnchored(section, mount, -1f, mouth - right * section.HalfWidth, -right, out float3 frontLeft);
            bool wallRight = WallAnchored(section, mount, 1f, mouth + right * section.HalfWidth, right, out float3 frontRight);
            if (wallLeft) m_WallCorners.Add((node, corners.Count));
            corners.Add(wallLeft ? frontLeft : mouth + right * reach.x);
            if (wallRight) m_WallCorners.Add((node, corners.Count));
            corners.Add(wallRight ? frontRight : mouth + right * reach.y);
        }

        /// <summary>
        /// Whether a span or pull-off wire on one side of a street (<paramref name="side"/>
        /// -1 its left, +1 its right, in its own direction) is fixed to the building's
        /// front rather than a pole (#1264): a street with tram wires, on the ground,
        /// whose pavement on that side is too narrow for a pole
        /// (<see cref="OpenSquare.Core.Rail.TramWireAnchors.OnWall"/>), where such a front stands
        /// in reach (<see cref="OpenSquare.Core.Rail.TramWireAnchors.FrontInReach"/>, #1281): with none, a pole.
        /// Never without the rosette model.
        /// </summary>
        /// <param name="edge">The street's edge on that side, at street level.</param>
        /// <param name="outward">Away from the street there.</param>
        /// <param name="wall">Where the wire is fixed: on the building's front; the street's edge when it is not.</param>
        bool WallAnchored(CrossSection section, Mount mount, float side, float3 edge, float3 outward, out float3 wall)
        {
            wall = edge;
            if (mount != Mount.Ground || !WantsWall(section, side)) return false;
            float2 away = math.normalizesafe(outward.xz);
            float height = edge.y + SpanWireHeight;
            bool front = OpenSquare.Core.Rail.TramWireAnchors.FrontInReach(m_Fronts, edge.xz, away, height, out float distance);
            m_WallAsks.Add((edge.xz, away, height, front ? distance : float.PositiveInfinity));
            if (front) wall = edge + new float3(away.x, 0f, away.y) * distance;
            return front;
        }

        /// <summary>Whether one side of a street leaves no room for a pole, so its wires want a building's front (<see cref="WallAnchored"/>).</summary>
        bool WantsWall(CrossSection section, float side)
        {
            if (m_RosetteKey == 0 || section.Network == TrackNetwork.Rail || section.Lanes.Count == 0) return false;
            if ((section.Overhead & OverheadWires.TramCatenary) == 0) return false;
            float2 kerbs = section.CarriagewayEdges();
            if (math.all(kerbs == float2.zero)) return false;
            LaneType outer = side < 0f ? section.Lanes[0].Type : section.Lanes[section.Lanes.Count - 1].Type;
            float pavement = OpenSquare.Core.Rail.TramWireAnchors.Pavement(section.HalfWidth, side < 0f ? kerbs.x : kerbs.y);
            return OpenSquare.Core.Rail.TramWireAnchors.OnWall(pavement, outer == LaneType.Sidewalk);
        }

        /// <summary>
        /// A wall rosette on the building's front at <paramref name="wall"/> (the
        /// street's edge, at street level <paramref name="baseY"/>), facing the street
        /// along <paramref name="towardStreet"/>, at span-wire height (#1264). Returns
        /// the eye its span or pull-off wire starts from.
        /// </summary>
        float3 AddRosette(float3 wall, float3 towardStreet, float baseY)
        {
            towardStreet = math.normalizesafe(new float3(towardStreet.x, 0f, towardStreet.z), new float3(0f, 0f, 1f));
            float3 origin = new float3(wall.x, baseY + SpanWireHeight, wall.z) + towardStreet * RosetteWallBehindOrigin;
            m_Placed.Add((m_RosetteKey, Matrix4x4.TRS(origin, Quaternion.Euler(0f, AssetModels.YawOf(towardStreet.xz), 0f), Vector3.one)));
            return origin + towardStreet * RosetteEyeBeforeOrigin;
        }

        /// <summary>
        /// Where a pole may stand across a section, left and right of its centre
        /// in its own direction: <see cref="MastFromKerb"/> beyond the
        /// carriageway, a cantilever's reach beyond a railway's outer tracks,
        /// on a deck's parapets. False for a path with no carriageway.
        /// </summary>
        static bool Reach(CrossSection section, Mount mount, out float2 reach)
        {
            if (section.Network == TrackNetwork.Rail)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < section.Lanes.Count; i++)
                {
                    if (section.Lanes[i].Type != LaneType.Rail) continue;
                    lo = math.min(lo, section.LaneOffset(i));
                    hi = math.max(hi, section.LaneOffset(i));
                }

                reach = lo <= hi ? new float2(lo - CantileverReach, hi + CantileverReach) : new float2(-section.HalfWidth, section.HalfWidth);
            }
            else
            {
                float2 kerbs = section.CarriagewayEdges();
                if (math.all(kerbs == float2.zero))
                {
                    reach = default;
                    return false;
                }

                reach = new float2(kerbs.x - MastFromKerb, kerbs.y + MastFromKerb);
            }

            if (mount == Mount.Deck) reach = math.clamp(reach, new float2(-section.HalfWidth + MastFromDeckEdge), new float2(section.HalfWidth - MastFromDeckEdge));
            return true;
        }

        /// <summary>
        /// A support where a line bends through a junction (#1135): a pole on
        /// the outside of the bend, beyond the carriageway or the outer track,
        /// and a pull-off wire across to the wires so they follow the turn. A
        /// bracket on the roof in a tunnel.
        /// </summary>
        void AddPullOff(float3 centre, float3 lineRight, float3 outside, CrossSection section, bool reversed, in Hang hang,
            List<(float offset, float height, float stagger)> wires, List<float3> points)
        {
            Mount mount = hang.Mount;
            if (mount == Mount.Tunnel)
            {
                AddRoofSupport(centre, lineRight, wires, hang);
                return;
            }

            if (!Reach(section, mount, out float2 reach)) reach = new float2(-section.HalfWidth, section.HalfWidth);
            // The section's left and right in the line's own direction.
            if (reversed) reach = -reach.yx;
            float side = math.dot(outside, lineRight) >= 0f ? 1f : -1f;
            bool rail = section.Network == TrackNetwork.Rail;
            // A tram's contact wire round a curve gets a pull-off fitting where the wire pulls it (#1264).
            bool fittings = !rail && (section.Overhead & OverheadWires.TramCatenary) != 0 && (section.Overhead & OverheadWires.Trolleybus) == 0;
            // The section's own side is the line's other one where the line runs it backward.
            if (WallAnchored(section, mount, reversed ? -side : side, centre + lineRight * (side * section.HalfWidth), lineRight * side, out float3 wall))
            {
                HangFrom(AddRosette(wall, -lineRight * side, centre.y), points, fittings);
                return;
            }

            float3 foot = centre + lineRight * (side > 0f ? reach.y : reach.x);
            foot.y = centre.y;
            HangFrom(Pole(foot, -lineRight * side, rail), points, fittings);
        }

        /// <summary>
        /// A pole standing at <paramref name="foot"/> facing <paramref name="toward"/>
        /// (the span pole on a street, a plain mast beside a railway), unless a
        /// support already stands there; the eye its pull-off wires start from.
        /// </summary>
        float3 Pole(float3 foot, float3 toward, bool rail)
        {
            toward = math.normalizesafe(new float3(toward.x, 0f, toward.z), new float3(0f, 0f, 1f));
            if (!FootNear(foot))
            {
                if (rail)
                {
                    m_Builder.AddBoxAt(Mast, foot, foot.y, math.atan2(toward.x, toward.z), new float3(0.3f, MastHeight, 0.3f));
                    AddFoot(foot);
                }
                else
                {
                    AddMast(foot, toward, foot.y, math.atan2(toward.x, toward.z));
                }
            }

            float height = rail ? RailMessengerHeight + 0.8f : SpanWireHeight;
            return foot + toward * (rail ? 0.2f : m_MastKey != 0 ? EyeBeforeMast : 0f) + new float3(0f, height, 0f);
        }

        /// <summary>
        /// A pull-off wire from a pole's eye out over the wires at one support,
        /// and a dropper from it down to each wire; with <paramref name="fittings"/>
        /// (a tram's contact wire, #1264) a pull-off fitting clamped on each wire,
        /// pulled towards the eye.
        /// </summary>
        void HangFrom(float3 eye, List<float3> points, bool fittings = false)
        {
            if (points.Count == 0) return;
            if (fittings && m_PullOffKey != 0)
            {
                foreach (float3 p in points)
                {
                    float3 pull = math.normalizesafe(new float3(eye.x - p.x, 0f, eye.z - p.z), new float3(0f, 0f, 1f));
                    m_Placed.Add((m_PullOffKey, Matrix4x4.TRS(p + pull * PullOffClampBehindOrigin, Quaternion.Euler(0f, AssetModels.YawOf(pull.xz), 0f), Vector3.one)));
                }
            }

            float3 far = points[0];
            foreach (float3 p in points)
            {
                if (math.distancesq(p.xz, eye.xz) > math.distancesq(far.xz, eye.xz)) far = p;
            }

            var end = new float3(far.x, math.max(eye.y, far.y + 0.3f), far.z);
            m_Builder.AddSpan(Wire, eye, end, 0.015f, true);
            float2 run = end.xz - eye.xz;
            float l2 = math.max(1e-6f, math.lengthsq(run));
            foreach (float3 p in points)
            {
                float f = math.saturate(math.dot(p.xz - eye.xz, run) / l2);
                float3 above = math.lerp(eye, end, f);
                if (above.y > p.y + 0.05f) m_Builder.AddSpan(Wire, above, p, 0.01f, true);
            }
        }

        /// <summary>Hangs one support's wires from the nearest corner pole of the junction (putting it up if it is not there yet).</summary>
        void HangFromCorner(Entity node, List<float3> points, bool rail)
        {
            if (points.Count == 0 || !m_Corners.TryGetValue(node, out List<float3> corners) || corners.Count == 0) return;
            int nearest = 0;
            for (int c = 1; c < corners.Count; c++)
            {
                if (math.distancesq(corners[c].xz, points[0].xz) < math.distancesq(corners[nearest].xz, points[0].xz)) nearest = c;
            }

            if (!m_CornerPoles.TryGetValue((node, nearest), out float3 eye))
            {
                float3 centre = float3.zero;
                foreach (float3 c in corners) centre += c;
                centre /= corners.Count;
                // A corner on the building's front takes a wall rosette (#1264), any other a pole.
                eye = !rail && m_WallCorners.Contains((node, nearest))
                    ? AddRosette(corners[nearest], centre - corners[nearest], corners[nearest].y)
                    : Pole(corners[nearest], centre - corners[nearest], rail);
                m_CornerPoles[(node, nearest)] = eye;
            }

            HangFrom(eye, points, !rail);
        }

        /// <summary>
        /// The wires over one way through a junction: along its path in straight
        /// pieces between pull-offs (at its ends, where it meets the lines on
        /// either side, held over the track's centre), each pull-off hung from a
        /// pole at the junction's corners, or a roof bracket in a tunnel. A
        /// railway over a level crossing puts up no pole there, in the road or on
        /// its pavement: its wires span the crossing (#1141). The wires' ends move
        /// by <paramref name="startShift"/> and <paramref name="endShift"/> (<see cref="DrawWires"/>).
        /// Returns where the contact wire meets each support, as drawn.
        /// </summary>
        List<float3> HangTurn(Entity node, NVector3[] samples, List<(float offset, float height, float stagger)> wires, float sweep, bool rail, Mount mount,
            float3 startShift = default, float3 endShift = default, TunnelWires tunnel = default)
        {
            var path = new ContactWireLine(new[] { samples }, false);
            float lowest = float.MaxValue;
            foreach ((float _, float h, float _) in wires) lowest = math.min(lowest, h);
            bool span = rail && m_LevelCrossings.Contains(node) && mount != Mount.Tunnel;
            // In a tunnel the wires are fixed to its roof, at the spacing of its design (#1757).
            bool roofed = mount == Mount.Tunnel && tunnel.Spacing > 0f;
            List<float> stations = path.Stations(roofed ? tunnel.Spacing : rail ? RailMastSpacing : MastSpacing, lowest, 0);
            if (!span) stations = path.PullOffs(stations, Contact(wires), sweep);
            var hangs = new Hang[stations.Count];
            for (int k = 0; k < hangs.Length; k++)
            {
                hangs[k] = roofed ? TunnelHang(tunnel, F(path.PositionAt(stations[k])), Flat(path.RightAt(stations[k])), wires) : mount;
            }

            DrawWires(path, stations, wires, hangs, startShift, endShift);
            for (int k = 1; k + 1 < stations.Count && !span; k++)
            {
                if (mount == Mount.Tunnel) AddRoofSupport(F(path.PositionAt(stations[k])), Flat(path.RightAt(stations[k])), wires, hangs[k]);
                else HangFromCorner(node, WirePoints(path, stations, k, wires, mount), rail);
            }

            var contact = new List<float3>(stations.Count);
            (float offset, float height, float stagger) first = wires[0];
            var wire = new ContactWireLine.Wire(first.offset, first.stagger);
            for (int k = 0; k < stations.Count; k++)
            {
                float3 at = WirePoint(path, stations, k, wire, first.height, hangs[k]);
                float3 shift = k == 0 ? startShift : k == stations.Count - 1 ? endShift : float3.zero;
                if (hangs[k].Fixed) shift.y = 0f;   // not lifted under a tunnel's roof, as it is drawn
                at += shift;
                contact.Add(at);
            }

            return contact;
        }

        /// <summary>One way through a junction that gets wires of its own (#1136, #1149).</summary>
        sealed class TrackTurn
        {
            public int Turn;
            public NVector3[] Path;
            public bool Rail;
            public Mount Mount;

            /// <summary>In a tunnel: how its wires are fixed to the roof (#1757).</summary>
            public TunnelWires Tunnel;
            public float3 StartShift, EndShift;

            /// <summary>Where its contact wire meets its supports, as drawn.</summary>
            public List<float3> Wire;
        }

        /// <summary>A railway switch in a junction's wires: its main and branch ways, whether it is a trailing one (toe at their ends), and how it is wired.</summary>
        struct Turnout
        {
            public int Main, Branch;
            public bool Trailing;
            public ContactWireLine.TurnoutWiring Wiring;
        }

        /// <summary>
        /// The contact wires through every junction of tram or railway track that
        /// a line does not simply run on through (#1136, #1149): one over each
        /// turn the track takes through it, as the lanes have them (straight on,
        /// turning, diverging), so the main line's wire runs on over the switches
        /// and the branch's starts over them, each following its track. At a
        /// railway switch the branch wire is crossed or tangential by the speed
        /// the branch is taken at (<see cref="ContactWireLine.Wiring"/>). Then the
        /// fittings (<see cref="AddTrackFittings"/>).
        /// </summary>
        void AddTrackJunctions(EntityManager em, LaneNetworkSingleton lanes, NativeArray<Entity> entities, NativeArray<RoadSegment> segments, CrossSection[] sections)
        {
            LaneNetwork net = lanes?.Network;
            if (net == null || lanes.Nodes == null || lanes.Segments == null) return;
            var index = new Dictionary<Entity, int>(entities.Length);
            for (int i = 0; i < entities.Length; i++) index[entities[i]] = i;

            // The road segment a lane lies on, if its wires are the game's own (not a landmark deck's).
            int SegmentOf(in NetLane lane) =>
                lane.Segment >= 0 && lane.Segment < lanes.Segments.Length && index.TryGetValue(lanes.Segments[lane.Segment], out int i) && sections[i] != null ? i : -1;

            var drawn = new List<TrackTurn>();
            var turnouts = new List<Turnout>();
            foreach (NetJunction junction in net.Junctions)
            {
                if (junction.Node < 0 || junction.Node >= lanes.Nodes.Length) continue;
                Entity node = lanes.Nodes[junction.Node];
                if (m_Through.Contains(node)) continue;
                drawn.Clear();
                for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
                {
                    NetTurn turn = net.Turns[t];
                    NetLane from = net.Lanes[turn.From], to = net.Lanes[turn.To];
                    if (from.Type != to.Type || !from.Type.IsTrack()) continue;
                    bool rail = from.Type == LaneType.Rail;
                    OverheadWires need = rail ? OverheadWires.RailCatenary : OverheadWires.TramCatenary;
                    if ((from.Overhead & need) == 0 || (to.Overhead & need) == 0) continue;
                    int seg = SegmentOf(from);
                    if (seg < 0 || SegmentOf(to) < 0 || Drawn(drawn, net, turn)) continue;
                    Mount mount = MountAt(em, entities[seg], segments[seg], UndergroundTunnels.TunnelFrom(em, entities[seg]), turn.Curve.Position(0.5f));
                    drawn.Add(new TrackTurn
                    {
                        Turn = t, Path = Sample(turn.Curve, false), Rail = rail, Mount = mount,
                        Tunnel = mount == Mount.Tunnel ? TunnelWiresOf(em, entities[seg], sections[seg]) : default,
                    });
                }

                FindTurnouts(net, drawn, turnouts);
                foreach (TrackTurn way in drawn)
                {
                    way.Wire = HangTurn(node, way.Path, way.Rail ? s_RailTurnWires : s_TramTurnWires, way.Rail ? ContactWireLine.RailSweep : ContactWireLine.TramSweep,
                        way.Rail, way.Mount, way.StartShift, way.EndShift, way.Tunnel);
                }

                AddTrackFittings(net, drawn, turnouts);
            }
        }

        /// <summary>
        /// The railway switches among a junction's ways (two from the same track,
        /// or two onto the same track), each with its branch: the way flagged as
        /// the switch's diverging road, else the later of the two. Each branch
        /// wire's end at its switch moves as its wiring has it (<see cref="ContactWireLine.BranchAtToe"/>).
        /// </summary>
        static void FindTurnouts(LaneNetwork net, List<TrackTurn> drawn, List<Turnout> turnouts)
        {
            turnouts.Clear();
            var moved = new HashSet<(int, bool)>();
            float across = RailStagger * ContactWireLine.DrawnStagger;
            for (int j = 0; j < drawn.Count; j++)
            {
                if (!drawn[j].Rail) continue;
                NetTurn b = net.Turns[drawn[j].Turn];
                for (int i = 0; i < j; i++)
                {
                    if (!drawn[i].Rail) continue;
                    NetTurn a = net.Turns[drawn[i].Turn];
                    bool facing = a.From == b.From && a.To != b.To, trailing = a.To == b.To && a.From != b.From;
                    if (!facing && !trailing) continue;
                    // The branch: the diverging road where the switch says which, else the later way.
                    bool aBranch = a.Diverging && !b.Diverging;
                    int branch = aBranch ? i : j, main = aBranch ? j : i;
                    NetTurn branchTurn = net.Turns[drawn[branch].Turn];
                    var turnout = new Turnout { Main = main, Branch = branch, Trailing = trailing, Wiring = ContactWireLine.Wiring(branchTurn.SpeedLimit) };
                    turnouts.Add(turnout);
                    if (!moved.Add((branch, trailing))) continue;
                    NVector3 shift = ContactWireLine.BranchAtToe(drawn[main].Path, drawn[branch].Path, trailing, turnout.Wiring, across);
                    if (trailing) drawn[branch].EndShift = F(shift);
                    else drawn[branch].StartShift = F(shift);
                }
            }
        }

        /// <summary>Whether a turn's wire is already up: the same track's turn the other way (a two-way single track), or the same ends twice.</summary>
        static bool Drawn(List<TrackTurn> drawn, LaneNetwork net, in NetTurn turn)
        {
            foreach (TrackTurn way in drawn)
            {
                Bezier3 other = net.Turns[way.Turn].Curve;
                bool reverse = math.distancesq(other.A, turn.Curve.D) < 0.04f && math.distancesq(other.D, turn.Curve.A) < 0.04f;
                bool same = math.distancesq(other.A, turn.Curve.A) < 0.04f && math.distancesq(other.D, turn.Curve.D) < 0.04f;
                if (reverse || same) return true;
            }

            return false;
        }

        /// <summary>
        /// The fittings in a junction's tram or railway wires (#1136, #1149): at
        /// a tram's turnout or merge a frog where the two tracks' wires are
        /// <see cref="FrogApart"/> apart; at a railway switch wired crossed a
        /// clamp where the branch wire crosses the main one (a tangential branch
        /// wire never touches it), and a section insulator on the branch wire
        /// where its track lies <see cref="ContactWireLine.InsulatorApart"/> from
        /// the main one (the branch is fed apart: another line, or the other track
        /// of a crossover); a crossing piece where two ways cross; a neutral
        /// section over a turn from one power system to another, in place of the insulator.
        /// </summary>
        void AddTrackFittings(LaneNetwork net, List<TrackTurn> drawn, List<Turnout> turnouts)
        {
            var frogs = new HashSet<(int, bool)>();
            var insulated = new HashSet<(int, bool)>();
            foreach (Turnout s in turnouts)
            {
                TrackTurn main = drawn[s.Main], branch = drawn[s.Branch];
                NetTurn b = net.Turns[branch.Turn];
                float3 along = b.Curve.D - b.Curve.A;
                if (frogs.Add((s.Branch, s.Trailing)) && s.Wiring == ContactWireLine.TurnoutWiring.Crossed)
                {
                    if (ContactWireLine.Crossing(N(branch.Wire), N(main.Wire), out NVector3 clamp))
                        AddFitting(F(clamp) - new float3(0f, RailContactHeight, 0f), along, new float3(0.5f, 0.12f, 1.4f), RailContactHeight);
                    else if (ContactWireLine.Parting(branch.Path, main.Path, FrogApart, s.Trailing, out NVector3 at))
                        AddFitting(F(at), along, new float3(0.5f, 0.12f, 1.4f), FittingHeight(branch, F(at), RailContactHeight));
                }

                if (PowerChanges(net, b) || !insulated.Add((s.Branch, s.Trailing))) continue;
                if (ContactWireLine.Parting(branch.Path, main.Path, ContactWireLine.InsulatorApart, s.Trailing, out NVector3 insulator))
                {
                    AddFitting(F(insulator), along, new float3(0.3f, 0.12f, 1.8f), FittingHeight(branch, F(insulator), RailContactHeight));
                }
            }

            for (int j = 0; j < drawn.Count; j++)
            {
                (int tj, NVector3[] pj, bool rail) = (drawn[j].Turn, drawn[j].Path, drawn[j].Rail);
                NetTurn b = net.Turns[tj];
                float height = rail ? RailContactHeight : TramWireHeight;
                bool turnout = false, merge = false;
                for (int i = 0; i < j; i++)
                {
                    (int ti, NVector3[] pi, bool railI) = (drawn[i].Turn, drawn[i].Path, drawn[i].Rail);
                    if (railI != rail) continue;
                    NetTurn a = net.Turns[ti];
                    float3 along = b.Curve.D - b.Curve.A;
                    if (a.From == b.From && a.To != b.To)
                    {
                        // A tram's turnout: one frog for each way out but the first (a railway's switches are above).
                        if (!rail && !turnout && ContactWireLine.Parting(pj, pi, FrogApart, false, out NVector3 at))
                            AddFitting(F(at), along, new float3(0.5f, 0.12f, 1.4f), FittingHeight(drawn[j], F(at), height));
                        turnout = true;
                    }
                    else if (a.To == b.To && a.From != b.From)
                    {
                        if (!rail && !merge && ContactWireLine.Parting(pj, pi, FrogApart, true, out NVector3 at))
                            AddFitting(F(at), along, new float3(0.5f, 0.12f, 1.4f), FittingHeight(drawn[j], F(at), height));
                        merge = true;
                    }
                    else if (a.From != b.From && a.To != b.To && ContactWireLine.Crossing(pi, pj, out NVector3 cross) && !NearEnds(cross, pi) && !NearEnds(cross, pj))
                    {
                        AddFitting(F(cross), along, new float3(1.1f, 0.1f, 1.1f), FittingHeight(drawn[j], F(cross), height));
                    }
                }

                // Two power systems meet: a neutral section, a length of insulated wire, in the middle of the turn.
                if (rail && PowerChanges(net, b))
                {
                    float3 middle = F(pj[pj.Length / 2]);
                    AddFitting(middle, b.Curve.D - b.Curve.A, new float3(0.25f, 0.15f, 3f), FittingHeight(drawn[j], middle, height));
                }
            }
        }

        static bool PowerChanges(LaneNetwork net, in NetTurn turn) => !net.Lanes[turn.From].Power.Equals(net.Lanes[turn.To].Power);

        static NVector3[] N(List<float3> points)
        {
            var result = new NVector3[points.Count];
            for (int i = 0; i < result.Length; i++) result[i] = N(points[i]);
            return result;
        }

        static bool NearEnds(NVector3 p, NVector3[] path) =>
            NVector3.DistanceSquared(p, path[0]) < 0.25f || NVector3.DistanceSquared(p, path[path.Length - 1]) < 0.25f;

        /// <summary>Notes a support's foot, so a corner pole is not put up on top of it.</summary>
        void AddFoot(float3 foot) => m_Feet.Add(Cell((int)math.floor(foot.x), (int)math.floor(foot.z)));

        /// <summary>Whether a support's foot already stands within about a metre.</summary>
        bool FootNear(float3 foot)
        {
            int x = (int)math.floor(foot.x), z = (int)math.floor(foot.z);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (m_Feet.Contains(Cell(x + dx, z + dz))) return true;
                }
            }

            return false;
        }

        static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;

        static NVector3 N(float3 v) => new NVector3(v.x, v.y, v.z);

        static float3 F(NVector3 v) => new float3(v.X, v.Y, v.Z);
    }
}
