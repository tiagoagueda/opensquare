using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The order of a freight train's wagons (#1363; RID 7.5.3), which follows from its load, so nothing of it is saved:
    /// explosives at the rear, wagons with neither explosives nor anything that burns between, the rest in front.
    /// </summary>
    public static class TrainFormation
    {
        /// <summary>
        /// Kilograms of the next good that may join what is aboard, at most <paramref name="wantedKg"/>, so that explosives
        /// keep apart from flammable and oxidising goods. Without harmless wagons enough between them, wagons are left empty
        /// for it; 0: it waits for the next train. A train without explosives is filled as if every good were alike.
        /// </summary>
        /// <param name="aboard">What is aboard: the UN classes of each load as bits (<see cref="UnClassSet"/>), and its kilograms.</param>
        public static long RoomKg(IReadOnlyList<(uint classes, long kg)> aboard, uint nextClasses, long wantedKg, int wagons, long wagonKg, int wagonAxles, float wagonMetres)
        {
            if (wantedKg <= 0 || wagons <= 0 || wagonKg <= 0) return 0;
            const int harmless = 0, burns = 1, explodes = 2;
            int GroupOf(uint classes) => (classes & UnClassSet.Explosives) != 0 ? explodes : (classes & UnClassSet.Flammables) != 0 ? burns : harmless;
            Span<long> kg = stackalloc long[3];
            long all = 0;
            for (int i = 0; aboard != null && i < aboard.Count; i++)
            {
                kg[GroupOf(aboard[i].classes)] += Math.Max(0, aboard[i].kg);
                all += Math.Max(0, aboard[i].kg);
            }

            int next = GroupOf(nextClasses);
            if (kg[explodes] == 0 && next != explodes) return Math.Max(0, Math.Min(wantedKg, wagons * wagonKg - all));

            long WagonsOf(long load) => (load + wagonKg - 1) / wagonKg;
            // Explosives never share a wagon with other goods; the others share theirs unless both must stay in order.
            bool both = (kg[burns] > 0 || next == burns) && (kg[explodes] > 0 || next == explodes);
            long room;
            if (!both)
            {
                long others = kg[harmless] + kg[burns];
                room = next == explodes ? (wagons - WagonsOf(others)) * wagonKg - kg[explodes] : (wagons - WagonsOf(kg[explodes])) * wagonKg - others;
            }
            else
            {
                long taken = 0;
                for (int g = 0; g < 3; g++)
                {
                    if (g != next) taken += WagonsOf(kg[g]);
                }

                long gap = next == harmless ? 0 : Math.Max(0, GapWagons(wagonAxles, wagonMetres) - WagonsOf(kg[harmless]));
                room = (wagons - taken - gap) * wagonKg - kg[next];
            }

            return Math.Max(0, Math.Min(wantedKg, room));
        }

        /// <summary>Wagons that make the gap of RID 7.5.3: one of four axles or more, or 18 m long, else two.</summary>
        public static int GapWagons(int wagonAxles, float wagonMetres) => wagonAxles >= Segregation.TrainGapAxles || wagonMetres >= Segregation.TrainGapMetres ? 1 : 2;
    }
}
