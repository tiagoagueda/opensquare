using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>How many times a person's felt cost of walking <see cref="ProbeJourney"/> counts it, to find the ride that exists rather than the cheapest trip.</summary>
        const float WalkWeightForProbe = 20f;

        /// <summary>
        /// The public transport journey a person would be given from one point to another now, over the streets walked and
        /// the lines running (<see cref="RouteModes.Walk"/> and <see cref="RouteModes.Transit"/>): null when no way rides a
        /// line, or there are no lines. For checks in a running game (issue #824), which ask whether passengers can reach a
        /// stop, so walking weighs heavily (<see cref="WalkWeightForProbe"/>): a walk the whole way, which is the cheaper
        /// trip when the line runs every half hour or the deck is joined to the street, does not hide a ride that exists.
        /// It changes nothing. A height (metres; NaN for the ground) puts that end on a deck or in a tunnel, walked to from the
        /// walkways at its own level, as a person's trip to a door there is.
        /// </summary>
        public Journey ProbeJourney(float fromX, float fromZ, float toX, float toZ, float fromHeight = float.NaN, float toHeight = float.NaN)
        {
            BusService buses = TransportSystem.Of(World)?.Buses;
            RouteNetwork routes = RoutesFor(GraphWithMovers(buses, PeopleMoversOf()));
            if (routes == null)
            {
                return null;
            }

            RouteCosts costs = RouteCosts.From(TransitRules.Current.ModeChoice);
            costs.WalkWeight *= WalkWeightForProbe;
            return routes.Find(new RouteQuery(fromX, fromZ, toX, toZ, RouteModes.Walk | RouteModes.Transit) { FromHeight = fromHeight, ToHeight = toHeight }, costs)?.ToJourney();
        }
    }
}
