using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A carrier for the tests of terminals and trade (#1363): goods by rail go through the freight book as the game's
    /// carrier sends them, with lorries that take a fixed time; everything by another way arrives an hour later.
    /// </summary>
    sealed class BookCarrier : IFreightCarrier, IDeliveryDays
    {
        public const int LorryTicks = 100;

        public readonly RailFreightBook Book = new RailFreightBook();
        public readonly TerminalRooms Rooms;
        public readonly List<Shipment> Sent = new List<Shipment>();
        public long InKg, OutKg, ReleasedKg;

        /// <summary>The days it says goods by road are on the way (#1694); 0: none, as at a day an hour. They come an hour later all the same.</summary>
        public int RoadDays;

        /// <summary>How long goods by any way but the trains take.</summary>
        public ulong RoadTicks = 150;

        public bool TakesDays => RoadDays > 0;

        /// <summary>How many times as fast as the traffic the calendar runs; <see cref="TerminalRooms.Pace"/> is set by itself.</summary>
        public int Pace { get; set; } = 1;

        public int DaysOnTheWay(long shipment) => m_BySea.Contains(shipment) ? ShipDays : RoadDays;

        /// <summary>The days it says goods by sea take, at every pace (#2121). They come as soon as by road all the same.</summary>
        public int ShipDays;
        readonly HashSet<long> m_BySea = new HashSet<long>();

        public int SeaDays(MapPoint link, GoodDef good, MapPoint buyer) => ShipDays;

        public ulong Now;

        /// <summary>The town it carries for: its firms' own sidings need no lorry, and their goods go on by another terminal when one closes.</summary>
        public EconomyWorld World;

        /// <summary>The goods its shipments are numbered by.</summary>
        public GoodsCatalog Catalog = FreightCity.Catalog;

        /// <summary>Loads that needed a lorry to or from a terminal.</summary>
        public int Lorries;

        /// <summary>Exports are on a lorry of their own until it is there, as in the game; else they wait for its time in the book.</summary>
        public bool ByLorry;
        readonly SortedDictionary<int, ulong> m_Lorries = new SortedDictionary<int, ulong>();
        int m_NextLorry;
        readonly Dictionary<int, MapPoint> m_RailLinks = new Dictionary<int, MapPoint>();
        readonly SortedDictionary<long, int> m_Remaining = new SortedDictionary<long, int>();
        readonly List<(ulong tick, long id)> m_Arrivals = new List<(ulong, long)>();

        public BookCarrier(IEnumerable<ExternalLinkView> links)
        {
            foreach (ExternalLinkView l in links)
            {
                if (l.Mode == TransportMode.Rail) m_RailLinks[l.Id] = l.Position;
            }

            Book.Goods = id => FreightFixtures.Goods.Good(id);
            Rooms = new TerminalRooms(Book, (int id, out MapPoint at) => m_RailLinks.TryGetValue(id, out at), () => 500);
        }

        public void Dispatch(in Shipment s)
        {
            Sent.Add(s);
            if (s.Mode == TransportMode.Sea) m_BySea.Add(s.Id);
            GoodDef good = Catalog.Goods[s.Good];
            if (s.Mode == TransportMode.Rail && RailDispatch.TryBetween(Book, s, good, good.Cargo, Now, out Consignment between))
            {
                InKg += between.MassKg;
                m_Remaining[s.Id] = 1;
                Book.Consign(between);
                return;
            }

            if (s.Mode != TransportMode.Rail || !RailDispatch.TryRoute(Book, s, good, out FreightRoute route))
            {
                Arrive(s.Id, Now + RoadTicks);
                return;
            }

            Consignment goods = RailDispatch.Goods(s, good, good.Cargo, route, Now);
            InKg += goods.MassKg;
            m_Remaining[s.Id] = 1;
            if (goods.IsImport || goods.AtSiding) Book.Consign(goods);
            else ToYard(goods);
        }

        // An export goes to its terminal by lorry.
        void ToYard(Consignment goods)
        {
            Lorries++;
            goods.ReadyTick = Now + LorryTicks;
            if (ByLorry)
            {
                m_Lorries[m_NextLorry] = Now + LorryTicks;
                Book.AddLorry(m_NextLorry++, goods);
                return;
            }

            Book.Consign(goods);
        }

        /// <summary>The lorries that are at their terminal by a tick hand in their goods.</summary>
        public void LorriesIn(ulong tick)
        {
            foreach (KeyValuePair<int, ulong> kv in new List<KeyValuePair<int, ulong>>(m_Lorries))
            {
                if (kv.Value > tick) continue;
                m_Lorries.Remove(kv.Key);
                Assert.That(Book.TakeLorry(kv.Key, out Consignment goods), Is.True);
                goods.ReadyTick = kv.Value;
                Book.Consign(goods);
            }
        }

        public long OnLorriesKg()
        {
            long kg = 0;
            foreach (int agent in Book.LorryAgents) kg += Book.TryLorry(agent, out Consignment goods) ? goods.MassKg : 0;
            return kg;
        }

        void Arrive(long id, ulong tick) => m_Arrivals.Add((tick, id));

        public void CollectDelivered(long calendarMs, List<long> deliveredIds)
        {
            LorriesIn(Now);
            var off = new List<FreightUnloaded>();
            var splits = new List<long>();
            Book.TakeUnloaded(off, splits);
            foreach (long id in splits) m_Remaining[id]++;
            foreach (FreightUnloaded u in off)
            {
                if (u.Released && u.Goods.AtSiding && RailDispatch.TryEnds(World, u.Goods, out MapPoint firm, out MapPoint link)
                    && RailDispatch.TryOnward(Book, u.Goods, Catalog.Good(u.Goods.Good), firm, link, Now, out Consignment onward))
                {
                    if (onward.IsImport) Book.Consign(onward);
                    else ToYard(onward);
                    continue;
                }

                if (u.Released) ReleasedKg += u.Goods.MassKg;
                else OutKg += u.Goods.MassKg;
                bool lorry = u.Goods.IsImport && !(!u.Released && u.Goods.AtSiding && RailDispatch.AtItsDoor(Book, u.Goods, World.Firms[u.Goods.Firm].SiteId));
                if (lorry) Lorries++;
                Arrive(u.Goods.Shipment, Math.Max(Now, u.Tick) + (lorry ? LorryTicks : 0ul));
            }

            m_Arrivals.Sort();
            while (m_Arrivals.Count > 0 && m_Arrivals[0].tick <= Now)
            {
                long id = m_Arrivals[0].id;
                m_Arrivals.RemoveAt(0);
                if (m_Remaining.TryGetValue(id, out int left) && left > 1) m_Remaining[id] = left - 1;
                else
                {
                    m_Remaining.Remove(id);
                    deliveredIds.Add(id);
                }
            }

            Rooms.Refresh(Now);
        }

        public void Write(BinaryWriter w)
        {
            Book.Write(w, RailFreightBook.BookLayout);
            w.Write(InKg);
            w.Write(OutKg);
            w.Write(ReleasedKg);
            w.Write(ByLorry);
            w.Write(m_NextLorry);
            w.Write(m_Lorries.Count);
            foreach (KeyValuePair<int, ulong> kv in m_Lorries)
            {
                w.Write(kv.Key);
                w.Write(kv.Value);
            }

            w.Write(m_Remaining.Count);
            foreach (KeyValuePair<long, int> kv in m_Remaining)
            {
                w.Write(kv.Key);
                w.Write(kv.Value);
            }

            w.Write(m_Arrivals.Count);
            foreach ((ulong tick, long id) in m_Arrivals)
            {
                w.Write(tick);
                w.Write(id);
            }
        }

        public void Read(BinaryReader r)
        {
            Book.Read(r, RailFreightBook.BookLayout);
            InKg = r.ReadInt64();
            OutKg = r.ReadInt64();
            ReleasedKg = r.ReadInt64();
            ByLorry = r.ReadBoolean();
            m_NextLorry = r.ReadInt32();
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                int agent = r.ReadInt32();
                m_Lorries[agent] = r.ReadUInt64();
            }

            for (int i = r.ReadInt32(); i > 0; i--)
            {
                long id = r.ReadInt64();
                m_Remaining[id] = r.ReadInt32();
            }

            for (int i = r.ReadInt32(); i > 0; i--)
            {
                ulong tick = r.ReadUInt64();
                m_Arrivals.Add((tick, r.ReadInt64()));
            }
        }
    }

    /// <summary>A town with a quarry that sells its gravel beyond the map and a mill that buys coal there.</summary>
    sealed class FreightCity
    {
        public static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        public const long TicksPerHour = 150;
        public static readonly MapPoint NearEnd = new MapPoint(-4_000, 0), FarEnd = new MapPoint(-9_000, 0);

        public static GoodsCatalog Catalog { get; } = MakeCatalog();

        static GoodsCatalog MakeCatalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 });
            c.Add(new GoodDef { Id = "flour", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 400_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1_000));
            c.Add(farm);
            var mill = new IndustryDef { Id = "mill", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            mill.Inputs.Add(new GoodRate(1, 40_000));
            mill.Outputs.Add(new GoodRate(2, 1));
            c.Add(mill);
            return c;
        }

        public readonly EconomyWorld World;
        public readonly BookCarrier Carrier;
        public readonly Firm Farm, Mill;
        readonly FixedConnections m_Connections = new FixedConnections();

        /// <param name="terminals">Whether the economy asks the terminals at all.</param>
        /// <param name="saved">What <see cref="Write"/> wrote, to go on from.</param>
        /// <param name="catalog">Other goods and firms, by the same two names; null: <see cref="Catalog"/>.</param>
        public FreightCity(IReadOnlyList<ExternalLinkView> links, IEnumerable<FreightRoute> routes, bool terminals = true, BinaryReader saved = null, GoodsCatalog catalog = null)
        {
            catalog ??= Catalog;
            Carrier = new BookCarrier(links) { Catalog = catalog };
            Carrier.Book.SetRoutes(routes);
            m_Connections.Set(links);
            var sites = new VirtualSites();
            World = new EconomyWorld(catalog, new FixedFiscalRules(), new EconomyServices
            {
                Households = new SyntheticHouseholds(0, new MapPoint(0, 0), 1500, 3), Sites = sites, Connections = m_Connections, Freight = Carrier, Terminals = terminals ? Carrier.Rooms : null,
            }, 3, Start);
            Carrier.World = World;
            sites.TryFindSite("natural", 0, 100, null, new MapPoint(0, 0), out FirmSite unused);
            sites.Occupy(unused.Id, 99); // a site whose id is not 0
            Farm = Open(sites, "farm", "agricultural", saved != null);
            Mill = Open(sites, "mill", "industrial", saved != null);
            if (saved == null) return;
            World.Read(saved);
            Carrier.Read(saved);
            Farm = World.Firms[0];
            Mill = World.Firms[1];
        }

        public void Write(BinaryWriter w)
        {
            World.Write(w);
            Carrier.Write(w);
        }

        Firm Open(VirtualSites sites, string industry, string landUse, bool saved)
        {
            Assert.That(sites.TryFindSite(landUse, 0, 100, null, new MapPoint(100, 0), out FirmSite site), Is.True);
            sites.Occupy(site.Id, 0);
            if (saved) return null;
            Firm f = World.Found(World.Catalog.Industry(industry), site);
            for (int i = 0; i < 2; i++) f.Employees.Add(new Employee { PersonId = -10 - 10 * f.Id - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            f.Cash = 10_000_000_00;
            return f;
        }

        /// <summary>Takes away every way out of the map.</summary>
        public void CutOff() => m_Connections.Set(new ExternalLinkView[0]);

        /// <summary>Steps the economy, with <paramref name="trains"/> up to each hour's tick first.</summary>
        public void Hours(int hours, Action<ulong> trains = null)
        {
            for (int h = 0; h < hours; h++)
            {
                long ms = World.NowMs + EconomyMath.MsPerHour;
                Carrier.Now = (ulong)((ms - Start) / EconomyMath.MsPerHour * TicksPerHour);
                trains?.Invoke(Carrier.Now);
                World.Step(ms);
            }
        }

        public static ExternalLinkView Rail(int id, MapPoint at) => new ExternalLinkView { Id = id, Mode = TransportMode.Rail, Position = at };

        public static FreightRoute Route(int line, MapPoint edge, TerminalModel work) =>
            new FreightRoute { Line = line, YardKey = work.Key, Yard = work.Gate, EdgeKey = 1_000 + line, Edge = edge, Trains = 2, Work = work };

        /// <summary>A bulk terminal with room for so many tonnes, its grab's own 60 t of them.</summary>
        public static TerminalModel Bulk(long key, int x, long tonnes) => WithStore(FreightFixtures.Terminal(key, new MapPoint(x, 0), 410f, FreightFixtures.Place(LoadingPlaceKind.BulkGrab)), tonnes - 60);

        static TerminalModel WithStore(TerminalModel t, long tonnes)
        {
            if (tonnes > 0) t.Stores.Add(FreightFixtures.Store(FreightStorageKind.Stockpile, tonnes));
            return t;
        }
    }
}
