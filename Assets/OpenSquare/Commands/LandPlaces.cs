using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Where the commands that build on the land act, for the municipal check
    /// once neighbours have governments of their own (issue #442): roads
    /// (their curve, a point and the brush around it), zoning, buildings and
    /// district painting. Only <see cref="CommandPermissions.MunicipalPlacesOf"/>
    /// reads it, so a territorial office's district check (<see cref="IPlacedCommand"/>)
    /// and single player are unchanged: these commands stay city-wide there.
    /// A command not listed here has no land of its own (null).
    /// </summary>
    public static class LandPlaces
    {
        /// <summary>The same, looking at the city too: a loading place beside a track is named by a point of the track and metres along it (#1363).</summary>
        public static IEnumerable<float2> Of(ISimCommand command, EntityManager em)
        {
            List<float2> stretch = null;
            if (command is DrawLoadingPlaceCommand place && place.Host != LoadingHost.Ground)
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, place.TrackPoint, RoadSpec.SnapRadius, out _, TrackNetwork.Rail);
                stretch = FreightQueries.PlacesOf(em, segment, place.From, place.To, place.Side, place.Width);
                FreightQueries.LotPlaces(em, segment, place.Request, stretch);
            }
            else if (command is ResizeLoadingPlaceCommand resize)
            {
                Entity found = FreightQueries.At<LoadingPlace>(em, resize.Point, FreightLimits.Reach);
                if (found != Entity.Null) stretch = FreightQueries.PlacesOf(em, found, resize.From, resize.To, resize.Width);
                if (found != Entity.Null) FreightQueries.LotPlaces(em, found, stretch);
            }

            else if (command is BuildCrossingBridgeCommand crossing)
            {
                stretch = Crossing(crossing, em);
            }

            IEnumerable<float2> named = Of(command);
            if (stretch == null) return named;
            stretch.AddRange(named);
            return stretch;
        }

        /// <summary>The map positions (x, z) <paramref name="command"/> builds on, or null when it is not a land command.</summary>
        public static IEnumerable<float2> Of(ISimCommand command)
        {
            switch (command)
            {
                case BuildRoadCommand road:
                    return Curve(road.Curve.A, road.Curve.B, road.Curve.C, road.Curve.D);
                case BulldozeRoadCommand bulldoze:
                    return CommandPermissions.Circle(bulldoze.Point.xz, bulldoze.Radius);
                case ClearPlatformsCommand clear:
                    return Flat(clear.Points()); // its platforms and their track (#1580)
                case SetCrossSectionCommand section:
                    return new[] { section.Point.xz };
                case SetTrackElectrificationCommand track:
                    return Flat(track.Points());
                case SetPieceFeatureCommand feature:
                    return Flat(feature.Points);
                case SetLampChoiceCommand lamps:
                    return Flat(lamps.Points); // #1146
                case RebuildStreetCommand street:
                    return street.Places(); // #1823
                case ReplaceRoadsCommand replaced:
                    return Flat(replaced.Points); // #692
                case BuildRoundaboutCommand roundabout:
                    return CommandPermissions.Circle(roundabout.Point.xz, 40f);
                case BuildRoadGridCommand grid:
                    return Corners(grid.Grid);
                case BuildCrossingBridgeCommand crossing:
                    return CommandPermissions.Circle(crossing.Point.xz, BuildCrossingBridgeCommand.Radius); // #1765
                case BuildCanalBridgeCommand canal when canal.Line != null && canal.Line.Length > 0: // its two ends in the water and the middle between them
                    return new List<float2>(canal.Line) { (canal.Line[0] + canal.Line[canal.Line.Length - 1]) * 0.5f };
                case SetBridgeLineCommand laid:
                    return new[] { laid.Point.xz };
                case BuildFreePathCommand path:
                    return Ends(path.Pieces); // #701
                case PaintZoneCommand zone:
                    return CommandPermissions.Circle(zone.Centre, zone.Radius);
                case ZoneAreaCommand area:
                    // A rectangle's corners and middle; a strip or a block by its point (each cell still keeps to the city's boundary).
                    return new[] { area.A, area.B, new float2(area.A.x, area.B.y), new float2(area.B.x, area.A.y), (area.A + area.B) * 0.5f };
                case SetSpeedZoneCommand speedZone:
                    return CommandPermissions.Circle(speedZone.Centre, speedZone.Radius);
                case SetTrackRestrictionCommand restriction:
                    return restriction.Radius > 0f ? CommandPermissions.Circle(restriction.Point.xz, restriction.Radius) : new[] { restriction.Point.xz }; // #1002
                case SetLorryRoutesCommand lorries:
                    return CommandPermissions.Circle(lorries.Centre, lorries.Radius); // #736
                case PlaceLowTrafficSchemeCommand scheme:
                    return scheme.Points; // #735
                case RemoveLowTrafficSchemeCommand ended:
                    return Corners(ended.SchemeId); // the area it was drawn round (#735)
                case PlaceBuildingCommand building:
                    return new[] { building.Point };
                case DemolishBuildingCommand demolish:
                    return new[] { demolish.Point };
                case PaintDistrictCommand district:
                    return CommandPermissions.Circle(district.Centre, district.Radius);
                case PasteBlueprintCommand paste:
                    return paste.Places(); // every place its parts build on (#688)
                case PlacePresetCommand preset:
                    return preset.Places(); // its platforms, parts and pieces (#1381)
                case LayYardCommand yard:   // freight terminals (#1363)
                    return Tracks(yard);
                case SetTrackRoleCommand role:
                    return Flat(role.TrackPoints);
                case DrawLoadingPlaceCommand place:
                    return place.Host == LoadingHost.Ground ? FreightQueries.PlacesOf(FreightQueries.GroundOf(place.Centre, place.Size, place.Yaw)) : new List<float2> { place.TrackPoint.xz };
                case ResizeLoadingPlaceCommand resize:
                    return new[] { resize.Point.xz };
                case RemoveLoadingPlaceCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceFreightStorageCommand store:
                    return FreightQueries.PlacesOf(FreightPartChecks.GroundOf(store.Kind, store.Step, FreightQueries.GroundOf(store.Centre, store.Size, store.Yaw)));
                case RemoveFreightStorageCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceTerminalPartCommand part:
                    return new[] { part.Centre };
                case RemoveTerminalPartCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceTerminalPresetCommand terminal:
                    return FreightQueries.PresetPlaces(terminal.FacilityType, terminal.At, terminal.Yaw);
                case ConvertYardCommand convert:
                    return new[] { convert.Point.xz };
                default:
                    return null;
            }
        }

        // The ramps, stairs and lifts that take a level crossing's place, up to 200 m each way; null where none can be built.
        static List<float2> Crossing(BuildCrossingBridgeCommand crossing, EntityManager em)
        {
            // Asked before the command is checked.
            if (crossing.Validate() != null || !Core.Terrain.MapSession.HasMap) return null;
            Entity node = RoadNetworkEditor.FindNode(em, crossing.Point, BuildCrossingBridgeCommand.Radius);
            CrossingBridgePlan plan = BuildCrossingBridgeCommand.Plan(em, node, crossing.Ends, crossing.Bridges, crossing.Context);
            if (plan.Reason != null) return null;
            var places = new List<float2>();
            foreach ((FreePathRoad road, CrossSection _) in plan.Roads) places.AddRange(Curve(road.Curve));
            foreach ((float3 foot, float3 _) in plan.Lifts) places.Add(foot.xz);
            return places;
        }

        // Every track of a yard, not only the one dragged.
        static IEnumerable<float2> Tracks(LayYardCommand yard)
        {
            // Asked before the command is checked: one that makes no sense has no tracks, and builds nothing.
            if (yard.Roles == null) yield break;
            YardRequest request = yard.Request;
            foreach (float2 p in Curve(request.First)) yield return p;
            foreach (YardTrackPlan track in YardPlanner.Plan(request, null, null).Tracks)
            {
                foreach (float2 p in Curve(track.Curve)) yield return p;
            }
        }

        static IEnumerable<float2> Curve(Bezier3 c) => Curve(c.A, c.B, c.C, c.D);

        // Both ends and the middle of each curve.
        static IEnumerable<float2> Ends(OpenSquare.Core.Roads.Bezier3[] curves)
        {
            foreach (OpenSquare.Core.Roads.Bezier3 curve in curves ?? System.Array.Empty<OpenSquare.Core.Roads.Bezier3>())
            {
                yield return curve.A.xz;
                yield return curve.Position(0.5f).xz;
                yield return curve.D.xz;
            }
        }

        // The map positions of points.
        static IEnumerable<float2> Flat(IEnumerable<float3> points)
        {
            foreach (float3 p in points) yield return p.xz;
        }

        // The corners of a low-traffic neighbourhood; null when there is none of that number.
        static IEnumerable<float2> Corners(int schemeId)
        {
            Core.Traffic.LowTrafficScheme scheme = Core.Terrain.MapSession.HasMap ? Core.Terrain.MapSession.Current.LowTrafficSchemes.Find(schemeId) : null;
            if (scheme == null) return null;
            var corners = new List<float2>(scheme.Points.Count);
            foreach ((float x, float z) in scheme.Points) corners.Add(new float2(x, z));
            return corners;
        }

        // Every corner and crossing of the grid's blocks.
        static IEnumerable<float2> Corners(OpenSquare.Core.Roads.StreetGrid grid)
        {
            var along = new float2(math.cos(grid.Angle), math.sin(grid.Angle));
            var across = new float2(-along.y, along.x);
            var from = new float2(grid.CentreX, grid.CentreZ) - along * (grid.Width * 0.5f) - across * (grid.Depth * 0.5f);
            for (int i = 0; i <= grid.Columns; i++)
            {
                for (int j = 0; j <= grid.Rows; j++)
                {
                    yield return from + along * (i * grid.BlockSize) + across * (j * grid.BlockDepth);
                }
            }
        }

        // The ends and seven points between them, on the curve.
        static IEnumerable<float2> Curve(float3 a, float3 b, float3 c, float3 d)
        {
            for (int k = 0; k <= 8; k++)
            {
                float t = k / 8f, u = 1f - t;
                float3 p = u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
                yield return p.xz;
            }
        }
    }
}
