using System.Collections.Generic;
using OpenSquare.Core;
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
    /// The minute to undo in (<see cref="UndoHistory{T}.WindowSeconds"/>) is
    /// real time, so it is checked on the player's own machine before the
    /// command is sent (<see cref="BuildUndo"/>), never here: this reads no
    /// clock. Here it only refuses a command for a build more than
    /// <see cref="MaxTicks"/> ticks old (<see cref="BuiltTick"/>), against a
    /// stale or forged one; the tick is the same on every machine. Whatever
    /// is still there goes, with what was paid back in full: the roads' price
    /// they paid (<see cref="RoadBuilt"/>), a service building the city's
    /// share of its price; zoning and props are free. The road rules'
    /// demolition costs and refund days do not apply. A road segment is taken
    /// back only when it was built at <see cref="BuiltMs"/>, and a zone cell
    /// only when it still holds the zone painted, so what someone else built
    /// or zoned since stays.
    ///
    /// Proved from state every machine has, never from the sender's tick
    /// (issue #1070): roads and the network kinds by their build stamps, which
    /// must be recent (<see cref="MaxStampAgeMs"/>), with only what was paid
    /// for them back; a service building and zoning, which carry no stamp, by
    /// the proof noted as their sender built them (<see cref="UndoLedger"/>).
    /// Refused with nothing taken back it can be sent again, and the proof
    /// stays (#2006); once a part is taken back it is done, and what had to
    /// stay is an ordinary demolition.
    /// </summary>
    public sealed class UndoBuildCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand, IOwnedCommand
    {
        /// <summary>The most road points, zone cells and ids one undo carries.</summary>
        public const int MaxPoints = 1 << 16, MaxCells = 1 << 20, MaxIds = PlaceAssetsCommand.MaxCopies;

        /// <summary>How near a line a road is taken to lie on it, metres.</summary>
        public const float SearchRadius = 0.5f;

        /// <summary>How near a noted split a junction is that split, metres.</summary>
        const float SplitRadius = 0.1f;

        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            Kind <= UndoKind.ServiceBuilding || UndoKinds.Knows(Kind) ? null : $"Kind {(int)Kind} is not one the game knows",
            CommandLimits.Count("Points", Points, MaxPoints),
            CommandLimits.Count("Splits", Splits, MaxPoints),
            CommandLimits.Count("Cells", Cells, MaxCells),
            CommandLimits.Count("Before", Before, MaxCells),
            CommandLimits.Count("Ids", Ids, MaxIds),
            (Cells?.Length ?? 0) == (Before?.Length ?? 0) ? null : "Cells and Before differ in length");

        public readonly UndoKind Kind;

        /// <summary>The calendar millisecond the build applied: its roads' <see cref="RoadBuilt.CalendarMs"/>.</summary>
        public readonly long BuiltMs;

        /// <summary>The simulation tick the build applied (<see cref="MaxTicks"/>).</summary>
        public readonly ulong BuiltTick;

        /// <summary>Roads and grids: four points on every segment built (<see cref="UndoCapture.LinesOn"/>).</summary>
        public readonly float3[] Points;

        /// <summary>Roads and grids: where they split an older road, to be joined again unless something needs the junction by then (#1604).</summary>
        public readonly float3[] Splits;

        /// <summary>Zoning: the cells changed (level 0), what each was before, and the value painted.</summary>
        public readonly int2[] Cells;
        public readonly byte[] Before;
        public readonly byte After;

        /// <summary>Props: their ids; a service building: its id alone.</summary>
        public readonly int[] Ids;

        /// <summary>True in the scenario editor: nothing paid back.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Pieces taken back: road segments, zone cells, props, buildings.</summary>
        public int Undone { get; private set; }

        /// <summary>What came back to the city, cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>Why nothing (or not all) was undone, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        /// <summary>Who sent it: a service building or zoning is undone only by the player who built it (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The number of the command it takes back, for the wood that one felled (<see cref="Simulation.Zoning.WoodlandWorks.LastFelling"/>, #1823).</summary>
        public long Felling { get; set; } = Simulation.Zoning.WoodlandWorks.LastFelling;

        UndoBuildCommand(UndoKind kind, long builtMs, ulong builtTick, float3[] points = null, int2[] cells = null, byte[] before = null, byte after = 0,
            int[] ids = null, float3[] splits = null)
        {
            Kind = kind;
            BuiltMs = builtMs;
            BuiltTick = builtTick;
            Points = points ?? System.Array.Empty<float3>();
            Splits = splits ?? System.Array.Empty<float3>();
            Cells = cells ?? System.Array.Empty<int2>();
            Before = before ?? System.Array.Empty<byte>();
            After = after;
            Ids = ids ?? System.Array.Empty<int>();
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>
        /// Undoes a road or a street grid: the segments built at <paramref name="builtMs"/> along the lines of <paramref name="points"/>
        /// (<see cref="UndoCapture.LinesOn"/>); the older roads it split at <paramref name="splits"/> are joined again.
        /// </summary>
        public static UndoBuildCommand ForRoads(UndoKind kind, long builtMs, ulong builtTick, float3[] points, float3[] splits = null) =>
            new UndoBuildCommand(kind == UndoKind.StreetGrid ? UndoKind.StreetGrid : UndoKind.Road, builtMs, builtTick, points: points, splits: splits);

        /// <summary>Undoes zoning: the cells back to what they were, where they still hold <paramref name="after"/>.</summary>
        public static UndoBuildCommand ForZoning(long builtMs, ulong builtTick, int2[] cells, byte[] before, byte after) =>
            new UndoBuildCommand(UndoKind.Zoning, builtMs, builtTick, cells: cells, before: before, after: after);

        /// <summary>Undoes props placed by hand, by their ids.</summary>
        public static UndoBuildCommand ForProps(long builtMs, ulong builtTick, int[] ids) =>
            new UndoBuildCommand(UndoKind.Props, builtMs, builtTick, ids: ids);

        /// <summary>Undoes a public service building, by its id.</summary>
        public static UndoBuildCommand ForServiceBuilding(long builtMs, ulong builtTick, int id) =>
            new UndoBuildCommand(UndoKind.ServiceBuilding, builtMs, builtTick, ids: new[] { id });

        /// <summary>Undoes a build of a kind registered in <see cref="UndoKinds"/>, named by points where it stands (issue #902).</summary>
        public static UndoBuildCommand ForPlaces(UndoKind kind, long builtMs, ulong builtTick, float3[] points) =>
            new UndoBuildCommand(kind, builtMs, builtTick, points: points);

        /// <summary>Undoes a transit line (issue #715), by its number, with the stops it brought at <paramref name="points"/>.</summary>
        public static UndoBuildCommand ForTransitLine(long builtMs, ulong builtTick, int number, float3[] points) =>
            new UndoBuildCommand(UndoKind.TransitLine, builtMs, builtTick, points: points, ids: new[] { number });

        /// <summary>Undoes a cargo part of an airport (issue #1421), by the airport's number, the part's id there, its kind and where it stands.</summary>
        public static UndoBuildCommand ForAirportPart(long builtMs, ulong builtTick, int number, int part, int kind, float3 at) =>
            new UndoBuildCommand(UndoKind.AirportCargoPart, builtMs, builtTick, points: new[] { at }, ids: new[] { number, part, kind });

        /// <summary>
        /// The most ticks between a build and its undo: the minute at the
        /// fastest speed (16x), twice over. Anything older is refused on
        /// every machine alike, whatever the sender's clock said.
        /// </summary>
        public const ulong MaxTicks = (ulong)(UndoHistory<UndoBuildCommand>.WindowSeconds * SimConstants.TicksPerSecond * 16 * 2);

        /// <summary>
        /// The oldest a build stamp may be for its undo, in calendar milliseconds
        /// (issue #1070): <see cref="MaxTicks"/> at the fastest calendar pace, so
        /// an honest undo is never refused, whatever the pace was.
        /// </summary>
        public const long MaxStampAgeMs = (long)MaxTicks * Core.Calendar.GameCalendar.MsPerTickPerDayOfPace * (long)Core.Calendar.CalendarPace.QuarterPerHour;

        /// <summary>Whether an undo of this kind names a build by its stamp (roads, grids and the registered network kinds).</summary>
        bool Stamped => Kind != UndoKind.Zoning && Kind != UndoKind.Props && Kind != UndoKind.ServiceBuilding;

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
                    foreach (Entity piece in Pieces(em))
                    {
                        var section = SegmentCrossSection.Read(em, piece);
                        string permission = RoadCosts.IsState(section) ? RoadCosts.StatePermission(section) : Permissions.RoadsDemolish;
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
                default:
                    if (UndoKinds.Of(Kind) is IUndoKind more)
                    {
                        foreach (string permission in more.PermissionsIn(this, em)) yield return permission;
                    }

                    break;
            }
        }

        /// <summary>The company whose build it takes back, for the kinds that can be a company's (issue #1412).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) =>
            UndoKinds.Of(Kind) is IOwnedUndoKind owned ? owned.OwnersIn(this, em) : System.Array.Empty<string>();

        /// <summary>Where it acts: a territorial office undoes only inside its district (issue #327).</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new List<float2>();
            switch (Kind)
            {
                case UndoKind.Road:
                case UndoKind.StreetGrid:
                    foreach (float3 p in Points ?? System.Array.Empty<float3>()) places.Add(p.xz);
                    foreach (Entity piece in Pieces(em)) places.Add(em.GetComponentData<RoadSegment>(piece).Curve.Position(0.5f).xz);
                    break;
                case UndoKind.Zoning:
                    if (MapSession.HasMap && Cells != null && Cells.Length > 0)
                    {
                        // Every cell, not a sample (issue #1094): a stroke may not reach into a district its sender does not govern.
                        CategoryLayer zoning = MapSession.Current.Zoning;
                        places.Capacity = Cells.Length;
                        foreach (int2 c in Cells) places.Add(zoning.CellPosition(0, c.x, c.y));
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
                default:
                    if (UndoKinds.Of(Kind) is IUndoKind more) places.AddRange(more.PlacesIn(this, em));
                    break;
            }

            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            RefundCents = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;

            // The minute is the sender's to check (real time differs between machines); the tick is the same everywhere.
            if (tick < BuiltTick || tick - BuiltTick > MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            // The stamp it names must be recent on the simulation's own calendar (issue #1070).
            if (Stamped && TryCalendar(entityManager, out long now) && (BuiltMs > now || now - BuiltMs > MaxStampAgeMs))
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            // What has no stamp is undone only with its sender's proof, once (issue #1070); zoning's cells are checked each besides (#1094).
            byte[] kept = null;
            UndoProof proof = default;
            bool proved = UndoLedger.NeedsProof(this);
            if (proved && !UndoLedger.Holds(entityManager, Issuer, tick, this, out proof, out kept))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            // With the wood it felled, the fee and the timber's money (#1823).
            long wood = Simulation.Zoning.WoodlandWorks.TakeBack(entityManager, Issuer, Felling, () => TakeAway(entityManager, tick, kept), () => Undone > 0);
            RefundCents += wood;
            if (Undone > 0)
            {
                Answer = UndoAnswer.Applied;
                if (proved) UndoLedger.Use(entityManager, proof);
            }
            else if (Reason != null)
            {
                Answer = UndoAnswer.Refused;
            }
            else
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
            }
        }

        void TakeAway(EntityManager entityManager, ulong tick, byte[] kept)
        {
            switch (Kind)
            {
                case UndoKind.Road:
                case UndoKind.StreetGrid:
                    UndoRoads(entityManager);
                    break;
                case UndoKind.Zoning:
                    UndoZoning();
                    break;
                case UndoKind.Props:
                    UndoProps(entityManager, tick);
                    break;
                case UndoKind.ServiceBuilding:
                    UndoServiceBuilding(entityManager, kept);
                    break;
                default:
                    if (UndoKinds.Of(Kind) is IUndoKind more)
                    {
                        UndoOutcome outcome = more.Apply(this, entityManager);
                        Undone = outcome.Undone;
                        RefundCents = outcome.RefundCents;
                        Reason = outcome.Reason;
                    }

                    break;
            }
        }

        /// <summary>The segments it takes back as they are now: every piece of the roads built then, and no other road (#1604).</summary>
        List<Entity> Pieces(EntityManager em) => RoadNetworkEditor.PiecesOf(em, UndoCapture.Lines(Points), BuiltMs);

        void UndoRoads(EntityManager em)
        {
            var ends = new List<Entity>();
            foreach (Entity segment in Pieces(em))
            {
                if (!em.Exists(segment)) continue;

                // As the bulldozer refuses: a landmark's deck (#591), a road over another level's line (#818).
                if (RoadNetworkEditor.IsLandmarkDeck(em, segment))
                {
                    // TRANSLATORS: A text in the undo build command. {0} is the landmark name of
                    Reason ??= Translations.T("Part of {0}: remove the landmark to remove its road.", RoadNetworkEditor.LandmarkNameOf(em, segment));
                    continue;
                }

                var section = SegmentCrossSection.Read(em, segment);
                if (!Editor && Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(section) is string states)
                {
                    Reason ??= states;
                    continue;
                }

                // A platform drawn beside it since (#1388): remove the platform first.
                if ((Simulation.Stations.PlatformGuard.RemovalRefusal(em, segment) ?? Simulation.Freight.FreightGuard.RemovalRefusal(em, segment)) is string platform)
                {
                    Reason ??= platform;
                    continue;
                }

                // What its owner paid comes back in full (issue #543: nothing for a road built free), not the demolition rules;
                // nothing when it is not known (issue #1070: never the list price of a road nobody paid for).
                long paid = BuildRecords.Refund(RoadCharges.PaidCents(em, segment), Editor);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                if (!RoadNetworkEditor.Bulldoze(em, segment))
                {
                    continue;
                }

                if (!ends.Contains(data.Start)) ends.Add(data.Start);
                if (!ends.Contains(data.End)) ends.Add(data.End);
                Undone++;
                RefundCents += paid;
                RoadCharges.Pay(RoadCosts.OwnerOf(section), -paid, section);
            }

            // The roads it split are whole again, where nothing else needs the junction by now (#1604).
            foreach (Entity node in ends)
            {
                if (em.Exists(node) && WasSplitAt(em.GetComponentData<RoadNode>(node).Position)) RoadNetworkEditor.JoinAgain(em, node);
            }
        }

        bool WasSplitAt(float3 p)
        {
            foreach (float3 split in Splits ?? System.Array.Empty<float3>())
            {
                if (Bezier3.DistanceSqXZ(split, p) <= SplitRadius * SplitRadius) return true;
            }

            return false;
        }

        static bool TryCalendar(EntityManager em, out long calendarMs)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            bool found = q.TryGetSingleton(out SimClock clock);
            calendarMs = found ? clock.CalendarMs : 0;
            return found;
        }

        void UndoZoning()
        {
            if (!MapSession.HasMap || Cells == null || Before == null)
            {
                return;
            }

            TerrainMap map = MapSession.Current;
            CategoryLayer zoning = map.Zoning;
            var byValue = new SortedDictionary<byte, List<int2>>();
            bool refused = false;
            float2 refusedAt = default;
            Core.Zoning.ZoneRules refusedZone = null;
            for (int i = 0; i < Cells.Length && i < Before.Length; i++)
            {
                int2 c = Cells[i];
                if (c.x < 0 || c.y < 0 || c.x >= zoning.CellsX(0) || c.y >= zoning.CellsZ(0) || zoning.Get(0, c.x, c.y) != After)
                {
                    continue; // zoned again since: that stays
                }

                // Each cell as the zoning tools check it (issue #1094): a zone the rules know, the plan and
                // protected areas allowing it there, and inside the city's boundary outside the scenario editor.
                Core.Zoning.ZoneRules zone = Core.Zoning.ZoneCatalog.FromValue(Before[i]);
                float2 at = zoning.CellPosition(0, c.x, c.y);
                if ((Before[i] != Core.Zoning.ZoningMap.NotZoned && zone == null)
                    || !Core.Zoning.ZoningMap.Allowed(map, zone, at) || !TerritoryLayer.MayPlan(map, at, Editor))
                {
                    if (!refused)
                    {
                        refused = true;
                        refusedAt = at;
                        refusedZone = zone;
                    }

                    continue;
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

            if (Undone == 0 && refused)
            {
                Reason = !TerritoryLayer.MayPlan(map, refusedAt, Editor)
                    ? Translations.Mark("Outside the city's boundary.")
                    : Core.Zoning.ZoningMap.Refusal(map, refusedZone, refusedAt) ?? Translations.Mark("The rules have no such zone.");
            }
        }

        void UndoProps(EntityManager em, ulong tick)
        {
            var ids = new HashSet<int>(Ids ?? System.Array.Empty<int>());
            if (!Editor && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, ids) is string refusal)
            {
                Reason = refusal;
                return;
            }

            if ((Simulation.Stations.PlatformGuard.DeckRemovalRefusal(em, ids) ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(em, ids)) is string platform)
            {
                Reason = platform;   // #1388, #1363: a platform or a loading place beside a structure's track
                return;
            }

            // What moving the lines out of their way cost comes back (#1688), for those that still stand and to who paid it.
            var standing = new HashSet<int>();
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (ids.Contains(a.Id)) standing.Add(a.Id);
            }

            Undone = PlacedAssets.Remove(em, ids);
            if (Undone == 0 || !UndoLedger.Take(em, Issuer, tick, this, out byte[] kept)) return;
            long refund = Editor ? 0 : UndoLedger.CentsFor(kept, standing);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || refund <= 0) return;
            budget.Receive("refund:landmarks", refund);
            RefundCents = refund;
        }

        void UndoServiceBuilding(EntityManager em, byte[] kept)
        {
            int id = Id;
            if (!ServiceBuildings.TryFind(em, id, out _, out _))
            {
                return;
            }

            if (!ServiceCommandTypes.PlayerRuns(em, id))
            {
                Reason = Translations.Mark("The state runs this service.");
                return;
            }

            ServiceType type = ServiceCommandTypes.Of(em, id);
            // With what the lines moved out of its way cost (#1688).
            long refund = Editor || type == null ? 0 : ServiceOwnership.CityCost(type.CategoryId, type.BuildCostCents) + UndoLedger.CentsFor(kept, new[] { id });
            if (!ServiceBuildings.Remove(em, id))
            {
                return;
            }

            Undone = 1;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null && refund > 0)
            {
                budget.Refund("refund:services", refund, ProjectTags.ForService(type.CategoryId));
                RefundCents = refund;
            }
        }
    }

    /// <summary>What the build commands note for undo (issue #484), while they apply.</summary>
    public static class UndoCapture
    {
        /// <summary>
        /// Four points on each segment, an eighth, three, five and seven eighths along: enough to have its whole line back
        /// (<see cref="Lines"/>), so that every piece of it is found however others cut it since (#1604).
        /// </summary>
        public static float3[] LinesOn(EntityManager em, IReadOnlyList<Entity> segments)
        {
            var points = new List<float3>();
            foreach (Entity s in segments ?? System.Array.Empty<Entity>())
            {
                if (!em.Exists(s) || !em.HasComponent<RoadSegment>(s)) continue;
                Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                for (int i = 1; i < 8; i += 2) points.Add(curve.Position(i / 8f));
            }

            return points.ToArray();
        }

        /// <summary>The lines noted by <see cref="LinesOn"/>.</summary>
        public static List<Bezier3> Lines(float3[] points)
        {
            var lines = new List<Bezier3>();
            for (int i = 0; i + 3 < (points?.Length ?? 0); i += 4) lines.Add(Bezier3.Through(points[i], points[i + 1], points[i + 2], points[i + 3]));
            return lines;
        }

        /// <summary>
        /// Where the roads just built (<paramref name="created"/>) split an older one (#1604): their junctions made since
        /// <paramref name="firstId"/>, the next persistent id before the build, at which two other pieces of road meet.
        /// </summary>
        public static float3[] SplitsOn(EntityManager em, IReadOnlyList<Entity> created, ulong firstId)
        {
            var splits = new List<float3>();
            var own = new HashSet<Entity>(created);
            var seen = new HashSet<Entity>();
            foreach (Entity s in created)
            {
                if (!em.Exists(s) || !em.HasComponent<RoadSegment>(s)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s);
                foreach (Entity node in new[] { data.Start, data.End })
                {
                    if (!seen.Add(node) || Core.Saving.PersistentIds.Of(em, node) < firstId) continue;
                    int others = 0;
                    foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                    {
                        if (!own.Contains(arm.Segment)) others++;
                    }

                    if (others == 2) splits.Add(em.GetComponentData<RoadNode>(node).Position);
                }
            }

            return splits.ToArray();
        }

        /// <summary>Points a quarter, half and three quarters along each segment, where the tracks of a yard are looked for.</summary>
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
