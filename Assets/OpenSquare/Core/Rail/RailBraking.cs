using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// A train braking ahead of a lower speed on its way (#1002): a restriction,
    /// a switch, slower track. It is down to that speed where the lower speed
    /// starts, not slowing only once it is there: at any point before it, it
    /// may run no faster than the speed from which its service braking
    /// (<c>decel</c>, m/s²) brings it down in the distance left. Pure, m/s and
    /// metres.
    /// </summary>
    public static class RailBraking
    {
        /// <summary>
        /// The fastest a train may run <paramref name="metresAhead"/> before a
        /// stretch whose speed is <paramref name="limitAhead"/>, braking at
        /// <paramref name="decel"/>: √(v² + 2·b·d). The limit itself at the
        /// stretch's start, and with no braking given.
        /// </summary>
        public static float ApproachSpeed(float limitAhead, float metresAhead, float decel)
        {
            float v = Math.Max(0f, limitAhead);
            if (!(decel > 0f) || !(metresAhead > 0f)) return v;
            return (float)Math.Sqrt(v * v + 2f * decel * metresAhead);
        }

        /// <summary>
        /// How far ahead a lower speed can make a train slow, metres: what it
        /// takes to brake from <paramref name="speed"/> to a stand. Nothing
        /// further on changes how fast it may run here.
        /// </summary>
        public static float Reach(float speed, float decel) =>
            !(decel > 0f) || !(speed > 0f) ? 0f : speed * speed / (2f * decel);

        /// <summary>
        /// The seconds a train takes over <paramref name="metres"/> it runs at
        /// <paramref name="free"/>, braking at <paramref name="decel"/> to be at
        /// <paramref name="exit"/> by the end (the speed of what comes next, as
        /// <see cref="ApproachSpeed"/> gives it there): at its free speed until
        /// it must brake, then braking. Where even the start is too close to
        /// brake from the free speed, it runs in at the most it may there.
        /// </summary>
        public static float RunSeconds(float metres, float free, float exit, float decel)
        {
            if (!(metres > 0f)) return 0f;
            free = Math.Max(0.1f, free);
            if (!(decel > 0f) || !(exit < free)) return metres / free;
            exit = Math.Max(0f, exit);
            float braking = (free * free - exit * exit) / (2f * decel);
            if (braking <= metres) return (metres - braking) / free + (free - exit) / decel;
            // Already braking where it comes in: from the approach speed there down to the exit speed.
            float start = ApproachSpeed(exit, metres, decel);
            return (start - exit) / decel;
        }

        /// <summary>
        /// The one speed that takes a train over <paramref name="metres"/> in the
        /// time <see cref="RunSeconds"/> gives: what a train moved by events
        /// rather than ticks (a lane not followed in detail) runs at, so its
        /// running time keeps the braking in.
        /// </summary>
        public static float MeanSpeed(float metres, float free, float exit, float decel)
        {
            if (!(metres > 0f)) return free;
            float seconds = RunSeconds(metres, free, exit, decel);
            return seconds > 0f ? Math.Min(free, metres / seconds) : free;
        }
    }
}
