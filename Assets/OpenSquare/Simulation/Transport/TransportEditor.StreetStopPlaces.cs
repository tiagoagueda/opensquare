using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>The room drawn street stops take on their street (#1401; Core/Transit/StreetStops/StreetStopOverlap.cs), and what a drawn stop is by its drawing.</summary>
    public static partial class TransportEditor
    {
        /// <summary>Each ramp of a drawn stop beyond an end of its boarding, m: a kerbside stop's or cape's (#1403), or an island's (#1402); 0 for none.</summary>
        public static float StreetStopRampMetres(EntityManager em, Entity stop)
        {
            float kerb = em.HasComponent<KerbsideStop>(stop) ? em.GetComponentData<KerbsideStop>(stop).RampMetres : 0f;
            float island = em.HasComponent<StreetStopIsland>(stop) ? em.GetComponentData<StreetStopIsland>(stop).RampMetres : 0f;
            return math.max(kerb, island);
        }

        /// <summary>The room the drawn stop <paramref name="stop"/> takes on its street, ramps included.</summary>
        public static StreetStopPlace StreetStopPlaceOf(EntityManager em, Entity stop)
        {
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            return new StreetStopPlace(s.Layout, s.Serves, s.Strip, s.Side, s.Across, s.PlatformWidth, s.From, s.To, StreetStopRampMetres(em, stop));
        }

        /// <summary>How <paramref name="plan"/> stands to the drawn stops on <paramref name="segment"/>: the worst (<see cref="StreetStopOverlaps.Of"/>).</summary>
        public static StreetStopMeeting StreetStopMeetingOf(EntityManager em, Entity segment, StreetStopPlan plan)
        {
            var places = new List<StreetStopPlace>();
            foreach (Entity e in StreetStopsOn(em, segment)) places.Add(StreetStopPlaceOf(em, e));
            return places.Count == 0 ? StreetStopMeeting.Clear
                : StreetStopOverlaps.Worst(SegmentCrossSection.Read(em, segment), StreetStopPlace.Of(plan), places);
        }

        /// <summary>Judges the vehicles of the lines <paramref name="calling"/> at an old stop drawn again (<see cref="LinesCallingAt"/>; their own type and the others they run) at the platform <paramref name="plan"/> builds (<see cref="StreetStopPlan.JudgeCaller"/>).</summary>
        static void JudgeCallers(EntityManager em, List<(Entity entity, BusLine line)> calling, StreetStopPlan plan)
        {
            if (!plan.HasStepFreeBoarding) return;
            foreach ((Entity e, BusLine line) in calling)
            {
                bool bus = StreetStopAccess.IsBus(line.Mode);
                TransitVehicleType own = TransitVehicleCatalog.Type(line.VehicleTypeId);
                if (own != null) plan.JudgeCaller(BoardingVehicle.Of(own), bus);
                if (!em.HasBuffer<BusLineVehicleMix>(e)) continue;
                foreach (BusLineVehicleMix other in em.GetBuffer<BusLineVehicleMix>(e, true))
                {
                    TransitVehicleType type = TransitVehicleCatalog.Type(other.VehicleType.ToString());
                    if (type != null) plan.JudgeCaller(BoardingVehicle.Of(type), bus);
                }
            }
        }

        /// <summary>
        /// Whether <paramref name="stop"/> was drawn for buses on a median. It is no tram stop, also where the median lies
        /// beside tram track and the place alone would read as a tram's island: who calls at a drawn stop is what was drawn.
        /// </summary>
        public static bool OnBusMedian(EntityManager em, Entity stop)
        {
            if (!IsDrawnStreetStop(em, stop)) return false;
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            return StreetStopLayouts.InTheCarriageway(s.Layout) && (s.Serves & StreetStopServes.Trams) == 0;
        }

        /// <summary>The way buses run past a stop drawn for them on a median, on the ground plane (#1579): both roadways are as near to it, and only one is its own. Zero for any other stop, or when they run both ways.</summary>
        public static float2 MedianWay(EntityManager em, Entity stop)
        {
            if (!OnBusMedian(em, stop)) return float2.zero;
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            if (s.Runs == 0) return float2.zero;
            Bezier3 curve = em.GetComponentData<RoadSegment>(s.Segment).Curve;
            return math.normalizesafe(curve.Direction(new ArcLength(curve).TAt(s.Middle)).xz) * s.Runs;
        }
    }
}
