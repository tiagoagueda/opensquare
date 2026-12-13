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
