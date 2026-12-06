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
    /// and a rising main stays a rising main. Changing voltage needs
    /// transformers, so it is not a change of type. Unity-free.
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
