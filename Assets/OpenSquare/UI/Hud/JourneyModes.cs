using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.UI
{
    /// <summary>The picture and the words of each way of making a trip, for the journey planner's card and the console (issue #717).</summary>
    public static class JourneyModes
    {
        /// <summary>The glyph of a way (Core pictures).</summary>
        public static string Glyph(TripMode mode) => mode switch
        {
            TripMode.Walk => "footprints",
            TripMode.Bike => "bike",
            TripMode.SharedBike => "bike",
            TripMode.Taxi => "car-taxi-front",
            TripMode.PublicTransport => "bus",
            TripMode.ParkAndRide => "square-parking",
            TripMode.BikeAndRide => "bike",
            TripMode.RideHail => "phone",
            TripMode.CarShare => "key-round",
            _ => "car",
        };

        /// <summary>What the way is called, translated.</summary>
        public static string Name(TripMode mode)
        {
            switch (mode)
            {
                case TripMode.Walk:
                    // TRANSLATORS: A way of making a trip in the journey planner: on foot
                    return Translations.T("On foot");
                case TripMode.Bike:
                    // TRANSLATORS: A way of making a trip in the journey planner: on the traveller's own bicycle
                    return Translations.T("Own bike");
                case TripMode.SharedBike:
                    // TRANSLATORS: A way of making a trip in the journey planner: a rented bicycle or electric scooter from a sharing station
                    return Translations.T("Shared bike or scooter");
                case TripMode.Taxi:
                    // TRANSLATORS: A way of making a trip in the journey planner: a taxi hailed at a rank
                    return Translations.T("Taxi");
                case TripMode.PublicTransport:
                    // TRANSLATORS: A way of making a trip in the journey planner: buses, trams, trains and so on
                    return Translations.T("Public transport");
                case TripMode.ParkAndRide:
                    // TRANSLATORS: A way of making a trip in the journey planner: drive to a car park at a station, then public transport
                    return Translations.T("Park and ride");
                case TripMode.BikeAndRide:
                    // TRANSLATORS: A way of making a trip in the journey planner: cycle to a station, then public transport
                    return Translations.T("Bike and ride");
                case TripMode.RideHail:
                    // TRANSLATORS: A way of making a trip in the journey planner: a car with a driver, or a robotaxi, booked in an app
                    return Translations.T("Ride booked by app");
                case TripMode.CarShare:
                    // TRANSLATORS: A way of making a trip in the journey planner: a car rented by the minute and driven oneself
                    return Translations.T("Shared car");
                default:
                    // TRANSLATORS: A way of making a trip in the journey planner: the traveller's own car
                    return Translations.T("Own car");
            }
        }

        /// <summary>Why a way is not to be had, translated; empty when it is.</summary>
        public static string Why(JourneyRefusal refusal) => refusal switch
        {
            JourneyRefusal.TooFar => Translations.T("Too far for this way."),
            JourneyRefusal.NoBike => Translations.T("This traveller has no bike."),
            JourneyRefusal.NoCar => Translations.T("This traveller has no car."),
            JourneyRefusal.NoRoute => Translations.T("No way through the streets."),
            JourneyRefusal.NoLine => Translations.T("No line running now makes this trip shorter than walking it."),
            JourneyRefusal.NoneNear => Translations.T("None to be had near the start now."),
            JourneyRefusal.NoSite => Translations.T("No car park with room at a station on the way."),
            JourneyRefusal.NoTraffic => Translations.T("This game has no traffic."),
            _ => string.Empty,
        };

        /// <summary>Whole minutes, one at least.</summary>
        public static int Minutes(float seconds) => System.Math.Max(1, (int)System.Math.Round(seconds / 60f));
    }
}
