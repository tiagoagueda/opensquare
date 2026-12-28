using System;
using OpenSquare.Core.Networks;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// What flood water does to a power station, a substation or a waterworks
    /// (issue #1815). From <see cref="StopMm"/> over its ground it stops: its
    /// switchgear and motors are under water. The damage follows FEMA's HAZUS
    /// flood model for substations as quoted in "Fragility Modeling of Power
    /// Grid Infrastructure for Addressing Climate Change Risks and Adaptation"
    /// (arXiv 2504.20056, 2025): about 7 % of the equipment at 1.2 m, 15 % at
    /// 3 m; the game uses it for the other works too, and goes straight on
    /// above. It runs again some days after the water has gone
    /// (<see cref="RestartMs"/>: a game figure); the rest of the repair goes on
    /// and is paid through the shared disaster damage. Whole numbers only.
    /// </summary>
    public static class FacilityFlood
    {
        /// <summary>Water over its ground that stops it, millimetres.</summary>
        public const int StopMm = 1200;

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

        /// <summary>Share of it ruined by water this deep over its ground, thousandths; 0 below <see cref="StopMm"/>.</summary>
        public static int DamagePermille(long depthMm) =>
            depthMm < StopMm ? 0 : (int)Math.Min(1000, 70 + (depthMm - StopMm) * 80 / 1800);

        /// <summary>From when the water has gone until it runs again (dried, cleaned, tested), by the deepest water: 3 days and one more for each hundredth ruined.</summary>
        public static long RestartMs(int damagePermille) => (3 + Math.Max(0, damagePermille) / 10) * MsPerDay;

        /// <summary>
        /// One step of a flood at a facility. True when the water rose above what it was damaged by before: raise its damage to
        /// <see cref="FloodDamageRecord.DamagePermille"/>. <paramref name="stopped"/>: whether it is out of use now; the record is
        /// back to default once it is not.
        /// </summary>
        public static bool Step(ref FloodDamageRecord r, long depthMm, long nowMs, out bool stopped)
        {
            r.Wet = depthMm >= StopMm;
            bool deeper = r.Wet && depthMm > r.ChargedDepthMm;
            if (deeper)
            {
                r.ChargedDepthMm = (int)Math.Min(int.MaxValue, depthMm);
                r.DamagePermille = DamagePermille(depthMm);
            }

            if (r.Wet) r.RepairUntilMs = nowMs + RestartMs(r.DamagePermille);
            stopped = FloodDamage.Repairing(r, nowMs);
            if (!stopped) r = default;
            return deeper;
        }
    }
}
