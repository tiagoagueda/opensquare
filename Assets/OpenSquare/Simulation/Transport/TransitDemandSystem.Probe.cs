using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>
        /// The public transport journey a person would be given from one point to another now, as a trip chooses it
        /// (the streets walked, the lines running, <see cref="RouteModes.Walk"/> and <see cref="RouteModes.Transit"/>):
        /// null when the best way rides nothing, or there are no lines. For checks in a running game (issue #824), which
        /// ask whether passengers can reach a stop; it changes nothing.
        /// </summary>
        public Journey ProbeJourney(float fromX, float fromZ, float toX, float toZ)
        {
            BusService buses = TransportSystem.Of(World)?.Buses;
            RouteNetwork routes = RoutesFor(GraphWithMovers(buses, PeopleMoversOf()));
            if (routes == null)
            {
                return null;
            }

            RouteCosts costs = RouteCosts.From(TransitRules.Current.ModeChoice);
            return routes.Find(new RouteQuery(fromX, fromZ, toX, toZ, RouteModes.Walk | RouteModes.Transit), costs)?.ToJourney();
        }
    }
}
