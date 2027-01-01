using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Jet fuel by rail (issue #1421, decision AF4; docs/AVIATION.md "Fuel"): a
    /// tank rack of a freight terminal (#1363) within <see cref="AirCargoRules.RailFuelRackM"/>
    /// of an open fuel farm, or else a siding laid to the farm itself. Both
    /// must be joined to a line that leaves the map: the tank trains come from outside.
    /// </summary>
    public sealed partial class FuelMap
    {
        /// <summary>The working tank racks for oil, in the terminals' and the places' order: each gives what it unloads a day, to whichever airports are near it.</summary>
        public readonly List<FuelSource> RailRacks = new List<FuelSource>();

        /// <summary>Where a siding comes to a fuel farm (<see cref="IsSiding"/>), and what one rack there unloads a day: used by a farm with no tank rack near it.</summary>
        public readonly List<FuelSource> RailSidings = new List<FuelSource>();

        /// <summary>
        /// Whether a track was laid to a farm: it enters the farm's ground (<paramref name="nearestM"/> 0), or it ends within the joining
        /// distance (<paramref name="endM"/>: from its dead end, infinite when it has none). A line that only passes brings nothing.
        /// </summary>
        public static bool IsSiding(double nearestM, double endM, double joinM) => nearestM <= 0 || endM <= joinM;

        static bool NearFarm(AirportPlan plan, FuelSource s, long day, double withinM)
        {
            foreach (AirportPart farm in AirportFuel.OpenFarms(plan, day))
            {
                if (AirportFuel.DistanceToFarm(farm, (s.At.X, s.At.Z)) <= withinM) return true;
            }

            return false;
        }

        /// <summary>What the railway brings a plan's farms on a day, litres: what the racks near them have left, or one siding's.</summary>
        long RailL(AirportPlan plan, long day, AerodromeRules r)
        {
            long racks = 0, siding = 0;
            foreach (FuelSource s in RailRacks)
            {
                if (NearFarm(plan, s, day, r.Cargo.RailFuelRackM)) racks += s.LeftL(day);
            }

            if (racks > 0) return racks;
            foreach (FuelSource s in RailSidings)
            {
                if (NearFarm(plan, s, day, r.FuelJoinM)) siding = Math.Max(siding, s.LeftL(day));
            }

            return siding;
        }

        /// <summary>Books the litres that came to a plan by rail on <paramref name="day"/> on the racks near its farms, one after the other, so two airports do not get the same train.</summary>
        public void CarryRail(AirportPlan plan, long litres, long day, AerodromeRules rules = null)
        {
            if (plan == null) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            foreach (FuelSource s in RailRacks)
            {
                if (litres <= 0) return;
                if (!NearFarm(plan, s, day, r.Cargo.RailFuelRackM)) continue;
                long gives = Math.Min(litres, s.LeftL(day));
                s.Give(gives, day);
                litres -= gives;
            }
        }

        /// <summary>The litres a tank rack unloads a day: its positions, m³ an hour each, over the hours its terminal is open.</summary>
        public static long RackLitresPerDay(int positions, double m3PerHour, double hoursPerDay) =>
            (long)Math.Round(Math.Max(0, positions) * Math.Max(0, m3PerHour) * Math.Max(0, Math.Min(24, hoursPerDay)) * AirportFuel.LitresPerM3);
    }
}
