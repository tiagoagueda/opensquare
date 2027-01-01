using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>A place a service building may stand, facing its road (<see cref="ServiceSiteCheck.Free"/>).</summary>
    public readonly struct ServiceSpot
    {
        public readonly float2 Position;

        /// <summary>Heading of the front, degrees clockwise from north.</summary>
        public readonly float Yaw;

        /// <summary>The lines its basements move (<see cref="PlaceServiceBuildingCommand.Below"/>), or null.</summary>
        public readonly SitingVerdict Below;

        public ServiceSpot(float2 position, float yaw, SitingVerdict below)
        {
            Position = position;
            Yaw = yaw;
            Below = below;
        }
    }

    /// <summary>
    /// The one check of where a public service building may stand (#1868):
    /// <see cref="PlaceServiceBuildingCommand"/> asks it, and so, before they
    /// send one, do the service tool, the AI mayor, the state
    /// (<see cref="StateServiceCommand"/>, once more when a project is granted)
    /// and the companies that run private services. On the map, out of
    /// protected areas and water, level enough, clear of everything that
    /// stands on the ground (<see cref="StandingOnGround.Sites"/>, as the
    /// terraforming tools see it) and of roads and tracks, and no taller than
    /// its place allows. What lies below the ground is
    /// <see cref="PlaceServiceBuildingCommand.Below"/>'s. It reads the
    /// simulation only, so every machine answers alike.
    /// </summary>
    public static class ServiceSiteCheck
    {
        /// <summary>Rings of spots tried around a place for a building that serves the homes near it, and for one that serves the whole city.</summary>
        public const int Rings = 5, CityRings = 10;

        /// <summary>What stands in an area, read once for all the places tried in it.</summary>
        public sealed class Ground
        {
            internal GroundStanding Standing;
            internal List<ServiceBuilding> Services;

            public static Ground Of(EntityManager em, float4 bounds) => new Ground { Standing = StandingOnGround.Sites(em, bounds), Services = ServiceBuildings.All(em) };

            internal bool Taken(in Rect2 footprint)
            {
                var corners = new float2[4];
                footprint.Corners(corners);
                return Standing.Taken(new[] { corners[0].x, corners[1].x, corners[2].x, corners[3].x }, new[] { corners[0].y, corners[1].y, corners[2].y, corners[3].y });
            }
        }

        /// <summary>The first of a type's models the catalog has and the calendar offers, or null.</summary>
        public static CatalogAsset AssetOf(ServiceType type)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null || type == null) return null;
            foreach (string id in type.AssetIds)
            {
                CatalogAsset a = catalog.Find(id) ?? catalog.FindLoose(id);
                if (a != null && AssetCalendar.Offered(a)) return a;
            }

            return null;
        }

        /// <summary>What names both a type and the model it is put up as: the asset's full id; a type with no model goes by its own id.</summary>
        public static string NameOf(ServiceType type, CatalogAsset asset) =>
            asset != null && ServiceRegistry.Current.ForAsset(asset.FullId) == type ? asset.FullId : type.Id;

        /// <summary>Width, height and depth of a model (a stand-in box for none), metres.</summary>
        public static float3 SizeOf(CatalogAsset asset)
        {
            AssetDefinition d = asset?.Definition;
            return d == null ? ServiceGrowth.SizeOf(0, 0, 0) : ServiceGrowth.SizeOf(d.WidthMetres, d.HeightMetres, d.DepthMetres);
        }

        /// <summary>The footprint of a building of a size at a position, its front turned to a heading in degrees.</summary>
        public static Rect2 Footprint(float3 size, float2 position, float yawDegrees)
        {
            ServiceSiting.Axes(yawDegrees, out float fx, out float fz, out _, out _);
            return new Rect2(position, new float2(fx, fz), new float2(size.x, size.z) * 0.5f);
        }

        /// <summary>The heading that turns a building's front to the nearest road within reach, or null.</summary>
        public static float? RoadHeading(EntityManager em, float2 position, float depth)
        {
            var p = new float3(position.x, 0f, position.y);
            Entity segment = RoadNetworkEditor.FindSegment(em, p, depth * 0.5f + TransportEditor.EntranceReach, out float t, TrackNetwork.Road);
            if (segment == Entity.Null) return null;
            float2 to = em.GetComponentData<RoadSegment>(segment).Curve.Position(t).xz - position;
            if (math.lengthsq(to) < 1e-4f) return null;
            float yaw = math.degrees(math.atan2(to.x, to.y));
            return yaw < 0f ? yaw + 360f : yaw;
        }

        /// <summary>
        /// Why a service building of this model may not stand here (English,
        /// marked for translation), or null when it may.
        /// </summary>
        /// <param name="anywhere">The scenario editor's tool: protected areas do not count.</param>
        /// <param name="ground">What stands around, when it was read already.</param>
        public static string Refusal(EntityManager em, CatalogAsset asset, float2 position, float yawDegrees, bool anywhere = false, Ground ground = null)
        {
            float3 size = SizeOf(asset);
            Rect2 footprint = Footprint(size, position, yawDegrees);
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                (float x, float z)[] corners = ServiceSiting.Corners(position.x, position.y, yawDegrees, size.x, size.z);
                foreach ((float x, float z) in corners)
                {
                    if (!map.Definition.Contains(new float2(x, z))) return Translations.Mark("Outside the map.");
                }

                // Protected areas (issue #118).
                if (ProtectedAreas.BuildingRefusal(map, position, ProtectedBuilding.PublicService, anywhere) is string protectedArea) return protectedArea;
                if (map.IsWater(position)) return Translations.Mark("Cannot stand in the water.");
                foreach ((float x, float z) in corners)
                {
                    if (map.IsWater(new float2(x, z))) return Translations.Mark("Cannot stand in the water.");
                }

                float slope = ServiceSiting.Slope(
                    MapSession.GroundHeight(corners[0].x, corners[0].z), MapSession.GroundHeight(corners[1].x, corners[1].z),
                    MapSession.GroundHeight(corners[2].x, corners[2].z), MapSession.GroundHeight(corners[3].x, corners[3].z), size.x, size.z);
                if (slope > ServiceSiting.MaxSlope) return Translations.Mark("The ground is too steep here: level it first.");
            }

            ground ??= Ground.Of(em, footprint.Bounds());
            foreach (ServiceBuilding other in ground.Services)
            {
                if (OverlapsService(footprint, other)) return Translations.Mark("Another public service stands here.");
            }

            if (TransportEditor.OverlapsRoad(em, footprint, underDecks: true)) return Translations.Mark("A road runs through it.");
            // Height limits, and under a bridge or viaduct it fits below the deck, clear of the piers (issues #35, #119, #573).
            if (MapSession.HasMap && PlaceServiceBuildingCommand.HeightRefusal(em, asset, position, yawDegrees) is string overhead) return overhead;
            return ground.Taken(footprint) || OverlapsTransport(em, footprint) || OverlapsLandmark(em, footprint) ? Translations.Mark("Something else stands here.") : null;
        }

        /// <summary>Why its entrance is no good (English, marked): it must face a road within reach. Null when it does.</summary>
        public static string EntranceRefusal(EntityManager em, CatalogAsset asset, float2 position, float yawDegrees)
        {
            (float x, float z) = ServiceSiting.Entrance(position.x, position.y, yawDegrees, SizeOf(asset).z);
            var entrance = new float3(x, MapSession.GroundHeight(x, z), z);
            return RoadNetworkEditor.FindSegment(em, entrance, TransportEditor.EntranceReach, out _, TrackNetwork.Road) == Entity.Null
                ? Translations.Mark("The entrance must face a road.") : null;
        }

        /// <summary>
        /// The places around one where a building of this model may stand with
        /// its entrance on a road and nothing in the way of its basements,
        /// nearest first (<see cref="MayorPlanner.SpotsAround"/>).
        /// </summary>
        public static IEnumerable<ServiceSpot> Free(EntityManager em, CatalogAsset asset, float2 around, int rings = Rings)
        {
            float3 size = SizeOf(asset);
            List<(float x, float z)> spots = MayorPlanner.SpotsAround(around.x, around.y, math.max(size.x, size.z), rings);
            var bounds = new float4(around, around);
            foreach ((float x, float z) in spots)
            {
                bounds.xy = math.min(bounds.xy, new float2(x, z));
                bounds.zw = math.max(bounds.zw, new float2(x, z));
            }

            float reach = math.length(size.xz);
            Ground ground = Ground.Of(em, bounds + new float4(-reach, -reach, reach, reach));
            var underground = new PlacingUnderground(em);
            foreach ((float x, float z) in spots)
            {
                var position = new float2(x, z);
                if (!(RoadHeading(em, position, size.z) is float yaw)) continue;
                if (ground.Taken(Footprint(size, position, yaw))) continue; // before what reads every road
                if (Refusal(em, asset, position, yaw, ground: ground) != null || EntranceRefusal(em, asset, position, yaw) != null) continue;
                SitingVerdict below = PlaceServiceBuildingCommand.Below(em, asset, position, yaw, underground);
                if (below != null && below.Blocked) continue;
                yield return new ServiceSpot(position, yaw, below);
            }
        }

        static bool OverlapsService(in Rect2 footprint, in ServiceBuilding other)
        {
            float3 size = ServiceExtensionSite.SizeOf(other);
            if (Rect2.Overlap(footprint, Footprint(size, other.Position, other.Yaw))) return true;
            for (int w = 1; w <= other.Wings; w++)
            {
                if (Rect2.Overlap(footprint, ServiceGrowth.WingFootprint(size, other.Position, other.Yaw, w))) return true;
            }

            return false;
        }

        // Besides what stands on the ground: a facility below it keeps its entrances and shafts free.
        static bool OverlapsTransport(EntityManager em, in Rect2 footprint)
        {
            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType t = TransportCatalog.Type(f.Type.ToString());
                if (t != null && Rect2.Overlap(footprint, f.Footprint(t))) return true;
            }

            return false;
        }

        /// <summary>A placed landmark or building asset (not a prop or tree: those are cleared by hand).</summary>
        static bool OverlapsLandmark(EntityManager em, in Rect2 footprint)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return false;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                AssetDefinition d = catalog.Find(placed.AssetKey)?.Definition;
                if (d == null || d.Type == BuildingType.Prop || d.WidthMetres <= 0 || d.DepthMetres <= 0) continue;
                // A structure that declares its parts (issue #571, a landmark bridge): only its towers and piers are in the way;
                // under its deck the overhead check decides.
                if (d.Clearance != null) continue;
                Rect2 r = Footprint(new float3((float)d.WidthMetres, 0f, (float)d.DepthMetres), placed.Position, placed.Yaw);
                if (Rect2.Overlap(footprint, r)) return true;
            }

            return false;
        }
    }
}
