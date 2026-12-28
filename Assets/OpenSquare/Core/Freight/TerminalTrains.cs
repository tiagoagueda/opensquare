using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The trains a drawn terminal sends (#1363): one for each class of goods a wagon exists for on its track, as long as its
    /// loading tracks have room for together, up to the region's train. An empty train is made up for the goods that wait
    /// (<see cref="Next"/>), at the terminal and at the map's edge alike, and loads only those. The player's own train
    /// carries what its wagons fit and nothing else is taken then.
    /// </summary>
    public sealed class TerminalTrains
    {
        /// <summary>Goods that have waited longer than this go first, whatever else waits: a day of the trains' clock, seconds.</summary>
        public const int OverdueSeconds = 86_400;

        readonly TransitVehicleType[] m_Trains = new TransitVehicleType[StockClasses.Count];

        /// <summary>The classes it takes, as <see cref="TerminalModel.Wagons"/> has them: those with a wagon, or of the player's train.</summary>
        public uint Classes { get; private set; }

        /// <summary>What a train nobody needs yet is made up for: containers where they are handled, else the first class that is.</summary>
        public StockClass Usual { get; private set; }

        /// <summary>The service's own train: that of <see cref="Usual"/>.</summary>
        public TransitVehicleType Default => m_Trains[(int)Usual];

        TerminalTrains()
        {
        }

        /// <summary>
        /// The train for a class. Goods of a class no wagon carries (their wagons or their place are gone) travel in the
        /// service's own, so that none stay behind for good; but where that is a tank train only what its tanks are for: food
        /// never rides in a tank for anything else, nor a liquid in a gas tank, nor boxes in any. Those go in containers.
        /// </summary>
        public TransitVehicleType Train(StockClass stock) =>
            (StockClasses.IsValid(stock) ? m_Trains[(int)stock] : null) ?? (stock == StockClass.None || SameTanks(stock, Usual) ? null : m_Spare) ?? Default;

        static bool SameTanks(StockClass a, StockClass b) =>
            StockClasses.WagonKind(a) == StockClasses.WagonKind(b) && (a == StockClass.FoodLiquid) == (b == StockClass.FoodLiquid);

        // The container train, for goods that may not ride in the service's own; null where the service's own has no tanks.
        TransitVehicleType m_Spare;

        /// <summary>
        /// Wagons worked at once beyond the map's edge: for liquids and gas as many as the terminal's racks take, for a tank
        /// train pumped out wagon by wagon would stand there for days; for everything else one, as at a station.
        /// </summary>
        public int PositionsBeyond(StockClass stock) => StockClasses.IsValid(stock) ? Math.Max(1, m_Beyond[(int)stock]) : 1;

        readonly int[] m_Beyond = new int[StockClasses.Count];

        /// <param name="choice">The player's train (<see cref="FreightTrains.ChoiceText"/>); empty for the game's own.</param>
        /// <param name="calendarMs">The date that says what is on sale; null for any. Callers give the start of the year, so that a loaded game chooses alike.</param>
        public static TerminalTrains Of(AssetCatalog catalog, YardTrack track, TerminalModel terminal, string choice, FreightTrackRules rules, long? calendarMs)
        {
            var trains = new TerminalTrains();
            uint classes = 0;
            for (int i = 1; i < StockClasses.Count; i++)
            {
                TransitVehicleType t = Automatic(catalog, track, terminal, (StockClass)i, rules, calendarMs);
                trains.m_Trains[i] = t;
                if (t != null) classes |= 1u << i;
                if (StockClasses.ProductOf((StockClass)i) != TankProduct.None) trains.m_Beyond[i] = terminal.PositionsOf((StockClass)i, true, 0);
            }

            uint chosen = trains.TakeChoice(catalog, track, terminal, choice, rules);
            trains.Classes = chosen != 0 ? chosen : classes;
            trains.Usual = trains.UsualOf(terminal);
            // No stock at all for this track: the container train, whether or not it can run there, as an old yard has.
            trains.m_Trains[(int)trains.Usual] ??= RailFreight.TrainOf(terminal.Figures(rules, RailFreight.LocoMetres, RailFreight.WagonMetres).Wagons);
            if (StockClasses.ProductOf(trains.Usual) != TankProduct.None)
            {
                trains.m_Spare = RailFreight.TrainOf(terminal.Figures(rules, RailFreight.LocoMetres, RailFreight.WagonMetres).Wagons);
            }

            return trains;
        }

        /// <summary>The start of the year of a date, for <see cref="Of"/>.</summary>
        public static long? YearStart(long? calendarMs) => calendarMs is long ms ? GameCalendar.ToMilliseconds(GameCalendar.YearOf(ms), 1, 1) : (long?)null;

        // The player's locomotive and wagon for every class the wagon carries; the classes, or 0 when the stock is gone or does not fit.
        uint TakeChoice(AssetCatalog catalog, YardTrack track, TerminalModel terminal, string choice, FreightTrackRules rules)
        {
            if (!FreightTrains.TryChoice(choice, out string locomotive, out string wagons)) return 0;
            CatalogAsset loco = catalog?.Find(locomotive), wagon = catalog?.Find(wagons);
            if (loco == null || !FreightTrains.IsWagon(wagon?.Definition) || !FreightTrains.Fits(loco.Definition, track) || !FreightTrains.OnTrack(wagon.Definition, track)) return 0;
            uint classes = 0;
            for (int i = 1; i < StockClasses.Count; i++)
            {
                if (!StockClasses.Fits((StockClass)i, wagon.Definition.Spec)) continue;
                m_Trains[i] = Sized(loco, wagon, terminal, rules);
                classes |= 1u << i;
            }

            return classes;
        }

        static TransitVehicleType Automatic(AssetCatalog catalog, YardTrack track, TerminalModel terminal, StockClass stock, FreightTrackRules rules, long? calendarMs)
        {
            // Containers: the game's own container train where the track is of the main lines' gauge, as every old yard sends.
            if (stock == StockClass.Box && track.Kind == RailKind.Heavy && RailRules.Current.GaugesWork(RailRules.Current.Kind(RailKind.Heavy).GaugeMm, track.GaugeMm))
            {
                return RailFreight.TrainOf(terminal.Figures(rules, RailFreight.LocoMetres, RailFreight.WagonMetres).Wagons);
            }

            CatalogAsset wagon = FreightTrains.WagonFor(catalog, track, stock, calendarMs);
            CatalogAsset loco = FreightTrains.LocomotiveFor(catalog, track, wagon, null, calendarMs);
            return loco == null ? null : Sized(loco, wagon, terminal, rules);
        }

        static TransitVehicleType Sized(CatalogAsset loco, CatalogAsset wagon, TerminalModel terminal, FreightTrackRules rules)
        {
            float locos = (float)(loco.Definition.DepthMetres * FreightTrains.LocomotivesOf(loco.Definition));
            return FreightTrains.Make(loco, wagon, terminal.Figures(rules, locos, (float)wagon.Definition.DepthMetres).Wagons);
        }

        // Of the classes it takes, the first a place there works; without any, the first it takes.
        StockClass UsualOf(TerminalModel terminal)
        {
            StockClass any = StockClass.None;
            for (int i = 1; i < StockClasses.Count; i++)
            {
                var s = (StockClass)i;
                if ((Classes & (1u << i)) == 0) continue;
                if (terminal.KgPerHour(s, true, 0) > 0 || terminal.KgPerHour(s, false, 0) > 0) return s;
                if (any == StockClass.None) any = s;
            }

            return any != StockClass.None ? any : StockClass.Box;
        }

        /// <summary>
        /// What an empty train is made up for at one end of a service (<see cref="FreightRouting.NextTrain"/>): by the goods
        /// ready there, else by those waiting at the other end; None leaves it as it is.
        /// </summary>
        public static StockClass Next(IReadOnlyList<Consignment> waiting, int line, long here, long otherEnd, ulong now) =>
            FreightRouting.NextTrain(Waiting(waiting, line, here, now), Waiting(waiting, line, otherEnd, ulong.MaxValue), null, now, OverdueSeconds * (ulong)SimConstants.TicksPerSecond);

        /// <summary>The goods waiting at a stop for a service that are ready by a tick: kilograms of each class, and since when its oldest have been.</summary>
        public static List<(StockClass stock, long kg, ulong oldest)> Waiting(IReadOnlyList<Consignment> waiting, int line, long key, ulong readyBy)
        {
            var kg = new long[StockClasses.Count];
            var oldest = new ulong[StockClasses.Count];
            for (int i = 0; waiting != null && i < waiting.Count; i++)
            {
                Consignment c = waiting[i];
                if (c.Line != line || c.BoardKey != key || c.MassKg <= 0 || c.ReadyTick > readyBy || !StockClasses.IsValid(c.Stock)) continue;
                int s = (int)c.Stock;
                if (kg[s] == 0 || c.ReadyTick < oldest[s]) oldest[s] = c.ReadyTick;
                kg[s] += c.MassKg;
            }

            var list = new List<(StockClass, long, ulong)>();
            for (int i = 0; i < kg.Length; i++)
            {
                if (kg[i] > 0) list.Add(((StockClass)i, kg[i], oldest[i]));
            }

            return list;
        }
    }
}
