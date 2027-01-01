using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Loads straight by road, and those to and from ports and airports, when the calendar runs faster than the traffic (issues
    // #1694, #1783 and #1949, docs/ECONOMY.md "The days on the way"). Bays work by the calendar. Only so many vans and lorries drive
    // as a street carries in an hour, each for several; the others are reckoned: they take their turn at the same bays and as long
    // as their own route takes, undrawn.
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>How detailed the simulation is: a coarser one draws fewer vans and lorries, as it does car trips (#816). Null: in full.</summary>
        public Func<SimulationDetail> Detail { get; set; }

        /// <summary>How many times as fast as the traffic the calendar runs at a day an hour.</summary>
        const int DayPace = 24;

        /// <summary>
        /// Calendar days in an hour of play, at least 1: how many times as fast bays by the road work as the vehicles drive. So a
        /// bay handles as much in a calendar day at every pace as at a day an hour.
        /// </summary>
        public int RoadPace => math.max(1, Pace / DayPace);

        /// <summary>One van or lorry is drawn for this many real ones, but at a freight yard (<see cref="Pace"/>).</summary>
        int RealPerDrawn => BusyHour.RealPerDrawn(RoadPace, BusyHour.LorriesPermille, Detail?.Invoke() ?? SimulationDetail.Full);

        /// <summary>The real vans and lorries that no drawn one stands for yet.</summary>
        internal RoadSampling Sampling { get; } = new RoadSampling();

        /// <summary>A load on its way that is not drawn: when it is there, and what is then unloaded where.</summary>
        sealed class ReckonedLoad
        {
            public ulong Tick;
            public long Sequence;
            public long Shipment;
            public DeliveryLoad Load;
            public CargoClass Cargo;
            public int ToFirm;
            public int LinkId;
            public MapPoint To;

            /// <summary>What it hands in for a ship or a plane when it is unloaded; null when it is delivered.</summary>
            public Consignment? Goods;

            /// <summary>Where it set off, and its good's id: for the goods lens only (<see cref="AddLorries"/>, #2131). Not saved, so nothing else may read them; not known in a loaded game.</summary>
            public MapPoint? From;
            public string Good = string.Empty;
        }

        // By the tick they are there, then by sequence.
        readonly List<ReckonedLoad> m_Reckoned = new();

        /// <summary>Loads by road on their way that are not drawn.</summary>
        public int ReckonedOnTheWay => m_Reckoned.Count;

        void AddReckoned(ReckonedLoad load)
        {
            int at = m_Reckoned.Count;
            while (at > 0 && (m_Reckoned[at - 1].Tick > load.Tick || (m_Reckoned[at - 1].Tick == load.Tick && m_Reckoned[at - 1].Sequence > load.Sequence))) at--;
            m_Reckoned.Insert(at, load);
        }

        /// <summary>
        /// Unloads the reckoned loads that are there by <paramref name="now"/>, each from the tick it came, in that order. Only
        /// then do they take a bay: one booked as they set off would be shut for whoever comes before them.
        /// </summary>
        void SettleReckoned(ulong now)
        {
            int count = 0;
            while (count < m_Reckoned.Count && m_Reckoned[count].Tick <= now)
            {
                ReckonedLoad r = m_Reckoned[count++];
                ulong done = Handle(SiteOf(r.ToFirm, r.LinkId, r.To), r.To, r.Load, r.Cargo, InWindow(r.Load.Vehicle, r.To, r.Tick), out _, out _, pace: RoadPace);
                Finish(r.Shipment, r.Goods, done);
            }

            if (count > 0) m_Reckoned.RemoveRange(0, count);
        }

        /// <summary>Adds the shipments that loads not drawn are taking to an airport: its book keeps how they are to be handled until they are there.</summary>
        void AddReckonedForAir(HashSet<long> into)
        {
            foreach (ReckonedLoad r in m_Reckoned)
            {
                if (r.Goods.HasValue && AirFreightBook.IsAirLine(r.Goods.Value.Line)) into.Add(r.Shipment);
            }
        }

        // The shipment by road or by sea dispatched last, and the ticks until the last of its loads is unloaded, as far as can be told then. Not saved: it is asked for at once.
        long m_WayOf = -1;
        ulong m_WayTicks;
        bool m_WayByShip;

        // The tick the sea services were last brought up to date for a shipment or a question.
        ulong m_SeaAsked = ulong.MaxValue;

        public bool TakesDays => RoadPace > 1;

        public int DaysOnTheWay(long shipment) =>
            (TakesDays || m_WayByShip) && shipment == m_WayOf ? Core.Freight.DeliveryTimes.Days((long)(m_WayTicks / SimConstants.TicksPerSecond), Pace) : 0;

        void NoteWay(long shipment, ulong ticks)
        {
            m_WayTicks = shipment == m_WayOf ? math.max(m_WayTicks, ticks) : ticks;
            m_WayOf = shipment;
            m_WayByShip = false;
        }

        void NoteSeaWay(in Shipment shipment, in FreightRoute route)
        {
            NoteWay(shipment.Id, (ulong)SeaSeconds(route, shipment.To) * SimConstants.TicksPerSecond);
            m_WayByShip = true;
        }

        int SeaSeconds(in FreightRoute route, MapPoint buyer) =>
            Sea.TryService(route.Line, out Core.Transit.SeaService service) ? Core.Freight.DeliveryTimes.SeaSeconds(service, buyer, RoadPace) : 0;

        public int SeaDays(MapPoint link, GoodDef good, MapPoint buyer)
        {
            if (OpenSquare.Simulation.Transport.TankerSession.Takes(good.Cargo, good.FoodGrade)) return 0;
            ulong now = m_Tick();
            FreightRoute route;
            // A firm asks for each link and good: once a tick is often enough to look at the ports.
            if (now == m_SeaAsked ? !Sea.Book.TryRoute(link, out route) : !TrySeaRoute(link, now, out route)) return 0;
            return Core.Freight.DeliveryTimes.Days(SeaSeconds(route, buyer), Pace);
        }

        /// <summary>Notes a load that is at the buyer's so many ticks from now: with the queue there as it is now, and its unloading.</summary>
        void NoteWay(in Shipment shipment, DeliveryLoad load, CargoClass cargo, ulong ticks)
        {
            if (!TakesDays || shipment.ToFirm < 0) return;
            BaySchedule bays = BaysAt(SiteOf(shipment.ToFirm, shipment.LinkId, shipment.To));
            ulong there = m_Tick() + ticks, free = bays.Kind == BayKind.Kerbside ? there : bays.FreeAt(0);
            for (int i = 1; i < bays.Bays && free > there; i++) free = math.min(free, bays.FreeAt(i));
            ulong unload = (ulong)math.ceil(Deliveries.HandlingSeconds(load, cargo, bays.Kind, RoadPace) * SimConstants.TicksPerSecond);
            NoteWay(shipment.Id, ticks + (free > there ? free - there : 0) + unload);
        }

        /// <summary>Writes the vehicles left out and the loads on their way that are not drawn (freight.supply version 2).</summary>
        void WriteReckoned(BinaryWriter w)
        {
            Sampling.Write(w);
            w.Write(Stats.Reckoned);
            w.Write(m_Reckoned.Count);
            foreach (ReckonedLoad r in m_Reckoned)
            {
                w.Write(r.Tick);
                w.Write(r.Sequence);
                w.Write(r.Shipment);
                w.Write((byte)r.Load.Vehicle);
                w.Write(r.Load.MassKg);
                w.Write((byte)r.Cargo);
                w.Write(r.ToFirm);
                w.Write(r.LinkId);
                w.Write(r.To.X);
                w.Write(r.To.Z);
                w.Write(r.Goods.HasValue);
                if (r.Goods.HasValue) RailFreightBook.WriteLoose(w, r.Goods.Value);
            }
        }

        /// <summary>Reads what <see cref="WriteReckoned"/> wrote.</summary>
        void ReadReckoned(BinaryReader r)
        {
            Sampling.Read(r);
            Stats.Reckoned = r.ReadInt32();
            int count = BoundedRead.Count(r, 8 + 8 + 8 + 1 + 8 + 1 + 4 + 4 + 4 + 4 + 1, what: "the loads by road that are not drawn");
            for (int i = 0; i < count; i++)
            {
                var load = new ReckonedLoad { Tick = r.ReadUInt64(), Sequence = r.ReadInt64(), Shipment = r.ReadInt64() };
                byte vehicle = r.ReadByte();
                if (vehicle > (byte)DeliveryVehicle.Motorcycle) throw new InvalidDataException("The save is damaged (a delivery vehicle).");
                load.Load = new DeliveryLoad { Vehicle = (DeliveryVehicle)vehicle, MassKg = r.ReadInt64() };
                load.Cargo = (CargoClass)r.ReadByte();
                load.ToFirm = r.ReadInt32();
                load.LinkId = r.ReadInt32();
                int x = r.ReadInt32();
                load.To = new MapPoint(x, r.ReadInt32());
                if (r.ReadBoolean()) load.Goods = RailFreightBook.ReadLoose(r);
                AddReckoned(load);
            }
        }
    }
}
