using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class TransitDemandSystem
    {
        /// <summary>
        /// The people riding monorails, cable cars, funiculars and ferries now (issue #578): their
        /// vehicles are not agents, so the telecom solve reads them from here
        /// (<c>TelecomTravellers</c>). Not saved.
        /// </summary>
        public MoverRides MoverRiders { get; } = new MoverRides();

        /// <summary>
        /// Counts a journey's riders on the people movers (as <see cref="PeopleMovers.CountRiders"/>)
        /// and books them for the phone cells from the first mover's boarding station to the last
        /// one's alighting station, for the journey's time in vehicles.
        /// </summary>
        void CountMoverRiders(List<IPeopleMover> movers, Journey journey, int weight, in SimClock clock)
        {
            PeopleMovers.CountRiders(movers, journey, weight);
            int first = -1, last = -1;
            for (int i = 0; i < journey.Legs.Count; i++)
            {
                if (PeopleMovers.OwnerOf(movers, journey.Legs[i].Line) == null) continue;
                if (first < 0) first = i;
                last = i;
            }

            if (first < 0 || last >= journey.BoardStops.Count || last >= journey.AlightStops.Count) return;
            TransitGraph.Stop from = PeopleMovers.OwnerOf(movers, journey.Legs[first].Line).Graph.StopOf(journey.BoardStops[first]);
            TransitGraph.Stop to = PeopleMovers.OwnerOf(movers, journey.Legs[last].Line).Graph.StopOf(journey.AlightStops[last]);
            if (from == null || to == null) return;
            ulong ticks = (ulong)math.max(1f, math.ceil(journey.InVehicleSeconds * SimConstants.TicksPerSecond));
            MoverRiders.Add(clock.Tick, ticks, from.X, from.Z, to.X, to.Z, weight);
        }
    }
}
