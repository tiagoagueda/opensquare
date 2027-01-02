using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The undo of an area bulldoze (issue #828; #484's minute): the props and
    /// trees it took go back where they stood, for nothing (they are free to
    /// place by hand); the stops, stations, depots and car parks, the walls
    /// and the canals (M13 wave 2, undo kinds 14, 15 and 16) are built again
    /// as by hand, at their price, one undo for each of the three; the parts
    /// of freight terminals (#1363, kind 36) go back as they stood. Roads,
    /// buildings, lines and the rest it took cannot be put back, and the
    /// people who left a building are gone, so they are not offered.
    /// <see cref="BuildUndo"/> keeps the entries (<see cref="Keep"/>) the way
    /// it keeps a build's.
    /// </summary>
    public static class AreaClearUndo
    {
        /// <summary>The undo of the props and trees among what was chosen to clear; null when there are none.</summary>
        public static UndoEntry<ISimCommand> EntryFor(IReadOnlyList<AreaBulldoze.Item> chosen, ulong builtTick, double now)
        {
            var ids = new List<string>();
            var positions = new List<float2>();
            var yaws = new List<float>();
            foreach (AreaBulldoze.Item item in chosen)
            {
                if (item.AssetId == null || ids.Count >= Core.Roads.AreaSelection.MaxItems) continue;
                ids.Add(item.AssetId);
                positions.Add(item.AssetPosition);
                yaws.Add(item.AssetYaw);
            }

            return ids.Count == 0
                ? null
                : new UndoEntry<ISimCommand>(UndoKind.AreaClear, ids.Count, now, 0, new RestoreAreaPropsCommand(builtTick, ids.ToArray(), positions.ToArray(), yaws.ToArray()));
        }

        /// <summary>
        /// Every undo of what was chosen to clear, in the order they are kept (the last is undone first): the props
        /// and trees, the stops, the walls, the canals, the freight parts. Empty when nothing of it can be put back.
        /// </summary>
        public static List<UndoEntry<ISimCommand>> EntriesFor(IReadOnlyList<AreaBulldoze.Item> chosen, ulong builtTick, double now)
        {
            var entries = new List<UndoEntry<ISimCommand>>();
            UndoEntry<ISimCommand> props = EntryFor(chosen, builtTick, now);
            if (props != null) entries.Add(props);

            var stops = new List<PlaceTransportFacilityCommand>();
            var walls = new List<BuildWallCommand>();
            var canals = new List<DigCanalCommand>();
            var freight = new List<RestoreAreaFreightCommand>();
            foreach (AreaBulldoze.Item item in chosen)
            {
                switch (item.Remake)
                {
                    case PlaceTransportFacilityCommand stop when stops.Count < Core.Roads.AreaSelection.MaxItems: stops.Add(stop); break;
                    case BuildWallCommand wall when walls.Count < Core.Roads.AreaSelection.MaxItems: walls.Add(wall); break;
                    case DigCanalCommand canal when canals.Count < Core.Roads.AreaSelection.MaxItems: canals.Add(canal); break;
                    case RestoreAreaFreightCommand part when freight.Count < Core.Roads.AreaSelection.MaxItems: freight.Add(part); break;
                }
            }

            if (stops.Count > 0) entries.Add(new UndoEntry<ISimCommand>(UndoKind.AreaClearStops, stops.Count, now, 0, RestoreStops(builtTick, stops)));
            if (walls.Count > 0) entries.Add(new UndoEntry<ISimCommand>(UndoKind.AreaClearWalls, walls.Count, now, 0, RestoreWalls(builtTick, walls)));
            if (canals.Count > 0) entries.Add(new UndoEntry<ISimCommand>(UndoKind.AreaClearCanals, canals.Count, now, 0, RestoreCanals(builtTick, canals)));
            if (freight.Count > 0) entries.Add(new UndoEntry<ISimCommand>(UndoKind.AreaClearFreight, freight.Count, now, 0, RestoreAreaFreightCommand.Join(builtTick, freight)));
            return entries;
        }

        static RestoreAreaStopsCommand RestoreStops(ulong builtTick, List<PlaceTransportFacilityCommand> stops)
        {
            int n = stops.Count;
            var types = new string[n];
            var positions = new float3[n];
            var yaws = new float[n];
            var levels = new int[n];
            var mitigations = new int[n];
            for (int i = 0; i < n; i++)
            {
                types[i] = stops[i].Type;
                positions[i] = stops[i].Position;
                yaws[i] = stops[i].Yaw;
                levels[i] = stops[i].Levels;
                mitigations[i] = (int)stops[i].Mitigation;
            }

            return new RestoreAreaStopsCommand(builtTick, types, positions, yaws, levels, mitigations);
        }

        static RestoreAreaWallsCommand RestoreWalls(ulong builtTick, List<BuildWallCommand> walls)
        {
            int n = walls.Count;
            var kinds = new int[n];
            var types = new int[n];
            var counts = new int[n];
            var tops = new float[n];
            var foots = new float[n];
            var bands = new float[n];
            var highSide = new int[n];
            var points = new List<float2>();
            for (int i = 0; i < n; i++)
            {
                BuildWallCommand w = walls[i];
                kinds[i] = (int)w.Kind;
                types[i] = w.Type.HasValue ? (int)w.Type.Value : -1;
                counts[i] = w.Line.Length;
                tops[i] = w.Top;
                foots[i] = w.Foot;
                bands[i] = w.BandM;
                highSide[i] = w.HighSideLeft ? 1 : 0;
                points.AddRange(w.Line);
            }

            return new RestoreAreaWallsCommand(builtTick, kinds, types, counts, tops, foots, bands, highSide, points.ToArray());
        }

        static RestoreAreaCanalsCommand RestoreCanals(ulong builtTick, List<DigCanalCommand> canals)
        {
            int n = canals.Count;
            var banks = new int[n];
            var uses = new int[n];
            var counts = new int[n];
            var points = new List<float2>();
            var widths = new List<float>();
            var depths = new List<float>();
            for (int i = 0; i < n; i++)
            {
                DigCanalCommand c = canals[i];
                banks[i] = (int)c.Bank;
                uses[i] = (int)c.Use;
                counts[i] = c.Line.Length;
                points.AddRange(c.Line);
                widths.AddRange(c.Widths);
                depths.AddRange(c.Depths);
            }

            return new RestoreAreaCanalsCommand(builtTick, banks, uses, counts, points.ToArray(), widths.ToArray(), depths.ToArray());
        }

        /// <summary>Keeps the undo of what was just chosen to clear, for the minute; the removals are queued by the caller. False when nothing of it can be undone.</summary>
        public static bool Keep(IReadOnlyList<AreaBulldoze.Item> chosen)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (!q.TryGetSingleton(out SimClock clock)) return false;
            List<UndoEntry<ISimCommand>> entries = EntriesFor(chosen, clock.Tick, BuildUndo.Now);
            if (entries.Count == 0) return false;
            foreach (UndoEntry<ISimCommand> entry in entries) BuildUndo.Keep(entry);
            return true;
        }
    }

    /// <summary>
    /// Puts back the props and trees an area bulldoze took (issue #828), each
    /// as placing it by hand does (<see cref="PlaceAssetsCommand"/>: its own
    /// rules apply), except where one of the same asset already stands there.
    /// The pipes and cables in the way of a building it puts back were moved
    /// when that was built (#1688): not paid again with its sender's proof of
    /// having removed it (<see cref="UndoLedger"/>), else as by hand. The proof
    /// of one that is refused stays for another try (#2006).
    /// Checked on the simulation's tick, as <see cref="UndoBuildCommand"/>;
    /// the real minute is the player's machine's to keep (<see cref="BuildUndo"/>).
    /// </summary>
    public sealed class RestoreAreaPropsCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>Who sent it: what they removed themselves comes back without paying for its lines again (#1688).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>How near an asset of the same kind counts as the one already put back, metres.</summary>
        const float SameSpot = 0.05f;

        public readonly ulong BuiltTick;

        /// <summary>Each prop or tree: its full asset id, where it stood and its heading.</summary>
        public readonly string[] AssetIds;
        public readonly float2[] Positions;
        public readonly float[] Yaws;

        /// <summary>Put back.</summary>
        public int Undone { get; private set; }

        /// <summary>Why nothing (or not all) was put back, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public RestoreAreaPropsCommand(ulong builtTick, string[] assetIds, float2[] positions, float[] yaws)
        {
            BuiltTick = builtTick;
            AssetIds = assetIds ?? System.Array.Empty<string>();
            Positions = positions ?? System.Array.Empty<float2>();
            Yaws = yaws ?? System.Array.Empty<float>();
        }

        public string Validate() => AssetIds == null || Positions == null || Yaws == null
            ? "The props' ids, places or headings are missing"
            : CommandLimits.First(
            CommandLimits.Count("AssetIds", AssetIds, Core.Roads.AreaSelection.MaxItems),
            AssetIds.Length == Positions.Length && AssetIds.Length == Yaws.Length ? null : "The props' ids, places and headings differ in length");

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Permissions.PropsPlace;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em) => Positions;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            // What stands now, so a prop the bulldoze did not in the end remove (refused, or taken by another) is not doubled.
            List<PlacedAsset> standing = PlacedAssets.All(entityManager);
            var order = new List<string>();
            var groups = new Dictionary<string, List<int>>();
            for (int i = 0; i < AssetIds.Length; i++)
            {
                if (string.IsNullOrEmpty(AssetIds[i])) continue;
                if (!groups.TryGetValue(AssetIds[i], out List<int> list))
                {
                    groups[AssetIds[i]] = list = new List<int>();
                    order.Add(AssetIds[i]);
                }

                list.Add(i);
            }

            foreach (string id in order)
            {
                uint key = AssetCatalog.KeyOf(id);
                bool dug = Core.Underground.AssetUnderground.TakesRoom(AssetCatalog.Current?.Find(id)?.Definition);
                var again = new List<int>();
                foreach (int i in groups[id])
                {
                    if (Stands(standing, key, Positions[i])) continue;

                    // Only what keeps room below ground has a proof: each such one by itself, for its own proof to go or stay.
                    if (dug && UndoLedger.Holds(entityManager, Issuer, tick, new PlaceAssetsCommand(id, Positions[i], Yaws[i]), out UndoProof proof))
                    {
                        if (PutBack(entityManager, tick, id, new List<int> { i }, linesMoved: true) > 0) UndoLedger.Use(entityManager, proof);
                    }
                    else
                    {
                        again.Add(i);
                    }
                }

                PutBack(entityManager, tick, id, again, linesMoved: false);
            }

            Answer = AreaRestoreRules.AnswerFor(Undone, Reason != null);
            if (Undone == 0) Reason ??= Translations.Mark("Nothing of it is left to undo.");
        }

        /// <summary>Puts these of one kind back; how many came.</summary>
        int PutBack(EntityManager entityManager, ulong tick, string id, List<int> which, bool linesMoved)
        {
            if (which.Count == 0) return 0;
            var place = new PlaceAssetsCommand(id, which.ConvertAll(i => Positions[i]).ToArray(), which.ConvertAll(i => Yaws[i]).ToArray()) { LinesMoved = linesMoved };
            bool before = Simulation.Freight.FreightZones.PuttingBack;
            try
            {
                Simulation.Freight.FreightZones.PuttingBack = true;   // it stood beside a converted yard before (#1363)
                place.Apply(entityManager, tick);
            }
            finally
            {
                Simulation.Freight.FreightZones.PuttingBack = before;
            }

            if (place.Placed > 0) Undone += place.Placed;
            Reason ??= place.Reason;
            return place.Placed;
        }

        static bool Stands(List<PlacedAsset> standing, uint key, float2 at)
        {
            foreach (PlacedAsset a in standing)
            {
                if (a.AssetKey == key && math.distancesq(a.Position, at) <= SameSpot * SameSpot) return true;
            }

            return false;
        }
    }
}
