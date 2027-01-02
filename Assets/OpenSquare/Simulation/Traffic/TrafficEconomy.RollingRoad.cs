using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>One real lorry's load that may go by train instead of the road: what the carrier asks the car shuttles (#1197) and the rolling roads (#1363) with.</summary>
    public struct LorryForTrain
    {
        public Shipment Shipment;
        public DeliveryLoad Load;

        /// <summary>Null when it is not known.</summary>
        public GoodDef Good;

        /// <summary>Seconds of its loading and of its unloading, without waiting for others.</summary>
        public float LoadSeconds, UnloadSeconds;

        /// <summary>Seconds the whole way takes by road, for one its train leaves behind; 0 at a day an hour, where its goods are there at once.</summary>
        public float RoadSeconds;

        /// <summary>How many real lorries may share one place on a train (#1694): the calendar days in an hour of play.</summary>
        public int Most;
    }

    /// <summary>The answer: whether a train takes it, and how it goes.</summary>
    public struct TrainForLorry
    {
        public bool Taken;

        /// <summary>Seconds until its goods are unloaded, as far as can be told now.</summary>
        public float Seconds;

        /// <summary>It shares the place of a lorry that had already set out for the terminal: none drawn stands for its own drive there.</summary>
        public bool Undrawn;
    }

    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>
        /// The profile of a lorry with a good to or from a rolling road (#1363): the same as one that drives all the way, so
        /// a tank lorry is one there too and keeps out of the tunnels its load may not use. The plain lorry when it is not known.
        /// </summary>
        public static AgentProfile ProfileOf(GoodDef good, DeliveryVehicle v) => good == null ? ProfileOf(v) : ProfileWith(good, v, good.Adr, good.Cargo);

        /// <summary>
        /// Bays as a firm has them, all free, for the lorries that come to it together by one train (#1694): they load or unload in
        /// turn there, and side by side where it has several, as those straight by road do. Beyond the map (-1) each has its own.
        /// </summary>
        internal static BaySchedule FreeBaysOf(int firm)
        {
            if (firm == -1) return s_BeyondTheMap;
            (BayKind kind, int count) = BaysOfFirm(firm);
            return new BaySchedule(kind, count);
        }

        /// <summary>The good of a shipment on its way to a firm of the city, or null when there is none of that number.</summary>
        public static GoodDef GoodUnderWay(long shipment) => EconomySession.Current != null && EconomySession.Current.TryGetShipment(shipment, out Shipment s) ? GoodOf(s.Good) : null;
    }
}
