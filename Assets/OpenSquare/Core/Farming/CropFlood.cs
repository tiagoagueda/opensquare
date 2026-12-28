using System;

namespace OpenSquare.Core.Farming
{
    /// <summary>
    /// Crops under flood water (issue #1815), after "Crop Damages from
    /// Flooding" (USDA Natural Resources Conservation Service, Economics
    /// Technical Note 200-ECN-7, 2023, table 1): two to four days under water
    /// take 75 % or more of corn and wheat above 70 °F and half of them below;
    /// waterlogged ground alone takes a third. The game's own: the other crops
    /// lose as much as those two, dormant ones a quarter of the cool rate, and
    /// grass and clover, forage the note gives no loss for, a third of the rate. Whole
    /// numbers only, and nothing to save: the loss runs with the clock.
    /// </summary>
    public static class CropFlood
    {
        /// <summary>Water that starts to drown the roots, and water over the leaves of most crops, millimetres.</summary>
        public const int FromMm = 50, FullMm = 500;

        /// <summary>70 °F, and the cold below which crops hardly grow, tenths of a degree Celsius.</summary>
        public const int WarmDeci = 210, DormantDeci = 50;

        /// <summary>How hard water this deep is on a crop, thousandths of a full drowning: a third where the ground is only waterlogged, all of it once the leaves are under.</summary>
        public static int DepthPermille(long depthMm) =>
            depthMm < FromMm ? 0 : depthMm >= FullMm ? 1000 : (int)(330 + 670 * (depthMm - FromMm) / (FullMm - FromMm));

        /// <summary>Hours fully under water that take the whole crop.</summary>
        public static int HoursToLose(CropKind crop, int temperatureDeci)
        {
            int hours = temperatureDeci >= WarmDeci ? 128 : temperatureDeci >= DormantDeci ? 192 : 768;
            return crop == CropKind.Grass || crop == CropKind.Clover ? hours * 3 : hours;
        }

        /// <summary>
        /// Condition a field loses between two game times, thousandths, with
        /// <paramref name="drownedPermille"/> of a full drowning (<see cref="DepthPermille"/>,
        /// the mean over the field). Short steps add up to the same as long ones.
        /// </summary>
        public static int LossPermille(CropKind crop, int drownedPermille, int temperatureDeci, long fromMs, long toMs)
        {
            if (drownedPermille <= 0 || toMs <= fromMs) return 0;
            long whole = HoursToLose(crop, temperatureDeci) * 3_600_000L;
            long d = Math.Min(1000, drownedPermille);
            return (int)Math.Min(1000, Floor(toMs * d, whole) - Floor(fromMs * d, whole));
        }

        // Game times before 1970 are negative.
        static long Floor(long a, long b) => a >= 0 ? a / b : -((b - 1 - a) / b);
    }
}
