using System;

namespace OpenSquare.Core.Rules
{
    /// <summary>
    /// The <c>tool.bridge</c> feature (#652): a scenario can keep bridges over
    /// water locked, as the island does until an optional objective opens
    /// them. A road or track whose line passes over water needs a span there,
    /// so while the feature is locked such a line is refused, before the click
    /// in the road tool and again by the command. Bridges over dry ground (a
    /// valley, another road) and tunnels are not spans over water and stay
    /// open.
    /// </summary>
    public static class BridgeLock
    {
        /// <summary>Metres between the points tested along a line: under the narrowest river a map draws.</summary>
        public const double Step = 4.0;

        /// <summary>
        /// Whether a line of <paramref name="length"/> metres passes over water
        /// anywhere: <paramref name="pointAt"/> gives the point (x, z) at a
        /// share from 0 to 1 along it, <paramref name="isWater"/> whether
        /// water stands there. Both ends are tested; a line of no length is
        /// tested at its start only.
        /// </summary>
        public static bool CrossesWater(Func<double, (double X, double Z)> pointAt, double length, Func<double, double, bool> isWater)
        {
            if (pointAt == null || isWater == null)
            {
                return false;
            }

            int steps = double.IsNaN(length) || length <= 0 ? 0 : (int)Math.Min(100_000, Math.Ceiling(length / Step));
            for (int i = 0; i <= steps; i++)
            {
                (double x, double z) = pointAt(steps == 0 ? 0 : i / (double)steps);
                if (isWater(x, z))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
