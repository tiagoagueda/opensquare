using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// What the props tool's copy takes (issues #706, #688): the hand-placed props, trees and
    /// buildings, the roads and tracks, utility lines, utility facilities and service buildings
    /// within a circle (a click) or a rectangle (a drag, <see cref="AreaSelection"/>); and the one
    /// command that puts a copy down again (<see cref="Paste"/>). A road or line is taken when
    /// both its ends lie inside; a landmark's own decks are not (they come with their landmark),
    /// nor a real landmark, nor a service building with no model. Heights are kept as heights
    /// above the ground, so a copy follows the ground where it is put down.
    /// </summary>
    public static class CopyPieces
    {
        /// <summary>The copy of everything within <paramref name="radius"/> of a point (a click).</summary>
        public static PlacedGroup Near(EntityManager em, float2 centre, float radius)
        {
            float r2 = radius * radius;
            return Take(em, p => math.distancesq(p, centre) <= r2);
        }

        /// <summary>The copy of everything inside a rectangle (a drag, issue #688).</summary>
        public static PlacedGroup Inside(EntityManager em, AreaSelection area) => Take(em, p => area.Contains(p.x, p.y));

        /// <summary>What a copy took when it may hold drawn stations (#1523).</summary>
        public sealed class Copied
        {
            /// <summary>The pieces to hold and draw: all of the copy, or a station blueprint's other pieces.</summary>
            public PlacedGroup Group;

            /// <summary>The whole copy as a blueprint, put down as a station preset is, when it holds a drawn station; else null.</summary>
            public Blueprint Station;

            /// <summary>The middle of what a <see cref="Station"/> blueprint was copied from, on the map.</summary>
            public float2 Middle;

            /// <summary>Why each piece left out was, marked for translation.</summary>
            public readonly List<string> LeftOut = new List<string>();

            public bool IsEmpty => Station == null && Group.IsEmpty;
        }

        // TRANSLATORS: Why track is not in a copy that holds a station, after "2 pieces left out: "
        public static readonly string TrackStays = Translations.Mark("a copied station goes onto track that is there, so track is not copied with it");

        /// <summary>As <see cref="Near"/>, with the drawn stations there (#1523).</summary>
        public static Copied WithStationsNear(EntityManager em, float2 centre, float radius)
        {
            float r2 = radius * radius;
            return WithStations(em, p => math.distancesq(p, centre) <= r2);
        }

        /// <summary>As <see cref="Inside"/>, with the drawn stations there (#1523).</summary>
        public static Copied WithStationsInside(EntityManager em, AreaSelection area) => WithStations(em, p => area.Contains(p.x, p.y));

        /// <summary>
        /// The copy of everything inside, drawn stations too (<see cref="StationCopier"/>). With a station it is a blueprint that
        /// fits onto track as a preset does, its other pieces turned into the station's frame; the railway and tram track
        /// inside is left out, for the copy stands beside track already laid and never brings a throat (X4).
        /// </summary>
        static Copied WithStations(EntityManager em, Func<float2, bool> inside)
        {
            var copied = new Copied();
            Blueprint station = StationCopier.Take(em, inside, copied.LeftOut, out PresetPose pose);
            if (station == null)
            {
                copied.Group = Take(em, inside);
                return copied;
            }

            PlacedGroup others = Take(em, inside, copied.LeftOut);
            float2 at = pose.Local(new float2(others.OriginX, others.OriginZ));
            others.Turn(-pose.Heading);
            Blueprint pieces = BlueprintSections.ToBlueprint(others, string.Empty, null);
            StationCopy.Add(station, pieces, at.x, at.y);
            station.Traffic = pieces.Traffic;
            station.Created = pieces.Created;
            // TRANSLATORS: The name of a copied drawn station until the player gives it one
            station.Name = Translations.T("Station");
            float2 middle = StationCopy.Measure(station);
            copied.Station = station;
            copied.Middle = pose.Apply(middle.x, middle.y);
            copied.Group = BlueprintSections.ToGroup(station, new List<string>());
            return copied;
        }

        /// <summary>Everything inside but drawn stations; with <paramref name="trackLeftOut"/> no railway or tram track, each said in it.</summary>
        static PlacedGroup Take(EntityManager em, Func<float2, bool> inside, List<string> trackLeftOut = null)
        {
            var picked = new List<(string assetId, float x, float z, float yaw, float size)>();
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                if (picked.Count >= PlacedGroup.MaxItems) break;
                if (!inside(placed.Position)) continue;
                CatalogAsset a = AssetCatalog.Current.Find(placed.AssetKey);
                if (a == null || a.Definition.Unique || !PlaceAssetsCommand.CanPlace(a.Definition)) continue;
                picked.Add((a.FullId, placed.Position.x, placed.Position.y, placed.Yaw, placed.SizeFactor));
            }

            return PlacedGroup.Of(picked, Roads(em, inside, trackLeftOut), Wires(em, inside), Services(em, inside), Facilities(em, inside));
        }

        /// <summary>The road and track segments with both ends inside, as PlacedGroup.Of takes them.</summary>
        static List<(float[] points, int vertical, object section)> Roads(EntityManager em, Func<float2, bool> inside, List<string> trackLeftOut)
        {
            var list = new List<(float[] points, int vertical, object section)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < segments.Length && list.Count < PlacedGroup.MaxPieces; i++)
            {
                RoadSegment s = segments[i];
                if (!inside(s.Curve.A.xz) || !inside(s.Curve.D.xz)) continue;
                if (em.HasComponent<LandmarkDeck>(entities[i])) continue;
                CrossSection section = RoadNetworkEditor.InHand(em, entities[i]);   // #1729: laid out for the map; built for the sides of the place it is put down
                if (trackLeftOut != null && section != null && section.Network != TrackNetwork.Road)
                {
                    trackLeftOut.Add(TrackStays);
                    continue;
                }

                list.Add((Points(s.Curve), (int)s.Vertical, section));
            }

            return list;
        }

        /// <summary>The utility lines with both ends inside.</summary>
        static List<(string type, float ax, float ay, float az, float bx, float by, float bz)> Wires(EntityManager em, Func<float2, bool> inside)
        {
            var list = new List<(string type, float ax, float ay, float az, float bx, float by, float bz)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<UtilityLine> lines = q.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            for (int i = 0; i < lines.Length && list.Count < PlacedGroup.MaxPieces; i++)
            {
                UtilityLine line = lines[i];
                if (!em.HasComponent<UtilityPoint>(line.A) || !em.HasComponent<UtilityPoint>(line.B)) continue;
                float3 a = em.GetComponentData<UtilityPoint>(line.A).Position, b = em.GetComponentData<UtilityPoint>(line.B).Position;
                if (!inside(a.xz) || !inside(b.xz)) continue;
                list.Add((line.Type.ToString(), a.x, a.y - Ground(a.x, a.z), a.z, b.x, b.y - Ground(b.x, b.z), b.z));
            }

            return list;
        }

        /// <summary>The utility facilities standing inside (issue #688): a substation, a pump, a plant.</summary>
        static List<(string type, float x, float y, float z, float yaw)> Facilities(EntityManager em, Func<float2, bool> inside)
        {
            var list = new List<(string type, float x, float y, float z, float yaw)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
            using NativeArray<UtilityFacility> facilities = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
            for (int i = 0; i < facilities.Length && list.Count < PlacedGroup.MaxPieces; i++)
            {
                UtilityFacility f = facilities[i];
                if (!inside(f.Position.xz)) continue;
                string type = f.Type.ToString();
                if (UtilityCatalog.Facility(type) == null) continue;
                list.Add((type, f.Position.x, f.Position.y - Ground(f.Position.x, f.Position.z), f.Position.z, f.Yaw));
            }

            return list;
        }

        /// <summary>The service buildings standing inside, by the asset each shows.</summary>
        static List<(string id, float x, float z, float yaw)> Services(EntityManager em, Func<float2, bool> inside)
        {
            var list = new List<(string id, float x, float z, float yaw)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>());
            using NativeArray<ServiceBuilding> buildings = q.ToComponentDataArray<ServiceBuilding>(Allocator.Temp);
            var sorted = new List<ServiceBuilding>(buildings.ToArray());
            sorted.Sort((x, y) => x.Id.CompareTo(y.Id));
            foreach (ServiceBuilding b in sorted)
            {
                if (list.Count >= PlacedGroup.MaxPieces) break;
                if (!inside(b.Position)) continue;
                CatalogAsset asset = AssetCatalog.Current?.Find(b.AssetKey);
                if (asset == null) continue;
                list.Add((asset.FullId, b.Position.x, b.Position.y, b.Yaw));
            }

            return list;
        }

        /// <summary>
        /// The one command that puts a copy down with its middle at a point (issue #688): its roads first,
        /// so lines and buildings find them, then its lines, facilities and service buildings, then one place
        /// command per kind of prop, each with its sizes. Each part is priced and refused as by its own tool.
        /// </summary>
        public static PasteBlueprintCommand Paste(PlacedGroup group, float2 centre)
        {
            var roads = new List<BuildRoadCommand>();
            foreach (PlacedGroup.Road road in group.Roads)
            {
                float[] p = PlacedGroup.RoadAt(road, centre.x, centre.y);
                var curve = new Bezier3(At(p, 0), At(p, 1), At(p, 2), At(p, 3));
                roads.Add(new BuildRoadCommand(curve, GameSession.TerraformContext, road.Section as CrossSection, (RoadVerticalMode)road.Vertical));
            }

            var lines = new List<BuildUtilityLineCommand>();
            foreach (PlacedGroup.Wire w in group.Wires)
            {
                float ax = centre.x + w.Ax, az = centre.y + w.Az, bx = centre.x + w.Bx, bz = centre.y + w.Bz;
                lines.Add(new BuildUtilityLineCommand(w.Type, new float3(ax, Ground(ax, az) + w.Ay, az), new float3(bx, Ground(bx, bz) + w.By, bz)));
            }

            var facilities = new List<PlaceUtilityFacilityCommand>();
            foreach (PlacedGroup.Facility f in group.Facilities)
            {
                float x = centre.x + f.Dx, z = centre.y + f.Dz;
                facilities.Add(new PlaceUtilityFacilityCommand(f.Type, new float3(x, Ground(x, z) + f.Dy, z), f.Yaw));
            }

            var services = new List<PlaceServiceBuildingCommand>();
            foreach (PlacedGroup.Service s in group.Services)
            {
                services.Add(new PlaceServiceBuildingCommand(s.Id, new float2(centre.x + s.Dx, centre.y + s.Dz), s.Yaw));
            }

            var props = new List<PlaceAssetsCommand>();
            foreach ((string assetId, List<(float x, float z)> pts, List<float> headings, List<float> sizes) in group.SizedBatches(centre.x, centre.y))
            {
                if (props.Count >= PasteBlueprintCommand.MaxPropBatches) break;
                var points = new float2[pts.Count];
                for (int i = 0; i < points.Length; i++) points[i] = new float2(pts[i].x, pts[i].z);
                props.Add(new PlaceAssetsCommand(assetId, points, headings.ToArray()) { Sizes = sizes.ToArray() });
            }

            return new PasteBlueprintCommand(roads.ToArray(), lines.ToArray(), facilities.ToArray(), services.ToArray(), props.ToArray());
        }

        /// <summary>A curve as twelve numbers, each height above the ground under it.</summary>
        static float[] Points(in Bezier3 c)
        {
            var p = new float[12];
            float3[] all = { c.A, c.B, c.C, c.D };
            for (int k = 0; k < 4; k++)
            {
                p[k * 3] = all[k].x;
                p[k * 3 + 1] = all[k].y - Ground(all[k].x, all[k].z);
                p[k * 3 + 2] = all[k].z;
            }

            return p;
        }

        /// <summary>Control point <paramref name="k"/> of twelve numbers on the map, on the ground under it plus its height.</summary>
        static float3 At(float[] p, int k)
        {
            float x = p[k * 3], z = p[k * 3 + 2];
            return new float3(x, Ground(x, z) + p[k * 3 + 1], z);
        }

        static float Ground(float x, float z) => MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;
    }
}
