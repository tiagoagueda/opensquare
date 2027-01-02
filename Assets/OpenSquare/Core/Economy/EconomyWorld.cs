using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Economy
{
    /// <summary>The systems the economy talks to. Each starts as a stand-in until the real one is set.</summary>
    public sealed class EconomyServices
    {
        public IHouseholdDirectory Households = new NoHouseholds();
        public IFirmSites Sites = new VirtualSites();
        public IFreightCarrier Freight = new DirectFreight();
        public ITravelTimes Travel = new StraightLineTravel();
        public ISiteServices Utilities = new AllServices();
        /// <summary>Utility bills for households and firms; nobody is billed until the utilities meter them.</summary>
        public IUtilityBilling Bills = new NoUtilityBills();
        /// <summary>Null until the networks report their connections (the simulation fills it from roads at the map edge).</summary>
        public IExternalConnections Connections;
        /// <summary>Null: extraction sites never run out (issue #134; the simulation sets the map's deposits).</summary>
        public INaturalResources Resources;
        /// <summary>Null: property taxes are the town's rate everywhere (issue #319: districts' property tax policies set it).</summary>
        public ITaxZones TaxZones;
        /// <summary>Null: nobody lets homes, so only households pay property tax on them (issue #1781; the simulation sets the buildings' owners).</summary>
        public IHomeOwners HomeOwners;
        /// <summary>Null: no oil pipelines (issue #255; the simulation sets the city's <see cref="OilPipelines"/>).</summary>
        public IPipelines Pipelines;
        /// <summary>Null: rail links take every good without limit (#1363; the simulation sets the city's freight terminals).</summary>
        public Freight.IFreightTerminals Terminals;
        /// <summary>Null: no firm has a railway siding of its own to pay for (#1363).</summary>
        public Freight.IFirmSidings Sidings;
        /// <summary>Null: airports trade by their runways alone (#1421; the simulation sets the trade of those with a cargo shed).</summary>
        public Transit.IAirTrade Air;
        /// <summary>What the hotels on airport land let the night that starts on a day (#1728; the simulation asks the airports). Null: there are none.</summary>
        public Func<int, RoomsLet> AirportRooms;
    }

    /// <summary>Something the player should hear about, turned into a notification by the simulation layer.</summary>
    public readonly struct EconomyEvent
    {
        /// <summary>0 info, 1 notable, 2 warning, 3 critical.</summary>
        public readonly int Importance;
        public readonly string Title;
        public readonly string Body;
        public readonly MapPoint? Where;

        /// <summary>Values for the {0}, {1}... in <see cref="Title"/> and <see cref="Body"/>, which are English format strings.</summary>
        public readonly object[] Args;

        /// <summary>What the notification warns of, for the auto-pause rules (issue #709).</summary>
        public readonly Notifications.AlertKind Alert;

        public EconomyEvent(Notifications.AlertKind alert, int importance, string title, string body, MapPoint? where, object[] args)
            : this(importance, title, body, where, args)
        {
            Alert = alert;
        }

        public EconomyEvent(int importance, string title, string body, MapPoint? where, params object[] args)
        {
            Alert = Notifications.AlertKind.None;
            Importance = importance;
            Title = title;
            Body = body;
            Where = where;
            Args = args ?? Array.Empty<object>();
        }
    }

    /// <summary>Numbers that shape behaviour. Defaults are realistic for a European town.</summary>
    public sealed class EconomyTuning
    {
        /// <summary>Monthly income per person the household demand figures are set for, in cents.</summary>
        public long ReferenceIncomePerPersonCents = 1_100_00;
        public int InputStockDays = 4;

        /// <summary>
        /// An extraction site slows over its last year of deposits in reach and
        /// stops when it could work at less than this share of its rate,
        /// thousandths (issue #134): what is left does not pay to dig.
        /// </summary>
        public int ExhaustedPermille = 50;
        public int RetailStockDays = 5;

        /// <summary>Firms order for the days their goods are on the way too (#1694), up to this many: what they pay ahead stays within reason.</summary>
        public int MostDeliveryDays = 60;
        public int StorageDays = 20;
        public int ExportAboveStockDays = 6;
        public long MaxShoppingDistanceM = 6_000;
        public int MaxCommuteSeconds = 45 * 60;

        /// <summary>Residents working in a region (issue #302): the trip beyond the map edge, and the longest whole trip they take.</summary>
        public int OutCommuteBeyondEdgeSeconds = 15 * 60;
        public int MaxOutCommuteSeconds = 60 * 60;

        /// <summary>Freight: cost per tonne and kilometre by mode, in cents, and handling per tonne.</summary>
        public long[] FreightCentsPerTonneKm = { 12, 5, 2, 150, 2 };
        public long HandlingCentsPerTonne = 500;

        /// <summary>Road distance over straight distance, in thousandths.</summary>
        public int DetourMilli = 1300;

        /// <summary>Monthly starting wages by skill, in cents (Portugal-like, 2026).</summary>
        public long[] StartWages = { 1_000_00, 1_400_00, 2_200_00, 3_500_00 };

        /// <summary>Most a wage moves in a month, in bp.</summary>
        public int MaxWageStepBp = 300;

        /// <summary>Households pay this markup on goods bought outside the municipality (travel, delivery), in bp.</summary>
        public int OutsideShoppingMarkupBp = 3500;

        /// <summary>Most new firms in a month: a base plus one per this many residents.</summary>
        public int FoundingsBase = 2;
        public int ResidentsPerFounding = 1500;

        /// <summary>
        /// Monthly chance, in bp, that an extraction firm opens on a deposit ready for it: under a permit,
        /// with empty premises over it and the workers to staff it (#619). The permit is the city asking for it.
        /// </summary>
        public int ReadyDepositFoundingBp = 5000;

        /// <summary>Private construction (issue #276): hours of building work per square metre of floor, in milli-hours.</summary>
        public long ConstructionMilliHoursPerM2 = 15_000;

        /// <summary>Hours of work building firms from outside the municipality take on a day, in milli-hours (8000 h: a thousand workers).</summary>
        public long OutsideBuildersMuPerDay = 8_000_000;

        /// <summary>What outside builders charge over the outside price (travel, lodging), in bp.</summary>
        public int OutsideBuildersMarkupBp = 2500;
    }

    /// <summary>
    /// The economy of one game. Inside the governed municipality every firm
    /// and household is an agent: firms hold stock, set prices, hire, buy
    /// inputs and ship goods; households earn wages and shop. Outside, regions
    /// are summed markets that trade through real links.
    ///
    /// <para>Plain C#, deterministic: driven once per calendar hour by the
    /// simulation (<c>EconomySystem</c>), changed by the player only through
    /// commands. Each hour a 1/24 slice of firms and households acts, so
    /// trips and shipments spread over the day.</para>
    /// </summary>
    public sealed partial class EconomyWorld
    {
        public const int Slices = 24;
        const uint StreamFounding = 0xEC0F0001u;
        const uint StreamShopping = 0xEC0F0002u;
        const uint StreamGrants = 0xEC0F0003u;

        readonly List<Firm> m_Firms = new List<Firm>();
        readonly List<ExternalRegion> m_Regions = new List<ExternalRegion>();
        readonly List<ExternalLink> m_Links = new List<ExternalLink>();
        readonly Dictionary<long, Shipment> m_InTransit = new Dictionary<long, Shipment>();

        /// <summary>Goods sold beyond the map, until the carrier says they left it (#1358). For the goods lens only and never saved: a loaded game knows them again from its next sales.</summary>
        readonly Dictionary<long, Shipment> m_Leaving = new Dictionary<long, Shipment>();
        readonly List<long> m_Delivered = new List<long>();
        readonly List<HouseholdView> m_Households = new List<HouseholdView>();
        readonly List<LetHomes> m_LetHomes = new List<LetHomes>();
        readonly List<JobSeeker> m_Seekers = new List<JobSeeker>();
        readonly List<EconomyEvent> m_Events = new List<EconomyEvent>();
        readonly List<ExternalLinkView> m_LinkViews = new List<ExternalLinkView>();
        List<Firm>[] m_Offering;
        bool m_OfferingDirty = true;
        long m_NextShipmentId = 1;
        long m_NextInCommuterId = 1;
        long m_LastHour = long.MinValue;
        bool m_DayStarted;
        int m_ConnectionsVersion = int.MinValue;
        GoodStats[] m_ThisMonth;
        GoodStats[] m_LastMonth;

        public GoodsCatalog Catalog { get; }
        public EconomyServices Services { get; }
        public EconomyTuning Tuning { get; } = new EconomyTuning();
        /// <summary>The municipal budget: the governed municipality's, or while a neighbour's command applies the neighbour's own (<see cref="BudgetScope"/>, issue #442).</summary>
        public MunicipalBudget Budget => BudgetScope.Override ?? HomeBudget;

        /// <summary>The governed municipality's budget, whatever <see cref="BudgetScope"/> says.</summary>
        public MunicipalBudget HomeBudget { get; }

        /// <summary>The home budget's balance day by day and its big movements, for the treasury view (issue #415). Saved with the economy (version 13).</summary>
        public TreasuryHistory Treasury { get; } = new TreasuryHistory();
        public uint Seed { get; }
        public long NowMs { get; private set; }

        /// <summary>
        /// The unlimited-resources cheat: every site counts as reaching every
        /// natural resource, so quarries, clay pits, mines, oil fields,
        /// forestry and fisheries can open wherever their land use allows, and
        /// they take nothing out of the deposits (issue #134). Not saved here: the simulation sets it from the game's setup.
        /// </summary>
        public bool UnlimitedResources { get; set; }

        /// <summary>
        /// The hour's weather, as the economy feels it (issue #339), in
        /// thousandths: farm field work (<c>WeatherEffects.FieldWorkPermille</c>)
        /// and households' spending on what is not essential
        /// (<c>DiscretionarySpendingPermille</c>). Not saved here: the
        /// simulation sets them each hour from the saved weather. 1000, fair
        /// weather, when there is none.
        /// </summary>
        public int WeatherFieldWorkPermille { get; set; } = 1000;

        public int WeatherSpendingPermille { get; set; } = 1000;

        /// <summary>
        /// The work fishing boats can do at sea this hour, thousandths
        /// (<c>WeatherEffects.SeaWorkPermille</c>, issue #218): gales keep the
        /// fleets in. Not saved here, like the others.
        /// </summary>
        public int WeatherSeaWorkPermille { get; set; } = 1000;

        readonly Dictionary<int, int> m_FarmYields = new Dictionary<int, int>();

        /// <summary>
        /// What each farm's fields yield (issue #310), thousandths of a farm on
        /// prime farmland in a good year, by site id: agricultural producers
        /// there make that share of their usual output. Sites not listed (no
        /// fields) make all of it. Not saved here: the simulation sets them
        /// from the saved fields (<c>FarmFields.FarmYieldPermille</c>).
        /// </summary>
        public void SetFarmYields(IEnumerable<KeyValuePair<int, int>> yields)
        {
            m_FarmYields.Clear();
            if (yields == null) return;
            foreach (KeyValuePair<int, int> y in yields) m_FarmYields[y.Key] = Math.Max(0, y.Value);
        }

        /// <summary>The fields' yield at a farm site, thousandths, or -1 when it has none (<see cref="SetFarmYields"/>).</summary>
        public int FarmYieldPermille(int siteId) => m_FarmYields.TryGetValue(siteId, out int y) ? y : -1;

        /// <summary>The natural resource a site must reach for the industry, or null (none, or the cheat is on).</summary>
        public string ResourceNeeded(IndustryDef industry) => UnlimitedResources ? null : industry.Resource;

        public IReadOnlyList<Firm> Firms => m_Firms;
        public IEnumerable<Firm> ActiveFirms => m_Firms.Where(f => f.State == FirmState.Active);

        /// <summary>Budget line of the rents firms pay for premises the city lets inside its own assets (#418, <see cref="FirmSite.CityLandlord"/>).</summary>
        public const string CityRentLine = "assets:rents";
        public IReadOnlyList<ExternalRegion> Regions => m_Regions;
        public IReadOnlyList<ExternalLink> Links => m_Links;
        public int ShipmentsInTransit => m_InTransit.Count;

        /// <summary>Shipments still on their way, by id: to firms, and those leaving the map (read only; for the cargo flow lens, #723, #1358).</summary>
        public IEnumerable<Shipment> ShipmentsOnTheWay => m_InTransit.Values.Concat(m_Leaving.Values).OrderBy(s => s.Id);

        /// <summary>A shipment to a firm still on its way, by id (what a delivery vehicle carries; read only).</summary>
        public bool TryGetShipment(long id, out Shipment shipment) => m_InTransit.TryGetValue(id, out shipment);

        public SkillMarket[] Labour { get; } = new SkillMarket[GoodDef.SkillCount];

        /// <summary>This month so far, and last month, per good.</summary>
        public IReadOnlyList<GoodStats> GoodsThisMonth => m_ThisMonth;
        public IReadOnlyList<GoodStats> GoodsLastMonth => m_LastMonth;

        /// <summary>Firms founded and closed, all game.</summary>
        public int Founded { get; private set; }
        public int Closed { get; private set; }

        /// <summary>Things the player should hear about since the last <see cref="DrainEvents"/>.</summary>
        public IReadOnlyList<EconomyEvent> PendingEvents => m_Events;

        public EconomyWorld(GoodsCatalog catalog, IFiscalRules rules, EconomyServices services, uint seed, long calendarMs)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Services = services ?? new EconomyServices();
            Seed = seed;
            NowMs = calendarMs;
            m_LastHour = EconomyMath.HourNumber(calendarMs);
            HomeBudget = new MunicipalBudget(rules, calendarMs)
            {
                MinimumDebtLimitCents = Math.Max(0, rules.StartingCashCents),
            };
            Treasury.LargeCents = Math.Max(100_00, rules.StartingCashCents / 200);
            HomeBudget.Moved = (line, cents) => Treasury.NoteMovement((int)GameCalendar.DayNumber(NowMs), line, cents);
            HomeBudget.Notify = (importance, title, body, args) => m_Events.Add(new EconomyEvent(importance, title, body, null, args));
            HomeBudget.NotifyBankruptcyWarning = (importance, title, body, args) =>
                m_Events.Add(new EconomyEvent(Notifications.AlertKind.BankruptcyWarning, importance, title, body, null, args));
            int n = catalog.Goods.Count;
            m_ThisMonth = new GoodStats[n];
            m_LastMonth = new GoodStats[n];
            for (int s = 0; s < Labour.Length; s++)
            {
                Labour[s].WageCents = Math.Max(Tuning.StartWages[s], rules.MinimumWageMonthCents);
            }

            AddRegion(new ExternalRegion { Name = "Outside world", Kind = RegionKind.OutsideWorld });
        }

        // ---------------- Regions and links ----------------

        /// <summary>Adds a summed region. Its prices start at world prices; set them, the daily limits and commuters after.</summary>
        public ExternalRegion AddRegion(ExternalRegion region)
        {
            int n = Catalog.Goods.Count;
            region.Id = m_Regions.Count;
            region.Price = Catalog.Goods.Select(g => g.WorldPriceCents).ToArray();
            bool world = region.Kind == RegionKind.OutsideWorld;
            region.DemandMuPerDay = Enumerable.Repeat(world ? long.MaxValue : 0L, n).ToArray();
            region.SupplyMuPerDay = Enumerable.Repeat(world ? long.MaxValue : 0L, n).ToArray();
            region.BoughtToday = new long[n];
            region.SoldToday = new long[n];
            if (!world)
            {
                // A neighbouring district trades in proportion to its residents and jobs (half its residents when not given).
                int population = region.Population;
                int jobs = region.Jobs != 0 ? region.Jobs : Math.Max(population, 0) / 2;
                region.Population = 0;
                Array.Clear(region.CommutersAvailable, 0, region.CommutersAvailable.Length);
                ScaleRegion(region, population, jobs);
                for (int s = 0; s < GoodDef.SkillCount; s++) region.WageCents[s] = Labour[s].WageCents;
            }

            m_Regions.Add(region);
            if (region.Territory != 0) AssignLinkRegions();
            return region;
        }

        void RefreshLinks()
        {
            IExternalConnections c = Services.Connections;
            IPipelines pipes = Services.Pipelines;
            if (c == null && pipes == null) return;
            // Oil pipelines' ends at the map edge are links too (issue #255); without any the version is the networks' alone.
            int version = c?.Version ?? 0;
            if (pipes != null && pipes.Version != 0) version = unchecked(version * 397 + pipes.Version);
            if (version == m_ConnectionsVersion) return;
            m_ConnectionsVersion = version;
            m_LinkViews.Clear();
            c?.GetLinks(m_LinkViews);
            pipes?.GetLinks(m_LinkViews);
            // Keep what links that stay carried today.
            var usedToday = new Dictionary<int, long>();
            foreach (ExternalLink l in m_Links) usedToday[l.Id] = l.UsedKgToday;
            m_Links.Clear();
            foreach (ExternalLinkView v in m_LinkViews.OrderBy(v => v.Id))
            {
                if (v.RegionId < 0 || v.RegionId >= m_Regions.Count) continue;
                usedToday.TryGetValue(v.Id, out long used);
                m_Links.Add(new ExternalLink { View = v, UsedKgToday = used });
            }

            AssignLinkRegions();
        }

        /// <summary>
        /// The link an in-commuter from a region comes in by to work at a place: the
        /// nearest in a straight line of that region's links that carry commuters
        /// (ties to the lower id), or null. A pure function of the links, so the
        /// counts it gives are the same in a loaded game.
        /// </summary>
        ExternalLink CommuterLink(int regionId, MapPoint workplace)
        {
            ExternalLink best = null;
            long bestD = long.MaxValue;
            foreach (ExternalLink l in m_Links)
            {
                if (!l.CarriesCommuters || !l.Serves(regionId)) continue;
                long d = l.View.Position.DistanceTo(workplace);
                if (d < bestD)
                {
                    bestD = d;
                    best = l;
                }
            }

            return best;
        }

        /// <summary>Counts the in-commuters coming in by each link (<see cref="ExternalLink.Commuters"/>).</summary>
        void CountLinkCommuters()
        {
            foreach (ExternalLink l in m_Links) l.Commuters = 0;
            if (m_Links.Count == 0) return;
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                foreach (Employee e in f.Employees)
                {
                    if (e.HouseholdId >= 0 || e.RegionId < 0) continue;
                    ExternalLink l = CommuterLink(e.RegionId, f.Position);
                    if (l != null) l.Commuters++;
                }
            }

            CountPublicLinkCommuters();
        }

        static bool ModeCarries(TransportMode mode, GoodDef good)
        {
            switch (mode)
            {
                case TransportMode.Pipeline: return good.Cargo == CargoClass.Liquid || good.Cargo == CargoClass.Gas;
                case TransportMode.Air: return Transit.AirFreightShares.FliesWhole(good); // at least 20 per kg
                case TransportMode.Sea:
                case TransportMode.Rail: return good.Cargo != CargoClass.None;
                default: return good.Cargo != CargoClass.None;
            }
        }

        /// <summary>
        /// Whether a link carries a good to or from a firm: an oil
        /// pipeline's only its product, and only for premises on its network (issue #255); any
        /// other link by its mode, a rail link by the terminals its trains serve (#1363).
        /// </summary>
        bool LinkCarries(ExternalLink l, GoodDef good, Firm firm, Freight.FreightDirection direction)
        {
            IPipelines pipes = Services.Pipelines;
            if (l.View.Mode == TransportMode.Pipeline && pipes != null && pipes.OwnsLink(l.Id, out int network, out string product))
            {
                return good.Pipeline == product && pipes.NetworkFor(firm.Position, good) == network;
            }

            // What the port's berths and tanks take (#1363).
            if (l.View.Mode == TransportMode.Sea) return Transport.SeaCargo.Carries(l.View.PortHandles, l.View.FoodGrade, good);
            if (ByAirport(l)) return Services.Air.Carries(l.View.Airport, good, Abroad(l)); // its sheds and their rooms (#1421)
            return ModeCarries(l.View.Mode, good) && (!ByTerminal(l) || Services.Terminals.Carries(l.Id, good, firm.Position, firm.SiteId, direction));
        }

        /// <summary>Whether freight terminals answer for a link (#1363): one by rail, in a city that has them.</summary>
        bool ByTerminal(ExternalLink l) => l.View.Mode == TransportMode.Rail && Services.Terminals != null;

        /// <summary>The oil pipeline network a link leaves the map from (issue #255), or -1.</summary>
        int PipelineOfLink(ExternalLink l) =>
            l.View.Mode == TransportMode.Pipeline && Services.Pipelines != null && Services.Pipelines.OwnsLink(l.Id, out int network, out _) ? network : -1;

        /// <summary>
        /// What a link can still carry of a good today, milli-units: a pipeline's link no more than its network has room for, a
        /// rail link no more than the terminal that would take the firm's goods has (#1363).
        /// </summary>
        long LinkRoomFor(ExternalLink l, GoodDef good, Firm firm, Freight.FreightDirection direction, long wanted)
        {
            long room = LinkRoomMu(l, good);
            if (room > 0 && ByTerminal(l))
            {
                long roomKg = Services.Terminals.RoomKg(l.Id, good, firm.Position, firm.SiteId, direction, m_SharedOut.Contains(l.Id) ? 0 : EconomyMath.MulDiv(wanted, good.MassKgPerUnit, EconomyMath.MilliPerUnit));
                if (roomKg != long.MaxValue) room = Math.Min(room, EconomyMath.MulDiv(roomKg, EconomyMath.MilliPerUnit, Math.Max(1, good.MassKgPerUnit)));
            }

            // An airport no more than its sheds' rooms and floor take of the good (#1421).
            if (room > 0 && ByAirport(l)) room = Math.Min(room, EconomyMath.MulDiv(AirRoomKg(l, good, direction, wanted), EconomyMath.MilliPerUnit, Math.Max(1, good.MassKgPerUnit)));

            int network = PipelineOfLink(l);
            return network < 0 ? room : Math.Min(room, PipelineRoomMu(network, good));
        }

        /// <summary>Books goods through a pipeline network (issue #255); nothing for any other way.</summary>
        void CarryByPipeline(int network, GoodDef good, long qty)
        {
            if (network < 0 || Services.Pipelines == null) return;
            Services.Pipelines.Carry(network, EconomyMath.MulDiv(qty, good.MassKgPerUnit, EconomyMath.MilliPerUnit), GameCalendar.DayNumber(NowMs));
        }

        /// <summary>
        /// The oil pipeline network two firms trade a good through (issue #255): both on the same
        /// network of the good's product, with room left today; -1 when the good goes by road.
        /// </summary>
        int PipelineBetween(Firm seller, Firm buyer, GoodDef good)
        {
            IPipelines pipes = Services.Pipelines;
            if (pipes == null || good.Pipeline == null) return -1;
            int network = pipes.NetworkFor(seller.Position, good);
            if (network < 0 || pipes.NetworkFor(buyer.Position, good) != network) return -1;
            return PipelineRoomMu(network, good) > 0 ? network : -1;
        }

        /// <summary>How much of a good a pipeline network can still move today, in milli-units.</summary>
        long PipelineRoomMu(int network, GoodDef good)
        {
            long roomKg = Services.Pipelines.RoomKg(network, GameCalendar.DayNumber(NowMs));
            return EconomyMath.MulDiv(roomKg, EconomyMath.MilliPerUnit, Math.Max(1, good.MassKgPerUnit));
        }

        // ---------------- Freight ----------------

        /// <summary>Freight cost per whole unit, in cents, over a straight distance.</summary>
        public long FreightPerUnit(GoodDef good, long straightM, TransportMode mode) => FreightPerUnit(good, straightM, mode, 0);

        /// <summary>The same through a link to or from a firm: by rail less the handling its own siding saves it (#1363).</summary>
        long LinkFreightPerUnit(ExternalLink l, GoodDef good, Firm firm, Freight.FreightDirection direction)
        {
            int rebate = !good.IsService && ByTerminal(l) ? Services.Terminals.HandlingRebateCents(l.Id, good, firm.Position, firm.SiteId, direction) : 0;
            return FreightPerUnit(good, l.View.Position.DistanceTo(firm.Position), l.View.Mode, rebate);
        }

        long FreightPerUnit(GoodDef good, long straightM, TransportMode mode, int rebateCentsPerTonne)
        {
            if (good.IsService) return 0;
            long km1000 = straightM * Tuning.DetourMilli / 1000; // metres of route
            long perTonne = Math.Max(0, Tuning.HandlingCentsPerTonne - rebateCentsPerTonne) + Tuning.FreightCentsPerTonneKm[(int)mode] * km1000 / 1000;
            return EconomyMath.MulDiv(perTonne, good.MassKgPerUnit, 1000);
        }

        /// <summary>
        /// Sends goods on their way. A road shipment that <paramref name="payer"/> paid
        /// <paramref name="freightPaid"/> of freight for (at the outside rate) goes with a
        /// local haulier when one takes it, and waits for its vehicles (Hauliers.cs, issue #301).
        /// </summary>
        long Ship(int good, long qty, MapPoint from, MapPoint to, int fromFirm, int toFirm, int linkId, TransportMode mode, Firm payer = null, long freightPaid = 0,
            Freight.TerminalBooking booking = default, long toTerminal = 0)
        {
            GoodDef g = Catalog.Goods[good];
            var s = new Shipment
            {
                Id = m_NextShipmentId++,
                Good = good,
                QuantityMu = qty,
                MassKg = EconomyMath.MulDiv(qty, g.MassKgPerUnit, EconomyMath.MilliPerUnit),
                From = from,
                To = to,
                FromFirm = fromFirm,
                ToFirm = toFirm,
                LinkId = linkId,
                Mode = mode,
                DispatchedMs = NowMs,
                Terminal = booking.Terminal,
                ToTerminal = toTerminal,
                Stock = booking.Stock,
                ByAir = booking.ByAir,
                Late = toFirm >= 0 && m_ShipsLate,
            };
            if (toFirm >= 0) m_InTransit.Add(s.Id, s);
            else m_Leaving.Add(s.Id, s);
            CountLate(s, qty);
            if (mode == TransportMode.Road && payer != null && ArrangeHaulage(s, payer, freightPaid, out long pickupMs) && WaitForVehicles(s, pickupMs))
            {
                // How long it takes is known when it leaves: until then the buyer reckons with the days it did.
                if (toFirm >= 0 && TakesDays) m_WaitsForLorry = true;
                return s.Id;
            }

            Services.Freight.Dispatch(s);
            m_OrderDays = Math.Max(m_OrderDays, DaysByCarrier(s));
            return s.Id;
        }

        /// <summary>Whether goods by road are days on the way (<see cref="IDeliveryDays"/>, #1694).</summary>
        bool TakesDays => Services.Freight is IDeliveryDays d && d.TakesDays;

        /// <summary>The days a shipment by road or by sea just dispatched to a firm is on the way; -1 for any other.</summary>
        int DaysByCarrier(in Shipment s) => s.ToFirm >= 0 && (s.Mode == TransportMode.Sea || (s.Mode == TransportMode.Road && TakesDays)) && Services.Freight is IDeliveryDays d ? d.DaysOnTheWay(s.Id) : -1;

        /// <summary>Whether firms order ahead by a link (#1694): its goods are days on the way, by a terminal's trains, by road or by sea.</summary>
        bool OrdersAhead(ExternalLink l, GoodDef good, Firm buyer) =>
            ByTerminal(l) || (l.View.Mode == TransportMode.Road && TakesDays) || (l.View.Mode == TransportMode.Sea && (TakesDays || SeaDays(l, good, buyer) > 0));

        /// <summary>The days goods by a sea link ordered now are on the way, at any pace; 0 where the carrier does not say.</summary>
        int SeaDays(ExternalLink l, GoodDef good, Firm buyer) => Services.Freight is IDeliveryDays d ? d.SeaDays(l.View.Position, good, buyer.Position) : 0;

        /// <summary>The days goods by a link ordered now are on the way, where that is known before they are (#2121): by a terminal's trains and by cargo ships. Else 0.</summary>
        int DaysBy(ExternalLink l, GoodDef good, Firm buyer) =>
            ByTerminal(l) ? Services.Terminals.Days(l.Id, good, buyer.Position, buyer.SiteId, Freight.FreightDirection.Import)
            : l.View.Mode == TransportMode.Sea ? SeaDays(l, good, buyer) : 0;

        readonly List<Freight.TerminalBooking> m_Bookings = new List<Freight.TerminalBooking>();

        // Links that have a parcels share of the trade being made (#1363): the next rounds ask them for the whole goods alone, not for a share of what is left.
        readonly List<int> m_SharedOut = new List<int>();

        /// <summary>
        /// Sends a firm's goods in or out by a link: by rail booked at the terminal that quoted for them (#1363), one shipment
        /// for each booking. A part too small for a quantity goes with the next one.
        /// </summary>
        void ShipByLink(int good, long qty, Firm firm, ExternalLink l, Freight.FreightDirection direction, long freightPaid)
        {
            bool import = direction == Freight.FreightDirection.Import;
            MapPoint from = import ? l.View.Position : firm.Position, to = import ? firm.Position : l.View.Position;
            int seller = import ? -1 : firm.Id, buyer = import ? firm.Id : -1;
            m_Bookings.Clear();
            GoodDef g = Catalog.Goods[good];
            if (ByTerminal(l))
                Services.Terminals.Book(l.Id, g, firm.Position, firm.SiteId, direction, EconomyMath.MulDiv(qty, g.MassKgPerUnit, EconomyMath.MilliPerUnit), m_Bookings, m_SharedOut.Contains(l.Id));
            if (ByAirport(l)) m_Bookings.Add(BookByAir(l, g, direction, EconomyMath.MulDiv(qty, g.MassKgPerUnit, EconomyMath.MilliPerUnit)));
            if (m_Bookings.Exists(b => b.Stock == Freight.StockClass.Parcels)) m_SharedOut.Add(l.Id);
            foreach (Freight.TerminalBooking b in m_Bookings) m_OrderDays = Math.Max(m_OrderDays, b.Days);
            for (int i = 0; i + 1 < m_Bookings.Count; i++)
            {
                long part = Math.Min(qty, EconomyMath.MulDiv(m_Bookings[i].Kg, EconomyMath.MilliPerUnit, Math.Max(1, g.MassKgPerUnit)));
                if (part <= 0 || part == qty) continue;
                Ship(good, part, from, to, seller, buyer, l.Id, l.View.Mode, firm, 0, m_Bookings[i]);
                qty -= part;
            }

            Ship(good, qty, from, to, seller, buyer, l.Id, l.View.Mode, firm, freightPaid, m_Bookings.Count > 0 ? m_Bookings[m_Bookings.Count - 1] : default);
        }

        // Whether goods go by rail from the seller's own siding to the buyer's (#1364), for less than another way costs a unit.
        bool BySidings(GoodDef good, Firm seller, Firm buyer, long otherwise, out Freight.SidingTrip trip, out long freight)
        {
            trip = default;
            freight = 0;
            if (good.IsService || Services.Terminals == null || !ModeCarries(TransportMode.Rail, good) || !Services.Terminals.TryBetween(good, seller.SiteId, buyer.SiteId, out trip)) return false;
            freight = FreightPerUnit(good, trip.Metres, TransportMode.Rail, trip.RebateCents);
            if (freight < otherwise) return true;
            trip = default;
            return false;
        }

        void ShipBySidings(GoodDef good, long qty, Firm seller, Firm buyer, in Freight.SidingTrip trip)
        {
            long kg = EconomyMath.MulDiv(qty, good.MassKgPerUnit, EconomyMath.MilliPerUnit);
            Services.Terminals.BookBetween(good, trip, kg);
            m_OrderDays = Math.Max(m_OrderDays, trip.Days);
            Ship(good.Index, qty, seller.Position, buyer.Position, seller.Id, buyer.Id, -1, TransportMode.Rail,
                booking: new Freight.TerminalBooking { Terminal = trip.From, Stock = trip.Stock, Kg = kg, Days = trip.Days }, toTerminal: trip.To);
        }

        void CollectDeliveries()
        {
            m_Delivered.Clear();
            Services.Freight.CollectDelivered(NowMs, m_Delivered);
            foreach (long id in m_Delivered)
            {
                m_Leaving.Remove(id);
                if (!m_InTransit.TryGetValue(id, out Shipment s)) continue;
                m_InTransit.Remove(id);
                CountLate(s, -s.QuantityMu);
                Firm to = m_Firms[s.ToFirm];
                to.InTransit[s.Good] = Math.Max(0, to.InTransit[s.Good] - s.QuantityMu);
                if (to.State == FirmState.Active) to.Stock[s.Good] += s.QuantityMu;
            }
        }

        // ---------------- The hour ----------------

        /// <summary>
        /// Advances the economy to <paramref name="calendarMs"/>. Does its work
        /// once per calendar hour; calls in between return at once.
        /// </summary>
        public void Step(long calendarMs)
        {
            long hour = EconomyMath.HourNumber(calendarMs);
            if (hour == m_LastHour) return;
            long previousMs = NowMs;
            long previousHour = m_LastHour;
            m_LastHour = hour;
            NowMs = calendarMs;

            RefreshLinks();
            FollowPace();
            CollectDeliveries();
            DispatchCollectedHauls(); // shipments whose hauliers' vehicles are at the door now leave (issue #301)

            if (GameCalendar.MonthNumber(calendarMs) != GameCalendar.MonthNumber(previousMs))
            {
                CloseMonth();
            }

            int slice = (int)(hour - EconomyMath.FloorDiv(hour, Slices) * Slices);
            if (!m_DayStarted || GameCalendar.DayNumber(calendarMs) != GameCalendar.DayNumber(previousMs))
            {
                m_DayStarted = true;
                StartDay(previousHour, hour);
            }
            else
            {
                // The day's hiring is spread over its hours (#814): this hour's slice of firms hires now.
                MatchJobs(previousHour, hour, dayStarts: false);
            }

            if (m_OfferingDirty) RebuildOffering();

            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || !f.HasPremises || f.Id % Slices != slice) continue;
                Produce(f);
                Restock(f);
                Export(f);
            }

            ReadShoppingTrips(); // purchases at the shop the trip goes to (issue #303)
            Budget.TaxesOn(TaxBase.Sales, m_SalesTaxes); // once an hour, not per household (issue #557)
            m_SalesBp = 0;
            foreach (TaxRate t in m_SalesTaxes) m_SalesBp += t.RateBp;
            var rng = new EconomyRandom(Seed, StreamShopping, hour);
            foreach (HouseholdView h in m_Households)
            {
                if (h.Id % Slices != slice) continue;
                Shop(h, ref rng);
                ShopPrivate(h); // private schools, clinics and security firms (issue #298)
            }
        }

        public List<EconomyEvent> DrainEvents()
        {
            var list = new List<EconomyEvent>(m_Events);
            m_Events.Clear();
            return list;
        }

        void RebuildOffering()
        {
            m_OfferingDirty = false;
            m_Offering = new List<Firm>[Catalog.Goods.Count];
            for (int g = 0; g < m_Offering.Length; g++) m_Offering[g] = new List<Firm>();
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || !f.HasPremises) continue;
                foreach (int g in f.Industry.Offers()) m_Offering[g].Add(f);
            }
        }

        // ---------------- The day ----------------

        void StartDay(long previousHour, long hour)
        {
            Treasury.NoteDay((int)GameCalendar.DayNumber(NowMs), HomeBudget.BalanceCents);
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                Array.Copy(f.SoldToday, f.SoldYesterday, f.SoldToday.Length);
                Array.Clear(f.SoldToday, 0, f.SoldToday.Length);
                AdjustPrices(f);
            }

            CheckPremises();
            CheckOutages();

            foreach (ExternalRegion r in m_Regions)
            {
                Array.Clear(r.BoughtToday, 0, r.BoughtToday.Length);
                Array.Clear(r.SoldToday, 0, r.SoldToday.Length);
            }

            foreach (ExternalLink l in m_Links) l.UsedKgToday = 0;

            m_Households.Clear();
            Services.Households.GetHouseholds(m_Households);
            PlanPrivateServices();
            FreeLeftJobs();
            MatchJobs(previousHour, hour, dayStarts: true);
            RunHotelNight(); // after the staff are in: hotels let the rooms their workers can keep (issue #307)
        }

        readonly List<JobLeaver> m_Leavers = new List<JobLeaver>();

        /// <summary>People who died, retired or moved away leave their jobs open; the people model already knows.</summary>
        void FreeLeftJobs()
        {
            m_Leavers.Clear();
            Services.Households.TakeLeavers(m_Leavers);
            m_LeftFirmJobs.Clear();
            m_LeftFirms.Clear();
            foreach (JobLeaver l in m_Leavers)
            {
                if (FreeLeftPublicJob(l) || FreeLeftOutsideJob(l)) continue;
                if (l.FirmId < 0 || l.FirmId >= m_Firms.Count) continue;
                if (m_LeftFirmJobs.Add((l.FirmId, l.PersonId)) && !m_LeftFirms.Contains(l.FirmId)) m_LeftFirms.Add(l.FirmId);
            }

            // One pass over each firm's staff for all its leavers (issue #557); a person works at most once in a firm.
            m_IsLeaver ??= e => m_LeftFirmJobs.Contains((m_LeftFirm, e.PersonId));
            foreach (int firm in m_LeftFirms)
            {
                m_LeftFirm = firm;
                m_Firms[firm].Employees.RemoveAll(m_IsLeaver);
            }

            m_LeftFirmJobs.Clear();
            m_LeftFirms.Clear();
        }

        readonly HashSet<(int firm, long person)> m_LeftFirmJobs = new HashSet<(int, long)>();
        readonly List<int> m_LeftFirms = new List<int>();
        int m_LeftFirm;
        Predicate<Employee> m_IsLeaver;

        /// <summary>Daily output at full inputs, per worker count, for a firm's first output (or capacity for services).</summary>
        static long DailyOutput(Firm f, int good)
        {
            foreach (GoodRate r in f.Industry.Outputs)
            {
                if (r.Good == good) return r.Mu(Math.Max(1, f.Workers));
            }

            return 0;
        }

        /// <summary>
        /// How much of a good a shop's staff can still sell today, milli-units (issue #1788): each
        /// handles the industry's sales a worker a day, less in an outage; a
        /// shop with nobody taken on yet is served by its owner. No limit for
        /// services: their capacity is what they made today.
        /// </summary>
        static long StaffCanSell(Firm f, int good)
        {
            if (f.Industry.Kind != IndustryKind.Retail) return long.MaxValue;
            long can = f.Industry.SalesCentsPerWorkerDay * Math.Max(1, f.Workers) * f.WorkPermille / FirmOutages.Full;
            // Prices change only as the day starts, so what it sold today was sold at these.
            foreach (int g in f.Industry.Sells) can -= EconomyMath.Value(f.SoldToday[g], f.Price[g]);
            return can <= 0 ? 0 : EconomyMath.Affordable(can, f.Price[good]);
        }

        long RetailDailyTarget(Firm f, int good)
        {
            // What it sold yesterday, or what its staff could sell if it sold evenly.
            long fromCapacity = f.Industry.SalesCentsPerWorkerDay * Math.Max(1, f.Workers) / Math.Max(1, f.Industry.Sells.Count);
            long capacityMu = EconomyMath.Affordable(fromCapacity, Math.Max(1, f.Price[good]));
            return Math.Max(f.SoldYesterday[good], capacityMu / 2);
        }

        void AdjustPrices(Firm f)
        {
            foreach (int g in f.Industry.Offers())
            {
                GoodDef good = Catalog.Goods[g];
                long price = f.Price[g];
                switch (f.Industry.Kind)
                {
                    case IndustryKind.Retail:
                    {
                        long daily = Math.Max(1, RetailDailyTarget(f, g));
                        long days10 = f.Stock[g] * 10 / daily;
                        if (days10 > 100) price = price * 98 / 100;
                        else if (days10 < 20) price = price * 102 / 100;
                        long floor = f.UnitCost[g] * 102 / 100;
                        long ceiling = f.UnitCost[g] * 2;
                        price = EconomyMath.Clamp(price, floor, Math.Max(floor, ceiling));
                        break;
                    }
                    case IndustryKind.Service:
                    case IndustryKind.Office:
                    {
                        long capacity = Math.Max(1, DailyOutput(f, g));
                        long used = f.SoldYesterday[g] * 100 / capacity;
                        if (used > 90) price = price * 102 / 100;
                        else if (used < 50) price = price * 98 / 100;
                        price = EconomyMath.Clamp(price, good.WorldPriceCents / 3, good.WorldPriceCents * 3);
                        break;
                    }
                    default:
                    {
                        long daily = Math.Max(1, DailyOutput(f, g));
                        long days10 = f.Stock[g] * 10 / daily;
                        if (days10 > 100) price = price * 98 / 100;
                        else if (days10 < 20) price = price * 102 / 100;
                        // With a link out, buyers can import at the outside price, so asking more loses them.
                        long ceiling = m_Links.Count > 0 && !good.IsService ? m_Regions[0].Price[g] : good.WorldPriceCents * 4;
                        price = EconomyMath.Clamp(price, good.WorldPriceCents / 4, ceiling);
                        break;
                    }
                }

                f.Price[g] = Math.Max(1, price);
            }
        }

        /// <summary>Firms working less today for want of power, water or broadband at their premises, and those shut.</summary>
        public int FirmsHindered { get; private set; }
        public int FirmsShut { get; private set; }

        /// <summary>
        /// Each morning: how much each firm can work with the utilities at its
        /// premises. Tells the player when outages begin to shut firms (once,
        /// until every firm works again).
        /// </summary>
        void CheckOutages()
        {
            int hindered = 0, shut = 0;
            MapPoint? where = null;
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                if (!f.HasPremises)
                {
                    f.Hindered = "no premises"; // not an outage (LostPremises.cs)
                    continue;
                }

                SiteServices s = Services.Utilities.TryGetServices(f.SiteId, out SiteServices found) ? found : SiteServices.All;
                int before = f.WorkPermille;
                f.WorkPermille = FirmOutages.WorkPermille(f.Industry, s);
                f.Hindered = FirmOutages.Reason(f.Industry, s);
                if (f.WorkPermille < FirmOutages.Full) hindered++;
                if (f.WorkPermille == 0)
                {
                    shut++;
                    where ??= f.Position;
                }

                // A shop that opens or shuts changes where people can buy.
                if ((before == 0) != (f.WorkPermille == 0)) m_OfferingDirty = true;
            }

            if (shut > 0 && FirmsShut == 0)
            {
                m_Events.Add(new EconomyEvent(2, Translations.Mark("Businesses shut by outages"),
                    // TRANSLATORS: A name or label in the economy world. {0} is a value; {1} is a value
                    Translations.Mark("{0} businesses cannot open for want of power or water, and {1} more work less. They lose sales and wages until it comes back."),
                    where, shut, hindered - shut));
            }

            FirmsHindered = hindered;
            FirmsShut = shut;
        }

        /// <summary>
        /// A flood damaged the premises at <paramref name="siteId"/> (issue
        /// #241): the firm there pays the repairs (and the cars in its car park)
        /// at once, counted with its inputs for the month. False when no firm
        /// works there, so the damage falls on an owner the game does not keep.
        /// </summary>
        public bool ChargeFloodRepairs(int siteId, long cents)
        {
            if (cents <= 0) return false;
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || f.SiteId != siteId) continue;
                f.Cash -= cents;
                f.ThisMonth.Inputs += cents;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The state pays a firm part of the repairs it paid after a disaster (issue #1817), in cash. False when the firm is
        /// gone: nobody is left to pay.
        /// </summary>
        public bool AidFirm(int firmId, long cents)
        {
            Firm f = FirmById(firmId);
            if (f == null || f.State != FirmState.Active) return false;
            f.Cash += Math.Max(0L, cents);
            return true;
        }

        /// <summary>Whether firm <paramref name="firmId"/> is open for business at a calendar time (issue #272).</summary>
        public bool IsFirmOpen(int firmId, long calendarMs) =>
            firmId >= 0 && firmId < m_Firms.Count && m_Firms[firmId].IsOpenAt(calendarMs);

        /// <summary>
        /// Whether the firm working at <paramref name="siteId"/> (a building's
        /// premises) is open at a calendar time: false when no active firm
        /// works there, else <paramref name="open"/> says. For shutters, signs
        /// and lit shop windows.
        /// </summary>
        public bool TryIsSiteOpen(int siteId, long calendarMs, out bool open)
        {
            open = false;
            bool any = false;
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || f.SiteId != siteId) continue;
                any = true;
                if (f.IsOpenAt(calendarMs))
                {
                    open = true;
                    break;
                }
            }

            return any;
        }

        /// <summary>Tells the people model the person works at <paramref name="f"/>, and when their shift starts by its hours.</summary>
        void Employ(long personId, Firm f, long monthlyWageCents)
        {
            Services.Households.SetEmployment(personId, f.Id, f.Position, monthlyWageCents);
            if (Services.Households is IWorkShifts shifts) shifts.SetShiftStart(personId, f.ShiftStartMinute(personId));
        }

        // ---------------- Firms: production, buying, selling ----------------

        void Produce(Firm f)
        {
            int workers = f.Workers;
            if (workers == 0 || f.Industry.Kind == IndustryKind.Retail) return;

            // The day's number, a different one for each firm: what is used in less than milli-units falls on different days (issue #1788).
            long day = GameCalendar.DayNumber(NowMs) + f.Id;

            // Stored goods limit production; service inputs (business services) are overheads.
            long factor = 1000;
            foreach (GoodRate r in f.Industry.Inputs)
            {
                if (Catalog.Goods[r.Good].IsService) continue;
                long need = r.MuOn(workers, day);
                if (need > 0) factor = Math.Min(factor, f.Stock[r.Good] * 1000 / need);
            }

            // An outage at its premises: it makes only the share it can work today.
            factor = factor * f.WorkPermille / FirmOutages.Full;

            // Farms work in the fields: rain, snow, frost and storms hold them up (issue #339).
            if (f.Industry.Kind == IndustryKind.Producer && f.Industry.LandUse == "agricultural")
            {
                factor = factor * WeatherFieldWorkPermille / 1000;

                // And their fields give what the soil, the climate and the year's weather let them (issue #310);
                // forestry works the woods, not the farm's fields (issue #311).
                if (f.Industry.Resource == null && m_FarmYields.TryGetValue(f.SiteId, out int yield)) factor = factor * yield / 1000;
            }

            // Fishing fleets stay in harbour in gales (issue #218).
            if (f.Industry.Resource == Fishing.FishingGrounds.Resource) factor = factor * WeatherSeaWorkPermille / 1000;

            bool roomForAny = false;
            foreach (GoodRate r in f.Industry.Outputs)
            {
                if (Catalog.Goods[r.Good].IsService || f.Stock[r.Good] < r.MuKept(workers) * Tuning.StorageDays) roomForAny = true;
            }

            if (!roomForAny || factor <= 0) return;

            // A quarry, mine or field of wells makes only what it can take out of the deposits it reaches (issue #134).
            long[] extractedMu = null;
            if (f.Industry.Resource != null && !UnlimitedResources && Services.Resources != null)
            {
                factor = ExtractOutputs(f, workers, factor, out extractedMu);
                if (factor <= 0) return;
            }

            // Building firms use their materials as sites buy the work (SellSiteWork, issue #276).
            foreach (GoodRate r in f.Industry.Inputs)
            {
                if (Catalog.Goods[r.Good].IsService || f.Industry.InputsOnSale) continue;
                long used = Math.Min(f.Stock[r.Good], r.MuOn(workers, day, factor));
                f.Stock[r.Good] -= used;
                m_ThisMonth[r.Good].ConsumedMu += used;
            }

            for (int k = 0; k < f.Industry.Outputs.Count; k++)
            {
                GoodRate r = f.Industry.Outputs[k];
                long made = extractedMu != null && extractedMu[k] >= 0 ? extractedMu[k] : r.MuOn(workers, day) * factor / 1000;
                // A service is today's capacity: what is not sold today is lost.
                if (Catalog.Goods[r.Good].IsService) f.Stock[r.Good] = made;
                else f.Stock[r.Good] += made;
                m_ThisMonth[r.Good].ProducedMu += made;
            }
        }

        /// <summary>
        /// An extraction site's day (issue #134, docs/GEOLOGY.md "Extraction
        /// sites"): each output good comes out of the deposits in reach, at the
        /// full rate while they hold a year of it, slowing in proportion over
        /// that last year and stopping under <see cref="EconomyTuning.ExhaustedPermille"/>
        /// of it (what is left does not pay to dig). Fills what each output made
        /// (-1 for a service) and returns the factor its inputs are used at:
        /// the share of the day's tonnes it got.
        /// </summary>
        long ExtractOutputs(Firm f, int workers, long factor, out long[] madeMu)
        {
            List<GoodRate> outputs = f.Industry.Outputs;
            madeMu = new long[outputs.Count];
            double wantedTonnes = 0, gotTonnes = 0;
            for (int k = 0; k < outputs.Count; k++)
            {
                GoodRate r = outputs[k];
                GoodDef good = Catalog.Goods[r.Good];
                if (good.IsService)
                {
                    madeMu[k] = -1;
                    continue;
                }

                long wantedMu = r.Mu(workers) * factor / 1000;
                double tonnesPerMu = good.MassKgPerUnit / 1_000_000.0;
                double wanted = wantedMu * tonnesPerMu;
                if (wanted <= 0) continue;
                wantedTonnes += wanted;
                double year = r.MuPerWorkerDay * workers * 365.0 * tonnesPerMu;
                double left = Services.Resources.RemainingTonnes(f.Industry.Resource, good.Id, f.Position, f.FloorAreaM2);
                double rate = left >= year ? 1.0 : left / year;
                if (rate * 1000 < Tuning.ExhaustedPermille) continue;
                double got = double.IsPositiveInfinity(left)
                    ? wanted
                    : Services.Resources.Extract(f.Industry.Resource, good.Id, f.Position, f.FloorAreaM2, wanted * rate);
                long mu = Math.Min(wantedMu, (long)Math.Floor(got / tonnesPerMu));
                madeMu[k] = Math.Max(0, mu);
                gotTonnes += madeMu[k] * tonnesPerMu;
            }

            if (wantedTonnes <= 0) return factor;
            return (long)Math.Floor(factor * Math.Min(1.0, gotTonnes / wantedTonnes));
        }

        void Restock(Firm f)
        {
            if (f.Workers == 0) return;
            int workers = f.Workers;
            if (f.Industry.Kind == IndustryKind.Retail)
            {
                foreach (int g in f.Industry.Sells)
                {
                    long shelf = RetailDailyTarget(f, g);
                    Order(f, g, shelf, shelf * Tuning.RetailStockDays);
                }

                return;
            }

            foreach (GoodRate r in f.Industry.Inputs)
            {
                if (Catalog.Goods[r.Good].IsService)
                {
                    // Bought fresh each day where it is offered; no shipment.
                    Buy(f, r.Good, r.MuOn(workers, GameCalendar.DayNumber(NowMs) + f.Id));
                    continue;
                }

                long daily = r.MuKept(workers);
                Order(f, r.Good, daily, daily * Tuning.InputStockDays);
            }
        }

        /// <summary>
        /// Orders up to <paramref name="usual"/>, the stock a firm likes to keep, and as many days' use more as its last order
        /// was on the way (#1694), whenever two fifths of the usual are gone. What it orders for the way comes after the usual.
        /// A quicker order than the last halves the days it reckons with: one seller in town with some to spare is no reason to
        /// let the stock for a slow railway run down. While nothing can be bought they stay: they change nothing then.
        /// <para>Its usual stock never waits for a way that takes longer than that stock lasts (#2121): what is missing of it is
        /// bought by a quicker way if there is one, whatever is on its way by the slow one, which brings the goods for later.</para>
        /// </summary>
        void Order(Firm f, int good, long daily, long usual)
        {
            long late = LateMu(f, good);
            if (late > 0) OrderQuickly(f, good, daily, usual, f.Stock[good] + f.InTransit[good] - late);
            long target = usual + daily * Math.Min(Tuning.MostDeliveryDays, f.DeliveryDays[good]);
            long have = f.Stock[good] + f.InTransit[good];
            if (have * 10 >= target * 10 - usual * 4) return;
            m_OrderDays = -1;
            int before = f.Late[good] == 0 && f.QuickDays[good] == 0 ? f.DeliveryDays[good] : 0;
            Buy(f, good, target - have, usual, Math.Max(0, usual - have));
            if (m_PassedDays > 0 && m_BoughtQuickly)
            {
                // A late way is the cheapest, and its stock was bought by a quicker one: from now on it orders ahead by the late one.
                f.DeliveryDays[good] = Math.Max(Math.Max(m_PassedDays, m_OrderDays), f.DeliveryDays[good] / 2);
                if (m_QuickOrderDays >= 0) f.QuickDays[good] = Math.Max(Math.Max(1, m_QuickOrderDays), f.QuickDays[good] / 2);
                return;
            }

            if (m_OrderDays >= 0) LearnDays(f, good, m_OrderDays, m_BoughtLate);
            if (before > 0 && before * 2 <= m_OrderDays && LateMu(f, good) > 0) f.QuickDays[good] = before; // its first order by a late way: until now all came by the quicker way
        }

        // What a firm has and gets soon, kept at its usual stock and the days of the quicker way, as Order does. The first time
        // those are not known: it asks at once, before its stock is down.
        void OrderQuickly(Firm f, int good, long daily, long usual, long soon)
        {
            int days = f.QuickDays[good];
            long target = usual + daily * Math.Min(Tuning.MostDeliveryDays, days);
            if (soon * 10 >= target * 10 - (days > 0 ? usual * 4 : 0)) return;
            m_OrderDays = -1;
            Buy(f, good, target - soon, usual, Math.Max(0, usual - soon), true);
            if (m_OrderDays >= 0) LearnDays(f, good, m_OrderDays);
        }

        /// <summary>Whether goods so many days on the way come later than a firm's usual stock lasts, and than those by the quicker way it knows (#2121).</summary>
        bool IsLate(Firm f, int good, int days) =>
            days > (f.Industry.Kind == IndustryKind.Retail ? Tuning.RetailStockDays : Tuning.InputStockDays) && days > f.QuickDays[good];

        /// <summary>What a firm has on its way that its usual stock cannot wait for: what comes by a train or a ship that is late.</summary>
        long LateMu(Firm f, int good) => IsLate(f, good, f.DeliveryDays[good]) ? Math.Min(f.InTransit[good], f.Late[good]) : 0;

        // The pace the days of the quicker ways are for (0: no hour has gone by yet). Not saved: they are written for the pace then.
        int m_QuickPace;

        int PaceNow => Services.Freight is IDeliveryDays d ? Math.Max(1, d.Pace) : 1;

        /// <summary>
        /// Days of a quicker way at the pace now (#2121). In a slower calendar the same way takes fewer days, rounded up: were they
        /// to stay, a train or a ship would no longer count as late beside them. In a faster one its next order says how many more.
        /// </summary>
        int AtPace(int days, int pace) => days <= 0 || m_QuickPace <= pace ? days : (int)(((long)days * pace + m_QuickPace - 1) / m_QuickPace);

        void FollowPace()
        {
            int pace = PaceNow;
            if (pace == m_QuickPace) return;
            foreach (Firm f in m_Firms)
                for (int g = 0; g < f.QuickDays.Length; g++) f.QuickDays[g] = AtPace(f.QuickDays[g], pace);
            m_QuickPace = pace;
        }

        void CountLate(in Shipment s, long qty)
        {
            if (s.Late) m_Firms[s.ToFirm].Late[s.Good] += qty;
        }

        // Whether what Buy ships now goes by a way that is late for its buyer (IsLate).
        bool m_ShipsLate;

        /// <summary>The days a firm reckons with after an order took so many. What it buys by a quicker way until late goods come (#2121) says nothing about those: it has days of its own.</summary>
        /// <param name="late">Whether some of it came by a late way, whose days these then are.</param>
        void LearnDays(Firm f, int good, int days, bool late = false)
        {
            if (days < f.DeliveryDays[good] && !late && LateMu(f, good) > 0)
            {
                f.QuickDays[good] = Math.Max(Math.Max(1, days), f.QuickDays[good] / 2);
                return;
            }

            f.DeliveryDays[good] = Math.Max(days, f.DeliveryDays[good] / 2);
        }

        // The longest any part of the order being made is on its way, in calendar days; -1: nothing was bought yet.
        int m_OrderDays;

        // Of the last Buy: the days of the late way that was the cheapest but not taken for the stock (0: none), and the longest what
        // came by other ways takes (-1: none of it says so yet).
        int m_PassedDays, m_QuickOrderDays;

        // Whether the last Buy bought any by another way than a late one and any by a late one, and whether what it shipped last waits for a haulier's lorry.
        bool m_BoughtQuickly, m_BoughtLate, m_WaitsForLorry;

        /// <summary>
        /// What a firm keeps of its cash when it orders a good for the way (#1694): the month's wages, the rent as it last was, and
        /// what its other goods lack of their usual stock (#1783), so that the first it orders does not take the money for the next.
        /// What is late (#2121) is not there for that stock.
        /// </summary>
        long KeptCash(Firm f, int good)
        {
            long cents = f.LastMonth.Rent;
            foreach (Employee e in f.Employees) cents += e.MonthlyWageCents;
            if (f.Industry.Kind == IndustryKind.Retail)
            {
                foreach (int g in f.Industry.Sells) cents += g == good ? 0 : LackingCents(f, g, RetailDailyTarget(f, g) * Tuning.RetailStockDays);
                return cents;
            }

            foreach (GoodRate r in f.Industry.Inputs)
                cents += r.Good == good || Catalog.Goods[r.Good].IsService ? 0 : LackingCents(f, r.Good, r.MuPerWorkerDay * f.Workers * Tuning.InputStockDays);
            return cents;
        }

        long LackingCents(Firm f, int good, long usual) =>
            EconomyMath.Value(Math.Max(0, usual - f.Stock[good] - f.InTransit[good] + LateMu(f, good)), Catalog.Goods[good].WorldPriceCents);

        /// <summary>
        /// What a firm has paid for goods on the way that it ordered ahead (#1694), at about what they cost: for each good at most
        /// the use of the days it reckons with. 0 for one whose goods all come within the day. Goods that come later than its usual
        /// stock lasts come many at a time: what it has of them beyond that stock counts too, or each train would bring a loss (#2121).
        /// </summary>
        long AheadCents(Firm f)
        {
            long cents = 0;
            if (f.Industry.Kind == IndustryKind.Retail)
            {
                foreach (int g in f.Industry.Sells)
                    if (f.DeliveryDays[g] > 0) cents += AheadCents(f, g, RetailDailyTarget(f, g), f.UnitCost[g] > 0 ? f.UnitCost[g] : Catalog.Goods[g].WorldPriceCents);
                return cents;
            }

            foreach (GoodRate r in f.Industry.Inputs)
                if (f.DeliveryDays[r.Good] > 0) cents += AheadCents(f, r.Good, r.MuPerWorkerDay * f.Workers, Catalog.Goods[r.Good].WorldPriceCents);
            return cents;
        }

        long AheadCents(Firm f, int good, long daily, long price) =>
            EconomyMath.Value(IsLate(f, good, f.DeliveryDays[good])
                ? Math.Max(0, f.Stock[good] + f.InTransit[good] - daily * (f.Industry.Kind == IndustryKind.Retail ? Tuning.RetailStockDays : Tuning.InputStockDays))
                : Math.Min(f.InTransit[good], daily * Math.Min(Tuning.MostDeliveryDays, f.DeliveryDays[good])), price);

        // Sellers in town that one order may take all from, beside its three rounds.
        const int MostSoldOut = 6;

        void Buy(Firm buyer, int good, long need) => Buy(buyer, good, need, need, need);

        /// <summary>
        /// Buys up to <paramref name="need"/> of a good for a firm, cheapest delivered first. Of that <paramref name="sure"/> is
        /// for its stock; the rest is for the days on the way (#1694): bought with what it can spare
        /// (<see cref="KeptCash"/>), at most <paramref name="usual"/> of it at a time from a firm in town, whose other buyers
        /// want some too, and by no other link that is there within the day. It waits rather for room on the slow one.
        /// The sure part goes by a late way (<see cref="IsLate"/>, #2121) only when there is no other.
        /// </summary>
        /// <param name="quick">By no late way at all: nothing is bought when there is no other.</param>
        void Buy(Firm buyer, int good, long need, long usual, long sure, bool quick = false)
        {
            GoodDef g = Catalog.Goods[good];
            bool anyOffer = false;
            m_SharedOut.Clear();
            StartAirTrade();
            bool quickly = quick, onlyLate = false;
            m_PassedDays = 0;
            m_QuickOrderDays = -1;
            m_BoughtQuickly = m_BoughtLate = false;
            int soldOut = 0;
            for (int round = 0; round < 3 + m_AirRounds && need > 0; round++)
            {
                m_AirSharesOnly = false;
                Firm bestFirm = null;
                ExternalLink bestLink = null;
                ExternalRegion bestRegion = null;
                long bestCost = long.MaxValue, bestFreight = 0;
                int bestPipeline = -1;
                Freight.SidingTrip bestTrip = default;

                foreach (Firm s in m_Offering[good])
                {
                    if (s == buyer || s.Industry.Kind == IndustryKind.Retail || s.Industry.Kind == IndustryKind.Service || s.Stock[good] <= 0) continue;
                    anyOffer = true;
                    if (soldOut >= MostSoldOut) break;
                    long freight = FreightPerUnit(g, s.Position.DistanceTo(buyer.Position), TransportMode.Road);
                    // Both on one oil pipeline network with room today (issue #255): through it, cheaper, with no lorries.
                    int pipeline = PipelineBetween(s, buyer, g);
                    if (pipeline >= 0) freight = Math.Min(freight, FreightPerUnit(g, s.Position.DistanceTo(buyer.Position), TransportMode.Pipeline));
                    // From its own siding to the buyer's (#1364), when that is cheaper than lorries.
                    if (BySidings(g, s, buyer, freight, out Freight.SidingTrip trip, out long byRail) && quickly && IsLate(buyer, good, trip.Days)) trip = default;
                    else if (trip.From != 0)
                    {
                        freight = byRail;
                        pipeline = -1;
                    }

                    long cost = s.Price[good] + freight;
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestFreight = freight;
                        bestFirm = s;
                        bestPipeline = pipeline;
                        bestTrip = trip;
                    }
                }

                // Services come from outside without a link (remote work); goods need one.
                bool bestRemote = false;
                if (g.IsService)
                {
                    anyOffer = true;
                    if (m_Regions[0].Price[good] < bestCost)
                    {
                        bestCost = m_Regions[0].Price[good];
                        bestFreight = 0;
                        bestFirm = null;
                        bestRemote = true;
                    }
                }

                foreach (ExternalLink l in m_Links)
                {
                    if (g.IsService || !LinkCarries(l, g, buyer, Freight.FreightDirection.Import) || (quickly && IsLate(buyer, good, DaysBy(l, g, buyer)))) continue;
                    long freight = -1, room = -1;
                    for (int k = 0; k < l.RegionCount; k++)
                    {
                        ExternalRegion r = m_Regions[l.RegionAt(k)];
                        if (r.SoldToday[good] >= r.SupplyMuPerDay[good]) continue;
                        anyOffer = true;
                        // A link full for today is passed over: the goods come by the next cheapest, or wait for tomorrow.
                        if (room < 0) room = LinkRoomFor(l, g, buyer, Freight.FreightDirection.Import, need);
                        if (room <= 0) break;
                        if (freight < 0) freight = LinkFreightPerUnit(l, g, buyer, Freight.FreightDirection.Import);
                        long cost = r.Price[good] + freight;
                        // At the same price a neighbouring town, nearer than the world market, sells first (issue #304).
                        if (cost < bestCost || (cost == bestCost && bestLink != null && NearerAtSamePrice(r, bestRegion)))
                        {
                            bestCost = cost;
                            bestFreight = freight;
                            bestFirm = null;
                            bestLink = l;
                            bestRegion = r;
                            bestRemote = false;
                        }
                    }
                }

                // The cheapest way is a late one: first look for what its stock needs by the others, and if there are none take it after all.
                bool none = bestFirm == null && bestLink == null && !bestRemote;
                int wayDays = bestLink != null ? DaysBy(bestLink, g, buyer) : bestTrip.Days;
                bool late = !none && IsLate(buyer, good, wayDays);
                if (quickly ? none && !quick : late && sure > 0 && !onlyLate)
                {
                    m_PassedDays = quickly ? 0 : wayDays;
                    onlyLate = quickly;
                    quickly = !quickly;
                    round--;
                    continue;
                }

                if (none) break;
                if (SharesByAir(g, buyer, Freight.FreightDirection.Import, quickly && !quick ? sure : need, ref bestLink, ref bestRegion, ref bestFreight))
                {
                    bestCost = bestRegion.Price[good] + bestFreight;
                    late = false;
                }

                bool instead = quickly && !quick; // the stock's part, by another way than the late one
                long qty = instead ? sure : need;
                long affordable = buyer.Cash > 0 ? EconomyMath.Affordable(buyer.Cash, bestCost) : 0;
                qty = Math.Min(qty, affordable);
                if (qty > sure)
                {
                    bool onlySure = bestLink != null && !OrdersAhead(bestLink, g, buyer);
                    if (sure <= 0 && onlySure) break;
                    long spare = buyer.Cash - KeptCash(buyer, good), ahead = spare > 0 ? EconomyMath.Affordable(spare, bestCost) : 0;
                    if (bestFirm != null) ahead = Math.Min(ahead, usual);
                    qty = onlySure ? sure : Math.Min(qty, Math.Max(sure, ahead));
                }

                if (bestFirm != null)
                {
                    qty = Math.Min(qty, bestFirm.Stock[good]);
                    if (bestPipeline >= 0) qty = Math.Min(qty, PipelineRoomMu(bestPipeline, g));
                    if (bestTrip.From != 0) qty = Math.Min(qty, EconomyMath.MulDiv(bestTrip.RoomKg, EconomyMath.MilliPerUnit, Math.Max(1, g.MassKgPerUnit)));
                }
                else if (bestLink != null)
                {
                    ExternalRegion r = bestRegion;
                    qty = Math.Min(qty, r.SupplyMuPerDay[good] - r.SoldToday[good]);
                    if (!g.IsService) qty = Math.Min(qty, LinkRoomFor(bestLink, g, buyer, Freight.FreightDirection.Import, qty));
                }

                if (qty <= 0 && PassOverAir(bestLink)) continue;
                if (qty <= 0 && instead)
                {
                    // Nothing by that way after all: the late one takes it.
                    onlyLate = true;
                    quickly = false;
                    round--;
                    continue;
                }

                if (qty <= 0) break;

                m_ShipsLate = late;
                int daysBefore = m_OrderDays;
                m_OrderDays = -1;
                m_WaitsForLorry = false;
                long price = bestCost - bestFreight;
                long value = EconomyMath.Value(qty, price);
                long freightCost = EconomyMath.Value(qty, bestFreight);
                buyer.Cash -= value + freightCost;
                buyer.ThisMonth.Inputs += value;
                buyer.ThisMonth.Freight += freightCost;
                if (buyer.Industry.Kind == IndustryKind.Retail)
                {
                    long held = buyer.Stock[good] + buyer.InTransit[good];
                    buyer.UnitCost[good] = held + qty <= 0 ? bestCost
                        : (EconomyMath.MulDiv(buyer.UnitCost[good], held, 1) + EconomyMath.MulDiv(bestCost, qty, 1)) / (held + qty);
                }

                m_ThisMonth[good].PriceSumCents += price;
                m_ThisMonth[good].PriceCount++;

                if (bestFirm != null)
                {
                    bestFirm.Stock[good] -= qty;
                    bestFirm.SoldToday[good] += qty;
                    bestFirm.Cash += value;
                    bestFirm.ThisMonth.Sales += value;
                    if (g.IsService) buyer.Stock[good] += qty;
                    else
                    {
                        buyer.InTransit[good] += qty;
                        if (bestPipeline >= 0)
                        {
                            CarryByPipeline(bestPipeline, g, qty);
                            Ship(good, qty, bestFirm.Position, buyer.Position, bestFirm.Id, buyer.Id, -1, TransportMode.Pipeline);
                        }
                        else if (bestTrip.From != 0) ShipBySidings(g, qty, bestFirm, buyer, bestTrip);
                        else Ship(good, qty, bestFirm.Position, buyer.Position, bestFirm.Id, buyer.Id, -1, TransportMode.Road, buyer, freightCost);
                    }
                }
                else if (bestRemote)
                {
                    m_ThisMonth[good].ImportedMu += qty;
                    m_ThisMonth[good].ImportValueCents += value;
                    m_ThisMonth[good].ImportCents += value;
                    buyer.Stock[good] += qty;
                }
                else
                {
                    ExternalRegion r = bestRegion;
                    r.SoldToday[good] += qty;
                    m_ThisMonth[good].ImportedMu += qty;
                    m_ThisMonth[good].ImportValueCents += value;
                    m_ThisMonth[good].ImportCents += value;
                    bestLink.UsedKgToday += EconomyMath.MulDiv(qty, g.MassKgPerUnit, EconomyMath.MilliPerUnit);
                    CarryByPipeline(PipelineOfLink(bestLink), g, qty);
                    buyer.InTransit[good] += qty;
                    ShipByLink(good, qty, buyer, bestLink, Freight.FreightDirection.Import, freightCost);
                }

                m_ShipsLate = false;
                m_OrderDays = Math.Max(m_OrderDays, 0); // by a way that knows better, Ship or ShipByLink has said so
                if (late) m_BoughtLate = true;
                else
                {
                    // One that waits for a haulier's lorry says its days when it leaves; until then what was known stays.
                    m_BoughtQuickly = true;
                    if (!m_WaitsForLorry) m_QuickOrderDays = Math.Max(m_QuickOrderDays, m_OrderDays);
                }

                if (m_WaitsForLorry) m_OrderDays = Math.Max(m_OrderDays, buyer.DeliveryDays[good]);
                m_OrderDays = Math.Max(m_OrderDays, daysBefore);
                need -= qty;
                sure = Math.Max(0, sure - qty);
                quickly = quick;

                // Sellers in town with little each do not use up the rounds: after so many that sold all they had the rest comes
                // from elsewhere. And the last round is for the late way that was passed.
                if (bestFirm != null && !g.IsService && bestFirm.Stock[good] <= 0)
                {
                    soldOut++;
                    round--;
                }
                else if (instead && round == 2 + m_AirRounds)
                {
                    onlyLate = true;
                    round--;
                }

                if (buyer.Cash <= 0) break;
            }

            // Short is what is missing from its usual stock, once it would order for that alone (two fifths gone, as in Order): the
            // days on the way (#1694) are asked for anew each day and are nobody's need yet, nor a sign that a maker is wanted.
            if (!anyOffer && !quick && sure * 10 > usual * 4)
            {
                m_ThisMonth[good].UnmetMu += sure;
                m_ThisMonth[good].ImportValueCents += EconomyMath.Value(sure, g.WorldPriceCents) / 4;
            }

            // A service bought for today is used today.
            if (g.IsService && buyer.Industry.Kind != IndustryKind.Retail)
            {
                m_ThisMonth[good].ConsumedMu += buyer.Stock[good];
                buyer.Stock[good] = 0;
            }
        }

        /// <summary>Sells what local buyers do not take to the regions, through the best link.</summary>
        void Export(Firm f)
        {
            if (f.Industry.Kind != IndustryKind.Producer || f.Workers == 0) return;
            foreach (GoodRate r in f.Industry.Outputs)
            {
                GoodDef g = Catalog.Goods[r.Good];
                if (g.IsService) continue;
                long daily = r.Mu(f.Workers);
                if (f.Stock[r.Good] <= daily * Tuning.ExportAboveStockDays) continue;
                long surplus = f.Stock[r.Good] - daily * 3;

                // The best paying link first; what a full link cannot take goes by the next best,
                // and what none can take today stays in stock for another day.
                m_SharedOut.Clear();
                StartAirTrade();
                for (int round = 0; round < 3 + m_AirRounds && surplus > 0; round++)
                {
                    m_AirSharesOnly = false;
                    ExternalLink best = null;
                    ExternalRegion to = null;
                    long bestNet = 0;
                    foreach (ExternalLink l in m_Links)
                    {
                        if (!LinkCarries(l, g, f, Freight.FreightDirection.Export) || LinkRoomFor(l, g, f, Freight.FreightDirection.Export, surplus) <= 0) continue;
                        long linkFreight = -1;
                        for (int k = 0; k < l.RegionCount; k++)
                        {
                            ExternalRegion region = m_Regions[l.RegionAt(k)];
                            if (region.BoughtToday[r.Good] >= region.DemandMuPerDay[r.Good]) continue;
                            if (linkFreight < 0) linkFreight = LinkFreightPerUnit(l, g, f, Freight.FreightDirection.Export);
                            long net = region.Price[r.Good] - linkFreight;
                            // At the same price a neighbouring town, nearer than the world market, buys first (issue #304).
                            if (net > bestNet || (net == bestNet && best != null && NearerAtSamePrice(region, to)))
                            {
                                bestNet = net;
                                best = l;
                                to = region;
                            }
                        }
                    }

                    if (best == null) break;
                    long byAir = 0;
                    if (SharesByAir(g, f, Freight.FreightDirection.Export, surplus, ref best, ref to, ref byAir)) bestNet = to.Price[r.Good] - byAir;
                    long qty = Math.Min(surplus, to.DemandMuPerDay[r.Good] - to.BoughtToday[r.Good]);
                    qty = Math.Min(qty, LinkRoomFor(best, g, f, Freight.FreightDirection.Export, qty));
                    if (qty <= 0 && PassOverAir(best)) continue;
                    if (qty <= 0) break;
                    long revenue = EconomyMath.Value(qty, to.Price[r.Good]);
                    long freight = EconomyMath.Value(qty, to.Price[r.Good] - bestNet);
                    f.Stock[r.Good] -= qty;
                    f.SoldToday[r.Good] += qty;
                    f.Cash += revenue - freight;
                    f.ThisMonth.Exports += revenue;
                    f.ThisMonth.Freight += freight;
                    to.BoughtToday[r.Good] += qty;
                    best.UsedKgToday += EconomyMath.MulDiv(qty, g.MassKgPerUnit, EconomyMath.MilliPerUnit);
                    CarryByPipeline(PipelineOfLink(best), g, qty);
                    m_ThisMonth[r.Good].ExportedMu += qty;
                    m_ThisMonth[r.Good].ExportCents += revenue;
                    ShipByLink(r.Good, qty, f, best, Freight.FreightDirection.Export, freight);
                    surplus -= qty;
                }
            }
        }

        /// <summary>How much of a good a link can still carry today, in milli-units (long.MaxValue without a limit).</summary>
        static long LinkRoomMu(ExternalLink l, GoodDef g)
        {
            long roomKg = l.RoomKg;
            return roomKg == long.MaxValue ? long.MaxValue : EconomyMath.MulDiv(roomKg, EconomyMath.MilliPerUnit, Math.Max(1, g.MassKgPerUnit));
        }

        // ---------------- Households ----------------

        /// <summary>The sales taxes in force this hour and their summed rate, read by <see cref="Step"/> before the households shop.</summary>
        readonly List<TaxRate> m_SalesTaxes = new List<TaxRate>();
        long m_SalesBp;

        static readonly Comparison<GoodDef> s_ByNecessity =(a, b) => a.Necessity != b.Necessity ? a.Necessity.CompareTo(b.Necessity) : a.Index.CompareTo(b.Index);
        List<GoodDef> m_ConsumerGoods;

        void Shop(HouseholdView h, ref EconomyRandom rng)
        {
            if (h.Persons <= 0) return;
            if (m_ConsumerGoods == null)
            {
                m_ConsumerGoods = Catalog.Goods.Where(g => g.IsConsumer).ToList();
                m_ConsumerGoods.Sort(s_ByNecessity);
            }

            // Spend about the day's share of income, plus a little of any savings above a month's income.
            long budget = h.MonthlyIncomeCents * 95 / 100 / 30 + Math.Max(0, h.CashCents - h.MonthlyIncomeCents) / 60;
            budget = Math.Min(budget, Math.Max(0, h.CashCents));
            long incomePerPerson = h.MonthlyIncomeCents / h.Persons;
            long ratioMilli = EconomyMath.Clamp(incomePerPerson * 1000 / Math.Max(1, Tuning.ReferenceIncomePerPersonCents), 250, 4000);
            // Sales taxes (local ones and the state's VAT) are paid on top of shop and service prices; read once an hour by Step.
            List<TaxRate> sales = m_SalesTaxes;
            long salesBp = m_SalesBp;
            bool hasSalesTax = salesBp > 0;

            IGoodsBoughtElsewhere elsewhere = Services.Households as IGoodsBoughtElsewhere;
            foreach (GoodDef g in m_ConsumerGoods)
            {
                // Goods the households' own model buys (issue #575: cars, their fuel): not twice.
                if (elsewhere != null && elsewhere.BuysElsewhere(g)) continue;

                // Demand scales with income by the good's elasticity: 1 + e (ratio - 1).
                long scaleMilli = Math.Max(100, 1000 + (long)g.IncomeElasticityMilli * (ratioMilli - 1000) / 1000);
                long micro = g.HouseholdMicroPerPersonDay * h.Persons * scaleMilli / 1000;
                // Bad weather keeps people from the shops and terraces, but essentials are bought anyway (issue #339).
                if (g.Necessity >= 20) micro = micro * WeatherSpendingPermille / 1000;
                long qty = micro / 1000;
                if (rng.Range(1000) < micro % 1000) qty++;
                if (qty <= 0) continue;

                // At the shop today's shopping trip goes to, if it sells the good (issue #303); else the best within reach.
                Firm shop = TripShop(h.Id, g);
                if (shop != null && StaffCanSell(shop, g.Index) <= 0) shop = null; // its tills are full today: the next one (issue #1788)
                long bestScore = long.MaxValue;
                foreach (Firm s in shop != null ? s_NoFirms : m_Offering[g.Index])
                {
                    if (s.Industry.Kind != IndustryKind.Retail && s.Industry.Kind != IndustryKind.Service || s.Stock[g.Index] <= 0) continue;
                    if (s.WorkPermille == 0) continue; // shut by an outage
                    long d = s.Position.DistanceTo(h.Home);
                    if (d > Tuning.MaxShoppingDistanceM) continue;
                    long score = s.Price[g.Index] * (20_000 + d) / 20_000; // 5 % per km of the way
                    if (score < bestScore && StaffCanSell(s, g.Index) > 0)
                    {
                        bestScore = score;
                        shop = s;
                    }
                }

                long price = shop != null ? shop.Price[g.Index] : g.WorldPriceCents + EconomyMath.ApplyBp(g.WorldPriceCents, Tuning.OutsideShoppingMarkupBp);
                if (shop != null) qty = Math.Min(Math.Min(qty, shop.Stock[g.Index]), StaffCanSell(shop, g.Index));
                long value = EconomyMath.Value(qty, price);
                long tax = hasSalesTax && shop != null ? EconomyMath.ApplyBp(value, salesBp) : 0;
                long allowed = g.Necessity < 20 ? Math.Max(0, h.CashCents) : budget;
                if (value + tax > allowed)
                {
                    long cut = value + tax <= 0 ? 0 : EconomyMath.MulDiv(qty, allowed, value + tax);
                    m_ThisMonth[g.Index].UnmetMu += qty - cut;
                    qty = cut;
                    value = EconomyMath.Value(qty, price);
                    tax = hasSalesTax && shop != null ? EconomyMath.ApplyBp(value, salesBp) : 0;
                }

                if (qty <= 0 || !Services.Households.TryDebit(h.Id, value + tax, MoneyReason.Purchase)) continue;
                budget -= value + tax;
                h.CashCents -= value + tax;
                m_ThisMonth[g.Index].SoldToHouseholdsMu += qty;
                m_ThisMonth[g.Index].ConsumedMu += qty;
                if (shop != null)
                {
                    shop.Stock[g.Index] -= qty;
                    shop.SoldToday[g.Index] += qty;
                    shop.Cash += value;
                    shop.ThisMonth.Sales += value;
                    m_ThisMonth[g.Index].PriceSumCents += price;
                    m_ThisMonth[g.Index].PriceCount++;
                    if (tax > 0)
                    {
                        foreach (TaxRate t in sales) ReceiveShare(t, EconomyMath.ApplyBp(value, t.RateBp));
                    }
                }
                else
                {
                    // Bought in a neighbouring town or online: the money leaves, and shows room for a local shop.
                    m_ThisMonth[g.Index].ImportValueCents += value;
                    m_ThisMonth[g.Index].ImportCents += value;
                }
            }
        }

        // ---------------- Labour market ----------------

        sealed class SeekerGrid
        {
            const int CellM = 2000;
            readonly Dictionary<long, List<int>> m_Cells = new Dictionary<long, List<int>>();
            readonly List<JobSeeker> m_All;
            readonly bool[] m_Taken;

            public SeekerGrid(List<JobSeeker> all, SkillLevel skill)
            {
                m_All = all;
                m_Taken = new bool[all.Count];
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Skill != skill) continue;
                    long key = Key(all[i].Home);
                    if (!m_Cells.TryGetValue(key, out List<int> list)) m_Cells[key] = list = new List<int>();
                    list.Add(i);
                }
            }

            static long Key(MapPoint p) => ((long)EconomyMath.FloorDiv(p.X, CellM) << 32) ^ (uint)EconomyMath.FloorDiv(p.Z, CellM);

            public int Count { get; private set; }

            /// <summary>Free seekers in reach waiting to be tried, as metres &lt;&lt; 32 | index (so nearest, then lowest index, is least): a list, a min-heap once a few were refused.</summary>
            readonly List<long> m_Heap = new List<long>();

            /// <summary>
            /// The nearest free seeker within <paramref name="maxM"/> that
            /// <paramref name="ok"/> accepts (ties to the lower index), taken; or -1.
            /// Candidates are tried nearest first and the search stops at the
            /// first accepted (issue #441), so <paramref name="ok"/>, a route
            /// search in the game, runs once for a reachable neighbour rather
            /// than for every seeker nearer than the best found so far.
            /// </summary>
            public int TakeNearest(MapPoint at, long maxM, Func<JobSeeker, bool> ok)
            {
                maxM = Math.Min(maxM, int.MaxValue);
                int cx = (int)EconomyMath.FloorDiv(at.X, CellM), cz = (int)EconomyMath.FloorDiv(at.Z, CellM);
                int rings = (int)(maxM / CellM) + 1;
                // Candidates wait in a plain list, the nearest found by a scan: the first or second
                // usually comes. After a few who cannot, the rest become a heap.
                m_Heap.Clear();
                bool heaped = false;
                int refused = 0;
                for (int ring = 0; ring <= rings; ring++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        for (int dz = -ring; dz <= ring; dz++)
                        {
                            if (Math.Abs(dx) != ring && Math.Abs(dz) != ring) continue;
                            long key = ((long)(cx + dx) << 32) ^ (uint)(cz + dz);
                            if (!m_Cells.TryGetValue(key, out List<int> list)) continue;
                            foreach (int i in list)
                            {
                                if (m_Taken[i]) continue;
                                long d = m_All[i].Home.DistanceTo(at);
                                if (d > maxM) continue;
                                if (heaped) Push(d << 32 | (uint)i);
                                else m_Heap.Add(d << 32 | (uint)i);
                            }
                        }
                    }

                    // Anyone in a further ring is at least ring * CellM away: those nearer are tried now, nearest first.
                    long sure = ring == rings ? long.MaxValue : (long)ring * CellM;
                    while (m_Heap.Count > 0)
                    {
                        long next;
                        if (heaped)
                        {
                            if ((m_Heap[0] >> 32) >= sure) break;
                            next = Pop();
                        }
                        else
                        {
                            int at0 = 0;
                            for (int k = 1; k < m_Heap.Count; k++)
                            {
                                if (m_Heap[k] < m_Heap[at0]) at0 = k;
                            }

                            next = m_Heap[at0];
                            if ((next >> 32) >= sure) break;
                            m_Heap[at0] = m_Heap[m_Heap.Count - 1];
                            m_Heap.RemoveAt(m_Heap.Count - 1);
                        }

                        int i = (int)(uint)next;
                        if (ok(m_All[i]))
                        {
                            m_Heap.Clear();
                            m_Taken[i] = true;
                            return i;
                        }

                        if (!heaped && ++refused >= 4)
                        {
                            Heapify();
                            heaped = true;
                        }
                    }
                }

                m_Heap.Clear();
                return -1;
            }

            /// <summary>Makes the candidates a min-heap in place (Floyd's, linear time).</summary>
            void Heapify()
            {
                for (int start = m_Heap.Count / 2 - 1; start >= 0; start--)
                {
                    long item = m_Heap[start];
                    int c = start, last = m_Heap.Count;
                    while (true)
                    {
                        int l = 2 * c + 1;
                        if (l >= last) break;
                        int r = l + 1;
                        int m = r < last && m_Heap[r] < m_Heap[l] ? r : l;
                        if (m_Heap[m] >= item) break;
                        m_Heap[c] = m_Heap[m];
                        c = m;
                    }

                    m_Heap[c] = item;
                }
            }

            void Push(long item)
            {
                m_Heap.Add(item);
                int c = m_Heap.Count - 1;
                while (c > 0)
                {
                    int p = (c - 1) / 2;
                    if (m_Heap[p] <= item) break;
                    m_Heap[c] = m_Heap[p];
                    c = p;
                }

                m_Heap[c] = item;
            }

            long Pop()
            {
                long top = m_Heap[0];
                int last = m_Heap.Count - 1;
                long item = m_Heap[last];
                m_Heap.RemoveAt(last);
                if (last == 0) return top;
                int c = 0;
                while (true)
                {
                    int l = 2 * c + 1;
                    if (l >= last) break;
                    int r = l + 1;
                    int m = r < last && m_Heap[r] < m_Heap[l] ? r : l;
                    if (m_Heap[m] >= item) break;
                    m_Heap[c] = m_Heap[m];
                    c = m;
                }

                m_Heap[c] = item;
                return top;
            }

            /// <summary>Adds the homes of free seekers within <paramref name="maxM"/> of <paramref name="at"/> not in <paramref name="seen"/>, square by square outwards (a fixed order).</summary>
            public void FreeHomesWithin(MapPoint at, long maxM, HashSet<MapPoint> seen, List<MapPoint> into)
            {
                int cx = (int)EconomyMath.FloorDiv(at.X, CellM), cz = (int)EconomyMath.FloorDiv(at.Z, CellM);
                int rings = (int)(Math.Min(maxM, int.MaxValue) / CellM) + 1;
                for (int ring = 0; ring <= rings; ring++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        for (int dz = -ring; dz <= ring; dz++)
                        {
                            if (Math.Abs(dx) != ring && Math.Abs(dz) != ring) continue;
                            if (!m_Cells.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out List<int> list)) continue;
                            foreach (int i in list)
                            {
                                if (!m_Taken[i] && m_All[i].Home.DistanceTo(at) <= maxM && seen.Add(m_All[i].Home)) into.Add(m_All[i].Home);
                            }
                        }
                    }
                }
            }

            public bool IsTaken(int i) => m_Taken[i];

            public void Take(int i) => m_Taken[i] = true;

            public int Free()
            {
                int n = 0;
                foreach (List<int> list in m_Cells.Values)
                {
                    foreach (int i in list)
                    {
                        if (!m_Taken[i]) n++;
                    }
                }

                return n;
            }
        }

        /// <summary>
        /// Commute times asked while hiring, by home and workplace (issue #441):
        /// the networks do not change during the day's matching, which runs in one
        /// step, so each pair is asked of <see cref="ITravelTimes"/> once (people
        /// of a block of flats share a home, and a vacancy asks again about those
        /// it could not reach for the one before). Cleared before and after.
        /// </summary>
        readonly Dictionary<(MapPoint, MapPoint), int> m_CommutesToday = new Dictionary<(MapPoint, MapPoint), int>();

        MapPoint m_HiringAt;
        Func<JobSeeker, bool> m_CanCommute;

        /// <summary>Commute queries passed on to <see cref="ITravelTimes"/> so far (tests and profiling).</summary>
        public long CommuteQueries { get; private set; }

        int CommuteSecondsToday(MapPoint from, MapPoint to)
        {
            if (m_CommutesToday.TryGetValue((from, to), out int seconds)) return seconds;
            CommuteQueries++;
            seconds = Services.Travel.CommuteSeconds(from, to);
            m_CommutesToday[(from, to)] = seconds;
            return seconds;
        }

        /// <summary>
        /// Refusals at one workplace (seekers who cannot get there) before the
        /// rest of its candidates are asked in one search backwards from it
        /// (<see cref="ICommutesTo"/>, issue #550). A vacancy usually hires one
        /// of the first two it asks; a workplace that keeps being refused (across
        /// a river, at the end of a long road) asks about everyone at once.
        /// </summary>
        public const int BatchAfterRefusals = 8;

        /// <summary>Fewest homes worth one search backwards from a road link for its out-commuters.</summary>
        public const int BatchMinHomes = 4;

        /// <summary>Searches made for many homes at once (<see cref="ICommutesTo"/>) so far (tests and profiling).</summary>
        public long CommuteBatches { get; private set; }

        readonly Dictionary<MapPoint, int> m_RefusedAt = new Dictionary<MapPoint, int>();
        readonly List<MapPoint> m_BatchFroms = new List<MapPoint>();
        readonly HashSet<MapPoint> m_BatchSeen = new HashSet<MapPoint>();
        SeekerGrid[] m_HiringGrids;
        long m_HiringMaxM;

        /// <summary>Asks the commutes from <see cref="m_BatchFroms"/> (those not asked yet today) to <paramref name="to"/> in one search, into today's answers.</summary>
        void BatchTo(MapPoint to, int maxSeconds)
        {
            if (!(Services.Travel is ICommutesTo many)) return;
            int keep = 0;
            for (int k = 0; k < m_BatchFroms.Count; k++)
            {
                if (!m_CommutesToday.ContainsKey((m_BatchFroms[k], to))) m_BatchFroms[keep++] = m_BatchFroms[k];
            }

            m_BatchFroms.RemoveRange(keep, m_BatchFroms.Count - keep);
            if (m_BatchFroms.Count == 0) return;
            var seconds = new int[m_BatchFroms.Count];
            CommuteBatches++;
            many.CommuteSecondsTo(to, m_BatchFroms, maxSeconds, seconds);
            for (int k = 0; k < m_BatchFroms.Count; k++) m_CommutesToday[(m_BatchFroms[k], to)] = seconds[k];
        }

        /// <summary>A seeker cannot get to the workplace being hired for: after a few, everyone within reach is asked at once.</summary>
        void Refused(MapPoint at)
        {
            m_RefusedAt.TryGetValue(at, out int n);
            m_RefusedAt[at] = ++n;
            if (n != BatchAfterRefusals || !(Services.Travel is ICommutesTo) || m_HiringGrids == null) return;
            m_BatchFroms.Clear();
            m_BatchSeen.Clear();
            foreach (SeekerGrid g in m_HiringGrids) g.FreeHomesWithin(at, m_HiringMaxM, m_BatchSeen, m_BatchFroms);
            BatchTo(at, Tuning.MaxCommuteSeconds);
        }

        /// <summary>
        /// Whether a slice of firms hires in a step from <paramref name="previousHour"/>
        /// (done) to <paramref name="hour"/>: its hour of the day is among those
        /// passed, all of them when a whole day or more went by (#814). Firms hire
        /// in their own slice's hour, as they produce, so the day's hiring is not
        /// one hitch at midnight. Only the calendar decides, the same on every
        /// machine and after a load.
        /// </summary>
        public static bool SliceDue(int slice, long previousHour, long hour)
        {
            long passed = hour - previousHour;
            if (passed <= 0) return false;
            if (passed >= Slices) return true;
            long first = previousHour + 1;
            long firstSlice = first - EconomyMath.FloorDiv(first, Slices) * Slices;
            long ahead = slice - firstSlice;
            if (ahead < 0) ahead += Slices;
            return ahead < passed;
        }

        void MatchJobs(long previousHour, long hour, bool dayStarts)
        {
            m_CommutesToday.Clear();
            m_RefusedAt.Clear();
            try
            {
                MatchJobsToday(previousHour, hour, dayStarts);
            }
            finally
            {
                m_CommutesToday.Clear();
                m_RefusedAt.Clear();
                m_HiringGrids = null;
            }
        }

        void MatchJobsToday(long previousHour, long hour, bool dayStarts)
        {
            bool[] due = new bool[Slices];
            for (int k = 0; k < Slices; k++) due[k] = SliceDue(k, previousHour, hour);
            // The public posts and the out-commuters are once a day: the posts first thing, the regions' jobs last.
            bool dayEnds = due[Slices - 1];
            if (dayStarts) CheckOutsideJobs(); // before the seekers: anyone who lost a job outside looks again today
            // Most hours of a staffed town have nothing to fill: no seekers are gathered then.
            if (!dayEnds && !AnyOpenPost(due) && !(dayStarts && AnyOpenPublicPost())) return;
            m_Seekers.Clear();
            Services.Households.GetJobSeekers(m_Seekers);
            var grids = new SeekerGrid[GoodDef.SkillCount];
            for (int s = 0; s < grids.Length; s++) grids[s] = new SeekerGrid(m_Seekers, (SkillLevel)s);
            long maxM = (long)Tuning.MaxCommuteSeconds * 8; // about 30 km/h door to door
            m_HiringGrids = grids;
            m_HiringMaxM = maxM;
            CountLinkCommuters();

            // Public services hire first (issue #299): steady posts at the going wage.
            if (dayStarts) HirePublicStaff(grids, maxM, new int[GoodDef.SkillCount]);

            int count = m_Firms.Count;
            int start = count == 0 ? 0 : (int)(GameCalendar.DayNumber(NowMs) % count);
            for (int k = 0; k < count; k++)
            {
                Firm f = m_Firms[(start + k) % count];
                if (f.State != FirmState.Active || !f.HasPremises || !due[f.Id % Slices]) continue;
                for (int s = 0; s < GoodDef.SkillCount; s++)
                {
                    var skill = (SkillLevel)s;
                    int open = f.TargetAt(skill) - f.WorkersAt(skill);
                    for (; open > 0; open--)
                    {
                        if (!Hire(f, skill, grids, maxM)) break;
                    }
                }
            }

            // Residents still looking take work in the regions (issue #302), once the day's firms have hired.
            if (dayEnds) HireOutCommuters(grids);

            int[] vacancies = OpenPosts();
            for (int s = 0; s < GoodDef.SkillCount; s++)
            {
                Labour[s].Vacancies = vacancies[s];
                Labour[s].Seekers = grids[s].Free();
            }

            CountEmployed();
        }

        /// <summary>Whether a firm of a due slice has a post to fill: the hour's hiring has something to do.</summary>
        bool AnyOpenPost(bool[] due)
        {
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || !f.HasPremises || !due[f.Id % Slices]) continue;
                for (int s = 0; s < GoodDef.SkillCount; s++)
                {
                    if (f.TargetAt((SkillLevel)s) > f.WorkersAt((SkillLevel)s)) return true;
                }
            }

            return false;
        }

        bool AnyOpenPublicPost()
        {
            foreach (PublicEmployer e in PublicStaff.Employers)
            {
                for (int s = 0; s < GoodDef.SkillCount; s++)
                {
                    if (e.Posts[s] > e.WorkersAt((SkillLevel)s)) return true;
                }
            }

            return false;
        }

        /// <summary>The posts open now by skill: the firms' and the public services' (#814: counted after each hour's hiring).</summary>
        int[] OpenPosts()
        {
            var open = new int[GoodDef.SkillCount];
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active || !f.HasPremises) continue;
                for (int s = 0; s < GoodDef.SkillCount; s++) open[s] += Math.Max(0, f.TargetAt((SkillLevel)s) - f.WorkersAt((SkillLevel)s));
            }

            foreach (PublicEmployer e in PublicStaff.Employers)
            {
                for (int s = 0; s < GoodDef.SkillCount; s++) open[s] += Math.Max(0, e.Posts[s] - e.WorkersAt((SkillLevel)s));
            }

            return open;
        }

        bool Hire(Firm f, SkillLevel skill, SeekerGrid[] grids, long maxM) => HireAt(f.Position, f.Employees, skill, grids, maxM, f, null);

        /// <summary>Hires one person of <paramref name="skill"/> into <paramref name="staff"/> at a workplace: a firm's, or a public service building's (<paramref name="employer"/>).</summary>
        bool HireAt(MapPoint at, List<Employee> staff, SkillLevel skill, SeekerGrid[] grids, long maxM, Firm f, PublicEmployer employer)
        {
            long wage = Labour[(int)skill].WageCents;
            m_HiringAt = at;
            m_CanCommute ??= j =>
            {
                int t = CommuteSecondsToday(j.Home, m_HiringAt);
                if (t >= 0 && t <= Tuning.MaxCommuteSeconds) return true;
                Refused(m_HiringAt);
                return false;
            };

            // A local person of that skill, else one a level above (paid for the job).
            for (int s = (int)skill; s <= Math.Min((int)skill + 1, GoodDef.SkillCount - 1); s++)
            {
                int i = grids[s].TakeNearest(at, maxM, m_CanCommute);
                if (i < 0) continue;
                JobSeeker j = m_Seekers[i];
                staff.Add(new Employee { PersonId = j.PersonId, HouseholdId = j.HouseholdId, Skill = skill, MonthlyWageCents = wage, RegionId = -1 });
                if (f != null) Employ(j.PersonId, f, wage);
                else EmployPublic(j.PersonId, employer, wage);
                return true;
            }

            // An in-commuter from a region connected by a link, if the wage is worth the trip. They come in
            // by their region's link nearest the job; when it is full (its road's morning peak, see
            // RoadLinkCapacity), nobody more from that region takes the job and it waits for someone else.
            foreach (ExternalLink l in m_Links)
            {
                if (!l.CarriesCommuters) continue;
                for (int k = 0; k < l.RegionCount; k++)
                {
                    ExternalRegion r = m_Regions[l.RegionAt(k)];
                    if (r.CommutersAvailable[(int)skill] <= 0 || r.WageCents[(int)skill] > wage) continue;
                    if (!l.HasCommuterRoom || CommuterLink(r.Id, at) != l) continue;
                    int t = CommuteSecondsToday(l.View.Position, at);
                    if (t < 0 || t > Tuning.MaxCommuteSeconds) continue;
                    r.CommutersAvailable[(int)skill]--;
                    l.Commuters++;
                    staff.Add(new Employee { PersonId = -(m_NextInCommuterId++), HouseholdId = -1, Skill = skill, MonthlyWageCents = wage, RegionId = r.Id });
                    return true;
                }
            }

            return false;
        }

        void LayOff(Firm f, int keep)
        {
            while (f.Employees.Count > keep)
            {
                // Last in, first out; skill levels over target go first.
                int pick = f.Employees.Count - 1;
                for (int i = f.Employees.Count - 1; i >= 0; i--)
                {
                    if (f.WorkersAt(f.Employees[i].Skill) > f.TargetAt(f.Employees[i].Skill))
                    {
                        pick = i;
                        break;
                    }
                }

                Employee e = f.Employees[pick];
                f.Employees.RemoveAt(pick);
                if (e.HouseholdId >= 0) Services.Households.SetEmployment(e.PersonId, -1, default, 0);
                else if (e.RegionId >= 0) m_Regions[e.RegionId].CommutersAvailable[(int)e.Skill]++;
            }
        }

        void CountEmployed()
        {
            for (int s = 0; s < GoodDef.SkillCount; s++)
            {
                Labour[s].Employed = 0;
                Labour[s].InCommuters = 0;
            }

            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                foreach (Employee e in f.Employees)
                {
                    if (e.HouseholdId >= 0) Labour[(int)e.Skill].Employed++;
                    else Labour[(int)e.Skill].InCommuters++;
                }
            }

            CountPublicEmployed();
            CountOutCommuters();
        }

        // ---------------- The month ----------------

        void CloseMonth()
        {
            var rng = new EconomyRandom(Seed, StreamFounding, m_LastHour);
            List<TaxRate> incomeTaxes = Budget.MonthlyTaxesOn(TaxBase.Income);
            List<TaxRate> incomeShares = Budget.MonthlyTaxesOn(TaxBase.IncomeTaxCollected);
            List<TaxRate> propertyTaxes = Budget.MonthlyTaxesOn(TaxBase.Property);
            List<TaxRate> profitTaxes = Budget.MonthlyTaxesOn(TaxBase.BusinessProfit);
            // Towns under institutions of their own tax their homes and firms themselves (issue #1414); null: nobody but the main municipality.
            Func<MapPoint, MunicipalBudget> taxedBy = BudgetScope.TaxedBy?.Invoke();

            Services.Sidings?.CloseMonth(this); // who pays for each siding, before anyone does (#1363)
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                MunicipalBudget town = taxedBy?.Invoke(f.Position);

                // Wages: residents are paid net of the local income tax; in-commuters take theirs home.
                foreach (Employee e in f.Employees)
                {
                    f.Cash -= e.MonthlyWageCents;
                    f.ThisMonth.Wages += e.MonthlyWageCents;
                    CreditWage(e, incomeTaxes, incomeShares);
                }

                bool relieved = f.TaxReliefBp > 0 && NowMs < f.TaxReliefUntilMs;
                if (Services.Sites.TryGetSite(f.SiteId, out FirmSite site))
                {
                    long rent = site.MonthlyRentCents;
                    Incentive inc = Budget.IncentiveFor(f.Industry.Id);
                    if (NowMs < f.TaxReliefUntilMs && inc != null && inc.RentSubsidyBp > 0)
                    {
                        long subsidy = EconomyMath.ApplyBp(rent, inc.RentSubsidyBp);
                        Budget.Pay("incentive:rent", subsidy);
                        rent -= subsidy;
                    }

                    // Cheap or free municipal land (issue #312): the budget pays the discount.
                    long land = Budget.Programmes.LandDiscountCents(f.Id, rent, NowMs);
                    if (land > 0)
                    {
                        Budget.Pay(IncentiveProgrammes.LandLine, land);
                        rent -= land;
                    }

                    f.Cash -= rent;
                    f.ThisMonth.Rent += rent;
                    if (site.CityLandlord) Budget.Receive(CityRentLine, rent); // premises in a municipal asset (#418)
                    bool rural = site.LandUse == "agricultural" || site.LandUse == "natural";
                    foreach (TaxRate t in town?.MonthlyTaxesOn(TaxBase.Property) ?? propertyTaxes)
                    {
                        if (t.Scope == PropertyScope.Homes || t.Scope == PropertyScope.Rural && !rural || t.Scope == PropertyScope.Urban && rural) continue;
                        if (town != null) ChargeBusinessTax(f, t, site.AssessedValueCents / 12, false, town);
                        else ChargeBusinessTax(f, InPlace(t, site.Position), site.AssessedValueCents / 12, relieved, Budget);
                    }
                }

                // Utility bills for the premises count with the firm's inputs, before the tax on profit.
                if (Services.Bills.TryBillSite(f.SiteId, out Utilities.UtilityBill bill) && bill.TotalCents > 0)
                {
                    f.Cash -= bill.TotalCents;
                    f.ThisMonth.Inputs += bill.TotalCents;
                    ReceiveTariffs(bill);
                }

                // Its own siding's upkeep and wages (#1363) count with its freight; PayPublicStaff hands the wages to the staff.
                long siding = Services.Sidings?.MonthlyCents(f.SiteId) ?? 0;
                f.Cash -= siding;
                f.ThisMonth.Freight += siding;

                long profit = f.ThisMonth.Profit;
                if (profit > 0)
                {
                    foreach (TaxRate t in town?.MonthlyTaxesOn(TaxBase.BusinessProfit) ?? profitTaxes) ChargeBusinessTax(f, t, profit, relieved && town == null, town ?? Budget);
                }

                f.LastMonth = f.ThisMonth;
                f.ThisMonth = default;
            }

            PayPublicStaff(incomeTaxes, incomeShares);
            PayOutCommuters(incomeTaxes, incomeShares);
            ChargeHouseholds(taxedBy);
            ClearPremisesWanted(); // counted again by the moves and foundings below
            ForgetOldClosures(); // before the reviews below note this month's
            foreach (Firm f in m_Firms)
            {
                if (f.State == FirmState.Active) Review(f);
            }

            UpdateWages();
            FoundFirms(ref rng);

            // Training courses and land leases that ran out (issue #312).
            Budget.Programmes.RunTraining(Services.Households, Budget);
            Budget.Programmes.ExpireLeases(NowMs, id => id >= 0 && id < m_Firms.Count && m_Firms[id].State == FirmState.Active);

            var grants =new EconomyRandom(Seed, StreamGrants, m_LastHour);
            Budget.CloseMonth(NowMs, Services.Households.Population, bp => grants.Chance(bp), Services.TaxZones);

            PrivateUse.CloseMonth(); // last month's days served give the private services' effects (issue #298)
            Array.Copy(m_ThisMonth, m_LastMonth, m_ThisMonth.Length);
            Array.Clear(m_ThisMonth, 0, m_ThisMonth.Length);
            m_OfferingDirty = true;
            CountEmployed();
            RecordMonth();

            foreach (object service in new object[] { Services.Households, Services.Sites, Services.Freight, Services.Travel, Services.Connections })
            {
                (service as IEconomyMonthListener)?.OnEconomyMonthClosed(NowMs);
            }
        }

        /// <summary>A month's wage reaches a resident's household net of the local income tax; in-commuters take theirs home.</summary>
        void CreditWage(Employee e, List<TaxRate> incomeTaxes, List<TaxRate> incomeShares)
        {
            if (e.HouseholdId < 0) return;
            long tax = 0;
            foreach (TaxRate t in incomeTaxes)
            {
                long due = Budget.Rules.TaxDue(t.Id, e.MonthlyWageCents, t.RateBp);
                tax += due;
                ReceiveShare(t, due);
            }

            // A share of the state's income tax (Portugal's IRS participation) is paid by the state, not the worker.
            long stateIncomeTax = EconomyMath.ApplyBp(e.MonthlyWageCents, Budget.Rules.StateIncomeTaxBp);
            foreach (TaxRate t in incomeShares) Budget.Receive("tax:" + t.Id, Budget.Rules.TaxDue(t.Id, stateIncomeTax, t.RateBp));

            Services.Households.Credit(e.HouseholdId, e.MonthlyWageCents - tax, MoneyReason.Wage);
        }

        /// <summary>A property tax as charged at a place: its rate there under the districts' policies as the month began (<see cref="MunicipalBudget.ChargedPropertyRateBp"/>).</summary>
        TaxRate InPlace(TaxRate tax, MapPoint where)
        {
            tax.RateBp = Budget.ChargedPropertyRateBp(tax, where, Services.TaxZones);
            return tax;
        }

        /// <summary>A business tax charged under <paramref name="town"/>'s rules and paid to it; <paramref name="relieved"/>: the main municipality waives its share of its own.</summary>
        void ChargeBusinessTax(Firm f, TaxRate tax, long baseCents, bool relieved, MunicipalBudget town)
        {
            long due = town.Rules.TaxDue(tax.Id, baseCents, tax.RateBp);
            // The municipality can only waive its own taxes.
            if (relieved && !tax.SetByState) due -= EconomyMath.ApplyBp(due, f.TaxReliefBp);
            if (due <= 0) return;
            f.Cash -= due;
            f.ThisMonth.Taxes += due;
            ReceiveShare(tax, due, town);
        }

        /// <summary>The municipal share of a tax paid reaches the budget; the rest goes to the state.</summary>
        void ReceiveShare(TaxRate tax, long due) => ReceiveShare(tax, due, Budget);

        /// <summary>As above, to <paramref name="town"/>'s budget (issue #1414).</summary>
        static void ReceiveShare(TaxRate tax, long due, MunicipalBudget town)
        {
            long share = EconomyMath.ApplyBp(due, tax.MunicipalShareBp);
            if (share > 0) town.Receive("tax:" + tax.Id, share);
        }

        // Property taxes on homes, not on business premises or farmland.
        static List<TaxRate> TaxesOnHomes(MunicipalBudget town)
        {
            List<TaxRate> homes = town.MonthlyTaxesOn(TaxBase.Property);
            HomeTaxes.KeepThoseOnHomes(homes);
            return homes;
        }

        void ChargeHouseholds(Func<MapPoint, MunicipalBudget> taxedBy)
        {
            m_Households.Clear();
            Services.Households.GetHouseholds(m_Households);
            List<TaxRate> homes = TaxesOnHomes(Budget);
            ChargeHomeOwners(homes); // of homes on neighbours' land too: their towns settle with them afterwards (NeighbourLandlords)
            Dictionary<MunicipalBudget, List<TaxRate>> elsewhere = null;
            foreach (HouseholdView h in m_Households)
            {
                if (h.HomeAssessedValueCents > 0)
                {
                    // A town under institutions of its own charges its homes its own taxes (issue #1414).
                    MunicipalBudget own = taxedBy?.Invoke(h.Home);
                    MunicipalBudget town = own ?? Budget;
                    List<TaxRate> taxes = homes;
                    if (own != null)
                    {
                        elsewhere ??= new Dictionary<MunicipalBudget, List<TaxRate>>();
                        if (!elsewhere.TryGetValue(own, out taxes)) elsewhere[own] = taxes = TaxesOnHomes(own);
                    }

                    foreach (TaxRate t in taxes)
                    {
                        long due = HomeTaxes.HouseholdDue(town.Rules, own != null ? t : InPlace(t, h.Home), h.HomeAssessedValueCents, h.OwnsHome, h.Dependants);
                        if (due <= 0) continue;
                        if (Services.Households.TryDebit(h.Id, due, MoneyReason.Tax)) ReceiveShare(t, due, town);
                        else town.NoteUncollected(EconomyMath.ApplyBp(due, t.MunicipalShareBp));
                    }
                }

                foreach (FeeRule fee in Budget.Rules.Fees)
                {
                    Collect(h.Id, "fee:" + fee.Id, Budget.ChargedFeeCents(fee.Id), MoneyReason.Fee);
                }

                // Utility bills, whole or not at all; what the city would have had of an unpaid one is uncollected.
                if (Services.Bills.TryBillHousehold(h.Id, out Utilities.UtilityBill bill) && bill.TotalCents > 0)
                {
                    if (Services.Households.TryDebit(h.Id, bill.TotalCents, MoneyReason.Utility)) ReceiveTariffs(bill);
                    else Budget.NoteUncollected(bill.CityCents);
                }
            }
        }

        /// <summary>
        /// The homes let or empty whose owners paid property tax at the last month end, as they were then: what a
        /// neighbour's part is worked out from in the same tick (<see cref="Politics.NeighbourLandlords"/>). Not saved.
        /// </summary>
        public IReadOnlyList<LetHomes> ChargedLetHomes => m_LetHomes;

        /// <summary>Owners pay their part of the property tax on the homes they let or keep empty (issue #1781).</summary>
        void ChargeHomeOwners(List<TaxRate> homeTaxes)
        {
            m_LetHomes.Clear();
            if (Services.HomeOwners == null || homeTaxes.Count == 0) return;
            Services.HomeOwners.GetLetHomes(m_LetHomes);
            foreach (LetHomes let in m_LetHomes)
            {
                long owed = 0;
                foreach (TaxRate t in homeTaxes)
                {
                    long due = HomeTaxes.OwnerDue(Budget.Rules, InPlace(t, let.Position), let);
                    if (due <= 0) continue;
                    owed += due;
                    ReceiveShare(t, due);
                }

                if (owed > 0) Services.HomeOwners.Charge(let.Id, owed);
            }
        }

        /// <summary>The lines of a paid bill the municipality collects reach the budget as "tariff:electricity" and so on.</summary>
        void ReceiveTariffs(in Utilities.UtilityBill bill)
        {
            foreach (Utilities.UtilityBillLine line in Utilities.UtilityTariffs.Lines)
            {
                if (bill.CityCollects(line)) Budget.Receive("tariff:" + Utilities.UtilityTariffs.Id(line), bill[line]);
            }
        }

        void Collect(int household, string line, long cents, MoneyReason reason)
        {
            if (cents <= 0) return;
            if (Services.Households.TryDebit(household, cents, reason)) Budget.Receive(line, cents);
            else Budget.NoteUncollected(cents);
        }

        /// <summary>Grow, shrink, move or close, from last month's results.</summary>
        void Review(Firm f)
        {
            if (!f.HasPremises)
            {
                ReviewWithoutPremises(f);
                return;
            }

            FirmAccounts a = f.LastMonth;
            // Goods are paid for when they are ordered: those on the way are not lost (#1783), so the month's rise in them counts as
            // kept, and what has come in since and was not bought again as spent.
            long ahead = AheadCents(f), profit = a.Profit + ahead - f.AheadCents;
            f.AheadCents = ahead;
            long margin = a.Revenue <= 0 ? -10_000 : profit * 10_000 / a.Revenue;
            f.LossMonths = profit < 0 ? f.LossMonths + 1 : 0;
            f.IdleMonths = f.Workers == 0 || a.Revenue == 0 ? f.IdleMonths + 1 : 0;

            long monthlyWages = Math.Max(1, a.Wages);
            if (f.IdleMonths >= 4 || f.LossMonths >= 3 && f.Cash < 0 || f.Cash < -3 * monthlyWages)
            {
                // TRANSLATORS: "{0} went bankrupt": A name or label in the economy world. {0} is a value | "{0} closed for lack of busines": A name or label in the economy world. {0} is a value
                CloseFirm(f, f.Cash < 0 ? Translations.Mark("{0} went bankrupt") : Translations.Mark("{0} closed for lack of business"));
                return;
            }

            bool staffed = f.Workers * 10 >= f.TargetWorkers * 9;
            bool strong = DemandIsStrong(f);
            bool weak = DemandIsWeak(f);
            int step = Math.Max(1, f.TargetWorkers / 10);
            if (staffed && margin > 500 && strong && f.Cash > monthlyWages)
            {
                f.TargetWorkers = Math.Min(f.Industry.MaxWorkers, f.TargetWorkers + step);
                if (f.TargetWorkers > f.Capacity && !Relocate(f)) f.TargetWorkers = f.Capacity;
            }
            else if (margin < 0 || weak)
            {
                f.TargetWorkers = Math.Max(f.Industry.MinWorkers, f.TargetWorkers - step);
                LayOff(f, f.TargetWorkers);
            }
        }

        bool DemandIsStrong(Firm f)
        {
            foreach (int g in f.Industry.Offers())
            {
                switch (f.Industry.Kind)
                {
                    case IndustryKind.Retail:
                        if (f.LastMonth.Sales >= f.Industry.SalesCentsPerWorkerDay * Math.Max(1, f.Workers) * 25 * 85 / 100) return true;
                        break;
                    case IndustryKind.Service:
                    case IndustryKind.Office:
                        if (f.SoldYesterday[g] * 100 >= DailyOutput(f, g) * 85) return true;
                        break;
                    default:
                        if (f.Stock[g] < DailyOutput(f, g) * 3) return true;
                        break;
                }
            }

            return false;
        }

        bool DemandIsWeak(Firm f)
        {
            foreach (int g in f.Industry.Offers())
            {
                switch (f.Industry.Kind)
                {
                    case IndustryKind.Retail:
                        return f.LastMonth.Sales < f.WeakSalesCents;
                    case IndustryKind.Service:
                    case IndustryKind.Office:
                        if (f.SoldYesterday[g] * 100 < DailyOutput(f, g) * 40) return true;
                        break;
                    default:
                        if (f.Stock[g] > DailyOutput(f, g) * 15) return true;
                        break;
                }
            }

            return false;
        }

        bool Relocate(Firm f)
        {
            int area = f.TargetWorkers * f.Industry.FloorAreaPerWorkerM2;
            if (!Services.Sites.TryFindSite(f.Industry.LandUse, f.Industry.PollutionClass, area, ResourceNeeded(f.Industry), f.Position, out FirmSite site) || site.Id == f.SiteId)
            {
                WantPremises(f.Industry, area);
                return false;
            }

            MoveInto(f, site);
            // TRANSLATORS: A name or label in the economy world. {0} is a value
            m_Events.Add(new EconomyEvent(0, Translations.Mark("{0} moves to bigger premises"), null, f.Position, f.Industry.Name));
            return true;
        }

        /// <summary>
        /// The firm leaves the premises it has, if any, for these, pays for the move and tells its staff. A move it was
        /// <paramref name="forced"/> into costs at most a month's wages and never more than it has: finding premises does not bankrupt it.
        /// </summary>
        void MoveInto(Firm f, FirmSite site, bool forced = false)
        {
            if (f.HasPremises) Services.Sites.Vacate(f.SiteId);
            Services.Sites.Occupy(site.Id, f.Id);
            Budget.Programmes.EndLease(f.Id); // it leaves the cheap land it was founded on (issue #312)
            long moving =(long)f.FloorAreaM2 * 50_00; // about 50 per square metre to move
            if (forced)
            {
                long wages = 0;
                foreach (Employee e in f.Employees) wages += e.MonthlyWageCents;
                moving = Math.Min(moving, Math.Max(0, Math.Min(wages, f.Cash)));
            }

            f.Cash -= moving;
            f.ThisMonth.Rent += moving;
            f.SiteId = site.Id;
            f.Position = site.Position;
            f.FloorAreaM2 = site.FloorAreaM2;
            m_OfferingDirty = true;
            foreach (Employee e in f.Employees)
            {
                if (e.HouseholdId >= 0) Employ(e.PersonId, f, e.MonthlyWageCents);
            }
        }

        void CloseFirm(Firm f, string why)
        {
            NoteClosure(f);
            LayOff(f, 0);
            if (f.HasPremises) Services.Sites.Vacate(f.SiteId);
            f.State = FirmState.Closed;
            m_OfferingDirty = true;
            Closed++;
            m_Events.Add(new EconomyEvent(1, why, null, f.Position, f.Industry.Name));
        }

        void UpdateWages()
        {
            long minimum = Budget.Rules.MinimumWageMonthCents;
            for (int s = 0; s < GoodDef.SkillCount; s++)
            {
                SkillMarket m = Labour[s];
                long jobs = m.Employed + m.InCommuters + m.Vacancies;
                long people = m.Employed + m.Seekers;
                long pressureBp = (m.Vacancies - m.Seekers) * EconomyMath.BasisPoints / Math.Max(1, Math.Max(jobs, people));
                long stepBp = EconomyMath.Clamp(pressureBp / 10, -Tuning.MaxWageStepBp, Tuning.MaxWageStepBp);
                m.WageCents = Math.Max(minimum, m.WageCents + EconomyMath.ApplyBp(m.WageCents, stepBp));
                Labour[s] = m;
            }

            // Pay rises reach people already in work; cuts only reach new hires.
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                for (int i = 0; i < f.Employees.Count; i++)
                {
                    Employee e = f.Employees[i];
                    long market = Labour[(int)e.Skill].WageCents;
                    if (market <= e.MonthlyWageCents) continue;
                    e.MonthlyWageCents = market;
                    f.Employees[i] = e;
                    if (e.HouseholdId >= 0) Employ(e.PersonId, f, market);
                }
            }

            RaisePublicWages();
            CloseOutsideJobsMonth();
        }

        // ---------------- New firms ----------------

        /// <summary>What a new firm of the industry would turn over in a month, at world prices, in cents.</summary>
        long ExpectedMonthlyRevenue(IndustryDef i)
        {
            if (i.Kind == IndustryKind.Retail) return i.SalesCentsPerWorkerDay * i.StartWorkers * 30;
            long perDay = 0;
            foreach (GoodRate r in i.Outputs) perDay += r.ValuePerWorkerDay(Catalog.Goods[r.Good].WorldPriceCents);
            return perDay * i.StartWorkers * 30;
        }

        /// <summary>Whether making the industry's goods pays at world prices: output beats inputs and wages by a quarter.</summary>
        bool PaysAtWorldPrices(IndustryDef i)
        {
            if (i.Kind != IndustryKind.Producer) return false;
            long perDay = 0;
            foreach (GoodRate r in i.Outputs) perDay += r.ValuePerWorkerDay(Catalog.Goods[r.Good].WorldPriceCents);
            foreach (GoodRate r in i.Inputs) perDay -= r.ValuePerWorkerDay(Catalog.Goods[r.Good].WorldPriceCents);
            long wage = 0;
            for (int s = 0; s < GoodDef.SkillCount; s++) wage += Labour[s].WageCents * i.SkillMixMilli[s] / 1000;
            return perDay * 30 > wage * 125 / 100;
        }

        /// <summary>Whether job seekers (or residents working outside, who come back for work in the city, or in-commuters) could staff a new firm of the industry twice over.</summary>
        bool WorkersAvailableFor(IndustryDef i)
        {
            for (int s = 0; s < GoodDef.SkillCount; s++)
            {
                int need = (i.StartWorkers * i.SkillMixMilli[s] + 999) / 1000 * 2;
                if (need == 0) continue;
                int have = Labour[s].Seekers + Labour[s].OutCommuters;
                if (m_Links.Count > 0)
                {
                    foreach (ExternalRegion r in m_Regions) have += r.CommutersAvailable[s];
                }

                if (have < need) return false;
            }

            return true;
        }

        void FoundFirms(ref EconomyRandom rng)
        {
            int population = Services.Households.Population;
            int taxesLeave = TaxBurden.BusinessPermille(TaxBurden.BusinessBp(Budget));
            int budget = Tuning.FoundingsBase + population / Math.Max(1, Tuning.ResidentsPerFounding);
            bool anyWorkers = m_Seekers.Count > 0 || OutsideJobs.Count > 0 || m_Regions.Any(r => r.CommutersAvailable.Any(c => c > 0)) && m_Links.Count > 0;

            foreach (IndustryDef i in Catalog.Industries)
            {
                if (budget <= 0) break;
                long signal = 0;
                foreach (int g in i.Offers())
                {
                    // Imports and purchases made outside are room for a local firm; so are shortages.
                    signal += m_ThisMonth[g].ImportValueCents;
                }

                if (!WorkersAvailableFor(i)) continue;
                long expected = Math.Max(1, ExpectedMonthlyRevenue(i));
                long chanceBp = Math.Min(8000, signal * EconomyMath.BasisPoints / (expected * 2));
                if (chanceBp < 1500 && anyWorkers && m_Links.Count > 0 && PaysAtWorldPrices(i)) chanceBp = Math.Max(chanceBp, 1000);
                // A deposit ready to work (#619): nobody in a small town buys gravel to signal a quarry, but a permit
                // and empty premises over the deposit are the city asking for one.
                string resource = ResourceNeeded(i);
                if (resource != null && chanceBp < Tuning.ReadyDepositFoundingBp && anyWorkers && PaysAtWorldPrices(i) &&
                    Services.Sites.TryFindSite(i.LandUse, i.PollutionClass, i.StartWorkers * i.FloorAreaPerWorkerM2, resource, new MapPoint(0, 0), out _))
                {
                    chanceBp = Tuning.ReadyDepositFoundingBp;
                }
                if (signal * 2 < expected && chanceBp < 1000) continue;

                Incentive incentive = Budget.IncentiveFor(i.Id);
                chanceBp += EconomyMath.ApplyBp(chanceBp, Budget.IncentiveBoostBp(incentive));
                chanceBp += EconomyMath.ApplyBp(chanceBp, Budget.Programmes.FoundingBoostBp(i.LandUse)); // cheap land (issue #312)
                chanceBp = chanceBp * taxesLeave / 1000; // heavier business taxes than the region's own put founders off (#1787)
                if (!rng.Chance(chanceBp)) continue;

                MapPoint near = PlaceFor(i, ref rng);
                int area = i.StartWorkers * i.FloorAreaPerWorkerM2;
                if (!Services.Sites.TryFindSite(i.LandUse, i.PollutionClass, area, ResourceNeeded(i), near, out FirmSite site))
                {
                    WantPremises(i, area);
                    continue;
                }

                Firm f = Found(i, site, incentive);
                budget--;
                // TRANSLATORS: A name or label in the economy world. {0} is a value
                m_Events.Add(new EconomyEvent(0, Translations.Mark("New firm: {0}"), null, f.Position, i.Name));
            }
        }

        MapPoint PlaceFor(IndustryDef i, ref EconomyRandom rng)
        {
            // Look near where people live (zoning decides the actual lot); with no
            // residents yet, near a link out, else the middle of the map.
            if (m_Households.Count > 0) return m_Households[rng.Range(m_Households.Count)].Home;
            if (m_Links.Count > 0) return m_Links[rng.Range(m_Links.Count)].View.Position;
            return new MapPoint(0, 0);
        }

        /// <summary>Opens a firm on a site. Founders bring capital for a few months of wages and stock.</summary>
        public Firm Found(IndustryDef industry, FirmSite site, Incentive incentive = null)
        {
            int n = Catalog.Goods.Count;
            var f = new Firm
            {
                Id = m_Firms.Count,
                Industry = industry,
                State = FirmState.Active,
                SiteId = site.Id,
                Position = site.Position,
                FloorAreaM2 = site.FloorAreaM2,
                FoundedMs = NowMs,
                Stock = new long[n],
                InTransit = new long[n],
                DeliveryDays = new int[n],
                QuickDays = new int[n],
                Late = new long[n],
                Price = new long[n],
                UnitCost = new long[n],
                SoldToday = new long[n],
                SoldYesterday = new long[n],
                TargetWorkers = industry.StartWorkers,
            };
            for (int g = 0; g < n; g++)
            {
                long world = Catalog.Goods[g].WorldPriceCents;
                f.UnitCost[g] = world;
                f.Price[g] = industry.Kind == IndustryKind.Retail ? world + EconomyMath.ApplyBp(world, industry.MarkupBp) : world;
            }

            long wages = 0;
            for (int s = 0; s < GoodDef.SkillCount; s++) wages += Labour[s].WageCents * industry.SkillMixMilli[s] / 1000;
            f.Cash = wages * industry.StartWorkers * 4 + ExpectedMonthlyRevenue(industry);
            if (incentive != null)
            {
                f.TaxReliefBp = incentive.TaxReliefBp;
                f.TaxReliefUntilMs = NowMs + incentive.Years * 365L * EconomyMath.MsPerDay;
            }

            Services.Sites.Occupy(site.Id, f.Id);
            Budget.Programmes.TakeUpLand(f.Id, site.LandUse, NowMs);
            m_Firms.Add(f);
            m_OfferingDirty = true;
            Founded++;
            return f;
        }
    }

    /// <summary>A service that wants to know when the economy closed a month (stand-ins use it to roll their figures).</summary>
    public interface IEconomyMonthListener
    {
        void OnEconomyMonthClosed(long calendarMs);
    }
}
