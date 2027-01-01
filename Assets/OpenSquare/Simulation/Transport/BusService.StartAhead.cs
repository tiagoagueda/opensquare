using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Trains setting off from the end of a track (#1749). A leg starts at the train's front, half its length past the middle
    /// of its stop, which is short of a whole train where the stop is near the buffer stop: a lorry ramp stands at the very
    /// end. The train was drawn with its wagons past the end of the track. It starts as far along its way as its tail needs
    /// to be on the track instead. At the map edge a train does come from beyond the end.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>Pieces of track a train's tail is followed over, at most.</summary>
        const int MostPiecesBehind = 64;

        /// <summary>Metres further along its route a train's front is as it sets off, for its tail to be on the track behind it; 0 where it is, or where that track goes on.</summary>
        float StartAheadOf(Line line, Run run, Route route)
        {
            if (line.Travel != TravelMode.Train || route == null || route.Steps.Count == 0) return 0f;
            // Held on its way in (a short leg), it is on the map, though the edge is the last place it called at.
            if (!(run.ShortLeg && run.Lane >= 0) && CoachLinks.IsEdgeKey(run.At >= 0 && run.At < line.Round.Count ? line.Round[run.At].Key : line.Depot.Key)) return 0f;
            float missing = line.ProfileFor(run).Length - route.StartOffset;
            if (missing > 0f && !run.ShortLeg && Divided(run) && line.StandsAt(run.At) != null) return missing; // whole again, it is longer than the track it leaves (#1760)
            return missing <= 0f ? 0f : math.max(0f, missing - TrackBehind(route.Steps[0].Traversable, missing));
        }

        /// <summary>
        /// Where a train starts from a depot that is its first stop too, a terminal say: on the track in the direction in
        /// which it has room behind the place it stands at there. Beside a buffer stop that is towards it, as trains come in.
        /// </summary>
        (int lane, float along) DepotStart(Line line, Run run)
        {
            (int lane, float along) first = (line.Depot.Lane, line.Depot.Distance);
            if (line.Travel != TravelMode.Train || line.Depot.Candidates == null || line.Round[0].Candidates == null || line.Depot.Key != line.Round[0].Key) return first;
            float length = line.ProfileFor(run).Length;
            bool Room(int lane)
            {
                foreach ((int at, float along) in line.Round[0].Candidates)
                {
                    if (at == lane && (along >= length || along + TrackBehind(lane, length - along) >= length)) return true;
                }

                return false;
            }

            if (Room(first.lane)) return first;
            foreach ((int lane, float along) c in line.Depot.Candidates)
            {
                if (Room(c.lane)) return c;
            }

            return first;
        }

        /// <summary>Metres of track behind the start of a lane up to the buffer stop, looked for as far as <paramref name="enough"/>, which is the answer too where it comes to points.</summary>
        float TrackBehind(int lane, float enough)
        {
            TrafficNetwork network = m_Sim.Network;
            float found = 0f;
            for (int i = 0; found < enough && i < MostPiecesBehind; i++)
            {
                int before = -1;
                float3 heading = network.Lanes[lane].Path.DirectionAt(0f);
                foreach (int t in network.Lanes[lane].TurnsAtStart)
                {
                    Turn turn = network.Turns[t];
                    if (turn.ToLane != lane) continue;
                    Lane from = network.Lanes[turn.FromLane];
                    if (math.dot(from.Path.DirectionAt(from.Length), heading) <= 0f) continue; // a train turning back there
                    if (before >= 0) return enough;
                    before = turn.FromLane;
                }

                if (before < 0) return found;
                found += network.Lanes[before].Length;
                lane = before;
            }

            return enough;
        }
    }
}
