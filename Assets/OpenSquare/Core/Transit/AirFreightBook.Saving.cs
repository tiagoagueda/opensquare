using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Transit
{
    // The air trade in saved games (issue #1421; docs/SAVES.md, freight.air).
    public sealed partial class AirFreightBook
    {
        /// <summary>The layout <see cref="Write"/> writes: the version of the save section.</summary>
        public const int SaveVersion = 1;

        /// <summary>The layout of the lorries' book in it (<see cref="RailFreightBook.BookLayout"/>), which stays as it is while <see cref="SaveVersion"/> does.</summary>
        public const byte LandsideLayout = 2;

        // The least bytes each kind of entry takes: they bound the counts of a damaged save.
        const int DeskBytes = 76, GoodsBytes = 60;

        /// <summary>Writes the desks, the goods waiting, aboard and off, the splits not told yet, and the lorries to the docks, in a fixed order. What the sheds take is not saved: it comes from the airports.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Sequence);
            w.Write(m_Day);
            w.Write(Stats.Shipments);
            w.Write(Stats.Loadings);
            w.Write(Stats.Splits);
            w.Write(Stats.Released);
            w.Write(Stats.KgFlown);
            w.Write(Stats.KgByRoad);

            w.Write(m_Desks.Count);
            foreach (KeyValuePair<int, Desk> kv in m_Desks)
            {
                Desk d = kv.Value;
                w.Write(d.Airport);
                w.Write(d.Docks.X);
                w.Write(d.Docks.Z);
                w.Write(d.Gates);
                w.Write(d.Concession);
                w.Write(d.Day);
                w.Write(d.UsedKg);
                w.Write(d.UsedFreighterKg);
                w.Write((byte)d.UsedPools.Length);
                foreach (long kg in d.UsedPools) w.Write(kg);
                w.Write(d.FeeKg);
                d.InToday.Write(w);
                d.OutToday.Write(w);
                d.InLast.Write(w);
                d.OutLast.Write(w);
                w.Write(d.RoadToday);
                w.Write(d.RoadLast);
            }

            w.Write(m_RentDays.Count);
            foreach (KeyValuePair<int, long> kv in m_RentDays)
            {
                w.Write(kv.Key);
                w.Write(kv.Value);
            }

            WriteList(w, m_Waiting);
            w.Write(m_Aboard.Count);
            foreach (KeyValuePair<long, Hold> kv in m_Aboard)
            {
                w.Write(kv.Key);
                WriteList(w, kv.Value.In);
                WriteList(w, kv.Value.Out);
            }

            w.Write(m_Off.Count);
            foreach (AirGoodsOff o in m_Off)
            {
                WriteGoods(w, o.Goods);
                w.Write(o.Tick);
                w.Write(o.Released);
                w.Write(o.Docks.X);
                w.Write(o.Docks.Z);
            }

            w.Write(m_Splits.Count);
            foreach (long id in m_Splits) w.Write(id);

            w.Write(m_Booked.Count);
            foreach (KeyValuePair<long, Booked> kv in m_Booked)
            {
                w.Write(kv.Key);
                kv.Value.Left.Write(w);
                w.Write(kv.Value.FreighterOnly);
                w.Write((byte)kv.Value.Whole);
            }

            Landside.Write(w, LandsideLayout);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, in place of what there was.</summary>
        public void Read(BinaryReader r)
        {
            Clear();
            m_Sequence = r.ReadInt64();
            m_Day = r.ReadInt64();
            Stats.Shipments = r.ReadInt32();
            Stats.Loadings = r.ReadInt32();
            Stats.Splits = r.ReadInt32();
            Stats.Released = r.ReadInt32();
            Stats.KgFlown = r.ReadInt64();
            Stats.KgByRoad = r.ReadInt64();

            var routes = new List<FreightRoute>();
            int desks = BoundedRead.Count(r, DeskBytes, what: "the airports' cargo");
            for (int i = 0; i < desks; i++)
            {
                var d = new Desk { Airport = r.ReadInt32() };
                d.Docks = ReadPoint(r);
                d.Gates = r.ReadInt32();
                d.Concession = r.ReadBoolean();
                d.Day = r.ReadInt64();
                d.UsedKg = r.ReadInt64();
                d.UsedFreighterKg = r.ReadInt64();
                int pools = r.ReadByte();
                for (int p = 0; p < pools; p++) d.UsedPools[p < d.UsedPools.Length ? p : 0] += r.ReadInt64();
                d.FeeKg = r.ReadInt64();
                d.InToday = AirCargoLoad.Read(r);
                d.OutToday = AirCargoLoad.Read(r);
                d.InLast = AirCargoLoad.Read(r);
                d.OutLast = AirCargoLoad.Read(r);
                d.RoadToday = Math.Max(0, r.ReadInt64());
                d.RoadLast = Math.Max(0, r.ReadInt64());
                m_Desks[d.Airport] = d;
                routes.Add(RouteOf(d));
            }

            int rents = BoundedRead.Count(r, 12, what: "the cargo buildings' rent");
            for (int i = 0; i < rents; i++)
            {
                int airport = r.ReadInt32();
                m_RentDays[airport] = r.ReadInt64();
            }

            ReadList(r, m_Waiting);
            int planes = BoundedRead.Count(r, 16, what: "the planes' cargo");
            for (int i = 0; i < planes; i++)
            {
                long plane = r.ReadInt64();
                var hold = new Hold();
                ReadList(r, hold.In);
                ReadList(r, hold.Out);
                m_Aboard[plane] = hold;
            }

            int off = BoundedRead.Count(r, GoodsBytes, what: "the goods off planes");
            for (int i = 0; i < off; i++)
            {
                m_Off.Add(new AirGoodsOff { Goods = ReadGoods(r), Tick = r.ReadUInt64(), Released = r.ReadBoolean(), Docks = ReadPoint(r) });
            }

            int splits = BoundedRead.Count(r, 8, what: "the split air cargo");
            for (int i = 0; i < splits; i++) m_Splits.Add(r.ReadInt64());

            int booked = BoundedRead.Count(r, 11, what: "the booked air cargo");
            for (int i = 0; i < booked; i++)
            {
                long id = r.ReadInt64();
                m_Booked[id] = new Booked { Left = AirCargoLoad.Read(r), FreighterOnly = r.ReadBoolean(), Whole = ReadTreatment(r) };
            }

            Landside.SetRoutes(routes);
            Landside.Read(r, LandsideLayout);
        }

        static void WriteList(BinaryWriter w, List<AirGoods> goods)
        {
            w.Write(goods.Count);
            foreach (AirGoods g in goods) WriteGoods(w, g);
        }

        static void ReadList(BinaryReader r, List<AirGoods> into)
        {
            int n = BoundedRead.Count(r, GoodsBytes, what: "the air cargo");
            for (int i = 0; i < n; i++) into.Add(ReadGoods(r));
        }

        static void WriteGoods(BinaryWriter w, in AirGoods g)
        {
            w.Write(g.Shipment);
            w.Write(g.MassKg);
            w.Write(g.Good ?? string.Empty);
            w.Write((byte)g.Cargo);
            w.Write((byte)g.Treatment);
            w.Write(g.FreighterOnly);
            w.Write(g.ToFirm);
            w.Write(g.LinkId);
            w.Write(g.To.X);
            w.Write(g.To.Z);
            w.Write(g.Airport);
            w.Write(g.ReadyTick);
            w.Write(g.Day);
            w.Write(g.Sequence);
        }

        static AirGoods ReadGoods(BinaryReader r) => new AirGoods
        {
            Shipment = r.ReadInt64(),
            MassKg = r.ReadInt64(),
            Good = BoundedRead.String(r, RailFreightBook.GoodIdBytes),
            Cargo = (CargoClass)r.ReadByte(),
            Treatment = ReadTreatment(r),
            FreighterOnly = r.ReadBoolean(),
            ToFirm = r.ReadInt32(),
            LinkId = r.ReadInt32(),
            To = ReadPoint(r),
            Airport = r.ReadInt32(),
            ReadyTick = r.ReadUInt64(),
            Day = r.ReadInt64(),
            Sequence = r.ReadInt64(),
        };

        static AirTreatment ReadTreatment(BinaryReader r)
        {
            byte t = r.ReadByte();
            if (t >= AirTreatments.Count) throw new InvalidDataException("The save is damaged (how air cargo is handled).");
            return (AirTreatment)t;
        }

        static MapPoint ReadPoint(BinaryReader r)
        {
            int x = r.ReadInt32();
            return new MapPoint(x, r.ReadInt32());
        }
    }
}
