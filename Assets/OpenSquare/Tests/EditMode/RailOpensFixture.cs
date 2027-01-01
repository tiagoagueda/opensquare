using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A town of small works with little money, supplied by road, that gets a goods terminal on a given day (#2121): the base
    /// game's goods and works, trains that run as <see cref="DeliveryTimes"/> reckons, and lorries that take as long as it says.
    /// </summary>
    sealed class RailOpensTown
    {
        /// <summary>The calendar's paces: a day, a week, a month and a quarter an hour (<see cref="TransitSampling.Factor"/>).</summary>
        public const int Day = 24, Week = 168, Month = 720, Quarter = 2160;

        /// <summary>What each works starts with: as the food works of Mill town had.</summary>
        public const long StartCash = 200_000_00;

        const int Line = 1, RoadSeconds = 300, StandSeconds = 20 * 60;
        const long Key = 11;
        static readonly MapPoint End = new MapPoint(-4_000, 0);
        static readonly string[] Works = { "food_plant", "food_plant", "brewery", "furniture_workshop" };

        sealed class Train
        {
            public int Index;
            public bool AtEdge = true;
            public ulong Leaves;
        }

        /// <summary>What some days gave.</summary>
        public sealed class Figures
        {
            /// <summary>What the works made of what their workers of the first day could, in value at outside prices.</summary>
            public long Made, Could;

            /// <summary>Days of works short of an input, of all.</summary>
            public int Short, Days;

            /// <summary>Orders from outside and their kilograms, by rail and by road.</summary>
            public int RailOrders, RoadOrders;
            public long RailKg, RoadKg;
            public double RailDays;
            public int RailCame;

            public double MadePercent => 100.0 * Made / Math.Max(1, Could);

            public double ShortPercent => 100.0 * Short / Math.Max(1, Days);
        }

        public readonly GoodsCatalog Goods = ReadGoods();
        public readonly EconomyWorld World;
        public readonly BookCarrier Carrier;
        readonly FixedConnections m_Connections = new FixedConnections();
        readonly FreightRoute m_Route;
        readonly List<Train> m_Trains = new List<Train>();
        readonly int m_Pace, m_Way, m_Beyond;
        readonly Dictionary<long, Shipment> m_OnTheWay = new Dictionary<long, Shipment>();
        readonly int[] m_Workers;
        readonly long[] m_MadeBefore;
        int m_Seen;

        /// <summary>The least cash any of the works had at the end of a day, and how many closed.</summary>
        public long LeastCash = long.MaxValue;

        public int Closed => World.Firms.Count(f => f.State != FirmState.Active);

        public RailOpensTown(int pace, int trains = 2, long cash = StartCash)
        {
            m_Pace = pace;
            TerminalModel work = Terminal(Key, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.GoodsDockRail, 4, PlaceFlags.Reefer), Place(LoadingPlaceKind.GoodsDockRoad, 4, PlaceFlags.Reefer),
                Place(LoadingPlaceKind.ContainerPad, 2, PlaceFlags.Reefer), Place(LoadingPlaceKind.LivestockRamp, 2));
            m_Route = new FreightRoute { Line = Line, YardKey = Key, Yard = work.Gate, EdgeKey = 1_001, Edge = End, Trains = trains, Work = work };
            long metres = End.DistanceTo(work.Gate);
            m_Way = (int)(metres * 1.25 / 15);
            m_Beyond = OutsideLinks.OutsideSeconds(TransitMode.Freight, RailFreight.OutsideKm);
            int headway = RollingRoadLines.HeadwaySeconds(trains, metres, m_Beyond, 2 * StandSeconds);
            for (int i = 0; i < trains; i++) m_Trains.Add(new Train { Index = i, Leaves = Ticks(i * headway) });

            Carrier = new BookCarrier(new[] { FreightCity.Rail(1, End) }) { Catalog = Goods, RoadDays = pace > Day ? Math.Max(1, DeliveryTimes.Days(RoadSeconds, pace)) : 0, RoadTicks = Ticks(RoadSeconds) };
            Carrier.Book.Goods = id => Goods.Good(id);
            m_Connections.Set(new[] { Road });
            var sites = new VirtualSites();
            World = new EconomyWorld(Goods, new FixedFiscalRules(), new EconomyServices
            {
                Households = new SyntheticHouseholds(0, new MapPoint(0, 0), 1500, 3), Sites = sites, Connections = m_Connections, Freight = Carrier, Terminals = Carrier.Rooms,
            }, 2121, FreightCity.Start);
            World.Tuning.FoundingsBase = 0;
            World.Tuning.ResidentsPerFounding = int.MaxValue;
            Carrier.World = World;
            Carrier.Rooms.Pace = pace;
            foreach (string id in Works)
            {
                IndustryDef industry = Goods.Industry(id);
                Assert.That(sites.TryFindSite(industry.LandUse, industry.PollutionClass, industry.StartWorkers * industry.FloorAreaPerWorkerM2, null, new MapPoint(600, 0), out FirmSite site), Is.True);
                Firm f = World.Found(industry, site);
                f.Cash = cash;
                for (int i = 0; i < industry.StartWorkers; i++)
                {
                    SkillLevel skill = i < industry.StartWorkers / 2 ? SkillLevel.Basic : SkillLevel.Skilled;
                    f.Employees.Add(new Employee { PersonId = -1_000 * (f.Id + 1) - i, HouseholdId = -1, Skill = skill, RegionId = -1, MonthlyWageCents = World.Tuning.StartWages[(int)skill] });
                }
            }

            m_Workers = World.Firms.Select(f => f.Workers).ToArray();
            m_MadeBefore = new long[Goods.Goods.Count];
        }

        static ExternalLinkView Road => new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = End };

        static ulong Ticks(int seconds) => (ulong)seconds * SimConstants.TicksPerSecond;

        /// <summary>The days goods by the terminal's trains are reckoned to take.</summary>
        public int RailDays => DeliveryTimes.RailDays(m_Route, World.Firms[0].Position, m_Pace);

        /// <summary>The terminal opens: from now on goods go by rail too.</summary>
        public void OpenRail()
        {
            Carrier.Book.SetRoutes(new[] { m_Route });
            Carrier.Rooms.Refresh(Carrier.Now);
            m_Connections.Set(new[] { FreightCity.Rail(1, End), Road });
        }

        public Figures Days(int days)
        {
            var figures = new Figures();
            var needs = new List<FirmNeed>();
            for (int hour = 1; hour <= days * 24; hour++)
            {
                long ms = World.NowMs + EconomyMath.MsPerHour;
                bool newMonth = Core.Calendar.GameCalendar.MonthNumber(ms) != Core.Calendar.GameCalendar.MonthNumber(World.NowMs);
                Carrier.Now = (ulong)((ms - FreightCity.Start) / EconomyMath.MsPerHour) * (ulong)(3_600 * SimConstants.TicksPerSecond / m_Pace);
                RunTrains(Carrier.Now);
                World.Step(ms);
                Note(figures);
                foreach (int good in World.Firms.SelectMany(f => f.Industry.Outputs).Select(o => o.Good).Distinct())
                {
                    long all = World.GoodsThisMonth[good].ProducedMu;
                    figures.Made += EconomyMath.Value(all - (newMonth ? 0 : m_MadeBefore[good]), Goods.Goods[good].WorldPriceCents);
                    m_MadeBefore[good] = all;
                }

                if (hour % 24 != 0) continue;
                foreach (Firm f in World.Firms)
                {
                    figures.Days++;
                    foreach (GoodRate r in f.Industry.Outputs) figures.Could += EconomyMath.Value(r.MuPerWorkerDay * m_Workers[f.Id], Goods.Goods[r.Good].WorldPriceCents);
                    LeastCash = Math.Min(LeastCash, f.Cash);
                    needs.Clear();
                    World.AddNeeds(f, needs);
                    if (f.State != FirmState.Active || needs.Exists(n => n.Kind == FirmNeedKind.Inputs)) figures.Short++;
                }
            }

            return figures;
        }

        void Note(Figures figures)
        {
            for (; m_Seen < Carrier.Sent.Count; m_Seen++)
            {
                Shipment s = Carrier.Sent[m_Seen];
                if (s.ToFirm < 0) continue;
                m_OnTheWay[s.Id] = s;
                if (s.Mode == TransportMode.Rail)
                {
                    figures.RailOrders++;
                    figures.RailKg += s.MassKg;
                }
                else
                {
                    figures.RoadOrders++;
                    figures.RoadKg += s.MassKg;
                }
            }

            foreach (long id in m_OnTheWay.Keys.Where(id => !World.TryGetShipment(id, out _)).ToList())
            {
                Shipment s = m_OnTheWay[id];
                m_OnTheWay.Remove(id);
                if (s.Mode != TransportMode.Rail) continue;
                figures.RailCame++;
                figures.RailDays += (World.NowMs - s.DispatchedMs) / (double)EconomyMath.MsPerDay;
            }
        }

        // Each train leaves an end with all that waits there, and unloads at the other.
        void RunTrains(ulong until)
        {
            RailFreightBook book = Carrier.Book;

            while (true)
            {
                Train t = m_Trains.OrderBy(x => x.Leaves).ThenBy(x => x.Index).First();
                if (t.Leaves > until) return;
                long here = t.AtEdge ? m_Route.EdgeKey : Key, there = t.AtEdge ? Key : m_Route.EdgeKey;
                book.Load(Line, t.Index, here, t.Leaves, long.MaxValue / 4);
                ulong done = t.Leaves + Ticks(m_Way + StandSeconds);
                book.Unload(Line, t.Index, there, done, m_Pace);
                t.AtEdge = !t.AtEdge;
                t.Leaves = done + (t.AtEdge ? Ticks(Math.Max(0, m_Beyond - StandSeconds)) : 0);
            }
        }

        public static string Text(string what, Figures f) => string.Format(CultureInfo.InvariantCulture,
            "{0}: made {1:0} %, short {2:0} %, rail {3} orders {4} t, {5:0} days ({6} came), road {7} orders {8} t", what, f.MadePercent, f.ShortPercent, f.RailOrders, f.RailKg / 1000,
            f.RailDays / Math.Max(1, f.RailCame), f.RailCame, f.RoadOrders, f.RoadKg / 1000);

        public string CashText() => "cash " + string.Join(" ", World.Firms.Select(f => (f.Cash / 100_000).ToString(CultureInfo.InvariantCulture) + "k/" + f.Workers + (f.State == FirmState.Active ? "" : "†")));
    }
}
