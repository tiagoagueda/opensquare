using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>Why a way of making a trip is not to be had.</summary>
    public enum JourneyRefusal : byte
    {
        None,

        /// <summary>Further than people walk or cycle.</summary>
        TooFar,

        /// <summary>The traveller has no bike.</summary>
        NoBike,

        /// <summary>The traveller has no car.</summary>
        NoCar,

        /// <summary>There are streets, but no way along them.</summary>
        NoRoute,

        /// <summary>No line, or no journey on the lines running now.</summary>
        NoLine,

        /// <summary>No taxi, shared vehicle or ride to be had near here now.</summary>
        NoneNear,

        /// <summary>No park-and-ride site with room on the way.</summary>
        NoSite,

        /// <summary>The game has no traffic (a cheat): nobody drives or is driven.</summary>
        NoTraffic,
    }

    /// <summary>One way of making a trip, as the journey planner shows it (issue #717).</summary>
    public struct JourneyRow
    {
        public TripMode Mode;
        public bool Available;
        public JourneyRefusal Refusal;

        /// <summary>Door to door, seconds; 0 when not available.</summary>
        public float Seconds;

        /// <summary>What the traveller pays, cents: fares, fuel, tolls, parking.</summary>
        public long Cents;

        /// <summary>The share of residents who would choose it, 0 to 1.</summary>
        public float Share;
    }

    /// <summary>
    /// The journey planner's rows (issue #717; docs/TRANSIT.md, "Journey
    /// planner"): each way of making a trip with its door-to-door time, its
    /// money and the share of residents who would choose it, from the very
    /// <see cref="TripOptions"/> and <see cref="ModeChoiceResult"/> residents
    /// choose by. Always the same order; the ways residents seldom have
    /// (a ride booked by app, a shared car, bike-and-ride) only when they are
    /// to be had.
    /// </summary>
    public static class JourneyRows
    {
        /// <param name="noTraffic">The no-traffic cheat is why there is no car, taxi or ride in the options.</param>
        /// <param name="parkAndRideSeconds">Door-to-door seconds of the park-and-ride trip in the options, and what it costs in all, cents; the same for bike-and-ride.</param>
        public static List<JourneyRow> Of(in TripOptions o, ModeChoiceParams p, in ModeChoiceResult choice,
            float parkAndRideSeconds = 0f, long parkAndRideCents = 0L, float bikeAndRideSeconds = 0f, long bikeAndRideCents = 0L, bool noTraffic = false)
        {
            var rows = new List<JourneyRow>(10);
            float drive = o.CarSeconds > 0f ? o.CarSeconds : ModeChoice.EstimateCarSeconds(o.Metres);

            // With nothing else to be had people walk however far it is, as ModeChoice.Choose has it.
            Add(rows, TripMode.Walk, o.Metres <= p.MaxWalkMetres || choice.PWalk > 0f ? JourneyRefusal.None : JourneyRefusal.TooFar,
                JourneyPlanner.WalkSeconds(o.Metres), 0L, choice);
            Add(rows, TripMode.Bike, o.NoOwnBike ? JourneyRefusal.NoBike : o.Metres > p.MaxBikeMetres ? JourneyRefusal.TooFar : o.NoBikeRoute ? JourneyRefusal.NoRoute : JourneyRefusal.None,
                o.BikeSeconds > 0f ? o.BikeSeconds : ModeChoice.BikeMinutes(o.Metres, p) * 60f, 0L, choice);
            Add(rows, TripMode.SharedBike, o.Metres > p.MaxBikeMetres ? JourneyRefusal.TooFar : o.SharedAvailable ? JourneyRefusal.None : JourneyRefusal.NoneNear,
                JourneyPlanner.WalkSeconds(o.SharedWalkMetres) + o.SharedRideSeconds, o.SharedFareCents, choice);
            Add(rows, TripMode.Car, o.CarAvailable ? JourneyRefusal.None : noTraffic ? JourneyRefusal.NoTraffic : JourneyRefusal.NoCar,
                drive + p.CarParkMinutes * 60f * (o.CarParkFactor > 0f ? o.CarParkFactor : 1f), (long)Math.Round(ModeChoice.CarCents(o, p)), choice);
            Add(rows, TripMode.Taxi, o.TaxiAvailable ? JourneyRefusal.None : noTraffic ? JourneyRefusal.NoTraffic : JourneyRefusal.NoneNear, o.TaxiWaitSeconds + drive, o.TaxiFareCents, choice);
            Add(rows, TripMode.PublicTransport, o.Transit != null ? JourneyRefusal.None : JourneyRefusal.NoLine, o.Transit?.TotalSeconds ?? 0f, o.FareCents, choice);
            Add(rows, TripMode.ParkAndRide, !o.CarAvailable ? noTraffic ? JourneyRefusal.NoTraffic : JourneyRefusal.NoCar : o.ParkAndRideAvailable ? JourneyRefusal.None : JourneyRefusal.NoSite,
                parkAndRideSeconds, parkAndRideCents, choice);
            if (o.BikeAndRideAvailable && !o.NoOwnBike) Add(rows, TripMode.BikeAndRide, JourneyRefusal.None, bikeAndRideSeconds, bikeAndRideCents, choice);
            if (o.RideHailAvailable) Add(rows, TripMode.RideHail, JourneyRefusal.None, o.RideHailWaitSeconds + drive, o.RideHailFareCents, choice);
            if (o.CarShareAvailable) Add(rows, TripMode.CarShare, JourneyRefusal.None, JourneyPlanner.WalkSeconds(o.CarShareWalkMetres) + drive, o.CarShareFareCents, choice);
            return rows;
        }

        /// <summary>The longest time among the ways to be had, seconds: what a full bar stands for (0 with none).</summary>
        public static float LongestSeconds(IReadOnlyList<JourneyRow> rows)
        {
            float longest = 0f;
            for (int i = 0; i < (rows?.Count ?? 0); i++)
            {
                if (rows[i].Available) longest = Math.Max(longest, rows[i].Seconds);
            }

            return longest;
        }

        static void Add(List<JourneyRow> rows, TripMode mode, JourneyRefusal refusal, float seconds, long cents, in ModeChoiceResult choice)
        {
            bool ok = refusal == JourneyRefusal.None;
            rows.Add(new JourneyRow
            {
                Mode = mode,
                Available = ok,
                Refusal = refusal,
                Seconds = ok ? seconds : 0f,
                Cents = ok ? cents : 0L,
                Share = ok ? choice.Probability(mode) : 0f,
            });
        }
    }
}
