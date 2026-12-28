using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>One of the levels a new road's end could take at a place (#1765): a road or junction there, or none yet.</summary>
    public struct RoadLevel
    {
        /// <summary>World Y of the level.</summary>
        public float Height;

        /// <summary>Where the end would be, on the map.</summary>
        public float X, Z;

        /// <summary>A road or junction is joined there; false for a new end at the height the tool is set to.</summary>
        public bool Joins;

        /// <summary>A road that ends there, which anything drawn to it carries on, whatever the tool's height.</summary>
        public bool RoadEnds;
    }

    /// <summary>
    /// Which level a new road's end takes where roads lie over each other (#1765): the one at the height it is drawn at,
    /// so a street can end under a viaduct and a viaduct can start over a street; a key steps to the others. Unity-free.
    /// </summary>
    public static class RoadLevels
    {
        /// <summary>Two heights within this many metres are one level.</summary>
        public const float Apart = 2f;

        /// <summary>
        /// The level an end takes by itself, as an index into <paramref name="levels"/> (in order of height): the one
        /// at <paramref name="wanted"/>, the height the tool is set to over the ground; else a road that ends there; else the
        /// nearest within <paramref name="reach"/> metres up or down (a street in a cutting or on a bank); else a new end.
        /// </summary>
        public static int Default(IReadOnlyList<RoadLevel> levels, float wanted, float reach)
        {
            int best = -1, free = -1;
            float least = float.MaxValue;
            for (int i = 0; i < levels.Count; i++)
            {
                if (!levels[i].Joins)
                {
                    free = i;
                    continue;
                }

                float off = Math.Abs(levels[i].Height - wanted);
                float rank = off <= Apart ? off : levels[i].RoadEnds ? 10_000f + off : off < reach ? 20_000f + off : float.MaxValue;
                if (rank >= least) continue;
                least = rank;
                best = i;
            }

            return best >= 0 ? best : free >= 0 ? free : 0;
        }

        /// <summary>The level at a height the player stepped to, or -1 when it is not there any more.</summary>
        public static int At(IReadOnlyList<RoadLevel> levels, float height)
        {
            for (int i = 0; i < levels.Count; i++)
            {
                if (Math.Abs(levels[i].Height - height) <= Apart) return i;
            }

            return -1;
        }
    }
}
