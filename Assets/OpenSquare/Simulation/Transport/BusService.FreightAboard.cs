using System.Collections.Generic;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class BusService
    {
        /// <summary>Adds the goods aboard a freight train by id with their weight (for the vehicle panel); none of a rolling road's, whose lorries carry theirs.</summary>
        public void FreightAboard(Line line, Run run, List<(string id, long kg)> into)
        {
            if (FreightBook == null || line == null || !line.Freight || IsRollingRoad(line)) return;
            FreightBook.Aboard(line.Number, line.Runs.IndexOf(run), into);
        }
    }
}
