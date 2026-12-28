using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The trains of a sorting yard (#1364), its own and those of the trips to it: one locomotive, and behind it wagons of every
    /// class that has goods to go. A class no wagon is built for on the yard's track travels in containers, or in the first
    /// wagon there is.
    /// </summary>
    public sealed class WagonloadTrains
    {
        readonly CatalogAsset m_Loco;
        readonly CatalogAsset[] m_Wagons = new CatalogAsset[StockClasses.Count];

        WagonloadTrains(CatalogAsset loco) => m_Loco = loco;

        /// <summary>The class a train nobody needs yet has wagons for.</summary>
        public StockClass UsualStock { get; private set; }

        /// <summary>Metres of its locomotives.</summary>
        public float LocoMetres => (float)(m_Loco.Definition.DepthMetres * FreightTrains.LocomotivesOf(m_Loco.Definition));

        /// <param name="calendarMs">The date that says what is on sale, the start of the year (<see cref="TerminalTrains.YearStart"/>); null for any.</param>
        /// <returns>Null where there is no stock for the track: such a yard has no trains.</returns>
        public static WagonloadTrains Of(AssetCatalog catalog, YardTrack track, long? calendarMs)
        {
            if (catalog == null) return null;
            var wagons = new CatalogAsset[StockClasses.Count];
            for (int i = 1; i < wagons.Length; i++)
            {
                // Parcels keep to trains of their own.
                if ((StockClass)i != StockClass.Parcels) wagons[i] = FreightTrains.WagonFor(catalog, track, (StockClass)i, calendarMs);
            }

            int usual = wagons[(int)StockClass.Box] != null ? (int)StockClass.Box : Array.FindIndex(wagons, w => w != null);
            CatalogAsset loco = usual < 0 ? null : FreightTrains.LocomotiveFor(catalog, track, wagons[usual], null, calendarMs);
            if (loco == null) return null;
            var trains = new WagonloadTrains(loco) { UsualStock = (StockClass)usual };
            for (int i = 1; i < wagons.Length; i++) trains.m_Wagons[i] = wagons[i] ?? wagons[usual];
            return trains;
        }

        CatalogAsset Wagon(StockClass stock) => m_Wagons[StockClasses.IsValid(stock) && stock != StockClass.None ? (int)stock : (int)UsualStock];

        /// <summary>The full asset id of the wagon for a class.</summary>
        public string WagonId(StockClass stock) => Wagon(stock).FullId;

        /// <summary>What a wagon for a class carries, kilograms, and its length, millimetres.</summary>
        public long WagonKg(StockClass stock) => Math.Max(1, FreightTrains.PayloadKg(Wagon(stock).Definition));

        /// <summary>See <see cref="WagonKg"/>.</summary>
        public int WagonMm(StockClass stock) => Math.Max(1, (int)Math.Ceiling(Wagon(stock).Definition.DepthMetres * 1000.0 - 1e-6));

        /// <summary>Millimetres left for wagons in a train of a length, room for one at least.</summary>
        public int RoomMm(float metres) => Math.Max(WagonMm(UsualStock), (int)Math.Floor((metres - LocoMetres) * 1000f));

        /// <summary>
        /// The classes whose wagon alone is too long for a train of a length, as bits (1 &lt;&lt; class): such a line is not offered
        /// for them. What of them waits for it all the same, since its track was longer, still goes, a wagon on each train.
        /// </summary>
        public uint TooLong(float metres)
        {
            uint classes = 0;
            for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++)
            {
                if (s != StockClass.Parcels && LocoMetres + WagonMm(s) / 1000f > metres + 0.01f) classes |= 1u << (int)s;
            }

            return classes;
        }

        /// <summary>The usual wagons of a train of a length, one at least.</summary>
        public int UsualWagons(float metres) => Math.Min(RailFreight.MaxWagons, Math.Max(1, RoomMm(metres) / WagonMm(UsualStock)));

        /// <summary>The train of a service before anything waits for it: as many usual wagons as its length holds.</summary>
        public TransitVehicleType Usual(float metres) => FreightTrains.Make(m_Loco, Wagon(UsualStock), UsualWagons(metres));

        /// <summary>
        /// The train of these wagons by class. More than one train of its length holds are those of several trains (#1694): it is
        /// drawn as one of them, each class with its share, a wagon at least, as long as there is room. The longest wagon of them
        /// always has room, even where the train is then too long for its track (<see cref="TooLong"/>).
        /// </summary>
        public TransitVehicleType Make(IReadOnlyList<(StockClass stock, int wagons)> groups, float metres)
        {
            long all = 0, room = RoomMm(metres);
            foreach ((StockClass stock, int wagons) in groups)
            {
                all += (long)wagons * WagonMm(stock);
                if (wagons > 0) room = Math.Max(room, WagonMm(stock));
            }

            long trains = Math.Max(1, (all + room - 1) / room);
            var drawn = new List<(StockClass stock, CatalogAsset wagon, int wagons)>();
            foreach ((StockClass stock, int wagons) in groups)
            {
                int its = (int)Math.Min((wagons + trains - 1) / trains, room / WagonMm(stock));
                if (wagons <= 0 || its <= 0) continue;
                room -= (long)its * WagonMm(stock);
                drawn.Add((stock, Wagon(stock), its));
            }

            return FreightTrains.MakeMixed(m_Loco, drawn);
        }

        /// <summary>A train's wagons by class: those of a mixed one, else all for <paramref name="stock"/>.</summary>
        public static WagonGroup[] GroupsOf(TransitVehicleType train, StockClass stock) =>
            train.WagonGroups ?? new[] { new WagonGroup(stock, train.MiddleAssetId, TerminalCalls.WagonsOf(train), FreightTrains.WagonKg(train)) };

        /// <summary>
        /// Of a class's goods aboard, what the train as it is drawn carries: all, or where that is more than its wagons for them
        /// hold the share of one of the trains it stands for (#1694).
        /// </summary>
        public static long DrawnKg(in WagonGroup group, long aboardKg)
        {
            long full = Math.Max(1, group.WagonKg * group.Wagons);
            return TerminalVisits.Each(aboardKg, (int)Math.Min(int.MaxValue, (Math.Max(0, aboardKg) + full - 1) / full));
        }
    }
}
