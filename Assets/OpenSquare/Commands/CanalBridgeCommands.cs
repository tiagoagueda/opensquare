using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Shipping;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Carries a canal over a valley, a road or a river on a bridge (#1765, <see cref="CanalBridges"/>), straight between two
    /// places in still water at one height. The city pays at once; boats cross when it is built. Permission
    /// <c>utilities.build</c>, as an open canal.
    /// </summary>
    public sealed class BuildCanalBridgeCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float2[] Line;

        /// <summary>The largest boats it takes: an index into <see cref="TunnelLineProfiles.CanalBoats"/>.</summary>
        public readonly int Boat;

        public readonly bool TwoWay, Towpath;

        /// <summary>Its design, or <see cref="BridgeForm.Standard"/> for the cheapest that can be built there.</summary>
        public readonly BridgeForm Form;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public int Built { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.UtilitiesBuild;

        public BuildCanalBridgeCommand(IEnumerable<float2> line, int boat, bool twoWay, bool towpath, BridgeForm form)
            : this(line, boat, twoWay, towpath, form, GameSession.IsScenarioEditor)
        {
        }

        public BuildCanalBridgeCommand(IEnumerable<float2> line, int boat, bool twoWay, bool towpath, BridgeForm form, bool editor)
        {
            Line = line == null ? new float2[0] : new List<float2>(line).ToArray();
            Boat = boat;
            TwoWay = twoWay;
            Towpath = towpath;
            Form = form;
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(CommandLimits.Count("Line", Line, 2));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                Reason = CanalBridgeLines.Check(entityManager, Line, Boat, TwoWay, Towpath, Form, Editor, out CanalBridgePlan plan);
                if (Reason == null && !budget.CanAfford(plan.CostCents)) Reason = Translations.Mark("The city cannot afford it.");
                if (Reason != null) return;
            }

            Entity e = CanalBridgeLines.Build(entityManager, Line, Boat, TwoWay, Towpath, Form, Editor, out string reason, out long cost);
            Reason = reason;
            if (e == Entity.Null) return;
            Built = entityManager.GetComponentData<CanalBridge>(e).Number;
            CostCents = cost;
            if (cost > 0) budget?.Pay("construction:utilities", cost);
        }
    }

    /// <summary>
    /// Takes down a canal bridge, by number: within the days of refund at once, with its price back, later by works that are
    /// paid for (<see cref="CanalBridgeLines.RemovalCents"/>); free and at once in the scenario editor. As the undo of
    /// building it (<see cref="ForUndo"/>, within <see cref="UndoBuildCommand.MaxTicks"/>) it gives back all that was paid,
    /// and applies only with the proof the building left (<see cref="UndoLedger"/>). Permission <c>utilities.remove</c>.
    /// </summary>
    public sealed class RemoveCanalBridgeCommand : ISimCommand, IGovernedCommand, IIssuedCommand
    {
        public readonly int Number;

        /// <summary>The tick and the calendar time it was ordered at, for an undo; 0 when the player takes it down. A bridge built later under the same number is another one.</summary>
        public readonly ulong BuiltTick;
        public readonly long BuiltMs;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Who sent it (set by <see cref="ApplyCommandsSystem"/>): an undo takes back only its sender's own bridge.</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>It is gone, or its works have begun (<see cref="WorksDays"/>).</summary>
        public bool Done { get; private set; }

        /// <summary>What came back, cents; less than nothing: what the city paid.</summary>
        public long RefundCents { get; private set; }

        /// <summary>The days until it is gone; 0 where it went at once.</summary>
        public int WorksDays { get; private set; }

        public string Reason { get; private set; }

        public string Permission => Permissions.UtilitiesRemove;

        public RemoveCanalBridgeCommand(int number) : this(number, 0, 0)
        {
        }

        RemoveCanalBridgeCommand(int number, long builtMs, ulong builtTick)
        {
            Number = number;
            BuiltMs = builtMs;
            BuiltTick = builtTick;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>The undo of the canal bridge ordered at a calendar time and tick.</summary>
        public static RemoveCanalBridgeCommand ForUndo(int number, long builtMs, ulong builtTick) => new RemoveCanalBridgeCommand(number, builtMs, System.Math.Max(1UL, builtTick));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            bool undo = BuiltTick > 0;
            if (undo && (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks))
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (undo && !UndoLedger.Take(entityManager, Issuer, tick, this))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            Entity e = CanalBridgeLines.Find(entityManager, Number);
            CanalBridge b = e == Entity.Null ? default : entityManager.GetComponentData<CanalBridge>(e);
            if (e == Entity.Null || undo && b.BuiltMs != BuiltMs)
            {
                if (undo) Reason = Translations.Mark("Nothing of it is left to undo.");
                return;
            }

            if (b.ComingDown && !Editor)
            {
                Reason = Translations.Mark("This bridge is being taken down already.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            int days = 0;
            long back = undo ? b.PaidCents : Editor ? 0 : CanalBridgeLines.RemovalCents(entityManager, e, out days);
            if (back < 0 && budget != null && !budget.CanAfford(-back))
            {
                Reason = Translations.Mark("The city cannot afford to take this bridge down.");
                return;
            }

            if (CanalBridgeLines.TakeDown(entityManager, Number, days)) WorksDays = days;
            Done = true;
            RefundCents = back;
            if (back < 0) budget?.Pay("construction:utilities", -back);
            else if (back > 0 && budget != null && !budget.UnlimitedMoney) budget.Receive("refund:utilities", back); // with unlimited money it was never taken
        }
    }

    /// <summary>The undo of a canal bridge (#1765): kept by <see cref="BuildUndo"/> for the minute.</summary>
    public static class CanalBridgeUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is BuildCanalBridgeCommand build && build.Built > 0
                ? new UndoEntry<ISimCommand>(UndoKind.CanalBridge, 1, now, build.CostCents, RemoveCanalBridgeCommand.ForUndo(build.Built, builtMs, builtTick))
                : null;
    }

    /// <summary>Shuts the stop gates at a canal bridge's ends and drains its trough, or opens them again. Permission <c>utilities.build</c>.</summary>
    public sealed class SetCanalBridgeGatesCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;
        public readonly bool Shut;

        public bool Done { get; private set; }

        public string Permission => Permissions.UtilitiesBuild;

        public SetCanalBridgeGatesCommand(int number, bool shut)
        {
            Number = number;
            Shut = shut;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Done = CanalBridgeLines.SetGates(entityManager, Number, Shut);
    }
}
