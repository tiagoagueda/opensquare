using System;
using OpenSquare.Core.People;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The fares of one car-shuttle line (issue #1414, docs/TRANSIT.md "Car shuttles"): cents a vehicle, its people
    /// included, for cars, coaches and lorries, on ordinary days and in the peak season (<see cref="IsPeak"/>). Set by
    /// whoever runs the line; a line without its own takes the ruleset's (<see cref="From"/>), the same all year.
    /// </summary>
    public readonly struct ShuttleFares : IEquatable<ShuttleFares>
    {
        /// <summary>The highest fare that may be set, cents: a million of the ruleset's currency.</summary>
        public const long MaxCents = 100_000_000;

        /// <summary>Leisure travel from which a day is in the peak season, thousandths of an average day's (<see cref="TourismSeason.LeisurePermille"/>).</summary>
        public const int PeakPermille = 1200;

        public readonly long Car, Coach, Lorry;
        public readonly long PeakCar, PeakCoach, PeakLorry;

        public ShuttleFares(long car, long coach, long lorry, long peakCar, long peakCoach, long peakLorry)
        {
            Car = car;
            Coach = coach;
            Lorry = lorry;
            PeakCar = peakCar;
            PeakCoach = peakCoach;
            PeakLorry = peakLorry;
        }

        /// <summary>The ruleset's fares, the same in the peak season.</summary>
        public static ShuttleFares From(ShuttleRules rules)
        {
            rules ??= ShuttleRules.Default;
            long car = Bounded(rules.CarFareCents), coach = Bounded(rules.CoachFareCents), lorry = Bounded(rules.LorryFareCents);
            return new ShuttleFares(car, coach, lorry, car, coach, lorry);
        }

        static long Bounded(long cents) => Math.Max(0, Math.Min(MaxCents, cents));

        /// <summary>The fare of a kind of vehicle; 0 for none.</summary>
        public long FareOf(ShuttleVehicle kind, bool peak) => kind switch
        {
            ShuttleVehicle.Car => peak ? PeakCar : Car,
            ShuttleVehicle.Coach => peak ? PeakCoach : Coach,
            ShuttleVehicle.Lorry => peak ? PeakLorry : Lorry,
            _ => 0,
        };

        /// <summary>These with one of them changed, kept between 0 and <see cref="MaxCents"/>.</summary>
        public ShuttleFares With(ShuttleVehicle kind, bool peak, long cents)
        {
            cents = Bounded(cents);
            return new ShuttleFares(
                kind == ShuttleVehicle.Car && !peak ? cents : Car,
                kind == ShuttleVehicle.Coach && !peak ? cents : Coach,
                kind == ShuttleVehicle.Lorry && !peak ? cents : Lorry,
                kind == ShuttleVehicle.Car && peak ? cents : PeakCar,
                kind == ShuttleVehicle.Coach && peak ? cents : PeakCoach,
                kind == ShuttleVehicle.Lorry && peak ? cents : PeakLorry);
        }

        /// <summary>Whether every fare is from 0 to <see cref="MaxCents"/>.</summary>
        public bool IsValid => InBounds(Car) && InBounds(Coach) && InBounds(Lorry) && InBounds(PeakCar) && InBounds(PeakCoach) && InBounds(PeakLorry);

        static bool InBounds(long cents) => cents >= 0 && cents <= MaxCents;

        /// <summary>
        /// Whether a day is in the peak season: leisure travel, by the map's climate and hemisphere, the school holidays and
        /// the festivals, is at least <see cref="PeakPermille"/>. In temperate places that is usually the summer and
        /// Easter school holidays and the new year; anywhere it follows that place's own seasons.
        /// </summary>
        public static bool IsPeak(int day, Climate climate, bool southern, bool schoolHoliday) =>
            TourismSeason.LeisurePermille(day, climate, southern, schoolHoliday, 0) >= PeakPermille;

        public bool Equals(ShuttleFares o) =>
            Car == o.Car && Coach == o.Coach && Lorry == o.Lorry && PeakCar == o.PeakCar && PeakCoach == o.PeakCoach && PeakLorry == o.PeakLorry;

        public override bool Equals(object obj) => obj is ShuttleFares o && Equals(o);

        public override int GetHashCode() => (Car, Coach, Lorry, PeakCar, PeakCoach, PeakLorry).GetHashCode();
    }
}
