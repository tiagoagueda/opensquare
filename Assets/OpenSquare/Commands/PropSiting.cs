using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Where a hand-placed asset may stand (issue #841): the world's carriageways, tracks,
    /// junctions, buildings and facilities put into <see cref="PropObstacles"/>, so the
    /// place command and the prop tool's ghost ask the same question. Pavements and
    /// verges are free, so street trees and lamps work.
    /// </summary>
    public static class PropSiting
    {
        /// <summary>Metres kept round the points when the world is searched, beyond the footprints' own size.</summary>
        const float Margin = 12f;

        /// <summary>Whether an asset is checked at all: not a landmark with decks (a bridge), a port, a vehicle or a real place.</summary>
        public static bool Checked(AssetDefinition d) =>
            !d.Unique && d.Decks.Count == 0 && d.Clearance == null && d.Port == null && d.Type != BuildingType.Vehicle;

        /// <summary>Why something stands in the way, marked for translation.</summary>
        public static string Reason(PropBlock block) => block switch
        {
            PropBlock.Road => Translations.Mark("There is a road or a track in the way."),
            PropBlock.Junction => Translations.Mark("There is a junction in the way."),
            PropBlock.Building => Translations.Mark("There is a building in the way."),
            PropBlock.Facility => Translations.Mark("There is a service or a utility in the way."),
            _ => null,
        };

        /// <summary>
        /// Why each point may not take a copy of the asset, or null where it may; the whole result is null
        /// when the asset is not checked or there is nothing to check. <paramref name="exceptPlacedId"/>
        /// is a placed asset being moved, which does not stand in its own way.
        /// </summary>
        public static string[] Refusals(EntityManager em, AssetDefinition d, IReadOnlyList<float2> points, IReadOnlyList<float> yaws, int exceptPlacedId = 0)
        {
            if (d == null || points == null || points.Count == 0 || !Checked(d)) return null;
            (float across, float along) = PropObstacles.Foot(d);
            float reach = math.max(across, along) * 1.5f + Margin;
            float4 bounds = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int i = 0; i < points.Count; i++)
            {
                bounds.xy = math.min(bounds.xy, points[i]);
                bounds.zw = math.max(bounds.zw, points[i]);
            }

            bounds += new float4(-reach, -reach, reach, reach);
            PropObstacles obstacles = Obstacles(em, bounds, exceptPlacedId);
            if (obstacles.Count == 0) return null;
            string[] refused = new string[points.Count];
            bool any = false;
            for (int i = 0; i < points.Count; i++)
            {
                PropBlock block = obstacles.Blocking(points[i].x, points[i].y, yaws[i], across, along);
                if (block == PropBlock.None) continue;
                refused[i] = Reason(block);
                any = true;
            }

            return any ? refused : null;
        }

        /// <summary>
        /// What the tool's ghost shows: <see cref="Refusals"/>, and what goods terminals (#1363) and airport fuel (#1728) keep
        /// free of it, which the commands ask copy by copy.
        /// </summary>
        public static string[] Previewed(EntityManager em, AssetDefinition d, IReadOnlyList<float2> points, IReadOnlyList<float> yaws, int exceptPlacedId = 0)
        {
            string[] refused = Refusals(em, d, points, yaws, exceptPlacedId);
            if (d == null || points == null || d.Unique || d.WidthMetres <= 0 || d.DepthMetres <= 0 || d.HeightMetres <= 0 || !Simulation.Freight.FreightZones.HasDanger(em)) return refused;
            float2 half = new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f;
            bool building = Simulation.Freight.FreightZones.IsBuilding(d);
            for (int i = 0; i < points.Count; i++)
            {
                if (refused?[i] != null) continue;
                math.sincos(math.radians(yaws[i]), out float sin, out float cos);
                var ground = new Rect2(points[i], new float2(sin, cos), half);
                string goods = building ? Simulation.Freight.FreightZones.BuildingRefusal(em, ground) : Simulation.Freight.FreightZones.PartRefusal(em, ground);
                if (goods == null) continue;
                refused ??= new string[points.Count];
                refused[i] = goods;
            }

            return refused;
        }

        /// <summary>
        /// The same for an asset of the catalogue: of a real landmark, which <see cref="Refusals"/> does not check, what goods
        /// terminals keep free of it where it stands as the player points, not at its real place.
        /// </summary>
        public static string[] Previewed(EntityManager em, CatalogAsset asset, IReadOnlyList<float2> points, IReadOnlyList<float> yaws, int exceptPlacedId = 0)
        {
            string[] refused = Previewed(em, asset?.Definition, points, yaws, exceptPlacedId);
            if (refused != null || asset == null || points == null || !asset.Definition.Unique || Core.GameSession.IsScenarioEditor || PlaceAssetsCommand.GoesToItsRealPlace(em, asset.FullId, false, out _)) return refused;
            for (int i = 0; i < points.Count; i++)
            {
                if (!(PlaceAssetsCommand.LandmarkRefusal(em, asset.Definition, points[i], yaws[i]) is string goods)) continue;
                refused ??= new string[points.Count];
                refused[i] = goods;
            }

            return refused;
        }

        /// <summary>
        /// What of <see cref="Previewed(EntityManager, CatalogAsset, IReadOnlyList{float2}, IReadOnlyList{float}, int)"/> lies below
        /// ground (#1688): fills in the refusal of each point where a tunnel, a station or the like is in the way of what the
        /// asset keeps there, the things in the way for the tool to show, and the price of moving the lines at the other
        /// points (0 where they are free). The ground is taken as it will be: a landmark that levels its own stands on that.
        /// </summary>
        public static string[] Below(EntityManager em, CatalogAsset asset, IReadOnlyList<float2> points, IReadOnlyList<float> yaws, int exceptPlacedId,
            string[] refused, List<InTheWay> inTheWay, out long lineCents)
        {
            inTheWay.Clear();
            var below = new PlacingUnderground(em, exceptPlacedId != 0 ? new[] { exceptPlacedId } : null);
            return Below(em, below, asset, points, yaws, null, exceptPlacedId, refused, inTheWay, out lineCents);
        }

        /// <summary>What a copy or a blueprint put down would meet below ground (#1688): see <see cref="Below(EntityManager, PasteBlueprintCommand)"/>.</summary>
        public sealed class PasteBelow
        {
            /// <summary>Its placed buildings and landmarks and its public services that would be left out, and why the first is (marked for translation).</summary>
            public int Refused;
            public string Reason;

            /// <summary>The things in the way, for the tool to show.</summary>
            public readonly List<InTheWay> InTheWay = new List<InTheWay>();

            /// <summary>What moving the lines in the others' way costs the city, cents.</summary>
            public long LineCents;
        }

        /// <summary>
        /// The same for everything a paste would put down: each building and public service as its own command asks it, those
        /// left out for what stands above ground not counted.
        /// </summary>
        public static PasteBelow Below(EntityManager em, PasteBlueprintCommand paste)
        {
            var found = new PasteBelow();
            if (paste == null) return found;
            var below = new PlacingUnderground(em); // read once for all of them
            foreach (PlaceServiceBuildingCommand service in paste.Services)
            {
                Core.Services.ServiceType type = Core.Services.ServiceRegistry.Current.Find(service.Service) ?? Core.Services.ServiceRegistry.Current.ForAsset(service.Service);
                if (type == null || !service.Editor && !Core.Services.ServiceOwnership.PlayerRuns(type.CategoryId)) continue;
                SitingVerdict verdict = PlaceServiceBuildingCommand.Below(em, service.ModelOf(type), service.Position, service.Yaw, below);
                if (verdict != null && verdict.Blocked)
                {
                    found.Refused++;
                    found.Reason ??= PlacingUnderground.Reason(em, verdict);
                    found.InTheWay.AddRange(verdict.Blocking);
                }
                else if (!service.Editor)
                {
                    found.LineCents += PlaceServiceBuildingCommand.LineCost(type, verdict);
                }
            }

            foreach (PlaceAssetsCommand props in paste.Props)
            {
                CatalogAsset asset = AssetCatalog.Current?.Find(props.AssetId);
                if (asset == null || !AssetUnderground.TakesRoom(asset.Definition)) continue;
                string[] above = Previewed(em, asset, props.Positions, props.Yaws);
                var free = new bool[props.Positions.Length];
                for (int i = 0; i < free.Length; i++) free[i] = above?[i] == null;
                string[] refused = Below(em, below, asset, props.Positions, props.Yaws, props.Sizes, 0, above, found.InTheWay, out long cents);
                found.LineCents += cents;
                for (int i = 0; i < free.Length; i++)
                {
                    if (!free[i] || refused?[i] == null) continue;
                    found.Refused++;
                    found.Reason ??= refused[i];
                }
            }

            return found;
        }

        static string[] Below(EntityManager em, PlacingUnderground below, CatalogAsset asset, IReadOnlyList<float2> points, IReadOnlyList<float> yaws, IReadOnlyList<float> sizes,
            int exceptPlacedId, string[] refused, List<InTheWay> inTheWay, out long lineCents)
        {
            lineCents = 0;
            if (asset == null || points == null || !AssetUnderground.TakesRoom(asset.Definition)) return refused;
            if (exceptPlacedId == 0 && PlaceAssetsCommand.GoesToItsRealPlace(em, asset.FullId, Core.GameSession.IsScenarioEditor, out _)) return refused;
            var rooms = new List<UndergroundVolume>();
            // The blueprint whose ground the command levels: that of the asset put down, or of the one moved.
            Core.Blueprints.Blueprint own = exceptPlacedId == 0 ? PlaceAssetsCommand.WithItsGround(asset.FullId)?.Blueprint : null;
            if (exceptPlacedId != 0 && MapSession.HasMap && PlacedBlueprints.OfAsset(em, exceptPlacedId) is PlacedBlueprints.Record moved && moved.OnePiece
                && moved.Entry?.Blueprint is Core.Blueprints.Blueprint its && its.Ground.Count > 0 && !its.TiedToItsPlace) own = its;
            for (int i = 0; i < points.Count; i++)
            {
                if (refused?[i] != null) continue;
                rooms.Clear();
                float2 at = PlacedAssets.Snap(points[i]);
                float yaw = PlacedAssets.SnapYaw(yaws[i]);
                PlacingUnderground.AddRooms(asset.Definition, at, yaw, PlacementFrame.Identity, sizes != null && i < sizes.Count ? PlacedAssets.SnapSize(sizes[i]) : 1f,
                    own == null ? PlacingUnderground.Ground : PlaceAssetsCommand.EarthAt(em, own, at, yaw, exceptPlacedId, quiet: true).HeightAfter, rooms);
                SitingVerdict verdict = below.Check(rooms);
                if (verdict == null) continue;
                if (!verdict.Blocked)
                {
                    if (!Core.GameSession.IsScenarioEditor) lineCents += verdict.RelocateCents;
                    continue;
                }

                refused ??= new string[points.Count];
                refused[i] = PlacingUnderground.Reason(em, verdict);
                inTheWay.AddRange(verdict.Blocking);
            }

            return refused;
        }

        /// <summary>The first reason in a result of <see cref="Refusals"/>, or null.</summary>
        public static string First(string[] refusals)
        {
            if (refusals == null) return null;
            foreach (string r in refusals)
            {
                if (r != null) return r;
            }

            return null;
        }

        /// <summary>Everything a footprint could stand on within <paramref name="bounds"/> (min x, min z, max x, max z).</summary>
        /// <param name="terminals">The parts of goods terminals too (#1363), for who moves the ground; what is put down asks <see cref="Simulation.Freight.FreightZones"/>.</param>
        public static PropObstacles Obstacles(EntityManager em, float4 bounds, int exceptPlacedId = 0, bool terminals = false)
        {
            var obstacles = new PropObstacles();
            AddRoads(em, bounds, obstacles);
            AddJunctions(em, bounds, obstacles);
            AddBuildings(em, bounds, obstacles);
            AddFacilities(em, bounds, obstacles);
            AddPlacedBuildings(em, bounds, obstacles, exceptPlacedId);
            if (terminals) AddTerminals(em, bounds, obstacles);
            return obstacles;
        }

        // The loading places, stores and gates of goods terminals; a parcel place lies on its platform.
        static void AddTerminals(EntityManager em, float4 bounds, PropObstacles obstacles)
        {
            if (!Simulation.Freight.FreightQueries.Any(em)) return;
            List<Entity> parts = Simulation.Freight.FreightQueries.All<Simulation.Freight.LoadingPlace>(em);
            parts.RemoveAll(e => em.GetComponentData<Simulation.Freight.LoadingPlace>(e).Host == Core.Freight.LoadingHost.Platform);
            parts.AddRange(Simulation.Freight.FreightQueries.All<Simulation.Freight.FreightStorage>(em));
            parts.AddRange(Simulation.Freight.FreightQueries.All<Simulation.Freight.TerminalPart>(em));
            var ground = new List<Rect2>();
            foreach (Entity e in parts) Simulation.Freight.FreightQueries.Footprint(em, e, ground);
            foreach (Rect2 r in ground) AddRect(r, bounds, PropBlock.Facility, obstacles);
        }

        static bool Outside(float4 b, float minX, float minZ, float maxX, float maxZ) =>
            maxX < b.x || minX > b.z || maxZ < b.y || minZ > b.w;

        static void AddRoads(EntityManager em, float4 bounds, PropObstacles obstacles)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            bool hasMap = MapSession.HasMap;
            var run = new List<float>();
            for (int i = 0; i < entities.Length; i++)
            {
                Entity e = entities[i];
                RoadSegment s = segments[i];
                float half = SegmentCrossSection.HalfWidth(em, e);
                float4 b = s.Curve.BoundsXZ();
                if (Outside(bounds, b.x - half, b.y - half, b.z + half, b.w + half)) continue;
                Core.Roads.Lanes.CrossSection section = SegmentCrossSection.Read(em, e);
                float tunnelFrom = OpenSquare.Simulation.Underground.UndergroundTunnels.ClearFrom(em, e);   // a mouth straight in a hillside stands out of the ground (#1763)
                float2 edges = section.CarriagewayEdges();
                if (edges.y <= edges.x) continue;
                DynamicBuffer<RoadBridgeSpan> spans = em.HasBuffer<RoadBridgeSpan>(e) ? em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true) : default;
                float t0 = s.StartT, t1 = s.EndT;
                int pieces = math.max(1, (int)math.ceil(math.max(0f, t1 - t0) * s.Length / PropObstacles.StripStep));
                run.Clear();
                for (int k = 0; k <= pieces; k++)
                {
                    float t = math.lerp(t0, t1, k / (float)pieces);
                    float3 p = s.Curve.Position(t);
                    // Where the road is carried over the ground, or runs under it, nothing stands on it.
                    bool onGround = !OnBridge(spans, t) &&
                                    (!hasMap || !(s.OnStructureAt(t, MapSession.GroundHeight(p.x, p.z)) || s.InTunnelAt(t, MapSession.GroundHeight(p.x, p.z), tunnelFrom)));
                    if (onGround)
                    {
                        run.Add(p.x);
                        run.Add(p.z);
                    }
                    else
                    {
                        Flush(run, edges, obstacles);
                    }
                }

                Flush(run, edges, obstacles);
            }
        }

        static bool OnBridge(DynamicBuffer<RoadBridgeSpan> spans, float t)
        {
            if (!spans.IsCreated) return false;
            for (int i = 0; i < spans.Length; i++)
            {
                if (t >= spans[i].T0 && t <= spans[i].T1) return true;
            }

            return false;
        }

        static void Flush(List<float> run, float2 edges, PropObstacles obstacles)
        {
            if (run.Count >= 4) obstacles.AddStrip(run, edges.x, edges.y, PropBlock.Road);
            run.Clear();
        }

        static void AddJunctions(EntityManager em, float4 bounds, PropObstacles obstacles)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<JunctionOutline>());
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            var points = new List<float>();
            for (int i = 0; i < nodes.Length; i++)
            {
                DynamicBuffer<JunctionOutline> outline = em.GetBuffer<JunctionOutline>(nodes[i], isReadOnly: true);
                if (outline.Length < 3) continue;
                points.Clear();
                float4 b = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                for (int k = 0; k < outline.Length; k++)
                {
                    float2 p = outline[k].Point;
                    points.Add(p.x);
                    points.Add(p.y);
                    b.xy = math.min(b.xy, p);
                    b.zw = math.max(b.zw, p);
                }

                if (!Outside(bounds, b.x, b.y, b.z, b.w)) obstacles.AddPolygon(points, PropBlock.Junction);
            }
        }

        static void AddBuildings(EntityManager em, float4 bounds, PropObstacles obstacles)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            for (int i = 0; i < buildings.Length; i++) AddRect(buildings[i].Footprint, bounds, PropBlock.Building, obstacles);
        }

        static void AddRect(in Rect2 r, float4 bounds, PropBlock kind, PropObstacles obstacles)
        {
            float4 b = r.Bounds();
            if (Outside(bounds, b.x, b.y, b.z, b.w)) return;
            float yaw = math.degrees(math.atan2(r.Forward.x, r.Forward.y));
            obstacles.AddRect(r.Centre.x, r.Centre.y, yaw, r.HalfSize.x, r.HalfSize.y, kind);
        }

        static void AddFacilities(EntityManager em, float4 bounds, PropObstacles obstacles)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>()))
            using (NativeArray<ServiceBuilding> services = query.ToComponentDataArray<ServiceBuilding>(Allocator.Temp))
            {
                for (int i = 0; i < services.Length; i++)
                {
                    AssetDefinition d = catalog?.Find(services[i].AssetKey)?.Definition;
                    float w = d != null && d.WidthMetres > 0 ? (float)d.WidthMetres : 6f, depth = d != null && d.DepthMetres > 0 ? (float)d.DepthMetres : 6f;
                    float yaw = services[i].Yaw;
                    var rect = new Rect2(services[i].Position, new float2(math.sin(math.radians(yaw)), math.cos(math.radians(yaw))), new float2(w, depth) * 0.5f);
                    AddRect(rect, bounds, PropBlock.Facility, obstacles);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> utilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                for (int i = 0; i < utilities.Length; i++)
                {
                    FacilityType type = UtilityCatalog.Facility(utilities[i].Type.ToString());
                    float size = type != null && type.Size > 0f ? type.Size : 2f;
                    var rect = new Rect2(utilities[i].Position.xz, new float2(math.sin(utilities[i].Yaw), math.cos(utilities[i].Yaw)), new float2(size, size) * 0.5f);
                    AddRect(rect, bounds, PropBlock.Facility, obstacles);
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>()))
            using (NativeArray<TransportFacility> transport = query.ToComponentDataArray<TransportFacility>(Allocator.Temp))
            {
                for (int i = 0; i < transport.Length; i++)
                {
                    TransportFacilityType type = TransportCatalog.Type(transport[i].Type.ToString());
                    if (type == null) continue;
                    AddRect(transport[i].Footprint(type), bounds, PropBlock.Facility, obstacles);
                }
            }
        }

        /// <summary>Landmarks and other placed buildings stand in the way; props, trees and structures with decks do not.</summary>
        static void AddPlacedBuildings(EntityManager em, float4 bounds, PropObstacles obstacles, int exceptId)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                if (placed.Id == exceptId) continue;
                AssetDefinition d = catalog.Find(placed.AssetKey)?.Definition;
                if (d == null || d.Type == BuildingType.Prop || d.Type == BuildingType.Vehicle || d.Decks.Count > 0 || d.Clearance != null) continue;
                if (d.WidthMetres <= 0 || d.DepthMetres <= 0) continue;
                float reach = (float)math.max(d.WidthMetres, d.DepthMetres);
                if (Outside(bounds, placed.Position.x - reach, placed.Position.y - reach, placed.Position.x + reach, placed.Position.y + reach)) continue;
                obstacles.AddRect(placed.Position.x, placed.Position.y, placed.Yaw, (float)d.WidthMetres * 0.5f, (float)d.DepthMetres * 0.5f, PropBlock.Building);
            }
        }
    }
}
