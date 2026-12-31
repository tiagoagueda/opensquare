using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>Shared by the waterworks commands (issue #38): the clock, the budget, who may build what.</summary>
    static class WaterworksCommandRules
    {
        public static long NowMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : 0;
        }

        /// <summary>Retaining walls shape the ground; flood defences, quays and canals are the water's works, the state's where the ruleset says so.</summary>
        public static string BuildPermission(WallKind? kind, bool state) =>
            kind == WallKind.Retaining ? Permissions.TerrainShape : state ? Permissions.StateGrid : Permissions.UtilitiesBuild;

        public static string RemovePermission(WallKind? kind, bool state) =>
            kind == WallKind.Retaining ? Permissions.TerrainShape : state ? Permissions.StateGrid : Permissions.UtilitiesRemove;

        /// <summary>Null when the city can pay (or need not); else why not.</summary>
        public static string CannotAfford(long cents, bool free)
        {
            if (free || cents <= 0) return null;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            return budget == null || budget.CanAfford(cents) ? null : Translations.Mark("The city cannot afford it.");
        }

        public static long Pay(long cents, bool free)
        {
            if (free || cents <= 0) return 0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null) return 0;
            budget.Pay(WaterworksSession.BuildLine, cents);
            return cents;
        }

        /// <summary>Gives back what taking a work away cost to relay roads and poles, as an undo puts it back (issue #1808).</summary>
        public static long GiveBack(StoodBefore before, bool free)
        {
            if (!free || !(before?.PaidCents > 0) || !(EconomySession.Current?.Budget is MunicipalBudget budget)) return 0;
            budget.Receive("refund:waterworks", before.PaidCents);
            return before.PaidCents;
        }

        /// <summary>A command's line as the pure limits read it (<see cref="WorksLimits"/>); null stays null.</summary>
        public static (float x, float z)[] Pairs(float2[] line)
        {
            if (line == null) return null;
            var pairs = new (float x, float z)[line.Length];
            for (int k = 0; k < line.Length; k++) pairs[k] = (line[k].x, line[k].y);
            return pairs;
        }

        /// <summary>The places works along a line touch, out to their edges either side (issue #1810).</summary>
        public static IEnumerable<float2> Places(float2[] line, System.Func<float, float, float> left, System.Func<float, float, float> right)
        {
            foreach ((float x, float z) in WorksLimits.Places(Pairs(line), left, right)) yield return new float2(x, z);
        }

        /// <summary>A canal's line and all the ground it moves either side, for the widest of its widths (issue #1810).</summary>
        public static IEnumerable<float2> CanalPlaces(float2[] line, params float[][] widths)
        {
            float half = 0f;
            foreach (float[] some in widths)
            {
                if (some == null || some.Length == 0) half = math.max(half, 5f); // the usual width's
                else foreach (float w in some) half = math.max(half, w * 0.5f);
            }

            float reach = WorksLimits.CanalReachM(half, Cell);
            return Places(line, (x, z) => reach, (x, z) => reach);
        }

        /// <summary>Metres between the open map's samples; 0 with none open.</summary>
        public static float Cell => MapSession.Current?.Definition.CellSize ?? 0f;

        /// <summary>A canal's widths or depths within their limits, as the plan takes them (a missing one stays missing).</summary>
        public static float[] Clamped(float[] values, float min, float max)
        {
            if (values == null) return null;
            var r = new float[values.Length];
            for (int k = 0; k < r.Length; k++) r[k] = float.IsNaN(values[k]) ? min : math.clamp(values[k], min, max);
            return r;
        }
    }

    /// <summary>
    /// Builds a retaining wall, flood wall, levee or quay along a line
    /// (issue #38, <see cref="Waterworks.PlanWall"/>). <see cref="Top"/> is
    /// the crest (flood walls, levees; NaN for a quay: a metre over high
    /// water) or the top of the retained ground (NaN: the highest ground on
    /// the high side); <see cref="Foot"/> a retaining wall's low side (NaN:
    /// left as it is) or a quay's berth depth below low water. Paid at once
    /// from <see cref="WaterworksSession.BuildLine"/> (free in the scenario
    /// editor; the state's works cost the city nothing). Retaining walls need
    /// <c>terrain.shape</c>; the others <c>utilities.build</c>, or
    /// <c>state.grid</c> where the ruleset gives them to the state.
    /// </summary>
    public sealed class BuildWallCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IValidatedCommand
    {
        public readonly WallKind Kind;
        public readonly RetainingType? Type;
        public readonly float2[] Line;
        [Net.AllowNonFinite] public readonly float Top, Foot, BandM;
        public readonly bool HighSideLeft;
        [Net.RulesOnly] public readonly bool Editor;

        public int Built { get; private set; }
        public long CostCents { get; private set; }
        public WallPlan Plan { get; private set; }
        public string Reason { get; private set; }

        /// <summary>Set by an undo that puts back what a bulldoze took: it is built for nothing, as undo is free within the minute (M13 wave 2). Never sent.</summary>
        [Net.NotSent] public bool Free { get; set; }

        /// <summary>What stood there when it was taken away, for that undo (issue #1808). Never sent.</summary>
        [Net.NotSent] public StoodBefore Before { get; set; }

        /// <summary>What that undo gave back: the relaying paid as it was taken away.</summary>
        public long RefundCents { get; private set; }

        public BuildWallCommand(WallKind kind, float2[] line, float top, float foot = float.NaN, RetainingType? type = null,
            bool highSideLeft = true, float bandM = float.NaN)
            : this(kind, line, top, foot, type, highSideLeft, bandM, GameSession.IsScenarioEditor)
        {
        }

        public BuildWallCommand(WallKind kind, float2[] line, float top, float foot, RetainingType? type, bool highSideLeft, float bandM, bool editor)
        {
            Kind = kind;
            Line = line != null ? (float2[])line.Clone() : null;
            Top = top;
            Foot = foot;
            Type = type;
            HighSideLeft = highSideLeft;
            BandM = bandM;
            Editor = editor;
        }

        public string PermissionIn(EntityManager em) => WaterworksCommandRules.BuildPermission(Kind, WaterworksSession.StateOwned(Kind));

        /// <summary>The wall a tool can draw (issue #1810): a peer's copy is made without one, and a band as wide as the map would level all of it.</summary>
        public string Validate() => CommandLimits.First(
            Kind == WallKind.Retaining || Kind == WallKind.FloodWall || Kind == WallKind.Levee || Kind == WallKind.Quay ? null : $"Kind {(int)Kind} is not a kind of wall",
            WorksLimits.Wall(WaterworksCommandRules.Pairs(Line), Top, Foot, BandM));

        /// <summary>The line and the edges of the ground it moves: the levelled band, the berth, or the levee's slopes.</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            if (Validate() != null) return System.Array.Empty<float2>(); // refused before it is asked
            if (Kind == WallKind.Levee)
            {
                TerrainMap map = MapSession.Current;
                float top = Top;
                float Slope(float x, float z) => WaterworksDesign.LeveeCrestWidthM * 0.5f + WaterworksDesign.LeveeSlope *
                    math.clamp(map == null || float.IsNaN(top) ? 0f : top - map.HeightAt(new float2(x, z)), 0f, WaterworksDesign.MaxLeveeHeightM);
                return WaterworksCommandRules.Places(Line, Slope, Slope);
            }

            if (Kind == WallKind.FloodWall) return WaterworksCommandRules.Places(Line, null, null);
            float band = !float.IsNaN(BandM) ? BandM : Kind == WallKind.Quay ? WaterworksDesign.DefaultBerthWidthM : WaterworksDesign.DefaultBandM;
            band = WorksLimits.BandReachM(band, WaterworksCommandRules.Cell);
            float high = band, low = Kind == WallKind.Retaining && float.IsNaN(Foot) ? 0f : band; // a low side left as it is asks nobody
            return WaterworksCommandRules.Places(Line, (x, z) => HighSideLeft ? high : low, (x, z) => HighSideLeft ? low : high);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WallPlan plan = WaterworksSession.PlanWall(Kind, Type, Line, Top, Foot, HighSideLeft, BandM, Editor);
            Plan = plan;
            if (works == null || plan == null)
            {
                Reason = Translations.Mark("No map is open.");
                return;
            }

            if ((Reason = plan.Reason) != null) return;
            StandingOnGround.Asked ground = StandingOnGround.Wall(entityManager, MapSession.Current, plan, Before); // issue #1808
            if ((Reason = ground.Verdict.Reason) != null) return;
            bool state = WaterworksSession.StateOwned(Kind);
            long cents = plan.CostCents + (state || Editor || Free ? 0 : ground.RelayCents(entityManager)); // with the roads and poles that go along
            if (!state && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor || Free)) != null) return;
            WaterWall wall = works.BuildWall(plan, WaterworksSession.Ground(MapSession.Current), WaterworksCommandRules.NowMs(entityManager), state, false, Before?.WorkId ?? 0);
            Built = wall.Id;
            ground.Follow(entityManager, slopes: false);
            CostCents = state ? 0 : WaterworksCommandRules.Pay(cents, Editor || Free);
            RefundCents = WaterworksCommandRules.GiveBack(Before, Free);
        }
    }

    /// <summary>Takes a wall away (issue #38); the ground it moved goes back with what is on it, or, where it may not (a house stands on the terrace), the wall stays (issue #1808). The water it held may spread.</summary>
    public sealed class RemoveWallCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int WallId;
        public bool Removed { get; private set; }

        /// <summary>What relaying the roads and poles on the ground it held cost (issue #1808).</summary>
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What builds it again as it stood, as the area bulldoze's undo does, or null: the proof that undo needs (issue #1070, <see cref="UndoLedger"/>).</summary>
        public ISimCommand Remake { get; private set; }

        /// <summary>What stood there as it was taken away, kept with that proof (<see cref="StoodBefore"/>).</summary>
        public byte[] Stood { get; private set; }

        public RemoveWallCommand(int wallId) => WallId = wallId;

        public string PermissionIn(EntityManager em)
        {
            WaterWall w = WaterworksSession.Current?.Wall(WallId);
            return WaterworksCommandRules.RemovePermission(w?.Kind, w != null && w.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterWall wall = works?.Wall(WallId);
            ISimCommand remake = wall != null && !wall.Private && wall.RoadId == 0 ? AreaBulldoze.RemakeWall(wall) : null; // what an area bulldoze offers back
            if (wall == null)
            {
                Reason = Translations.Mark("No such wall.");
                return;
            }

            StandingOnGround.Asked ground = StandingOnGround.WallGone(entityManager, MapSession.Current, works, wall);
            if ((Reason = ground.Verdict.Reason) != null) return;
            bool free = wall.StateOwned || GameSession.IsScenarioEditor;
            long cents = free ? 0 : ground.RelayCents(entityManager);
            if ((Reason = WaterworksCommandRules.CannotAfford(cents, free)) != null) return;
            Stood = StoodBefore.Now(entityManager, works, WallId, cents).Write();
            works.RemoveWall(WallId, MapSession.Current.PlayWater, WaterworksSession.Ground(MapSession.Current));
            ground.Follow(entityManager);
            CostCents = WaterworksCommandRules.Pay(cents, free);
            Removed = true;
            Remake = remake;
        }
    }

    /// <summary>
    /// Adds a gate to a flood wall or levee at the point of its line nearest
    /// <see cref="At"/> (issue #38), open; or, with <see cref="Close"/> set,
    /// opens or closes its gates (<see cref="Gate"/>, -1 for all). Gates cost
    /// nothing to work; a new one costs a share of the wall.
    /// </summary>
    public sealed class FloodGateCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int WallId;
        public readonly float2 At;
        public readonly float WidthM;
        public readonly int Gate;
        public readonly bool? Close;
        [Net.RulesOnly] public readonly bool Editor;

        public int GateIndex { get; private set; } = -1;
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>A new gate <paramref name="widthM"/> wide.</summary>
        public FloodGateCommand(int wallId, float2 at, float widthM)
        {
            WallId = wallId;
            At = at;
            WidthM = widthM;
            Gate = -1;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>Opens (<paramref name="close"/> false) or closes a gate, -1 for all.</summary>
        public FloodGateCommand(int wallId, int gate, bool close)
        {
            WallId = wallId;
            Gate = gate;
            Close = close;
            Editor = GameSession.IsScenarioEditor;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterWall w = WaterworksSession.Current?.Wall(WallId);
            return WaterworksCommandRules.BuildPermission(w?.Kind ?? WallKind.FloodWall, w != null && w.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterWall w = works?.Wall(WallId);
            if (w == null || (w.Kind != WallKind.FloodWall && w.Kind != WallKind.Levee))
            {
                Reason = Translations.Mark("Gates go in flood walls and levees.");
                return;
            }

            PlayWater water = MapSession.Current.PlayWater;
            if (Close.HasValue)
            {
                if (!works.SetGate(WallId, Gate, Close.Value, water)) Reason = Translations.Mark("That wall has no such gate.");
                else GateIndex = Gate;
                return;
            }

            // A gate costs what the length of wall it takes would, twice over (its leaves and sill).
            long cents = w.LengthM > 0 ? (long)math.round(w.CostCents * math.min(1.0, WidthM / w.LengthM) * 2.0) : 0;
            if (!w.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            GateIndex = works.AddGate(WallId, At.x, At.y, WidthM, water);
            CostCents = w.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
        }
    }

    /// <summary>Mends a breached flood wall or levee (issue #38), for half as much again as the length rebuilt.</summary>
    public sealed class RepairWallCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int WallId;
        [Net.RulesOnly] public readonly bool Editor;
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        public RepairWallCommand(int wallId)
        {
            WallId = wallId;
            Editor = GameSession.IsScenarioEditor;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterWall w = WaterworksSession.Current?.Wall(WallId);
            return WaterworksCommandRules.BuildPermission(w?.Kind ?? WallKind.FloodWall, w != null && w.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterWall w = works?.Wall(WallId);
            if (w == null || !w.Breached)
            {
                Reason = Translations.Mark("Nothing to repair.");
                return;
            }

            long cents = Waterworks.RepairCents(w);
            if (!w.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            works.RepairBreach(WallId, MapSession.Current.PlayWater);
            CostCents = w.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
        }
    }

    /// <summary>
    /// Digs a canal along a line (issue #38, <see cref="Waterworks.PlanCanal"/>)
    /// at the widths and depths given (one for all, or one per point), with
    /// earth or walled banks, navigable (with locks) or not (with weirs). It
    /// fills from the water at its first point. Paid at once (free in the
    /// scenario editor); <c>utilities.build</c>, or <c>state.grid</c> where the
    /// ruleset gives water sources to the state.
    /// </summary>
    public sealed class DigCanalCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IValidatedCommand
    {
        public readonly float2[] Line;
        public readonly float[] Widths, Depths;
        public readonly CanalBank Bank;
        public readonly CanalUse Use;
        [Net.RulesOnly] public readonly bool Editor;

        public int Built { get; private set; }
        public long CostCents { get; private set; }
        public CanalPlan Plan { get; private set; }
        public string Reason { get; private set; }

        /// <summary>Set by an undo that puts back what a bulldoze took: it is dug for nothing, as undo is free within the minute (M13 wave 2). Never sent.</summary>
        [Net.NotSent] public bool Free { get; set; }

        /// <summary>What stood there when it was taken away, for that undo (issue #1808). Never sent.</summary>
        [Net.NotSent] public StoodBefore Before { get; set; }

        /// <summary>What that undo gave back: the relaying paid as it was taken away.</summary>
        public long RefundCents { get; private set; }

        public DigCanalCommand(float2[] line, float[] widths, float[] depths, CanalBank bank, CanalUse use)
            : this(line, widths, depths, bank, use, GameSession.IsScenarioEditor)
        {
        }

        public DigCanalCommand(float2[] line, float[] widths, float[] depths, CanalBank bank, CanalUse use, bool editor)
        {
            Line = line != null ? (float2[])line.Clone() : null;
            Widths = WaterworksCommandRules.Clamped(widths, WaterworksDesign.MinCanalWidthM, WaterworksDesign.MaxCanalWidthM);
            Depths = WaterworksCommandRules.Clamped(depths, WaterworksDesign.MinCanalDepthM, WaterworksDesign.MaxCanalDepthM);
            Bank = bank;
            Use = use;
            Editor = editor;
        }

        public string PermissionIn(EntityManager em) => WaterworksCommandRules.BuildPermission(null, WaterworksSession.StateOwned(null));

        /// <summary>The canal a tool can draw (issue #1810).</summary>
        public string Validate() => CommandLimits.First(
            Bank == CanalBank.Earth || Bank == CanalBank.Walled ? null : $"Bank {(int)Bank} is not a canal's bank",
            WorksLimits.Canal(WaterworksCommandRules.Pairs(Line), Widths, Depths));

        /// <summary>The line and both banks.</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            if (Validate() != null) return System.Array.Empty<float2>(); // refused before it is asked
            return WaterworksCommandRules.CanalPlaces(Line, Widths);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            CanalPlan plan = WaterworksSession.PlanCanal(Line, Widths, Depths, Bank, Use, Editor);
            Plan = plan;
            if (works == null || plan == null)
            {
                Reason = Translations.Mark("No map is open.");
                return;
            }

            if ((Reason = plan.Reason) != null) return;
            StandingOnGround.Asked ground = StandingOnGround.Canal(entityManager, MapSession.Current, plan, Before); // issue #1808
            if ((Reason = ground.Verdict.Reason) != null) return;
            bool state = WaterworksSession.StateOwned(null);
            long cents = plan.CostCents + (state || Editor || Free ? 0 : ground.RelayCents(entityManager)); // as a wall
            if (!state && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor || Free)) != null) return;
            WaterCanal canal = works.BuildCanal(plan, WaterworksSession.Ground(MapSession.Current), WaterworksCommandRules.NowMs(entityManager), state, Before?.WorkId ?? 0);
            Built = canal.Id;
            ground.Follow(entityManager, slopes: false);
            CostCents = state ? 0 : WaterworksCommandRules.Pay(cents, Editor || Free);
            RefundCents = WaterworksCommandRules.GiveBack(Before, Free);

            // Boats (#214) sail a navigable canal: it joins the water network, which saves it.
            Waterworks.LinkToShipping(Simulation.Shipping.ShippingSession.Network, canal);
        }
    }

    /// <summary>
    /// Gives a dug canal a new width and depth at each point of its line
    /// (issue #571, <see cref="Waterworks.PlanReprofile"/>): its levels and
    /// locks stay, the channel is dug wider or deeper, or filled where it gets
    /// narrower. Paid at once (free in the scenario editor; the state's canals
    /// cost the city nothing); as digging it, <c>utilities.build</c> or
    /// <c>state.grid</c>.
    /// </summary>
    public sealed class ReprofileCanalCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IValidatedCommand
    {
        /// <summary>The limits a peer's copy is checked against (issue #500): a width and depth per point at most, each within the canal's limits.</summary>
        public string Validate()
        {
            string problem = CommandLimits.First(CommandLimits.Count("Widths", Widths, WaterworksDesign.MaxPoints, false),
                CommandLimits.Count("Depths", Depths, WaterworksDesign.MaxPoints, false));
            if (problem != null) return problem;
            foreach (float w in Widths)
            {
                if ((problem = CommandLimits.Range("Width", w, WaterworksDesign.MinCanalWidthM, WaterworksDesign.MaxCanalWidthM)) != null) return problem;
            }

            foreach (float d in Depths)
            {
                if ((problem = CommandLimits.Range("Depth", d, WaterworksDesign.MinCanalDepthM, WaterworksDesign.MaxCanalDepthM)) != null) return problem;
            }

            return null;
        }

        public readonly int CanalId;
        public readonly float[] Widths, Depths;
        [Net.RulesOnly] public readonly bool Editor;

        public long CostCents { get; private set; }
        public CanalPlan Plan { get; private set; }
        public string Reason { get; private set; }

        /// <summary>The canal's line and all it moves either side, as it is or as it will be (issue #1810).</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            if (Validate() != null || !(WaterworksSession.Current?.Canal(CanalId) is WaterCanal canal)) return System.Array.Empty<float2>(); // refused before it is asked
            var line = new float2[math.min(canal.Xs.Length, canal.Zs.Length)];
            for (int k = 0; k < line.Length; k++) line[k] = new float2(canal.Xs[k], canal.Zs[k]);
            return WaterworksCommandRules.CanalPlaces(line, canal.Widths, Widths);
        }

        public ReprofileCanalCommand(int canalId, float[] widths, float[] depths)
            : this(canalId, widths, depths, GameSession.IsScenarioEditor)
        {
        }

        public ReprofileCanalCommand(int canalId, float[] widths, float[] depths, bool editor)
        {
            CanalId = canalId;
            Widths = Clamped(widths, WaterworksDesign.MinCanalWidthM, WaterworksDesign.MaxCanalWidthM);
            Depths = Clamped(depths, WaterworksDesign.MinCanalDepthM, WaterworksDesign.MaxCanalDepthM);
            Editor = editor;
        }

        static float[] Clamped(float[] values, float min, float max)
        {
            if (values == null) return new float[0];
            var r = new float[math.min(values.Length, WaterworksDesign.MaxPoints)];
            for (int k = 0; k < r.Length; k++) r[k] = float.IsNaN(values[k]) ? min : math.clamp(values[k], min, max);
            return r;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.BuildPermission(null, c != null && c.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            if (canal == null)
            {
                Reason = Translations.Mark("No such canal.");
                return;
            }

            CanalPlan plan = WaterworksSession.PlanReprofile(CanalId, Widths, Depths, Editor);
            Plan = plan;
            if (plan == null)
            {
                Reason = Translations.Mark("No map is open.");
                return;
            }

            if ((Reason = plan.Reason) != null) return;
            StandingOnGround.Asked ground = StandingOnGround.CanalReshaped(entityManager, MapSession.Current, canal, plan); // issue #1808
            if ((Reason = ground.Verdict.Reason) != null) return;
            long cents = plan.CostCents + (canal.StateOwned || Editor ? 0 : ground.RelayCents(entityManager));
            if (!canal.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            works.Reprofile(CanalId, plan, WaterworksSession.Ground(MapSession.Current));
            ground.Follow(entityManager, slopes: false);
            CostCents = canal.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);

            // Boats sail its new narrowest width and shallowest depth.
            if (canal.Navigable) Waterworks.LinkToShipping(Simulation.Shipping.ShippingSession.Network, canal);
        }
    }

    /// <summary>Takes a canal away (issue #38): its water goes; the dug channel stays, dry.</summary>
    public sealed class RemoveCanalCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int CanalId;
        public bool Removed { get; private set; }

        /// <summary>As <see cref="RemoveWallCommand.CostCents"/>.</summary>
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What digs it again as it was, as the area bulldoze's undo does, or null: the proof that undo needs (issue #1070, <see cref="UndoLedger"/>).</summary>
        public ISimCommand Remake { get; private set; }

        /// <summary>What stood there as it was taken away, kept with that proof (<see cref="StoodBefore"/>).</summary>
        public byte[] Stood { get; private set; }

        public RemoveCanalCommand(int canalId) => CanalId = canalId;

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.RemovePermission(null, c != null && c.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            ISimCommand remake = canal != null ? AreaBulldoze.RemakeCanal(canal) : null;
            if (canal == null)
            {
                Reason = Translations.Mark("No such canal.");
                return;
            }

            StandingOnGround.Asked ground = StandingOnGround.CanalGone(entityManager, MapSession.Current, works, canal); // as a wall
            if ((Reason = ground.Verdict.Reason) != null) return;
            bool free = canal.StateOwned || GameSession.IsScenarioEditor;
            long cents = free ? 0 : ground.RelayCents(entityManager);
            if ((Reason = WaterworksCommandRules.CannotAfford(cents, free)) != null) return;
            Stood = StoodBefore.Now(entityManager, works, CanalId, cents).Write();
            works.RemoveCanal(CanalId, MapSession.Current.PlayWater, WaterworksSession.Ground(MapSession.Current));
            ground.Follow(entityManager);
            CostCents = WaterworksCommandRules.Pay(cents, free);
            Waterworks.UnlinkFromShipping(Simulation.Shipping.ShippingSession.Network, CanalId);
            Removed = true;
            Remake = remake;
        }
    }

    /// <summary>
    /// Puts a pair of stop gates across a canal at the point of its line
    /// nearest <see cref="At"/> (issue #569), open; or, with <see cref="Close"/>
    /// set, opens or closes its gates (<see cref="Gate"/>, -1 for all). A
    /// closed gate stops what runs along the canal and the boats on it.
    /// Gates cost nothing to work; a new one costs
    /// <see cref="Waterworks.CanalGateCents(WaterCanal, float, float)"/>. As digging
    /// the canal: <c>utilities.build</c>, or <c>state.grid</c> for the state's.
    /// </summary>
    public sealed class CanalGateCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int CanalId;
        public readonly float2 At;
        public readonly int Gate;
        public readonly bool? Close;
        [Net.RulesOnly] public readonly bool Editor;

        public int GateIndex { get; private set; } = -1;
        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>A new gate where the canal's line passes nearest <paramref name="at"/>.</summary>
        public CanalGateCommand(int canalId, float2 at)
        {
            CanalId = canalId;
            At = at;
            Gate = -1;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>Opens (<paramref name="close"/> false) or closes a gate, -1 for all.</summary>
        public CanalGateCommand(int canalId, int gate, bool close)
        {
            CanalId = canalId;
            Gate = gate;
            Close = close;
            Editor = GameSession.IsScenarioEditor;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.BuildPermission(null, c != null && c.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            if (canal == null)
            {
                Reason = Translations.Mark("No such canal.");
                return;
            }

            if (Close.HasValue)
            {
                if (!works.SetCanalGate(CanalId, Gate, Close.Value))
                {
                    Reason = Translations.Mark("That canal has no such gate.");
                    return;
                }

                GateIndex = Gate;
            }
            else
            {
                long cents = Waterworks.CanalGateCents(canal, At.x, At.y);
                if (!canal.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
                GateIndex = works.AddCanalGate(CanalId, At.x, At.y);
                if (GateIndex < 0)
                {
                    Reason = Translations.Mark("A gate already stands there.");
                    return;
                }

                CostCents = canal.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
            }

            // Boats (#214) pass only an open canal: on the water network while open, off it while closed.
            if (canal.Navigable) Waterworks.LinkToShipping(Simulation.Shipping.ShippingSession.Network, canal);
        }
    }

    /// <summary>
    /// Mends a canal's breach (issue #569) and fills its pound again, for
    /// half as much again as the gap's share of the canal
    /// (<see cref="Waterworks.CanalRepairCents"/>); the boats come back.
    /// </summary>
    public sealed class RepairCanalCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly int CanalId;
        [Net.RulesOnly] public readonly bool Editor;
        public long CostCents { get; private set; }
        public bool Repaired { get; private set; }
        public string Reason { get; private set; }

        public RepairCanalCommand(int canalId)
        {
            CanalId = canalId;
            Editor = GameSession.IsScenarioEditor;
        }

        public string PermissionIn(EntityManager em)
        {
            WaterCanal c = WaterworksSession.Current?.Canal(CanalId);
            return WaterworksCommandRules.BuildPermission(null, c != null && c.StateOwned);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Waterworks works = WaterworksSession.Current;
            WaterCanal canal = works?.Canal(CanalId);
            if (canal == null || !canal.Breached)
            {
                Reason = Translations.Mark("Nothing to repair.");
                return;
            }

            long cents = Waterworks.CanalRepairCents(canal);
            if (!canal.StateOwned && (Reason = WaterworksCommandRules.CannotAfford(cents, Editor)) != null) return;
            works.RepairCanal(CanalId, MapSession.Current.PlayWater);
            Repaired = true;
            CostCents = canal.StateOwned ? 0 : WaterworksCommandRules.Pay(cents, Editor);
            if (canal.Navigable) Waterworks.LinkToShipping(Simulation.Shipping.ShippingSession.Network, canal);
        }
    }

    /// <summary>
    /// Brings a high water (issue #38): a storm surge on the sea at a point,
    /// or a river flood on the river line nearest it, rising by
    /// <see cref="RiseM"/> and gone after <see cref="Hours"/>. A scenario's
    /// or the console's event, not a player's action.
    /// </summary>
    public sealed class StartHighWaterCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Range("RiseM", RiseM, 0f, 20f), CommandLimits.Range("Hours", Hours, 1f, 24f * 14f), CommandLimits.Range("RadiusM", RadiusM, 50f, 8000f));

        public readonly HighWaterKind Kind;
        public readonly float2 At;
        public readonly float RiseM, Hours, RadiusM;

        public int Started { get; private set; }
        public string Reason { get; private set; }

        public StartHighWaterCommand(HighWaterKind kind, float2 at, float riseM, float hours = 24f, float radiusM = 1500f)
        {
            Kind = kind;
            At = at;
            RiseM = math.clamp(riseM, 0f, 20f);
            Hours = math.clamp(hours, 1f, 24f * 14f);
            RadiusM = math.clamp(radiusM, 50f, 8000f);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            HighWater hw = WaterworksSession.StartHighWater(Kind, At, RiseM, Hours, RadiusM, WaterworksCommandRules.NowMs(entityManager));
            if (hw == null)
            {
                Reason = Translations.Mark("No water there to rise.");
                return;
            }

            Started = hw.Id;
        }
    }
}
