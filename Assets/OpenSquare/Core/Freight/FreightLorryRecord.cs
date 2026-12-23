using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Freight
{
    /// <summary>A van or lorry on the road with goods, as <c>traffic.agents</c> saves it. Since version 15 (#1363) with the good's id and the freight terminal it fetches from.</summary>
    public struct FreightLorryRecord
    {
        /// <summary>The version of <c>traffic.agents</c> from which the good is there.</summary>
        public const int GoodSince = 15;

        public int Agent;
        public long Shipment;
        public DeliveryVehicle Vehicle;
        public long MassKg;
        public CargoClass Cargo;
        public int ToFirm;
        public int LinkId;
        public MapPoint To;

        /// <summary>The good's id; empty when it is not known, as in every older save.</summary>
        public string Good;

        /// <summary>The freight terminal an import is fetched from (its key; 0 for none) and what it came by train as: until the lorry leaves, the goods lie there.</summary>
        public long Terminal;
        public StockClass Stock;

        /// <summary>Writes it as the newest version does.</summary>
        public readonly void Write(BinaryWriter w)
        {
            w.Write(Agent);
            w.Write(Shipment);
            w.Write((int)Vehicle);
            w.Write(MassKg);
            w.Write((int)Cargo);
            w.Write(ToFirm);
            w.Write(LinkId);
            w.Write(To.X);
            w.Write(To.Z);
            w.Write(Good ?? string.Empty);
            w.Write(Terminal);
            w.Write((byte)Stock);
        }

        public static FreightLorryRecord Read(BinaryReader r, int version)
        {
            var v = new FreightLorryRecord
            {
                Agent = r.ReadInt32(),
                Shipment = r.ReadInt64(),
                Vehicle = (DeliveryVehicle)r.ReadInt32(),
                MassKg = r.ReadInt64(),
                Cargo = (CargoClass)r.ReadInt32(),
                ToFirm = r.ReadInt32(),
                LinkId = r.ReadInt32(),
            };
            int x = r.ReadInt32();
            v.To = new MapPoint(x, r.ReadInt32());
            v.Good = version >= GoodSince ? BoundedRead.String(r, RailFreightBook.GoodIdBytes) : string.Empty;
            if (version < GoodSince) return v;
            v.Terminal = r.ReadInt64();
            v.Stock = (StockClass)r.ReadByte();
            if (!StockClasses.IsValid(v.Stock)) throw new InvalidDataException("The save is damaged (a lorry's goods).");
            return v;
        }
    }
}
