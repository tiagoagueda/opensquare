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
    /// What a drawn kerbside stop or cape was built with (#1403, T3; C1, C9), beside its <see cref="StreetStop"/>: the tram
    /// stop signal that holds the traffic lanes between the kerb and the track while doors are open (it replaces the hold
    /// old kerbside tram stops have for nothing; a drawn kerbside tram stop holds traffic only with it), the ramps beyond
    /// its boarding, the road raised from the kerb to the track, and the parking lane its pavement was brought out over
    /// (no car parks there, kerb ramps included). Saved by <c>KerbsideStopBlock</c>.
    /// </summary>
    public struct KerbsideStop : IComponentData
    {
        public bool HoldSignal;

        /// <summary>The road between the kerb and the track is raised to the platform (C1), m wide; 0 for none.</summary>
        public float RaisedRoadWidth;

        /// <summary>Each ramp's length beyond an end of the boarding, m (0: a plain kerb).</summary>
        public float RampMetres;

        /// <summary>The parking lane taken (C9), a strip of the segment's cross-section, −1 for none.</summary>
        public short ParkingStrip;

        public readonly bool TakesParking => ParkingStrip >= 0;
    }

    public static partial class TransportEditor
    {
        /// <summary>Puts what a kerbside stop or cape was <paramref name="plan"/>ned with on its record and its entity (#1403): step-free boarding and its height, the signal, ramps, raised road and parking lane taken.</summary>
        static void ApplyKerbside(EntityManager em, Entity e, StreetStopPlan plan, ref StreetStop stop)
        {
            if (plan.StepFree)
            {
                stop.Flags |= StreetStopFlags.StepFreeBoarding;
                stop.HeightMm = (ushort)math.clamp(plan.HeightMm, 0, ushort.MaxValue);
            }

            bool any = plan.HoldSignal || plan.StepFree || plan.ParkingStrip >= 0;
            if (!any)
            {
                if (em.HasComponent<KerbsideStop>(e)) em.RemoveComponent<KerbsideStop>(e);
                return;
            }

            var kerb = new KerbsideStop
            {
                HoldSignal = plan.HoldSignal,
                RaisedRoadWidth = plan.RaisedRoadWidth,
                RampMetres = plan.StepFree ? plan.RampMetres : 0f,
                ParkingStrip = (short)math.clamp(plan.ParkingStrip, -1, short.MaxValue),
            };
            if (em.HasComponent<KerbsideStop>(e)) em.SetComponentData(e, kerb);
            else em.AddComponentData(e, kerb);
        }

        /// <summary>
        /// Whether a drawn stop's traffic is held while doors are open (C1): a drawn kerbside stop only with its stop
        /// signal; every other stop as before (#1262: old kerbside tram stops and capes).
        /// </summary>
        public static bool HoldsTraffic(EntityManager em, Entity stop)
        {
            if (!IsDrawnStreetStop(em, stop)) return true;
            if (em.GetComponentData<StreetStop>(stop).Layout != StreetStopLayout.Kerbside) return true;
            return em.HasComponent<KerbsideStop>(stop) && em.GetComponentData<KerbsideStop>(stop).HoldSignal;
        }

        /// <summary>Whether a junction (three or more streets) is at <paramref name="node"/>: a drawn stop keeps off its stop line (C7, #1403).</summary>
        public static bool IsJunctionNode(EntityManager em, Entity node) =>
            node != Entity.Null && em.Exists(node) && em.HasBuffer<NodeSegment>(node) && em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length >= 3;

        /// <summary>The floors of the vehicles of the lines <paramref name="calling"/> at a stop (<see cref="LinesCallingAt"/>; their own type and the others they run), mm; empty for none.</summary>
        static List<int> VehicleFloorsAt(EntityManager em, List<(Entity entity, BusLine line)> calling)
        {
            var floors = new List<int>();
            foreach ((Entity e, BusLine line) in calling)
            {
                int own = TransitVehicleCatalog.Type(line.VehicleTypeId)?.FloorMm ?? 0;
                if (own > 0) floors.Add(own);
                if (!em.HasBuffer<BusLineVehicleMix>(e)) continue;
                foreach (BusLineVehicleMix other in em.GetBuffer<BusLineVehicleMix>(e, true))
                {
                    int floor = TransitVehicleCatalog.Type(other.VehicleType.ToString())?.FloorMm ?? 0;
                    if (floor > 0) floors.Add(floor);
                }
            }

            return floors;
        }

        /// <summary>
        /// The parking lanes drawn stops take (C9), by segment, for the lane network (no car parks there): each its strip
        /// and its raised stretch (ramps included) as shares of the street between its junctions, in persistent-id order.
        /// </summary>
        public static Dictionary<Entity, List<ParkingTaken>> ParkingTakenBySegment(EntityManager em)
        {
            var result = new Dictionary<Entity, List<ParkingTaken>>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<KerbsideStop>(), ComponentType.ReadOnly<StreetStop>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            var sorted = new List<Entity>(stops.ToArray());
            sorted.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            foreach (Entity e in sorted)
            {
                KerbsideStop kerb = em.GetComponentData<KerbsideStop>(e);
                if (!kerb.TakesParking || !IsDrawnStreetStop(em, e)) continue;
                StreetStop stop = em.GetComponentData<StreetStop>(e);
                RoadSegment s = em.GetComponentData<RoadSegment>(stop.Segment);
                float length = new ArcLength(s.Curve).Length;
                float span = length - s.StartTrim - s.EndTrim;
                if (span <= 0.1f) continue;
                float from = math.saturate((stop.From - kerb.RampMetres - s.StartTrim) / span);
                float to = math.saturate((stop.To + kerb.RampMetres - s.StartTrim) / span);
                if (to <= from) continue;
                if (!result.TryGetValue(stop.Segment, out List<ParkingTaken> list)) result[stop.Segment] = list = new List<ParkingTaken>();
                list.Add(new ParkingTaken(kerb.ParkingStrip, from, to));
            }

            return result;
        }

        /// <summary>A stamp of <see cref="ParkingTakenBySegment"/>: the lanes are built again when it changes.</summary>
        public static ulong ParkingTakenStamp(Dictionary<Entity, List<ParkingTaken>> taken, EntityManager em)
        {
            ulong stamp = 0;
            foreach (KeyValuePair<Entity, List<ParkingTaken>> street in taken)
            {
                ulong h = LaneNetworkSystem.SegmentKey(em, street.Key) ^ 0x9E3779B97F4A7C15UL;
                foreach (ParkingTaken p in street.Value)
                {
                    h = unchecked((h ^ (ulong)(uint)p.Strip) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(p.From)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(p.To)) * 1099511628211UL);
                }

                stamp = unchecked(stamp + h * 1099511628211UL);
            }

            return stamp;
        }

        /// <summary>
        /// The road raised to drawn kerbside tram stops (C1, #1562), by segment, for the lane network (cars and buses slow
        /// over it to <c>platforms.street_stops.raised_road_speed</c>): each its track, side and raised stretch (ramps
        /// included) as shares of the street between its junctions, in persistent-id order.
        /// </summary>
        public static Dictionary<Entity, List<RaisedRoad>> RaisedRoadsBySegment(EntityManager em)
        {
            var result = new Dictionary<Entity, List<RaisedRoad>>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<KerbsideStop>(), ComponentType.ReadOnly<StreetStop>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            var sorted = new List<Entity>(stops.ToArray());
            sorted.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            float speed = PlatformRules.Current.StreetStops.RaisedRoadSpeedKmh / 3.6f;
            foreach (Entity e in sorted)
            {
                KerbsideStop kerb = em.GetComponentData<KerbsideStop>(e);
                if (!(kerb.RaisedRoadWidth > 0f) || !IsDrawnStreetStop(em, e)) continue;
                StreetStop stop = em.GetComponentData<StreetStop>(e);
                RoadSegment s = em.GetComponentData<RoadSegment>(stop.Segment);
                float span = new ArcLength(s.Curve).Length - s.StartTrim - s.EndTrim;
                if (span <= 0.1f) continue;
                float from = math.saturate((stop.From - kerb.RampMetres - s.StartTrim) / span);
                float to = math.saturate((stop.To + kerb.RampMetres - s.StartTrim) / span);
                if (to <= from) continue;
                if (!result.TryGetValue(stop.Segment, out List<RaisedRoad> list)) result[stop.Segment] = list = new List<RaisedRoad>();
                list.Add(new RaisedRoad(stop.Strip, stop.Side, from, to, speed));
            }

            return result;
        }

        /// <summary>A stamp of <see cref="RaisedRoadsBySegment"/>: the lanes are built again when it changes.</summary>
        public static ulong RaisedRoadsStamp(Dictionary<Entity, List<RaisedRoad>> raised, EntityManager em)
        {
            ulong stamp = 0;
            foreach (KeyValuePair<Entity, List<RaisedRoad>> street in raised)
            {
                ulong h = LaneNetworkSystem.SegmentKey(em, street.Key) ^ 0xD6E8FEB86659FD93UL;
                foreach (RaisedRoad r in street.Value)
                {
                    h = unchecked((h ^ (ulong)(uint)(r.Track * 2 + (r.Side > 0 ? 1 : 0))) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(r.From)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(r.To)) * 1099511628211UL);
                    h = unchecked((h ^ math.asuint(r.Speed)) * 1099511628211UL);
                }

                stamp = unchecked(stamp + h * 1099511628211UL);
            }

            return stamp;
        }
    }
}
