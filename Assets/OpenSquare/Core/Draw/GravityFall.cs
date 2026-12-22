using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Draw
{
    /// <summary>How a gravity pipe being drawn fares, from its start to its end (<see cref="GravityFall.Judge"/>).</summary>
    public enum FallVerdict : byte
    {
        /// <summary>The ground falls enough for the pipe to keep itself clean.</summary>
        Falls,

        /// <summary>Too level, or a little uphill: the pipe is laid deeper at its end to keep its least fall.</summary>
        Deeper,

        /// <summary>Uphill by more than a pipe may be deepened: it flows back towards the start, unless a lift station lifts it.</summary>
        Back,

        /// <summary>Steeper than the drains gain from: it carries no more than at that slope.</summary>
        Steep,
    }

    /// <summary>
    /// The fall and flow along a sewer or storm drain while it is drawn (issue #413): how much the ground falls
    /// from the start to the end, which way the water goes, and a warning where it runs uphill or falls more than
    /// the pipe gains from. The same rules as the drains themselves (<see cref="DrainageSolver"/>: the least fall
    /// of <see cref="UtilityCatalog.MinSlopePpm"/>, deepening up to <see cref="DrainageSolver.MaxDeepeningMm"/>).
    /// Unity-free.
    /// </summary>
    public readonly struct GravityFall
    {
        /// <summary>
        /// The slope beyond which a pipe carries no more, parts per million: the drains' 1 % capacity grows with the
        /// root of the slope up to four times (<c>DrainageSolver.MaxSlopeFactor</c>), which is reached at 16 %.
        /// </summary>
        public const long SteepPpm = UtilityCatalog.ReferenceSlopePpm * 16;

        /// <summary>The ground's fall from the start to the end, metres; negative where it rises.</summary>
        public readonly double Fall;

        /// <summary>The pipe's length on the map, metres.</summary>
        public readonly double Length;

        public readonly FallVerdict Verdict;

        /// <summary>For <see cref="FallVerdict.Deeper"/>: how much deeper the end is laid, metres.</summary>
        public readonly double DeeperBy;

        public GravityFall(double fall, double length, FallVerdict verdict, double deeperBy)
        {
            Fall = fall;
            Length = length;
            Verdict = verdict;
            DeeperBy = deeperBy;
        }

        /// <summary>The fall over the length, 0.012 for 1.2 %; negative uphill.</summary>
        public double Grade => Length > 1e-6 ? Fall / Length : 0.0;

        /// <summary>Whether the water flows from the start towards the end (the way it is drawn).</summary>
        public bool FlowsForward => Verdict != FallVerdict.Back;

        /// <summary>Whether the label warns.</summary>
        public bool Warns => Verdict != FallVerdict.Falls;

        /// <summary>
        /// Judges a gravity pipe of <paramref name="diameterMm"/> from ground <paramref name="groundStart"/> to
        /// <paramref name="groundEnd"/> (metres above the datum), <paramref name="length"/> metres long on the map.
        /// </summary>
        public static GravityFall Judge(double groundStart, double groundEnd, double length, int diameterMm)
        {
            double fall = groundStart - groundEnd;
            long metres = Math.Max(1L, (long)Math.Round(length));
            long minSlopePpm = UtilityCatalog.MinSlopePpm(diameterMm);
            long deepenMm = (long)Math.Round(-fall * 1000.0) + minSlopePpm * metres / 1000;   // as DrainageSolver.Deepening
            if (deepenMm > DrainageSolver.MaxDeepeningMm) return new GravityFall(fall, length, FallVerdict.Back, 0.0);
            if (deepenMm > 0) return new GravityFall(fall, length, FallVerdict.Deeper, deepenMm / 1000.0);
            bool steep = length > 1e-6 && fall / length * 1_000_000.0 > SteepPpm;
            return new GravityFall(fall, length, steep ? FallVerdict.Steep : FallVerdict.Falls, 0.0);
        }

        /// <summary>"1 in 83": the run for each metre of fall, rounded; 0 when level or uphill.</summary>
        public long OneIn => Fall > 1e-3 && Length > 1e-6 ? (long)Math.Round(Length / Fall) : 0;

        /// <summary>
        /// The lines of the label: the fall ("Falls 1.2%, 1 in 83") or the rise, then what is wrong, if anything.
        /// Which way it flows is drawn on the line itself.
        /// </summary>
        public List<string> Lines()
        {
            var lines = new List<string>();
            string percent = DisplayUnits.Permille((int)Math.Round(Math.Abs(Grade) * 1000.0));
            // TRANSLATORS: A text in the gravity fall. {0} is the percent; {1} is a number
            if (OneIn > 0) lines.Add(Translations.T("Falls {0}, 1 in {1}", percent, DisplayUnits.Count(OneIn)));
            // TRANSLATORS: A text in the gravity fall. {0} is the percent
            else if (Fall < -1e-3) lines.Add(Translations.T("Rises {0}", percent));
            // TRANSLATORS: A text in the gravity fall. Short text: keep the translation short too
            else lines.Add(Translations.T("Level"));
            switch (Verdict)
            {
                case FallVerdict.Deeper:
                    // TRANSLATORS: A text in the gravity fall. {0} is a height
                    lines.Add(Translations.T("Laid {0} deeper at its end to keep flowing", DisplayUnits.Height(DeeperBy)));
                    break;
                case FallVerdict.Back:
                    lines.Add(Translations.T("Uphill: it flows back to the start. A lift station can pump it up."));
                    break;
                case FallVerdict.Steep:
                    // TRANSLATORS: A text in the gravity fall. {0} is a percentage
                    lines.Add(Translations.T("Steeper than {0}: it carries no more for it", DisplayUnits.Permille((int)(SteepPpm / 1000))));
                    break;
            }

            return lines;
        }
    }
}
