using System;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// How many street pieces a city import puts in its next batch (issue #1100): as many as fit a time
    /// budget, judged by how long the last batch took to apply. Until #1100 a batch was halved whenever the
    /// frame that applied it took over 100 ms, which on a big map was every frame (the whole map's layers were
    /// worked out again after each one), so batches fell to 10 streets and stayed there. Only the batch sizes
    /// depend on the machine's speed: each batch is a command, so every machine applies the same ones.
    /// </summary>
    public static class ImportBatches
    {
        /// <summary>Street pieces in the first batch, the fewest and the most.</summary>
        public const int First = 100, Least = 10, Most = 20_000;

        /// <summary>The time a batch of streets should take to apply, seconds: the game stays responsive at about ten frames a second.</summary>
        public const double Budget = 0.08;

        /// <summary>The most a batch grows or shrinks by from one to the next, so one odd frame does not swing it.</summary>
        public const double MostChange = 2.0;

        /// <summary>
        /// The share of the player's time the import aims to have while streets are being laid (issue #1100): the
        /// rest goes to drawing the frame and running the simulation, which on a big map took about four times a
        /// batch's 80 ms, so the player laid streets five times slower than the benchmark.
        /// </summary>
        public const double Share = 0.75;

        /// <summary>The most a batch may take, seconds, however slow the rest of the frame is: the game still answers twice a second.</summary>
        public const double MostBudget = 0.5;

        /// <summary>
        /// The time the next batch should take, seconds, after a frame of <paramref name="frameSeconds"/> in all,
        /// <paramref name="applySeconds"/> of which applied the last batch (issue #1100). The rest of the frame (drawing,
        /// the simulation) is what the import cannot speed up: the batch is sized to take <see cref="Share"/> of the
        /// frame, so the import's pace keeps up with a slow frame instead of being cut to a fifth of the time. Never
        /// under <paramref name="least"/> (the old fixed budget, when the frame is quick) nor over <see cref="MostBudget"/>.
        /// A frame not measured gives <paramref name="least"/>.
        /// </summary>
        public static double BudgetFor(double frameSeconds, double applySeconds, double least = Budget)
        {
            if (double.IsNaN(frameSeconds) || double.IsInfinity(frameSeconds) || frameSeconds <= 0) return least;
            if (double.IsNaN(applySeconds) || applySeconds < 0) applySeconds = 0;
            double rest = Math.Max(0, frameSeconds - applySeconds);
            double budget = rest * Share / (1 - Share);
            return Math.Max(least, Math.Min(Math.Max(least, MostBudget), budget));
        }

        /// <summary>
        /// The next batch's size after one of <paramref name="batch"/> pieces took <paramref name="seconds"/>:
        /// scaled towards <paramref name="budget"/>, by at most <see cref="MostChange"/> either way, within
        /// <paramref name="least"/>..<paramref name="most"/>. A time not measured (0, negative, not a number)
        /// leaves the size as it is.
        /// </summary>
        public static int Next(int batch, double seconds, double budget = Budget, int least = Least, int most = Most)
        {
            if (most < least) most = least;
            batch = Math.Max(least, Math.Min(most, batch));
            if (double.IsNaN(seconds) || seconds <= 0 || double.IsNaN(budget) || budget <= 0) return batch;
            double ratio = budget / seconds;
            if (double.IsInfinity(seconds)) ratio = 0;
            ratio = Math.Max(1.0 / MostChange, Math.Min(MostChange, ratio));
            double next = Math.Round(batch * ratio);
            return (int)Math.Max(least, Math.Min(most, next));
        }
    }
}
