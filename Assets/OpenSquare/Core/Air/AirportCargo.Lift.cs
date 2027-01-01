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

            // The runways' room beside the passenger flights, movements over the airside's hours.
            double room = Math.Max(0, c.RunwayMovementsPerHour - c.MovementsPerHour) * r.Cargo.AirsideHours;
            foreach (AirportPart s in airport.Plan.Stands())
            {
                if (!IsFreighterStand(s) || !OpenOn(s, airport.Today) || !(airport.Layout.Ground?.Opens(s, r) ?? true)) continue;
                int movements = (int)Math.Min(2 * Math.Floor(FreighterTurnsPerDay(s.Letter, r)), Math.Max(0, Math.Floor(room - lift.FreighterMovementsPerDay)));
                lift.FreighterMovementsPerDay += movements;
                lift.FreighterKgPerDay += (long)Math.Round(movements * (s.Letter >= CodeLetter.D ? r.Cargo.FreighterTWide : r.Cargo.FreighterTNarrow) * 1_000);
            }

            return lift;
        }

        /// <summary>Whether a freighter's turn follows its goods: once a cargo shed or a freighter stand has opened. Before, no goods are counted there and its turn is the usual one.</summary>
        public static bool WorksFreighters(AirportPlan plan) => plan != null && (plan.Cargo.ShedOpened || plan.Cargo.FreighterStandOpened);

        /// <summary>The freighter stands of an airport that work now.</summary>
        public static int WorkingFreighterStands(Airport airport)
        {
            if (airport?.Plan == null) return 0;
            int n = 0;
            foreach (AirportPart s in airport.Plan.Stands()) n += IsFreighterStand(s) && StandWorks(airport, s) ? 1 : 0;
            return n;
        }

        /// <summary>What the sheds pass over their front in an hour of the airside's day, tonnes: 0 when none works, and nothing holds the freighters back.</summary>
        public static double AirsideTonnesPerHour(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            return CapacityOf(plan, day, AirCargoCapacity.Unknown, r).AirsideKgPerDay / 1_000.0 / Math.Max(1, r.Cargo.AirsideHours);
        }

        /// <summary>
        /// The share of its freighters' movements an airport flies, 0 to 1, for the noise they are expected to make: the last whole
        /// day's goods that flew over what its freighters could carry. A day without goods brings no freighter. It changes with every
        /// day, so the contours hear the one kept with the movement logs (<see cref="AirTraffic.AirfieldState.FreightFlown"/>).
        /// </summary>
        public static double ShareFlown(Airfield f)
        {
            if (f == null || f.FreighterKgPerDay <= 0 || f.Id <= 0 || f.Id > int.MaxValue) return 0;
            return Math.Max(0, Math.Min(1, (AirFreight.Current.UseOf((int)f.Id)?.FlownKgPerDay ?? 0) / (double)f.FreighterKgPerDay));
        }
    }
}
