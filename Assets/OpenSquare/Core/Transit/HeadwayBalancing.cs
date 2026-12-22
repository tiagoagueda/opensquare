using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Vehicles on a line spread out instead of bunching (issue #718). A
    /// vehicle that has caught up with the one ahead of it waits a little
    /// longer at its stop, so the gap behind it grows and the gap ahead of it
    /// shrinks, until the two are alike. Each vehicle is placed by seconds
    /// along the round, taken from the line's own legs; the answer depends on
    /// nothing but the vehicles' places, so every machine agrees.
    /// </summary>
    public static class HeadwayBalancing
    {
        /// <summary>The longest a vehicle is held at one stop, seconds.</summary>
        public const float MaxHoldSeconds = 60f;

        /// <summary>The longest hold, as a share of the line's even headway: a hold never costs more than this much of the wait of those who stand at the stop.</summary>
        public const float MaxHoldShare = 0.25f;

        /// <summary>Holds shorter than this are not worth the doors' time, seconds.</summary>
        public const float MinHoldSeconds = 5f;

        /// <summary>Modes whose vehicles run in turn on a round and keep no timetable of their own at each stop: road vehicles, trams and the scheduled trains (metro, commuter and heavy rail). Not high-speed, rack, maglev or tube lines, which run few vehicles to their own slots.</summary>
        public static bool Applies(TransitMode mode) => mode == TransitMode.Bus || mode == TransitMode.Trolleybus || mode == TransitMode.Tram || mode == TransitMode.LightRail
            || mode == TransitMode.Metro || mode == TransitMode.CommuterRail || mode == TransitMode.HeavyRail;

        /// <summary>
        /// Seconds along the round of a vehicle at place <paramref name="at"/> (the one it
        /// last left) that has been <paramref name="onLegSeconds"/> on the leg after it
        /// (0 while it stands there); -1 when it has no place on the round.
        /// </summary>
        public static double PhaseSeconds(IReadOnlyList<float> legSeconds, int at, float onLegSeconds)
        {
            if (legSeconds == null || at < 0 || at >= legSeconds.Count)
            {
                return -1;
            }

            double along = 0;
            for (int i = 0; i < at; i++)
            {
                along += Math.Max(0f, legSeconds[i]);
            }

            return along + Math.Max(0f, Math.Min(onLegSeconds, legSeconds[at]));
        }

        /// <summary>Seconds of one round.</summary>
        public static double CycleSeconds(IReadOnlyList<float> legSeconds)
        {
            double sum = 0;
            if (legSeconds != null)
            {
                for (int i = 0; i < legSeconds.Count; i++)
                {
                    sum += Math.Max(0f, legSeconds[i]);
                }
            }

            return sum;
        }

        /// <summary>
        /// How long to hold the vehicle at <paramref name="mine"/> (seconds along the round)
        /// given the places of the line's other vehicles: half the difference between the gap
        /// behind it and the gap ahead, if the one behind is further off, kept within
        /// <see cref="MaxHoldSeconds"/> and <see cref="MaxHoldShare"/> of the even headway.
        /// 0 when there is nothing to even out.
        /// </summary>
        public static float HoldSeconds(double mine, IReadOnlyList<double> others, double cycleSeconds)
        {
            if (others == null || others.Count == 0 || cycleSeconds <= 0 || mine < 0)
            {
                return 0f;
            }

            double ahead = double.MaxValue, behind = double.MaxValue;
            for (int i = 0; i < others.Count; i++)
            {
                double o = others[i];
                if (o < 0)
                {
                    continue;
                }

                double up = Wrap(o - mine, cycleSeconds);
                double down = Wrap(mine - o, cycleSeconds);
                // Two on the very same spot count as one just ahead, so exactly one of a pair is held.
                if (up <= 0)
                {
                    up = cycleSeconds;
                }

                if (down <= 0)
                {
                    down = cycleSeconds;
                }

                ahead = Math.Min(ahead, up);
                behind = Math.Min(behind, down);
            }

            if (ahead == double.MaxValue || behind == double.MaxValue || behind <= ahead)
            {
                return 0f;
            }

            double headway = cycleSeconds / (others.Count + 1);
            double hold = (behind - ahead) / 2.0;
            hold = Math.Min(hold, Math.Min(MaxHoldSeconds, MaxHoldShare * headway));
            return hold < MinHoldSeconds ? 0f : (float)hold;
        }

        /// <summary>
        /// The place in <paramref name="others"/> of the vehicle next ahead of <paramref name="mine"/>, -1 for
        /// none. One standing at its terminus until its departure is no reason to wait on the way there: whoever
        /// follows it stands behind it anyway, and leaves a headway after it.
        /// </summary>
        public static int NextAhead(double mine, IReadOnlyList<double> others, double cycleSeconds)
        {
            int best = -1;
            double ahead = double.MaxValue;
            for (int i = 0; others != null && cycleSeconds > 0 && i < others.Count; i++)
            {
                if (others[i] < 0) continue;
                double up = Wrap(others[i] - mine, cycleSeconds);
                if (up <= 0) up = cycleSeconds;
                if (up >= ahead) continue;
                ahead = up;
                best = i;
            }

            return best;
        }

        static double Wrap(double d, double cycle)
        {
            d %= cycle;
            return d < 0 ? d + cycle : d;
        }
    }
}
