using System.Collections.Generic;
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
        /// <summary>The map positions (x, z) <paramref name="command"/> builds on, or null when it is not a land command.</summary>
        public static IEnumerable<float2> Of(ISimCommand command)
        {
            switch (command)
            {
                case BuildRoadCommand road:
                    return Curve(road.Curve.A, road.Curve.B, road.Curve.C, road.Curve.D);
                case BulldozeRoadCommand bulldoze:
                    return CommandPermissions.Circle(bulldoze.Point.xz, bulldoze.Radius);
                case SetCrossSectionCommand section:
                    return new[] { section.Point.xz };
                case SetTrackElectrificationCommand track:
                    return Flat(track.Points());
                case SetPieceFeatureCommand feature:
                    return Flat(feature.Points);
                case SetLampChoiceCommand lamps:
                    return Flat(lamps.Points); // #1146
                case BuildRoundaboutCommand roundabout:
                    return CommandPermissions.Circle(roundabout.Point.xz, 40f);
                case BuildRoadGridCommand grid:
                    return Corners(grid.Grid);
                case PaintZoneCommand zone:
                    return CommandPermissions.Circle(zone.Centre, zone.Radius);
                case ZoneAreaCommand area:
                    // A rectangle's corners and middle; a strip or a block by its point (each cell still keeps to the city's boundary).
                    return new[] { area.A, area.B, new float2(area.A.x, area.B.y), new float2(area.B.x, area.A.y), (area.A + area.B) * 0.5f };
                case SetSpeedZoneCommand speedZone:
                    return CommandPermissions.Circle(speedZone.Centre, speedZone.Radius);
                case SetTrackRestrictionCommand restriction:
                    return restriction.Radius > 0f ? CommandPermissions.Circle(restriction.Point.xz, restriction.Radius) : new[] { restriction.Point.xz }; // #1002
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
                    return Curve(yard.Start, yard.Start + (yard.Control - yard.Start) * (2f / 3f), yard.End + (yard.Control - yard.End) * (2f / 3f), yard.End);
                case SetTrackRoleCommand role:
                    return Flat(role.TrackPoints);
                case DrawLoadingPlaceCommand place:
                    return new[] { place.Host == Core.Freight.LoadingHost.Ground ? place.Centre : place.TrackPoint.xz };
                case ResizeLoadingPlaceCommand resize:
                    return new[] { resize.Point.xz };
                case RemoveLoadingPlaceCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceFreightStorageCommand store:
                    return new[] { store.Centre };
                case RemoveFreightStorageCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceTerminalPartCommand part:
                    return new[] { part.Centre };
                case RemoveTerminalPartCommand remove:
                    return new[] { remove.Point.xz };
                case PlaceTerminalPresetCommand terminal:
                    return Simulation.Freight.FreightQueries.PresetPlaces(terminal.FacilityType, terminal.At, terminal.Yaw);
                case ConvertYardCommand convert:
                    return new[] { convert.Point.xz };
                default:
                    return null;
            }
        }

        // The map positions of points.
        static IEnumerable<float2> Flat(IEnumerable<float3> points)
        {
            foreach (float3 p in points) yield return p.xz;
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
