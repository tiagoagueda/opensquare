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

        /// <summary>Wagons shown for a block, where one stands for <paramref name="pace"/> (#1694).</summary>
        static int Shown(in WagonBlock b, int pace) => b.Wagons <= 0 ? 0 : (int)(((long)b.Wagons + Math.Max(1, pace) - 1) / Math.Max(1, pace));

        /// <summary>How many wagons are shown for each place they go to next, in the order of the blocks: for the yard's card.</summary>
        public static List<(long next, int wagons)> ByPlace(IReadOnlyList<WagonBlock> blocks, int pace)
        {
            var places = new List<(long next, int wagons)>();
            for (int i = 0; blocks != null && i < blocks.Count; i++)
            {
                int wagons = Shown(blocks[i], pace), last = places.Count - 1;
                if (wagons == 0) continue;
                if (last >= 0 && places[last].next == blocks[i].Next) places[last] = (blocks[i].Next, places[last].wagons + wagons);
                else places.Add((blocks[i].Next, wagons));
            }

            return places;
        }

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
                for (int n = Shown(b, pace); n > 0 && EndClear + used[track] + length <= metres[track] - EndClear; n--)
                {
                    wagons.Add(new StandingWagon { Track = track, From = EndClear + used[track], Metres = length, Stock = b.Stock, Fill = fill });
                    used[track] += length;
                }
            }

            return wagons;
        }
    }
}
