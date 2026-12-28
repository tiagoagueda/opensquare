using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>Goods of one sender waiting for a wagonload train (#1364): how much, what they travel as, where they get off next and since when they wait.</summary>
    public struct WagonLot
    {
        public long Shipment;
        public long Kg;
        public StockClass Stock;

        /// <summary>The key of the next place they get off: a sorting yard, a terminal or a railway end.</summary>
        public long Next;

        /// <summary>The movement clock's tick from which they may go: sorted, or handed in.</summary>
        public ulong ReadyTick;
    }

    /// <summary>A block (#1364): the wagons of one class with the same next stop, as they stand together on a sorting track.</summary>
    public struct WagonBlock
    {
        public long Next;
        public StockClass Stock;
        public long Kg;
        public int Wagons;
        public int Lots;

        /// <summary>The earliest tick any of them may go.</summary>
        public ulong Oldest;
    }

    /// <summary>What a mixed train is made up of (<see cref="WagonBlocks.MakeUp"/>): wagons of each class in the train's order, and the kilograms taken of each lot.</summary>
    public sealed class WagonTrain
    {
        public readonly List<(StockClass stock, int wagons)> Groups = new List<(StockClass, int)>();
        public readonly List<(int lot, long kg)> Taken = new List<(int, long)>();
        public int Wagons;
        public int Millimetres;
    }

    /// <summary>
    /// Goods as wagons (#1364): a sender's goods fill whole wagons of their class, and no two senders share one. No wagon is
    /// kept or saved by itself, all follows from the goods. Whole numbers in fixed orders.
    /// </summary>
    public static class WagonBlocks
    {
        /// <summary>Wagons one sender's goods take, the last maybe part filled; 0 where no wagon carries them.</summary>
        public static int WagonsOf(long kg, long wagonKg) => kg <= 0 || wagonKg <= 0 ? 0 : (int)Math.Min(int.MaxValue, 1 + (kg - 1) / wagonKg);

        /// <summary>The blocks of what waits, ready or not: by next stop, then class.</summary>
        /// <param name="wagonKg">What a wagon of a class carries; 0 where there is none, whose goods are in no block.</param>
        public static List<WagonBlock> Of(IReadOnlyList<WagonLot> lots, Func<StockClass, long> wagonKg)
        {
            var blocks = new List<WagonBlock>();
            var at = new Dictionary<(long, StockClass), int>();
            for (int i = 0; lots != null && i < lots.Count; i++)
            {
                WagonLot lot = lots[i];
                int wagons = WagonsOf(lot.Kg, wagonKg(lot.Stock));
                if (wagons == 0) continue;
                if (!at.TryGetValue((lot.Next, lot.Stock), out int b))
                {
                    at[(lot.Next, lot.Stock)] = b = blocks.Count;
                    blocks.Add(new WagonBlock { Next = lot.Next, Stock = lot.Stock, Oldest = lot.ReadyTick });
                }

                WagonBlock block = blocks[b];
                block.Kg += lot.Kg;
                block.Wagons += wagons;
                block.Lots++;
                block.Oldest = Math.Min(block.Oldest, lot.ReadyTick);
                blocks[b] = block;
            }

            blocks.Sort((x, y) => x.Next != y.Next ? x.Next.CompareTo(y.Next) : x.Stock.CompareTo(y.Stock));
            return blocks;
        }

        /// <summary>
        /// Makes up a train of what is ready for one next stop: the oldest goods first, each sender's in wagons of their own, as
        /// many wagons and metres as the train may have. Goods too many for the train are parted between two wagons and the rest
        /// waits. Its wagons stand by class, so it has as few kinds one after another as can be.
        /// </summary>
        /// <param name="wagonMm">The length of a class's wagon, millimetres.</param>
        public static WagonTrain MakeUp(IReadOnlyList<WagonLot> lots, long next, ulong now, Func<StockClass, long> wagonKg, Func<StockClass, int> wagonMm, int maxWagons, int maxMm)
        {
            var train = new WagonTrain();
            var ready = new List<int>();
            for (int i = 0; lots != null && i < lots.Count; i++)
            {
                if (lots[i].Next == next && lots[i].Kg > 0 && lots[i].ReadyTick <= now) ready.Add(i);
            }

            ready.Sort((a, b) => lots[a].ReadyTick != lots[b].ReadyTick ? lots[a].ReadyTick.CompareTo(lots[b].ReadyTick) : a.CompareTo(b));
            var wagons = new int[StockClasses.Count];
            foreach (int i in ready)
            {
                WagonLot lot = lots[i];
                if (!StockClasses.IsValid(lot.Stock)) continue;
                long payload = wagonKg(lot.Stock);
                int needs = WagonsOf(lot.Kg, payload), length = Math.Max(1, wagonMm(lot.Stock));
                int fits = Math.Min(needs, Math.Min(maxWagons - train.Wagons, (maxMm - train.Millimetres) / length));
                if (fits <= 0) continue;
                train.Taken.Add((i, fits == needs ? lot.Kg : fits * payload));
                train.Wagons += fits;
                train.Millimetres += fits * length;
                wagons[(int)lot.Stock] += fits;
            }

            for (int s = 0; s < wagons.Length; s++)
            {
                if (wagons[s] > 0) train.Groups.Add(((StockClass)s, wagons[s]));
            }

            return train;
        }
    }
}
