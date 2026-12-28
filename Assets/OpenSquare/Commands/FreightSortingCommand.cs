using OpenSquare.Simulation.Freight;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Whether wagons are sorted at the terminal numbered <see cref="Terminal"/> (#1364). On only where it has an arrival track and
    /// one to sort onto. Free; what a yard costs is its staff and the upkeep of its hump and brakes, which it has only while it is on.
    /// </summary>
    public sealed class SetWagonSortingCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Terminal;
        public readonly bool Sorts;

        public string Reason { get; private set; }

        /// <summary>The terminal's gate, for undo; empty when nothing was changed.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetWagonSortingCommand(int terminal, bool sorts)
        {
            Terminal = terminal;
            Sorts = sorts;
        }

        public string Validate() => FreightLimits.Terminal(Terminal);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity terminal = FreightQueries.TerminalByNumber(entityManager, Terminal);
            if (terminal == Entity.Null)
            {
                Reason = SetTerminalConnectionCommand.NoTerminal;
                return;
            }

            if (FreightEditor.SetSorting(entityManager, terminal, Sorts, out string reason)) UndoPoints = new[] { FreightQueries.GateOf(entityManager, terminal) };
            Reason = reason;
        }
    }
}
