using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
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

    /// <summary>Takes down a canal bridge, by number. Permission <c>utilities.remove</c>.</summary>
    public sealed class RemoveCanalBridgeCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;

        public bool Done { get; private set; }

        public string Permission => Permissions.UtilitiesRemove;

        public RemoveCanalBridgeCommand(int number) => Number = number;

        public void Apply(EntityManager entityManager, ulong tick) => Done = CanalBridgeLines.Remove(entityManager, Number);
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
