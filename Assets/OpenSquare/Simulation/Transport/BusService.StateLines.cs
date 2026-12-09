using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    // The state's money on the lines it runs (issue #893): the national operator keeps their fares and pays to run
    // them, so the town's budget gets none of it; the service notes it per line for the state's ledger instead,
    // which TransportSystem books by month (StateLedger).
    public sealed partial class BusService
    {
        readonly List<(int line, long runningCents, long faresCents)> m_StateMoney = new List<(int, long, long)>();

        /// <summary>Notes a state line's running cost or fare; nothing for the town's lines.</summary>
        void NoteStateMoney(int lineNumber, TransitOperator op, long runningCents, long faresCents)
        {
            if (op == null || !StateLinePlan.IsNational(op.Id) || (runningCents <= 0 && faresCents <= 0)) return;
            m_StateMoney.Add((lineNumber, runningCents, faresCents));
        }

        /// <summary>The state lines' running costs and fares since the last call, per line, cents.</summary>
        public void TakeStateMoney(List<(int line, long runningCents, long faresCents)> into)
        {
            into.AddRange(m_StateMoney);
            m_StateMoney.Clear();
        }
    }
}
