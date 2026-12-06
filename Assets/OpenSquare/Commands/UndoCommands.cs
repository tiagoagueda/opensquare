using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Takes back one thing a player built (issue #484): the inverse of a
    /// road, a street grid, zoning, props or a public service building. It
    /// is an ordinary command, sent and applied on every machine like the
    /// build it undoes, and it names what to take back by where it is and
    /// when it was built, never by entity ids, so every machine undoes the
    /// same thing. <see cref="BuildUndo"/> makes it from the player's own
    /// builds.
    ///
    /// Only what is still inside the window (<see cref="WindowMs"/>, the road
    /// rules' full-refund days) is undone, and it gives back what was paid:
    /// roads through the road demolition rules (their full price that soon),
    /// a service building the city's share of its price (its build day is
    /// saved, so every machine agrees). Zoning and props are free. A road
    /// segment is taken back only when it was built at <see cref="BuiltMs"/>,
    /// and a zone cell only when it still holds the zone painted, so what
    /// someone else built or zoned since stays.
    /// </summary>
    public sealed class UndoBuildCommand : ISimCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand
    {
        /// <summary>The most road points, zone cells and ids one undo carries.</summary>
        public const int MaxPoints = 1 << 16, MaxCells = 1 << 20, MaxIds = PlaceAssetsCommand.MaxCopies;

        /// <summary>How near a road point a segment is looked for, metres: the points lie on the road's centre line.</summary>
        public const float SearchRadius = 0.5f;

        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            Kind <= UndoKind.ServiceBuilding ? null : $"Kind {(int)Kind} is not one the game knows",
            CommandLimits.Count("Points", Points, MaxPoints),
            CommandLimits.Count("Cells", Cells, MaxCells),
            CommandLimits.Count("Before", Before, MaxCells),
            CommandLimits.Count("Ids", Ids, MaxIds),
            (Cells?.Length ?? 0) == (Before?.Length ?? 0) ? null : "Cells and Before differ in length");

        public readonly UndoKind Kind;

        /// <summary>The calendar millisecond the build applied.</summary>
        public readonly long BuiltMs;

        /// <summary>Roads and grids: points on every segment built.</summary>
        public readonly float3[] Points;

        /// <summary>Zoning: the cells changed (level 0), what each was before, and the value painted.</summary>
        public readonly int2[] Cells;
        public readonly byte[] Before;
        public readonly byte After;

        /// <summary>Props: their ids; a service building: its id alone.</summary>
        public readonly int[] Ids;

        /// <summary>True in the scenario editor: no window, nothing paid back.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Pieces taken back: road segments, zone cells, props, buildings.</summary>
        public int Undone { get; private set; }

        /// <summary>What came back to the city, cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>Why nothing (or not all) was undone, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        UndoBuildCommand(UndoKind kind, long builtMs, float3[] points = null, int2[] cells = null, byte[] before = null, byte after = 0,
            int[] ids = null)
        {
            Kind = kind;
            BuiltMs = builtMs;
            Points = points ?? System.Array.Empty<float3>();
            Cells = cells ?? System.Array.Empty<int2>();
            Before = before ?? System.Array.Empty<byte>();
            After = after;
            Ids = ids ?? System.Array.Empty<int>();
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>Undoes a road or a street grid: the segments built at <paramref name="builtMs"/> under <paramref name="points"/>.</summary>
        public static UndoBuildCommand ForRoads(UndoKind kind, long builtMs, float3[] points) =>
            new UndoBuildCommand(kind == UndoKind.StreetGrid ? UndoKind.StreetGrid : UndoKind.Road, builtMs, points: points);

        /// <summary>Undoes zoning: the cells back to what they were, where they still hold <paramref name="after"/>.</summary>
        public static UndoBuildCommand ForZoning(long builtMs, int2[] cells, byte[] before, byte after) =>
            new UndoBuildCommand(UndoKind.Zoning, builtMs, cells: cells, before: before, after: after);

        /// <summary>Undoes props placed by hand, by their ids.</summary>
        public static UndoBuildCommand ForProps(long builtMs, int[] ids) => new UndoBuildCommand(UndoKind.Props, builtMs, ids: ids);

        /// <summary>Undoes a public service building, by its id.</summary>
        public static UndoBuildCommand ForServiceBuilding(long builtMs, int id) =>
            new UndoBuildCommand(UndoKind.ServiceBuilding, builtMs, ids: new[] { id });

        /// <summary>How long after building it something can be undone: the road rules' full-refund days.</summary>
        public static long WindowMs => System.Math.Max(0, RoadCostRules.Current.RefundDays) * GameCalendar.MsPerDay;

        int Id => Ids != null && Ids.Length > 0 ? Ids[0] : 0;

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            switch (Kind)
            {
                case UndoKind.Road:
                case UndoKind.StreetGrid:
                {
                    // As a bulldozer there: the state's roads need the state's permission.
                    var seen = new HashSet<string>();
                    foreach (float3 p in Points ?? System.Array.Empty<float3>())
                    {
                        string permission = RoadCharges.PermissionAt(em, p, SearchRadius, Permissions.RoadsDemolish);
                        if (seen.Add(permission)) yield return permission;
                    }

                    if (seen.Count == 0) yield return Permissions.RoadsDemolish;
                    break;
                }

                case UndoKind.Zoning:
                    yield return Permissions.PlanningZone;
                    break;
                case UndoKind.Props:
                    yield return Permissions.PropsPlace;
                    break;
                case UndoKind.ServiceBuilding:
                    yield return ServiceOwnership.BuildPermission(ServiceCommandTypes.Of(em, Id));
                    break;
            }
        }

        /// <summary>Where it acts: a territorial office undoes only inside its district (issue #327).</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new List<float2>();
            switch (Kind)
            {
                case UndoKind.Road:
                case UndoKind.StreetGrid:
                    foreach (float3 p in Points ?? System.Array.Empty<float3>()) places.Add(p.xz);
                    break;
                case UndoKind.Zoning:
                    if (MapSession.HasMap && Cells != null && Cells.Length > 0)
                    {
                        // At most 64 cells, spread over the stroke, as a brush is checked at its centre and rim.
                        CategoryLayer zoning = MapSession.Current.Zoning;
                        int step = System.Math.Max(1, Cells.Length / 64);
                        for (int i = 0; i < Cells.Length; i += step) places.Add(zoning.CellPosition(0, Cells[i].x, Cells[i].y));
                    }

                    break;
                case UndoKind.Props:
                {
                    var ids = new HashSet<int>(Ids ?? System.Array.Empty<int>());
                    foreach (PlacedAsset a in PlacedAssets.All(em))
                    {
                        if (ids.Contains(a.Id)) places.Add(a.Position);
                    }

                    break;
                }

                case UndoKind.ServiceBuilding:
                    places.AddRange(ServiceCommandTypes.PlaceOf(em, Id));
                    break;
            }

            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            long now = AssetCalendar.TryNow(entityManager, out long ms) ? ms : BuiltMs;
            if (!Editor && !UndoHistory<UndoBuildCommand>.InWindow(BuiltMs, now, WindowMs))
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            switch (Kind)
            {
                case UndoKind.Road:
                case UndoKind.StreetGrid:
                    UndoRoads(entityManager, tick);
                    break;
                case UndoKind.Zoning:
                    UndoZoning();
                    break;
                case UndoKind.Props:
                    UndoProps(entityManager);
                    break;
                case UndoKind.ServiceBuilding:
                    UndoServiceBuilding(entityManager);
                    break;
            }

            if (Undone == 0 && Reason == null)
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
            }
        }

        void UndoRoads(EntityManager em, ulong tick)
        {
            foreach (float3 p in Points ?? System.Array.Empty<float3>())
            {
                // A point may lie on several pieces of the road once another road split it: take each built then.
                for (int tries = 0; tries < 4; tries++)
                {
                    Entity segment = RoadNetworkEditor.FindSegment(em, p, SearchRadius, out _);
                    if (segment == Entity.Null || !em.HasComponent<RoadBuilt>(segment) || em.GetComponentData<RoadBuilt>(segment).CalendarMs != BuiltMs)
                    {
                        break;
                    }

                    // The bulldozer's own rules: walls, landmark decks, the state's lines, and the refund.
                    var bulldoze = new BulldozeRoadCommand(p, SearchRadius);
                    bulldoze.Apply(em, tick);
                    if (!bulldoze.Removed)
                    {
                        Reason ??= bulldoze.Reason;
                        break;
                    }

                    Undone++;
                    RefundCents += bulldoze.RefundCents;
                }
            }
        }

        void UndoZoning()
        {
            if (!MapSession.HasMap || Cells == null || Before == null)
            {
                return;
            }

            CategoryLayer zoning = MapSession.Current.Zoning;
            var byValue = new SortedDictionary<byte, List<int2>>();
            for (int i = 0; i < Cells.Length && i < Before.Length; i++)
            {
                int2 c = Cells[i];
                if (c.x < 0 || c.y < 0 || c.x >= zoning.CellsX(0) || c.y >= zoning.CellsZ(0) || zoning.Get(0, c.x, c.y) != After)
                {
                    continue; // zoned again since: that stays
                }

                if (!byValue.TryGetValue(Before[i], out List<int2> list))
                {
                    byValue[Before[i]] = list = new List<int2>();
                }

                list.Add(c);
            }

            foreach (KeyValuePair<byte, List<int2>> group in byValue)
            {
                Undone += zoning.SetCells(group.Value, group.Key);
            }
        }

        void UndoProps(EntityManager em)
        {
            var ids = new HashSet<int>(Ids ?? System.Array.Empty<int>());
            if (!Editor && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, ids) is string refusal)
            {
                Reason = refusal;
                return;
            }

            Undone = PlacedAssets.Remove(em, ids);
        }

        void UndoServiceBuilding(EntityManager em)
        {
            int id = Id;
            if (!ServiceBuildings.TryFind(em, id, out _, out ServiceBuilding building))
            {
                return;
            }

            if (!ServiceCommandTypes.PlayerRuns(em, id))
            {
                Reason = Translations.Mark("The state runs this service.");
                return;
            }

            // Its build day is saved, so every machine checks the window alike, whatever the command says.
            long today = AssetCalendar.TryNow(em, out long now) ? GameCalendar.DayNumber(now) : building.BuiltDay;
            if (!Editor && today - building.BuiltDay > System.Math.Max(0, RoadCostRules.Current.RefundDays))
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            ServiceType type = ServiceCommandTypes.Of(em, id);
            long refund = Editor || type == null ? 0 : ServiceOwnership.CityCost(type.CategoryId, type.BuildCostCents);
            if (!ServiceBuildings.Remove(em, id))
            {
                return;
            }

            Undone = 1;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null && refund > 0)
            {
                budget.Receive("refund:services", refund);
                RefundCents = refund;
            }
        }
    }

    /// <summary>What the build commands note for undo (issue #484), while they apply.</summary>
    public static class UndoCapture
    {
        /// <summary>Points a quarter, half and three quarters along each segment: one lies on every piece, even after another road splits it.</summary>
        public static float3[] PointsOn(EntityManager em, IReadOnlyList<Entity> segments)
        {
            if (segments == null || segments.Count == 0)
            {
                return System.Array.Empty<float3>();
            }

            var points = new List<float3>(segments.Count * 3);
            foreach (Entity s in segments)
            {
                if (!em.Exists(s) || !em.HasComponent<RoadSegment>(s)) continue;
                Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                points.Add(curve.Position(0.25f));
                points.Add(curve.Position(0.5f));
                points.Add(curve.Position(0.75f));
            }

            return points.ToArray();
        }

        /// <summary>The level-0 zone cells within <paramref name="radius"/> of a point, with their values now (before a brush paints them).</summary>
        public static List<(int2 Cell, byte Value)> ZoneCellsAround(TerrainMap map, float2 centre, float radius)
        {
            var cells = new List<(int2, byte)>();
            if (map == null) return cells;
            CategoryLayer zoning = map.Zoning;
            float2 min = map.Definition.Min;
            int2 lo = math.max((int2)math.floor((centre - radius - min) / zoning.CellSize), 0);
            int2 hi = math.min((int2)math.ceil((centre + radius - min) / zoning.CellSize), new int2(zoning.CellsX(0) - 1, zoning.CellsZ(0) - 1));
            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    if (math.distance(zoning.CellPosition(0, i, j), centre) > radius) continue;
                    cells.Add((new int2(i, j), zoning.Get(0, i, j)));
                }
            }

            return cells;
        }

        /// <summary>The zone cells listed, with their values now.</summary>
        public static List<(int2 Cell, byte Value)> ZoneCells(TerrainMap map, IReadOnlyList<int2> list)
        {
            var cells = new List<(int2, byte)>(list?.Count ?? 0);
            if (map == null || list == null) return cells;
            CategoryLayer zoning = map.Zoning;
            foreach (int2 c in list)
            {
                if (c.x < 0 || c.y < 0 || c.x >= zoning.CellsX(0) || c.y >= zoning.CellsZ(0)) continue;
                cells.Add((c, zoning.Get(0, c.x, c.y)));
            }

            return cells;
        }

        /// <summary>Of the cells noted before painting, those that changed, and what each was; null when none did or there are too many to undo.</summary>
        public static ZoneUndo Changed(TerrainMap map, List<(int2 Cell, byte Value)> before, byte painted)
        {
            if (map == null || before == null) return null;
            CategoryLayer zoning = map.Zoning;
            var cells = new List<int2>();
            var values = new List<byte>();
            foreach ((int2 cell, byte value) in before)
            {
                if (value == painted || zoning.Get(0, cell.x, cell.y) != painted) continue;
                cells.Add(cell);
                values.Add(value);
            }

            return cells.Count == 0 || cells.Count > UndoBuildCommand.MaxCells ? null : new ZoneUndo(cells.ToArray(), values.ToArray(), painted);
        }
    }

    /// <summary>The zone cells a stroke changed and what each was before, for undo (issue #484).</summary>
    public sealed class ZoneUndo
    {
        public readonly int2[] Cells;
        public readonly byte[] Before;
        public readonly byte After;

        public ZoneUndo(int2[] cells, byte[] before, byte after)
        {
            Cells = cells;
            Before = before;
            After = after;
        }
    }
}
