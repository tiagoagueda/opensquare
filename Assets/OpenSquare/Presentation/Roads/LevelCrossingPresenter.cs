using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Barriers and lights at level crossings, for each road arm on its own:
    /// one barrier per carriageway, over the lanes coming up to the track
    /// (<see cref="CrossingBarriers"/>, #1141), so a divided road has one each
    /// side of its median; the post stands on the side traffic comes up on, a
    /// metre and a half back from where the arm meets the junction (so clear of
    /// the track however the road and the railway cross), and the boom is
    /// square to that arm. A footpath across a railway crosses on the level
    /// between staggered gates; a road across tram track of its own gets a
    /// signal and a warning sign on each approach, its red lamps flashing while
    /// a tram is near. Booms come down over a few seconds when the trains'
    /// service closes the crossing (<see cref="BusService.CrossingClosed"/>) and
    /// go up again after; the red lights flash while it is closed. Each
    /// barrier is the post and arm of core.europe-railways/level-crossing
    /// (<see cref="CrossingBarrierModel"/>), the arm stretched to the road's
    /// width; plain boxes stand in while the model loads or without the pack.
    /// Reads the simulation only.
    /// </summary>
    public sealed class LevelCrossingPresenter : MonoBehaviour
    {
        const float SetBack = 1.5f, PostAside = 0.7f, PivotHeight = 1.05f, BoomSeconds = 6f;

        static readonly Color PostColor = new(0.55f, 0.56f, 0.58f), BoomWhite = new(0.95f, 0.95f, 0.93f), BoomRed = new(0.85f, 0.12f, 0.1f), LightRed = new(1f, 0.12f, 0.08f);

        /// <summary>One barrier: where its post stands, which way the boom reaches, how long it is, and the junction it closes.</summary>
        struct Barrier
        {
            public float3 Post;
            public float3 Across;
            public float3 Toward;
            public float Length;
            public int Junction;
        }

        readonly List<Barrier> m_Barriers = new();

        /// <summary>A road's signal at tram track of its own: where it stands, which way it faces, and the crossing it guards (#1141).</summary>
        struct TramSignal
        {
            public float3 Post;
            public float3 Away;
            public float3 Crossing;
        }

        readonly List<TramSignal> m_TramSignals = new();
        readonly List<System.Numerics.Vector2> m_Trams = new();

        /// <summary>The footbridge model (#436), and the footbridges where footpaths cross railways and motorways (<see cref="AddFootbridge"/>).</summary>
        public const string FootbridgeModel = "core.europe-railways/footbridge";
        readonly ModelSet m_Footbridges = new();
        uint m_FootbridgeKey;
        readonly Dictionary<int, float> m_Lowered = new();
        uint m_BuiltVersion;
        readonly GroundWatch m_Ground = new();
        TrafficNetwork m_For;
        Mesh m_Cube;
        readonly CrossingBarrierModel m_Model = new();
        readonly List<Matrix4x4> m_Posts = new(), m_White = new(), m_Red = new(), m_Lights = new();

        /// <summary>What stands still, built with the barriers: footpath gates and tram crossing signals (#1141).</summary>
        readonly List<Matrix4x4> m_StillGrey = new(), m_StillWhite = new(), m_StillDark = new();
        static readonly Color SignalDark = new(0.08f, 0.08f, 0.09f);
        readonly List<CrossingBarriers.Strip> m_Strips = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];
        readonly HashSet<int> m_Junctions = new();
        World m_QueryWorld;
        EntityQuery m_NetworkQuery;

        void Awake() => m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.LevelCrossings);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            TrafficSim sim = TrafficSystem.Of(world);
            BusService trains = TransportSystem.Of(world)?.Buses;
            // Posts and footbridges stand on the ground: placed again when disasters or terraforming move it (#838),
            // where they read it (issue #1028).
            TerrainMap map = MapSession.Current;
            if (m_QueryWorld != world)
            {
                // One query kept for the world, not one made and thrown away every frame (issue #1124).
                m_QueryWorld = world;
                m_NetworkQuery = em.CreateEntityQuery(typeof(RoadNetwork));
            }

            EntityQuery q = m_NetworkQuery;
            {
                // Every road at once: that waits for a city import's last batch of streets (issue #1100).
                if (q.TryGetSingleton(out RoadNetwork network) && (network.Version != m_BuiltVersion || sim?.Network != m_For || m_Ground.Moved(map))
                    && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
                {
                    m_BuiltVersion = network.Version;
                    m_For = sim?.Network;
                    using (m_Ground.Watching(map)) Build(em, sim?.Network);
                }
            }

            m_Footbridges.Draw();
            m_Posts.Clear();
            m_White.Clear();
            m_Red.Clear();
            m_Lights.Clear();
            float dt = Time.deltaTime;
            bool flash = (Time.time % 1f) < 0.5f;
            bool model = m_Barriers.Count > 0 && m_Model.Ready();
            foreach (Barrier b in m_Barriers)
            {
                bool closed = b.Junction >= 0 && trains != null && trains.CrossingClosed(b.Junction);
                m_Lowered.TryGetValue(b.Junction, out float lowered);
                // Lights flash in turn from the moment the crossing closes until its booms are up again.
                if (model) m_Model.Add(b.Post, b.Across, b.Toward, b.Length, lowered, closed || lowered > 0.01f, flash);
                else Draw(b, lowered, closed || lowered > 0.01f, flash);
            }

            // Lower or raise each crossing's booms towards its state.
            HashSet<int> junctions = m_Junctions;
            junctions.Clear();
            foreach (Barrier b in m_Barriers) junctions.Add(b.Junction);
            foreach (int j in junctions)
            {
                bool closed = j >= 0 && trains != null && trains.CrossingClosed(j);
                m_Lowered.TryGetValue(j, out float lowered);
                m_Lowered[j] = math.clamp(lowered + (closed ? dt : -dt) / BoomSeconds, 0f, 1f);
            }

            Render(m_Posts, PostColor, true);
            Render(m_White, BoomWhite, true);
            Render(m_Red, BoomRed, true);
            LightTramSignals(sim, flash);
            Render(m_Lights, LightRed, false);
            Render(m_StillGrey, PostColor, true);
            Render(m_StillWhite, BoomWhite, true);
            Render(m_StillDark, SignalDark, true);
            m_Model.Render();
        }

        /// <summary>The stand-in barrier of boxes, while the model loads.</summary>
        void Draw(in Barrier b, float lowered, bool lightsOn, bool flash)
        {
            float3 up = new float3(0f, 1f, 0f);
            m_Posts.Add(Matrix4x4.TRS(b.Post + up * (PivotHeight * 0.5f + 0.1f), Quaternion.identity, new Vector3(0.2f, PivotHeight + 0.2f, 0.2f)));

            // The boom swings in the vertical plane of the arm's width: straight up when open, flat across when down.
            float angle = math.radians(88f) * (1f - lowered);
            float3 along = b.Across * math.cos(angle) + up * math.sin(angle);
            float3 pivot = b.Post + up * PivotHeight;
            Quaternion turn = Quaternion.LookRotation(along, math.abs(math.dot(along, up)) > 0.99f ? (Vector3)b.Across : (Vector3)up);
            const int stripes = 6;
            for (int i = 0; i < stripes; i++)
            {
                float a = b.Length * i / stripes, c = b.Length * (i + 1) / stripes;
                float3 middle = pivot + along * ((a + c) * 0.5f);
                (i % 2 == 0 ? m_Red : m_White).Add(Matrix4x4.TRS(middle, turn, new Vector3(0.09f, 0.09f, c - a)));
            }

            // Two lamps on a bar across the post's top, flashing in turn.
            if (lightsOn)
            {
                m_Lights.Add(Matrix4x4.TRS(b.Post + up * 2.1f + b.Across * (flash ? 0.25f : -0.25f), Quaternion.identity, Vector3.one * 0.22f));
            }
        }

        /// <summary>
        /// Barriers for every road arm of every junction where railway track and
        /// road meet on the level, gates where a footpath does, and signals where
        /// a road crosses tram track of its own.
        /// </summary>
        void Build(EntityManager em, TrafficNetwork network)
        {
            m_Barriers.Clear();
            m_TramSignals.Clear();
            m_Footbridges.Clear();
            m_StillGrey.Clear();
            m_StillWhite.Clear();
            m_StillDark.Clear();
            m_FootbridgeKey = AssetCatalog.Current?.Find(FootbridgeModel)?.Key ?? 0;
            bool leftHand = Core.Setup.GameSetup.Current?.TrafficSides.Road == Core.Setup.TrafficSide.Left;
            using EntityQuery nodes = em.CreateEntityQuery(typeof(RoadNode), typeof(NodeSegment));
            using NativeArray<Entity> entities = nodes.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadNode> data = nodes.ToComponentDataArray<RoadNode>(Allocator.Temp);
            HashSet<int> crossings = network != null ? BusService.LevelCrossings(network) : null;
            for (int i = 0; i < entities.Length; i++)
            {
                DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(entities[i], isReadOnly: true);
                bool rail = false, road = false, tram = false;
                foreach (NodeSegment a in arms)
                {
                    TrackNetwork kind = SegmentCrossSection.Read(em, a.Segment).Network;
                    rail |= kind == TrackNetwork.Rail;
                    road |= kind == TrackNetwork.Road;
                    tram |= kind == TrackNetwork.Tram;
                }

                AddFootbridge(em, arms, entities[i], data[i].Position);
                if (!road || (!rail && !tram)) continue;

                int junction = rail ? Nearest(network, crossings, data[i].Position) : -1;
                foreach (NodeSegment a in arms)
                {
                    CrossSection section = SegmentCrossSection.Read(em, a.Segment);
                    if (section.Network != TrackNetwork.Road) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(a.Segment);
                    bool atStart = s.Start == entities[i];
                    float3 end = s.Curve.Position(atStart ? s.StartT : s.EndT);
                    float3 away = math.normalizesafe(new float3(RoadGeometry.ArmDirection(s.Curve, atStart).x, 0f, RoadGeometry.ArmDirection(s.Curve, atStart).z));
                    float3 right = Bezier3.RightOf(away);
                    CrossSection seen = atStart ? section : section.Reversed();
                    if (section.Class == RoadClass.Footway || math.all(seen.CarriagewayEdges() == float2.zero))
                    {
                        // A footpath crosses a railway between staggered gates (a tram track it crosses freely).
                        if (rail) AddGates(end, away, right, seen.HalfWidth);
                        continue;
                    }

                    foreach ((float left, float rightEdge) in CrossingBarriers.Spans(StripsOf(seen)))
                    {
                        // Traffic comes up to the crossing on its right (left, where it keeps left): the post stands outside that edge.
                        float postOffset = leftHand ? rightEdge + PostAside : left - PostAside;
                        float3 post = end + away * SetBack + right * postOffset;
                        post.y = MapSession.GroundHeight(post.x, post.z);
                        if (!rail)
                        {
                            AddTramSignal(post, away, data[i].Position);
                            continue;
                        }

                        m_Barriers.Add(new Barrier
                        {
                            Post = post,
                            Across = leftHand ? -right : right,
                            Toward = away,
                            Length = (rightEdge - left) + PostAside - 0.2f,
                            Junction = junction,
                        });
                    }
                }
            }
        }

        /// <summary>The strips of a road arm seen from the crossing, for <see cref="CrossingBarriers.Spans"/>.</summary>
        List<CrossingBarriers.Strip> StripsOf(CrossSection seen)
        {
            m_Strips.Clear();
            for (int k = 0; k < seen.Lanes.Count; k++)
            {
                LaneSpec lane = seen.Lanes[k];
                float2 edges = seen.LaneEdges(k);
                LaneType t = lane.Type;
                m_Strips.Add(new CrossingBarriers.Strip
                {
                    Left = edges.x,
                    Right = edges.y,
                    Carriageway = t == LaneType.Driving || t == LaneType.Bus || t == LaneType.Biking || t == LaneType.Parking || t == LaneType.SharedLeftTurn ||
                                  t == LaneType.LightRail || t == LaneType.Construction || t == LaneType.Shoulder,
                    Moving = t.IsForMovingVehicles(),
                    // Seen from the crossing, forward is away from it.
                    Approaching = lane.Direction != LaneDirection.Forward,
                });
            }

            return m_Strips;
        }

        /// <summary>Two fence panels across a footpath, staggered, so people walk round them and look along the line (#1141).</summary>
        void AddGates(float3 end, float3 away, float3 right, float half)
        {
            if (half <= 0.2f) return;
            Quaternion across = Quaternion.LookRotation((Vector3)right, Vector3.up);
            for (int g = 0; g < 2; g++)
            {
                float from = g == 0 ? -half : -half * 0.35f, to = g == 0 ? half * 0.35f : half;
                float3 at = end + away * (SetBack + g * 1.4f) + right * ((from + to) * 0.5f);
                at.y = MapSession.GroundHeight(at.x, at.z);
                m_StillWhite.Add(Matrix4x4.TRS(at + new float3(0f, 1f, 0f), across, new Vector3(0.06f, 0.08f, to - from)));
                m_StillWhite.Add(Matrix4x4.TRS(at + new float3(0f, 0.55f, 0f), across, new Vector3(0.06f, 0.06f, to - from)));
                foreach (float o in new[] { from, to })
                {
                    float3 foot = end + away * (SetBack + g * 1.4f) + right * o;
                    foot.y = MapSession.GroundHeight(foot.x, foot.z);
                    m_StillGrey.Add(Matrix4x4.TRS(foot + new float3(0f, 0.52f, 0f), Quaternion.identity, new Vector3(0.08f, 1.04f, 0.08f)));
                }
            }
        }

        /// <summary>A signal for the road where it crosses tram track of its own, with a warning sign under it, facing the traffic coming up (#1141).</summary>
        void AddTramSignal(float3 post, float3 away, float3 crossing)
        {
            m_TramSignals.Add(new TramSignal { Post = post, Away = away, Crossing = crossing });
            Quaternion facing = Quaternion.LookRotation((Vector3)away, Vector3.up);
            m_StillGrey.Add(Matrix4x4.TRS(post + new float3(0f, 1.4f, 0f), Quaternion.identity, new Vector3(0.12f, 2.8f, 0.12f)));
            m_StillDark.Add(Matrix4x4.TRS(post + new float3(0f, 2.55f, 0f) + away * 0.12f, facing, new Vector3(0.32f, 0.6f, 0.18f)));
            m_StillWhite.Add(Matrix4x4.TRS(post + new float3(0f, 1.8f, 0f) + away * 0.08f, facing, new Vector3(0.65f, 0.65f, 0.03f)));
        }

        /// <summary>
        /// The two red lamps of each tram crossing's signals, flashing in turn
        /// while a tram is near (<see cref="CrossingBarriers.TramNear"/>): the
        /// simulation keeps no state for these crossings, so the trams' own
        /// positions light them (#1141).
        /// </summary>
        void LightTramSignals(TrafficSim sim, bool flash)
        {
            if (m_TramSignals.Count == 0 || sim == null) return;
            m_Trams.Clear();
            IReadOnlyList<int> active = sim.Active;
            for (int i = 0; i < active.Count; i++)
            {
                TrafficAgent agent = sim.Agents[active[i]];
                if (agent.Finished || agent.Mode != TravelMode.Tram) continue;
                PaintedTraffic.Pose(sim, agent, out float3 position, out _);
                m_Trams.Add(new System.Numerics.Vector2(position.x, position.z));
            }

            if (m_Trams.Count == 0) return;
            float3 up = new float3(0f, 1f, 0f);
            foreach (TramSignal signal in m_TramSignals)
            {
                if (!CrossingBarriers.TramNear(m_Trams, new System.Numerics.Vector2(signal.Crossing.x, signal.Crossing.z))) continue;
                // Upper and lower lamp on the signal's face, towards the traffic coming up.
                float3 lamp = signal.Post + up * (flash ? 2.7f : 2.4f) + signal.Away * 0.23f;
                m_Lights.Add(Matrix4x4.TRS(lamp, Quaternion.LookRotation((Vector3)signal.Away, Vector3.up), new Vector3(0.2f, 0.2f, 0.04f)));
            }
        }

        /// <summary>
        /// A footbridge (#436, core.europe-railways/footbridge, its span along
        /// its +Z) where a footpath crosses a motorway or trunk road on the
        /// level: a node met by two or more footway arms and such a road, the
        /// bridge along the first footway arm, its stairs on either side. Drawn
        /// only: the path still crosses on the level. Across a railway the path
        /// is drawn crossing on the level between gates instead, as people
        /// walk it (#1141): one or the other, never both.
        /// </summary>
        void AddFootbridge(EntityManager em, DynamicBuffer<NodeSegment> arms, Entity node, float3 at)
        {
            if (m_FootbridgeKey == 0) return;
            int footways = 0;
            bool crossed = false;
            float3 along = float3.zero;
            foreach (NodeSegment a in arms)
            {
                CrossSection section = SegmentCrossSection.Read(em, a.Segment);
                if (section == null) continue;
                if (section.Network == TrackNetwork.Road && section.Class == RoadClass.Footway)
                {
                    if (footways++ == 0)
                    {
                        RoadSegment s = em.GetComponentData<RoadSegment>(a.Segment);
                        float3 d = RoadGeometry.ArmDirection(s.Curve, s.Start == node);
                        along = math.normalizesafe(new float3(d.x, 0f, d.z));
                    }
                }
                else if (section.Network == TrackNetwork.Road && (section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk))
                {
                    crossed = true;
                }
            }

            if (footways < 2 || !crossed || math.lengthsq(along) < 1e-6f) return;
            at.y = MapSession.GroundHeight(at.x, at.z);
            m_Footbridges.Add(m_FootbridgeKey, (Vector3)at, AssetModels.YawOf(along.xz));
        }

        /// <summary>The traffic's level crossing at a node's position (-1 when the traffic has none there yet).</summary>
        static int Nearest(TrafficNetwork network, HashSet<int> crossings, float3 at)
        {
            if (network == null || crossings == null) return -1;
            int best = -1;
            float bestDistance = 400f; // 20 m
            foreach (int j in crossings)
            {
                float d = math.distancesq(network.Intersections[j].Position.xz, at.xz);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = j;
                }
            }

            return best;
        }

        void Render(List<Matrix4x4> matrices, Color color, bool lit)
        {
            if (matrices.Count == 0) return;
            var parameters = new RenderParams(lit ? CityMaterials.Lit(color) : CityMaterials.Unlit(color))
            {
                shadowCastingMode = lit ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = lit,
            };
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }

    /// <summary>
    /// A level-crossing barrier from the model of
    /// core.europe-railways/level-crossing, for the views that put barriers on
    /// the game's own roads (<see cref="LevelCrossingPresenter"/>,
    /// <see cref="MovableBridgePresenter"/>): only one of its two posts (the
    /// declared part <c>crossing-post</c>, with its lights, St Andrew's cross
    /// and barrier machine) and the arm nested in it (<c>barrier</c>, hinged
    /// at the machine), never its road and track. The arm is turned up about
    /// its hinge as it rises and stretched along its length to the road's
    /// width; the red lamps flash in turn over the model's lenses. Drawn
    /// instanced; a few dozen at most.
    /// </summary>
    public sealed class CrossingBarrierModel
    {
        public const string ModelId = "core.europe-railways/level-crossing";
        const string PostNode = "crossing-post", ArmNode = "barrier";

        /// <summary>The arm's angle when up, degrees (as the boxes it replaces), and the model's arm length when none is measured, metres.</summary>
        const float OpenDegrees = 88f, DefaultReach = 4.15f;

        /// <summary>The model's two red lenses, in the post's frame (lights facing its -Z), and the size of the lit disc drawn over one.</summary>
        static readonly Vector3 LensLeft = new(-0.35f, 2.6f, -0.155f), LensRight = new(0.35f, 2.6f, -0.155f), LensDisc = new(0.27f, 0.27f, 0.02f);
        static readonly Color LightRed = new(1f, 0.12f, 0.08f);

        struct Piece
        {
            public Mesh Mesh;
            public int SubMesh;
            public Material Material;
            public Matrix4x4 Rel;     // the part in the post's frame (for the arm: its hinge frame)
            public bool Arm;
            public List<Matrix4x4> Queue;
        }

        readonly List<Piece> m_Pieces = new();
        readonly List<Matrix4x4> m_Lamps = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];
        AssetModel m_From;
        uint m_Key;
        int m_Catalog = -1;
        float m_Reach = DefaultReach;
        Mesh m_Disc;

        /// <summary>Whether the model is loaded and has a post and its arm (starts loading it otherwise).</summary>
        public bool Ready()
        {
            if (AssetCatalog.Current == null) return false;
            if (m_Catalog != AssetCatalog.Generation)
            {
                m_Catalog = AssetCatalog.Generation;
                m_Key = AssetCatalog.Current.Find(ModelId)?.Key ?? 0;
                m_From = null;
                m_Pieces.Clear();
            }

            if (m_Key == 0 || !AssetModels.TryGet(m_Key, out AssetModel model)) return false;
            if (model != m_From)
            {
                m_From = model;
                Extract(model);
            }

            return m_Pieces.Count > 0;
        }

        /// <summary>Takes the -Z approach's post (lights facing -Z, its arm reaching -X over the lane) and its arm from the model.</summary>
        void Extract(AssetModel model)
        {
            m_Pieces.Clear();
            bool found = false;
            Matrix4x4 post = Matrix4x4.identity;
            foreach (AssetModel.Part part in model.Parts)
            {
                if (part.Node == PostNode && (!found || part.Local.m23 < post.m23))
                {
                    post = part.Local;
                    found = true;
                }
            }

            if (!found) return;
            Matrix4x4 toPost = post.inverse;
            bool arm = false;
            float reach = 0f;
            foreach (AssetModel.Part part in model.Parts)
            {
                bool isPost = part.Node == PostNode && Same(part.Local, post);
                bool isArm = part.Node == ArmNode && part.OuterNode == PostNode && Same(part.OuterPivot, post);
                if ((!isPost && !isArm) || part.Mesh == null || part.Material == null) continue;
                m_Pieces.Add(new Piece { Mesh = part.Mesh, SubMesh = part.SubMesh, Material = part.Material, Rel = toPost * part.Local, Arm = isArm, Queue = new List<Matrix4x4>() });
                if (isArm)
                {
                    arm = true;
                    reach = Mathf.Max(reach, -part.Mesh.bounds.min.x);
                }
            }

            if (!arm) m_Pieces.Clear();
            m_Reach = reach > 0.5f ? reach : DefaultReach;
        }

        static bool Same(in Matrix4x4 a, in Matrix4x4 b) => ((Vector3)a.GetColumn(3) - (Vector3)b.GetColumn(3)).sqrMagnitude < 1e-4f;

        /// <summary>
        /// Queues a barrier: its post's foot, the way its arm reaches when down,
        /// the way the oncoming traffic is (the lights face it), the arm's length
        /// from the hinge, how far it is down (0 up to 1 down), and its lamps.
        /// </summary>
        public void Add(float3 post, float3 across, float3 toward, float length, float lowered, bool lightsOn, bool flash)
        {
            float3 back = -new float3(toward.x, 0f, toward.z);
            if (math.lengthsq(back) < 1e-6f) back = math.cross(new float3(0f, 1f, 0f), across);
            Quaternion facing = Quaternion.LookRotation((Vector3)math.normalize(back), Vector3.up);
            Matrix4x4 world = Matrix4x4.TRS(post, facing, Vector3.one);
            // The model's arm reaches the post's -X; where the road wants it the other way, it turns round on its hinge.
            bool turned = Vector3.Dot(facing * Vector3.left, (Vector3)across) < 0f;
            Matrix4x4 arm = (turned ? Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) : Matrix4x4.identity)
                            * Matrix4x4.Rotate(Quaternion.AngleAxis(-OpenDegrees * (1f - math.saturate(lowered)), Vector3.forward))
                            * Matrix4x4.Scale(new Vector3(math.max(0.2f, length) / m_Reach, 1f, 1f));
            foreach (Piece p in m_Pieces)
            {
                p.Queue.Add(p.Arm ? world * p.Rel * arm : world * p.Rel);
            }

            if (lightsOn)
            {
                m_Lamps.Add(world * Matrix4x4.TRS(flash ? LensRight : LensLeft, Quaternion.identity, LensDisc));
            }
        }

        /// <summary>Draws what was queued this frame, and clears it.</summary>
        public void Render()
        {
            foreach (Piece p in m_Pieces)
            {
                Draw(p.Mesh, p.SubMesh, p.Queue, new RenderParams(p.Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true });
                p.Queue.Clear();
            }

            if (m_Lamps.Count > 0)
            {
                if (m_Disc == null) m_Disc = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                Draw(m_Disc, 0, m_Lamps, new RenderParams(CityMaterials.Unlit(LightRed)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false });
                m_Lamps.Clear();
            }
        }

        void Draw(Mesh mesh, int subMesh, List<Matrix4x4> matrices, RenderParams parameters)
        {
            if (mesh == null || matrices.Count == 0) return;
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(mesh, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, mesh, subMesh, m_Buffer, count);
            }
        }
    }
}
