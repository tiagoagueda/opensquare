using System;
using OpenSquare.Core.Networks;

namespace OpenSquare.Core.Utilities
{
    /// <summary>How flood water harms a utility site, by what stands on it: each has its own figures (<see cref="FacilityFlood"/>).</summary>
    public enum FloodSite
    {
        /// <summary>Switchgear and electronics: substations, switching yards, exchanges, masts, gas stations.</summary>
        Substation,
        /// <summary>Power stations and heating plants.</summary>
        PowerPlant,
        /// <summary>Water and wastewater works with open tanks.</summary>
        OpenWorks,
        /// <summary>Water and sewage works under a roof: pumps, wells, intakes, desalination.</summary>
        ClosedWorks,
    }

    /// <summary>
    /// What flood water does to a power station, a substation or a waterworks
    /// (issue #1815), by the kind of site (<see cref="SiteOf"/>). From
    /// <see cref="StopMm"/> over its ground it stops, and a share of it is
    /// ruined, after FEMA's Hazus flood model: the Hazus-MH Flood Technical
    /// Manual 2.1 (tables 7.4, 7.5 and 7.9) has works other than open ones
    /// stop at 4 ft, with 7 % of a substation ruined there and 15 % at 10 ft,
    /// 10 % and 30 % of a power station, 15 % and 40 % of closed waterworks;
    /// between the two depths the game draws a straight line. Open works stop
    /// at 30 cm and lose what the Hazus Flood Model
    /// Technical Manual 5.1, figure 10-1, gives a wastewater works for each
    /// foot. As in that manual (section 10.4.1) damage grows no further above
    /// 10 ft. The game's own: the 30 cm (the manual has open
    /// works out of use from 3 cm, which any shallow flood reaches), which figures
    /// the sites without one in the manual take, and the days until a site runs again
    /// (<see cref="RestartMs"/>). The rest of the repair goes on and is paid
    /// through the shared disaster damage. Whole numbers only.
    /// </summary>
    public static class FacilityFlood
    {
        /// <summary>4 ft and 10 ft in millimetres.</summary>
        const int FourFeetMm = 1219, TenFeetMm = 3048;

        /// <summary>Water over its ground that stops open works, millimetres. The game's own: the Hazus model has them out of use from 0.1 ft.</summary>
        const int OpenWorksMm = 300;

        /// <summary>Share of open works ruined at 0 to 10 ft of water, a foot at a time, thousandths.</summary>
        static readonly int[] s_OpenWorks = { 0, 50, 80, 100, 170, 240, 300, 300, 300, 300, 400 };

        /// <summary>The figures a facility takes.</summary>
        public static FloodSite SiteOf(FacilityType type)
        {
            switch (type.Kind)
            {
                case UtilityKind.Power:
                    return type.Role == FacilityRole.Producer ? FloodSite.PowerPlant : FloodSite.Substation;
                case UtilityKind.Heating:
                    return FloodSite.PowerPlant;
                case UtilityKind.Water:
                case UtilityKind.Sewage:
                case UtilityKind.Storm:
                    // The settling tanks and clarifiers of treatment works stand open; so do those of the river works, an intake and its treatment in one.
                    return type.Role == FacilityRole.Treatment || type.Role == FacilityRole.WaterTreatment ||
                           (type.Role == FacilityRole.Producer && type.Output == OutputProfile.RiverFlow && !type.RawWater)
                        ? FloodSite.OpenWorks : FloodSite.ClosedWorks;
                default:
                    return FloodSite.Substation;
            }
        }

        /// <summary>Water over its ground that stops a site, millimetres.</summary>
        public static int StopMm(FloodSite site) => site == FloodSite.OpenWorks ? OpenWorksMm : FourFeetMm;

        const long MsPerDay = 24L * 3600 * 1000;

        /// <summary>
        /// Whether flood water harms a facility of this type. Not what is made to stand in
        /// water or has nothing that water spoils: outfalls, retention basins, water tanks and
        /// towers, pipes from outside the map, wind turbines, and hydropower stations, built for their river's floods.
        /// </summary>
        public static bool Harms(FacilityType type)
        {
            if (type == null) return false;
            switch (type.Role)
            {
                case FacilityRole.Consumer:   // charged as a building (UtilitySystem.FloodDamage)
                case FacilityRole.Outfall:
                case FacilityRole.Basin:
                case FacilityRole.Reservoir:
                    return false;
                case FacilityRole.OutsideConnection:
                    return type.Kind == UtilityKind.Power;
                default:
                    return type.Output != OutputProfile.Wind && !HydroPower.IsHydro(type);
            }
        }

        /// <summary>Share of a site ruined by water this deep over its ground, thousandths; 0 below <see cref="StopMm"/>.</summary>
        public static int DamagePermille(FloodSite site, long depthMm)
        {
            if (depthMm < StopMm(site)) return 0;
            depthMm = Math.Min(depthMm, TenFeetMm);
            if (site == FloodSite.OpenWorks)
            {
                int foot = (int)Math.Min(9, depthMm * 10 / TenFeetMm);
                long past = depthMm * 10 - (long)foot * TenFeetMm;   // tenths of a millimetre past that foot
                return (int)(s_OpenWorks[foot] + (s_OpenWorks[foot + 1] - s_OpenWorks[foot]) * past / TenFeetMm);
            }

            (int four, int ten) = site == FloodSite.PowerPlant ? (100, 300) : site == FloodSite.ClosedWorks ? (150, 400) : (70, 150);
            return (int)(four + (ten - four) * (depthMm - FourFeetMm) / (TenFeetMm - FourFeetMm));
        }

        /// <summary>From when the water has gone until it runs again (dried, cleaned, tested), by the deepest water: 3 days and one more for each hundredth ruined.</summary>
        public static long RestartMs(int damagePermille) => (3 + Math.Max(0, damagePermille) / 10) * MsPerDay;

        /// <summary>
        /// One step of a flood at a facility. True when the water rose above what it was damaged by before: raise its damage to
        /// <see cref="FloodDamageRecord.DamagePermille"/>. <paramref name="stopped"/>: whether it is out of use now; the record is
        /// back to default once it is not.
        /// </summary>
        public static bool Step(ref FloodDamageRecord r, FloodSite site, long depthMm, long nowMs, out bool stopped)
        {
            r.Wet = depthMm >= StopMm(site);
            bool deeper = r.Wet && depthMm > r.ChargedDepthMm;
            if (deeper)
            {
                r.ChargedDepthMm = (int)Math.Min(int.MaxValue, depthMm);
                r.DamagePermille = DamagePermille(site, depthMm);
            }

            if (r.Wet) r.RepairUntilMs = nowMs + RestartMs(r.DamagePermille);
            stopped = FloodDamage.Repairing(r, nowMs);
            if (!stopped) r = default;
            return deeper;
        }
    }
}
