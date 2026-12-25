using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What an airport's flights can carry (issue #1421): the lift in the capacity
    /// of its sheds, and what one plane's hold takes. An estimate from the parts
    /// and the airport's usual movements, not a count of planes flown, so it does
    /// not jump from day to day.
    /// </summary>
    public static partial class AirportCargo
    {
        /// <summary>The seats of the single-aisle whose hold <see cref="AirCargoRules.BellyTNarrow"/> is; a smaller plane carries its share.</summary>
        public const int NarrowSeats = 180;

        /// <summary>What a plane's hold takes besides the bags, kilograms: a freighter's payload, a twin-aisle's or single-aisle's belly; nothing for a light aircraft.</summary>
        public static long HoldKg(AircraftDesign d, AerodromeRules rules = null)
        {
            if (d == null) return 0;
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            bool wide = d.Letter >= CodeLetter.D;
            if (d.Freighter) return (long)Math.Round((d.CargoTonnes > 0 ? d.CargoTonnes : wide ? r.FreighterTWide : r.FreighterTNarrow) * 1_000);
            if (d.Seats < 20) return 0;
            return (long)Math.Round(wide ? r.BellyTWide * 1_000 : r.BellyTNarrow * 1_000 * Math.Min(1.0, d.Seats / (double)NarrowSeats));
        }

        /// <summary>A freighter's turns a day on one stand.</summary>
        public static double FreighterTurnsPerDay(CodeLetter letter, AerodromeRules rules = null)
        {
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            return r.AirsideHours * 60 / (letter >= CodeLetter.D ? r.FreighterTurnMinWide : r.FreighterTurnMinNarrow);
        }

        /// <summary>
        /// What an airport's flights lift in a day, both ways: the holds of the
        /// movements its parts allow (<see cref="AirportReview.Capacity"/>, over
        /// <see cref="Airports.BusyHoursPerDay"/>) and the turns of its open
        /// freighter stands. Freighters on passenger stands (decision T13) add
        /// nothing: they take the turns of passenger planes.
        /// </summary>
        public static AirLift LiftOf(Airport airport, AerodromeRules rules = null)
        {
            var lift = new AirLift();
            if (airport?.Plan == null || airport.Layout == null) return lift;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportCapacity c = airport.Capacity;
            foreach (AircraftCategory a in Airports.Aircraft)
            {
                if (a.Class != c.Aircraft || c.MovementsPerHour <= 0) continue;
                lift.PassengerMovementsPerDay = c.MovementsPerHour * Airports.BusyHoursPerDay;
                lift.BellyKgPerDay = lift.PassengerMovementsPerDay * HoldKg(AircraftDesign.Of(a), r);
                break;
            }

            foreach (AirportPart s in airport.Plan.Stands())
            {
                if (!IsFreighterStand(s) || !OpenOn(s, airport.Today) || !(airport.Layout.Ground?.Opens(s, r) ?? true)) continue;
                int movements = 2 * (int)Math.Floor(FreighterTurnsPerDay(s.Letter, r));
                lift.FreighterMovementsPerDay += movements;
                lift.FreighterKgPerDay += (long)Math.Round(movements * (s.Letter >= CodeLetter.D ? r.Cargo.FreighterTWide : r.Cargo.FreighterTNarrow) * 1_000);
            }

            return lift;
        }
    }
}
