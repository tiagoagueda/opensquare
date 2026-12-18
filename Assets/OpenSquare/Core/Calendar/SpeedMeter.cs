using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Calendar
{
    /// <summary>
    /// The speed the game actually reaches (#828). A city whose ticks are
    /// slow runs fewer ticks than asked (<see cref="FrameTickBudget"/>), at
    /// any speed since #1031;
    /// this counts the ticks each frame ran against the real time it took,
    /// over the last <see cref="WindowSeconds"/>, so the HUD can say so. It
    /// only watches: it never changes how many ticks run.
    /// </summary>
    public sealed class SpeedMeter
    {
        /// <summary>Real time the meter looks back over.</summary>
        public const double WindowSeconds = 2.0;

        /// <summary>Real time it needs before it gives a figure.</summary>
        public const double MinSeconds = 0.5;

        /// <summary>A reached speed under this share of the speed asked for is shown.</summary>
        public const double ShownBelow = 0.9;

        double m_Ticks;
        double m_Seconds;

        /// <summary>One frame: the ticks it ran and the real time it took.</summary>
        public void Frame(int ticks, double realSeconds)
        {
            if (realSeconds <= 0 || double.IsNaN(realSeconds) || double.IsInfinity(realSeconds))
            {
                return;
            }

            m_Ticks += Math.Max(0, ticks);
            m_Seconds += realSeconds;
            if (m_Seconds > WindowSeconds)
            {
                // Older frames weigh less: the window keeps its length.
                double keep = WindowSeconds / m_Seconds;
                m_Ticks *= keep;
                m_Seconds = WindowSeconds;
            }
        }

        /// <summary>Starts again: the game paused, or the speed changed.</summary>
        public void Reset()
        {
            m_Ticks = 0;
            m_Seconds = 0;
        }

        /// <summary>The speed reached, as a multiplier of 1× (30 ticks a second); null until it has seen enough.</summary>
        public double? Multiplier => m_Seconds < MinSeconds ? (double?)null : m_Ticks / m_Seconds / SimConstants.TicksPerSecond;

        /// <summary>
        /// The speed to show beside the one asked for, when it is clearly
        /// lower: at a fast speed the reached speed rounded and at least 1×;
        /// at 1× (#1031) in tenths, at least 0.1×. Null when the game keeps up
        /// (or the meter has not seen enough yet).
        /// </summary>
        public static double? Behind(double? reached, int asked)
        {
            if (reached == null || asked < 1 || double.IsNaN(reached.Value) || reached.Value >= asked * ShownBelow)
            {
                return null;
            }

            double shown = asked == 1
                ? Math.Max(0.1, Math.Round(reached.Value, 1, MidpointRounding.AwayFromZero))
                : Math.Max(1, Math.Round(reached.Value, MidpointRounding.AwayFromZero));
            return shown >= asked ? (double?)null : shown;
        }

        /// <summary>A speed as the speed button writes it, without the ×: "11", or "0.6" under 1×, in the player's numbers.</summary>
        public static string Figure(double speed) =>
            speed < 1 ? speed.ToString("0.0", Translations.Culture) : Math.Round(speed, MidpointRounding.AwayFromZero).ToString("0", Translations.Culture);
    }
}
