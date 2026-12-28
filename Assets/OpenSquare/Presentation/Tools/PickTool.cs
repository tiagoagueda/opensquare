using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Transport;
using OpenSquare.Presentation.Underground;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Pick from the world (issue #694): the key left of 1 takes up the tool,
    /// with its options, for whatever is under the cursor: a prop or tree
    /// (and its heading), a public service building, a parking, stop, depot
    /// or station (its heading and levels, #828), a utility facility, a dam
    /// (its type), a balloon field or airship mast, an underground mall, a ferry, cable car or ski run (their type), the snow guns' pump house (a run with snowmaking), a transit line drawn on the lines map (selected in its panel), a utility line, a road or track (its cross-section, how it meets the ground and
    /// its bridge type) or, on open ground, the painted zone. It only chooses
    /// a tool: nothing in the city changes. A scenario's or a role's lock
    /// puts the tool down again, as for its toolbar button.
    /// </summary>
    public sealed class PickTool : MonoBehaviour
    {
        /// <summary>How near a utility line the cursor must be, metres.</summary>
        const float LineReach = 3f;

        /// <summary>How near a prop's middle the cursor must be when it is smaller than that, metres.</summary>
        const float PropReach = 1.5f;

        /// <summary>How far past a road's edge still picks it, and how far its centre line is searched for, metres.</summary>
        const float RoadMargin = 1f, RoadSearch = 40f;

        /// <summary>How near a dam's wall the cursor must be, metres.</summary>
        const float DamReach = 10f;

        /// <summary>
        /// Selects a drawn transit line and opens the lines panel on it, as a click on the lines map does. Set by the panel
        /// (the UI assembly, which this one cannot call); null while there is none.
        /// </summary>
        public static System.Action<NamedLineKind, int> OpenLine;

        readonly List<PickCandidate> m_Candidates = new List<PickCandidate>();
        readonly List<System.Action> m_Takes = new List<System.Action>();

        /// <summary>
        /// The key's name on the player's keyboard layout: the one left of 1
        /// (` on a US layout), found by where it is.
        /// </summary>
        public static string KeyName
        {
            get
            {
                string name = Keyboard.current?.backquoteKey.displayName;
                return string.IsNullOrEmpty(name) ? "`" : name;
            }
        }

        // The tools it can take up, looked for once (the HUD asks for the hint line every frame).
        static RoadTool s_Road;
        static ZoningTool s_Zoning;
        static ServiceTool s_Service;
        static PropTool s_Prop;
        static UtilityTool s_Utility;
        static TransportTool s_Transport;
        static DamTool s_Dam;
        static AirTourTool s_AirTour;
        static MallTool s_Mall;
        static FerryTool s_Ferry;
        static RopewayTool s_Ropeway;
        static SkiRunTool s_SkiRun;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Road = null;
            s_Zoning = null;
            s_Service = null;
            s_Prop = null;
            s_Utility = null;
            s_Transport = null;
            s_Dam = null;
            s_AirTour = null;
            s_Mall = null;
            s_Ferry = null;
            s_Ropeway = null;
            s_SkiRun = null;
            OpenLine = null;
        }

        static T Tool<T>(ref T kept) where T : MonoBehaviour
        {
            if (kept == null) kept = FindAnyObjectByType<T>();
            return kept;
        }

        /// <summary>The line about the key under the hint of a tool it can pick, while one is on; null otherwise.</summary>
        public static string HintLine()
        {
            RoadTool road = Tool(ref s_Road);
            ZoningTool zoning = Tool(ref s_Zoning);
            ServiceTool service = Tool(ref s_Service);
            PropTool prop = Tool(ref s_Prop);
            UtilityTool utility = Tool(ref s_Utility);
            TransportTool transport = Tool(ref s_Transport);
            DamTool dam = Tool(ref s_Dam);
            AirTourTool airTour = Tool(ref s_AirTour);
            MallTool mall = Tool(ref s_Mall);
            FerryTool ferry = Tool(ref s_Ferry);
            RopewayTool ropeway = Tool(ref s_Ropeway);
            SkiRunTool skiRun = Tool(ref s_SkiRun);
            bool on = road != null && road.CurrentMode != RoadTool.Mode.None || zoning != null && zoning.CurrentMode != ZoningTool.Mode.None ||
                      service != null && service.CurrentMode != ServiceTool.Mode.None || prop != null && prop.CurrentMode != PropTool.Mode.None ||
                      utility != null && utility.IsActive || transport != null && transport.IsActive || dam != null && dam.IsActive ||
                      // The special tools the key takes too (M13 w3 E3).
                      airTour != null && airTour.IsActive || mall != null && mall.Armed || ferry != null && ferry.IsActive ||
                      ropeway != null && ropeway.IsActive || skiRun != null && skiRun.IsActive;
            // TRANSLATORS: A text in the pick tool. {0} is the key name
            return on ? Translations.T("{0} picks the tool for what is under the cursor.", KeyName) : null;
        }

        void Update()
        {
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (keyboard == null || !keyboard.backquoteKey.wasPressedThisFrame || !ToolCoordinator.PlainKeys(keyboard)) return;
            Mouse mouse = Mouse.current;
            World world = World.DefaultGameObjectInjectionWorld;
            Camera camera = Camera.main;
            if (mouse == null || camera == null || world == null || !world.IsCreated || !MapSession.HasMap) return;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            PickAt(world.EntityManager, hit);
        }

        /// <summary>Takes up the tool for what is at a point on the ground; false when there is nothing to pick.</summary>
        public bool PickAt(EntityManager em, float3 ground)
        {
            m_Candidates.Clear();
            m_Takes.Clear();
            AddProps(em, ground.xz);
            AddService(em, ground.xz);
            AddTransport(em, ground);
            AddUtilities(em, ground);
            AddDam(ground.xz);
            AddSpecialTools(em, ground);
            AddRoad(em, ground);
            AddZone(ground.xz);
            int chosen = PickChoice.Choose(m_Candidates);
            if (chosen >= 0) m_Takes[chosen]();
            return chosen >= 0;
        }

        void Add(PickKind kind, float distance, System.Action take)
        {
            m_Candidates.Add(new PickCandidate(kind, distance));
            m_Takes.Add(take);
        }

        void AddProps(EntityManager em, float2 point)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            PropTool tool = FindAnyObjectByType<PropTool>();
            if (catalog == null || tool == null) return;
            TrafficSide side = GameSetup.Current?.TrafficSides.Road ?? TrafficSide.Right;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                CatalogAsset asset = catalog.Find(placed.AssetKey);
                AssetDefinition d = asset?.Definition;
                // A structure that declares its parts (a landmark bridge) covers roads and water: not picked.
                if (d == null || d.Clearance != null || !PlaceAssetsCommand.CanPlace(d)) continue;
                float distance = math.distance(point, placed.Position);
                bool under = distance <= PropReach ||
                             d.WidthMetres > 0 && d.DepthMetres > 0 &&
                             ServiceTool.Footprint(new float3((float)d.WidthMetres, 0f, (float)d.DepthMetres), placed.Position, placed.Yaw).Contains(point, 0.5f);
                // Only what the props menu offers today.
                if (!under || !AssetCatalog.FitsSide(asset, side) || !AssetCalendar.Offered(asset)) continue;
                string id = asset.FullId;
                float yaw = placed.Yaw;
                Add(PickKind.Prop, distance, () =>
                {
                    tool.Pick(id);
                    // In a row the heading is the turn from the row's direction, not the prop's own.
                    if (tool.CurrentMode == PropTool.Mode.Single) tool.SetYaw(yaw);
                });
            }
        }

        void AddService(EntityManager em, float2 point)
        {
            ServiceTool tool = FindAnyObjectByType<ServiceTool>();
            int id = tool != null ? ServiceTool.BuildingAt(em, point) : 0;
            if (id == 0 || !ServiceBuildings.TryFind(em, id, out _, out ServiceBuilding building)) return;
            ServiceType type = ServiceRegistry.Current.Find(building.TypeKey);
            if (type == null) return;
            Add(PickKind.ServiceBuilding, math.distance(point, building.Position), () => tool.Pick(type.Id));
        }

        void AddTransport(EntityManager em, float3 ground)
        {
            TransportTool tool = FindAnyObjectByType<TransportTool>();
            Entity found = tool != null ? TransportEditor.FindFacility(em, ground, 0.5f) : Entity.Null;
            if (found == Entity.Null) return;
            TransportFacility f = em.GetComponentData<TransportFacility>(found);
            string id = f.Type.ToString();
            TransportFacilityType type = TransportCatalog.Type(id);
            // A station or depot below ground only while the underground shows, as for buried lines.
            if (type == null || type.IsUndergroundStation && UndergroundView.Mode == UndergroundViewMode.Off) return;
            float yaw = f.Yaw;
            int levels = f.Levels;
            // An old goods yard: the ready-made terminal that took its tile's place (#1363).
            if (type.IsFreightYard && Core.Freight.TerminalLayouts.Preset(type).Count > 0 && FindAnyObjectByType<FreightTool>() is FreightTool freight)
            {
                Add(PickKind.TransportFacility, TransportEditor.DistanceToRect(f.Footprint(type), ground.xz), () => freight.PickPreset(id));
                return;
            }

            Add(PickKind.TransportFacility, TransportEditor.DistanceToRect(f.Footprint(type), ground.xz), () => tool.Pick(id, yaw, levels));
        }

        void AddDam(float2 point)
        {
            DamTool tool = FindAnyObjectByType<DamTool>();
            Dam dam = tool != null ? DamSession.At(point, DamReach) : null;
            if (dam == null || dam.Xs == null || dam.Xs.Length == 0) return;
            float nearest = float.MaxValue;
            for (int i = 0; i < dam.Xs.Length; i++) nearest = math.min(nearest, math.distance(point, new float2(dam.Xs[i], dam.Zs[i])));
            DamType type = dam.Type;
            Add(PickKind.Dam, nearest, () => tool.PickType(type));
        }

        /// <summary>
        /// The tools of their own that put something at a point (#828): a balloon field or airship mast takes up the air tour
        /// tool at its type; an underground mall, seen only while the underground shows, the mall tool at its type and levels.
        /// </summary>
        void AddSpecialTools(EntityManager em, float3 ground)
        {
            AirTourTool airTour = FindAnyObjectByType<AirTourTool>();
            if (airTour != null)
            {
                int number = AirTourEditor.SiteNear(em, ground, 0f);
                Entity site = number == 0 ? Entity.Null : AirTourEditor.FindSite(em, number);
                if (site != Entity.Null)
                {
                    AirTourSite s = em.GetComponentData<AirTourSite>(site);
                    string id = s.TypeId;
                    Add(PickKind.AirTourSite, math.distance(ground.xz, s.Position.xz), () => airTour.SelectBuild(id));
                }
            }

            AddLines(em, ground);

            MallTool mallTool = FindAnyObjectByType<MallTool>();
            if (mallTool == null || UndergroundView.Mode == UndergroundViewMode.Off) return;
            Entity mallEntity = UndergroundMallEditor.Find(em, ground, 0.5f);
            if (mallEntity == Entity.Null) return;
            UndergroundMall mall = em.GetComponentData<UndergroundMall>(mallEntity);
            string mallId = mall.Type.ToString();
            MallType mallType = UndergroundMalls.Type(mallId);
            if (mallType == null) return;
            int levels = mall.Levels;
            Add(PickKind.UndergroundMall, TransportEditor.DistanceToRect(mall.Footprint(mallType), ground.xz), () =>
            {
                mallTool.Arm(mallId);
                mallTool.Levels = levels;
            });
        }

        /// <summary>
        /// A ferry line's pier or way, a cable car's station or tower and a ski run take up their tool at their type
        /// (M13 w3 E3), as the airship mast does. A line is drawn on the map, so it is found the way its tool finds it to remove it.
        /// </summary>
        void AddLines(EntityManager em, float3 ground)
        {
            FerryTool ferry = FindAnyObjectByType<FerryTool>();
            int ferryNumber = ferry != null ? FerryEditor.LineNear(em, ground, LineReach) : 0;
            Entity ferryLine = ferryNumber == 0 ? Entity.Null : FerryEditor.FindLine(em, ferryNumber);
            if (ferryLine != Entity.Null)
            {
                string id = em.GetComponentData<FerryLine>(ferryLine).Type.ToString();
                Add(PickKind.FerryLine, 0f, () => ferry.SelectBuild(id));
            }

            RopewayTool ropeway = FindAnyObjectByType<RopewayTool>();
            int ropewayNumber = ropeway != null ? RopewayEditor.LineNear(em, ground, LineReach) : 0;
            Entity ropewayLine = ropewayNumber == 0 ? Entity.Null : RopewayEditor.FindLine(em, ropewayNumber);
            if (ropewayLine != Entity.Null)
            {
                string id = em.GetComponentData<CableCarLine>(ropewayLine).TypeId;
                Add(PickKind.CableCarLine, 0f, () => ropeway.SelectBuild(id));
            }

            SkiRunTool skiRun = FindAnyObjectByType<SkiRunTool>();
            int runNumber = skiRun != null ? SkiRunEditor.RunNear(em, ground, LineReach) : 0;
            Entity runEntity = runNumber == 0 ? Entity.Null : SkiRunEditor.FindRun(em, runNumber);
            if (runEntity != Entity.Null)
            {
                bool snowmaking = em.GetComponentData<SkiRun>(runEntity).Snowmaking;
                Add(PickKind.SkiRun, 0f, () => skiRun.SelectBuild(snowmaking));
            }

            // The snow guns' pump house at the foot of a run with snowmaking: a thing of its own, apart from the run.
            if (skiRun != null)
            {
                foreach ((Entity e, SkiRun run) in SkiRunEditor.Runs(em))
                {
                    if (!run.Snowmaking) continue;
                    List<float3> points = SkiRunEditor.Points(em, e);
                    if (points.Count == 0) continue;
                    float distance = TransportEditor.DistanceToRect(SkiRunEditor.PumpHouse(points[points.Count - 1]), ground.xz);
                    if (distance <= 0.5f) Add(PickKind.SnowGun, distance, () => skiRun.SelectBuild(true));
                }
            }

            // A line drawn on the lines map (so only while the map shows, as buried lines need their view): its panel opens on it.
            if (OpenLine != null && LineMapView.Pick(ground, out NamedLineKind kind, out int number, LineReach))
            {
                System.Action<NamedLineKind, int> open = OpenLine;
                Add(PickKind.TransitLine, 0f, () => open(kind, number));
            }
        }

        void AddUtilities(EntityManager em, float3 ground)
        {
            UtilityTool tool = FindAnyObjectByType<UtilityTool>();
            if (tool == null) return;
            Entity facility = UtilityEditor.FindFacility(em, ground, 1f);
            if (facility != Entity.Null)
            {
                UtilityFacility f = em.GetComponentData<UtilityFacility>(facility);
                string id = f.Type.ToString();
                if (UtilityCatalog.Facility(id) != null)
                {
                    Add(PickKind.UtilityFacility, math.distance(f.Position.xz, ground.xz), () => tool.PickType(id, f.Yaw));
                }
            }

            Entity found = UtilityEditor.FindLine(em, ground, LineReach);
            // A landmark's pipe or cable bridge is not the player's to draw.
            if (found == Entity.Null || em.HasComponent<LandmarkUtilityRun>(found)) return;
            UtilityLine line = em.GetComponentData<UtilityLine>(found);
            string lineId = line.Type.ToString();
            LineType type = UtilityCatalog.Line(lineId);
            if (type == null) return;
            // What cannot be seen is not picked: buried lines need a utility's map mode or the underground view.
            if (!type.Overhead && UtilityView.Overlay == UtilityOverlay.Off && UndergroundView.Mode == UndergroundViewMode.Off) return;
            float distance = UtilityEditor.DistanceToSegmentXZ(ground, em.GetComponentData<UtilityPoint>(line.A).Position,
                em.GetComponentData<UtilityPoint>(line.B).Position, out _);
            Add(PickKind.UtilityLine, distance, () => tool.PickType(lineId));
        }

        void AddRoad(EntityManager em, float3 ground)
        {
            RoadTool tool = FindAnyObjectByType<RoadTool>();
            if (tool == null) return;
            Entity found = RoadNetworkEditor.FindSegment(em, ground, RoadSearch, out float t);
            if (found == Entity.Null) return;
            RoadSegment segment = em.GetComponentData<RoadSegment>(found);
            CrossSection section = RoadNetworkEditor.InHand(em, found);   // #1729: laid out for the map, as any road in hand
            float distance = math.distance(segment.Curve.Position(t).xz, ground.xz);
            if (distance > section.HalfWidth + RoadMargin) return;
            // A tunnel is picked only while the underground shows.
            if (UndergroundView.Mode == UndergroundViewMode.Off && segment.InTunnelAt(t, MapSession.GroundHeight(ground.x, ground.z), UndergroundTunnels.TunnelFrom(em, found))) return;
            RoadBridgeSpan main = default;   // the span that makes the bridge what it is, not the approach it starts with
            bool bridged = false;
            if (em.HasBuffer<RoadBridgeSpan>(found))
            {
                DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(found, true);
                foreach (RoadBridgeSpan span in spans)
                {
                    if (!bridged || span.Type.Demand() > main.Type.Demand()) main = span;
                    bridged = true;
                }
            }

            Add(PickKind.Road, distance, () =>
            {
                RoadTool.Section = section;
                RoadTool.SetVertical(segment.Vertical);
                RoadTool.ChooseBridge(bridged ? PickChoice.StyleOf(main.Type) : BridgeStyle.Auto, main.Form);
                RoadTool.Piers = main.Pier;
                // Straight or curved stays as it was; from any other mode, straight.
                tool.SetMode(tool.CurrentMode == RoadTool.Mode.CurvedRoad ? RoadTool.Mode.CurvedRoad : RoadTool.Mode.StraightRoad);
            });
        }

        void AddZone(float2 point)
        {
            ZoningTool tool = FindAnyObjectByType<ZoningTool>();
            TerrainMap map = MapSession.Current;
            if (tool == null || !map.Definition.Contains(point)) return;
            ZoneRules zone = ZoningMap.ZoneAt(map, point);
            if (zone == null) return;
            Add(PickKind.Zone, 0f, () => tool.SetMode(ZoningTool.Mode.Paint, zone.Id));
        }
    }
}
