using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// What measures a city by how its people live rather than by how many
    /// they are (issue #659, docs/design/GOALS.md "Playing styles"): the mean,
    /// over the residents at home, of a share read at each home. Whole numbers
    /// from the first sum on, so the order of the homes and the machine cannot
    /// change it. Unity-free.
    /// </summary>
    public static class StyleShares
    {
        /// <summary>
        /// The residents' mean of <paramref name="shareAt"/> (0 to 1; anything
        /// else, not-a-number too, is brought in), basis points. 0 with nobody
        /// at home: a goal is never met by an empty town. Each place is read
        /// once, however many households live there.
        /// </summary>
        public static int MeanBp(IEnumerable<(float x, float z, int people)> homes, Func<float, float, float> shareAt)
        {
            if (homes == null || shareAt == null) return 0;
            var read = new Dictionary<(float, float), int>();
            long people = 0, sum = 0;
            foreach ((float x, float z, int count) in homes)
            {
                if (count <= 0) continue;
                if (!read.TryGetValue((x, z), out int bp)) read[(x, z)] = bp = Bp(shareAt(x, z));
                people += count;
                sum += (long)bp * count;
            }

            return people == 0 ? 0 : (int)(sum / people);
        }

        static int Bp(float share) => !(share > 0f) ? 0 : share >= 1f ? 10_000 : (int)Math.Round(share * 10_000.0);

        /// <summary>A part of a whole, basis points; 0 of nothing.</summary>
        public static int ShareBp(long part, long whole) =>
            whole <= 0 ? 0 : (int)(Math.Max(0L, Math.Min(whole, part)) * 10_000L / whole);
    }
}
