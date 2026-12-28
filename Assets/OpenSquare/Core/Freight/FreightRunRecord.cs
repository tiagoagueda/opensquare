using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What a saved freight train is made up of (#1363): the train at a terminal is made up for the goods that wait, so it
    /// may be another than its service's. At the end of the lines' block of <c>transport.runs</c> since version 8; a save
    /// from before it has no list, and its trains are their services' own. Since version 9 (#1364) a second list follows, with
    /// the wagons of mixed trains and how many real trains each stands for; without it every train is of one class and stands
    /// for itself.
    /// </summary>
    public struct FreightRunRecord
    {
        /// <summary>The train's service by its place in the saved lines, and the train by its place in the service's.</summary>
        public int Line, Run;

        public TerminalServiceKind Service;

        /// <summary>The locomotive and the wagon by their full ids; both empty for the container train, which has no assets of its own.</summary>
        public string Locomotive, Wagon;

        /// <summary>How many wagons; 0 for the service's own train.</summary>
        public int Wagons;

        /// <summary>What it was made up for; <see cref="StockClass.None"/> takes anything.</summary>
        public StockClass Stock;

        /// <summary>The movement clock's tick until which it holds the running line at the ground frame; 0 for none.</summary>
        public ulong HeldUntil;

        /// <summary>The wagons of a mixed train in their order (<see cref="TransitVehicleType.WagonGroups"/>, without their payload); null for a train of one class.</summary>
        public WagonGroup[] Groups;

        /// <summary>How many real trains this one stands for (#1694), 1 or more; nothing makes it another number yet.</summary>
        public int RealTrains;

        /// <summary>The most real trains one may stand for in a save.</summary>
        public const int MaxRealTrains = 10_000;

        /// <summary>The fewest bytes a train takes in the second list: the real trains and the count of groups; and a group: its class, an empty id and its wagons.</summary>
        const int MinMoreBytes = 4 + 1, MinGroupBytes = 1 + 1 + 4;

        /// <summary>The fewest bytes a record takes: two numbers, the service, two empty ids, the wagons, the class and the tick.</summary>
        const int MinBytes = 4 + 4 + 1 + 1 + 1 + 4 + 1 + 8;

        /// <summary>The record of a train: <paramref name="own"/> is its type when it is not its service's, else null.</summary>
        public static FreightRunRecord Of(int line, int run, TerminalServiceKind service, TransitVehicleType own, StockClass stock, ulong heldUntil, int realTrains = 1)
        {
            bool containers = own != null && RailFreight.Find(own.Id) != null;
            return new FreightRunRecord
            {
                Line = line,
                Run = run,
                Service = service,
                Locomotive = own == null || containers ? string.Empty : own.AssetId ?? string.Empty,
                Wagon = own == null || containers ? string.Empty : own.MiddleAssetId ?? string.Empty,
                Wagons = own == null ? 0 : own.Cars - own.EndCars,
                Stock = stock,
                HeldUntil = heldUntil,
                Groups = own?.WagonGroups == null ? null : System.Array.ConvertAll(own.WagonGroups, g => new WagonGroup(g.Stock, g.Wagon, g.Wagons)),
                RealTrains = realTrains,
            };
        }

        /// <summary>
        /// The train's own type, made up again from the catalogue; null for its service's, also when its stock is no longer
        /// loaded: the goods aboard then go on in the service's train.
        /// </summary>
        public readonly TransitVehicleType OwnTrain(AssetCatalog catalog)
        {
            if (Wagons <= 0) return null;
            if (Locomotive.Length == 0 && Wagon.Length == 0) return RailFreight.TrainOf(Wagons);
            CatalogAsset loco = catalog?.Find(Locomotive), wagon = catalog?.Find(Wagon);
            if (!FreightTrains.IsLocomotive(loco?.Definition) || !FreightTrains.IsWagon(wagon?.Definition)) return null;
            if (Groups == null) return FreightTrains.Make(loco, wagon, Wagons);
            var groups = new List<(StockClass, CatalogAsset, int)>();
            foreach (WagonGroup g in Groups)
            {
                CatalogAsset its = catalog.Find(g.Wagon);
                if (!FreightTrains.IsWagon(its?.Definition)) return null;
                groups.Add((g.Stock, its, g.Wagons));
            }

            return FreightTrains.MakeMixed(loco, groups);
        }

        public static void Write(BinaryWriter w, IReadOnlyList<FreightRunRecord> records)
        {
            w.Write(records.Count);
            foreach (FreightRunRecord r in records)
            {
                w.Write(r.Line);
                w.Write(r.Run);
                w.Write((byte)r.Service);
                w.Write(r.Locomotive ?? string.Empty);
                w.Write(r.Wagon ?? string.Empty);
                w.Write(r.Wagons);
                w.Write((byte)r.Stock);
                w.Write(r.HeldUntil);
            }

            // Version 9 (#1364), for each of them in the same order.
            foreach (FreightRunRecord r in records)
            {
                w.Write(System.Math.Max(1, r.RealTrains));
                w.Write((byte)(r.Groups?.Length ?? 0));
                foreach (WagonGroup g in r.Groups ?? System.Array.Empty<WagonGroup>())
                {
                    w.Write((byte)g.Stock);
                    w.Write(g.Wagon ?? string.Empty);
                    w.Write(g.Wagons);
                }
            }
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote, to the end of the bytes; an empty list when they end here, as a save from before
        /// version 8 does, and trains of one class that stand for themselves when they end after the first list, as version 8's do.
        /// </summary>
        public static List<FreightRunRecord> Read(BinaryReader r)
        {
            if (BoundedRead.Remaining(r) == 0) return new List<FreightRunRecord>();
            int count = BoundedRead.Count(r, MinBytes, what: "the freight trains");
            var records = new List<FreightRunRecord>(count);
            for (int i = 0; i < count; i++)
            {
                var t = new FreightRunRecord
                {
                    Line = r.ReadInt32(),
                    Run = r.ReadInt32(),
                    Service = (TerminalServiceKind)r.ReadByte(),
                    Locomotive = BoundedRead.String(r, FreightTrains.MaxIdBytes),
                    Wagon = BoundedRead.String(r, FreightTrains.MaxIdBytes),
                    Wagons = r.ReadInt32(),
                    Stock = (StockClass)r.ReadByte(),
                    HeldUntil = r.ReadUInt64(),
                    RealTrains = 1,
                };
                if (t.Service > TerminalServiceKind.Parcels || !StockClasses.IsValid(t.Stock) || t.Wagons < 0 || t.Wagons > RailFreight.MaxWagons)
                {
                    throw new InvalidDataException($"The save is damaged (a freight train of service {(byte)t.Service}, class {(byte)t.Stock} and {t.Wagons} wagons).");
                }

                records.Add(t);
            }

            if (count == 0 || BoundedRead.Remaining(r) == 0) return records;
            if (BoundedRead.Remaining(r) < (long)count * MinMoreBytes) throw new InvalidDataException("The save is damaged (the freight trains' wagons are cut short).");
            for (int i = 0; i < count; i++)
            {
                FreightRunRecord t = records[i];
                t.RealTrains = r.ReadInt32();
                if (t.RealTrains < 1 || t.RealTrains > MaxRealTrains) throw new InvalidDataException($"The save is damaged (a freight train that stands for {t.RealTrains}).");
                t.Groups = ReadGroups(r, t.Wagons);
                records[i] = t;
            }

            return records;
        }

        // Two groups or more, each class once, with the train's wagons between them; none for a train of one class.
        static WagonGroup[] ReadGroups(BinaryReader r, int wagons)
        {
            int count = r.ReadByte();
            if (count == 0) return null;
            bool good = count >= 2 && count <= StockClasses.Count && BoundedRead.Remaining(r) >= (long)count * MinGroupBytes;
            var groups = new WagonGroup[good ? count : 0];
            uint classes = 0;
            long all = 0;
            for (int g = 0; good && g < groups.Length; g++)
            {
                var stock = (StockClass)r.ReadByte();
                groups[g] = new WagonGroup(stock, BoundedRead.String(r, FreightTrains.MaxIdBytes), r.ReadInt32());
                good = StockClasses.IsValid(stock) && (classes & (1u << (int)stock)) == 0 && groups[g].Wagons > 0;
                if (good) classes |= 1u << (int)stock;
                all += groups[g].Wagons;
            }

            if (!good || all != wagons) throw new InvalidDataException($"The save is damaged (a mixed freight train of {count} kinds of wagon and {wagons} wagons).");
            return groups;
        }
    }
}
