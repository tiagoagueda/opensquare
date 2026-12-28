namespace OpenSquare.Core.Freight
{
    /// <summary>What decides whether goods go by the sorting yard or by a train of their own (<see cref="WagonloadChoice"/>).</summary>
    public struct WagonloadCase
    {
        public StockClass Stock;

        /// <summary>The UN classes of the goods as bits (<see cref="UnClassSet"/>).</summary>
        public uint UnClasses;

        /// <summary>Kilograms of the class that wait for the same train, these goods with them.</summary>
        public long WaitingKg;

        /// <summary>Kilograms of the one order these goods are of, all its lorry loads together; never less than the goods themselves are.</summary>
        public long OrderKg;

        /// <summary>What one real direct train of the class carries; 0 where the terminal has no direct line.</summary>
        public long DirectTrainKg;

        /// <summary>How many real trains the drawn one stands for (#1694); 0 counts as one.</summary>
        public int RealTrains;

        /// <summary>The terminal has a line to a sorting yard that is switched on.</summary>
        public bool HasTrip;

        /// <summary>The player chose the terminal's train: it stays as it is.</summary>
        public bool OwnTrain;

        /// <summary>The yard has track for these wagons (<see cref="SortingYard.HasRoom"/>).</summary>
        public bool YardHasRoom;

        /// <summary>Seconds of the trains' clock until the yard has sorted what it was given (<see cref="SortingQueue.WaitSeconds"/>).</summary>
        public long QueueSeconds;
    }

    /// <summary>Direct train or wagonload (#1364): whole loads go direct, single wagons by the sorting yard. The two figures are the ruleset's (<c>freight_track</c>).</summary>
    public static class WagonloadChoice
    {
        /// <summary>Whether goods of these UN classes may be sorted: explosives never are.</summary>
        public static bool MaySort(uint unClasses) => (unClasses & UnClassSet.Class1) == 0;

        /// <summary>
        /// Whether one order fills the share of one real train alone: it has a train of its own, however many real ones the drawn
        /// one stands for. An order is of so many days, and does not grow with the calendar's pace.
        /// </summary>
        public static bool WholeOrder(in WagonloadCase c, FreightTrackRules rules = null) =>
            c.DirectTrainKg > 0 && c.OrderKg >= c.DirectTrainKg * (rules ?? FreightTrackRules.Current).WagonloadDirectShare;

        /// <summary>
        /// Whether all that waits for the same train together fills the share of every real train the drawn one stands for: so
        /// many calendar days of goods wait between two of them.
        /// </summary>
        public static bool WholeTrain(in WagonloadCase c, FreightTrackRules rules = null) =>
            c.DirectTrainKg > 0 && c.WaitingKg >= (double)c.DirectTrainKg * System.Math.Max(1, c.RealTrains) * (rules ?? FreightTrackRules.Current).WagonloadDirectShare;

        /// <summary>
        /// Whether goods go by the sorting yard: less waits than fills the share of a train from which one runs direct
        /// (<see cref="FreightTrackRules.WagonloadDirectShare"/>), by many orders together (<see cref="WholeTrain"/>) or by one
        /// alone (<see cref="WholeOrder"/>), and the yard has room and no long queue. Explosives and
        /// parcels never do, nor what the player chose a train for. Where the trip line is the only one, everything else does
        /// and waits for the yard.
        /// </summary>
        public static bool ByYard(in WagonloadCase c, FreightTrackRules rules = null)
        {
            if (!c.HasTrip || c.OwnTrain || c.Stock == StockClass.Parcels || !MaySort(c.UnClasses)) return false;
            if (c.DirectTrainKg <= 0) return true;
            rules ??= FreightTrackRules.Current;
            return c.YardHasRoom && c.QueueSeconds <= rules.SortingWaitSeconds && !WholeOrder(c, rules) && !WholeTrain(c, rules);
        }
    }
}
