using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Measures what the pace of the calendar does to goods by road (#1783): a small town with the shipped goods, its farms,
    /// works and shops supplied by the game's own lorries on real streets, at a day an hour and at a month an hour. Writes the
    /// days on the way, the works short of inputs and what the households buy outside. It records and does not judge: it holds
    /// whatever the figures are. The same for the town on an island, with all from outside by cargo ship, and for a refinery and
    /// a fuel station on oil pipelines (#1694).
    /// </summary>
    [Category(Benchmark.Category)]
    [Category(TestCategories.Slow)]
    public class RoadDeliveryDaysBenchmarks
    {
        /// <summary>Days the town runs before anything is counted (it opens with empty stores), and days counted.</summary>
        const int WarmUpDays = 30, MeasuredDays = 30;

        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        /// <summary>The town's firms: what they are and where, 1 to 3 km from the road in at the west edge.</summary>
        static readonly (string industry, int x, int z)[] Firms =
        {
            ("arable_farm", 1_600, 700), ("livestock_farm", 1_600, 100), ("market_garden", 2_000, 700),
            ("food_plant", 2_800, 400), ("brewery", 2_800, 700), ("sawmill", 2_800, 100), ("furniture_workshop", 3_000, 400), ("goods_factory", 3_000, 700),
            ("supermarket", 2_400, 400), ("general_store", 2_400, 200),
        };

        /// <summary>How goods come from outside.</summary>
        public enum Supply
        {
            Road,
            Sea,

            /// <summary>Crude oil and fuel by pipeline to <see cref="OilFirms"/>, the rest by road.</summary>
            Pipeline,
        }

        static readonly (string industry, int x, int z)[] OilFirms = { ("refinery", 2_800, 400), ("fuel_station", 2_400, 400) };

        const int SeaLink = (2 << 20) + 3;

        [TearDown]
        public void TearDown() => EconomySession.Reset();

        [Test]
        [Timeout(TestTimeouts.Slow)]
        public void ATownSuppliedByRoad([Values(CalendarPace.DayPerHour, CalendarPace.MonthPerHour)] CalendarPace pace)
        {
            Figures f = Measure(Goods(), pace);
            TestContext.Out.WriteLine(f.ToString());
            Assert.That(f.Days, Is.Not.Empty, "goods came");
            Assert.That(f.ByEstimate, Is.Zero, "and all of them were driven");
            Assert.That(f.WorksDays, Is.GreaterThan(0));
            Assert.That(f.BoughtCents, Is.GreaterThan(0), "the households bought something");
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        public void ATownSuppliedByShip([Values(CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour)] CalendarPace pace)
        {
            // Ships come weeks apart, so it runs longer before and while it is counted.
            TestContext.Out.WriteLine(Measure(Goods(), pace, Supply.Sea, 90, 60).ToString());
        }

        [Test]
        [Timeout(TestTimeouts.Slow)]
        public void ARefineryOnAPipeline([Values(CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour)] CalendarPace pace)
        {
            TestContext.Out.WriteLine(Measure(Goods(), pace, Supply.Pipeline).ToString());
        }

        /// <summary>The text of the base game's goods.lua.</summary>
        public static string Goods() => File.ReadAllText(Path.Combine(Core.Modding.ModPaths.BasePackagesFolder, "core.economy", "economy", "goods.lua"));

        /// <summary>What the measured days gave.</summary>
        public sealed class Figures
        {
            public CalendarPace Pace;

            /// <summary>Calendar days on the way of each shipment that came to a firm, with its kilograms, from a firm in town or from outside.</summary>
            public readonly List<(double days, long kg, bool fromOutside)> Days = new List<(double, long, bool)>();

            /// <summary>The same for those that came by pipeline.</summary>
            public readonly List<(double days, long kg, bool fromOutside)> Piped = new List<(double, long, bool)>();
            public int StillOnTheWay, ByEstimate;

            /// <summary>Days of works with workers that use goods, and those of them short of an input (<see cref="FirmNeedKind.Inputs"/>).</summary>
            public int WorksDays, ShortDays;

            /// <summary>What each industry made of what its workers could, in value at outside prices.</summary>
            public readonly SortedDictionary<string, (long made, long could)> Output = new SortedDictionary<string, (long, long)>(StringComparer.Ordinal);

            /// <summary>What the households bought of the goods the town's shops sell, at outside prices, and how much of it in those shops.</summary>
            public long BoughtCents, InTownCents;

            /// <summary>Goods and days of shops with nothing of that good left at the end of the day, of all.</summary>
            public int EmptyShelves, Shelves;

            public override string ToString()
            {
                var t = new StringBuilder();
                void Line(string format, params object[] args) => t.AppendLine("[deliveries] " + Pace + ": " + string.Format(CultureInfo.InvariantCulture, format, args));
                void Way(string what, IEnumerable<(double days, long kg, bool fromOutside)> of)
                {
                    double[] d = of.Select(x => x.days).OrderBy(x => x).ToArray();
                    if (d.Length == 0) return;
                    Line("days on the way, {0}: median {1:0.0}, mean {2:0.0}, one in ten over {3:0.0}, longest {4:0.0}; {5} shipments", what, d[d.Length / 2], d.Average(), d[d.Length * 9 / 10], d[d.Length - 1], d.Length);
                }

                Way("all", Days);
                Way("from a firm in town", Days.Where(x => !x.fromOutside));
                Way("from outside", Days.Where(x => x.fromOutside));
                Way("by pipeline", Piped);
                Way("up to 1.4 t", Days.Where(x => x.kg <= Deliveries.PayloadKg(DeliveryVehicle.Van)));
                Way("1.4 to 9 t", Days.Where(x => x.kg > Deliveries.PayloadKg(DeliveryVehicle.Van) && x.kg <= Deliveries.PayloadKg(DeliveryVehicle.RigidLorry)));
                Way("over 9 t", Days.Where(x => x.kg > Deliveries.PayloadKg(DeliveryVehicle.RigidLorry)));
                Line("still on the way at the end: {0}", StillOnTheWay);
                Line("works short of an input: {0} of {1} days ({2:0} %)", ShortDays, WorksDays, 100.0 * ShortDays / Math.Max(1, WorksDays));
                foreach (KeyValuePair<string, (long made, long could)> o in Output) Line("{0} made {1:0} % of what its workers could", o.Key, 100.0 * o.Value.made / Math.Max(1, o.Value.could));
                Line("all works made {0:0} %", 100.0 * Output.Values.Sum(o => (double)o.made) / Math.Max(1, Output.Values.Sum(o => (double)o.could)));
                Line("households bought {0:0} % outside of the goods the town's shops sell", 100.0 * (BoughtCents - InTownCents) / Math.Max(1, BoughtCents));
                Line("empty shelves at the day's end: {0} of {1} ({2:0} %)", EmptyShelves, Shelves, 100.0 * EmptyShelves / Math.Max(1, Shelves));
                return t.ToString();
            }
        }

        /// <summary>The game's own carrier, with a note of when each shipment to a firm left and came.</summary>
        sealed class TimedCarrier : IFreightCarrier, IDeliveryDays
        {
            readonly IFreightCarrier m_Carrier;
            public readonly Dictionary<long, Shipment> OnTheWay = new Dictionary<long, Shipment>();
            public Action<Shipment, long> Came;

            public TimedCarrier(IFreightCarrier carrier) => m_Carrier = carrier;

            public void Dispatch(in Shipment shipment)
            {
                if (shipment.ToFirm >= 0) OnTheWay[shipment.Id] = shipment;
                m_Carrier.Dispatch(shipment);
            }

            public int Pace => ((IDeliveryDays)m_Carrier).Pace;

            public bool TakesDays => ((IDeliveryDays)m_Carrier).TakesDays;

            public int DaysOnTheWay(long shipment) => ((IDeliveryDays)m_Carrier).DaysOnTheWay(shipment);

            public int SeaDays(MapPoint link, GoodDef good, MapPoint buyer) => ((IDeliveryDays)m_Carrier).SeaDays(link, good, buyer);

            public void CollectDelivered(long calendarMs, List<long> deliveredIds)
            {
                int before = deliveredIds.Count;
                m_Carrier.CollectDelivered(calendarMs, deliveredIds);
                for (int i = before; i < deliveredIds.Count; i++)
                {
                    if (!OnTheWay.TryGetValue(deliveredIds[i], out Shipment s)) continue;
                    OnTheWay.Remove(s.Id);
                    Came?.Invoke(s, calendarMs);
                }
            }
        }

        /// <summary>Runs the town at a pace; <paramref name="goods"/> is the text of goods.lua, <paramref name="seaMetres"/> the voyage in the map (0: as where nothing says), <paramref name="mostDays"/> how far firms order ahead at most (0: as the game does).</summary>
        public static Figures Measure(string goods, CalendarPace pace, Supply by = Supply.Road, int warmUpDays = WarmUpDays, int measuredDays = MeasuredDays, long seaMetres = 0, int mostDays = 0)
        {
            var catalog = new GoodsCatalog();
            EconomyContent.AddSource(catalog, "core.economy", goods, "economy/goods.lua", SimClock.Create(42, Start));

            // The same workers all the time, so that only the deliveries differ.
            foreach (IndustryDef i in catalog.Industries) i.MinWorkers = i.MaxWorkers = i.StartWorkers;

            TrafficNetwork streets = GridNetwork.Build(new GridNetwork.Options { Columns = 9, Rows = 3, BlockSize = 400f, FourWayControl = IntersectionControl.Signal });
            var traffic = new TrafficSim(streets);
            ulong tick = 0;
            int msPerTick = GameCalendar.MsPerTick(pace);
            var lorries = new TrafficFreightCarrier(() => traffic, () => tick) { Calendar = () => (tick, Start + (long)tick * msPerTick, msPerTick) };
            var carrier = new TimedCarrier(lorries);

            var sites = new VirtualSites();
            var links = new FixedConnections();
            var way = new List<ExternalLinkView>();
            var gate = new MapPoint(0, 400);
            OilPipelines pipes = null;
            if (by == Supply.Sea)
            {
                // A port with one cargo berth at the west edge of the streets, its sea link at it. Milk comes too, as it does where there are food tanks.
                way.Add(new ExternalLinkView { Id = SeaLink, Mode = TransportMode.Sea, Position = gate, CapacityKgPerDay = SeaLinkCapacity.KgPerCargoBerthPerDay, CommutersPerDay = -1, FoodGrade = true });
                lorries.CargoPorts = () => new[] { CargoPort.At(gate, 1) };
                lorries.SeaMetres = (link, port) => seaMetres;
            }
            else
            {
                way.Add(new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = gate });
            }

            if (by == Supply.Pipeline)
            {
                pipes = new OilPipelines();
                pipes.SetBounds(new MapPoint(0, -2_000), new MapPoint(10_000, 8_000));
                foreach ((string type, int firm) in new[] { ("oil.crude_300", 0), ("oil.products_250", 1) })
                    Assert.That(pipes.Build(type, new MapPoint(0, OilFirms[firm].z), new MapPoint(OilFirms[firm].x, OilFirms[firm].z), 0, out string reason), Is.Not.Null, reason);
                pipes.GetLinks(way);
            }

            links.Set(way);
            EconomySession.Reset();
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            EconomySession.Services.Households = new SyntheticHouseholds(300, new MapPoint(2_400, 400), 800, 1783);
            EconomySession.Services.Sites = sites;
            EconomySession.Services.Connections = links;
            EconomySession.Services.Freight = carrier;
            EconomySession.Services.Pipelines = pipes;
            EconomyWorld world = EconomySession.Start(1783, Start, true);
            if (mostDays > 0) world.Tuning.MostDeliveryDays = mostDays;
            world.Tuning.FoundingsBase = 0; // no other firms open
            world.Tuning.ResidentsPerFounding = int.MaxValue;
            foreach ((string industry, int x, int z) in by == Supply.Pipeline ? OilFirms : Firms)
            {
                IndustryDef def = catalog.Industry(industry);
                Assert.That(sites.TryFindSite(def.LandUse, def.PollutionClass, def.StartWorkers * def.FloorAreaPerWorkerM2, null, new MapPoint(x, z), out FirmSite site), Is.True, industry);
                world.Found(def, site).Cash = 10_000_000_00; // money is never what stops an order
            }

            var figures = new Figures { Pace = pace };
            bool counting = false;
            carrier.Came = (s, ms) =>
            {
                if (!counting) return;
                (double days, long kg, bool fromOutside) came = ((ms - s.DispatchedMs) / (double)EconomyMath.MsPerDay, s.MassKg, s.FromFirm < 0);
                figures.Days.Add(came);
                if (s.Mode == TransportMode.Pipeline) figures.Piped.Add(came);
            };

            List<Firm> shops = world.Firms.Where(f => f.Industry.Kind == IndustryKind.Retail).ToList();
            List<Firm> works = world.Firms.Where(f => f.Industry.Kind != IndustryKind.Retail).ToList();
            int[] onSale = shops.SelectMany(f => f.Industry.Sells).Distinct().ToArray();
            int n = catalog.Goods.Count;
            var boughtBefore = new long[n];
            var madeBefore = new long[n];
            var soldBefore = shops.Select(_ => new long[n]).ToArray();
            var needs = new List<FirmNeed>();
            int ticksPerHour = (int)(EconomyMath.MsPerHour / msPerTick);
            for (int hour = 1; hour <= (warmUpDays + measuredDays) * 24; hour++)
            {
                for (int i = 0; i < ticksPerHour; i++) traffic.Step(++tick);
                counting = hour > warmUpDays * 24;
                int estimatedBefore = lorries.Stats.Estimated;
                long now = Start + hour * EconomyMath.MsPerHour;
                bool newDay = hour % 24 == 0, newMonth = GameCalendar.MonthNumber(now) != GameCalendar.MonthNumber(now - EconomyMath.MsPerHour);
                world.Step(now);

                // The hour's part of the counts that start again each day or each month.
                foreach (int g in onSale)
                {
                    long all = world.GoodsThisMonth[g].SoldToHouseholdsMu, part = all - (newMonth ? 0 : boughtBefore[g]);
                    boughtBefore[g] = all;
                    if (counting) figures.BoughtCents += EconomyMath.Value(part, catalog.Goods[g].WorldPriceCents);
                    for (int s = 0; s < shops.Count; s++)
                    {
                        long sold = shops[s].SoldToday[g], here = sold - (newDay ? 0 : soldBefore[s][g]);
                        soldBefore[s][g] = sold;
                        if (counting) figures.InTownCents += EconomyMath.Value(here, catalog.Goods[g].WorldPriceCents);
                    }
                }

                foreach (Firm f in works)
                {
                    foreach (GoodRate r in f.Industry.Outputs)
                    {
                        // Each good has one maker here, so what was made of it is that firm's.
                        long all = world.GoodsThisMonth[r.Good].ProducedMu, part = all - (newMonth ? 0 : madeBefore[r.Good]);
                        madeBefore[r.Good] = all;
                        if (!counting) continue;
                        figures.Output.TryGetValue(f.Industry.Id, out (long made, long could) o);
                        long price = catalog.Goods[r.Good].WorldPriceCents;
                        o.made += EconomyMath.Value(part, price);
                        if (hour % 24 == 23) o.could += EconomyMath.Value(r.MuPerWorkerDay * f.Workers, price);
                        figures.Output[f.Industry.Id] = o;
                    }
                }

                if (!counting) continue;
                figures.ByEstimate += lorries.Stats.Estimated - estimatedBefore;
                if (hour % 24 != 23) continue;
                foreach (Firm f in works)
                {
                    if (f.Workers == 0 || f.Industry.Inputs.All(r => catalog.Goods[r.Good].IsService)) continue;
                    figures.WorksDays++;
                    needs.Clear();
                    world.AddNeeds(f, needs);
                    if (needs.Exists(need => need.Kind == FirmNeedKind.Inputs)) figures.ShortDays++;
                }

                foreach (Firm f in shops)
                {
                    foreach (int g in f.Industry.Sells)
                    {
                        figures.Shelves++;
                        if (f.Stock[g] <= 0) figures.EmptyShelves++;
                    }
                }
            }

            figures.StillOnTheWay = carrier.OnTheWay.Count;
            return figures;
        }
    }
}
