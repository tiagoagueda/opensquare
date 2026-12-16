namespace OpenSquare.Core.Licences
{
    /// <summary>
    /// When the main menu shows its small "support the project" heart (issue
    /// #863): once the player has played <see cref="MinutesBeforeHint"/>
    /// minutes in all, once per version, on a menu visit (never during play).
    /// Showing it, opening it or closing it with its "x" marks the version as
    /// done; the next version shows it once more. Playtime is counted on this
    /// machine only and never sent (docs/PRIVACY.md). Unity-free.
    /// </summary>
    public static class SupportHint
    {
        public const int MinutesBeforeHint = 30;

        /// <summary>Whether to show it: enough play, and not yet for <paramref name="buildVersion"/>.</summary>
        public static bool ShouldShow(int playMinutes, string shownForVersion, string buildVersion) =>
            playMinutes >= MinutesBeforeHint && !string.IsNullOrEmpty(buildVersion) && shownForVersion != buildVersion;

        /// <summary>
        /// The minutes after a stretch of play of <paramref name="seconds"/>:
        /// whole minutes added, the rest carried in <paramref name="carrySeconds"/>,
        /// and never past a cap that keeps the setting a small number.
        /// </summary>
        public static int AddPlay(int minutes, double seconds, ref double carrySeconds)
        {
            if (!(seconds > 0)) return minutes;
            carrySeconds += seconds;
            int whole = (int)(carrySeconds / 60.0);
            carrySeconds -= whole * 60.0;
            long total = (long)(minutes < 0 ? 0 : minutes) + whole;
            return total > MaxMinutes ? MaxMinutes : (int)total;
        }

        /// <summary>A cap on the counted minutes (about 19 years): nothing reads past 30.</summary>
        public const int MaxMinutes = 10_000_000;
    }
}
