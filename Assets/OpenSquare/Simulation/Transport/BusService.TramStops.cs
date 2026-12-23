using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class BusService
    {
        /// <summary>
        /// Buses at drawn tram islands and capes they call at (#1558, C2): at an island (<see cref="BusLineInput.TrackStops"/>)
        /// a bus stops in the track lane at the island's edge (<see cref="Lane.TakesBuses"/>), changing into it before the
        /// boarding; at a cape it stops in the lane the cape takes, which runs over the track there. At either its front
        /// stands at the stop's far end, the next berth behind it, as a tram's does (<see cref="BusLineInput.StopFronts"/>).
        /// Anywhere else a bus does not stop on track.
        /// </summary>
        static void CallAtTramStops(Line line, BusLineInput input, LaneLocator locator)
        {
            if (line.Travel != TravelMode.Bus || input == null) return;
            for (int i = 0; i < line.Round.Count; i++)
            {
                Point stop = line.Round[i];
                if (stop.Candidates == null || stop.Candidates.Count == 0) continue;
                bool onTrack = input.TrackStops != null && input.TrackStops.Contains(stop.Key);
                List<(int lane, float along)> kept = OnTrack(stop.Candidates, onTrack, locator.Network);
                if (stop.All != null && stop.All != stop.Candidates) stop.All = OnTrack(stop.All, onTrack, locator.Network);
                stop.Candidates = kept;
                if (input.StopFronts != null && input.StopFronts.TryGetValue(stop.Key, out float ahead))
                {
                    Ahead(stop.Candidates, ahead, locator.Network);
                    if (stop.All != null && stop.All != stop.Candidates) Ahead(stop.All, ahead, locator.Network);
                }

                stop.Lane = stop.Candidates[0].lane;
                stop.Distance = stop.Candidates[0].along;
                line.Round[i] = stop;
            }
        }

        /// <summary>
        /// Whether a vehicle may set off from the lane it stands on: a bus not from a tram track buses no longer use (the
        /// street was cut back over the island's end, <see cref="Core.Transit.StreetStopBuses.LeaveMetres"/>, or buses call
        /// there no more). There is no way on from there for it, so it sets off from the stop's own lane instead.
        /// </summary>
        bool MaySetOffFrom(Line line, int lane)
        {
            if (line.Travel != TravelMode.Bus || lane >= m_Sim.Network.Lanes.Count) return true;
            Lane on = m_Sim.Network.Lanes[lane];
            return on.Kind != LaneKind.Tram || on.TakesBuses;
        }

        /// <summary>The places on a track buses use where the bus stops on the track, the others elsewhere; all of them where none would be left.</summary>
        static List<(int lane, float along)> OnTrack(List<(int lane, float along)> places, bool onTrack, TrafficNetwork network)
        {
            List<(int lane, float along)> kept = places.FindAll(p => network.Lanes[p.lane].TakesBuses == onTrack);
            return kept.Count > 0 ? kept : places;
        }

        /// <summary>Each place moved <paramref name="ahead"/> metres on, no further than its lane goes.</summary>
        static void Ahead(List<(int lane, float along)> places, float ahead, TrafficNetwork network)
        {
            for (int c = 0; c < places.Count; c++)
            {
                (int lane, float along) = places[c];
                places[c] = (lane, math.max(along, math.min(along + ahead, network.Lanes[lane].Length - LaneEndRoom)));
            }
        }
    }
}
