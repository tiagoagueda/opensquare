using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public static partial class TransportEditor
    {
        /// <summary>
        /// The tram stops standing in the street (a cape, an island or a central platform), by the road they are in:
        /// what its lanes are built round (#1286, <see cref="TramStopShape"/>). In persistent-id order; stops on the
        /// pavement are left out, as they move nothing. Empty without tram track.
        /// </summary>
        public static Dictionary<Entity, List<StopOnStreet>> StopsInStreets(EntityManager em)
        {
            var result = new Dictionary<Entity, List<StopOnStreet>>();
            var near = new List<float4>();
            using (var query = em.CreateEntityQuery(typeof(RoadSegment), typeof(SegmentLane)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (!HasTramTrack(em, e)) continue;
                    float reach = StopSnapRadius + SegmentCrossSection.HalfWidth(em, e);
                    near.Add(em.GetComponentData<RoadSegment>(e).Curve.BoundsXZ() + new float4(-reach, -reach, reach, reach));
                }
            }

            if (near.Count == 0) return result;
            Dictionary<Entity, float> trams = null;
            foreach ((Entity stop, TransportFacility f) in Facilities(em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.Kind != TransportFacilityKind.BusStop ||
                    !near.Exists(b => f.Position.x >= b.x && f.Position.z >= b.y && f.Position.x <= b.z && f.Position.z <= b.w))
                {
                    continue;
                }

                TramStopLayout layout = StopLayout(em, stop, out Entity segment, out float t);
                if (layout == null || TramStops.BusesCall(layout.Form)) continue;
                if (!result.TryGetValue(segment, out List<StopOnStreet> stops)) result[segment] = stops = new List<StopOnStreet>();
                // A drawn one (#1401) is as long as drawn, round its stretch's middle.
                float length = IsDrawnStreetStop(em, stop) ? em.GetComponentData<StreetStop>(stop).Length : PlatformLength(em, stop, segment, t, trams ??= LongestTrams(em));
                stops.Add(new StopOnStreet { Id = PersistentIds.Of(em, stop), T = t, Across = layout.Offset, Length = length });
            }

            return result;
        }

        /// <summary>
        /// The longest tram that calls at each stop, metres (#1322): of every tram line's own type and the others it runs, at
        /// its stops and at those it uses on its way back (#1321). Stops no tram line has are left out.
        /// </summary>
        public static Dictionary<Entity, float> LongestTrams(EntityManager em)
        {
            var longest = new Dictionary<Entity, float>();
            StreetStops street = null;
            foreach ((Entity e, BusLine line) in Lines(em))
            {
                if (!TransitSystems.Of(line.Mode).StreetTrack) continue;
                float metres = TransitVehicleCatalog.Type(line.VehicleTypeId)?.LengthMetres ?? 0f;
                if (em.HasBuffer<BusLineVehicleMix>(e))
                {
                    foreach (BusLineVehicleMix other in em.GetBuffer<BusLineVehicleMix>(e, true))
                    {
                        metres = math.max(metres, TransitVehicleCatalog.Type(other.VehicleType.ToString())?.LengthMetres ?? 0f);
                    }
                }

                void Calls(Entity stop)
                {
                    if (stop != Entity.Null && (!longest.TryGetValue(stop, out float most) || metres > most)) longest[stop] = metres;
                }

                var stops = new List<Entity>();
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
                {
                    if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop)) stops.Add(s.Stop);
                }

                if (em.HasBuffer<BusLineReturnStop>(e))
                {
                    foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(e, true)) Calls(s.Stop);
                }

                foreach (Entity stop in stops) Calls(stop);
                if ((LineShape)line.Shape != LineShape.TwoWay) continue;
                foreach (Entity across in (street ??= new StreetStops(em, StopKeys(em))).Across(stops, tram: true)) Calls(across);
            }

            return longest;
        }

        /// <summary>The stops by their persistent ids, as the lines' own keys order them (TransportSystem's).</summary>
        static Dictionary<Entity, long> StopKeys(EntityManager em)
        {
            var keys = new Dictionary<Entity, long>();
            foreach ((Entity e, TransportFacility _) in Facilities(em)) keys[e] = (long)PersistentIds.Of(em, e);
            return keys;
        }

        /// <summary>How long the platform of a stop standing in its street is, metres (#1322, <see cref="TramStops.PlatformLength"/>): <paramref name="trams"/> from <see cref="LongestTrams"/>. A drawn one (#1401) is as long as drawn, whatever calls there.</summary>
        public static float PlatformLength(EntityManager em, Entity stop, Entity segment, float t, Dictionary<Entity, float> trams)
        {
            if (IsDrawnStreetStop(em, stop)) return em.GetComponentData<StreetStop>(stop).Length;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float room = math.min(t * s.Length - s.StartTrim, (1f - t) * s.Length - s.EndTrim);
            return TramStops.PlatformLength(trams.TryGetValue(stop, out float metres) ? metres : 0f, room);
        }

        /// <summary>A number for <see cref="StopsInStreets"/>: the lanes are built again when it changes; 0 for none.</summary>
        public static ulong StreetStopStamp(Dictionary<Entity, List<StopOnStreet>> streets, EntityManager em)
        {
            // Added up, so the order the roads come in does not matter.
            ulong stamp = 0;
            foreach (KeyValuePair<Entity, List<StopOnStreet>> street in streets)
            {
                ulong h = LaneNetworkSystem.SegmentKey(em, street.Key);
                foreach (StopOnStreet stop in street.Value)
                {
                    h = unchecked((h ^ stop.Id) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(stop.T)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(stop.Across)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(stop.Length)) * 1099511628211UL);
                }

                stamp = unchecked(stamp + h * 1099511628211UL);
            }

            return stamp;
        }
    }
}
