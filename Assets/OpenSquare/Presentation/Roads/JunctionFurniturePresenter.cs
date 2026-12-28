using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// What the player set at junctions, drawn where it stands (#563, #564):
    /// <list type="bullet">
    /// <item>a sign about turning on red at each approach whose
    /// <see cref="ArmSettings.TurnOnRed"/> is set, beside the kerb the traffic
    /// comes up on, facing it: the green arrow where it is allowed (pointing
    /// to the near side), the struck-through arrow where it is forbidden;</item>
    /// <item>modal filters (<see cref="ModalFilterEditor"/>, issue #168) across
    /// the carriageway a little back from the junction: a row of bollards, a bus
    /// gate (its sign each side, the carriageway open between), or a closure
    /// (bollards closer together, the road-closed sign).</item>
    /// <item>speed limit signs where a limit changes (issue #734).</item>
    /// <item>lorry signs where a lorry route or a road closed to lorries starts (issue #736).</item>
    /// </list>
    /// Models from core.europe-signs and core.europe-starter; nothing drawn
    /// without them. Placed again when the road network changes. Reads the
    /// simulation only.
    /// </summary>
    public sealed class JunctionFurniturePresenter : MonoBehaviour
    {
        public const string TurnOnRedModel = "core.europe-signs/turn-on-red", TurnOnRedLeftModel = "core.europe-signs/turn-on-red-lh";
        public const string NoTurnOnRedModel = "core.europe-signs/no-turn-on-red", BusGateModel = "core.europe-signs/bus-gate";
        public const string RoadClosedModel = "core.europe-signs/road-closed", BollardModel = "core.europe-starter/bollard";

        /// <summary>Speed limit signs, followed by the limit in km/h (<see cref="SpeedSignStyles.Vienna"/>).</summary>
        public const string SpeedLimitModel = "core.europe-signs/speed-limit-";

        /// <summary>Lorry signs (issue #736): a route, access only, no lorries; each mirrored where traffic keeps left.</summary>
        public const string LorryRouteModel = "core.europe-signs/lorry-route", NoThroughLorriesModel = "core.europe-signs/no-through-lorries", NoLorriesModel = "core.europe-signs/no-lorries";
        public const string LorryRouteLeftModel = "core.europe-signs/lorry-route-lh", NoThroughLorriesLeftModel = "core.europe-signs/no-through-lorries-lh", NoLorriesLeftModel = "core.europe-signs/no-lorries-lh";

        /// <summary>How far back from the junction's mouth signs and filters stand, metres, and how far outside the carriageway a sign's post is.</summary>
        const float SignBack = 3f, FilterBack = 2f, SignAside = 0.5f;

        /// <summary>Bollards' spacing across the carriageway, metres: wide enough for a bicycle, closer for a closure.</summary>
        const float BollardSpacing = 1.6f, ClosedSpacing = 1.1f;

        readonly ModelSet m_Models = new();
        uint m_BuiltVersion = uint.MaxValue;
        int m_BuiltCatalog = -1;
        ulong m_BuiltLorries;
        readonly GroundWatch m_Ground = new();
        World m_World;
        EntityQuery m_Network;

        /// <summary>Signs and filters placed, for the debug overlay and tests.</summary>
        public int SignCount { get; private set; }
        public int FilterCount { get; private set; }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Furniture);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            if (world != m_World)
            {
                m_World = world;
                m_Network = em.CreateEntityQuery(typeof(RoadNetwork));
                m_BuiltVersion = uint.MaxValue;
            }

            // Signs and bollards stand on the ground: placed again when disasters or terraforming move it (#838),
            // only when it moved where they read it (issue #1028).
            TerrainMap map = MapSession.Current;
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if (m_Network.TryGetSingleton(out RoadNetwork network) && (network.Version != m_BuiltVersion || LaneNetworkSystem.LorryBanStamp() != m_BuiltLorries || AssetCatalog.Generation != m_BuiltCatalog || m_Ground.Moved(map))
                && (m_BuiltVersion == uint.MaxValue || !OpenSquare.Simulation.Roads.RoadImport.Holding(em)))
            {
                m_BuiltVersion = network.Version;
                m_BuiltCatalog = AssetCatalog.Generation;
                m_BuiltLorries = LaneNetworkSystem.LorryBanStamp(); // orders change without the roads' version
                using (m_Ground.Watching(map)) Build(em);
            }

            m_Models.Draw();
        }

        /// <summary>Whether traffic keeps left on a road (#1729): its signs stand on the drivers' side of it.</summary>
        static bool KeepsLeft(EntityManager em, Entity segment) => SegmentSides.Of(em, segment).Road == Core.Setup.TrafficSide.Left;

        static uint Key(string fullId) => AssetCatalog.Current?.Find(fullId)?.Key ?? 0;

        void Build(EntityManager em)
        {
            m_Models.Clear();
            SignCount = FilterCount = 0;
            // The region kit's models where it names them (#962, [models]); a left-hand turn-on-red sign stays the game's own.
            uint allowedLeft = Key(TurnOnRedLeftModel), allowedRight = Key(Core.Regions.RegionKitCatalog.Model("turn_on_red", TurnOnRedModel));
            uint forbidden = Key(Core.Regions.RegionKitCatalog.Model("no_turn_on_red", NoTurnOnRedModel));
            uint busGate = Key(Core.Regions.RegionKitCatalog.Model("bus_gate", BusGateModel)), closed = Key(Core.Regions.RegionKitCatalog.Model("road_closed", RoadClosedModel));
            uint bollard = Key(Core.Regions.RegionKitCatalog.Model("bollard", BollardModel));

            // Turning on red: per approach, from the junctions' arm settings.
            using (EntityQuery nodes = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>(), ComponentType.ReadOnly<JunctionArmSetting>()))
            using (NativeArray<Entity> entities = nodes.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity node in entities)
                {
                    foreach (JunctionArmSetting a in em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true))
                    {
                        if (a.Arm.TurnOnRed == TurnOnRedSign.None || !Mouth(em, node, a.Segment, out Approach ap)) continue;
                        bool leftHand = KeepsLeft(em, a.Segment);
                        uint key = a.Arm.TurnOnRed != TurnOnRedSign.Allowed ? forbidden : leftHand ? allowedLeft : allowedRight;
                        if (key == 0) continue;
                        // Traffic comes up on its right (left, where it keeps left): the sign stands outside that edge, facing it.
                        float offset = leftHand ? ap.Carriageway.y + SignAside : ap.Carriageway.x - SignAside;
                        AddSign(key, ap.End + ap.Away * SignBack + ap.Right * offset, ap.Away, ap.Lift);
                    }
                }
            }

            // Modal filters: across the carriageway, a little back from the junction.
            foreach ((Entity segment, Entity node, VehicleMask stopped) in ModalFilterEditor.All(em))
            {
                ModalFilterKind kind = ModalFilters.KindOf(stopped);
                if (kind == ModalFilterKind.None || !Mouth(em, node, segment, out Approach ap)) continue;
                float3 at = ap.End + ap.Away * FilterBack;
                FilterCount++;
                if (kind == ModalFilterKind.BusGate)
                {
                    // A bus gate: its sign at both kerbs, the carriageway left open for the buses.
                    if (busGate == 0) continue;
                    AddSign(busGate, at + ap.Right * (ap.Carriageway.x - SignAside), ap.Away, ap.Lift);
                    AddSign(busGate, at + ap.Right * (ap.Carriageway.y + SignAside), -ap.Away, ap.Lift);
                    continue;
                }

                // Bollards (and a closure, closer together under the road-closed sign), people and bicycles between.
                float spacing = kind == ModalFilterKind.Closed ? ClosedSpacing : BollardSpacing;
                float width = ap.Carriageway.y - ap.Carriageway.x;
                int count = math.max(2, (int)math.floor(width / spacing) + 1);
                if (bollard != 0)
                {
                    for (int i = 0; i < count; i++)
                    {
                        float o = math.lerp(ap.Carriageway.x + 0.3f, ap.Carriageway.y - 0.3f, i / (float)(count - 1));
                        float3 p = at + ap.Right * o;
                        p.y = MapSession.GroundHeight(p.x, p.z) + ap.Lift;
                        m_Models.Add(bollard, (Vector3)p, AssetModels.YawOf(ap.Away.xz));
                    }
                }

                if (kind == ModalFilterKind.Closed && closed != 0) AddSign(closed, at + ap.Right * (ap.Carriageway.x - SignAside), ap.Away, ap.Lift);
            }

            PlaceSpeedSigns(em);
            PlaceLorrySigns(em); // #736
            PlaceTrackRestrictionBoards(em); // a board at each end of a speed restriction on railway track (#1002)
        }

        /// <summary>
        /// Speed limit signs (issue #734), from the roads as they are: at a
        /// junction, a road whose limit none of the others there has is signed
        /// for the traffic turning into it (<see cref="SpeedZones.NeedsSign"/>).
        /// The look of the signs is the place's (<see cref="SpeedSignStyles.InForce"/>); nothing is drawn for a limit the style has no model of.
        /// </summary>
        void PlaceSpeedSigns(EntityManager em)
        {
            var keys = new Dictionary<string, uint>();
            SpeedSignStyle style = SpeedSignStyles.InForce(Core.Setup.DisplayUnits.System);
            var arms = new List<(Entity segment, CrossSection section)>();
            var others = new List<float>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>(), ComponentType.ReadOnly<NodeSegment>());
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity node in nodes)
            {
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                if (buffer.Length < 2) continue;
                arms.Clear();
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity segment = buffer[i].Segment;
                    if (!em.Exists(segment)) continue;
                    CrossSection section = SegmentCrossSection.Read(em, segment);
                    if (section != null && section.Network == TrackNetwork.Road && section.Class != RoadClass.Footway) arms.Add((segment, section));
                }

                for (int i = 0; i < arms.Count; i++)
                {
                    others.Clear();
                    for (int j = 0; j < arms.Count; j++)
                    {
                        if (j != i) others.Add(arms[j].section.SpeedLimit);
                    }

                    float limit = arms[i].section.SpeedLimit;
                    bool leftHand = KeepsLeft(em, arms[i].segment);
                    if (style.LaneSigns) PlaceLaneSigns(em, node, arms[i].segment, arms[i].section, style, keys, leftHand); // issue #923
                    if (!SpeedZones.NeedsSign(limit, others)) continue;
                    // Entering a zone with a plate of its own is signed with it; any other limit with the style's round or rectangular sign.
                    string model = style.ZoneModelFor(limit, others) ?? style.ModelFor(limit);
                    if (model == null) continue;
                    if (!keys.TryGetValue(model, out uint key)) keys[model] = key = Key(model);
                    if (key == 0 || !Mouth(em, node, arms[i].segment, out Approach ap) || !MayEnter(em, node, arms[i].segment, arms[i].section)) continue;
                    // Traffic turning in heads away from the junction on its right (left, where it keeps left): the sign stands there, facing it.
                    float offset = leftHand ? ap.Carriageway.x - SignAside : ap.Carriageway.y + SignAside;
                    AddSign(key, ap.End + ap.Away * SignBack + ap.Right * offset, -ap.Away, ap.Lift);
                }
            }
        }

        /// <summary>How far behind a speed limit sign a lorry sign stands, metres.</summary>
        const float LorrySignStep = 2f;

        /// <summary>
        /// Lorry signs (issue #736): at a junction, a road that closes to lorries, or to through ones,
        /// some lorries there could drive into, and a lorry route where it starts or leaves other
        /// roads, for the traffic turning in (<see cref="LorryBans.NeedsSign"/>).
        /// </summary>
        void PlaceLorrySigns(EntityManager em)
        {
            (uint route, uint access, uint none) SignsFor(bool leftHand) => (
                Key(Core.Regions.RegionKitCatalog.Model("lorry_route", leftHand ? LorryRouteLeftModel : LorryRouteModel)),
                Key(Core.Regions.RegionKitCatalog.Model("no_through_lorries", leftHand ? NoThroughLorriesLeftModel : NoThroughLorriesModel)),
                Key(Core.Regions.RegionKitCatalog.Model("no_lorries", leftHand ? NoLorriesLeftModel : NoLorriesModel)));
            (uint route, uint access, uint none) keepingRight = SignsFor(false), keepingLeft = SignsFor(true);
            bool routes = LaneNetworkSystem.AnyLorryRoute(em);
            var arms = new List<(Entity segment, CrossSection section, LorryBan ban)>();
            var others = new List<LorryBan>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>(), ComponentType.ReadOnly<NodeSegment>());
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity node in nodes)
            {
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                if (buffer.Length < 2) continue;
                arms.Clear();
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity segment = buffer[i].Segment;
                    if (!em.Exists(segment)) continue;
                    CrossSection section = SegmentCrossSection.Read(em, segment);
                    if (section == null || section.Network != TrackNetwork.Road || section.Class == RoadClass.Footway) continue;
                    arms.Add((segment, section, LaneNetworkSystem.LorryBanOf(em, segment, section, routes)));
                }

                for (int i = 0; i < arms.Count; i++)
                {
                    others.Clear();
                    for (int j = 0; j < arms.Count; j++)
                    {
                        if (j != i) others.Add(arms[j].ban);
                    }

                    if (!LorryBans.NeedsSign(arms[i].ban, others)) continue;
                    bool leftHand = KeepsLeft(em, arms[i].segment);
                    (uint route, uint access, uint none) = leftHand ? keepingLeft : keepingRight;
                    uint key = arms[i].ban switch { LorryBan.Route => route, LorryBan.ExceptAccess => access, _ => none };
                    if (key == 0 || !Mouth(em, node, arms[i].segment, out Approach ap) || !MayEnter(em, node, arms[i].segment, arms[i].section)) continue;
                    float offset = leftHand ? ap.Carriageway.x - SignAside : ap.Carriageway.y + SignAside;
                    AddSign(key, ap.End + ap.Away * (SignBack + LorrySignStep) + ap.Right * offset, -ap.Away, ap.Lift);
                }
            }
        }

        /// <summary>How far into a stretch of railway its speed board stands, metres, and how far outside the formation.</summary>
        const float BoardBack = 6f, BoardAside = 1f;

        /// <summary>
        /// Speed boards at each end of a speed restriction on railway track
        /// (#1002, <see cref="TrackRestrictions.NeedsBoard"/>): where a stretch is
        /// entered at another speed than the railways it comes from, a board of
        /// its speed stands beside it a little in, on the side trains run on,
        /// facing them; so one where a restriction starts and the line speed's
        /// where it ends. The board is the region kit in force's, or the plain
        /// one in the player's units (<see cref="Core.Rail.RailBoardStyles.InForce"/>), of that speed or the highest below it; nothing is drawn
        /// for a speed below its lowest.
        /// </summary>
        void PlaceTrackRestrictionBoards(EntityManager em)
        {
            var keys = new Dictionary<string, uint>();
            Core.Rail.RailBoardStyle boards = Core.Rail.RailBoardStyles.InForce(Core.Setup.DisplayUnits.System);
            var arms = new List<(Entity segment, float kmh)>();
            var others = new List<float>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>(), ComponentType.ReadOnly<NodeSegment>());
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity node in nodes)
            {
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                if (buffer.Length < 2) continue;
                arms.Clear();
                bool restricted = false;
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity segment = buffer[i].Segment;
                    if (!em.Exists(segment)) continue;
                    CrossSection section = SegmentCrossSection.Read(em, segment);
                    if (section == null || section.Network != TrackNetwork.Rail) continue;
                    restricted |= TrackRestrictions.OfKmh(section) > 0f;
                    arms.Add((segment, TrackRestrictions.EffectiveKmh(section)));
                }

                if (!restricted || arms.Count < 2) continue;
                for (int i = 0; i < arms.Count; i++)
                {
                    others.Clear();
                    for (int j = 0; j < arms.Count; j++)
                    {
                        if (j != i) others.Add(arms[j].kmh);
                    }

                    if (!TrackRestrictions.NeedsBoard(arms[i].kmh, true, others)) continue;
                    string model = boards.ModelFor(arms[i].kmh);
                    if (model == null) continue;
                    if (!keys.TryGetValue(model, out uint key)) keys[model] = key = Key(model);
                    if (key == 0 || !TrackMouth(em, node, arms[i].segment, out float3 end, out float3 away, out float halfWidth, out float lift)) continue;
                    // Trains entering head away from the node: the board stands on their running side, facing them.
                    float3 right = Bezier3.RightOf(away);
                    float side = SegmentSides.Of(em, arms[i].segment).HeavyRail != Core.Setup.TrafficSide.Right ? -1f : 1f; // #1729
                    AddSign(key, end + away * BoardBack + right * side * (halfWidth + BoardAside), -away, lift);
                }
            }
        }

        /// <summary>Where a railway meets a node, looking away from it: its end, which way it leaves, its half width and how high its deck stands; false where it is in a tunnel.</summary>
        static bool TrackMouth(EntityManager em, Entity node, Entity segment, out float3 end, out float3 away, out float halfWidth, out float lift)
        {
            end = away = float3.zero;
            halfWidth = lift = 0f;
            if (!em.HasComponent<RoadSegment>(segment)) return false;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (s.Start != node && s.End != node) return false;
            bool atStart = s.Start == node;
            float3 d = RoadGeometry.ArmDirection(s.Curve, atStart);
            away = math.normalizesafe(new float3(d.x, 0f, d.z), new float3(0f, 0f, 1f));
            float t = atStart ? s.StartT : s.EndT;
            end = s.Curve.Position(t);
            halfWidth = SegmentCrossSection.HalfWidth(em, segment);
            if (MapSession.HasMap)
            {
                float ground = MapSession.GroundHeight(end.x, end.z);
                if (s.InTunnelAt(t, ground, OpenSquare.Simulation.Underground.UndergroundTunnels.TunnelFrom(em, segment))) return false;
                if (KeptBridges.OnStructure(em, segment, s, t, ground)) lift = end.y - ground;
            }

            return true;
        }

        /// <summary>
        /// Lane speed signs (issue #923), where the style's convention has them: each lane traffic
        /// enters the road by that is signed otherwise than the road gets a sign of its own limit,
        /// standing at the kerb on the drivers' side, one behind the other in lane order from the kerb out.
        /// </summary>
        void PlaceLaneSigns(EntityManager em, Entity node, Entity segment, CrossSection section, SpeedSignStyle style,
            Dictionary<string, uint> keys, bool leftHand)
        {
            if (!section.HasLaneRules) return;
            bool atStart = em.GetComponentData<RoadSegment>(segment).Start == node;
            var entering = new List<int>();
            var limits = new List<float>();
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if ((lane.Type == LaneType.Driving || lane.Type == LaneType.Bus) &&
                    lane.Direction == (atStart ? LaneDirection.Forward : LaneDirection.Backward))
                {
                    entering.Add(i);
                    limits.Add(section.LaneSpeedLimit(i));
                }
            }

            List<int> signed = SpeedZones.LaneSigns(section.SpeedLimit, limits);
            if (signed.Count == 0 || !Mouth(em, node, segment, out Approach ap)) return;
            // From the kerb out: the lanes nearest the drivers' kerb first.
            bool kerbFirst = atStart != leftHand;
            float offset = leftHand ? ap.Carriageway.x - SignAside : ap.Carriageway.y + SignAside;
            for (int k = 0; k < signed.Count; k++)
            {
                int n = kerbFirst ? signed[signed.Count - 1 - k] : signed[k];
                string model = style.ModelFor(limits[n]);
                if (model == null) continue;
                if (!keys.TryGetValue(model, out uint key)) keys[model] = key = Key(model);
                if (key == 0) continue;
                AddSign(key, ap.End + ap.Away * (SignBack + LaneSignStep * (k + 1)) + ap.Right * offset, -ap.Away, ap.Lift);
            }
        }

        /// <summary>How far apart lane speed signs stand along the road, metres.</summary>
        const float LaneSignStep = 4f;

        /// <summary>Whether some lane of the road leaves the junction: no sign for those who may not turn in (a one-way street's far end).</summary>
        static bool MayEnter(EntityManager em, Entity node, Entity segment, CrossSection section)
        {
            bool atStart = em.GetComponentData<RoadSegment>(segment).Start == node;
            foreach (LaneSpec lane in section.Lanes)
            {
                if ((lane.Type == LaneType.Driving || lane.Type == LaneType.Bus) &&
                    lane.Direction != (atStart ? LaneDirection.Backward : LaneDirection.Forward))
                {
                    return true;
                }
            }

            return false;
        }

        void AddSign(uint key, float3 at, float3 facing, float lift = 0f)
        {
            at.y = MapSession.GroundHeight(at.x, at.z) + lift;
            // A sign's face is its +Z: turned to the drivers who come up to it.
            m_Models.Add(key, (Vector3)at, AssetModels.YawOf(math.normalizesafe(facing.xz, new float2(0f, 1f))));
            SignCount++;
        }

        /// <summary>Where a road meets a junction, looking away from it: its end, which way it leaves, its right, and its carriageway's edges across it.</summary>
        struct Approach
        {
            public float3 End, Away, Right;
            public float2 Carriageway;

            /// <summary>How far the road stands above the ground at its end, metres: a viaduct's deck; 0 on the ground.</summary>
            public float Lift;
        }

        static bool Mouth(EntityManager em, Entity node, Entity segment, out Approach ap)
        {
            ap = default;
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (s.Start != node && s.End != node) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section == null || section.Network != TrackNetwork.Road) return false;
            bool atStart = s.Start == node;
            float2 cw = section.CarriagewayEdges();
            if (math.all(cw == float2.zero)) return false;
            float3 d = RoadGeometry.ArmDirection(s.Curve, atStart);
            ap.Away = math.normalizesafe(new float3(d.x, 0f, d.z), new float3(0f, 0f, 1f));
            ap.Right = Bezier3.RightOf(ap.Away);
            float t = atStart ? s.StartT : s.EndT;
            ap.End = s.Curve.Position(t);
            // Furniture does not stand on the ground above a tunnelled road (#1152), and stands on a viaduct's deck.
            if (MapSession.HasMap)
            {
                float ground = MapSession.GroundHeight(ap.End.x, ap.End.z);
                if (s.InTunnelAt(t, ground, OpenSquare.Simulation.Underground.UndergroundTunnels.TunnelFrom(em, segment))) return false;
                if (KeptBridges.OnStructure(em, segment, s, t, ground)) ap.Lift = ap.End.y - ground;
            }

            // Looking away from the junction, a segment's right side is its left at its End.
            ap.Carriageway = atStart ? cw : -cw.yx;
            return true;
        }
    }
}
