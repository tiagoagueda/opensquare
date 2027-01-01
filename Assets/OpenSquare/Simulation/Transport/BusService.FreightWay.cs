using System.Collections.Generic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class BusService
    {
        /// <summary>
        /// Adds the routes a freight service's trains take from its yard to the end of the railway at the map edge, or to the
        /// sorting yard (#1364), call by call (#1358, the goods lens). False, and nothing added, when there is no such service or its track does not
        /// reach. Each is a path search on <paramref name="finder"/>, the view's own (<see cref="CargoWays.Finder"/>): keep them until the
        /// roads change. Not for the simulation.
        /// </summary>
        public bool TryFreightWay(Pathfinder finder, int line, List<Route> into)
        {
            Line service = LineByNumber(line);
            if (m_Sim == null || service == null || !service.Freight || service.FarIndex <= 0 || service.FarIndex >= service.Round.Count) return false;
            int before = into.Count;
            for (int i = 0; i < service.FarIndex; i++)
            {
                Route route = LegRoute(service, service.Round[i], service.Round[i + 1], finder);
                if (route == null)
                {
                    into.RemoveRange(before, into.Count - before);
                    return false;
                }

                into.Add(route);
            }

            return true;
        }
    }
}
