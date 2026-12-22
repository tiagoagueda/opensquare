using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// How full each vehicle carrier of a passenger train is, 0 empty to 1 full (#1196): the
    /// Channel Tunnel's shuttles carry their passengers' cars, coaches and lorries on carrier
    /// wagons whose <c>load-*</c> parts are those vehicles (<see cref="Assets.ModelMotion.LoadShown"/>).
    /// Only the cars whose models have load parts are carriers, counted from the train's leading
    /// end (the car drawn first); locomotives, loading wagons and the club car are not. The
    /// train's occupancy (<see cref="Share"/>) fills the carriers one after another from the
    /// front, as <see cref="WagonLoads.Filled"/> fills a freight train's wagons. At a stop the
    /// vehicles aboard drive off over the first half of the stop, the front carrier emptying
    /// first, then drive on over the second half, the front carrier filling first as they drive
    /// forward through the rake, until the train is as full as it leaves. The simulation alights
    /// and boards everyone as the train pulls in, so the share that drives off is the share that
    /// drives on. A train that reverses fills from its new leading end. Pure, from simulation
    /// state only, so every player sees the same.
    /// </summary>
    public static class CarrierLoads
    {
        /// <summary>How full a train is, 0 to 1: <paramref name="passengers"/> aboard out of its <paramref name="capacity"/> (seats and standing).</summary>
        public static float Share(int passengers, int capacity) =>
            capacity <= 0 || passengers <= 0 ? 0f : Math.Min(1f, passengers / (float)capacity);

        /// <summary>How full carrier <paramref name="carrier"/> (0 the front one) of <paramref name="carriers"/> is with the train <paramref name="share"/> full, the carriers filled in order.</summary>
        public static float Running(float share, int carriers, int carrier)
        {
            if (carriers <= 0 || carrier < 0 || carrier >= carriers) return 0f;
            return Clamp01(Clamp01(share) * carriers - carrier);
        }

        /// <summary>How many carriers hold vehicles with the train <paramref name="share"/> full, the last of them perhaps only in part.</summary>
        public static int Holding(float share, int carriers)
        {
            if (carriers <= 0) return 0;
            return Math.Max(0, Math.Min(carriers, (int)Math.Ceiling(Clamp01(share) * carriers - 1e-4f)));
        }

        /// <summary>
        /// How far through its stop a train is, 0 as it pulls in to 1 as it leaves, from the
        /// tick it pulled in and the tick it is ready to leave; NaN when it is not standing at
        /// a stop then (before or after it, or waiting for a bay with no time to leave yet).
        /// </summary>
        public static float StopProgress(ulong nowTick, ulong arrivedTick, ulong readyTick)
        {
            if (readyTick == ulong.MaxValue || readyTick <= arrivedTick || nowTick < arrivedTick || nowTick >= readyTick) return float.NaN;
            return (float)((nowTick - arrivedTick) / (double)(readyTick - arrivedTick));
        }

        /// <summary>
        /// How full carrier <paramref name="carrier"/> (0 the front one) of <paramref name="carriers"/>
        /// is <paramref name="stop"/> of the way through a stop (<see cref="StopProgress"/>) with the
        /// train <paramref name="share"/> full. The carriers that hold vehicles (<see cref="Holding"/>)
        /// take an equal share of each half in turn from the front: over the first half each empties
        /// in its turn, over the second each fills in its turn to what it holds running
        /// (<see cref="Running"/>). A carrier that holds nothing stays empty; NaN for
        /// <paramref name="stop"/> is not a stop, the carrier as it runs.
        /// </summary>
        public static float AtStop(float share, int carriers, int carrier, float stop)
        {
            float full = Running(share, carriers, carrier);
            if (float.IsNaN(stop)) return full;
            if (full <= 0f) return 0f;
            int holding = Holding(share, carriers);
            float p = Clamp01(stop);
            bool unloading = p < 0.5f;
            float half = unloading ? p * 2f : (p - 0.5f) * 2f;
            float done = Clamp01(half * holding - carrier);
            return unloading ? full * (1f - done) : full * done;
        }

        /// <summary>
        /// Each car's load for a train of <paramref name="cars"/> cars, in <paramref name="loads"/>
        /// from the car at its leading end (0): the cars that <paramref name="carries"/> marks are its
        /// vehicle carriers, counted in that order and shown <see cref="AtStop"/>; every other car
        /// (a locomotive, a loading wagon, the club car) gets NaN, no load known, and does not count.
        /// Gives how many carriers there are; with none, the loads are left as they were.
        /// </summary>
        public static int Fill(bool[] carries, int cars, float share, float stop, float[] loads)
        {
            if (carries == null || loads == null) return 0;
            int n = Math.Min(cars, Math.Min(carries.Length, loads.Length));
            int carriers = 0;
            for (int k = 0; k < n; k++)
            {
                if (carries[k]) carriers++;
            }

            if (carriers == 0) return 0;
            int carrier = 0;
            for (int k = 0; k < n; k++) loads[k] = carries[k] ? AtStop(share, carriers, carrier++, stop) : float.NaN;
            return carriers;
        }

        static float Clamp01(float v) => v < 0f || float.IsNaN(v) ? 0f : v > 1f ? 1f : v;
    }
}
