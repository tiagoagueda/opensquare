using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Buses calling at drawn tram islands and capes (#1558, C2; Core/Transit/StreetStops/StreetStopBuses.cs): such a stop
    /// serves both (<see cref="StreetStop.Serves"/> buses and trams, saved in its record as before). Bus lines may call there;
    /// at an island the lane network lets buses use the track along it (<see cref="BusTracksBySegment"/>), at a cape they
    /// stand in the lane it takes, which runs over the track.
    /// </summary>
    public static partial class TransportEditor
    {
        /// <summary>Whether <paramref name="stop"/> is a drawn tram island or cape buses call at too (#1558).</summary>
        public static bool BusesCallAtTramStop(EntityManager em, Entity stop) =>
            IsDrawnStreetStop(em, stop) && StreetStopBuses.Both(em.GetComponentData<StreetStop>(stop).Serves);

        /// <summary>
        /// The tram tracks buses use along the drawn island stops they call at (#1558, <see cref="StreetStopBuses.OnTheTrack"/>),
        /// by the road they are in: the track's strip and the boarding, as shares of the street between its junctions (as
        /// <see cref="ParkingTakenBySegment"/> gives the parking lanes taken). In persistent-id order.
        /// </summary>
        public static Dictionary<Entity, List<BusTrack>> BusTracksBySegment(EntityManager em)
        {
            var result = new Dictionary<Entity, List<BusTrack>>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<TransportFacility>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            var sorted = new List<Entity>(stops.ToArray());
            sorted.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            foreach (Entity e in sorted)
            {
                StreetStop stop = em.GetComponentData<StreetStop>(e);
                if (!StreetStopBuses.OnTheTrack(stop.Layout, stop.Serves) || stop.Strip < 0 || !IsDrawnStreetStop(em, e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(stop.Segment);
                float length = new ArcLength(s.Curve).Length;
                float span = length - s.StartTrim - s.EndTrim;
                if (span <= 0.1f) continue;
                float from = math.saturate((stop.From - s.StartTrim) / span);
                float to = math.saturate((stop.To - s.StartTrim) / span);
                if (to <= from) continue;
                if (!result.TryGetValue(stop.Segment, out List<BusTrack> list)) result[stop.Segment] = list = new List<BusTrack>();
                list.Add(new BusTrack(stop.Strip, from, to));
            }

            return result;
        }

        /// <summary>A stamp of <see cref="BusTracksBySegment"/>: the lanes are built again when it changes.</summary>
        public static ulong BusTracksStamp(Dictionary<Entity, List<BusTrack>> tracks, EntityManager em)
        {
            ulong stamp = 0;
            foreach (KeyValuePair<Entity, List<BusTrack>> street in tracks)
            {
                ulong h = LaneNetworkSystem.SegmentKey(em, street.Key) ^ 0xC2B2AE3D27D4EB4FUL;
                foreach (BusTrack t in street.Value)
                {
                    h = unchecked((h ^ (ulong)(uint)t.Strip) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(t.From)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(t.To)) * 1099511628211UL);
                }

                stamp = unchecked(stamp + h * 1099511628211UL);
            }

            return stamp;
        }
    }
}
