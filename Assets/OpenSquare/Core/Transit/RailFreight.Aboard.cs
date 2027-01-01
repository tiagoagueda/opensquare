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

        /// <summary>
        /// Adds everything that still goes by one of the services, with its line (#1358, the goods lens): on a lorry to the yard,
        /// waiting there or beyond the map, and aboard. Goods that change trains at a sorting yard (#1364) are there for both, so
        /// that their way is whole on the map. Reads only.
        /// </summary>
        public void AddGoing(List<CargoByTrain> into)
        {
            foreach (Consignment c in m_Lorries.Values) AddGoing(into, c);
            foreach (Consignment c in m_Waiting) AddGoing(into, c);
            foreach (List<Consignment> aboard in m_Aboard.Values)
            {
                foreach (Consignment c in aboard) AddGoing(into, c);
            }
        }

        void AddGoing(List<CargoByTrain> into, in Consignment c)
        {
            into.Add(new CargoByTrain(c.Line, c.Shipment, c.Good, c.MassKg));
            if (TryOther(c, out FreightRoute other)) into.Add(new CargoByTrain(other.Line, c.Shipment, c.Good, c.MassKg));
        }
    }
}
