using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    public sealed partial class RailFreightBook
    {
        /// <summary>Adds the goods aboard a train by id with their weight, a good once for each of its loads: for its card, which marks the dangerous ones (#1363).</summary>
        public void Aboard(int line, int run, List<(string id, long kg)> into)
        {
            if (!m_Aboard.TryGetValue((line, run), out List<Consignment> list)) return;
            foreach (Consignment c in list) into.Add((c.Good, c.MassKg));
        }
    }
}
