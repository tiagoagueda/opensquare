using System;

namespace OpenSquare.Core.Chronicle
{
    /// <summary>
    /// The playback of the city's timelapse (#712): which month of
    /// <see cref="CityGrowth"/> is shown, moving on while it plays, and the
    /// colour of each square in that frame. The statistics window's Growth tab
    /// draws it over the map; this part has no Unity in it so it is tested
    /// without the game.
    /// </summary>
    public sealed class GrowthPlayback
    {
        /// <summary>Months a second of playback shows at least.</summary>
        public const float MinMonthsPerSecond = 6f;

        /// <summary>The longest a whole playback lasts, seconds: a long record plays faster.</summary>
        public const float LongestSeconds = 20f;

        /// <summary>How long the last frame is held before a looping playback starts again, seconds.</summary>
        public const float HoldSeconds = 1.5f;

        /// <summary>Months a square counts as new growth after it was first built.</summary>
        public const int FreshMonths = 12;

        /// <summary>Where the playback is, 0 (the first month recorded) to 1 (the last).</summary>
        public float Progress { get; private set; } = 1f;

        /// <summary>Whether it moves on with <see cref="Advance"/>.</summary>
        public bool Playing { get; private set; }

        /// <summary>Whether it starts again from the first month after the last.</summary>
        public bool Loop = true;

        float m_Held;

        /// <summary>Months a second for a record of <paramref name="months"/> months.</summary>
        public static float MonthsPerSecond(int months) => Math.Max(MinMonthsPerSecond, months / LongestSeconds);

        /// <summary>Starts playing; from the first month when it stood at the end.</summary>
        public void Play()
        {
            if (Progress >= 1f) Progress = 0f;
            m_Held = 0f;
            Playing = true;
        }

        public void Pause() => Playing = false;

        /// <summary>Plays when paused, pauses when playing.</summary>
        public void Toggle()
        {
            if (Playing) Pause();
            else Play();
        }

        /// <summary>Moves to a point of the record (the slider), pausing the playback.</summary>
        public void Seek(float progress)
        {
            Progress = Clamp01(progress);
            Playing = false;
        }

        /// <summary>Moves the playback on by <paramref name="seconds"/> of real time for a record of <paramref name="months"/> months.</summary>
        public void Advance(float seconds, int months)
        {
            if (!Playing || seconds <= 0f) return;
            if (months < 2)
            {
                Progress = 1f;
                Playing = false;
                return;
            }

            if (Progress >= 1f)
            {
                // The last frame is held a moment, then a loop starts again and a single playback stops.
                m_Held += seconds;
                if (m_Held < HoldSeconds) return;
                m_Held = 0f;
                if (Loop) Progress = 0f;
                else Playing = false;
                return;
            }

            Progress = Clamp01(Progress + seconds * MonthsPerSecond(months) / (months - 1));
        }

        /// <summary>The month shown, or -1 when nothing is recorded.</summary>
        public int Month(CityGrowth growth) => growth.MonthAt(Progress);

        /// <summary>
        /// How a square shows in the frame of <paramref name="month"/>: 0 not
        /// built yet, otherwise 1 (built long ago) up to 255 (built this very month),
        /// fading over <see cref="FreshMonths"/>.
        /// </summary>
        public static byte Freshness(CityGrowth growth, int cell, int month)
        {
            int first = growth.FirstMonth(cell);
            if (first < 0 || first > month) return 0;
            int age = month - first;
            if (age >= FreshMonths) return 1;
            return (byte)(255 - age * 254 / FreshMonths);
        }

        /// <summary>The colour of built land, 0xRRGGBB, from long built (sand) to new growth (bright orange).</summary>
        public static uint Colour(byte freshness)
        {
            const uint oldR = 0xC8, oldG = 0xB8, oldB = 0x9A;   // long built: sand
            const uint newR = 0xFF, newG = 0x8A, newB = 0x1E;   // new growth: orange
            if (freshness == 0) return 0u;
            uint t = (uint)(freshness - 1);   // 0 to 254
            uint r = (oldR * (254 - t) + newR * t) / 254;
            uint g = (oldG * (254 - t) + newG * t) / 254;
            uint b = (oldB * (254 - t) + newB * t) / 254;
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// One frame: for each square (row by row from the south-west), its
        /// <see cref="Freshness"/>. Returns the squares built.
        /// </summary>
        public static int Frame(CityGrowth growth, int month, byte[] into)
        {
            if (into == null || into.Length < CityGrowth.Size * CityGrowth.Size) throw new ArgumentException("The frame needs a byte for each square.", nameof(into));
            int built = 0;
            for (int c = 0; c < CityGrowth.Size * CityGrowth.Size; c++)
            {
                into[c] = Freshness(growth, c, month);
                if (into[c] != 0) built++;
            }

            return built;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
