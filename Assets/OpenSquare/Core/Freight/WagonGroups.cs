using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>Wagons of one kind one after another in a mixed freight train (#1364).</summary>
    public readonly struct WagonGroup : IEquatable<WagonGroup>
    {
        /// <summary>What they carry: each class is in one group of its train only.</summary>
        public readonly StockClass Stock;

        /// <summary>The wagon's full asset id, how many there are, and what each carries when full.</summary>
        public readonly string Wagon;
        public readonly int Wagons;
        public readonly long WagonKg;

        public WagonGroup(StockClass stock, string wagon, int wagons, long wagonKg = 0)
        {
            Stock = stock;
            Wagon = wagon ?? string.Empty;
            Wagons = wagons;
            WagonKg = wagonKg;
        }

        public bool Equals(WagonGroup other) => Stock == other.Stock && Wagons == other.Wagons && WagonKg == other.WagonKg && string.Equals(Wagon, other.Wagon, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is WagonGroup other && Equals(other);

        public override int GetHashCode() => ((int)Stock * 397 + Wagons) * 397 + (int)WagonKg;

        public override string ToString() => $"{Wagons} x {Wagon} ({Stock})";
    }

    /// <summary>
    /// The wagons of a mixed train (#1364, <see cref="TransitVehicleType.WagonGroups"/>), counted as
    /// <see cref="WagonLoads.WagonOf"/> counts them: how full each is, and how a yard works them. The goods of a class fill its
    /// own wagons one after another, as in a train of one class.
    /// </summary>
    public static class WagonGroups
    {
        /// <summary>The group a wagon is in, and its place there; -1 for none.</summary>
        public static int Of(IReadOnlyList<WagonGroup> groups, int wagon, out int place)
        {
            place = wagon;
            for (int g = 0; wagon >= 0 && groups != null && g < groups.Count; g++)
            {
                if (place < groups[g].Wagons) return g;
                place -= groups[g].Wagons;
            }

            return -1;
        }

        /// <summary>How full a wagon is running, 0 to 1.</summary>
        /// <param name="aboardKg">Kilograms aboard of each class.</param>
        public static float Filled(IReadOnlyList<WagonGroup> groups, Func<StockClass, long> aboardKg, int wagon)
        {
            int g = Of(groups, wagon, out int place);
            return g < 0 ? 0f : WagonLoads.Filled(aboardKg(groups[g].Stock), groups[g].WagonKg, place);
        }

        /// <summary>How full a wagon is some seconds into a call (<see cref="Call"/>), 0 to 1.</summary>
        public static float AtCall(IReadOnlyList<WagonGroup> groups, IReadOnlyList<FreightCall> calls, int wagon, double seconds)
        {
            int g = Of(groups, wagon, out int place);
            return g < 0 || g >= calls.Count ? 0f : WagonLoads.AtCall(calls[g], place, seconds);
        }

        /// <summary>How far open its doors and hatches are then, 0 to 1 (<see cref="WagonLoads.Working"/>).</summary>
        public static float Working(IReadOnlyList<WagonGroup> groups, IReadOnlyList<FreightCall> calls, int wagon, double seconds)
        {
            int g = Of(groups, wagon, out int place);
            return g < 0 || g >= calls.Count ? 0f : WagonLoads.Working(calls[g], place, seconds);
        }

        /// <summary>
        /// A mixed train's call as its wagons are worked, a call for each group: after the shunting unloaded from the last group
        /// forwards, then, after the shunting again, loaded from the first back, each group once the one before it is done.
        /// </summary>
        /// <param name="kg">Of each group: kilograms aboard as it pulled in, off and on.</param>
        /// <param name="work">Of each group: the seconds a wagon takes and how many are worked at once.</param>
        /// <param name="seconds">How long it takes in all.</param>
        public static FreightCall[] Call(IReadOnlyList<WagonGroup> groups, ulong arrivedTick, IReadOnlyList<(long before, long off, long on)> kg, IReadOnlyList<(int secondsPerWagon, int positions)> work,
            int shuntSeconds, out int seconds)
        {
            int n = groups.Count;
            var unloading = new FreightWork[n];
            var loading = new FreightWork[n];
            long off = 0, on = 0;
            for (int g = n - 1; g >= 0; g--)
            {
                if (kg[g].off > 0 && off == 0) off = shuntSeconds;
                unloading[g] = new FreightWork(off, work[g].secondsPerWagon, work[g].positions);
                off += Seconds(groups[g].WagonKg, kg[g].before - kg[g].off, kg[g].before, work[g]);
            }

            for (int g = 0; g < n; g++)
            {
                if (kg[g].on > 0 && on == 0) on = shuntSeconds;
                loading[g] = new FreightWork(on, work[g].secondsPerWagon, work[g].positions);
                long left = Math.Max(0, kg[g].before - kg[g].off);
                on += Seconds(groups[g].WagonKg, left, left + kg[g].on, work[g]);
            }

            var calls = new FreightCall[n];
            for (int g = 0; g < n; g++)
            {
                calls[g] = new FreightCall(arrivedTick, kg[g].before, kg[g].off, kg[g].on, groups[g].WagonKg, Whole(off), unloading[g], loading[g]);
            }

            seconds = Whole(off + on);
            return calls;
        }

        // The wagons whose load changes, as WagonLoads works them: part-filled ones count whole.
        static long Seconds(long wagonKg, long lowKg, long highKg, (int secondsPerWagon, int positions) work)
        {
            lowKg = Math.Max(0, lowKg);
            if (wagonKg <= 0 || highKg <= lowKg) return 0;
            long wagons = (highKg + wagonKg - 1) / wagonKg - lowKg / wagonKg, positions = Math.Max(1, work.positions);
            return (wagons + positions - 1) / positions * Math.Max(0, work.secondsPerWagon);
        }

        static int Whole(long seconds) => (int)Math.Min(int.MaxValue, seconds);
    }
}
