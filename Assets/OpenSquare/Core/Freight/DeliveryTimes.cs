using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// How many calendar days goods need by a freight service or a cargo ship (#1694). Trains and lorries keep the movement clock while firms
    /// use goods by the calendar, which runs <c>pace</c> times as fast (<see cref="TransitSampling.Factor"/>), so a way of an
    /// hour and a half is a month at the fastest pace. Firms order that much further ahead, and a terminal takes as much more.
    /// </summary>
    public static class DeliveryTimes
    {
        /// <summary>A freight train's average on the map, slow curves in it, metres a second (as <see cref="RollingRoadLines"/>).</summary>
        const double TrainMetresPerSecond = 15.0;

        /// <summary>A track's and a road's length over the straight line between their ends.</summary>
        const double TrackDetour = 1.25, RoadDetour = 1.3;

        /// <summary>A lorry's average in town, kilometres an hour.</summary>
        const double LorryKmh = 40.0;

        /// <summary>Seconds a train is worked at one end, shunting in it: what it takes there when neither end is a bottleneck. An estimate.</summary>
        const int WorkSeconds = 20 * 60;

        const int SecondsPerDay = 86_400;

        /// <summary>
        /// Seconds of the movement clock from an order to the goods at the firm's door, or from the door out of the map: the
        /// wait for a train, one of which may just have left, its run and unloading, and the lorry, which a firm's own siding
        /// does without.
        /// </summary>
        public static int RailSeconds(in FreightRoute route, MapPoint firm)
        {
            double lorry = route.IsSiding ? 0.0 : Metres(route.Yard, firm) * RoadDetour / (LorryKmh / 3.6);
            if (route.WaySeconds > 0) return route.WaySeconds + (int)Math.Ceiling(lorry);
            double metres = Metres(route.Yard, route.Edge);
            // A trip to a sorting yard does not leave the map.
            int outside = route.Leg == WagonloadLeg.Trip ? 0 : OutsideLinks.OutsideSeconds(TransitMode.Freight, RailFreight.OutsideKm);
            int headway = RollingRoadLines.HeadwaySeconds(route.Trains, (float)metres, outside, 2 * WorkSeconds);
            return headway + (int)Math.Ceiling(metres * TrackDetour / TrainMetresPerSecond + WorkSeconds + lorry);
        }

        /// <summary>Wagons that stand before a sender's own at a sorting yard, on average. An estimate: half a short train.</summary>
        const int WagonsBefore = 10;

        /// <summary>
        /// The same by a sorting yard (#1364), without the lorry: the trip's train, the yard's, and the time the yard needs for the
        /// wagons before one's own.
        /// </summary>
        public static int ByYardSeconds(in FreightRoute trip, in FreightRoute through, int wagonsPerDay) =>
            RailSeconds(trip, trip.Yard) + RailSeconds(through, through.Yard) + WagonsBefore * SecondsPerDay / Math.Max(WagonsBefore, wagonsPerDay);

        /// <summary>The same in whole calendar days, the nearest: 0 where the calendar runs as slowly as the trains.</summary>
        public static int RailDays(in FreightRoute route, MapPoint firm, int pace) => Days(RailSeconds(route, firm), pace);

        /// <summary>Calendar days that pass in so many seconds of the movement clock, the nearest whole number.</summary>
        public static int Days(long seconds, int pace) =>
            (int)Math.Min(int.MaxValue, (Math.Max(0, seconds) * Math.Max(1, pace) + SecondsPerDay / 2) / SecondsPerDay);

        /// <summary>
        /// Seconds of the movement clock from an order to the goods at the firm's door by a cargo ship, where an hour of play is
        /// <paramref name="pace"/> calendar days: the wait for a ship, one of which may just have come in, its voyage in the map,
        /// coming alongside, and the lorry.
        /// </summary>
        public static int SeaSeconds(in SeaService service, MapPoint firm, int pace)
        {
            pace = Math.Max(1, pace);
            double alongside = (double)SeaFreight.BerthSeconds(0, 0, service.Port) / pace;
            // At a day an hour the limits on its way are left out: they are minutes of a day.
            int voyage = pace > 1 ? service.ReckonedSeconds : service.VoyageSeconds;
            double round = SeaFreight.RoundSecondsAt(voyage, pace);
            double lorry = Metres(service.Port.Gate, firm) * RoadDetour / (LorryKmh / 3.6);
            return (int)Math.Ceiling(round / Math.Max(1, service.Ships) + voyage + alongside + lorry);
        }

        static double Metres(MapPoint a, MapPoint b)
        {
            double dx = (double)a.X - b.X, dz = (double)a.Z - b.Z;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
