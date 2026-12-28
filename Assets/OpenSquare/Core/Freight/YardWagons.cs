using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>A wagon standing on a sorting track (#1364): its class, where on the track and how full.</summary>
    public struct StandingWagon
    {
        /// <summary>The track's place in the list, and metres from its start to the wagon's near end.</summary>
        public int Track;
        public float From;
        public float Metres;
        public StockClass Stock;

        /// <summary>0 to 1.</summary>
        public float Fill;
    }

    /// <summary>
    /// How the wagons at a sorting yard are seen (#1364): those for one place together on a sorting track, a place to a track
    /// while there are enough. For the view alone; nothing in the simulation asks where a wagon stands.
    /// </summary>
    public static class YardWagons
    {
        /// <summary>Metres kept free at both ends of a sorting track, for the points and the trains beside it: an estimate.</summary>
        public const float EndClear = 12f;

        /// <summary>Metres between the wagons for one place and those for the next on the same track.</summary>
        public const float Gap = 6f;

        /// <summary>The wagons on the tracks. What there is no room for is not shown.</summary>
        /// <param name="metres">The length of each sorting track.</param>
        /// <param name="blocks">What waits, by next stop and then class (<see cref="WagonBlocks.Of"/>).</param>
        /// <param name="wagonKg">What a wagon of a class carries, and its length in millimetres.</param>
        /// <param name="pace">How many wagons one stands for (#1694).</param>
        public static List<StandingWagon> Stand(IReadOnlyList<float> metres, IReadOnlyList<WagonBlock> blocks, Func<StockClass, long> wagonKg, Func<StockClass, int> wagonMm, int pace)
        {
            var wagons = new List<StandingWagon>();
            int tracks = metres?.Count ?? 0;
            if (tracks == 0 || blocks == null) return wagons;
            var used = new float[tracks];
            var trackOf = new Dictionary<long, int>();
            int times = Math.Max(1, pace);
            foreach (WagonBlock b in blocks)
            {
                if (b.Wagons <= 0) continue;
                if (!trackOf.TryGetValue(b.Next, out int track))
                {
                    // By the place itself, so its wagons stay where they are while those for others come and go.
                    track = (int)((ulong)b.Next % (ulong)tracks);
                    for (int i = 0; i < tracks && trackOf.ContainsValue(track); i++) track = (track + 1) % tracks;
                    trackOf[b.Next] = track;
                    if (used[track] > 0f) used[track] += Gap;
                }

                float length = wagonMm(b.Stock) / 1000f;
                float fill = (float)Math.Min(1.0, b.Kg / ((double)b.Wagons * Math.Max(1, wagonKg(b.Stock))));
                for (int n = (int)(((long)b.Wagons + times - 1) / times); n > 0 && EndClear + used[track] + length <= metres[track] - EndClear; n--)
                {
                    wagons.Add(new StandingWagon { Track = track, From = EndClear + used[track], Metres = length, Stock = b.Stock, Fill = fill });
                    used[track] += length;
                }
            }

            return wagons;
        }
    }
}
