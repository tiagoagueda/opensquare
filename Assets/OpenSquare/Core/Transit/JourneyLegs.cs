using System.Collections.Generic;
using OpenSquare.Core.Routing;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a traveller does on a stretch of a trip, as the journey planner's card shows it.</summary>
    public enum JourneyLegKind : byte
    {
        Walk,
        Bike,
        Drive,
        Wait,
        Ride,
    }

    /// <summary>One stretch of a trip on the journey planner's card (issue #717).</summary>
    public struct JourneyLeg
    {
        public JourneyLegKind Kind;
        public float Seconds;

        /// <summary>For a wait and a ride: the line's id; -1 for the others.</summary>
        public int Line;

        /// <summary>For a wait and a ride: the keys of the stops boarded and left at.</summary>
        public long BoardStop;
        public long AlightStop;
    }

    /// <summary>
    /// A found trip as its traveller lives it (issue #717): a route's legs in
    /// order, with parking counted as driving, locking a bike as cycling, and
    /// walks that follow each other as one. Stretches of under a second are
    /// left out, but never a ride.
    /// </summary>
    public static class JourneyLegs
    {
        public static List<JourneyLeg> Of(RouteResult route)
        {
            var legs = new List<JourneyLeg>();
            if (route == null) return legs;
            foreach (RouteLeg l in route.Legs)
            {
                if (l.Kind == RouteEdgeKind.Alight) continue;
                JourneyLegKind kind = KindOf(l.Kind);
                bool line = kind == JourneyLegKind.Wait || kind == JourneyLegKind.Ride;
                int last = legs.Count - 1;
                if (!line && last >= 0 && legs[last].Kind == kind)
                {
                    JourneyLeg longer = legs[last];
                    longer.Seconds += l.Seconds;
                    legs[last] = longer;
                    continue;
                }

                legs.Add(new JourneyLeg
                {
                    Kind = kind,
                    Seconds = l.Seconds,
                    Line = line ? l.LineId : -1,
                    BoardStop = line ? l.BoardStop : 0L,
                    AlightStop = line ? l.AlightStop : 0L,
                });
            }

            legs.RemoveAll(l => l.Kind != JourneyLegKind.Ride && l.Seconds < 1f);
            return legs;
        }

        static JourneyLegKind KindOf(RouteEdgeKind kind) => kind switch
        {
            RouteEdgeKind.Bike => JourneyLegKind.Bike,
            RouteEdgeKind.UnlockBike => JourneyLegKind.Bike,
            RouteEdgeKind.LockBike => JourneyLegKind.Bike,
            RouteEdgeKind.Drive => JourneyLegKind.Drive,
            RouteEdgeKind.Unpark => JourneyLegKind.Drive,
            RouteEdgeKind.Park => JourneyLegKind.Drive,
            RouteEdgeKind.Board => JourneyLegKind.Wait,
            RouteEdgeKind.Ride => JourneyLegKind.Ride,
            _ => JourneyLegKind.Walk,
        };
    }
}
