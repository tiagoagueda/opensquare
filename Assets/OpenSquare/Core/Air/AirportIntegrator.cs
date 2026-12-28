using System;

namespace OpenSquare.Core.Air
{
    /// <summary>What an airport misses for an express firm to move into its sort hub (<see cref="AirportIntegrator.MissingFor"/>).</summary>
    [Flags]
    public enum IntegratorNeed : byte
    {
        None = 0,

        /// <summary>A sort hub that lacks nothing else.</summary>
        Hub = 1,

        /// <summary>An open freighter stand.</summary>
        FreighterStand = 2,

        /// <summary>A lit windsock, and a tower or an information unit that works at night.</summary>
        NightControl = 4,

        /// <summary>A night without a curfew for its flights.</summary>
        NightFlights = 8,

        /// <summary>The airport is shut.</summary>
        Airport = 16,
    }

    /// <summary>
    /// The express firm of an airport's sort hub (issue #1421, decision AK2;
    /// docs/AVIATION.md "Air cargo"): it moves in once a hub is ready for it, a
    /// freighter stand is open and the airport may fly the whole night wave, brings
    /// its own staff (<see cref="AirportCargo.IdlePosts"/>), pays rent
    /// (<see cref="AirCargoCharges.RentCentsPerYear"/>), and leaves after
    /// <see cref="AirCargoRules.IntegratorLeaveDays"/> days without one of the
    /// three. What it does follows from the airport as it is and the day alone.
    /// </summary>
    public static class AirportIntegrator
    {
        /// <summary>The night wave's hours: from 23:00 up to 04:00.</summary>
        public const int WaveFromH = 23, WaveToH = 4, WaveHours = 5;

        /// <summary>Whether an hour of the day is one of the night wave's.</summary>
        public static bool InWave(int hour) => NoiseRules.InHours(hour, WaveFromH, WaveToH);

        /// <summary>Whether a curfew (null: none) lets a night wave fly in all its hours.</summary>
        public static bool NightAllowed(AirportCurfew curfew)
        {
            if (curfew == null) return true;
            for (int h = 0; h < 24; h++)
            {
                if (InWave(h) && !curfew.Allows(h, MovementClass.NightWave)) return false;
            }

            return true;
        }

        /// <summary>The sort hub that lacks nothing but its integrator, the largest, or null.</summary>
        public static AirportPart HubOf(Airport airport)
        {
            if (airport?.Plan == null) return null;
            AirportPart best = null;
            foreach (AirportPart p in airport.Plan.Of(AirportPartKind.SortHub))
            {
                if ((AirportCargo.LacksOf(airport.Plan, p, airport.Today) & ~CargoLack.Integrator) != CargoLack.None) continue;
                if (best == null || AirportCargo.HubSizeOf(p) > AirportCargo.HubSizeOf(best)) best = p;
            }

            return best;
        }

        /// <summary>Whether an airport has what an integrator asks for: a sort hub, a freighter stand, and the right (<paramref name="nightAllowed"/>) and the lights and controllers to work at night.</summary>
        public static bool Suits(Airport airport, bool nightAllowed) => MissingFor(airport, nightAllowed) == IntegratorNeed.None;

        /// <summary>Everything an integrator misses at an airport, for its card and the console.</summary>
        public static IntegratorNeed MissingFor(Airport airport, bool nightAllowed)
        {
            if (airport?.Plan == null || !airport.IsOpenOn(airport.Today)) return IntegratorNeed.Airport;
            IntegratorNeed need = IntegratorNeed.None;
            if (HubOf(airport) == null) need |= IntegratorNeed.Hub;
            if (AirportCargo.WorkingFreighterStands(airport) == 0) need |= IntegratorNeed.FreighterStand;
            if (!AtcStatus.Of(airport.Plan, airport.Today).Night) need |= IntegratorNeed.NightControl;
            if (!nightAllowed) need |= IntegratorNeed.NightFlights;
            return need;
        }

        /// <summary>Lets an integrator in, notes since when it lacks something, or lets it go, as the airport is today. Whether anything of it changed.</summary>
        public static bool Step(Airport airport, bool nightAllowed, AerodromeRules rules = null)
        {
            if (airport?.Plan == null || airport.Today == long.MinValue) return false;
            AirIntegrator was = airport.Plan.Cargo.Integrator, now = was;
            bool suits = Suits(airport, nightAllowed);
            long day = airport.Today;
            if (!was.IsIn)
            {
                if (!suits) return false;
                now = new AirIntegrator { Firm = Math.Max(1, airport.Number), SinceDay = day, LacksSinceDay = long.MinValue };
            }
            else if (suits)
            {
                now.LacksSinceDay = long.MinValue;
            }
            else if (was.LacksSinceDay == long.MinValue)
            {
                now.LacksSinceDay = day;
            }
            else if (day - was.LacksSinceDay >= (rules ?? AerodromeRules.Current).Cargo.IntegratorLeaveDays)
            {
                now = AirIntegrator.None;
            }

            if (now.Firm == was.Firm && now.SinceDay == was.SinceDay && now.LacksSinceDay == was.LacksSinceDay) return false;
            airport.Plan.Cargo.Integrator = now;
            return true;
        }

        /// <summary>
        /// The freighters of its night wave, landings a night (each takes off again): what carries the night's share
        /// (<see cref="AirCargoRules.MovementsShareNight"/>) of all its hubs sort, half in and half out, and no more
        /// than there are freighter stands. None without an integrator, or while it lacks something.
        /// </summary>
        public static int WaveLandings(Airport airport, AerodromeRules rules = null)
        {
            AirportPlan plan = airport?.Plan;
            if (plan == null || !plan.Cargo.Integrator.IsIn || plan.Cargo.Integrator.LacksSinceDay != long.MinValue) return 0;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double kg = 0;
            foreach (AirportPart p in plan.Of(AirportPartKind.SortHub))
            {
                if (AirportCargo.LacksOf(plan, p, airport.Today) == CargoLack.None) kg += r.Cargo.HubParcels(AirportCargo.HubSizeOf(p)) * r.Cargo.SortHoursPerDay * r.Cargo.KgPerParcel;
            }

            int stands = 0;
            double payloadKg = r.Cargo.FreighterTNarrow * 1_000;
            foreach (AirportPart s in plan.Stands())
            {
                if (!AirportCargo.IsFreighterStand(s) || !AirportCargo.StandWorks(airport, s)) continue;
                stands++;
                if (s.Letter >= CodeLetter.D) payloadKg = r.Cargo.FreighterTWide * 1_000;
            }

            return kg <= 0 ? 0 : Math.Min(stands, (int)Math.Ceiling(kg * r.Cargo.MovementsShareNight / (2 * payloadKg) - 1e-9));
        }
    }
}
