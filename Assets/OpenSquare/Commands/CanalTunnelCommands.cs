using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Shipping;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Digs a canal tunnel (#1679, <see cref="CanalTunnels"/>) along a line whose two ends are in water at one height.
    /// The city pays at once; boats go through when it is dug. Permission <c>utilities.build</c>, as an open canal.
    /// </summary>
    public sealed class DigCanalTunnelCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly float2[] Line;

        /// <summary>The largest boats it takes: an index into <see cref="TunnelLineProfiles.CanalBoats"/>.</summary>
        public readonly int Boat;

        public readonly bool TwoWay, Towpath;

        /// <summary>What was picked for its bores and entrances (#1763).</summary>
        public readonly LineTunnelWish Tunnels;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public int Built { get; private set; }
        public long CostCents { get; private set; }

        public string Permission => Permissions.UtilitiesBuild;

        public DigCanalTunnelCommand(IEnumerable<float2> line, int boat, bool twoWay, bool towpath)
            : this(line, boat, twoWay, towpath, GameSession.IsScenarioEditor)
        {
        }

        public DigCanalTunnelCommand(IEnumerable<float2> line, int boat, bool twoWay, bool towpath, bool editor, LineTunnelWish tunnels = default)
        {
            Tunnels = tunnels;
            Line = line == null ? new float2[0] : new List<float2>(line).ToArray();
            Boat = boat;
            TwoWay = twoWay;
            Towpath = towpath;
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(CommandLimits.Count("Line", Line, CanalTunnels.MaxPoints), Tunnels.Known ? null : "Tunnels");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (!Editor && budget != null)
            {
                Reason = CanalTunnelLines.Check(entityManager, Line, Boat, TwoWay, Towpath, out LineTunnelPlan _, out float _, out long cents, Tunnels);
                if (Reason == null && !budget.CanAfford(cents)) Reason = Translations.Mark("The city cannot afford it.");
                if (Reason != null) return;
            }

            Entity e = CanalTunnelLines.Build(entityManager, Line, Boat, TwoWay, Towpath, Editor, out string reason, out long cost, Tunnels);
            Reason = reason;
            if (e == Entity.Null) return;
            Built = entityManager.GetComponentData<CanalTunnel>(e).Number;
            CostCents = cost;
            if (cost > 0) budget?.Pay("construction:utilities", cost);
        }
    }

    /// <summary>Closes and fills in a canal tunnel, by number. Permission <c>utilities.remove</c>.</summary>
    public sealed class RemoveCanalTunnelCommand : ISimCommand, IGovernedCommand
    {
        public readonly int Number;

        public bool Done { get; private set; }

        public string Permission => Permissions.UtilitiesRemove;

        public RemoveCanalTunnelCommand(int number) => Number = number;

        public void Apply(EntityManager entityManager, ulong tick) => Done = CanalTunnelLines.Remove(entityManager, Number);
    }
}
