using System;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// How long a goods train stands at a drawn terminal (#1363): the shunting, ten minutes for each cut over its loading
    /// tracks, and the tonnes at what the places work together, off and on each at their own speed. The same figures give
    /// the wagons drawn being worked (<see cref="WagonLoads"/>).
    /// </summary>
    public static class TerminalCalls
    {
        /// <summary>Seconds until a train's goods are off: the shunting, its cuts and the tonnes; 0 when none are.</summary>
        public static long OffSeconds(TerminalModel work, StockClass stock, long kg, int wagons, int cuts) =>
            kg <= 0 ? 0 : Shunt(work) + Cuts(cuts) + RailFreight.SecondsAt(kg, work.KgPerHour(stock, false, wagons));

        /// <summary>
        /// Seconds the loading takes after that: the tonnes, and before them the shunting and the cuts, or where a train was
        /// just unloaded (<paramref name="unloaded"/>) only the cuts it has beyond that one's (<paramref name="cutsMade"/>).
        /// </summary>
        public static long OnSeconds(TerminalModel work, StockClass stock, long kg, int wagons, int cuts, bool unloaded, int cutsMade) =>
            kg <= 0 ? 0 : LoadingLead(work, cuts, unloaded, cutsMade) + RailFreight.SecondsAt(kg, work.KgPerHour(stock, true, wagons));

        /// <summary>Seconds the unloading of a train takes, its cuts over the terminal's tracks worked out here.</summary>
        public static int OffSeconds(TerminalModel work, StockClass stock, TransitVehicleType train, long kg) =>
            Whole(OffSeconds(work, stock, kg, WagonsOf(train), work.CutsOf(null, train.LengthMetres)));

        /// <summary>
        /// The call as the view draws it, and the seconds it takes: the train came as <paramref name="came"/> for
        /// <paramref name="cameFor"/> with <paramref name="beforeKg"/> aboard, of which <paramref name="offKg"/> came off, and
        /// leaves as <paramref name="leaves"/> for <paramref name="leavesFor"/> with <paramref name="onKg"/> more. One made up
        /// afresh is drawn as its new wagons, empty until they are loaded. <paramref name="closedSeconds"/>: it stands so long
        /// first, until the terminal opens.
        /// </summary>
        public static FreightCall Call(TerminalModel work, ulong arrivedTick, TransitVehicleType came, StockClass cameFor, long beforeKg, long offKg,
            TransitVehicleType leaves, StockClass leavesFor, long onKg, out int seconds, int closedSeconds = 0)
        {
            bool remade = came.Id != leaves.Id;
            int offCuts = work.CutsOf(null, came.LengthMetres), onCuts = remade ? work.CutsOf(null, leaves.LengthMetres) : offCuts;
            long off = OffSeconds(work, cameFor, offKg, WagonsOf(came), offCuts);
            long lead = LoadingLead(work, onCuts, offKg > 0, offCuts);
            long on = OnSeconds(work, leavesFor, onKg, WagonsOf(leaves), onCuts, offKg > 0, offCuts);
            long shut = off + on > 0 ? Math.Max(0, closedSeconds) : 0;
            seconds = Whole(shut + off + on);
            long left = Math.Max(0, beforeKg - offKg), offLead = Shunt(work) + Cuts(offCuts);
            FreightWork unloading = FreightWork.Over(shut + offLead, off - offLead, work.PositionsOf(cameFor, false, WagonsOf(came)), left, beforeKg, FreightTrains.WagonKg(came));
            if (remade) left = 0;
            FreightWork loading = FreightWork.Over(lead, on - lead, work.PositionsOf(leavesFor, true, WagonsOf(leaves)), left, left + onKg, FreightTrains.WagonKg(leaves));
            return new FreightCall(arrivedTick, remade ? 0 : beforeKg, remade ? 0 : offKg, onKg, FreightTrains.WagonKg(leaves), Whole(shut + off), unloading, loading);
        }

        /// <summary>Wagons of a freight train.</summary>
        public static int WagonsOf(TransitVehicleType train) => Math.Max(1, train.Cars - train.EndCars);

        /// <summary>Seconds before the goods of a train are worked: the shunting and its cuts over the terminal's tracks.</summary>
        internal static long LeadSeconds(TerminalModel work, TransitVehicleType train) => Shunt(work) + Cuts(work.CutsOf(null, train.LengthMetres));

        static long LoadingLead(TerminalModel work, int cuts, bool unloaded, int cutsMade) => unloaded ? Cuts(cuts - Math.Max(0, cutsMade)) : Shunt(work) + Cuts(cuts);

        static long Shunt(TerminalModel work) => FreightPlaceRules.Current.ShuntSeconds(work.Parcels ? LoadingPlaceKind.ParcelPlatform : LoadingPlaceKind.None);

        static long Cuts(int cuts) => Math.Max(0, cuts) * (long)FreightTrackRules.Current.RespotSeconds;

        static int Whole(long seconds) => (int)Math.Min(int.MaxValue, seconds);
    }
}
