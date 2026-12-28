using System.Collections.Generic;
using OpenSquare.Core.Networks;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Which types a drawn pipe, cable or wire may be changed to in place
    /// (issue #435): a bigger or smaller main, another cable of the same
    /// voltage. The line keeps its ends, so the new type must join them as the
    /// old one did: the same utility, the same voltage for power and the same
    /// pressure for gas (<see cref="JoinKey"/>), overhead or buried as before,
    /// and a rising main stays a rising main. A power line may also change
    /// voltage (<see cref="MayChangeVoltage"/>): it then comes loose from what
    /// it joined at the old voltage, so a transformer joins it again. Unity-free.
    /// </summary>
    public static class LineTypeChanges
    {
        /// <summary>What a line's end joins by: power its voltage, gas its pressure tier; any size of the rest.</summary>
        public static ushort JoinKey(LineType type) =>
            type == null ? (ushort)0
            : type.Kind == UtilityKind.Gas ? GasPressure.NodeKey(GasPressure.TierOf(type))
            : type.Kind == UtilityKind.Power ? type.Rating
            : (ushort)0;

        /// <summary>Whether a line of <paramref name="from"/> may become <paramref name="to"/> where it lies.</summary>
        public static bool May(LineType from, LineType to) =>
            from != null && to != null && from.Id != to.Id &&
            from.Kind == to.Kind && from.Overhead == to.Overhead && from.RisingMain == to.RisingMain &&
            JoinKey(from) == JoinKey(to);

        /// <summary>
        /// Whether a power line of <paramref name="from"/> may become
        /// <paramref name="to"/>, of another voltage, where it lies: overhead
        /// or buried as before, and not a landmark's own run (checked by the
        /// caller). A direct-current cable changes neither to alternating
        /// current nor to another direct voltage: no transformer joins it
        /// again, and its converter stations are built for the one it has.
        /// </summary>
        public static bool MayChangeVoltage(LineType from, LineType to) =>
            from != null && to != null && from.Kind == UtilityKind.Power && to.Kind == UtilityKind.Power &&
            from.Rating != to.Rating && from.Overhead == to.Overhead && !from.DirectCurrent && !to.DirectCurrent && !from.RisingMain && !to.RisingMain;

        /// <summary>
        /// One type for each other voltage a line of <paramref name="current"/>
        /// may take, lowest voltage first: the first of <paramref name="candidates"/>
        /// (the catalogue's lines, in its order) at that voltage. Empty for a
        /// line that is not power.
        /// </summary>
        public static List<LineType> VoltageOptions(LineType current, IEnumerable<LineType> candidates)
        {
            var result = new List<LineType>();
            if (current == null || candidates == null) return result;
            foreach (LineType type in candidates)
            {
                if (!MayChangeVoltage(current, type) || result.Exists(t => t.Rating == type.Rating)) continue;
                result.Add(type);
            }

            result.Sort((x, y) => x.Rating.CompareTo(y.Rating));
            return result;
        }

        /// <summary>Whether changing <paramref name="from"/> to <paramref name="to"/> is a type change or a voltage change.</summary>
        public static bool MayBecome(LineType from, LineType to) => May(from, to) || MayChangeVoltage(from, to);

        /// <summary>
        /// The types of <paramref name="candidates"/> (a family's variants, in
        /// its order) a line of <paramref name="current"/> may become, without
        /// itself; empty when none.
        /// </summary>
        public static List<LineType> Options(LineType current, IEnumerable<LineType> candidates)
        {
            var result = new List<LineType>();
            if (current == null || candidates == null) return result;
            foreach (LineType type in candidates)
            {
                if (May(current, type) && !result.Contains(type)) result.Add(type);
            }

            return result;
        }
    }
}
