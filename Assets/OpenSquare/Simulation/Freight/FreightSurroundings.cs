using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The buildings, public roads and passenger platforms near ground where dangerous goods would be loaded or stored (#1363): the other way
    /// round of <see cref="FreightZones"/>, with the same distances. Collected once for a drawing, judged stretch by stretch.
    /// </summary>
    sealed class FreightSurroundings
    {
        struct Road
        {
            public Bezier3 Curve;
            public bool Separate;
            public float HalfWidth;
        }

        struct PlatformThere
        {
            public List<PlatformZone.Piece> Pieces;
            public bool Separate;
        }

        readonly List<PlatformThere> m_Platforms = new List<PlatformThere>();
        readonly List<Rect2> m_Buildings = new List<Rect2>();
        readonly List<Road> m_Roads = new List<Road>();
        readonly HazardSite[] m_Site = new HazardSite[1];
        float4 m_Near;
        AirportPlan m_OwnPlan;
        Airport m_Own;

        /// <param name="now">Where the place stands already (a resize): what is too near to that is not asked about again. Only where it has dangerous goods now: without them it kept no distance.</param>
        /// <param name="ownPlan">For an airport's fuel (#1728): its plan; its parts and the station in its terminal do not count.</param>
        /// <param name="own">That airport, where it stands.</param>
        /// <param name="platforms">Whether passenger platforms count too (#1728).</param>
        public static FreightSurroundings Of(EntityManager em, List<Rect2> ground, List<HazardSite> now, AirportPlan ownPlan = null, Airport own = null, bool platforms = true)
        {
            var s = new FreightSurroundings { m_OwnPlan = ownPlan, m_Own = own };
            if (ground.Count == 0) return s;
            float4 all = ground[0].Bounds();
            foreach (Rect2 r in ground)
            {
                float4 b = r.Bounds();
                all = new float4(math.min(all.xy, b.xy), math.max(all.zw, b.zw));
            }

            float reach = FreightPlaceRules.Current.DangerousZone.Preferred + 0.1f;
            s.m_Near = new float4(all.xy - reach, all.zw + reach);
            s.AddBuildings(em);
            s.AddRoads(em);
            if (platforms) s.AddPlatforms(em);
            if (now != null)
            {
                now = now.FindAll(n => n.Classes != 0);
                s.m_Buildings.RemoveAll(b => HazardZones.Building(b, now).IsRefused);
                s.m_Roads.RemoveAll(r => HazardZones.Road(r.Curve, r.Curve.A.y, r.Curve.D.y, r.Separate, r.HalfWidth, now).IsRefused);
                s.m_Platforms.RemoveAll(p => now.Exists(n => PlatformZone.Judge(p.Pieces, p.Separate, n).IsRefused));
            }

            return s;
        }

        // Any class will do: the zone is one for all.
        static HazardSite Dangerous(HazardSite s)
        {
            s.Classes |= HazardSources.JetFuel;
            return s;
        }

        /// <summary>The worst that stands near one piece of ground with dangerous goods, in the words of who draws them.</summary>
        public Judgement Judge(in Rect2 ground)
        {
            m_Site[0] = Dangerous(new HazardSite { Footprint = ground, GroundY = MapSession.GroundHeight(ground.Centre.x, ground.Centre.y) });
            Judgement worst = Judgement.Ok;
            foreach (Rect2 b in m_Buildings) worst = Judgement.Worst(worst, HazardZones.Building(b, m_Site));
            foreach (Road r in m_Roads) worst = Judgement.Worst(worst, HazardZones.Road(r.Curve, r.Curve.A.y, r.Curve.D.y, r.Separate, r.HalfWidth, m_Site));
            Judgement platform = Judgement.Ok;
            foreach (PlatformThere p in m_Platforms) platform = Judgement.Worst(platform, PlatformZone.Judge(p.Pieces, p.Separate, m_Site[0]));
            return Judgement.Worst(Said(worst, FreightPlaceRules.TooNearOthers, FreightPlaceRules.NearOthers), Said(platform, FreightPlaceRules.TooNearPlatform, FreightPlaceRules.NearPlatform));
        }

        static Judgement Said(in Judgement j, string refused, string warned) => j.IsOk ? j : new Judgement(j.Verdict, j.IsRefused ? refused : warned, j.Value, j.Bound);

        /// <summary>
        /// The ground of every building of any kind whose bounds meet a box (min x, min z, max x, max z): the city's own, services, utilities,
        /// stations, landmarks and the parts of airports that stand as buildings. For works that move the ground (#1763).
        /// </summary>
        internal static List<Rect2> BuildingsIn(EntityManager em, float4 box)
        {
            var s = new FreightSurroundings { m_Near = box };
            s.AddBuildings(em);
            return s.m_Buildings;
        }

        void Add(in Rect2 r)
        {
            float4 b = r.Bounds();
            if (b.z >= m_Near.x && b.x <= m_Near.z && b.w >= m_Near.y && b.y <= m_Near.w) m_Buildings.Add(r);
        }

        void AddBuildings(EntityManager em)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> all = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in all) Add(b.Footprint);
            }

            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                float3 size = ServiceExtensionSite.SizeOf(b);
                Add(FreightQueries.GroundOf(b.Position, size.xz, b.Yaw));
                for (int w = 1; w <= b.Wings; w++) Add(ServiceGrowth.WingFootprint(size, b.Position, b.Yaw, w));
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> all = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in all)
                {
                    float size = UtilityCatalog.Facility(f.Type.ToString())?.Size ?? 0f;
                    if (size > 0f) Add(new Rect2(f.Position.xz, new float2(math.sin(f.Yaw), math.cos(f.Yaw)), new float2(size, size) * 0.5f));
                }
            }

            HashSet<Entity> converted = YardConversion.ConvertedFacilities(em);   // its parts are sites themselves
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.IsUnderground || type.IsUndergroundStation || converted.Contains(e) || AirportEditor.InTerminal(m_OwnPlan, f.Position.xz)) continue;
                Add(f.Footprint(type));
            }

            AddPlaced(em);
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<StationPart> all = q.ToComponentDataArray<StationPart>(Allocator.Temp))
            {
                foreach (StationPart p in all)
                {
                    if (FreightZones.StandsAsBuilding(p) && !AirportEditor.InTerminal(m_OwnPlan, p.Position.xz)) Add(FreightZones.GroundOf(p));
                }
            }

            foreach (Airport a in AirportEditor.Book(em).All)
            {
                if (a == m_Own) continue;
                if (a.IsLegacy) AddPieces(a.WholeLayout);
                else AddParts(a.Plan);
            }

            HeliShuttleSystem heliports = HeliShuttleSystem.Of(em.World);
            if (heliports != null)
            {
                foreach (Heliport h in heliports.Heliports.All) AddParts(h.Plan);
            }

            foreach ((Entity _, AirTourSite site) in AirTourEditor.Sites(em))
            {
                if (AirTourCatalog.Type(site.TypeId) is AirTourType type) Add(AirTourEditor.Footprint(type, site.Position, site.Heading));
            }

            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type == null) continue;
                List<RopewaySupport> supports = RopewayEditor.Supports(em, e);
                for (int i = 0; i < supports.Count; i++)
                {
                    if (supports[i].Building) Add(RopewayEditor.BuildingFootprint(type, supports, i));
                }
            }

            foreach ((Entity e, MonorailDepot _) in MonorailDepotEditor.Depots(em))
            {
                if (MonorailDepotEditor.Built(em, e) is MonorailDepotLayout depot) Add(MonorailDepotEditor.YardRect(depot));
            }

            AddEntrances(em);
            AddLines(em);
        }

        // What stands at the street of things under the ground, and the lifts between streets.
        void AddEntrances(EntityManager em)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationEntrance>()))
            using (NativeArray<Entity> stations = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in stations)
                {
                    foreach (StationEntrance s in em.GetBuffer<StationEntrance>(e, true)) Add(UndergroundStationEditor.EntranceFootprint(s.Position.xz, s.Yaw));
                }
            }

            foreach ((Entity _, UndergroundMall mall) in UndergroundMallEditor.Malls(em))
            {
                if (!(UndergroundMalls.Type(mall.Type.ToString()) is MallType type)) continue;
                foreach (Rect2 pavilion in UndergroundMallEditor.Pavilions(type, mall)) Add(pavilion);
            }

            foreach ((Entity _, StreetLift lift) in StreetLiftEditor.Lifts(em))
            {
                if (StreetLifts.Type(lift.Type.ToString()) is StreetLiftType type) Add(StreetLiftEditor.TowerGround(type, lift.Bottom, lift.Top));
            }
        }

        // The buildings of funiculars, ferries, ski runs and seaplane bases.
        void AddLines(EntityManager em)
        {
            foreach ((Entity e, Funicular line) in FunicularLines.All(em))
            {
                if (!(line.TypeInfo is FunicularType type)) continue;
                foreach (Rect2 station in FunicularLines.StationFootprints(type, line.Bottom, line.Top, FunicularLines.Track(em, e, line), out _)) Add(station);
            }

            foreach ((Entity e, FerryLine line) in FerryEditor.Lines(em))
            {
                FerryType type = FerryCatalog.Type(line.TypeId);
                FerryRoute route = FerryEditor.Route(em, e);
                if (type == null || route.Points.Count < 2) continue;
                List<long> berths = FerryEditor.PierBerths(em, e);
                for (int i = 0; i < route.Piers && i < berths.Count; i++)
                {
                    if (berths[i] == 0) Add(FerryEditor.Footprint(type, route, i));   // at a berth it is the port's
                }
            }

            foreach ((Entity e, SkiRun run) in SkiRunEditor.Runs(em))
            {
                if (!run.Snowmaking) continue;
                List<float3> points = SkiRunEditor.Points(em, e);
                if (points.Count > 0) Add(SkiRunEditor.PumpHouse(points[points.Count - 1]));
            }

            SeaplaneSystem seaplanes = SeaplaneSystem.Of(em.World);
            if (seaplanes == null) return;
            foreach (SeaplaneBase b in seaplanes.Book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    if (!SeaplanePartCatalog.IsWaterPart(p.Kind) && p.Points.Count > 0) Add(AirportEditor.FootprintOf(p));
                }
            }
        }

        void AddParts(AirportPlan plan)
        {
            if (plan == null) return;
            foreach (AirportPart p in plan.Parts)
            {
                if (FreightZones.StandsAsBuilding(p)) Add(AirportEditor.FootprintOf(p));
            }
        }

        // An old airport of a fixed layout has no parts, only the models of its buildings.
        void AddPieces(AirportLayout layout)
        {
            if (layout == null || AssetCatalog.Current == null) return;
            foreach (AirportPiece p in layout.Pieces)
            {
                if (p.Kind != AirportPieceKind.Terminal && p.Kind != AirportPieceKind.ControlTower && p.Kind != AirportPieceKind.FireStation && p.Kind != AirportPieceKind.Hangar) continue;
                AssetDefinition d = AssetCatalog.Current.Find(p.AssetId)?.Definition;
                if (d != null) Add(FreightQueries.GroundOf(new float2(p.X, p.Z), new float2((float)d.WidthMetres, (float)d.DepthMetres), p.YawDeg));
            }
        }

        // Landmarks and other placed buildings; not props, nor a structure of decks, whose roads are roads.
        void AddPlaced(EntityManager em)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return;
            var kinds = new Dictionary<uint, AssetDefinition>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<PlacedAsset> all = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            foreach (PlacedAsset a in all)
            {
                if (!kinds.TryGetValue(a.AssetKey, out AssetDefinition d))
                {
                    d = catalog.Find(a.AssetKey)?.Definition;
                    kinds[a.AssetKey] = d = d != null && FreightZones.IsBuilding(d) && d.Decks.Count == 0 && d.Clearance == null && d.WidthMetres > 0 && d.DepthMetres > 0 ? d : null;
                }

                if (d != null) Add(FreightQueries.GroundOf(a.Position, new float2((float)d.WidthMetres, (float)d.DepthMetres), a.Yaw));
            }
        }

        // Not those on a monorail's beam: its station counts as a building.
        void AddPlatforms(EntityManager em)
        {
            const float widest = 60f;
            foreach (Entity e in StationQueries.Platforms(em))
            {
                Entity track = em.GetComponentData<Platform>(e).Segment;
                if (track == Entity.Null || !em.Exists(track) || !em.HasComponent<RoadSegment>(track)) continue;
                float4 b = em.GetComponentData<RoadSegment>(track).Curve.BoundsXZ();
                if (b.z + widest < m_Near.x || b.x - widest > m_Near.z || b.w + widest < m_Near.y || b.y - widest > m_Near.w) continue;
                List<PlatformZone.Piece> pieces = PlatformZone.Pieces(StationQueries.Plan(em, e));
                if (pieces.Count == 0 || AirportEditor.InTerminal(m_OwnPlan, pieces[pieces.Count / 2].Ground.Centre)) continue;
                m_Platforms.Add(new PlatformThere { Pieces = pieces, Separate = StationPartPlacer.LevelOf(em, e) != StationLevel.Surface });
            }
        }

        void AddRoads(EntityManager em)
        {
            const float widest = 60f;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float4 b = segments[i].Curve.BoundsXZ();
                if (b.z + widest < m_Near.x || b.x - widest > m_Near.z || b.w + widest < m_Near.y || b.y - widest > m_Near.w) continue;
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                if (section.Network != TrackNetwork.Road) continue;
                bool separate = segments[i].Vertical.Elevates() || segments[i].Vertical.Tunnels() || em.HasComponent<LandmarkDeck>(entities[i]);
                m_Roads.Add(new Road { Curve = segments[i].Curve, Separate = separate, HalfWidth = section.HalfWidth });
            }
        }
    }
}
