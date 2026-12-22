// A tram slowing for the curves on its way (#1308): stretches of track with a speed of their own. OpenSquare's own (MIT). Free of Unity.

using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>A stretch of track with a lower speed (a curve, #1308): from and to, metres along a lane or from where a tram's step starts, and m/s.</summary>
    public readonly struct SpeedStretch
    {
        public readonly float From, To, Speed;

        public SpeedStretch(float from, float to, float speed)
        {
            From = from;
            To = to;
            Speed = speed;
        }

        /// <summary>The same stretch, <paramref name="metres"/> further along.</summary>
        public SpeedStretch Moved(float metres) => new SpeedStretch(From + metres, To + metres, Speed);
    }

    /// <summary>
    /// How fast a rail vehicle may run among stretches of lower speed (#1308): it brakes
    /// before one so it is down to its speed where the stretch starts
    /// (<see cref="RailBraking.ApproachSpeed"/>), keeps to it while any of its length is
    /// on it, and speeds up once its tail is off. Places are its front's, in the
    /// stretches' own metres. Pure, metres and m/s.
    /// </summary>
    public static class SpeedStretches
    {
        /// <summary>The fastest it may run with its front at <paramref name="front"/>, never above <paramref name="free"/>.</summary>
        public static float Allowed(IReadOnlyList<SpeedStretch> stretches, float front, float length, float decel, float free)
        {
            float v = free;
            for (int i = 0; stretches != null && i < stretches.Count; i++)
            {
                SpeedStretch s = stretches[i];
                if (s.Speed >= v || s.To <= front - length) continue; // its tail is off it
                v = Math.Min(v, s.From <= front ? s.Speed : RailBraking.ApproachSpeed(s.Speed, s.From - front, decel));
            }

            return v;
        }

        /// <summary>Longest step <see cref="MeanSpeed"/> adds up its run in, metres.</summary>
        const float Step = 2f;

        /// <summary>
        /// The one speed that takes its front from <paramref name="from"/> to <paramref name="to"/> in the time the
        /// speeds allowed on the way (<see cref="Allowed"/>) take: what a tram moved by events runs its lane at.
        /// </summary>
        public static float MeanSpeed(IReadOnlyList<SpeedStretch> stretches, float from, float to, float length, float decel, float free)
        {
            float metres = to - from;
            if (!(metres > 0f)) return Allowed(stretches, from, length, decel, free);
            int steps = Math.Max(1, (int)Math.Ceiling(metres / Step));
            float step = metres / steps, seconds = 0f;
            for (int i = 0; i < steps; i++)
            {
                seconds += step / Math.Max(0.1f, Allowed(stretches, from + (i + 0.5f) * step, length, decel, free));
            }

            return Math.Min(free, metres / seconds);
        }

        /// <summary>
        /// Seconds from <paramref name="from"/> to <paramref name="to"/> at <paramref name="free"/>, and at each
        /// stretch's own speed on it where that is lower (#1316): what a curve costs a route, braking and the
        /// vehicle's length left out, so it needs no vehicle and adds up over the parts of a way.
        /// </summary>
        public static float Seconds(IReadOnlyList<SpeedStretch> stretches, float from, float to, float free)
        {
            free = Math.Max(0.1f, free);
            float seconds = Math.Max(0f, to - from) / free;
            for (int i = 0; stretches != null && i < stretches.Count; i++)
            {
                SpeedStretch s = stretches[i];
                float metres = Math.Min(to, s.To) - Math.Max(from, s.From);
                if (metres <= 0f || s.Speed >= free) continue;
                seconds += metres / Math.Max(0.1f, s.Speed) - metres / free;
            }

            return seconds;
        }
    }
}
