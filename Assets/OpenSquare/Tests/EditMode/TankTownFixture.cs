using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A town whose firms sell and buy goods of the base game beyond the map through one freight terminal (#1363), with the
    /// terminal's own trains going to and fro: from the firms' money to the wagons, and saved whole.
    /// </summary>
    sealed class TankTown
    {
        public const long Key = 11;
        public const int Line = 1, Trains = 2, UnderWay = 900;
        const long KgPerWorkerDay = 10_000, StartCash = 50_000_000_00;

        sealed class Shuttle
        {
            public int Index;
            public bool AtEdge, Standing;
            public ulong Next;
            public TransitVehicleType Train;
            public StockClass Stock;
            public int Real = 1;
        }

        /// <summary>One train loaded with goods: what it was made up for, its wagons, and where.</summary>
        public struct Loading
        {
            public StockClass Stock;
            public TransitVehicleType Train;
            public bool AtEdge;
            public long Kg;
        }

        // Not the shared ones: a town's catalogue numbers its goods anew, and other tests go by the numbers.
        static GoodsCatalog s_Own;

        public readonly GoodsCatalog Goods = new GoodsCatalog();
        public readonly EconomyWorld World;
        public readonly BookCarrier Carrier;
        public readonly TerminalModel Work;
        public readonly TerminalTrains Sent;
        public readonly List<Loading> Loadings = new List<Loading>();
        readonly FreightRoute m_Route;
        readonly List<Shuttle> m_Shuttles = new List<Shuttle>();
        readonly string[] m_Sells, m_Buys;
        readonly FixedConnections m_Connections = new FixedConnections();

        /// <summary>How many times as fast as the trains the calendar runs (#1694). What the town saves goes by 1.</summary>
        readonly int m_Pace;

        /// <summary>
        /// Whether the firms that buy work on at the same rate for as long as they have what they use: all they make is taken off
        /// them. Else their stores are full of it after 20 days, and they close after four months without a sale.
        /// </summary>
        readonly bool m_Steady;

        ulong m_Way = UnderWay, m_Beyond;

        /// <summary>
        /// Runs the trains as the game does, in seconds: from one end of the map to the other, away beyond it before they come
        /// in again (goods handed in meanwhile come along), and one after the other.
        /// </summary>
        public void RunTrains(int way, int beyond, int headway)
        {
            m_Way = (ulong)way * SimConstants.TicksPerSecond;
            m_Beyond = (ulong)beyond * SimConstants.TicksPerSecond;
            foreach (Shuttle s in m_Shuttles) s.Next = (ulong)(s.Index * headway) * SimConstants.TicksPerSecond;
        }

        public TankTown(AssetCatalog catalog, TerminalModel work, string[] sells, string[] buys, BinaryReader saved = null, int pace = 1, bool steady = false)
        {
            m_Pace = pace;
            m_Steady = steady;
            m_Sells = sells;
            m_Buys = buys;
            Work = work;
            Goods.Add(new GoodDef { Id = "product", Cargo = CargoClass.Vehicles, WorldPriceCents = 100_00 });
            s_Own ??= ReadGoods();
            foreach (string id in sells.Concat(buys)) Goods.Add(s_Own.Good(id));
            foreach (string id in sells)
            {
                var maker = new IndustryDef { Id = "make_" + id, LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                maker.Outputs.Add(Rate(id));
                Goods.Add(maker);
            }

            foreach (string id in buys)
            {
                var user = new IndustryDef { Id = "use_" + id, LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                user.Inputs.Add(Rate(id));
                user.Outputs.Add(new GoodRate(0, 1));
                if (steady) user.MinWorkers = 2;
                Goods.Add(user);
            }

            Sent = TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
            work.Wagons = Sent.Classes;
            ExternalLinkView[] links = { FreightCity.Rail(1, FreightCity.NearEnd) };
            m_Route = FreightCity.Route(Line, FreightCity.NearEnd, work);
            Carrier = new BookCarrier(links) { Catalog = Goods };
            Carrier.Book.SetRoutes(new[] { m_Route });
            m_Connections.Set(links);
            var sites = new VirtualSites();
            World = new EconomyWorld(Goods, new FixedFiscalRules(), new EconomyServices
            {
                Households = new SyntheticHouseholds(0, new MapPoint(0, 0), 1500, 3), Sites = sites, Connections = m_Connections, Freight = Carrier, Terminals = Carrier.Rooms,
            }, 3, FreightCity.Start);
            Carrier.World = World;
            Carrier.Rooms.Pace = pace;
            foreach (string industry in sells.Select(s => "make_" + s).Concat(buys.Select(b => "use_" + b)))
            {
                Assert.That(sites.TryFindSite("industrial", 0, 100, null, new MapPoint(100, 0), out FirmSite site), Is.True);
                sites.Occupy(site.Id, 0);
                if (saved != null) continue;
                Firm f = World.Found(Goods.Industry(industry), site);
                for (int i = 0; i < 2; i++) f.Employees.Add(new Employee { PersonId = -10 - 10 * f.Id - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
                f.Cash = StartCash;
            }

            if (saved == null)
            {
                for (int i = 0; i < Trains; i++) m_Shuttles.Add(new Shuttle { Index = i, Next = (ulong)(i * 700), Train = Sent.Default });
                return;
            }

            World.Read(saved);
            Carrier.Read(saved);
            for (int n = saved.ReadInt32(); n > 0; n--)
            {
                var s = new Shuttle { Index = saved.ReadInt32(), AtEdge = saved.ReadBoolean(), Standing = saved.ReadBoolean(), Next = saved.ReadUInt64() };
                string id = saved.ReadString();
                s.Stock = (StockClass)saved.ReadByte();
                s.Train = Enumerable.Range(0, StockClasses.Count).Select(k => Sent.Train((StockClass)k)).First(t => t.Id == id);
                m_Shuttles.Add(s);
            }
        }

        // So much of a good that a firm makes or uses 20 t a day, whatever its unit weighs.
        GoodRate Rate(string id) => new GoodRate(Goods.GoodIndex(id, "test"), KgPerWorkerDay * 1_000 / Good(id).MassKgPerUnit);

        /// <summary>Takes away the way out of the map: nothing more can be bought there. The trains bring what they have.</summary>
        public void CutOff() => m_Connections.Set(new ExternalLinkView[0]);

        public Firm Seller(string id) => World.Firms[Array.IndexOf(m_Sells, id)];

        public Firm Buyer(string id) => World.Firms[m_Sells.Length + Array.IndexOf(m_Buys, id)];

        /// <summary>What a firm has earned, or spent below 0, since it was founded.</summary>
        public static long Earned(Firm f) => f.Cash - StartCash;

        public long AboardKg() => m_Shuttles.Sum(s => Carrier.Book.AboardKg(Line, s.Index));

        public byte[] Save()
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            World.Write(w);
            Carrier.Write(w);
            w.Write(m_Shuttles.Count);
            foreach (Shuttle s in m_Shuttles)
            {
                w.Write(s.Index);
                w.Write(s.AtEdge);
                w.Write(s.Standing);
                w.Write(s.Next);
                w.Write(s.Train.Id);
                w.Write((byte)s.Stock);
            }

            return stream.ToArray();
        }

        public void Hours(int hours)
        {
            for (int h = 0; h < hours; h++)
            {
                long ms = World.NowMs + EconomyMath.MsPerHour;
                Carrier.Now = (ulong)((ms - FreightCity.Start) / EconomyMath.MsPerHour * FreightCity.TicksPerHour);
                Step(Carrier.Now);
                World.Step(ms);
                if (!m_Steady) continue;
                foreach (string id in m_Buys)
                {
                    Firm f = Buyer(id);
                    f.Stock[0] = 0;
                    f.IdleMonths = 0;
                }
            }
        }

        void Step(ulong until)
        {
            RailFreightBook book = Carrier.Book;
            while (true)
            {
                Shuttle s = m_Shuttles.OrderBy(x => x.Next).ThenBy(x => x.Index).First();
                if (s.Next > until) return;
                Carrier.LorriesIn(s.Next);
                long here = s.AtEdge ? m_Route.EdgeKey : m_Route.YardKey, other = s.AtEdge ? m_Route.YardKey : m_Route.EdgeKey;
                long had = book.AboardKg(Line, s.Index), off = s.Standing ? 0 : book.KgToUnload(Line, s.Index, here);
                if (!s.Standing)
                {
                    TerminalVisit v = TerminalVisits.Call(book, Sent, s.AtEdge ? null : Work, Line, s.Index, here, other, s.Next, s.Train, s.Stock, 0, s.Real, m_Pace);
                    (s.Train, s.Stock, s.Standing, s.Real) = (v.Train, v.Stock, true, v.RealTrains);
                    Note(s, book.AboardKg(Line, s.Index) - had + off);
                    s.Next += Math.Max((ulong)v.Seconds * SimConstants.TicksPerSecond, s.AtEdge ? m_Beyond : 0);
                    continue;
                }

                TerminalVisits.LoadLate(book, Sent, Line, s.Index, here, other, s.Next, s.Train, ref s.Stock, s.Real);
                Note(s, book.AboardKg(Line, s.Index) - had);
                s.Standing = false;
                s.AtEdge = !s.AtEdge;
                s.Next += m_Way;
            }
        }

        void Note(Shuttle s, long kg)
        {
            if (kg > 0) Loadings.Add(new Loading { Stock = s.Stock, Train = s.Train, AtEdge = s.AtEdge, Kg = kg });
        }

        /// <summary>Kilograms sent and not come out again: as much as wait, ride and are on lorries.</summary>
        public void CheckNothingLost() =>
            Assert.That(Carrier.OutKg + Carrier.ReleasedKg + AboardKg() + Carrier.Book.Waiting.Sum(c => c.MassKg) + Carrier.OnLorriesKg(), Is.EqualTo(Carrier.InKg));

        /// <summary>No class has more lying there and on its way than twice its cap.</summary>
        public void CheckRoom()
        {
            var uses = new List<TerminalUse>();
            Carrier.Rooms.Uses(Work, Carrier.Now, uses);
            foreach (TerminalUse u in uses) Assert.That(u.Kg + u.OnTheWayKg, Is.LessThanOrEqualTo(2 * u.CapKg), u.Stock.ToString());
        }
    }
}
