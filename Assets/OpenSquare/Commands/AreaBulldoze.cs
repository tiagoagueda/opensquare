using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// What an area bulldoze (issue #689; docs/ROADS.md, "Clearing an area")
    /// would take from a rectangle: for each thing wholly inside it, the
    /// ordinary command that removes that one thing. Nothing here changes the
    /// world: the tool queues the commands once the player confirms, so each
    /// is priced, refunded, refused or put to a vote, and checked against the
    /// player's offices, as when done by hand.
    ///
    /// A road, a line, a gallery or a mall counts when all of it is inside; a
    /// building, a service building, a prop or a tree when its centre is.
    /// Overhead lines, utility facilities and oil pipelines are taken too
    /// (issue #828, the utilities filter), and so are transport stops,
    /// stations, depots and car parks (their centre inside), the loading
    /// places, stores and gates of freight terminals (#1363, the same), and walls and
    /// canals (wholly inside; a wall built with a road or a building goes
    /// with it). Natural woodland is taken only with a state permit (M13
    /// wave 2, <see cref="WoodlandPermit"/>): it is one item for the whole
    /// rectangle, and the tool leaves it out, with the reason, for a player who
    /// has no permit. A landmark's own deck and lines are left alone. Drawn
    /// platforms go with the track beside them (<see cref="AreaBulldozePlatforms"/>, #1580).
    /// </summary>
    public static class AreaBulldoze
    {
        /// <summary>The point commands reach no further than this from the thing they name, metres.</summary>
        internal const float PickRadius = 0.1f;

        /// <summary>Where along a line to point at it: the middle first, then further along if something else is there.</summary>
        static readonly float[] s_PickAt = { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f };

        public readonly struct Item
        {
            public readonly DemolitionFilter Kind;
            public readonly ISimCommand Command;

            /// <summary>What to light up: the road's or line's centre line, or a point (all four control points the same).</summary>
            public readonly Bezier3 Shape;

            /// <summary>Half the width to light up, metres.</summary>
            public readonly float HalfWidth;

            /// <summary>For a long curved thing (a canal, a wall): the pieces to light up instead of <see cref="Shape"/>; null for none.</summary>
            public readonly Bezier3[] Parts;

            /// <summary>For a placed prop or tree: what it was, to put it back when the clearing is undone (issue #828); null for the rest.</summary>
            public readonly string AssetId;

            /// <summary>Where it stood and its heading, degrees.</summary>
            public readonly float2 AssetPosition;
            public readonly float AssetYaw;

            /// <summary>For a stop, wall or canal: the ordinary command that would build it again, to put it back when the clearing is undone (M13 wave 2); null for the rest.</summary>
            public readonly ISimCommand Remake;

            /// <summary>How many things this stands for in the count the panel shows (a woodland item stands for each stand of trees).</summary>
            public readonly int Pieces;

            public Item(DemolitionFilter kind, ISimCommand command, Bezier3 shape, float halfWidth, Bezier3[] parts = null,
                string assetId = null, float2 assetPosition = default, float assetYaw = 0f, ISimCommand remake = null, int pieces = 1)
            {
                Kind = kind;
                Command = command;
                Shape = shape;
                HalfWidth = halfWidth;
                Parts = parts;
                AssetId = assetId;
                AssetPosition = assetPosition;
                AssetYaw = assetYaw;
                Remake = remake;
                Pieces = pieces;
            }

            public bool IsPoint => math.all(Shape.A == Shape.D) && math.all(Shape.B == Shape.C);
        }

        public sealed class Found
        {
            /// <summary>Everything removable in the rectangle, in the order to remove it (lines before the galleries they run in).</summary>
            public readonly List<Item> Items = new List<Item>();

            /// <summary>Things in the rectangle that no command can name apart from something else lying on them.</summary>
            public int Hidden;

            /// <summary>Natural woodland inside the rectangle that stays because it is protected (a reserve), stands.</summary>
            public int ProtectedWoodland;

            /// <summary>Drawn platforms that stay, with their track: lines stop at them, they are a landmark's, or they are not wholly inside (#1580).</summary>
            public int PlatformsStay => Staying.Count;
            internal readonly HashSet<Entity> Staying = new HashSet<Entity>();

            public int Count(DemolitionFilter kind)
            {
                int n = 0;
                foreach (Item item in Items)
                {
                    if (item.Kind == kind) n += item.Pieces;
                }

                return n;
            }

            /// <summary>
            /// What one confirmation removes: the items of the filter, at most
            /// <see cref="AreaSelection.MaxItems"/>; <paramref name="leftOut"/> are over that.
            /// </summary>
            public List<Item> Select(DemolitionFilter filter, out int leftOut)
            {
                var chosen = new List<Item>();
                foreach (Item item in Items)
                {
                    if ((filter & item.Kind) != 0) chosen.Add(item);
                }

                leftOut = AreaSelection.Bound(chosen);
                return chosen;
            }
        }

        public static Found Find(EntityManager em, in AreaSelection area)
        {
            var found = new Found();
            AddUtilityLines(em, area, found);
            AddUtilityFacilities(em, area, found);
            AddOilPipelines(area, found);
            AddTransport(em, area, found);
            AddFreight(em, area, found);   // before the roads: a track stays while goods are loaded beside it
            var platforms = new HashSet<Entity>();
            var tracks = new HashSet<Entity>();
            AreaBulldozePlatforms.Add(em, area, found, ActsAsState, platforms, tracks); // before the roads: track goes once its platforms have (#1580)
            AddRoads(em, area, found, platforms, tracks);
            AddBuildings(em, area, found);
            AddPlacedAssets(em, area, found);
            AddWaterworks(em, area, found); // after what stands on the ground they hold (#1808)
            AddGalleries(em, area, found); // after the lines: a gallery goes once empty
            AddMalls(em, area, found);
            AddWoodland(area, found);
            return found;
        }

        /// <summary>The player acts as the state (<c>state.grid</c>); each command checks it again for its issuer (issue #818).</summary>
        static bool ActsAsState => Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);

        /// <summary>
        /// Why an item's command would be refused for another level's line it
        /// would destroy (issue #818), or null: the tool leaves such items out
        /// before anything is confirmed.
        /// </summary>
        public static string StateRefusal(EntityManager em, ISimCommand command)
        {
            switch (command)
            {
                case RemoveUtilityCommand utility:
                    return UtilityEditor.CheckRemove(em, utility.Point, utility.Radius, utility.Editor, utility.AsState);
                case BulldozeRoadCommand road:
                    Entity segment = RoadNetworkEditor.FindSegment(em, road.Point, road.Radius, out _);
                    return road.Editor || road.AsState || segment == Entity.Null
                        ? null
                        : UtilityEditor.RoadRemovalRefusal(SegmentCrossSection.Read(em, segment));
                case RemovePlacedAssetsCommand props:
                    HashSet<int> ids = RemovePlacedAssetsCommand.IdsNear(em, props.Centre, props.Radius);
                    return (props.Editor || props.AsState ? null : UtilityEditor.DeckRemovalRefusal(em, ids)) ?? FreightGuard.DeckRemovalRefusal(em, ids);
                default:
                    return null;
            }
        }

        static bool Inside(in AreaSelection area, float3 p) => area.Contains(p.x, p.z);

        static Bezier3 Point(float3 p) => new Bezier3(p, p, p, p);

        /// <summary>Whether all of a curve is inside, looked at in five places.</summary>
        internal static bool AllOf(in AreaSelection area, in Bezier3 curve)
        {
            for (int k = 0; k <= 4; k++)
            {
                if (!Inside(area, curve.Position(k / 4f))) return false;
            }

            return true;
        }

        /// <summary>A point that names this segment and no other lying on it; false when there is none.</summary>
        internal static bool PointOn(EntityManager em, Entity segment, in Bezier3 curve, out float3 point)
        {
            point = default;
            foreach (float t in s_PickAt)
            {
                point = curve.Position(t);
                if (RoadNetworkEditor.FindSegment(em, point, PickRadius, out _) == segment) return true;
            }

            return false;
        }

        static readonly List<Entity> s_NoPlatforms = new List<Entity>();

        static void AddRoads(EntityManager em, in AreaSelection area, Found found, HashSet<Entity> platforms, HashSet<Entity> tracks)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            bool guarded = Simulation.Stations.StationQueries.Any(em);
            for (int n = 0; n < entities.Length * 2; n++)
            {
                int i = n % entities.Length;
                if (em.HasComponent<SharedStructure>(entities[i]) != n < entities.Length) continue; // second decks before what carries them (#1765)
                Bezier3 curve = segments[i].Curve;
                if (tracks.Contains(entities[i]) || !AllOf(area, curve) || RoadNetworkEditor.IsLandmarkDeck(em, entities[i])) continue;

                // Track beside a platform that stays cannot go (#1388, A8).
                bool kept = false;
                foreach (Entity p in guarded ? Simulation.Stations.PlatformGuard.Guarded(em, entities[i]) : s_NoPlatforms)
                {
                    if (platforms.Contains(p)) continue;
                    kept = true;
                    found.Staying.Add(p);
                }

                if (kept) continue;
                if (PointOn(em, entities[i], curve, out float3 point))
                {
                    found.Items.Add(new Item(AreaBulldozePlatforms.KindOf(em, entities[i]), new BulldozeRoadCommand(point, PickRadius) { AsState = ActsAsState }, curve,
                        SegmentCrossSection.HalfWidth(em, entities[i])));
                }
                else
                {
                    // A tunnel right under a road (or the other way round): the one a point finds goes first, the other next time.
                    found.Hidden++;
                }
            }
        }

        static void AddBuildings(EntityManager em, in AreaSelection area, Found found)
        {
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Core.Zoning.Building>()))
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<Core.Zoning.Building> buildings = query.ToComponentDataArray<Core.Zoning.Building>(Allocator.Temp);
                for (int i = 0; i < entities.Length; i++)
                {
                    float2 centre = buildings[i].Footprint.Centre;
                    if (!area.Contains(centre.x, centre.y) || em.HasComponent<Core.Zoning.UnderDemolition>(entities[i])) continue;
                    found.Items.Add(new Item(DemolitionFilter.Buildings, new DemolishBuildingCommand(centre),
                        Point(new float3(centre.x, 0f, centre.y)), 6f));
                }
            }

            var services = new List<ServiceBuilding>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>()))
            {
                using NativeArray<ServiceBuilding> all = query.ToComponentDataArray<ServiceBuilding>(Allocator.Temp);
                for (int i = 0; i < all.Length; i++)
                {
                    if (area.Contains(all[i].Position.x, all[i].Position.y)) services.Add(all[i]);
                }
            }

            services.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (ServiceBuilding b in services)
            {
                found.Items.Add(new Item(DemolitionFilter.Buildings, new RemoveServiceBuildingCommand(b.Id),
                    Point(new float3(b.Position.x, 0f, b.Position.y)), 8f));
            }
        }

        static void AddPlacedAssets(EntityManager em, in AreaSelection area, Found found)
        {
            var inside = new List<(PlacedAsset asset, DemolitionFilter kind)>();
            var names = new Dictionary<int, string>();
            HashSet<int> units = PlacedBlueprints.UnitIds(em);
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (!area.Contains(a.Position.x, a.Position.y)) continue;
                if (units.Contains(a.Id))
                {
                    found.Hidden++; // a unit of a landmark placed as one goes only with its whole (#1623)
                    continue;
                }

                CatalogAsset known = AssetCatalog.Current.Find(a.AssetKey);
                inside.Add((a, GreenCover.IsTree(known?.Definition) ? DemolitionFilter.Trees : DemolitionFilter.Props));
                if (known != null) names[a.Id] = known.FullId;
            }

            // The command removes all that stands at a point, so where a tree and a prop share one, neither can go alone.
            var byX = new List<(PlacedAsset asset, DemolitionFilter kind)>(inside);
            byX.Sort((a, b) => a.asset.Position.x.CompareTo(b.asset.Position.x));
            var mixed = new HashSet<int>();
            for (int i = 0; i < byX.Count; i++)
            {
                for (int j = i + 1; j < byX.Count && byX[j].asset.Position.x - byX[i].asset.Position.x <= PickRadius; j++)
                {
                    if (byX[i].kind != byX[j].kind && math.distancesq(byX[i].asset.Position, byX[j].asset.Position) <= PickRadius * PickRadius)
                    {
                        mixed.Add(byX[i].asset.Id);
                        mixed.Add(byX[j].asset.Id);
                    }
                }
            }

            foreach ((PlacedAsset a, DemolitionFilter kind) in inside)
            {
                if (mixed.Contains(a.Id))
                {
                    found.Hidden++;
                    continue;
                }

                names.TryGetValue(a.Id, out string assetId);
                found.Items.Add(new Item(kind, new RemovePlacedAssetsCommand(a.Position, PickRadius) { AsState = ActsAsState },
                    Point(new float3(a.Position.x, 0f, a.Position.y)), 1.5f, assetId: assetId, assetPosition: a.Position, assetYaw: a.Yaw));
            }
        }

        static void AddUtilityLines(EntityManager em, in AreaSelection area, Found found)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityLine> lines = query.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                LineType type = UtilityCatalog.Line(lines[i].Type.ToString());
                if (type == null || em.HasComponent<LandmarkUtilityRun>(entities[i])) continue;
                DemolitionFilter kind = type.Overhead ? DemolitionFilter.Utilities : DemolitionFilter.Underground;
                float3 a = em.GetComponentData<UtilityPoint>(lines[i].A).Position;
                float3 b = em.GetComponentData<UtilityPoint>(lines[i].B).Position;
                if (!Inside(area, a) || !Inside(area, b)) continue;

                bool named = false;
                foreach (float t in s_PickAt)
                {
                    float3 p = math.lerp(a, b, t);
                    // The command takes a facility at the point before any line.
                    if (UtilityEditor.FindFacility(em, p, PickRadius) != Entity.Null || UtilityEditor.FindLine(em, p, PickRadius) != entities[i]) continue;
                    found.Items.Add(new Item(kind, new RemoveUtilityCommand(p, PickRadius) { AsState = ActsAsState },
                        Bezier3.Line(a, b), 1f));
                    named = true;
                    break;
                }

                if (!named) found.Hidden++;
            }
        }

        // Utility facilities (issue #828): taken by their point, so one that another stands on, or lies within reach of, waits.
        static void AddUtilityFacilities(EntityManager em, in AreaSelection area, Found found)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityFacility> facilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float3 p = facilities[i].Position;
                if (!Inside(area, p)) continue;
                if (UtilityEditor.FindFacility(em, p, PickRadius) != entities[i])
                {
                    found.Hidden++;
                    continue;
                }

                found.Items.Add(new Item(DemolitionFilter.Utilities, new RemoveUtilityCommand(p, PickRadius) { AsState = ActsAsState }, Point(p), 4f));
            }
        }

        // Oil pipeline segments wholly inside (issue #828); the command takes one by its id.
        static void AddOilPipelines(in AreaSelection area, Found found)
        {
            OilPipelines pipelines = OilPipelineSession.Current;
            if (pipelines == null) return;
            foreach (PipelineSegment s in pipelines.Segments)
            {
                if (!area.Contains(s.A.X, s.A.Z) || !area.Contains(s.B.X, s.B.Z)) continue;
                var a = new float3(s.A.X, 0f, s.A.Z);
                var b = new float3(s.B.X, 0f, s.B.Z);
                found.Items.Add(new Item(DemolitionFilter.Utilities, new RemoveOilPipelineCommand(s.Id), Bezier3.Line(a, b), 1.5f));
            }
        }

        // Transport stops, stations, depots and car parks (issue #828): taken by their point, as a stop is removed by hand.
        static void AddTransport(EntityManager em, in AreaSelection area, Found found)
        {
            // A yard made into a freight terminal goes with the last of its parts.
            HashSet<Entity> converted = YardConversion.ConvertedFacilities(em);
            foreach ((Entity e, Simulation.Transport.TransportFacility f) in Simulation.Transport.TransportEditor.Facilities(em))
            {
                if (!Inside(area, f.Position) || converted.Contains(e)) continue;
                if (Simulation.Transport.TransportEditor.FindFacility(em, f.Position, PickRadius) != e)
                {
                    found.Hidden++; // another stands on it
                    continue;
                }

                Core.Transport.TransportFacilityType type = Core.Transport.TransportCatalog.Type(f.Type.ToString());
                float half = type == null ? 4f : math.max(type.Width, type.Depth) * 0.5f;
                found.Items.Add(new Item(DemolitionFilter.Transport, new RemoveTransportFacilityCommand(f.Position, PickRadius), Point(f.Position), half,
                    remake: new PlaceTransportFacilityCommand(f.Type.ToString(), f.Position, f.Yaw, f.Levels)));
            }
        }

        // The parts of freight terminals (#1363), each by its middle, as removed by hand; their tracks are roads to this tool.
        static void AddFreight(EntityManager em, in AreaSelection area, Found found)
        {
            if (!FreightQueries.Any(em)) return;
            AddFreight<LoadingPlace>(em, area, found, p => new RemoveLoadingPlaceCommand(p));
            AddFreight<FreightStorage>(em, area, found, p => new RemoveFreightStorageCommand(p));
            AddFreight<TerminalPart>(em, area, found, p => new RemoveTerminalPartCommand(p));
        }

        static void AddFreight<T>(EntityManager em, in AreaSelection area, Found found, System.Func<float3, ISimCommand> remove) where T : unmanaged, IComponentData
        {
            var ground = new List<Rect2>();
            foreach (Entity e in FreightQueries.All<T>(em))
            {
                float3 middle = FreightQueries.Middle(em, e);
                if (!Inside(area, middle)) continue;
                ground.Clear();
                FreightQueries.Footprint(em, e, ground);
                if (ground.Count == 0 || FreightQueries.At<T>(em, middle, FreightLimits.Reach) != e)
                {
                    found.Hidden++;
                    continue;
                }

                // Along the longer way of each piece, half as wide as the other.
                var parts = new Bezier3[ground.Count];
                for (int i = 0; i < parts.Length; i++)
                {
                    Rect2 r = ground[i];
                    float2 along = r.HalfSize.x >= r.HalfSize.y ? r.Right * r.HalfSize.x : r.Forward * r.HalfSize.y;
                    float2 a = r.Centre - along, b = r.Centre + along;
                    parts[i] = Bezier3.Line(new float3(a.x, middle.y, a.y), new float3(b.x, middle.y, b.y));
                }

                found.Items.Add(new Item(DemolitionFilter.Transport, remove(middle), parts[0], math.cmin(ground[0].HalfSize), parts, remake: RestoreAreaFreightCommand.Of(em, e)));
            }
        }

        // Walls and canals wholly inside (issue #828); the command takes each by its id. A wall built with a road or a
        // building's pad (issue #571) comes down with it, so it is left to that; one whose building is gone goes with the area (#1810).
        static void AddWaterworks(EntityManager em, in AreaSelection area, Found found)
        {
            Waterworks works = WaterworksSession.Current;
            if (works == null) return;
            HashSet<ulong> standing = null; // the buildings, looked up once for all walls
            foreach (WaterWall w in works.Walls)
            {
                if (w.RoadId != 0 || !AllInside(area, w.Xs, w.Zs) || w.Private && Simulation.Zoning.PadWallSystem.Held(em, w, ref standing)) continue;
                Bezier3[] parts = Parts(w.Xs, w.Zs);
                found.Items.Add(new Item(DemolitionFilter.Waterworks, new RemoveWallCommand(w.Id), parts[0], 1.5f, parts, remake: w.Private ? null : RemakeWall(w)));
            }

            foreach (WaterCanal c in works.Canals)
            {
                if (!AllInside(area, c.Xs, c.Zs)) continue;
                Bezier3[] parts = Parts(c.Xs, c.Zs);
                found.Items.Add(new Item(DemolitionFilter.Waterworks, new RemoveCanalCommand(c.Id), parts[0], math.max(2f, c.MinWidthM * 0.5f), parts,
                    remake: RemakeCanal(c)));
            }
        }

        // What builds a wall again as it was (M13 wave 2, undo): its line, crest or retained top, a retaining wall's foot and side; a quay's berth is left to the default.
        internal static ISimCommand RemakeWall(WaterWall w)
        {
            var line = new float2[w.Xs.Length];
            for (int i = 0; i < line.Length; i++) line[i] = new float2(w.Xs[i], w.Zs[i]);
            bool retaining = w.Kind == WallKind.Retaining;
            bool quay = w.Kind == WallKind.Quay;
            return new BuildWallCommand(w.Kind, line, quay ? float.NaN : w.TopY, retaining ? w.FootY : float.NaN,
                retaining ? w.Type : (RetainingType?)null, w.HighSideLeft, float.NaN, GameSession.IsScenarioEditor);
        }

        internal static ISimCommand RemakeCanal(WaterCanal c)
        {
            var line = new float2[c.Xs.Length];
            for (int i = 0; i < line.Length; i++) line[i] = new float2(c.Xs[i], c.Zs[i]);
            return new DigCanalCommand(line, PerPoint(c.Widths, line.Length, c.MinWidthM), PerPoint(c.Depths, line.Length, c.MinDepthM), c.Bank, c.Use,
                GameSession.IsScenarioEditor);
        }

        // A value at each point of a line: the canal's own, or its narrowest where it keeps none.
        static float[] PerPoint(float[] values, int count, float fallback)
        {
            if (values != null && values.Length == count) return values;
            var all = new float[count];
            for (int i = 0; i < count; i++) all[i] = fallback;
            return all;
        }

        // Natural woodland (M13 wave 2): one item for the whole rectangle, lit stand by stand. Taken only with a state permit
        // (WoodlandPermit), which the tool checks; protected land's woods are counted and stay.
        static void AddWoodland(in AreaSelection area, Found found)
        {
            List<Core.Forestry.WoodlandClearing.Cell> cells =
                Core.Forestry.WoodlandClearing.Find(Simulation.Zoning.ForestrySession.Current, area, out int reserve);
            found.ProtectedWoodland = reserve;
            if (cells.Count == 0) return;

            var parts = new Bezier3[cells.Count];
            const float Half = Core.Forestry.ForestStands.CellMetres * 0.45f;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = Bezier3.Line(new float3(cells[i].X - Half, 0f, cells[i].Z), new float3(cells[i].X + Half, 0f, cells[i].Z));
            }

            var corners = new float[4];
            var cornersZ = new float[4];
            area.Corners(corners, cornersZ);
            found.Items.Add(new Item(DemolitionFilter.Woodland,
                new ClearWoodlandCommand(corners[0], cornersZ[0], corners[2], cornersZ[2], area.AngleDegrees),
                parts[0], Half, parts, pieces: cells.Count));
        }

        static bool AllInside(in AreaSelection area, float[] xs, float[] zs)
        {
            if (xs == null || zs == null || xs.Length < 2 || xs.Length != zs.Length) return false;
            for (int i = 0; i < xs.Length; i++)
            {
                if (!area.Contains(xs[i], zs[i])) return false;
            }

            return true;
        }

        static Bezier3[] Parts(float[] xs, float[] zs)
        {
            var parts = new Bezier3[xs.Length - 1];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = Bezier3.Line(new float3(xs[i], 0f, zs[i]), new float3(xs[i + 1], 0f, zs[i + 1]));
            }

            return parts;
        }

        static void AddGalleries(EntityManager em, in AreaSelection area, Found found)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityGallery>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityGallery> galleries = query.ToComponentDataArray<UtilityGallery>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float3 a = galleries[i].A, b = galleries[i].B;
                if (!Inside(area, a) || !Inside(area, b)) continue;

                bool named = false;
                foreach (float t in s_PickAt)
                {
                    float3 p = math.lerp(a, b, t);
                    if (UtilityGalleryEditor.Find(em, p, PickRadius) != entities[i]) continue;
                    found.Items.Add(new Item(DemolitionFilter.Underground, new RemoveUtilityGalleryCommand(p, PickRadius), Bezier3.Line(a, b), 2f));
                    named = true;
                    break;
                }

                if (!named) found.Hidden++;
            }
        }

        static void AddMalls(EntityManager em, in AreaSelection area, Found found)
        {
            var corners = new float2[4];
            foreach ((Entity _, UndergroundMall mall) in UndergroundMallEditor.Malls(em))
            {
                Core.Underground.MallType type = Core.Underground.UndergroundMalls.Type(mall.Type.ToString());
                if (type == null) continue;
                mall.Footprint(type).Corners(corners);
                bool inside = true;
                foreach (float2 c in corners) inside &= area.Contains(c.x, c.y);
                if (!inside) continue;
                found.Items.Add(new Item(DemolitionFilter.Underground, new RemoveUndergroundMallCommand(mall.Position, PickRadius),
                    Point(mall.Position), math.min(type.Width, type.Depth) * 0.5f));
            }
        }
    }
}
