using System;
using System.Collections.Generic;
using System.Linq;
using Lua;
using OpenSquare.Core;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Country and local rules as data, loaded from a Lua ruleset in a package
    /// (see the <c>rulesets</c> key of the manifest). The game ships
    /// <c>core.rules/default</c> (the municipality runs and taxes everything)
    /// and <c>core.rules-portugal/portugal</c>; a scenario can impose one, or
    /// the player picks one for a sandbox game.
    ///
    /// The full format, every field and every hook is documented for script
    /// authors in docs/RULESETS.md. Numbers are converted to fixed point
    /// (centimetres, basis points, thousandths, cents) once, when the ruleset
    /// loads or a hook returns.
    ///
    /// Other systems read the rules through this class (usually as
    /// <see cref="Rules.Current"/>): taxes and debt (economy), elections,
    /// seats and approvals (politics), services (city services), network
    /// owners (utilities, rail, roads), the road code (traffic) and land-use
    /// classes (zoning). Main thread only.
    /// </summary>
    public sealed partial class Ruleset : IDisposable
    {
        /// <summary>Package id + "/" + ruleset id, unique across packages.</summary>
        public string FullId { get; private set; }
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Description { get; private set; }
        public string PackageId { get; private set; }
        /// <summary>The country these rules model, as an ISO 3166 code ("PT"), or empty for a generic ruleset.</summary>
        public string Country { get; private set; }

        /// <summary>
        /// The world regions these rules are for (<c>region = "europe"</c> or a list, #962; ids of
        /// <see cref="Core.Regions.WorldRegions"/>): an invented map shows their assets. Empty: the
        /// country's regions, or every region for a ruleset with no country.
        /// </summary>
        public string[] Regions { get; private set; } = System.Array.Empty<string>();

        /// <summary>The money shown, from the <c>currency</c> table (issue #772, docs/RULESETS.md "Currency"); <c>Currency.None</c> when left out, and then the region kit's shows (issue #1629). Display only.</summary>
        public Core.Setup.Currency Currency { get; private set; } = Core.Setup.Currency.None;

        public ElectionRules Elections { get; private set; }

        /// <summary>When the region's head is elected (<c>elections.region</c>, issue #1409), or null: no regional elections, a seat above the town lasts the game.</summary>
        public Core.Politics.RegionElectionRules RegionElections { get; private set; }

        /// <summary>The government hierarchy: tiers, offices, who appoints whom, what each office may do (docs/GOVERNANCE.md).</summary>
        public Core.Politics.GovernanceDefinition Governance { get; private set; }
        public int ElectionTermYears => Elections.TermYears;
        public IReadOnlyList<TaxRule> Taxes { get; private set; }
        public IReadOnlyList<LandUseClass> LandUseClasses { get; private set; }

        /// <summary>The planning rules of every land-use class, in the same order (the zoning layer stores index + 1).</summary>
        public IReadOnlyList<Core.Zoning.ZoneRules> Zones { get; private set; }

        /// <summary>How long construction takes.</summary>
        public Core.Zoning.ConstructionRules Construction { get; private set; }
        public IReadOnlyList<ServiceRule> Services { get; private set; }
        public TrafficRules Traffic { get; private set; }

        /// <summary>The aerodrome rules (issue #1415, <c>aerodrome_rules</c>: docs/AVIATION.md "Rules"); null when the ruleset has none (the ICAO defaults).</summary>
        public Core.Air.AerodromeRules Aerodromes { get; private set; }

        /// <summary>The seaplane rules (issue #1424, <c>aerodrome_rules.seaplane</c>: docs/AVIATION.md "Seaplane bases"); null when the ruleset has none (the defaults).</summary>
        public Core.Air.SeaplaneRules Seaplane { get; private set; }
        public DebtRules Debt { get; private set; }

        /// <summary>Costs and parking charges of car parks, bus depots and stops (owners come from <see cref="NetworkOwner"/>).</summary>
        public Core.Transport.TransportRules TransportFacilities { get; private set; }

        /// <summary>Fares, mode choice and transit operators from the <c>transit</c> table (see docs/TRANSIT.md).</summary>
        public Core.Transit.TransitRules Transit { get; private set; }

        /// <summary>Railway engineering per kind (gauge, speed, spacing, limits, power, costs) from the <c>rail</c> table; owners and running sides are added by Rules.RailRulesOf.</summary>
        public Core.Rail.RailRules Rail { get; private set; }

        /// <summary>When each telecommunications technology comes into service and is switched off, from the <c>telecom</c> table (see docs/RULESETS.md).</summary>
        public Core.Utilities.TelecomEras Telecom { get; private set; }

        /// <summary>A private telecom operator's customers and running costs, from the <c>telecom_operator</c> table (issue #1412, see docs/RULESETS.md).</summary>
        public Core.Utilities.TelecomOperatorRules TelecomOperator { get; private set; }

        /// <summary>When households put up rooftop solar and the state's subsidy for it, from the <c>rooftop_solar</c> table (issue #36, see docs/RULESETS.md).</summary>
        public Core.Utilities.RooftopSolarRules RooftopSolar { get; private set; }

        /// <summary>Terms of utility concession contracts from the <c>concessions</c> table (issue #243, see docs/RULESETS.md).</summary>
        public Core.Utilities.ConcessionTerms Concessions { get; private set; }

        /// <summary>The minimum flow below dams and its fines, from the <c>rivers</c> table (issue #395, see docs/RULESETS.md).</summary>
        public Core.Utilities.RiverRules Rivers { get; private set; }

        /// <summary>The municipality's share of regional bodies' utility networks' costs, basis points, from <c>regional_networks.cost_share</c> (issue #578; 0 when left out).</summary>
        public int RegionalCostShareBp { get; private set; }

        /// <summary>Road building, upkeep and demolition prices from the <c>road_costs</c> table; owners are added by Rules.RoadCostRulesOf.</summary>
        public Core.Roads.RoadCostRules RoadCosts { get; private set; }
        /// <summary>What bridges can span and cost, from the <c>bridges</c> table (the game's European defaults where it says nothing).</summary>
        public Core.Roads.Bridges.BridgeRules Bridges { get; private set; }
        /// <summary>Tunnel limits, safety equipment spacing, fit-out prices and speed limits from the <c>tunnels</c> table (docs/TUNNELS.md).</summary>
        public Core.Underground.TunnelRules Tunnels { get; private set; }
        /// <summary>School holidays and day care closures from the <c>school_calendar</c> table, or null for the game's default calendar.</summary>
        public Core.People.SchoolCalendar? SchoolCalendar { get; private set; }

        /// <summary>The <c>public_holidays</c> list (issue #760), or null for the game's default (New Year's Day).</summary>
        public Core.People.PublicHolidayCalendar PublicHolidays { get; private set; }

        /// <summary>The weekly rest days (<c>rest_days</c>, issue #773) where no region of it names the country; null for Saturday and Sunday.</summary>
        public Core.Calendar.WeekShape RestDays { get; private set; }

        /// <summary>The regions of <c>rest_days</c> by ISO country code; null when it has none.</summary>
        public IReadOnlyDictionary<string, Core.Calendar.WeekShape> RestDaysByCountry { get; private set; }

        /// <summary>Factors on the disasters' frequency, overall and per kind, from the <c>disasters</c> table (issue #342); 1 where it says nothing.</summary>
        public Core.Disasters.DisasterRules Disasters { get; private set; } = new Core.Disasters.DisasterRules();

        /// <summary>The region's seismic hazard and building codes from the <c>earthquakes</c> table (issue #346, docs/RULESETS.md "Earthquakes"); null for the defaults.</summary>
        public Core.Disasters.EarthquakeRules Earthquakes { get; private set; }

        /// <summary>The <c>disasters.frequency</c> factor.</summary>
        public double DisasterFrequency => Disasters.Frequency;

        /// <summary>The <c>disasters.kinds[id]</c> factor (1 for a kind left out).</summary>
        public double DisasterKindFactor(string kindId) => Disasters.KindFactor(kindId);

        public bool HasTaxHook => m_TaxDue.Type == LuaValueType.Function;

        readonly LuaSandbox m_Sandbox;
        LuaValue m_TaxDue = LuaValue.Nil;
        CalendarHooks m_Hooks;
        readonly Dictionary<string, List<ApprovalTier>> m_Approvals = new Dictionary<string, List<ApprovalTier>>(StringComparer.Ordinal);
        readonly Dictionary<string, Dictionary<string, GovernmentLevel>> m_Networks = new Dictionary<string, Dictionary<string, GovernmentLevel>>(StringComparer.Ordinal);

        Ruleset(LuaSandbox sandbox)
        {
            m_Sandbox = sandbox;
        }

        public TaxRule Tax(string id) => Taxes.FirstOrDefault(t => t.Id == id);
        public LandUseClass LandUse(string id) => LandUseClasses.FirstOrDefault(c => c.Id == id);
        public ElectedBody Body(string id) => Elections.Bodies.FirstOrDefault(b => b.Id == id);
        public RoadClassRule RoadClass(string id) => Traffic.RoadClasses.FirstOrDefault(c => c.Id == id);

        /// <summary>Who runs a service ("police", "health", ...). A service the ruleset does not name is the municipality's.</summary>
        public ServiceRule Service(string id)
        {
            string name = Core.Services.ServiceIds.Canonical(id);
            return Services.FirstOrDefault(s => s.Id == name) ?? new ServiceRule { Id = name, Owner = GovernmentLevel.Municipality, MunicipalCostShareBp = 10_000 };
        }

        /// <summary>Who owns a part of a network: ("power", "transmission"), ("rail", "heavy"), ("water", "bulk"). Unnamed parts are the municipality's.</summary>
        public GovernmentLevel NetworkOwner(string network, string part) =>
            m_Networks.TryGetValue(network, out var parts) && parts.TryGetValue(part, out GovernmentLevel owner) ? owner : GovernmentLevel.Municipality;

        /// <summary>True when the player may build, demolish, buy or sell that part of a network (state parts too, in god mode).</summary>
        public bool PlayerControlsNetwork(string network, string part) => Rules.PlayerActsAs(NetworkOwner(network, part));

        public IEnumerable<(string network, string part, GovernmentLevel owner)> NetworkOwners =>
            m_Networks.SelectMany(n => n.Value.Select(p => (n.Key, p.Key, p.Value)));

        /// <summary>
        /// Who must approve a decision of a kind (see <see cref="PoliticalActions"/>)
        /// costing <paramref name="amountCents"/>. A kind the ruleset does not
        /// name is the mayor's alone.
        /// </summary>
        public ApprovalTier ApprovalFor(string action, long amountCents = 0)
        {
            if (action == null || !m_Approvals.TryGetValue(action, out List<ApprovalTier> tiers))
            {
                return ApprovalTier.MayorAlone;
            }

            return tiers.First(t => amountCents <= t.UpToCents);
        }

        /// <summary>
        /// Like <see cref="ApprovalFor"/>, for what the player is about to do:
        /// in god mode a decision the state would take is the player's alone.
        /// </summary>
        public ApprovalTier PlayerApprovalFor(string action, long amountCents = 0)
        {
            ApprovalTier tier = ApprovalFor(action, amountCents);
            return Rules.GodMode && tier.By == ApproverKind.State ? ApprovalTier.MayorAlone : tier;
        }

        public IEnumerable<string> ApprovalActions => m_Approvals.Keys.OrderBy(k => k, StringComparer.Ordinal);

        /// <summary>
        /// Projects that need consent (issue #315), from <c>contested_projects</c>:
        /// "service:garbage.landfill", "utility:power.coal", "utility:power.gas_*" and so on
        /// (<see cref="Core.Politics.ContestedProjects"/>). The game's defaults
        /// when the ruleset says nothing; an empty list for none.
        /// </summary>
        public IReadOnlyList<string> ContestedProjects { get; private set; } = Core.Politics.ContestedProjects.Defaults;

        /// <summary>
        /// Whether the state's transfers to municipalities and the region rise and fall with the national
        /// government's line (issue #1794), from <c>government_sets_transfers</c>; false when the ruleset says
        /// nothing: a formula fixed by law.
        /// </summary>
        public bool GovernmentSetsTransfers { get; private set; }

        /// <summary>
        /// The share of the electors who must vote for a referendum's yes to count (issue #1796), basis points,
        /// from <c>referendum_min_turnout</c> (0.5: half of them); 0, no minimum, when the ruleset says nothing.
        /// </summary>
        public int ReferendumMinTurnoutBp { get; private set; }

        /// <summary>
        /// Months a proposal waits after it was turned down before the same one may be put forward again
        /// (<c>proposals.retry_months</c>, issue #1789), and after a referendum said no
        /// (<c>proposals.referendum_retry_months</c>). 0: at once.
        /// </summary>
        public int RetryMonths { get; private set; } = DefaultRetryMonths;

        public int ReferendumRetryMonths { get; private set; } = DefaultReferendumRetryMonths;

        public const int DefaultRetryMonths = 6, DefaultReferendumRetryMonths = 12;

        void ReadProposals(LuaTableReader root)
        {
            LuaTableReader p = root.Table("proposals");
            if (p == null) return;
            RetryMonths = (int)p.Integer("retry_months", DefaultRetryMonths, 0, 60);
            ReferendumRetryMonths = (int)p.Integer("referendum_retry_months", DefaultReferendumRetryMonths, 0, 60);
        }

        /// <summary>Loads every ruleset the packages declare, in load order.</summary>
        public static List<Ruleset> LoadAll(IEnumerable<ModPackage> loadOrder, in SimClock clock, List<string> errors = null)
        {
            var result = new List<Ruleset>();
            List<ModPackage> packages = loadOrder.ToList();

            // Hierarchies first: a ruleset may name one from any package it depends on.
            foreach (ModPackage package in packages)
            {
                GovernanceCatalog.LoadPackage(package, errors);
            }

            foreach (ModPackage package in packages)
            {
                foreach (string path in package.Manifest.Rulesets)
                {
                    try
                    {
                        result.Add(Load(package, path, clock));
                    }
                    catch (Exception e) when (e is ScriptException || e is ModException)
                    {
                        if (errors == null)
                        {
                            throw;
                        }

                        errors.Add(e.Message);
                    }
                }
            }

            return result;
        }

        public static Ruleset Load(ModPackage package, string path, in SimClock clock)
        {
            GovernanceCatalog.LoadPackage(package);
            Ruleset ruleset = FromSource(package.Id, package.ReadText(path), path, clock);
            try
            {
                ruleset.LoadChallengeFile(package, clock); // issue #651: challenges may live in a file of their own
            }
            catch
            {
                ruleset.Dispose();
                throw;
            }

            return ruleset;
        }

        public static Ruleset FromSource(string packageId, string source, string chunkName, in SimClock clock)
        {
            // Every package's rulesets are read, at every start and load, chosen or not: game.command
            // stays closed, but in the chosen ruleset's calendar hooks (CalendarHooks.Run, #509).
            var sandbox = new LuaSandbox(packageId) { CommandsOpen = false };
            try
            {
                sandbox.Enter(clock);
                LuaValue[] returned = sandbox.RunWithoutCommands(source, chunkName);
                if (returned.Length == 0 || !returned[0].TryRead(out LuaTable table))
                {
                    throw new ScriptException($"{packageId}: {chunkName} must return a table");
                }

                var r = new Ruleset(sandbox) { PackageId = packageId };
                var reader = new LuaTableReader(table, $"{packageId}: {chunkName}");
                r.Id = reader.String("id");
                r.FullId = packageId + "/" + r.Id;
                r.Name = reader.String("name", r.Id);
                r.Description = reader.String("description", string.Empty);
                r.Country = reader.String("country", string.Empty);
                if (reader.Has("region"))
                {
                    // One region id, or a list of them (#962).
                    List<string> named = reader.Raw("region").TryRead(out string one) ? new List<string> { one } : reader.Strings("region");
                    r.Regions = Core.Regions.WorldRegions.Parse(named, out string badRegion) ?? throw reader.Error("region: " + badRegion);
                }
                r.Currency = ReadCurrency(reader);
                r.Elections = ReadElections(reader);
                r.RegionElections = ReadRegionElections(reader);
                r.Governance = ReadGovernance(reader, packageId);
                if (reader.Has("governance"))
                {
                    // A hierarchy the ruleset chose must fit its elections.
                    var elected = new HashSet<string>(r.Elections.Bodies.Select(e => e.Id), StringComparer.Ordinal);
                    foreach (Core.Politics.GovernmentBody body in r.Governance.Bodies.Where(b => b.Elections != null))
                    {
                        if (!elected.Contains(body.Elections))
                        {
                            throw reader.Error($"governance body '{body.Id}' is elected as '{body.Elections}', which is not in elections.bodies");
                        }
                    }
                }
                r.Taxes = ReadTaxes(reader);
                r.LandUseClasses = ReadLandUse(reader);
                r.Zones = r.LandUseClasses.Select(c => c.Rules).ToList();
                r.Construction = ZoneRulesReader.ReadConstruction(reader);
                r.ReadApprovals(reader);
                r.ContestedProjects = ReadContestedProjects(reader);
                r.GovernmentSetsTransfers = reader.Bool("government_sets_transfers", false);
                r.ReferendumMinTurnoutBp = (int)reader.Fixed("referendum_min_turnout", 10_000, 0, 0, 10_000);
                r.ReadProposals(reader);
                r.Services = ReadServices(reader);
                r.ReadNetworks(reader);
                r.Concessions = ReadConcessions(reader);
                r.Rivers = ReadRivers(reader);
                r.RegionalCostShareBp = (int)(reader.Table("regional_networks")?.Fixed("cost_share", 10_000, 0, 0, 10_000) ?? 0);
                r.Traffic = ReadTraffic(reader);
                r.Aerodromes = ReadAerodromeRules(reader, out Core.Air.SeaplaneRules seaplane); // issue #1415
                r.Seaplane = seaplane; // issue #1424
                r.Debt = ReadDebt(reader);
                r.TransportFacilities = ReadTransportFacilities(reader);
                r.Rail = ReadRail(reader);
                r.Telecom = ReadTelecom(reader);
                r.TelecomOperator = ReadTelecomOperator(reader);
                r.RooftopSolar = ReadRooftopSolar(reader);
                r.RoadCosts = ReadRoadCosts(reader);
                r.Bridges = ReadBridges(reader);
                r.ReadBridgeLife(reader); // #1765: bridges.upkeep and road_works (RulesetBridges.cs)
                r.Tunnels = ReadTunnels(reader);
                r.Transit = ReadTransit(reader);
                r.ReadPlatformTables(reader); // #1384, #1385: platforms, price_factors and the part cost tables (RulesetPlatforms.cs)
                r.SchoolCalendar = ReadSchoolCalendar(reader);
                r.PublicHolidays = ReadPublicHolidays(reader);
                r.ReadRestDays(reader); // issue #773
                r.Disasters = ReadDisasters(reader);
                r.Earthquakes = ReadEarthquakes(reader);
                r.ReadChallenges(reader); // issue #651 (RulesetChallenges.cs)
                r.m_TaxDue = reader.Function("tax_due");
                r.m_Hooks = new CalendarHooks(reader);
                return r;
            }
            catch
            {
                sandbox.Dispose();
                throw;
            }
        }

        // ---- reading ---------------------------------------------------------

        static Core.Setup.Currency ReadCurrency(LuaTableReader root)
        {
            LuaTableReader c = root.Table("currency");
            if (c == null) return Core.Setup.Currency.None;
            try
            {
                return Core.Setup.Currency.Create(c.String("code", string.Empty), c.String("symbol", string.Empty), c.String("format", null),
                    c.Fixed("price_scale", 10_000, 10_000, 1, 10_000_000_000L) / 10_000.0);
            }
            catch (ArgumentException e)
            {
                throw root.Error("currency: " + e.Message);
            }
        }

        /// <summary>The <c>governance</c> entry: a hierarchy's id, an inline table, or nothing for the generic one.</summary>
        static Core.Politics.GovernanceDefinition ReadGovernance(LuaTableReader root, string packageId)
        {
            LuaValue v = root.Raw("governance");
            if (v.Type == LuaValueType.Nil)
            {
                return GovernanceCatalog.Resolve(null, packageId, root.Where);
            }

            if (v.TryRead(out string id))
            {
                return GovernanceCatalog.Resolve(id, packageId, root.Where);
            }

            if (v.TryRead(out LuaTable inline))
            {
                return GovernanceCatalog.FromTable(inline, packageId, $"{root.Where}: governance");
            }

            throw root.Error("'governance' must be the id of a hierarchy (\"core.rules/generic\") or a table");
        }

        /// <summary>
        /// <c>elections.region = { term_years = 6, month = 3, day = 15, cycle_year = 2028, counted_by = "residents" | "towns" }</c>
        /// (issue #1409, docs/RULESETS.md "Regional elections"): every key optional but the table itself.
        /// </summary>
        static Core.Politics.RegionElectionRules ReadRegionElections(LuaTableReader root)
        {
            LuaTableReader r = root.Table("elections")?.Table("region");
            if (r == null)
            {
                return null;
            }

            string counted = r.String("counted_by", "residents");
            if (counted != "residents" && counted != "towns")
            {
                throw r.Error("'counted_by' is \"residents\" or \"towns\"");
            }

            return new Core.Politics.RegionElectionRules
            {
                TermYears = (int)r.Integer("term_years", 5, 1, 20),
                CycleYear = (int)r.Integer("cycle_year", 0, 0, 9999),
                Month = (int)r.Integer("month", 3, 1, 12),
                Day = (int)r.Integer("day", 1, 1, 28),
                ByTowns = counted == "towns",
            };
        }

        static ElectionRules ReadElections(LuaTableReader root)
        {
            LuaTableReader e = root.Table("elections");
            var rules = new ElectionRules();
            if (e == null)
            {
                // Short form: just a term; one assembly of 21 seats by D'Hondt.
                rules.TermYears = (int)root.Integer("election_term_years", 4, 1, 20);
                rules.WindowStartMonth = rules.WindowEndMonth = 10;
                rules.WindowStartDay = rules.WindowEndDay = 1;
                rules.MayorFrom = "assembly";
                rules.Bodies = new[]
                {
                    new ElectedBody { Id = "assembly", Name = "Municipal assembly", Method = SeatMethod.DHondt, FixedSeats = 21 },
                };
                return rules;
            }

            rules.TermYears = (int)e.Integer("term_years", root.Integer("election_term_years", 4, 1, 20), 1, 20);
            rules.CycleYear = (int)e.Integer("cycle_year", 0, 0, 9999);
            LuaTableReader window = e.Table("window");
            LuaTableReader from = window?.Table("from");
            LuaTableReader to = window?.Table("to");
            rules.WindowStartMonth = (int)(from?.Integer("month", 10, 1, 12) ?? 10);
            rules.WindowStartDay = (int)(from?.Integer("day", 1, 1, 31) ?? 1);
            rules.WindowEndMonth = (int)(to?.Integer("month", rules.WindowStartMonth, 1, 12) ?? rules.WindowStartMonth);
            rules.WindowEndDay = (int)(to?.Integer("day", rules.WindowStartDay, 1, 31) ?? rules.WindowStartDay);
            if ((rules.WindowEndMonth, rules.WindowEndDay).CompareTo((rules.WindowStartMonth, rules.WindowStartDay)) < 0)
            {
                throw e.Error("the election window must end on or after it starts, within one year");
            }

            rules.Weekday = e.Has("weekday") ? e.Enum<DayOfWeek>("weekday") : (DayOfWeek?)null;
            rules.MaxConsecutiveTerms = (int)e.Integer("max_consecutive_terms", 0, 0, 20);

            var bodies = new List<ElectedBody>();
            foreach (LuaTableReader b in e.List("bodies"))
            {
                var body = new ElectedBody
                {
                    Id = b.String("id"),
                    Method = b.Enum("method", SeatMethod.DHondt),
                    TieBreak = b.Enum("tie_break", SeatTieBreak.FewerVotes),
                    ThresholdBp = (int)b.Fixed("threshold", 10_000, 0, 0, 10_000),
                    MajorityBonusBp = (int)b.Fixed("majority_bonus", 10_000, 0, 0, 10_000),
                };
                body.Name = b.String("name", body.Id);
                LuaValue seats = b.Raw("seats");
                if (b.Has("seats_from"))
                {
                    body.SeatsFromBody = b.String("seats_from");
                    body.SeatsMultiple = (int)b.Integer("seats_multiple", 1, 1, 100);
                }
                else if (seats.Type == LuaValueType.Number)
                {
                    body.FixedSeats = (int)b.Integer("seats", 0, 1, 1000);
                }
                else if (seats.Type == LuaValueType.Function)
                {
                    body.SeatsFunction = seats;
                }
                else if (seats.Type == LuaValueType.Table)
                {
                    body.SeatBrackets = new List<(long, int)>();
                    foreach (LuaTableReader bracket in b.List("seats"))
                    {
                        long upTo = bracket.Has("up_to_electors") ? bracket.Integer("up_to_electors", 0, 0, 1L << 50) : long.MaxValue;
                        body.SeatBrackets.Add((upTo, (int)bracket.Integer("seats", 0, 1, 1000)));
                    }

                    if (body.SeatBrackets.Count == 0 || body.SeatBrackets[body.SeatBrackets.Count - 1].upToElectors != long.MaxValue)
                    {
                        throw b.Error("the last 'seats' bracket must have no 'up_to_electors'");
                    }
                }
                else
                {
                    throw b.Error("'seats' must be a number, a list of brackets or a function, or use 'seats_from'");
                }

                bodies.Add(body);
            }

            if (bodies.Count == 0)
            {
                throw e.Error("'bodies' must list at least one elected body");
            }

            RejectDuplicates(bodies.Select(b => b.Id), "elected body", e.Where);
            Dictionary<string, ElectedBody> byId = bodies.ToDictionary(b => b.Id, StringComparer.Ordinal); // ids are unique now
            foreach (ElectedBody b in bodies.Where(b => b.SeatsFromBody != null))
            {
                ElectedBody source = byId.TryGetValue(b.SeatsFromBody, out ElectedBody found) ? found : null;
                if (source == null || source.SeatsFromBody != null)
                {
                    throw e.Error($"body '{b.Id}': 'seats_from' must name another body that sets its own seats");
                }
            }

            rules.Bodies = bodies;
            rules.MayorFrom = e.String("mayor_from", bodies[0].Id);
            if (!byId.ContainsKey(rules.MayorFrom))
            {
                throw e.Error($"'mayor_from' names no elected body: '{rules.MayorFrom}'");
            }

            return rules;
        }

        static List<TaxRule> ReadTaxes(LuaTableReader root)
        {
            var taxes = new List<TaxRule>();
            foreach (LuaTableReader t in root.List("taxes"))
            {
                var tax = new TaxRule
                {
                    Id = t.String("id"),
                    SetBy = t.Enum("set_by", GovernmentLevel.Municipality),
                    Base = t.String("base", string.Empty),
                    Period = t.String("period", "year"),
                };
                tax.Name = t.String("name", tax.Id);
                if (tax.SetBy == GovernmentLevel.Municipality)
                {
                    tax.MinRateBp = (int)t.Fixed("min_rate", 10_000, 0, 0, 10_000);
                    tax.MaxRateBp = (int)t.Fixed("max_rate", 10_000, 10_000, 0, 10_000);
                    if (tax.MinRateBp > tax.MaxRateBp)
                    {
                        throw t.Error("'min_rate' must not be above 'max_rate'");
                    }

                    tax.DefaultRateBp = (int)t.Fixed("default_rate", 10_000, tax.MinRateBp, tax.MinRateBp, tax.MaxRateBp);
                }
                else
                {
                    // A rate the mayor cannot change. Only the state changes it, in god mode
                    // (state.taxes, issue #329), within min_rate and max_rate: by default any rate.
                    tax.DefaultRateBp = (int)t.Fixed("default_rate", 10_000, 0, 0, 10_000);
                    tax.MinRateBp = (int)t.Fixed("min_rate", 10_000, 0, 0, 10_000);
                    tax.MaxRateBp = (int)t.Fixed("max_rate", 10_000, 10_000, 0, 10_000);
                    if (tax.MinRateBp > tax.DefaultRateBp || tax.DefaultRateBp > tax.MaxRateBp)
                    {
                        throw t.Error("'default_rate' must be from 'min_rate' to 'max_rate'");
                    }
                }

                tax.MunicipalShareBp = (int)t.Fixed("municipal_share", 10_000, tax.SetBy == GovernmentLevel.Municipality ? 10_000 : 0, 0, 10_000);
                if (tax.Period != "year" && tax.Period != "month" && tax.Period != "transaction")
                {
                    throw t.Error("'period' must be \"year\", \"month\" or \"transaction\"");
                }

                tax.RentedHomePayer = t.Enum("rented_home_payer", Core.Economy.HomeTaxPayer.Owner);
                if (t.Has("rented_home_payer") && tax.Base != "assessed_value")
                {
                    throw t.Error("'rented_home_payer' belongs to a tax on \"assessed_value\"");
                }

                taxes.Add(tax);
            }

            RejectDuplicates(taxes.Select(t => t.Id), "tax", root.Where);
            return taxes;
        }

        static List<LandUseClass> ReadLandUse(LuaTableReader root)
        {
            var classes = new List<LandUseClass>();
            foreach (LuaTableReader c in root.List("land_use_classes"))
            {
                var luc = new LandUseClass
                {
                    Id = c.String("id"),
                    Group = c.Enum<LandUseGroup>("group"),
                    MaxHeightCm = c.Fixed("max_height_m", 100, 0, 0, 100_000),
                    MaxFloorAreaRatioMilli = c.Fixed("max_floor_area_ratio", 1000, 0, 0, 100_000),
                    MaxPollutionClass = (int)c.Integer("max_pollution_class", 0, 0, 3),
                    OtherUseShareBp = (int)c.Fixed("other_use_share", 10_000, 0, 0, 10_000),
                    FrontSetbackCm = c.Fixed("front_setback_m", 100, 0, 0, 100_000),
                    ParkingPer100M2Milli = c.Fixed("parking_per_100m2", 1000, 0, 0, 100_000),
                };
                luc.Name = c.String("name", luc.Id);
                luc.Rules = ZoneRulesReader.Read(c, luc, classes.Count);
                classes.Add(luc);
            }

            RejectDuplicates(classes.Select(c => c.Id), "land-use class", root.Where);
            return classes;
        }

        void ReadApprovals(LuaTableReader root)
        {
            LuaTableReader table = root.Table("approvals");
            foreach ((string action, LuaValue value) in root.Entries("approvals"))
            {
                LuaTableReader spec = table.Child(value, action);
                List<LuaTableReader> tierSpecs = spec.IsList ? spec.Items().ToList() : new List<LuaTableReader> { spec };
                var tiers = new List<ApprovalTier>();
                long previous = -1;
                for (int i = 0; i < tierSpecs.Count; i++)
                {
                    LuaTableReader t = tierSpecs[i];
                    var tier = new ApprovalTier
                    {
                        UpToCents = t.Has("up_to") ? t.Fixed("up_to", 100, 0, 0, 1L << 52) : long.MaxValue,
                        Majority = t.Enum("majority", Majority.Simple),
                        ConsultationDays = (int)t.Integer("consultation_days", 0, 0, 3650),
                        StateOpinion = t.Bool("state_opinion", false),
                        RegionOpinion = t.Bool("region_opinion", false),
                        ReferendumAllowed = t.Bool("referendum_allowed", false),
                    };
                    string by = t.String("by");
                    switch (by)
                    {
                        case "mayor": tier.By = ApproverKind.Mayor; break;
                        case "referendum": tier.By = ApproverKind.Referendum; break;
                        case "state": tier.By = ApproverKind.State; break;
                        case "region": tier.By = ApproverKind.Region; break;
                        default:
                            if (Body(by) == null)
                            {
                                throw t.Error($"'by' must be \"mayor\", \"referendum\", \"state\", \"region\" or an elected body ({string.Join(", ", Elections.Bodies.Select(b => b.Id))}), not \"{by}\"");
                            }

                            tier.By = ApproverKind.Body;
                            tier.BodyId = by;
                            break;
                    }

                    if (tier.UpToCents <= previous)
                    {
                        throw t.Error("'up_to' amounts must rise from one tier to the next");
                    }

                    if (tier.UpToCents == long.MaxValue && i != tierSpecs.Count - 1)
                    {
                        throw t.Error("only the last tier may have no 'up_to'");
                    }

                    previous = tier.UpToCents;
                    tiers.Add(tier);
                }

                if (tiers.Count == 0 || tiers[tiers.Count - 1].UpToCents != long.MaxValue)
                {
                    throw spec.Error("the last tier must have no 'up_to'");
                }

                m_Approvals[action] = tiers;
            }
        }

        /// <summary>The <c>contested_projects</c> list (issue #315): "family:id" names, a trailing <c>*</c> for every name it starts.</summary>
        static IReadOnlyList<string> ReadContestedProjects(LuaTableReader root)
        {
            if (!root.Has("contested_projects"))
            {
                return Core.Politics.ContestedProjects.Defaults;
            }

            List<string> list = root.Strings("contested_projects");
            foreach (string entry in list)
            {
                int colon = entry.IndexOf(':');
                int star = entry.IndexOf('*');
                if (colon <= 0 || colon == entry.Length - 1 || (star >= 0 && star != entry.Length - 1))
                {
                    throw root.Error($"contested_projects: '{entry}' must be \"family:id\" (service: or utility:), with '*' only at the end");
                }
            }

            RejectDuplicates(list, "contested project", root.Where);
            return list;
        }

        static List<ServiceRule> ReadServices(LuaTableReader root)
        {
            var services = new List<ServiceRule>();
            LuaTableReader table = root.Table("services");
            foreach ((string id, LuaValue value) in root.Entries("services"))
            {
                // An old name of a service (#1583) is read as today's, which wins when a ruleset has both.
                string name = Core.Services.ServiceIds.Canonical(id);
                if (name != id && table.Has(name)) continue;
                var s = new ServiceRule { Id = name };
                if (value.TryRead(out string owner))
                {
                    s.Owner = table.ParseEnum<GovernmentLevel>(owner, id);
                    s.MunicipalCostShareBp = DefaultCostShare(s.Owner);
                }
                else
                {
                    LuaTableReader spec = table.Child(value, id);
                    s.Owner = spec.Enum<GovernmentLevel>("owner");
                    s.MunicipalOption = spec.Bool("municipal_option", false);
                    s.MunicipalCostShareBp = (int)spec.Fixed("municipal_cost_share", 10_000, DefaultCostShare(s.Owner), 0, 10_000);
                }

                services.Add(s);
            }

            return services;
        }

        static int DefaultCostShare(GovernmentLevel owner)
        {
            switch (owner)
            {
                case GovernmentLevel.Municipality: return 10_000;
                case GovernmentLevel.Shared:
                case GovernmentLevel.Intermunicipal: return 5_000;
                default: return 0;
            }
        }

        void ReadNetworks(LuaTableReader root)
        {
            LuaTableReader networks = root.Table("networks");
            foreach ((string network, LuaValue value) in root.Entries("networks"))
            {
                LuaTableReader parts = networks.Child(value, network);
                var owners = new Dictionary<string, GovernmentLevel>(StringComparer.Ordinal);
                foreach ((string part, LuaValue owner) in parts.Entries())
                {
                    if (!owner.TryRead(out string word))
                    {
                        throw parts.Error($"'{part}' must name an owner such as \"municipality\" or \"state\"");
                    }

                    owners[part] = parts.ParseEnum<GovernmentLevel>(word, part);
                }

                m_Networks[network] = owners;
            }
        }

        /// <summary>
        /// <c>motorcycle_share</c>: a share (0 to 1), or a table of a <c>default</c> and regions, each a
        /// <c>share</c> and its <c>countries</c> (ISO codes, each in one region only), as <c>axle_loads</c>.
        /// </summary>
        /// <summary><c>tram_signals</c> (#1259): a style, or a table with a <c>default</c> and regions of countries.</summary>
        static void ReadTramSignals(LuaTableReader t, TrafficRules rules)
        {
            if (!t.Has("tram_signals"))
            {
                return;
            }

            if (t.Raw("tram_signals").Type != LuaValueType.Table)
            {
                rules.TramSignals = TramStyle(t, t.String("tram_signals"));
                return;
            }

            LuaTableReader styles = t.Table("tram_signals");
            if (styles.Has("default"))
            {
                rules.TramSignals = TramStyle(styles, styles.String("default"));
            }

            var byCountry = new Dictionary<string, Core.Traffic.TramSignalStyle>(StringComparer.Ordinal);
            foreach ((string key, LuaValue value) in styles.Entries())
            {
                if (key == "default")
                {
                    continue;
                }

                LuaTableReader region = styles.Child(value, key);
                if (!region.Has("style") || !region.Has("countries"))
                {
                    throw region.Error("a tram-signal region needs 'style' and 'countries'");
                }

                Core.Traffic.TramSignalStyle style = TramStyle(region, region.String("style"));
                foreach (string code in region.Strings("countries"))
                {
                    string country = code.Trim().ToUpperInvariant();
                    if (byCountry.ContainsKey(country))
                    {
                        throw region.Error($"country '{country}' is in two tram-signal regions");
                    }

                    byCountry[country] = style;
                }
            }

            rules.TramSignalsByCountry = byCountry.Count > 0 ? byCountry : null;
        }

        static Core.Traffic.TramSignalStyle TramStyle(LuaTableReader where, string name)
        {
            if (!Core.Traffic.TramSignalRules.TryParse(name, out Core.Traffic.TramSignalStyle style))
            {
                throw where.Error($"unknown tram signal style '{name}' (one of: {string.Join(", ", Core.Traffic.TramSignalRules.Names())})");
            }

            return style;
        }

        static void ReadMotorcycleShares(LuaTableReader t, TrafficRules rules)
        {
            if (t.Raw("motorcycle_share").Type != LuaValueType.Table)
            {
                rules.MotorcycleSharePermille = (int)t.Fixed("motorcycle_share", 1000, 0, 0, 1000);
                return;
            }

            LuaTableReader shares = t.Table("motorcycle_share");
            rules.MotorcycleSharePermille = (int)shares.Fixed("default", 1000, 0, 0, 1000);
            var byCountry = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach ((string key, LuaValue value) in shares.Entries())
            {
                if (key == "default")
                {
                    continue;
                }

                LuaTableReader region = shares.Child(value, key);
                if (!region.Has("share") || !region.Has("countries"))
                {
                    throw region.Error("a motorcycle-share region needs 'share' and 'countries'");
                }

                int share = (int)region.Fixed("share", 1000, 0, 0, 1000);
                foreach (string code in region.Strings("countries"))
                {
                    string country = code.Trim().ToUpperInvariant();
                    if (byCountry.ContainsKey(country))
                    {
                        throw region.Error($"country '{country}' is in two motorcycle-share regions");
                    }

                    byCountry[country] = share;
                }
            }

            rules.MotorcycleSharesByCountry = byCountry;
        }

        /// <summary>
        /// How motorcycles are treated (issue #935): <c>motorcycles_in_bus_lanes</c>, <c>motorcycle_parking</c>
        /// and <c>motorcycle_filtering</c>, each one rule for everywhere or a table of a <c>default</c> and
        /// regions, each a <c>rule</c> and its <c>countries</c>; and <c>courier_motorcycle_share</c>, a number.
        /// </summary>
        static void ReadMotorcycleTreatment(LuaTableReader t, TrafficRules rules)
        {
            rules.MotorcyclesInBusLanes = ReadByCountry(t, "motorcycles_in_bus_lanes", false, (r, key) => r.Bool(key, false));
            rules.MotorcycleParking = ReadByCountry(t, "motorcycle_parking", Core.Traffic.MotorcycleParking.CarBays, (r, key) =>
            {
                var rule = r.Enum<Core.Traffic.MotorcycleParking>(key);
                return rule == Core.Traffic.MotorcycleParking.Region ? throw r.Error($"'{key}' must be bays_only, car_bays or pavements") : rule;
            });
            rules.MotorcycleFiltering = ReadByCountry(t, "motorcycle_filtering", Core.Traffic.FilteringRule.None, ReadFiltering);
            rules.CourierMotorcyclePermille = t.Has("courier_motorcycle_share") ? (int)t.Fixed("courier_motorcycle_share", 1000, 0, 0, 1000) : (int?)null;
        }

        /// <summary><c>busy_hour_share = { cars = 0.1, lorries = 0.1 }</c> (issues #1949, #1783): each a number, or a <c>default</c> and regions, each a <c>rule</c> and its <c>countries</c>.</summary>
        static void ReadBusyHour(LuaTableReader t, TrafficRules rules)
        {
            if (!t.Has("busy_hour_share")) return;
            LuaTableReader shares = t.Table("busy_hour_share");
            static int Share(LuaTableReader r, string key) => (int)r.Fixed(key, 1000, Core.Traffic.BusyHour.All, Core.Traffic.BusyHour.Least, Core.Traffic.BusyHour.All);
            rules.CarsBusyHourPermille = ReadByCountry(shares, "cars", Core.Traffic.BusyHour.All, Share);
            rules.LorriesBusyHourPermille = ReadByCountry(shares, "lorries", Core.Traffic.BusyHour.All, Share);
        }

        /// <summary>One filtering rule: "none", "stopped", or <c>{ up_to = 50, difference = 20 }</c>, km/h.</summary>
        static Core.Traffic.FilteringRule ReadFiltering(LuaTableReader t, string key)
        {
            if (t.Raw(key).Type == LuaValueType.Table)
            {
                LuaTableReader rule = t.Table(key);
                if (!rule.Has("up_to"))
                {
                    throw rule.Error("a filtering rule needs 'up_to', the fastest traffic motorcycles filter past in km/h");
                }

                int upTo = (int)rule.Integer("up_to", 0, Core.Traffic.FilteringRule.StoppedKmh, Core.Traffic.FilteringRule.MostKmh);
                return Core.Traffic.FilteringRule.UpTo(upTo, (int)rule.Integer("difference", Core.Traffic.FilteringRule.UsualDifferenceKmh, 5, 50));
            }

            string word = t.String(key);
            return word == "none" ? Core.Traffic.FilteringRule.None
                : word == "stopped" ? Core.Traffic.FilteringRule.Stopped
                : throw t.Error($"'{key}' must be none, stopped or a table with 'up_to', not '{word}'");
        }

        /// <summary>A rule that may differ by country: one value, or a table of a <c>default</c> and regions, each a <c>rule</c> and its <c>countries</c>.</summary>
        static Core.Traffic.CountryRule<T> ReadByCountry<T>(LuaTableReader t, string name, T fallback, Func<LuaTableReader, string, T> read)
        {
            if (!t.Has(name))
            {
                return new Core.Traffic.CountryRule<T>(fallback);
            }

            if (t.Raw(name).Type != LuaValueType.Table)
            {
                return new Core.Traffic.CountryRule<T>(read(t, name));
            }

            LuaTableReader all = t.Table(name);
            var rules = new Core.Traffic.CountryRule<T>(all.Has("default") ? read(all, "default") : fallback);
            foreach ((string key, LuaValue value) in all.Entries())
            {
                if (key == "default")
                {
                    continue;
                }

                LuaTableReader region = all.Child(value, key);
                if (!region.Has("rule") || !region.Has("countries"))
                {
                    throw region.Error($"a region of '{name}' needs 'rule' and 'countries'");
                }

                T rule = read(region, "rule");
                foreach (string code in region.Strings("countries"))
                {
                    if (!rules.Add(code, rule))
                    {
                        throw region.Error($"country '{code}' is in two regions of '{name}', or has no code");
                    }
                }
            }

            return rules;
        }

        /// <summary>
        /// <c>aerodrome_rules</c> (issue #1415): fields by their names (numbers, or
        /// true/false), and <c>regions</c>, each a table of <c>countries</c> and
        /// the fields that differ there. Wrong names and values are refused here.
        /// </summary>
        static Core.Air.AerodromeRules ReadAerodromeRules(LuaTableReader root, out Core.Air.SeaplaneRules seaplane)
        {
            seaplane = null;
            LuaTableReader t = root.Table("aerodrome_rules");
            if (t == null)
            {
                return null;
            }

            var fields = new List<KeyValuePair<string, string>>();
            var regions = new List<Core.Air.AerodromeRegion>();
            Core.Air.NoiseRules noise = null;
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (key == "noise")
                {
                    noise = ReadNoiseRules(t.Child(value, key)); // issue #1422
                    continue;
                }

                if (key == "seaplane")
                {
                    seaplane = ReadSeaplaneRules(t.Child(value, key)); // issue #1424
                    continue;
                }

                if (key == "heliport")
                {
                    // The heliport sub-table (issue #1423): its fields go in as heliport.<name>.
                    AerodromeSubTable(t, key, value, fields);
                    continue;
                }

                if (key != "regions")
                {
                    AddAerodromeField(t, key, value, fields);
                    continue;
                }

                LuaTableReader all = t.Child(value, key);
                foreach ((string name, LuaValue body) in all.Entries())
                {
                    LuaTableReader region = all.Child(body, name);
                    if (!region.Has("countries"))
                    {
                        throw region.Error("an aerodrome-rules region needs 'countries'");
                    }

                    var r = new Core.Air.AerodromeRegion(name, region.Strings("countries"));
                    foreach ((string field, LuaValue v) in region.Entries())
                    {
                        if (field == "heliport")
                        {
                            var sub = new List<KeyValuePair<string, string>>();
                            AerodromeSubTable(region, field, v, sub);
                            foreach (KeyValuePair<string, string> kv in sub)
                            {
                                r.Set(kv.Key, kv.Value);
                            }
                        }
                        else if (field != "countries")
                        {
                            var group = new List<KeyValuePair<string, string>>();
                            AddAerodromeField(region, field, v, group);
                            foreach (KeyValuePair<string, string> kv in group)
                            {
                                r.Set(kv.Key, kv.Value);
                            }
                        }
                    }

                    regions.Add(r);
                }
            }

            try
            {
                Core.Air.AerodromeRules rules = Core.Air.AerodromeRules.Read(fields, regions);
                rules.Noise = noise;
                return rules;
            }
            catch (FormatException e)
            {
                throw t.Error(e.Message);
            }
        }

        /// <summary>
        /// <c>aerodrome_rules.noise</c> (issue #1422): the noise metric, contours, zoning levels,
        /// insulation and curfew hours by their names, and <c>regions</c> as the table above has them.
        /// </summary>
        static Core.Air.NoiseRules ReadNoiseRules(LuaTableReader t)
        {
            var fields = new List<KeyValuePair<string, string>>();
            var regions = new List<Core.Air.AerodromeRegion>();
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (key != "regions")
                {
                    fields.Add(new KeyValuePair<string, string>(key, AerodromeText(t, key, value)));
                    continue;
                }

                LuaTableReader all = t.Child(value, key);
                foreach ((string name, LuaValue body) in all.Entries())
                {
                    LuaTableReader region = all.Child(body, name);
                    if (!region.Has("countries"))
                    {
                        throw region.Error("a noise-rules region needs 'countries'");
                    }

                    var r = new Core.Air.AerodromeRegion(name, region.Strings("countries"));
                    foreach ((string field, LuaValue v) in region.Entries())
                    {
                        if (field != "countries")
                        {
                            r.Set(field, AerodromeText(region, field, v));
                        }
                    }

                    regions.Add(r);
                }
            }

            try
            {
                return Core.Air.NoiseRules.Read(fields, regions);
            }
            catch (FormatException e)
            {
                throw t.Error(e.Message);
            }
        }

        /// <summary>A field of <c>aerodrome_rules</c> (or of a region): a number or true/false, or a lane's sub-table (<c>fuel</c>, issue #1420) whose fields come as <c>fuel.&lt;field&gt;</c>.</summary>
        static void AddAerodromeField(LuaTableReader t, string key, LuaValue value, List<KeyValuePair<string, string>> into)
        {
            if (value.Type != LuaValueType.Table)
            {
                into.Add(new KeyValuePair<string, string>(key, AerodromeText(t, key, value)));
                return;
            }

            LuaTableReader group = t.Child(value, key);
            foreach ((string field, LuaValue v) in group.Entries())
            {
                into.Add(new KeyValuePair<string, string>(key + "." + field, AerodromeText(group, field, v)));
            }
        }

        /// <summary>
        /// <c>aerodrome_rules.seaplane</c> (issue #1424): the same shape as its parent: fields by their
        /// names and its own <c>regions</c>, each a table of <c>countries</c> and the fields that differ there.
        /// </summary>
        static Core.Air.SeaplaneRules ReadSeaplaneRules(LuaTableReader t)
        {
            var fields = new List<KeyValuePair<string, string>>();
            var regions = new List<Core.Air.AerodromeRegion>();
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (key != "regions")
                {
                    fields.Add(new KeyValuePair<string, string>(key, AerodromeText(t, key, value)));
                    continue;
                }

                LuaTableReader all = t.Child(value, key);
                foreach ((string name, LuaValue body) in all.Entries())
                {
                    LuaTableReader region = all.Child(body, name);
                    if (!region.Has("countries"))
                    {
                        throw region.Error("a seaplane-rules region needs 'countries'");
                    }

                    var r = new Core.Air.AerodromeRegion(name, region.Strings("countries"));
                    foreach ((string field, LuaValue v) in region.Entries())
                    {
                        if (field != "countries")
                        {
                            r.Set(field, AerodromeText(region, field, v));
                        }
                    }

                    regions.Add(r);
                }
            }

            try
            {
                return Core.Air.SeaplaneRules.Read(fields, regions);
            }
            catch (FormatException e)
            {
                throw t.Error(e.Message);
            }
        }

        /// <summary>A sub-table of <c>aerodrome_rules</c> (<c>heliport</c>, issue #1423): each field as <c>name.field</c>.</summary>
        static void AerodromeSubTable(LuaTableReader parent, string name, LuaValue value, List<KeyValuePair<string, string>> into)
        {
            LuaTableReader sub = parent.Child(value, name);
            foreach ((string field, LuaValue v) in sub.Entries())
            {
                into.Add(new KeyValuePair<string, string>(name + "." + field, AerodromeText(sub, field, v)));
            }
        }

        static string AerodromeText(LuaTableReader t, string key, LuaValue v)
        {
            // A code letter (handling.road_letter, #1417) is text; the rules check it.
            if (v.Type == LuaValueType.String && v.TryRead(out string text))
            {
                return text;
            }

            if (v.Type == LuaValueType.Boolean && v.TryRead(out bool b))
            {
                return b ? "true" : "false";
            }

            if (v.Type == LuaValueType.Number && v.TryRead(out double d))
            {
                return d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }

            throw t.Error($"'{LuaData.Clip(key)}' must be a number, true/false or a code letter");
        }

        static TrafficRules ReadTraffic(LuaTableReader root)
        {
            LuaTableReader t = root.Table("traffic") ?? new LuaTableReader(new LuaTable(), $"{root.Where}: traffic");
            var rules = new TrafficRules
            {
                JunctionPriority = t.Enum("junction_priority", JunctionPriority.Right),
                RoundaboutPriority = t.Enum("roundabout_priority", RoundaboutPriority.Circulating),
                TurnOnRed = t.Enum("turn_on_red", TurnOnRed.Never),
                PedestrianPriorityAtCrossings = t.Bool("pedestrian_priority_at_crossings", true),
                EmergencySignalPreemption = t.Bool("emergency_signal_preemption", true),
                TransitSignalPriority = t.Bool("transit_signal_priority", true), // #430
                TramPriority = t.Bool("tram_priority", true),
                LampJunctionReachMetres = (int)t.Integer("lamp_junction_reach", (long)Core.Roads.LampRules.DefaultJunctionReach, 0, (long)Core.Roads.LampRules.MaxJunctionReach), // #1146
                MinDrivingAge = (int)t.Integer("min_driving_age", 18, 14, 25),
                BloodAlcoholLimitMgPerL = (int)t.Fixed("blood_alcohol_limit", 1000, 500, 0, 5000),
            };
            ReadMotorcycleShares(t, rules); // issue #926
            ReadMotorcycleTreatment(t, rules);
            ReadBusyHour(t, rules); // issue #935
            ReadTramSignals(t, rules); // #1259
            rules.NoviceBloodAlcoholLimitMgPerL = (int)t.Fixed("novice_blood_alcohol_limit", 1000, rules.BloodAlcoholLimitMgPerL, 0, 5000);

            // The hours a district's delivery window for lorries takes when turned on without hours (issue #182).
            LuaTableReader window = t.Table("lorry_delivery_window");
            if (window != null)
            {
                int from = (int)window.Fixed("from", 60, 7 * 60, 0, 24 * 60);
                int to = (int)window.Fixed("to", 60, 11 * 60, 0, 24 * 60);
                rules.LorryDeliveryWindow = new Core.Transport.DeliveryWindow(from, to);
            }

            TrafficSides sides = TrafficSides.Default;
            LuaTableReader s = t.Table("sides");
            if (s != null)
            {
                sides.Road = s.Enum("road", sides.Road);
                sides.HeavyRail = s.Enum("heavy_rail", sides.HeavyRail);
                sides.LightRail = s.Enum("light_rail", sides.LightRail);
                sides.Tram = s.Enum("tram", sides.Tram);
                sides.Metro = s.Enum("metro", sides.Metro);
            }

            rules.Sides = sides;
            if (!t.Has("junction_priority") && sides.Road == TrafficSide.Left)
            {
                rules.JunctionPriority = JunctionPriority.Left;
            }

            // Tightest curve per design speed (km/h -> metres).
            var radii = new SortedDictionary<long, long>();
            LuaTableReader radiusTable = t.Table("min_curve_radius");
            if (radiusTable != null)
            {
                foreach (KeyValuePair<LuaValue, LuaValue> pair in radiusTable.Source)
                {
                    if (!pair.Key.TryRead(out double speed) || speed <= 0 || speed != Math.Floor(speed) || !pair.Value.TryRead(out double metres) || metres < 0)
                    {
                        throw radiusTable.Error("entries must be [design speed in km/h] = radius in metres");
                    }

                    radii[(long)speed] = ScriptValues.ToFixed(metres, 100);
                }
            }

            var classes = new List<RoadClassRule>();
            foreach (LuaTableReader c in t.List("road_classes"))
            {
                var rc = new RoadClassRule
                {
                    Id = c.String("id"),
                    Owner = c.Enum("owner", GovernmentLevel.Municipality),
                    Urban = c.Bool("urban", false),
                    SpeedLimitKmh = (int)c.Integer("speed_limit", 50, 5, 200),
                    MaxGradeBp = (int)c.Fixed("max_grade", 10_000, 1_000, 0, 5_000),
                    MinClearanceCm = c.Fixed("min_clearance", 100, 450, 0, 2_000),
                };
                rc.Name = c.String("name", rc.Id);
                rc.GameClass = c.String("game_class", string.Empty);
                rc.BusStops = c.Bool("bus_stops", !string.Equals(rc.GameClass, "motorway", StringComparison.OrdinalIgnoreCase));
                rc.HeavySpeedLimitKmh = (int)c.Integer("heavy_speed_limit", rc.SpeedLimitKmh, 5, rc.SpeedLimitKmh);
                rc.LorryOffsideBanFrom = (int)c.Integer("lorry_offside_ban_from", 0, 0, 8);
                // Street lamps on new roads of the class (issue #1146); left out, the game's default for its kind.
                rc.Lamps = c.Has("lamps") ? c.Enum<Core.Roads.LampChoice>("lamps") : (Core.Roads.LampChoice?)null;
                // Limits for bus lanes and tram track on roads of the class (issue #923); 0, the default, is the road's.
                rc.BusLaneSpeedLimitKmh = (int)c.Integer("bus_lane_speed_limit", 0, 0, 200);
                rc.TramSpeedLimitKmh = (int)c.Integer("tram_speed_limit", 0, 0, 200);
                rc.DesignSpeedKmh = (int)c.Integer("design_speed", rc.SpeedLimitKmh, 5, 300);
                if (c.Has("min_curve_radius"))
                {
                    rc.MinCurveRadiusCm = c.Fixed("min_curve_radius", 100, 0, 0, 10_000_000);
                }
                else
                {
                    // The radius for the design speed, or the next faster speed listed.
                    KeyValuePair<long, long> match = radii.FirstOrDefault(p => p.Key >= rc.DesignSpeedKmh);
                    rc.MinCurveRadiusCm = match.Key != 0 ? match.Value : radii.Count > 0 ? radii.Last().Value : 0;
                }

                // Slip roads of the class (issue #1244): their own grade, design speed and curve; left out, the class's grade and the game's link speed.
                rc.LinkMaxGradeBp = (int)c.Fixed("link_max_grade", 10_000, 0, 0, 5_000);
                rc.LinkDesignSpeedKmh = (int)c.Integer("link_design_speed", 0, 0, 300);
                if (c.Has("link_min_curve_radius"))
                {
                    rc.LinkMinCurveRadiusCm = c.Fixed("link_min_curve_radius", 100, 0, 0, 10_000_000);
                }
                else if (rc.LinkDesignSpeedKmh > 0)
                {
                    // As the class's: the radius for the link's design speed, or the next faster speed listed.
                    KeyValuePair<long, long> linkMatch = radii.FirstOrDefault(p => p.Key >= rc.LinkDesignSpeedKmh);
                    rc.LinkMinCurveRadiusCm = linkMatch.Key != 0 ? linkMatch.Value : radii.Count > 0 ? radii.Last().Value : 0;
                }
                classes.Add(rc);
            }

            RejectDuplicates(classes.Select(c => c.Id), "road class", t.Where);
            rules.RoadClasses = classes;
            return rules;
        }

        /// <summary>
        /// The <c>concessions</c> table: the terms of a contract handing a
        /// municipal utility layer to a concessionaire. Shares are fractions
        /// (0.05 for 5 %); what is left out keeps the game's defaults.
        /// </summary>
        static Core.Utilities.ConcessionTerms ReadConcessions(LuaTableReader root)
        {
            var terms = new Core.Utilities.ConcessionTerms();
            LuaTableReader c = root.Table("concessions");
            if (c == null)
            {
                return terms;
            }

            terms.TermYears = (int)c.Integer("term_years", terms.TermYears, 1, 99);
            terms.RentBp = (int)c.Fixed("rent", 10_000, terms.RentBp, 0, 10_000);
            terms.ServiceTargetBp = (int)c.Fixed("service_target", 10_000, terms.ServiceTargetBp, 0, 10_000);
            terms.PenaltyBp = (int)c.Fixed("penalty", 10_000, terms.PenaltyBp, 0, 10_000);
            terms.CompensationBp = (int)c.Fixed("compensation", 10_000, terms.CompensationBp, 0, 10_000);
            terms.DefaultMonths = (int)c.Integer("default_months", terms.DefaultMonths, 0, 120);
            terms.Renew = c.Bool("renew", terms.Renew);
            terms.ProjectTermYears = (int)c.Integer("project_term_years", terms.ProjectTermYears, 1, 99);   // M13 decision 6
            terms.ProjectMarginBp = (int)c.Fixed("project_margin", 10_000, terms.ProjectMarginBp, 0, 100_000);
            return terms;
        }

        /// <summary>
        /// The <c>rivers</c> table (issue #395): <c>minimum_flow</c>, the share
        /// of the mean flow a dam must let through (0.1 for a tenth), and
        /// <c>minimum_flow_fine</c>, euros for each cubic metre below it.
        /// </summary>
        static Core.Utilities.RiverRules ReadRivers(LuaTableReader root)
        {
            var rules = new Core.Utilities.RiverRules();
            LuaTableReader t = root.Table("rivers");
            if (t == null)
            {
                return rules;
            }

            rules.MinimumFlowPermille = (int)t.Fixed("minimum_flow", 1000, rules.MinimumFlowPermille, 0, 1000);
            rules.FineCentsPerM3 = t.Fixed("minimum_flow_fine", 100, rules.FineCentsPerM3, 0, 100_000);
            return rules;
        }

        static DebtRules ReadDebt(LuaTableReader root)
        {
            LuaTableReader d = root.Table("debt");
            return new DebtRules
            {
                RevenueMultipleMilli = (int)(d?.Fixed("revenue_multiple", 1000, 0, 0, 100_000) ?? 0),
                Years = (int)(d?.Integer("years", 1, 1, 10) ?? 1),
            };
        }

        /// <summary>
        /// The <c>transport_facilities</c> table: per type of car park, depot
        /// and stop (keys as in <see cref="Core.Transport.TransportFacilityType.CostKey"/>)
        /// building and running costs in euros, and the hourly parking
        /// charges. Types left out keep the game's defaults.
        /// </summary>
        static Core.Transport.TransportRules ReadTransportFacilities(LuaTableReader root)
        {
            Core.Transport.TransportRules rules = Core.Transport.TransportRules.Default();
            LuaTableReader t = root.Table("transport_facilities");
            if (t == null)
            {
                return rules;
            }

            const long MaxCents = 100_000_000_000;   // €1 000 million
            var known = new HashSet<string>(rules.CostKeys, StringComparer.Ordinal) {
                "parking_fee_per_hour", "street_parking_fee_per_hour", "charging_fee_per_kwh", "fast_charging_fee_per_kwh",
                "ev_share", "home_charger_share", "work_charger_share",
            };
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (!known.Contains(key))
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", known.OrderBy(k => k, StringComparer.Ordinal))})");
                }

                if (key.EndsWith("_per_hour", StringComparison.Ordinal) || key.EndsWith("_per_kwh", StringComparison.Ordinal) || key.EndsWith("_share", StringComparison.Ordinal))
                {
                    continue;
                }

                LuaTableReader c = t.Child(value, key);
                Core.Transport.TransportCost d = rules.Cost(key);
                rules.SetCost(key, new Core.Transport.TransportCost
                {
                    PerSpaceCents = c.Fixed("cost_per_space", 100, d.PerSpaceCents, 0, MaxCents),
                    PerBayCents = c.Fixed("cost_per_bay", 100, d.PerBayCents, 0, MaxCents),
                    FixedCents = c.Fixed("cost", 100, d.FixedCents, 0, MaxCents),
                    DeeperLevelPremiumBp = (int)c.Fixed("deeper_level_premium", 10_000, d.DeeperLevelPremiumBp, 0, 100_000),
                    UpkeepPerSpaceCents = c.Fixed("upkeep_per_space", 100, d.UpkeepPerSpaceCents, 0, MaxCents),
                    UpkeepPerBayCents = c.Fixed("upkeep_per_bay", 100, d.UpkeepPerBayCents, 0, MaxCents),
                    UpkeepFixedCents = c.Fixed("upkeep", 100, d.UpkeepFixedCents, 0, MaxCents),
                });
            }

            rules.ParkingFeePerHourCents = t.Fixed("parking_fee_per_hour", 100, rules.ParkingFeePerHourCents, 0, 100_000);
            rules.StreetParkingFeePerHourCents = t.Fixed("street_parking_fee_per_hour", 100, rules.StreetParkingFeePerHourCents, 0, 100_000);
            rules.AcChargingFeePerKwhCents = t.Fixed("charging_fee_per_kwh", 100, rules.AcChargingFeePerKwhCents, 0, 10_000);
            rules.DcChargingFeePerKwhCents = t.Fixed("fast_charging_fee_per_kwh", 100, rules.DcChargingFeePerKwhCents, 0, 10_000);
            rules.EvSharePercent = (int)t.Fixed("ev_share", 100, rules.EvSharePercent, 0, 100);
            rules.HomeChargerPercent = (int)t.Fixed("home_charger_share", 100, rules.HomeChargerPercent, 0, 100);
            rules.WorkChargerPercent = (int)t.Fixed("work_charger_share", 100, rules.WorkChargerPercent, 0, 100);
            return rules;
        }

        /// <summary>
        /// The <c>road_costs</c> table, in euros: per road class (<c>classes</c>)
        /// the structure under strips that carry vehicles per m² and the wear
        /// factor on surface upkeep; per surface its price and yearly upkeep per
        /// m²; utility lines, tram track and wires per metre; charge points;
        /// upkeep rates of the supplements; what bulk electricity, water and gas
        /// bought through outside connections cost; the tariffs customers pay for
        /// them (<c>tariffs</c>); demolition refunds. Left out: the
        /// game's European defaults (docs/RULESETS.md).
        /// </summary>
        static Core.Roads.RoadCostRules ReadRoadCosts(LuaTableReader root)
        {
            Core.Roads.RoadCostRules rules = Core.Roads.RoadCostRules.Default();
            LuaTableReader t = root.Table("road_costs");
            if (t == null)
            {
                return rules;
            }

            const long MaxCents = 100_000_000_000;
            var known = new HashSet<string>(StringComparer.Ordinal)
            {
                "classes", "footway_structure", "surfaces", "planting", "lines", "tram_track", "tram_wire", "trolleybus_wire",
                "chargers", "upkeep", "bulk_supply", "tariffs", "energy", "demolition", "rework", "noise_walls", "woodland",
            };
            foreach (var (key, _) in t.Entries())
            {
                if (!known.Contains(key))
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", known.OrderBy(k => k, StringComparer.Ordinal))})");
                }
            }

            var classes = new Dictionary<string, Core.Roads.Lanes.RoadClass>(StringComparer.Ordinal);
            foreach (Core.Roads.Lanes.RoadClass c in (Core.Roads.Lanes.RoadClass[])Enum.GetValues(typeof(Core.Roads.Lanes.RoadClass)))
            {
                classes[Core.Roads.RoadCostRules.Key(c)] = c;
            }

            foreach (LuaTableReader c in t.List("classes"))
            {
                string id = c.String("class");
                if (!classes.TryGetValue(id, out Core.Roads.Lanes.RoadClass roadClass))
                {
                    throw c.Error($"unknown class '{id}' (expected {string.Join(", ", classes.Keys.OrderBy(k => k, StringComparer.Ordinal))})");
                }

                int i = (int)roadClass;
                rules.StructurePerSquareMetreCents[i] = c.Fixed("structure", 100, rules.StructurePerSquareMetreCents[i], 0, MaxCents);
                rules.UpkeepFactorBp[i] = (int)c.Fixed("wear", 10_000, rules.UpkeepFactorBp[i], 0, 100_000);
            }

            rules.FootwayStructurePerSquareMetreCents = t.Fixed("footway_structure", 100, rules.FootwayStructurePerSquareMetreCents, 0, MaxCents);
            LuaTableReader surfaces = t.Table("surfaces");
            if (surfaces != null)
            {
                var byKey = new Dictionary<string, Core.Roads.Lanes.Surface>(StringComparer.Ordinal);
                foreach (Core.Roads.Lanes.Surface sf in (Core.Roads.Lanes.Surface[])Enum.GetValues(typeof(Core.Roads.Lanes.Surface)))
                {
                    byKey[Core.Roads.RoadCostRules.Key(sf)] = sf;
                }

                foreach ((string key, LuaValue value) in surfaces.Entries())
                {
                    if (!byKey.TryGetValue(key, out Core.Roads.Lanes.Surface sf))
                    {
                        throw surfaces.Error($"unknown surface '{key}' (expected {string.Join(", ", byKey.Keys.OrderBy(k => k, StringComparer.Ordinal))})");
                    }

                    LuaTableReader e = surfaces.Child(value, key);
                    rules.SurfacePerSquareMetreCents[(int)sf] = e.Fixed("cost", 100, rules.SurfacePerSquareMetreCents[(int)sf], 0, MaxCents);
                    rules.SurfaceUpkeepPerSquareMetreCents[(int)sf] = e.Fixed("upkeep", 100, rules.SurfaceUpkeepPerSquareMetreCents[(int)sf], 0, MaxCents);
                }
            }

            rules.PlantingPerSquareMetreCents = t.Fixed("planting", 100, rules.PlantingPerSquareMetreCents, 0, MaxCents);
            rules.NoiseWallPerSquareMetreCents = t.Fixed("noise_walls", 100, rules.NoiseWallPerSquareMetreCents, 0, MaxCents);
            LuaTableReader lines = t.Table("lines");
            if (lines != null)
            {
                var lineKeys = Core.Roads.RoadCostRules.LineKeys;
                foreach ((string key, LuaValue _) in lines.Entries())
                {
                    if (!lineKeys.Any(k => k.key == key))
                    {
                        throw lines.Error($"unknown line '{key}' (expected {string.Join(", ", lineKeys.Select(k => k.key))})");
                    }
                }

                foreach ((string key, Core.Networks.UtilityKind kind, bool medium) in lineKeys)
                {
                    rules.LinePerMetreCents.TryGetValue((kind, medium), out long d);
                    rules.LinePerMetreCents[(kind, medium)] = lines.Fixed(key, 100, d, 0, MaxCents);
                }
            }

            rules.TramTrackPerMetreCents = t.Fixed("tram_track", 100, rules.TramTrackPerMetreCents, 0, MaxCents);
            rules.TramWirePerMetreCents = t.Fixed("tram_wire", 100, rules.TramWirePerMetreCents, 0, MaxCents);
            rules.TrolleybusWirePerMetreCents = t.Fixed("trolleybus_wire", 100, rules.TrolleybusWirePerMetreCents, 0, MaxCents);
            LuaTableReader chargers = t.Table("chargers");
            if (chargers != null)
            {
                foreach ((string key, LuaValue _) in chargers.Entries())
                {
                    if (!Core.Roads.RoadCostRules.ChargerKeys.Any(k => k.key == key))
                    {
                        throw chargers.Error($"unknown charger '{key}' (expected ac7, ac22, dc50, dc150)");
                    }
                }

                foreach ((string key, Core.Transport.ChargerKind kind) in Core.Roads.RoadCostRules.ChargerKeys)
                {
                    rules.ChargerCents[(int)kind] = chargers.Fixed(key, 100, rules.ChargerCents[(int)kind], 0, MaxCents);
                }
            }

            LuaTableReader upkeep = t.Table("upkeep");
            if (upkeep != null)
            {
                rules.TreesUpkeepBp = (int)upkeep.Fixed("trees", 10_000, rules.TreesUpkeepBp, 0, 10_000);
                rules.UtilitiesUpkeepBp = (int)upkeep.Fixed("utilities", 10_000, rules.UtilitiesUpkeepBp, 0, 10_000);
                rules.TrackUpkeepBp = (int)upkeep.Fixed("track", 10_000, rules.TrackUpkeepBp, 0, 10_000);
                rules.WiresUpkeepBp = (int)upkeep.Fixed("wires", 10_000, rules.WiresUpkeepBp, 0, 10_000);
                rules.ChargersUpkeepBp = (int)upkeep.Fixed("chargers", 10_000, rules.ChargersUpkeepBp, 0, 10_000);
                rules.NoiseWallsUpkeepBp = (int)upkeep.Fixed("noise_walls", 10_000, rules.NoiseWallsUpkeepBp, 0, 10_000);
            }

            LuaTableReader bulk = t.Table("bulk_supply");
            if (bulk != null)
            {
                foreach ((string key, LuaValue _) in bulk.Entries())
                {
                    if (key != "electricity" && key != "water" && key != "gas")
                    {
                        throw bulk.Error($"unknown supply '{key}' (expected electricity, gas, water)");
                    }
                }

                rules.BulkElectricityCentsPerKwh = bulk.Fixed("electricity", 100, rules.BulkElectricityCentsPerKwh, 0, 10_000);
                rules.BulkWaterCentsPerM3 = bulk.Fixed("water", 100, rules.BulkWaterCentsPerM3, 0, 10_000);
                rules.BulkGasCentsPerKwh = bulk.Fixed("gas", 100, rules.BulkGasCentsPerKwh, 0, 10_000);
            }

            LuaTableReader tariffs = t.Table("tariffs");
            if (tariffs != null)
            {
                foreach ((string key, LuaValue _) in tariffs.Entries())
                {
                    if (key != "electricity" && key != "electricity_standing" && key != "water" && key != "sewage" && key != "gas" && key != "heating")
                    {
                        throw tariffs.Error($"unknown tariff '{key}' (expected electricity, electricity_standing, gas, heating, sewage, water)");
                    }
                }

                rules.TariffElectricityCentsPerKwh = tariffs.Fixed("electricity", 100, rules.TariffElectricityCentsPerKwh, 0, 10_000);
                rules.TariffElectricityStandingCents = tariffs.Fixed("electricity_standing", 100, rules.TariffElectricityStandingCents, 0, 1_000_000);
                rules.TariffWaterCentsPerM3 = tariffs.Fixed("water", 100, rules.TariffWaterCentsPerM3, 0, 10_000);
                rules.TariffSewageCentsPerM3 = tariffs.Fixed("sewage", 100, rules.TariffSewageCentsPerM3, 0, 10_000);
                rules.TariffGasCentsPerKwh = tariffs.Fixed("gas", 100, rules.TariffGasCentsPerKwh, 0, 10_000);
                rules.TariffHeatingCentsPerKwh = tariffs.Fixed("heating", 100, rules.TariffHeatingCentsPerKwh, 0, 10_000);
            }

            // What operators pay for energy (#1373): euros a kWh or a litre.
            LuaTableReader energy = t.Table("energy");
            if (energy != null)
            {
                foreach ((string key, LuaValue _) in energy.Entries())
                {
                    if (key != "electricity" && key != "rail_diesel" && key != "road_diesel")
                    {
                        throw energy.Error($"unknown energy price '{key}' (expected electricity, rail_diesel, road_diesel)");
                    }
                }

                rules.TractionElectricityCentsPerKwh = energy.Fixed("electricity", 100, rules.TractionElectricityCentsPerKwh, 0, 10_000);
                rules.RailDieselCentsPerLitre = energy.Fixed("rail_diesel", 100, rules.RailDieselCentsPerLitre, 0, 10_000);
                rules.RoadDieselCentsPerLitre = energy.Fixed("road_diesel", 100, rules.RoadDieselCentsPerLitre, 0, 10_000);
            }

            LuaTableReader demolition = t.Table("demolition");
            if (demolition != null)
            {
                rules.RefundDays = (int)demolition.Integer("refund_days", rules.RefundDays, 0, 3650);
                rules.RecentRefundBp = (int)demolition.Fixed("refund", 10_000, rules.RecentRefundBp, 0, 10_000);
                rules.LaterRefundBp = (int)demolition.Fixed("later_refund", 10_000, rules.LaterRefundBp, 0, 10_000);
                rules.DemolitionBp = (int)demolition.Fixed("cost", 10_000, rules.DemolitionBp, 0, 10_000);
            }

            LuaTableReader woodland = t.Table("woodland");
            if (woodland != null)
            {
                foreach ((string key, LuaValue _) in woodland.Entries())
                {
                    if (key != "replanting_per_ha" && key != "wellbeing")
                    {
                        throw woodland.Error($"unknown woodland entry '{key}' (expected replanting_per_ha, wellbeing)");
                    }
                }

                rules.WoodlandReplantingCentsPerHa = woodland.Fixed("replanting_per_ha", 100, rules.WoodlandReplantingCentsPerHa, 0, MaxCents);
                rules.WoodlandWellbeingPoints = (int)woodland.Integer("wellbeing", rules.WoodlandWellbeingPoints, 0, 20);
            }

            rules.ReworkBp = (int)t.Fixed("rework", 10_000, rules.ReworkBp, 0, 10_000);

            return rules;
        }

        /// <summary>
        /// The <c>transit</c> table: <c>fares</c>, how people choose a mode
        /// (<c>mode_choice</c>), taxi licences and the meter (<c>taxis</c>, issue #184), bike and
        /// scooter sharing (<c>bike_share</c>, issue #175), the <c>operators</c> lines can have and the
        /// <c>default_operator</c> of each mode, <c>max_wait_minutes</c>, and where lines call on their way back
        /// (<c>way_back_stop_m</c>, <c>own_side_detour_seconds</c>, #1321), and what companies pay for main-line
        /// track (<c>track_access_per_km</c>, #1411).
        /// Money in euros, discounts as fractions (0.5 is half price). Every
        /// entry is optional; what is left out keeps the defaults of
        /// <see cref="Core.Transit.TransitRules.Default"/>.
        /// </summary>
        static Core.Transit.TransitRules ReadTransit(LuaTableReader root)
        {
            Core.Transit.TransitRules rules = Core.Transit.TransitRules.Default();
            LuaTableReader t = root.Table("transit");
            if (t == null)
            {
                return rules;
            }

            const long MaxCents = 100_000_000;   // €1 million
            rules.MaxWaitSeconds = (int)t.Integer("max_wait_minutes", rules.MaxWaitSeconds / 60, 1, 240) * 60;
            rules.WayBackStopMetres = t.Integer("way_back_stop_m", (long)rules.WayBackStopMetres, 0, 400); // #1321
            rules.OwnSideDetourSeconds = (int)t.Integer("own_side_detour_seconds", rules.OwnSideDetourSeconds, 0, 3600);
            rules.TrackAccessPerKmCents = t.Fixed("track_access_per_km", 100, rules.TrackAccessPerKmCents, 0, MaxCents); // #1411: companies' main-line trains

            LuaTableReader f = t.Table("fares");
            if (f != null)
            {
                Core.Transit.FareRules d = rules.Fares;
                rules.Fares = new Core.Transit.FareRules
                {
                    Kind = f.Enum("kind", d.Kind),
                    SingleCents = f.Fixed("single", 100, d.SingleCents, 0, MaxCents),
                    PerKmCents = f.Fixed("per_km", 100, d.PerKmCents, 0, MaxCents),
                    MaxSingleCents = f.Fixed("max_single", 100, d.MaxSingleCents, 0, MaxCents),
                    Integrated = f.Bool("integrated", d.Integrated),
                    TransferMinutes = (int)f.Integer("transfer_minutes", d.TransferMinutes, 0, 24 * 60),
                    MonthlyPassCents = f.Fixed("monthly_pass", 100, d.MonthlyPassCents, 0, MaxCents),
                    ChildMaxAge = (int)f.Integer("child_max_age", d.ChildMaxAge, 0, 30),
                    SeniorMinAge = (int)f.Integer("senior_min_age", d.SeniorMinAge, 40, 120),
                    ChildDiscountBp = (int)f.Fixed("child_discount", 10_000, d.ChildDiscountBp, 0, 10_000),
                    StudentDiscountBp = (int)f.Fixed("student_discount", 10_000, d.StudentDiscountBp, 0, 10_000),
                    SeniorDiscountBp = (int)f.Fixed("senior_discount", 10_000, d.SeniorDiscountBp, 0, 10_000),
                    ParkAndRideTicketCents = f.Fixed("park_and_ride", 100, d.ParkAndRideTicketCents, 0, MaxCents),
                };
            }

            LuaTableReader m = t.Table("mode_choice");
            if (m != null)
            {
                Core.Transit.ModeChoiceParams d = rules.ModeChoice;
                float Minutes(string key, float fallback) => m.Fixed(key, 100, (long)Math.Round(fallback * 100), -100_00, 100_00) / 100f;
                rules.ModeChoice = new Core.Transit.ModeChoiceParams
                {
                    ValueOfTimeCentsPerHour = m.Fixed("value_of_time", 100, d.ValueOfTimeCentsPerHour, 1, 1_000_000),
                    CarCostPerKmCents = m.Fixed("car_cost_per_km", 100, d.CarCostPerKmCents, 0, 10_000),
                    CarParkMinutes = Minutes("car_park_minutes", d.CarParkMinutes),
                    WalkBias = Minutes("walk_bias", d.WalkBias),
                    BikeBias = Minutes("bike_bias", d.BikeBias),
                    CarBias = Minutes("car_bias", d.CarBias),
                    TransitBias = Minutes("transit_bias", d.TransitBias),
                    TaxiBias = Minutes("taxi_bias", d.TaxiBias),
                    SharedBias = Minutes("shared_bias", d.SharedBias),
                    RideHailBias = Minutes("ride_hail_bias", d.RideHailBias),
                    CarShareBias = Minutes("car_share_bias", d.CarShareBias),
                    OwnBikeShare = m.Fixed("own_bike_share", 100, (long)Math.Round(d.OwnBikeShare * 100), 0, 100) / 100f,
                };
            }

            LuaTableReader taxis = t.Table("taxis");
            if (taxis != null)
            {
                Core.Transit.TaxiRules d = rules.Taxis;
                rules.Taxis = new Core.Transit.TaxiRules
                {
                    LicencesPer10kResidents = (int)taxis.Fixed("licences_per_1000", 10, d.LicencesPer10kResidents, 0, 10_000),
                    MinLicences = (int)taxis.Integer("min_licences", d.MinLicences, 0, 100_000),
                    MaxLicences = (int)taxis.Integer("max_licences", d.MaxLicences, 0, 1_000_000),
                    FlagFallCents = taxis.Fixed("flag_fall", 100, d.FlagFallCents, 0, MaxCents),
                    PerKmCents = taxis.Fixed("per_km", 100, d.PerKmCents, 0, MaxCents),
                    PerHourCents = taxis.Fixed("per_hour", 100, d.PerHourCents, 0, MaxCents),
                    MeteredSpeed = d.MeteredSpeed,
                    MaxWaitSeconds = (int)taxis.Integer("max_wait_minutes", d.MaxWaitSeconds / 60, 1, 240) * 60,
                    MaxPickupMetres = taxis.Fixed("max_pickup_km", 1000, (long)d.MaxPickupMetres, 0, 100_000),
                };
            }

            // Car shuttles (issue #1197): fares a vehicle, check-in and boarding; each terminal's booths and lanes are its building's.
            LuaTableReader shuttles = t.Table("car_shuttles");
            if (shuttles != null)
            {
                Core.Transit.ShuttleRules d = rules.CarShuttles;
                rules.CarShuttles = new Core.Transit.ShuttleRules
                {
                    CheckInBooths = d.CheckInBooths,
                    CheckInSeconds = (int)shuttles.Integer("check_in_seconds", d.CheckInSeconds, 1, 3_600),
                    QueueMetres = d.QueueMetres,
                    CarMetres = d.CarMetres,
                    CoachMetres = d.CoachMetres,
                    LorryMetres = d.LorryMetres,
                    LoadingLanes = d.LoadingLanes,
                    DriveOnSeconds = (int)shuttles.Integer("drive_on_seconds", d.DriveOnSeconds, 1, 600),
                    DriveOffSeconds = (int)shuttles.Integer("drive_off_seconds", d.DriveOffSeconds, 1, 600),
                    BoardingClosesSeconds = (int)shuttles.Integer("boarding_closes_seconds", d.BoardingClosesSeconds, 0, 7_200),
                    CarFareCents = shuttles.Fixed("car_fare", 100, d.CarFareCents, 0, MaxCents),
                    CoachFareCents = shuttles.Fixed("coach_fare", 100, d.CoachFareCents, 0, MaxCents),
                    LorryFareCents = shuttles.Fixed("lorry_fare", 100, d.LorryFareCents, 0, MaxCents),
                };
            }

            LuaTableReader share = t.Table("bike_share");
            if (share != null)
            {
                Core.Transit.BikeShareRules d = rules.BikeShare;
                rules.BikeShare = new Core.Transit.BikeShareRules
                {
                    Operator = share.Enum("operator", d.Operator),
                    BikeUnlockCents = share.Fixed("bike_unlock", 100, d.BikeUnlockCents, 0, MaxCents),
                    BikePerMinuteCents = share.Fixed("bike_per_minute", 100, d.BikePerMinuteCents, 0, MaxCents),
                    ScooterUnlockCents = share.Fixed("scooter_unlock", 100, d.ScooterUnlockCents, 0, MaxCents),
                    ScooterPerMinuteCents = share.Fixed("scooter_per_minute", 100, d.ScooterPerMinuteCents, 0, MaxCents),
                    BikeSpeed = d.BikeSpeed,
                    ScooterSpeed = d.ScooterSpeed,
                    ScooterMaxMetres = share.Fixed("scooter_max_km", 1000, (long)d.ScooterMaxMetres, 0, 100_000),
                    MaxWalkMetres = share.Integer("max_walk_m", (long)d.MaxWalkMetres, 50, 5_000),
                    TargetFill = share.Fixed("target_fill", 100, (long)Math.Round(d.TargetFill * 100), 0, 100) / 100f,
                    ScootersPerStation = (int)share.Integer("scooters_per_station", d.ScootersPerStation, 0, 1_000),
                    RebalanceMinutes = (int)share.Integer("rebalance_minutes", d.RebalanceMinutes, 5, 24 * 60),
                    VanCapacity = (int)share.Integer("van_capacity", d.VanCapacity, 0, 1_000),
                    StationsPerVan = (int)share.Integer("stations_per_van", d.StationsPerVan, 1, 10_000),
                    RebalanceCentsPerVehicle = share.Fixed("rebalance_per_vehicle", 100, d.RebalanceCentsPerVehicle, 0, MaxCents),
                    VehicleCentsPerDay = share.Fixed("vehicle_per_day", 100, d.VehicleCentsPerDay, 0, MaxCents),
                };
            }

            // On-demand mobility and self-driving vehicles (issues #422 to #424).
            LuaTableReader od = t.Table("on_demand");
            if (od != null)
            {
                Core.Transit.OnDemandRules d = rules.OnDemand;
                rules.OnDemand = new Core.Transit.OnDemandRules
                {
                    Autonomous = od.Enum("autonomous", d.Autonomous),
                    RideHailCapPer10k = (int)od.Fixed("ride_hail_cap_per_1000", 10, d.RideHailCapPer10k, -10, 100_000),
                    LevyCents = od.Fixed("levy", 100, d.LevyCents, 0, MaxCents),
                    CarShareLicenceCentsPerYear = od.Fixed("car_share_licence", 100, d.CarShareLicenceCentsPerYear, 0, MaxCents),
                    ResidentsPerKm2 = (int)od.Integer("residents_per_km2", d.ResidentsPerKm2, 100, 100_000),
                    SafetyOperatorCentsPerHour = od.Fixed("safety_operator_per_hour", 100, d.SafetyOperatorCentsPerHour, 0, MaxCents),
                    CarShareForgoPermille = (int)od.Fixed("car_share_forgo", 1000, d.CarShareForgoPermille, 0, 1000),
                    PrivateAutonomousFromYear = (int)od.Integer("private_autonomous_from", d.PrivateAutonomousFromYear, 1900, 3000),
                    PrivateAutonomousBpPerYear = (int)od.Fixed("private_autonomous_per_year", 10_000, d.PrivateAutonomousBpPerYear, 0, 10_000),
                    PrivateAutonomousMaxBp = (int)od.Fixed("private_autonomous_max", 10_000, d.PrivateAutonomousMaxBp, 0, 10_000),
                    AutonomousParkFactor = od.Fixed("autonomous_park_factor", 100, (long)Math.Round(d.AutonomousParkFactor * 100), 0, 100) / 100f,
                    MinDriverHourCents = od.Fixed("min_driver_hour", 100, d.MinDriverHourCents, 0, MaxCents),
                };
            }

            // Helicopter flight paths over the dense town (issue #425).
            LuaTableReader heli = t.Table("helicopters");
            if (heli != null)
            {
                Core.Transit.HelicopterRules d = rules.Helicopters;
                rules.Helicopters = new Core.Transit.HelicopterRules
                {
                    DenseFloorAreaRatio = heli.Fixed("dense_floor_area_ratio", 100, (long)Math.Round(d.DenseFloorAreaRatio * 100), 10, 2_000) / 100f,
                    MinClearanceM = heli.Integer("min_clearance_m", (long)Math.Round(d.MinClearanceM), 0, 3_000),
                    NoCorridor = heli.Enum("no_corridor", d.NoCorridor),
                    MaxDetour = heli.Fixed("max_detour", 100, (long)Math.Round(d.MaxDetour * 100), 100, 400) / 100f,
                    ClimbRateMs = heli.Fixed("climb_rate", 10, (long)Math.Round(d.ClimbRateMs * 10), 5, 200) / 10f,
                };
            }

            LuaTableReader ops = t.Table("operators");
            if (ops != null)
            {
                foreach ((string id, LuaValue value) in ops.Entries())
                {
                    LuaTableReader o = ops.Child(value, id);
                    Core.Transit.TransitOperator before = rules.Operator(id);
                    rules.SetOperator(new Core.Transit.TransitOperator
                    {
                        Id = id,
                        Name = o.String("name", before?.Name ?? id),
                        Kind = o.Enum("kind", before?.Kind ?? Core.Transit.OperatorKind.Concession),
                        Contract = o.Enum("contract", before?.Contract ?? Core.Transit.ConcessionContract.GrossCost),
                        PricePerKmCents = o.Fixed("price_per_km", 100, before?.PricePerKmCents ?? 0, 0, MaxCents),
                        ServiceMarginBp = (int)o.Fixed("service_margin", 10_000, before?.ServiceMarginBp ?? Core.Transit.TransitOperator.DefaultServiceMarginBp, 0, 10_000),
                    });
                }
            }

            LuaTableReader defaults = t.Table("default_operator");
            if (defaults != null)
            {
                foreach ((string mode, LuaValue _) in defaults.Entries())
                {
                    string id = defaults.String(mode);
                    if (rules.Operator(id) == null)
                    {
                        throw defaults.Error($"'{mode}': there is no operator '{id}'");
                    }

                    // A transit system's id (#434: "metro", a package's own), or a mode's name as before ("heavy_rail").
                    rules.SetDefaultOperator(Core.Transit.TransitSystems.Find(mode)?.Mode ?? defaults.ParseEnum<Core.Transit.TransitMode>(mode, mode), id);
                }
            }

            return rules;
        }
        /// <summary>
        /// The <c>disasters</c> table (issue #342, docs/RULESETS.md
        /// "Disasters"): <c>frequency</c>, a factor on the new-game frequency
        /// (0 to 100), and <c>kinds</c>, a factor per disaster kind id (0 to 100).
        /// </summary>
        static Core.Disasters.DisasterRules ReadDisasters(LuaTableReader root)
        {
            var rules = new Core.Disasters.DisasterRules();
            LuaTableReader t = root.Table("disasters");
            if (t == null)
            {
                return rules;
            }

            rules.Frequency = t.Fixed("frequency", 1000, 1000, 0, 100_000) / 1000d;
            foreach ((string id, LuaValue value) in t.Entries("kinds"))
            {
                if (!value.TryRead(out double factor) || double.IsNaN(factor) || factor < 0 || factor > 100)
                {
                    throw t.Error($"'kinds.{id}' must be a number from 0 to 100");
                }

                rules.Kinds[id] = factor;
            }

            return rules;
        }

        /// <summary>
        /// The <c>earthquakes</c> table (issue #346, docs/RULESETS.md
        /// "Earthquakes"): <c>reference_pga</c> (g, the code's 475-year
        /// shaking on rock), <c>max_magnitude</c>, <c>b_value</c>,
        /// <c>region_km</c>, <c>depth_km</c>, and <c>codes</c>, a list of
        /// <c>{ from = year, code = "low" | "moderate" | "high" | "pre_code" }</c>
        /// in year order. Null when the table is left out (the defaults).
        /// </summary>
        static Core.Disasters.EarthquakeRules ReadEarthquakes(LuaTableReader root)
        {
            LuaTableReader t = root.Table("earthquakes");
            if (t == null)
            {
                return null;
            }

            var known = new HashSet<string>(StringComparer.Ordinal) { "reference_pga", "max_magnitude", "b_value", "region_km", "depth_km", "codes" };
            foreach (var (key, _) in t.Entries())
            {
                if (!known.Contains(key))
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", known.OrderBy(k => k, StringComparer.Ordinal))})");
                }
            }

            var rules = new Core.Disasters.EarthquakeRules { SetsHazard = t.Has("reference_pga") || t.Has("max_magnitude") };
            rules.ReferencePgaG = t.Fixed("reference_pga", 1000, (long)Math.Round(rules.ReferencePgaG * 1000), 0, 2000) / 1000d;
            rules.MaxMagnitude = t.Fixed("max_magnitude", 10, (long)Math.Round(rules.MaxMagnitude * 10), 40, 95) / 10d;
            rules.BValue = t.Fixed("b_value", 100, (long)Math.Round(rules.BValue * 100), 50, 200) / 100d;
            rules.RegionKm = t.Integer("region_km", (long)rules.RegionKm, 10, 1000);
            rules.DepthKm = t.Integer("depth_km", (long)rules.DepthKm, 1, 100);
            if (t.Has("codes"))
            {
                rules.Codes.Clear();
                int last = int.MinValue;
                foreach (LuaTableReader c in t.List("codes"))
                {
                    int from = (int)c.Integer("from", 0, 1800, 2300);
                    string name = c.String("code");
                    Core.Disasters.SeismicCode? code = Core.Disasters.EarthquakeRules.ParseCode(name);
                    if (code == null)
                    {
                        throw c.Error($"'code' must be pre_code, low, moderate or high, not '{name}'");
                    }

                    if (from <= last)
                    {
                        throw c.Error("the codes must be in year order");
                    }

                    last = from;
                    rules.Codes.Add((from, code.Value));
                }
            }

            return rules;
        }

        /// <summary>
        /// The <c>school_calendar</c> table: <c>holidays</c> and
        /// <c>day_care_closed</c>, each a list of periods, either
        /// <c>{ from = "MM-DD", to = "MM-DD" }</c> (inclusive, may run over the
        /// new year) or <c>{ easter = offset, days = n }</c> (days from Easter
        /// Sunday). A list left out keeps the default's.
        /// </summary>
        static Core.People.SchoolCalendar? ReadSchoolCalendar(LuaTableReader root)
        {
            LuaTableReader t = root.Table("school_calendar");
            if (t == null)
            {
                return null;
            }

            Core.People.SchoolCalendar calendar = Core.People.SchoolCalendar.Default;
            if (t.Has("holidays"))
            {
                calendar.School.Clear();
                foreach (LuaTableReader p in t.List("holidays"))
                {
                    AddPeriod(ref calendar.School, p);
                }
            }

            if (t.Has("day_care_closed"))
            {
                calendar.DayCare.Clear();
                foreach (LuaTableReader p in t.List("day_care_closed"))
                {
                    AddPeriod(ref calendar.DayCare, p);
                }
            }

            return calendar;
        }

        static void AddPeriod(ref Unity.Collections.FixedList128Bytes<Core.People.HolidayPeriod> list, LuaTableReader p)
        {
            if (list.Length >= Core.People.SchoolCalendar.Capacity)
            {
                throw p.Error($"at most {Core.People.SchoolCalendar.Capacity} periods");
            }

            if (p.Has("easter"))
            {
                int first = (int)p.Integer("easter", 0, -120, 120);
                int days = (int)p.Integer("days", 1, 1, 120);
                list.Add(Core.People.HolidayPeriod.FromEaster(first, days));
                return;
            }

            (int fm, int fd) = MonthDay(p, "from");
            (int tm, int td) = MonthDay(p, "to");
            list.Add(Core.People.HolidayPeriod.Dates(fm, fd, tm, td));
        }

        /// <summary>
        /// The <c>public_holidays</c> list: each entry has a <c>name</c> and
        /// one of <c>date = "MM-DD"</c>, <c>easter = offset</c> or
        /// <c>month</c>, <c>weekday</c> and <c>week</c> (1 to 4, -1 for the
        /// last); <c>festival = true</c> for a day of celebrations. An empty
        /// list means no public holidays; left out, the game's default.
        /// </summary>
        static Core.People.PublicHolidayCalendar ReadPublicHolidays(LuaTableReader root)
        {
            if (!root.Has("public_holidays"))
            {
                return null;
            }

            var days = new List<Core.People.PublicHoliday>();
            foreach (LuaTableReader p in root.List("public_holidays"))
            {
                if (days.Count >= Core.People.PublicHolidayCalendar.Capacity)
                {
                    throw p.Error($"at most {Core.People.PublicHolidayCalendar.Capacity} public holidays");
                }

                string name = p.String("name");
                bool festival = p.Bool("festival", false);
                Core.People.PublicHoliday holiday;
                if (p.Has("dates")) // a day of each country's own, such as its national day (issue #773)
                {
                    foreach (string key in new[] { "date", "easter", "chinese_new_year", "diwali", "islamic", "weekday", "countries", "not_in", "region", "substitute" })
                    {
                        if (p.Has(key)) throw p.Error($"'{key}' does not go with 'dates'");
                    }

                    LuaTableReader dates = p.Table("dates");
                    foreach ((string country, LuaValue _) in dates.Entries())
                    {
                        if (days.Count >= Core.People.PublicHolidayCalendar.Capacity) throw p.Error($"at most {Core.People.PublicHolidayCalendar.Capacity} public holidays");
                        (int m, int d) = MonthDay(dates, country);
                        days.Add(Core.People.PublicHoliday.OnDate(name, m, d, festival).InCountries(new[] { CountryCode(dates, country) }));
                    }

                    continue;
                }

                if (p.Has("easter"))
                {
                    holiday = Core.People.PublicHoliday.FromEaster(name, (int)p.Integer("easter", 0, -120, 120), festival);
                }
                else if (p.Has("chinese_new_year"))
                {
                    holiday = Core.People.PublicHoliday.FromChineseNewYear(name, (int)p.Integer("chinese_new_year", 0, -20, 60), festival);
                }
                else if (p.Has("diwali")) // issue #785
                {
                    holiday = Core.People.PublicHoliday.FromDiwali(name, (int)p.Integer("diwali", 0, -60, 40), festival);
                }
                else if (p.Has("islamic"))
                {
                    (int imonth, int iday) = IslamicMonthDay(p, "islamic");
                    holiday = Core.People.PublicHoliday.OnIslamicDate(name, imonth, iday, festival);
                }
                else if (p.Has("weekday"))
                {
                    DayOfWeek weekday = p.Enum<DayOfWeek>("weekday");
                    int week = (int)p.Integer("week", 0, -1, 4);
                    if (week == 0) throw p.Error("'week' must be 1 to 4, or -1 for the last");
                    int month = (int)p.Integer("month", 0, 1, 12);
                    holiday = Core.People.PublicHoliday.OnWeekday(name, month, ((int)weekday + 6) % 7, week, festival);
                }
                else
                {
                    (int month, int day) = MonthDay(p, "date");
                    holiday = Core.People.PublicHoliday.OnDate(name, month, day, festival);
                }

                if (p.Has("substitute"))
                {
                    string rule = p.String("substitute");
                    if (rule == "next_monday") holiday = holiday.WithSubstitute(Core.People.SubstituteRule.NextMonday);
                    else if (rule == "nearest_weekday") holiday = holiday.WithSubstitute(Core.People.SubstituteRule.NearestWeekday);
                    else if (rule != "none") throw p.Error("'substitute' must be \"none\", \"next_monday\" or \"nearest_weekday\"");
                }

                if (p.Has("region"))
                {
                    holiday = holiday.InRegion(p.String("region"));
                }

                if (p.Has("countries") || p.Has("not_in")) // issue #773
                {
                    holiday = holiday.InCountries(CountryCodes(p, "countries"), CountryCodes(p, "not_in"));
                }

                days.Add(holiday);
            }

            List<string> regions = root.Has("holiday_regions") ? root.Strings("holiday_regions") : null;
            return new Core.People.PublicHolidayCalendar(days, regions);
        }

        /// <summary>
        /// <c>rest_days</c> (issue #773): a list of weekdays, or a table of a
        /// <c>default</c> list and regions, each a list of <c>days</c>, an optional
        /// <c>main</c> day and its <c>countries</c> (each in one region only).
        /// <c>main_rest_day</c> names the main one of the list or the default.
        /// </summary>
        void ReadRestDays(LuaTableReader root)
        {
            string main = root.String("main_rest_day", null);
            if (!root.Has("rest_days"))
            {
                if (main != null) throw root.Error("'main_rest_day' needs 'rest_days'");
                return;
            }

            LuaTableReader t = root.Table("rest_days");
            if (t.IsList)
            {
                RestDays = Week(root, "rest_days", main);
                return;
            }

            if (t.Has("default")) RestDays = Week(t, "default", main);
            else if (main != null) throw root.Error("'main_rest_day' needs a 'default' in 'rest_days'");
            var byCountry = new Dictionary<string, Core.Calendar.WeekShape>(StringComparer.Ordinal);
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (key == "default") continue;
                LuaTableReader region = t.Child(value, key);
                if (!region.Has("days") || !region.Has("countries")) throw region.Error("a rest-day region needs 'days' and 'countries'");
                Core.Calendar.WeekShape week = Week(region, "days", region.String("main", null));
                foreach (string code in region.Strings("countries"))
                {
                    string country = CountryCode(region, code);
                    if (byCountry.ContainsKey(country)) throw region.Error($"country '{country}' is in two rest-day regions");
                    byCountry[country] = week;
                }
            }

            RestDaysByCountry = byCountry.Count > 0 ? byCountry : null;
        }

        /// <summary>A list of countries by ISO code; null when it is not there.</summary>
        static List<string> CountryCodes(LuaTableReader t, string key)
        {
            if (!t.Has(key)) return null;
            var codes = new List<string>();
            foreach (string code in t.Strings(key)) codes.Add(CountryCode(t, code));
            return codes;
        }

        static string CountryCode(LuaTableReader t, string code)
        {
            string c = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (c.Length != 2 || c[0] < 'A' || c[0] > 'Z' || c[1] < 'A' || c[1] > 'Z') throw t.Error($"'{code}' is not an ISO 3166 code of two letters");
            return c;
        }

        static Core.Calendar.WeekShape Week(LuaTableReader t, string key, string main)
        {
            Core.Calendar.WeekShape week = Core.Calendar.WeekShape.Read(t.Strings(key), main, out string bad);
            return week ?? throw t.Error($"'{key}': {bad}");
        }

        /// <summary>An Islamic "MM-DD" date of a holiday: month 1 to 12, day 1 to 30.</summary>
        static (int month, int day) IslamicMonthDay(LuaTableReader p, string key)
        {
            string text = p.String(key);
            string[] parts = text.Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int month) || !int.TryParse(parts[1], out int day)
                || month < 1 || month > 12 || day < 1 || day > 30)
            {
                throw p.Error($"'{key}' must be an Islamic date \"MM-DD\" (month 1 to 12, day 1 to 30), not \"{text}\"");
            }

            return (month, day);
        }

        /// <summary>A "MM-DD" date of a holiday period.</summary>
        static (int month, int day) MonthDay(LuaTableReader p, string key)
        {
            string s = p.String(key);
            string[] parts = s.Split('-');
            if (parts.Length == 2
                && int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int month)
                && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int day)
                && month >= 1 && month <= 12 && day >= 1 && day <= Core.Calendar.GameCalendar.DaysInMonth(2024, month))
            {
                return (month, day);
            }

            throw p.Error($"'{key}' must be a date \"MM-DD\", not \"{s}\"");
        }

        /// <summary>
        /// The <c>bridges</c> table: span and clearance limits in metres, the
        /// designs (<c>types</c>, the first design of each type, and <c>forms</c>,
        /// any design by its name: <see cref="ReadBridgeForm"/>), and the
        /// <c>navigation</c> classes. Fields left out keep the game's defaults.
        /// </summary>
        static Core.Roads.Bridges.BridgeRules ReadBridges(LuaTableReader root)
        {
            Core.Roads.Bridges.BridgeRules rules = Core.Roads.Bridges.BridgeRules.Default();
            LuaTableReader t = root.Table("bridges");
            if (t == null)
            {
                return rules;
            }

            float Metres(LuaTableReader table, string key, float fallback, float min, float max) =>
                table.Fixed(key, 100, (long)Math.Round(fallback * 100f), (long)Math.Round(min * 100f), (long)Math.Round(max * 100f)) / 100f;

            rules.ViaductFrom = Metres(t, "viaduct_from", rules.ViaductFrom, 1f, 50f);
            rules.MinSpan = Metres(t, "min_span", rules.MinSpan, 4f, 100f);
            rules.ViaductSpacing = Metres(t, "viaduct_spacing", rules.ViaductSpacing, 8f, 100f);
            rules.PierMargin = Metres(t, "pier_margin", rules.PierMargin, 0f, 20f);
            rules.BuildingClearance = Metres(t, "building_clearance", rules.BuildingClearance, 0f, 20f);
            rules.PortalClear = Metres(t, "portal_clear", rules.PortalClear, 0f, 60f);
            rules.PortalHeight = Metres(t, "portal_height", rules.PortalHeight, 0f, 60f);
            rules.PortalBeam = t.Fixed("portal_beam", 1000, (long)Math.Round(rules.PortalBeam * 1000f), 0, 500) / 1000f;
            rules.PathClearance = Metres(t, "path_clearance", rules.PathClearance, 1.8f, 20f);
            rules.PathMaxGrade = t.Fixed("path_max_grade", 10_000, (long)Math.Round(rules.PathMaxGrade * 10_000f), 100, 5_000) / 10_000f;
            rules.TrackBeamSpan = Metres(t, "track_beam_span", rules.TrackBeamSpan, 10f, 500f);
            rules.TrackBeamDepth = Metres(t, "track_beam_depth", rules.TrackBeamDepth, 0.5f, 20f);
            rules.TrackBeamDepthLeast = Metres(t, "track_beam_depth_least", rules.TrackBeamDepthLeast, 0.5f, 20f);
            rules.TrackBeamWidth = Metres(t, "track_beam_width", rules.TrackBeamWidth, 0.3f, 5f);
            rules.Freeboard = Metres(t, "freeboard", rules.Freeboard, 0f, 20f);
            rules.PerMetreHigh = t.Integer("per_metre_high", (long)rules.PerMetreHigh, 0, 100_000);
            rules.StraightWithin = Metres(t, "straight_within", rules.StraightWithin, 0f, 20f);
            ReadBridgeLines(t.Table("lines"), rules);
            rules.RailFactor = t.Fixed("rail_factor", 100, (long)Math.Round(rules.RailFactor * 100.0), 1, 10_000) / 100.0;
            rules.FootFactor = t.Fixed("foot_factor", 100, (long)Math.Round(rules.FootFactor * 100.0), 1, 10_000) / 100.0;
            rules.WaterPierCost = t.Integer("water_pier", (long)rules.WaterPierCost, 0, 1_000_000_000);

            LuaTableReader types = t.Table("types");
            if (types != null)
            {
                foreach (Core.Roads.Bridges.BridgeType type in (Core.Roads.Bridges.BridgeType[])Enum.GetValues(typeof(Core.Roads.Bridges.BridgeType)))
                {
                    LuaTableReader one = types.Table(LuaTableReader.SnakeCase(type.ToString()));
                    if (one == null)
                    {
                        continue;
                    }

                    ReadBridgeForm(one, rules.FormOf(type));
                }
            }

            LuaTableReader forms = t.Table("forms");
            if (forms != null)
            {
                foreach ((string key, LuaValue value) in forms.Entries())
                {
                    ReadBridgeForm(forms.Child(value, key), rules.FormByKey(key) ?? throw forms.Error($"there is no bridge design '{LuaData.Clip(key)}'"));
                }
            }

            if (t.Has("pier_heights"))
            {
                var heights = new List<Core.Roads.Bridges.BridgeRules.PierHeight>();
                foreach (LuaTableReader h in t.List("pier_heights"))
                {
                    var one = new Core.Roads.Bridges.BridgeRules.PierHeight(Metres(h, "height", 10f, 0f, 1_000f), Metres(h, "factor", 1f, 0f, 100f));
                    if (heights.Count > 0 && one.Height <= heights[heights.Count - 1].Height) throw h.Error("'pier_heights' must go up");
                    heights.Add(one);
                }

                rules.PierHeights = heights.ToArray();
            }

            if (t.Has("navigation"))
            {
                var classes = new List<Core.Roads.Bridges.BridgeRules.NavigationClass>();
                foreach (LuaTableReader c in t.List("navigation"))
                {
                    classes.Add(new Core.Roads.Bridges.BridgeRules.NavigationClass(
                        Metres(c, "width", 25f, 1f, 100_000f), Metres(c, "clearance", 5f, 0f, 200f),
                        Metres(c, "channel_share", 0.5f, 0.05f, 1f), Metres(c, "max_channel", 100f, 5f, 5_000f)));
                }

                rules.Navigation = classes.ToArray();
            }

            return rules;
        }

        /// <summary>One bridge design (#1765): what is given of its span, price, proportions, first year and traffic; the rest stays.</summary>
        static void ReadBridgeForm(LuaTableReader t, Core.Roads.Bridges.BridgeFormSpec form)
        {
            float Hundredths(string key, float fallback, float min, float max) =>
                t.Fixed(key, 100, (long)Math.Round(fallback * 100f), (long)Math.Round(min * 100f), (long)Math.Round(max * 100f)) / 100f;

            form.MaxSpan = Hundredths("max_span", form.MaxSpan, 10f, 5_000f);
            form.MainSpan = Hundredths("main_span", form.MainSpan, 10f, 5_000f);
            form.CostPerSquareMetre = t.Integer("cost_per_m2", (long)form.CostPerSquareMetre, 0, 1_000_000);
            form.PriceRatio = t.Fixed("price_ratio", 1000, (long)Math.Round(form.PriceRatio * 1000.0), 0, 100_000) / 1000.0;
            form.LongSpanShare = Hundredths("long_span_share", (float)form.LongSpanShare, 0f, 10f);
            form.SideShare = Hundredths("side_share", form.SideShare, 0f, 1f);
            form.DepthRatio = Hundredths("depth_ratio", form.DepthRatio, 0f, 500f);
            form.PierDepthRatio = Hundredths("pier_depth_ratio", form.PierDepthRatio, 0f, 500f);
            form.DepthLeast = Hundredths("depth_least", form.DepthLeast, 0.1f, 50f);
            if (t.Has("depth_most")) form.DepthMost = Hundredths("depth_most", 0f, 0.1f, 100f);
            form.RiseRatio = Hundredths("rise_ratio", form.RiseRatio, 0f, 100f);
            form.RibRatio = Hundredths("rib_ratio", form.RibRatio, 0f, 500f);
            form.BelowShare = Hundredths("below_share", form.BelowShare, 0f, 0.9f);
            form.SagRatio = Hundredths("sag_ratio", form.SagRatio, 0f, 100f);
            form.TowerShare = Hundredths("tower_share", form.TowerShare, 0f, 2f);
            form.HeightRatio = Hundredths("height_ratio", form.HeightRatio, 0f, 100f);
            form.HeightLeast = Hundredths("height_least", form.HeightLeast, 0f, 100f);
            form.HeightFromUnder = t.Bool("height_from_under", form.HeightFromUnder);
            form.TowerSpan = Hundredths("tower_span", form.TowerSpan, 0f, 100f);
            form.LeastWidth = Hundredths("least_width", form.LeastWidth, 0f, 200f);
            form.MostWidth = Hundredths("most_width", form.MostWidth, 0f, 200f);
            form.MostLength = Hundredths("most_length", form.MostLength, 0f, 100_000f);
            form.SetupDays = (int)t.Integer("setup_days", form.SetupDays, 0, 3_650);
            form.UpkeepCents = t.Fixed("upkeep_per_m2", 100, form.UpkeepCents, 0, 100_000_00);
            form.UpkeepPercent = t.Fixed("upkeep_percent", 100, (long)Math.Round(form.UpkeepPercent * 100.0), 0, 10_000) / 100.0;
            form.LifeYears = (int)t.Integer("life_years", form.LifeYears, 0, 1_000);
            form.FirstYear = (int)t.Integer("first_year", form.FirstYear, 0, 3_000);
            form.StraightOnly = t.Bool("straight_only", form.StraightOnly);
            form.BentOnly = t.Bool("bent_only", form.BentOnly);
            form.MoveSeconds = (int)t.Integer("move_seconds", form.MoveSeconds, 0, 3_600);
            form.Auto = t.Bool("auto", form.Auto);
            form.Pick.First = t.Bool("pick_first", form.Pick.First);
            form.Pick.From = (int)t.Integer("pick_from", form.Pick.From, 0, 3_000);
            form.Pick.Until = (int)t.Integer("pick_until", form.Pick.Until, 0, 3_000);
            form.Pick.LeastSpan = Hundredths("pick_least_span", form.Pick.LeastSpan, 0f, 5_000f);
            form.Pick.MostSpan = Hundredths("pick_most_span", form.Pick.MostSpan, 0f, 5_000f);
            if (form.Pick.Until > 0 && form.Pick.Until < form.Pick.From) throw t.Error("'pick_until' must not be before 'pick_from'");
            if (form.Pick.MostSpan > 0f && form.Pick.MostSpan < form.Pick.LeastSpan) throw t.Error("'pick_most_span' must not be below 'pick_least_span'");
            if (t.Has("deck_space")) form.Space = t.Enum<Core.Roads.Bridges.BridgeDeckSpace>("deck_space");
            if (form.DepthMost < form.DepthLeast) throw t.Error("'depth_most' must be at least 'depth_least'");
            Core.Roads.Bridges.BridgeLoads Loads(string key, Core.Roads.Bridges.BridgeLoads fallback)
            {
                if (!t.Has(key)) return fallback;
                var loads = Core.Roads.Bridges.BridgeLoads.None;
                foreach (string load in t.Strings(key)) loads |= t.ParseEnum<Core.Roads.Bridges.BridgeLoads>(load, key);
                return loads != Core.Roads.Bridges.BridgeLoads.None ? loads : throw t.Error($"'{key}' must name at least one load");
            }

            form.Pick.For = Loads("pick_for", form.Pick.For);
            form.Carries = Loads("carries", form.Carries);
        }

        /// <summary>
        /// The <c>rail</c> table: the named <c>gauges</c> presets come in, the
        /// <c>dual_gauge</c> pairs and their cost premium and speed limit; per
        /// kind of railway (<c>light_rail</c>, <c>metro</c>, <c>commuter</c>,
        /// <c>heavy</c>, <c>high_speed</c>) its default gauge, design speed,
        /// track spacing, limits, clearances, power systems and costs in euros;
        /// and <c>third_rail_max_speed</c>. Kinds
        /// and fields left out keep the game's defaults (docs/RULESETS.md).
        /// </summary>
        /// <summary>
        /// The <c>tunnels</c> table: lengths in metres, grades as fractions,
        /// money in euros, power in kW, speeds in km/h. Anything left out keeps
        /// the game's default (docs/TUNNELS.md).
        /// </summary>
        static Core.Underground.TunnelRules ReadTunnels(LuaTableReader root)
        {
            var rules = new Core.Underground.TunnelRules();
            LuaTableReader t = root.Table("tunnels");
            if (t == null)
            {
                return rules;
            }

            float Metres(string key, float fallback, float max) => t.Fixed(key, 1000, (long)Math.Round(fallback * 1000.0), 0, (long)(max * 1000)) / 1000f;
            float Grade(string key, float fallback) => t.Fixed(key, 10_000, (long)Math.Round(fallback * 10_000.0), 0, 3_000) / 10_000f;
            long Cents(string key, long fallback) => t.Fixed(key, 100, fallback, 0, 100_000_000_000);
            float Kw(string key, float fallback) => t.Fixed(key, 1000, (long)Math.Round(fallback * 1000.0), 0, 100_000_000) / 1000f;
            int Kmh(string key, int fallback) => (int)t.Integer(key, fallback, 10, 400);

            var known = new HashSet<string>(StringComparer.Ordinal);
            string K(string key)
            {
                known.Add(key);
                return key;
            }

            rules.RoadMaxGrade = Grade(K("road_max_grade"), rules.RoadMaxGrade);
            // Short ramps and gentle ones (#1763).
            Core.Underground.TunnelUseRules ofRoads = rules.For(Core.Underground.TunnelUse.Road);
            // A ruleset with a limit of its own and no word of short ramps has none steeper: its limit held at any length before there were any.
            if (t.Has("road_max_grade") && !t.Has("road_short_max_grade")) ofRoads.ShortMaxGrade = 0f;
            ofRoads.ShortMaxGrade = Grade(K("road_short_max_grade"), ofRoads.ShortMaxGrade);
            ofRoads.ShortRampLength = Metres(K("road_short_ramp_length"), ofRoads.ShortRampLength, 20_000f);
            ofRoads.GentleGrade = Grade(K("road_gentle_grade"), ofRoads.GentleGrade);
            rules.RailShortRampTimes = t.Fixed(K("rail_short_ramp_times"), 1000, (long)Math.Round(rules.RailShortRampTimes * 1000.0), 1_000, 10_000) / 1000f;
            rules.RubberShortMaxGrade = Grade(K("rubber_short_max_grade"), rules.RubberShortMaxGrade);
            rules.UnderpassCover = Metres(K("underpass_cover"), rules.UnderpassCover, 2f);
            rules.RoadMaxLength = Metres(K("road_max_length"), rules.RoadMaxLength, 200_000f);
            rules.SingleBoreTwoWayMaxLength = Metres(K("single_bore_two_way_max_length"), rules.SingleBoreTwoWayMaxLength, 200_000f);
            rules.SingleBoreMaxLanesEachWay = (int)t.Integer(K("single_bore_max_lanes_each_way"), rules.SingleBoreMaxLanesEachWay, 1, 6);
            rules.RailTwinBoreFrom = Metres(K("rail_twin_bore_from"), rules.RailTwinBoreFrom, 200_000f);
            rules.RailSingleBoreMaxTracks = (int)t.Integer(K("rail_single_bore_max_tracks"), rules.RailSingleBoreMaxTracks, 1, 4);
            rules.LoadingGaugeRoom = Metres(K("loading_gauge_room"), rules.LoadingGaugeRoom, 2f);
            rules.WideShuttleWidth = Math.Max(1f, Metres(K("wide_shuttle_width"), rules.WideShuttleWidth, 8f));
            rules.WideShuttleHeight = Math.Max(1f, Metres(K("wide_shuttle_height"), rules.WideShuttleHeight, 10f));
            rules.RailHeightToWidth = Math.Max(0.6f, Metres(K("rail_height_to_width"), rules.RailHeightToWidth, 4f));
            rules.LightingFrom = Metres(K("lighting_from"), rules.LightingFrom, 10_000f);
            rules.MechanicalVentilationFrom = Metres(K("mechanical_ventilation_from"), rules.MechanicalVentilationFrom, 50_000f);
            rules.JetFanSpacing = Math.Max(10f, Metres(K("jet_fan_spacing"), rules.JetFanSpacing, 2_000f));
            rules.VentilationShaftFrom = Metres(K("ventilation_shaft_from"), rules.VentilationShaftFrom, 200_000f);
            rules.VentilationShaftSpacing = Math.Max(100f, Metres(K("ventilation_shaft_spacing"), rules.VentilationShaftSpacing, 50_000f));
            rules.EmergencyExitsFrom = Metres(K("emergency_exits_from"), rules.EmergencyExitsFrom, 50_000f);
            rules.EmergencyExitSpacing = Math.Max(50f, Metres(K("emergency_exit_spacing"), rules.EmergencyExitSpacing, 10_000f));
            rules.EmergencyStationSpacing = Math.Max(10f, Metres(K("emergency_station_spacing"), rules.EmergencyStationSpacing, 5_000f));
            rules.LayByFrom = Metres(K("lay_by_from"), rules.LayByFrom, 200_000f);
            rules.LayBySpacing = Math.Max(100f, Metres(K("lay_by_spacing"), rules.LayBySpacing, 20_000f));
            rules.ImmersedTubeCover = Metres(K("immersed_tube_cover"), rules.ImmersedTubeCover, 20f);
            rules.SubseaRockCover = Metres(K("subsea_rock_cover"), rules.SubseaRockCover, 200f);
            rules.ExitShaftMaxDepth = Metres(K("exit_shaft_max_depth"), rules.ExitShaftMaxDepth, 500f);
            rules.FitOutPerMetreCents = Cents(K("fit_out_per_metre"), rules.FitOutPerMetreCents);
            rules.JetFanPairCents = Cents(K("jet_fan_pair"), rules.JetFanPairCents);
            rules.ShaftHeadCents = Cents(K("shaft_head"), rules.ShaftHeadCents);
            rules.ShaftPerMetreDeepCents = Cents(K("shaft_per_metre_deep"), rules.ShaftPerMetreDeepCents);
            rules.CrossPassagePerMetreCents = Cents(K("cross_passage_per_metre"), rules.CrossPassagePerMetreCents);
            rules.ExitShaftCents = Cents(K("exit_shaft"), rules.ExitShaftCents);
            rules.ExitShaftPerMetreDeepCents = Cents(K("exit_shaft_per_metre_deep"), rules.ExitShaftPerMetreDeepCents);
            rules.EscapeGalleryPerMetreCents = Cents(K("escape_gallery_per_metre"), rules.EscapeGalleryPerMetreCents);
            rules.LayByCents = Cents(K("lay_by"), rules.LayByCents);
            rules.PortalCents = Cents(K("portal"), rules.PortalCents);
            rules.HoodPerMetreCents = Cents(K("hood_per_metre"), rules.HoodPerMetreCents);
            rules.ReliefDuctPerMetreCents = Cents(K("relief_duct_per_metre"), rules.ReliefDuctPerMetreCents);
            rules.CoolingPerMetreCents = Cents(K("cooling_per_metre"), rules.CoolingPerMetreCents);
            rules.RailServiceBoreFrom = Metres(K("rail_service_bore_from"), rules.RailServiceBoreFrom, 200_000f);
            rules.ServiceBoreInner = Math.Max(2f, Metres(K("service_bore_inner"), rules.ServiceBoreInner, 12f));
            rules.ServiceCellWidth = Math.Max(1f, Metres(K("service_cell_width"), rules.ServiceCellWidth, 12f));
            rules.ServiceBoreSetupCents = Cents(K("service_bore_setup"), rules.ServiceBoreSetupCents);
            rules.ServiceBorePerMetreCents = Cents(K("service_bore_per_metre"), rules.ServiceBorePerMetreCents);
            rules.DoubleDeckClearance = Math.Max(2f, Metres(K("double_deck_clearance"), rules.DoubleDeckClearance, 6f));
            rules.DoubleDeckPerMetreCents = Cents(K("double_deck_per_metre"), rules.DoubleDeckPerMetreCents);
            rules.DoubleDeckSpeedLimitKmh = Kmh(K("double_deck_speed_limit"), rules.DoubleDeckSpeedLimitKmh);
            rules.FlatArchMaxSpan = Metres(K("flat_arch_max_span"), rules.FlatArchMaxSpan, 60f);
            rules.FlatArchPremiumBp = (int)t.Fixed(K("flat_arch_premium"), 10_000, rules.FlatArchPremiumBp, 0, 100_000);
            rules.ImmersedMaxWaterDepth = Metres(K("immersed_max_water_depth"), rules.ImmersedMaxWaterDepth, 1_000f);
            rules.FloatingFromWaterDepth = Metres(K("floating_from_water_depth"), rules.FloatingFromWaterDepth, 1_000f);
            rules.FloatingShipDepth = Metres(K("floating_ship_depth"), rules.FloatingShipDepth, 200f);
            rules.FloatingBedClearance = Metres(K("floating_bed_clearance"), rules.FloatingBedClearance, 200f);
            rules.FloatingMaxLandfall = Metres(K("floating_max_landfall"), rules.FloatingMaxLandfall, 10_000f);
            rules.FloatingTetherMaxWater = Metres(K("floating_tether_max_water"), rules.FloatingTetherMaxWater, 5_000f);
            rules.FloatingUpkeepPerMetreYearCents = Cents(K("floating_upkeep_per_metre"), rules.FloatingUpkeepPerMetreYearCents);
            rules.UpkeepPerMetreYearCents = Cents(K("upkeep_per_metre"), rules.UpkeepPerMetreYearCents);
            rules.LightingKwPerMetre = Kw(K("lighting_kw_per_metre"), rules.LightingKwPerMetre);
            rules.ThresholdZoneKw = Kw(K("threshold_zone_kw"), rules.ThresholdZoneKw);
            rules.ThresholdZoneKmh = Kmh(K("threshold_zone_speed"), rules.ThresholdZoneKmh);
            rules.ThresholdZoneLanes = (int)t.Integer(K("threshold_zone_lanes"), rules.ThresholdZoneLanes, 1, 16);
            rules.JetFanPairKw = Kw(K("jet_fan_pair_kw"), rules.JetFanPairKw);
            rules.ShaftFansKw = Kw(K("shaft_fans_kw"), rules.ShaftFansKw);
            rules.VentilationDutyBp = (int)t.Fixed(K("ventilation_duty"), 10_000, rules.VentilationDutyBp, 0, 10_000);
            rules.OneWaySpeedLimitKmh = Kmh(K("one_way_speed_limit"), rules.OneWaySpeedLimitKmh);
            rules.TwoWaySpeedLimitKmh = Kmh(K("two_way_speed_limit"), rules.TwoWaySpeedLimitKmh);
            rules.NoLaneChanges = t.Bool(K("no_lane_changes"), rules.NoLaneChanges);
            rules.HeadwayBp = (int)t.Fixed(K("headway"), 10_000, rules.HeadwayBp, 10_000, 30_000);

            // Dangerous goods, fires and maintenance (issue #235).
            Core.Underground.TunnelAdr Adr(string key, Core.Underground.TunnelAdr fallback)
            {
                if (!t.Has(key)) return fallback;
                string letter = t.String(key);
                if (!Core.Underground.TunnelDangerousGoods.TryParse(letter, out Core.Underground.TunnelAdr adr) || adr == Core.Underground.TunnelAdr.Auto)
                {
                    throw t.Error($"'{key}' must be a tunnel category A to E, not '{letter}'");
                }

                return adr;
            }

            double PerHundredMillion(string key, double fallback) => t.Fixed(key, 1000, (long)Math.Round(fallback * 1000.0), 0, 1_000_000) / 1000.0;
            float Hours(string key, float fallback) => t.Fixed(key, 1000, (long)Math.Round(fallback * 1000.0), 0, 24_000_000) / 1000f;

            rules.AdrUnderWater = Adr(K("adr_under_water"), rules.AdrUnderWater);
            rules.AdrVeryLongFrom = Metres(K("adr_very_long_from"), rules.AdrVeryLongFrom, 200_000f);
            rules.AdrVeryLong = Adr(K("adr_very_long"), rules.AdrVeryLong);
            rules.AdrLongFrom = Metres(K("adr_long_from"), rules.AdrLongFrom, 200_000f);
            rules.AdrLong = Adr(K("adr_long"), rules.AdrLong);
            rules.AdrShort = Adr(K("adr_short"), rules.AdrShort);
            rules.CarFiresPer100MVehicleKm = PerHundredMillion(K("car_fires"), rules.CarFiresPer100MVehicleKm);
            rules.LorryFiresPer100MVehicleKm = PerHundredMillion(K("lorry_fires"), rules.LorryFiresPer100MVehicleKm);
            rules.MajorFireShareBp = (int)t.Fixed(K("major_fire_share"), 10_000, rules.MajorFireShareBp, 0, 10_000);
            rules.MajorFireShareRestrictedBp = (int)t.Fixed(K("major_fire_share_restricted"), 10_000, rules.MajorFireShareRestrictedBp, 0, 10_000);
            rules.CarFireClosureHours = Hours(K("car_fire_closure_hours"), rules.CarFireClosureHours);
            rules.LorryFireClosureHours = Hours(K("lorry_fire_closure_hours"), rules.LorryFireClosureHours);
            rules.MajorFireDamage = Metres(K("major_fire_damage"), rules.MajorFireDamage, 10_000f);
            rules.MajorFireRepairDays = (int)t.Integer(K("fire_repair_days"), rules.MajorFireRepairDays, 0, 3_650);
            rules.MajorFireRepairDaysPerMetre = t.Fixed(K("fire_repair_days_per_metre"), 1000, (long)Math.Round(rules.MajorFireRepairDaysPerMetre * 1000.0), 0, 100_000) / 1000f;
            rules.MajorFireRepairPerMetreCents = Cents(K("fire_repair_per_metre"), rules.MajorFireRepairPerMetreCents);
            rules.MaintenanceIntervalDays = (int)t.Integer(K("maintenance_interval_days"), rules.MaintenanceIntervalDays, 0, 36_500);
            rules.MaintenanceDaysPerKm = t.Fixed(K("maintenance_days_per_km"), 1000, (long)Math.Round(rules.MaintenanceDaysPerKm * 1000.0), 0, 365_000) / 1000f;

            ReadTunnelUses(t.Table(K("uses")), rules);
            ReadTunnelRunning(t.Table(K("running")), rules.Running);
            ReadTunnelLines(t.Table(K("lines")), rules.Lines);
            rules.OverheadReductionInTunnel = Metres(K("overhead_reduction"), rules.OverheadReductionInTunnel, 3f);
            ReadTunnelOverhead(t.Table(K("overhead")), rules.Overhead);
            ReadTunnelMouths(t.Table(K("mouths")), rules.Mouths);

            foreach (var (key, _) in t.Entries())
            {
                if (!known.Contains(key))
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", known)})");
                }
            }

            return rules;
        }

        /// <summary>The <c>tunnels.running</c> table (#1679): every number of <see cref="Core.Underground.TunnelRunningRules"/> by its key; what is left out keeps the game's default.</summary>
        static void ReadTunnelRunning(LuaTableReader t, Core.Underground.TunnelRunningRules rules)
        {
            if (t == null) return;
            foreach (var (key, _) in t.Entries())
            {
                if (Core.Underground.TunnelRunningRules.IndexOf(key) < 0)
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", Core.Underground.TunnelRunningRules.Keys)})");
                }

                rules.Set(key, t.Fixed(key, 1000, 0, 0, 1_000_000_000_000) / 1000.0);
            }
        }

        /// <summary>The <c>tunnels.lines</c> table (#1745): every number of <see cref="Core.Underground.BoreLineRules"/> by its key; what is left out keeps the game's default.</summary>
        static void ReadTunnelLines(LuaTableReader t, Core.Underground.BoreLineRules rules)
        {
            if (t == null) return;
            foreach (var (key, _) in t.Entries())
            {
                if (Core.Underground.BoreLineRules.IndexOf(key) < 0)
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", Core.Underground.BoreLineRules.Keys)})");
                }

                if (!rules.Set(key, t.Fixed(key, 1000, 0, 0, 1_000_000) / 1000.0))
                {
                    throw t.Error(key.EndsWith("_apart", System.StringComparison.Ordinal)
                        ? $"'{key}' must be 0 (beside any traffic), 1 (not beside a railway's track) or 2 (not beside any traffic)"
                        : $"'{key}' must be an hour of the day, 0 to 24");
                }
            }
        }

        /// <summary>The <c>tunnels.overhead</c> table (#1757): every number of <see cref="Core.Underground.TunnelOverheadRules"/> by its key; what is left out keeps the game's default.</summary>
        static void ReadTunnelOverhead(LuaTableReader t, Core.Underground.TunnelOverheadRules rules)
        {
            if (t == null) return;
            foreach (var (key, _) in t.Entries())
            {
                if (Core.Underground.TunnelOverheadRules.IndexOf(key) < 0)
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", Core.Underground.TunnelOverheadRules.Keys)})");
                }

                rules.Set(key, t.Fixed(key, 1000, 0, 0, 1_000_000_000) / 1000.0);
            }
        }

        /// <summary>The <c>tunnels.mouths</c> table (#1763): every number of <see cref="Core.Underground.TunnelMouthRules"/> by its key; what is left out keeps the game's default.</summary>
        static void ReadTunnelMouths(LuaTableReader t, Core.Underground.TunnelMouthRules rules)
        {
            if (t == null) return;
            foreach (var (key, _) in t.Entries())
            {
                if (Core.Underground.TunnelMouthRules.IndexOf(key) < 0)
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", Core.Underground.TunnelMouthRules.Keys)})");
                }

                rules.Set(key, t.Fixed(key, 1000, 0, 0, 1_000_000_000) / 1000.0);
            }
        }

        /// <summary>What <c>tunnels.uses</c> calls each use (#1679). Roads take the table's own keys.</summary>
        static readonly (string key, Core.Underground.TunnelUse use)[] s_TunnelUses =
        {
            ("bus_road", Core.Underground.TunnelUse.BusRoad), ("tram", Core.Underground.TunnelUse.Tram), ("light_rail", Core.Underground.TunnelUse.LightRail),
            ("metro", Core.Underground.TunnelUse.Metro), ("main_line", Core.Underground.TunnelUse.MainLine), ("high_speed", Core.Underground.TunnelUse.HighSpeed),
            ("rack", Core.Underground.TunnelUse.Rack), ("maglev", Core.Underground.TunnelUse.Maglev), ("vacuum_tube", Core.Underground.TunnelUse.VacuumTube),
            ("monorail", Core.Underground.TunnelUse.Monorail), ("funicular", Core.Underground.TunnelUse.Funicular), ("foot_cycle", Core.Underground.TunnelUse.FootCycle),
            ("canal", Core.Underground.TunnelUse.Canal),
        };

        static readonly string[] s_TunnelUseKeys = { "max_grade", "short_max_grade", "short_ramp_length", "gentle_grade", "exits_from", "exit_spacing", "fit_out_per_metre", "upkeep_per_metre", "renewal_years", "renewal_share" };

        /// <summary>The rules of each use of tunnels (#1679): what is left out keeps the game's defaults.</summary>
        static void ReadTunnelUses(LuaTableReader uses, Core.Underground.TunnelRules rules)
        {
            if (uses == null) return;
            foreach (var (key, _) in uses.Entries())
            {
                if (!Array.Exists(s_TunnelUses, u => u.key == key))
                {
                    throw uses.Error($"unknown use '{key}' (expected {string.Join(", ", Array.ConvertAll(s_TunnelUses, u => u.key))})");
                }
            }

            foreach ((string name, Core.Underground.TunnelUse use) in s_TunnelUses)
            {
                LuaTableReader u = uses.Table(name);
                if (u == null) continue;
                foreach (var (key, _) in u.Entries())
                {
                    if (Array.IndexOf(s_TunnelUseKeys, key) < 0) throw u.Error($"unknown entry '{key}' (expected {string.Join(", ", s_TunnelUseKeys)})");
                }

                Core.Underground.TunnelUseRules r = rules.For(use);
                r.MaxGrade = u.Fixed("max_grade", 10_000, (long)Math.Round(r.MaxGrade * 10_000.0), 0, 15_000) / 10_000f;   // funiculars pass 100 %
                if (r.MaxGrade > 0f && u.Has("max_grade") && !u.Has("short_max_grade")) r.ShortMaxGrade = 0f;   // as for roads
                r.ShortMaxGrade = u.Fixed("short_max_grade", 10_000, (long)Math.Round(r.ShortMaxGrade * 10_000.0), 0, 15_000) / 10_000f;   // #1763
                r.ShortRampLength = u.Fixed("short_ramp_length", 1000, (long)Math.Round(r.ShortRampLength * 1000.0), 0, 20_000_000) / 1000f;
                r.GentleGrade = u.Fixed("gentle_grade", 10_000, (long)Math.Round(r.GentleGrade * 10_000.0), 0, 15_000) / 10_000f;
                r.ExitsFrom = u.Fixed("exits_from", 1000, (long)Math.Round(r.ExitsFrom * 1000.0), 0, 50_000_000) / 1000f;
                r.ExitSpacing = Math.Max(50f, u.Fixed("exit_spacing", 1000, (long)Math.Round(r.ExitSpacing * 1000.0), 0, 10_000_000) / 1000f);
                r.FitOutPerMetreCents = u.Fixed("fit_out_per_metre", 100, r.FitOutPerMetreCents, 0, 100_000_000_000);
                r.UpkeepPerMetreYearCents = u.Fixed("upkeep_per_metre", 100, r.UpkeepPerMetreYearCents, 0, 100_000_000_000);
                r.RenewalYears = (int)u.Integer("renewal_years", r.RenewalYears, 0, 200);
                r.RenewalShareBp = (int)u.Fixed("renewal_share", 10_000, r.RenewalShareBp, 0, 20_000);
            }
        }

        static readonly string[] s_TelecomOperatorKeys =
        {
            "fibre_price", "mobile_price", "max_price", "fibre_take_up", "mobile_take_up", "price_sensitivity", "phones_per_home", "mobile_speed", "slow_take_up",
            "backbone_per_line", "backbone_per_mobile", "staff_per_subscriber",
        };

        /// <summary>
        /// The <c>telecom_operator</c> table (issue #1412): the customary prices
        /// and take-up of a private telecom operator's subscriptions and what
        /// serving them costs, a month, in whole money units. Shares are
        /// fractions; what is left out keeps the game's defaults.
        /// </summary>
        static Core.Utilities.TelecomOperatorRules ReadTelecomOperator(LuaTableReader root)
        {
            var rules = new Core.Utilities.TelecomOperatorRules();
            LuaTableReader t = root.Table("telecom_operator");
            if (t == null)
            {
                return rules;
            }

            foreach (var (key, _) in t.Entries())
            {
                if (Array.IndexOf(s_TelecomOperatorKeys, key) < 0)
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", s_TelecomOperatorKeys)})");
                }
            }

            rules.FibrePriceCents = t.Fixed("fibre_price", 100, rules.FibrePriceCents, 1, 100_000_000);
            rules.MobilePriceCents = t.Fixed("mobile_price", 100, rules.MobilePriceCents, 1, 100_000_000);
            rules.MaxPriceBp = (int)t.Fixed("max_price", 10_000, rules.MaxPriceBp, 10_000, 100_000);
            rules.FibreTakeUpBp = (int)t.Fixed("fibre_take_up", 10_000, rules.FibreTakeUpBp, 0, 10_000);
            rules.MobileTakeUpBp = (int)t.Fixed("mobile_take_up", 10_000, rules.MobileTakeUpBp, 0, 10_000);
            rules.PriceSensitivityBp = (int)t.Fixed("price_sensitivity", 10_000, rules.PriceSensitivityBp, 0, 100_000);
            rules.PhonesPerHomeMilli = (int)t.Fixed("phones_per_home", 1000, rules.PhonesPerHomeMilli, 0, 20_000);
            rules.MobileSpeedShareBp = (int)t.Fixed("mobile_speed", 10_000, rules.MobileSpeedShareBp, 0, 10_000);
            rules.SlowTakeUpBp = (int)t.Fixed("slow_take_up", 10_000, rules.SlowTakeUpBp, 0, 10_000);
            rules.BackbonePerLineCents = t.Fixed("backbone_per_line", 100, rules.BackbonePerLineCents, 0, 100_000_000);
            rules.BackbonePerMobileCents = t.Fixed("backbone_per_mobile", 100, rules.BackbonePerMobileCents, 0, 100_000_000);
            rules.StaffPerSubscriberCents = t.Fixed("staff_per_subscriber", 100, rules.StaffPerSubscriberCents, 0, 100_000_000);
            return rules;
        }

        /// <summary>
        /// The <c>telecom</c> table: for each technology its first year in
        /// service (<c>gsm = 1992</c>) and, optionally, the year it is
        /// switched off (<c>analog_tv_until = 2012</c>). Technologies it does
        /// not name keep the European defaults.
        /// </summary>
        static Core.Utilities.TelecomEras ReadTelecom(LuaTableReader root)
        {
            Core.Utilities.TelecomEras eras = Core.Utilities.TelecomEras.Default();
            LuaTableReader t = root.Table("telecom");
            if (t == null)
            {
                return eras;
            }

            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (Core.Utilities.TelecomTechnologySpec spec in Core.Utilities.Telecom.Specs)
            {
                known.Add(spec.Key);
                known.Add(spec.Key + "_until");
                int from = (int)t.Integer(spec.Key, eras.From(spec.Technology), 1800, 2300);
                int until = (int)t.Integer(spec.Key + "_until", eras.Until(spec.Technology), 0, 2300);
                if (until != 0 && until <= from)
                {
                    throw t.Error($"'{spec.Key}_until' must come after '{spec.Key}'");
                }

                eras.Set(spec.Technology, from, until);
            }

            foreach (var (key, _) in t.Entries())
            {
                if (!known.Contains(key))
                {
                    throw t.Error($"'{key}' is not a telecom technology; known: {string.Join(", ", Core.Utilities.Telecom.Specs.Select(s => s.Key))}");
                }
            }

            return eras;
        }

        /// <summary>
        /// The <c>rooftop_solar</c> table (issue #36): the year households
        /// start putting panels up (<c>from = 2000</c>) and the state's subsidy
        /// for medium- and low-income households, a share of the cost
        /// (<c>state_subsidy = 0.5</c>) in force between two years
        /// (<c>state_subsidy_from</c>, <c>state_subsidy_until</c>, both optional).
        /// </summary>
        static Core.Utilities.RooftopSolarRules ReadRooftopSolar(LuaTableReader root)
        {
            Core.Utilities.RooftopSolarRules rules = Core.Utilities.RooftopSolarRules.Default();
            LuaTableReader t = root.Table("rooftop_solar");
            if (t == null)
            {
                return rules;
            }

            rules.FromYear = (int)t.Integer("from", rules.FromYear, 1950, 2300);
            rules.StateSubsidyBp = (int)t.Fixed("state_subsidy", 10_000, 0, 0, 10_000);
            rules.StateSubsidyFromYear = (int)t.Integer("state_subsidy_from", 0, 0, 2300);
            rules.StateSubsidyUntilYear = (int)t.Integer("state_subsidy_until", 0, 0, 2300);
            if (rules.StateSubsidyUntilYear != 0 && rules.StateSubsidyUntilYear < rules.StateSubsidyFromYear)
            {
                throw t.Error("'state_subsidy_until' must not come before 'state_subsidy_from'");
            }

            foreach (var (key, _) in t.Entries())
            {
                if (key != "from" && key != "state_subsidy" && key != "state_subsidy_from" && key != "state_subsidy_until")
                {
                    throw t.Error($"'{key}' is not a rooftop_solar setting; known: from, state_subsidy, state_subsidy_from, state_subsidy_until");
                }
            }

            return rules;
        }

        static Core.Rail.RailRules ReadRail(LuaTableReader root)
        {
            Core.Rail.RailRules rules = Core.Rail.RailRules.Default();
            LuaTableReader t = root.Table("rail");
            if (t == null)
            {
                return rules;
            }

            var kinds = new Dictionary<string, Core.Rail.RailKind>(StringComparer.Ordinal);
            foreach (Core.Rail.RailKind kind in (Core.Rail.RailKind[])Enum.GetValues(typeof(Core.Rail.RailKind)))
            {
                kinds[Core.Rail.RailKindExtensions.Key(kind)] = kind;
            }

            LuaTableReader gauges = t.Table("gauges");
            if (gauges != null)
            {
                var named = new List<(string, int)>();
                foreach ((string name, LuaValue _) in gauges.Entries())
                {
                    named.Add((name, (int)gauges.Integer(name, 0, 600, 1700)));
                }

                named.Sort((a, b) => a.Item2.CompareTo(b.Item2));
                rules.SetGauges(named);
            }

            int Gauge(LuaTableReader table, string field, int fallback)
            {
                if (!table.Has(field))
                {
                    return fallback;
                }

                if (table.Raw(field).Type == LuaValueType.String && table.Raw(field).TryRead(out string word))
                {
                    return rules.TryParseGauge(word, out int mm) ? mm : throw table.Error($"'{field}' must be a gauge name ({string.Join(", ", rules.Gauges.Select(g => g.name))}) or millimetres, not \"{word}\"");
                }

                return (int)table.Integer(field, fallback, 600, 1700);
            }

            if (t.Has("dual_gauge"))
            {
                var pairs = new List<(int, int)>();
                foreach (string pair in t.Strings("dual_gauge"))
                {
                    string[] parts = pair.Split('+');
                    if (parts.Length != 2 || !rules.TryParseGauge(parts[0], out int first) || !rules.TryParseGauge(parts[1], out int second) || first == second)
                    {
                        throw t.Error($"'dual_gauge' entries name two different gauges joined by +, such as \"iberian+standard\", not \"{pair}\"");
                    }

                    pairs.Add((first, second));
                }

                rules.SetDualGauges(pairs);
            }

            int NamedGauge(LuaTableReader table, string field, string word) =>
                rules.TryParseGauge(word, out int mm) ? mm : throw table.Error($"'{field}' must name gauges ({string.Join(", ", rules.Gauges.Select(g => g.name))}) or millimetres, not \"{LuaData.Clip(word)}\"");

            // Gauges offered to kinds with no other_gauges (#1151); a ruleset that names its gauges but not these offers every one, as before.
            if (t.Has("offered_gauges"))
            {
                rules.SetOfferedGauges(t.Strings("offered_gauges").Select(w => NamedGauge(t, "offered_gauges", w)).Distinct().ToList());
            }
            else if (gauges != null)
            {
                rules.SetOfferedGauges(null);
            }

            // Families of gauges whose trains run on each other's track (#1151): gauge_families = { "russian+finnish", "standard+1432+1445" }.
            if (t.Has("gauge_families"))
            {
                var families = new List<int[]>();
                var seen = new HashSet<int>();
                foreach (string family in t.Strings("gauge_families"))
                {
                    int[] members = family.Split('+').Select(w => NamedGauge(t, "gauge_families", w)).Distinct().ToArray();
                    if (members.Length < 2)
                    {
                        throw t.Error($"'gauge_families' entries name two or more gauges joined by +, such as \"russian+finnish\", not \"{LuaData.Clip(family)}\"");
                    }

                    foreach (int mm in members)
                    {
                        if (!seen.Add(mm)) throw t.Error($"gauge {mm} mm is in two 'gauge_families'");
                    }

                    families.Add(members);
                }

                rules.SetGaugeFamilies(families);
            }

            // Loading gauges by family (#1151): loading_gauges = { russian = { width = 3.75, height = 5.3 } }, metres; replaces the defaults.
            // ["standard@british"] = ... is one region's own (#966).
            LuaTableReader loading = t.Table("loading_gauges");
            if (loading != null)
            {
                var list = new List<Core.Rail.LoadingGauge>();
                foreach ((string key, LuaValue value) in loading.Entries())
                {
                    LuaTableReader lt = loading.Child(value, key);
                    if (!lt.Has("width") || !lt.Has("height")) throw lt.Error("a loading gauge needs 'width' and 'height' in metres");
                    // "standard@british": the gauge's loading gauge in one region only (#966); a bare gauge name is for every region.
                    int at = key.IndexOf('@');
                    string region = at < 0 ? string.Empty : key.Substring(at + 1).Trim().ToLowerInvariant();
                    if (at >= 0 && region.Length == 0) throw lt.Error($"'loading_gauges' key \"{LuaData.Clip(key)}\" names no region after the @");
                    double height = lt.Fixed("height", 1000, 0, 1_000, 9_000) / 1000.0;
                    // The tallest train with its pantograph down, where 'height' counts a raised one (#1763).
                    double body = lt.Has("body_height") ? lt.Fixed("body_height", 1000, 0, 1_000, 9_000) / 1000.0 : 0.0;
                    if (body > height) throw lt.Error("a loading gauge's 'body_height' (the pantograph down) is at most its 'height'");
                    list.Add(new Core.Rail.LoadingGauge
                    {
                        Region = region,
                        GaugeMm = NamedGauge(loading, "loading_gauges", at < 0 ? key : key.Substring(0, at)),
                        Width = lt.Fixed("width", 1000, 0, 1_000, 6_000) / 1000.0,
                        Height = height,
                        BodyHeight = body,
                    });
                }

                rules.SetLoadingGauges(list);
            }

            // Regions with gauges of their own (#1151): regions = { russian = { countries = { "RU" }, heavy = "russian", offered = { "finnish" },
            // dual_gauge = { "russian+standard" } } }. A game takes its country's when it starts; each country in one region only.
            LuaTableReader regionTable = t.Table("regions");
            if (regionTable != null)
            {
                var regions = new List<Core.Rail.GaugeRegion>();
                var countries = new HashSet<string>(StringComparer.Ordinal);
                foreach ((string key, LuaValue value) in regionTable.Entries())
                {
                    LuaTableReader rt = regionTable.Child(value, key);
                    if (!rt.Has("countries")) throw rt.Error("a gauge region needs its 'countries'");
                    var region = new Core.Rail.GaugeRegion { Key = key };
                    var codes = new List<string>();
                    foreach (string code in rt.Strings("countries"))
                    {
                        string c = Core.Rail.RailRules.CleanCountry(code);
                        if (c.Length == 0) throw rt.Error($"'countries' must be ISO 3166 codes such as \"RU\", not \"{LuaData.Clip(code)}\"");
                        if (!countries.Add(c)) throw rt.Error($"country '{c}' is in two gauge regions");
                        codes.Add(c);
                    }

                    region.Countries = codes.ToArray();
                    region.Offered = rt.Strings("offered").Select(w => NamedGauge(rt, "offered", w)).Distinct().ToArray();
                    var regionPairs = new List<(int, int)>();
                    foreach (string pair in rt.Strings("dual_gauge"))
                    {
                        string[] parts = pair.Split('+');
                        if (parts.Length != 2 || !rules.TryParseGauge(parts[0], out int first) || !rules.TryParseGauge(parts[1], out int second) || first == second)
                        {
                            throw rt.Error($"'dual_gauge' entries name two different gauges joined by +, such as \"russian+standard\", not \"{LuaData.Clip(pair)}\"");
                        }

                        regionPairs.Add((first, second));
                    }

                    region.DualGauges = regionPairs.ToArray();
                    foreach ((string field, LuaValue _) in rt.Entries())
                    {
                        if (field == "countries" || field == "offered" || field == "dual_gauge") continue;
                        if (!kinds.TryGetValue(field, out Core.Rail.RailKind kind))
                        {
                            throw rt.Error($"unknown entry '{LuaData.Clip(field)}' (expected countries, offered, dual_gauge, {string.Join(", ", kinds.Keys)})");
                        }

                        region.KindGauges.Add((kind, Gauge(rt, field, 0)));
                    }

                    regions.Add(region);
                }

                rules.SetRegions(regions);
            }

            // Rack systems (#427): rack_systems = { abt = { max_grade = 0.25, speed = 30, cost_premium = 0 }, locher = {...} }, retuning or adding.
            LuaTableReader racks = t.Table("rack_systems");
            if (racks != null)
            {
                var systems = new List<Core.Rail.RackSystemRules>();
                foreach (Core.Rail.RackSystemRules known in rules.RackSystems) systems.Add(known.Clone());
                var systemsByKey = new Dictionary<string, Core.Rail.RackSystemRules>(StringComparer.Ordinal);
                foreach (Core.Rail.RackSystemRules rack in systems) systemsByKey.TryAdd(rack.Key, rack); // the first of a key, as Find gave
                foreach ((string key, LuaValue value) in racks.Entries())
                {
                    LuaTableReader rt = racks.Child(value, key);
                    Core.Rail.RackSystemRules rs = systemsByKey.TryGetValue(key, out Core.Rail.RackSystemRules knownRack) ? knownRack : null;
                    if (rs == null)
                    {
                        rs = new Core.Rail.RackSystemRules { Key = key, Name = rt.Has("name") ? rt.String("name") : key, MaxGrade = 0.25f, RackSpeed = 30f / 3.6f };
                        systems.Add(rs);
                        systemsByKey[key] = rs;
                    }

                    rs.MaxGrade = rt.Fixed("max_grade", 10_000, (long)Math.Round(rs.MaxGrade * 10_000), 1, 5_000) / 10_000f;
                    rs.RackSpeed = rt.Integer("speed", (long)Math.Round(rs.RackSpeed * 3.6f), 5, 120) / 3.6f;
                    rs.CostPremiumBp = (int)rt.Fixed("cost_premium", 10_000, rs.CostPremiumBp, -5_000, 100_000);
                    rs.AvailableYear = (int)rt.Integer("available_from", rs.AvailableYear, 0, 3000);
                }

                rules.SetRackSystems(systems);
            }

            // Axle loads (#919): axle_loads = { default = 25, north_america = { tonnes = 32.5, countries = { "US", "CA", "MX" } } },
            // retuning a built-in region or adding one; a region left out keeps its default.
            LuaTableReader axles = t.Table("axle_loads");
            if (axles != null)
            {
                var regions = new List<Core.Rail.AxleLoadRegion>();
                foreach (Core.Rail.AxleLoadRegion known in rules.AxleLoads) regions.Add(known.Clone());
                var regionsByKey = new Dictionary<string, Core.Rail.AxleLoadRegion>(StringComparer.Ordinal);
                foreach (Core.Rail.AxleLoadRegion r in regions) regionsByKey.TryAdd(r.Key, r);
                rules.DefaultAxleTonnes = axles.Fixed("default", 10, (long)Math.Round(rules.DefaultAxleTonnes * 10), 50, 500) / 10.0;
                foreach ((string key, LuaValue value) in axles.Entries())
                {
                    if (key == "default")
                    {
                        continue;
                    }

                    LuaTableReader at = axles.Child(value, key);
                    Core.Rail.AxleLoadRegion region = regionsByKey.TryGetValue(key, out Core.Rail.AxleLoadRegion knownRegion) ? knownRegion : null;
                    if (region == null)
                    {
                        if (!at.Has("tonnes") || !at.Has("countries"))
                        {
                            throw at.Error("a new axle-load region needs 'tonnes' and 'countries'");
                        }

                        region = new Core.Rail.AxleLoadRegion { Key = key };
                        regions.Add(region);
                        regionsByKey[key] = region;
                    }

                    region.Tonnes = at.Fixed("tonnes", 10, (long)Math.Round(region.Tonnes * 10), 50, 500) / 10.0;
                    if (at.Has("countries"))
                    {
                        region.Countries = at.Strings("countries").Select(c => c.Trim().ToUpperInvariant()).ToArray();
                    }
                }

                rules.SetAxleLoads(regions);
            }

            // Guided tram lines OpenStreetMap does not tag (#1282): guided_lines = { paris_t5 = { lat = 48.96, lon = 2.374, radius = 4, lines = { "T5" } } },
            // retuning a known line (enabled = false takes it out) or adding one; a line left out stays.
            LuaTableReader guidedLines = t.Table("guided_lines");
            if (guidedLines != null)
            {
                var lines = new List<Core.Rail.GuidedLine>();
                foreach (Core.Rail.GuidedLine known in rules.KnownGuidedLines) lines.Add(known.Clone());
                foreach ((string key, LuaValue value) in guidedLines.Entries())
                {
                    LuaTableReader gt = guidedLines.Child(value, key);
                    Core.Rail.GuidedLine line = lines.Find(l => l.Key == key);
                    if (line == null)
                    {
                        if (!gt.Has("lat") || !gt.Has("lon")) throw gt.Error("a guided line needs the place it is in: 'lat' and 'lon' in degrees");
                        line = new Core.Rail.GuidedLine { Key = key };
                        lines.Add(line);
                    }

                    line.Enabled = gt.Bool("enabled", line.Enabled);
                    line.Latitude = gt.Fixed("lat", 1_000_000, (long)Math.Round(line.Latitude * 1_000_000), -90_000_000, 90_000_000) / 1_000_000.0;
                    line.Longitude = gt.Fixed("lon", 1_000_000, (long)Math.Round(line.Longitude * 1_000_000), -180_000_000, 180_000_000) / 1_000_000.0;
                    line.RadiusKm = gt.Fixed("radius", 1000, (long)Math.Round(line.RadiusKm * 1000), 100, 200_000) / 1000.0;
                    if (gt.Has("lines")) line.Lines = gt.Strings("lines").ToArray();
                    if (gt.Has("names")) line.Names = gt.Strings("names").ToArray();
                    if (gt.Has("operators")) line.Operators = gt.Strings("operators").ToArray();
                    if (line.Enabled && line.Lines.Length + line.Names.Length + line.Operators.Length == 0)
                    {
                        throw gt.Error("a guided line needs 'lines', 'names' or 'operators' to know its track by");
                    }
                }

                rules.SetGuidedLines(lines);
            }

            // Freight handling (#919): freight_handling = { bulk = { wagon_s = 10, per_tonne_s = 0.25 }, ... }, by cargo kind,
            // retuning a kind's or adding one; a kind left out keeps its default.
            LuaTableReader handling = t.Table("freight_handling");
            if (handling != null)
            {
                var kinds2 = new List<Core.Rail.FreightHandling>();
                foreach (Core.Rail.FreightHandling known in rules.Handling) kinds2.Add(known.Clone());
                foreach ((string key, LuaValue value) in handling.Entries())
                {
                    if (Array.IndexOf(Core.Assets.VehicleSpec.CargoKinds, key) < 0)
                    {
                        throw handling.Error($"unknown cargo kind '{key}' (expected {string.Join(", ", Core.Assets.VehicleSpec.CargoKinds)})");
                    }

                    LuaTableReader h = handling.Child(value, key);
                    Core.Rail.FreightHandling kind = kinds2.Find(x => x.Kind == key);
                    if (kind == null)
                    {
                        if (!h.Has("wagon_s") || !h.Has("per_tonne_s"))
                        {
                            throw h.Error("a new cargo kind's handling needs 'wagon_s' and 'per_tonne_s'");
                        }

                        kind = new Core.Rail.FreightHandling { Kind = key };
                        kinds2.Add(kind);
                    }

                    kind.WagonSeconds = (int)h.Integer("wagon_s", kind.WagonSeconds, 0, 3600);
                    kind.MillisecondsPerTonne = (int)h.Fixed("per_tonne_s", 1000, kind.MillisecondsPerTonne, 0, 600_000);
                }

                rules.SetHandling(kinds2);
            }

            rules.DualGaugePremiumBp = (int)t.Fixed("dual_gauge_premium", 10_000, rules.DualGaugePremiumBp, 0, 100_000);
            rules.DualGaugeMaxSpeed = t.Integer("dual_gauge_max_speed", (long)Math.Round(rules.DualGaugeMaxSpeed * 3.6f), 20, 400) / 3.6f;
            rules.NarrowGaugeMaxSpeed = t.Integer("narrow_gauge_max_speed", (long)Math.Round(rules.NarrowGaugeMaxSpeed * 3.6f), 20, 400) / 3.6f;
            rules.NarrowGaugeMinRadius = t.Integer("narrow_gauge_min_radius", (long)Math.Round(rules.NarrowGaugeMinRadius), 10, 2000);

            const long MaxCents = 100_000_000_000;
            var general = new HashSet<string>(StringComparer.Ordinal) { "third_rail_max_speed", "gauges", "dual_gauge", "dual_gauge_premium", "dual_gauge_max_speed", "narrow_gauge_max_speed", "narrow_gauge_min_radius", "rack_systems", "axle_loads", "freight_handling", "offered_gauges", "gauge_families", "guided_lines", "loading_gauges", "regions" };
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (general.Contains(key))
                {
                    continue;
                }

                if (!kinds.TryGetValue(key, out Core.Rail.RailKind kind))
                {
                    throw t.Error($"unknown entry '{key}' (expected {string.Join(", ", general)}, {string.Join(", ", kinds.Keys)})");
                }

                LuaTableReader c = t.Child(value, key);
                Core.Rail.RailKindRules d = rules.Kind(kind);
                float Metres(string field, float fallback, float max) => c.Fixed(field, 1000, (long)Math.Round(fallback * 1000), 1, (long)(max * 1000)) / 1000f;
                Core.Rail.PowerSystem[] Power(string field, Core.Rail.PowerSystem[] fallback)
                {
                    if (!c.Has(field))
                    {
                        return fallback;
                    }

                    List<string> texts = c.Raw(field).Type == LuaValueType.String ? new List<string> { c.String(field) } : c.Strings(field);
                    if (texts.Count == 0)
                    {
                        throw c.Error($"'{field}' must name at least one power system");
                    }

                    var systems = new List<Core.Rail.PowerSystem>();
                    foreach (string text in texts)
                    {
                        systems.Add(Core.Rail.PowerSystem.TryParse(text, out Core.Rail.PowerSystem p)
                            ? p
                            : throw c.Error($"'{field}' must be power systems such as \"25kV 50Hz\", \"15kV 16.7Hz\", \"3kV DC\" or \"750V DC\", not \"{text}\""));
                    }

                    return systems.Distinct().ToArray();
                }

                int[] ReadOtherGauges(LuaTableReader table, int[] fallback)
                {
                    if (!table.Has("other_gauges"))
                    {
                        return fallback;
                    }

                    var list = new List<int>();
                    foreach (string word in table.Strings("other_gauges"))
                    {
                        list.Add(rules.TryParseGauge(word, out int mm) ? mm : throw table.Error($"'other_gauges' must name gauges ({string.Join(", ", rules.Gauges.Select(g => g.name))}) or millimetres, not \"{word}\""));
                    }

                    return list.ToArray();
                }

                rules.SetKind(kind, new Core.Rail.RailKindRules
                {
                    GaugeMm = Gauge(c, "gauge", d.GaugeMm),
                    OtherGauges = ReadOtherGauges(c, d.OtherGauges),
                    DesignSpeed = c.Integer("design_speed", (long)Math.Round(d.DesignSpeed * 3.6f), 5, 1200) / 3.6f,
                    TrackSpacing = Metres("track_spacing", d.TrackSpacing, 10),
                    CessWidth = Metres("cess", d.CessWidth, 10),
                    MastWidth = Metres("mast_width", d.MastWidth, 5),
                    Interspace = Metres("interspace", d.Interspace, 10),
                    MaxGrade = c.Fixed("max_grade", 10_000, (long)Math.Round(d.MaxGrade * 10_000), 1, 5_000) / 10_000f,
                    AbsoluteMinRadius = Metres("min_radius", d.AbsoluteMinRadius, 20_000),
                    MaxCantMm = (int)c.Integer("max_cant", d.MaxCantMm, 0, 250),
                    MaxCantDeficiencyMm = (int)c.Integer("max_cant_deficiency", d.MaxCantDeficiencyMm, 0, 300),
                    Clearance = Metres("clearance", d.Clearance, 10),
                    OverheadClearance = Metres("overhead_clearance", d.OverheadClearance, 10),
                    ContactWireHeight = Metres("contact_wire", d.ContactWireHeight, 10),
                    OverheadSystems = Power("overhead", d.OverheadSystems),
                    ThirdRailSystems = Power("third_rail", d.ThirdRailSystems),
                    CostPerTrackMetreCents = c.Fixed("cost_per_track_metre", 100, d.CostPerTrackMetreCents, 0, MaxCents),
                    OverheadPerTrackMetreCents = c.Fixed("overhead_per_track_metre", 100, d.OverheadPerTrackMetreCents, 0, MaxCents),
                    ThirdRailPerTrackMetreCents = c.Fixed("third_rail_per_track_metre", 100, d.ThirdRailPerTrackMetreCents, 0, MaxCents),
                    UpkeepPerTrackKmCents = c.Fixed("upkeep_per_track_km", 100, d.UpkeepPerTrackKmCents, 0, MaxCents),
                    ElectrifiedUpkeepPremiumBp = (int)c.Fixed("electrified_upkeep_premium", 10_000, d.ElectrifiedUpkeepPremiumBp, 0, 100_000),
                    GlazedPremiumBp = (int)c.Fixed("glazed_premium", 10_000, d.GlazedPremiumBp, 0, 100_000),   // the glass-topped tube's extra (#1179)
                    // What the kind is (issues #420, #427): kept from the defaults unless the ruleset says otherwise.
                    Electrifications = ReadElectrifications(c, d.Electrifications),
                    PoweredGuideway = c.Bool("powered_guideway", d.PoweredGuideway),
                    LevelCrossings = c.Bool("level_crossings", d.LevelCrossings),
                    ReturnRail = c.Bool("return_rail", d.ReturnRail),   // a fourth rail on its third-rail track (#1150)
                    ThirdRailSide = ReadThirdRailSide(c, d.ThirdRailSide),   // which side of a double track its conductor rail lies (#1177)
                    ThirdRailContact = ReadThirdRailContact(c, d.ThirdRailContact),   // how the shoes touch the conductor rail (#1177)
                    Catenary = ReadCatenary(c, d.Catenary),   // the family of catenary masts (#967)
                    ThirdRailFootCrossings = c.Bool("foot_crossings", d.ThirdRailFootCrossings),   // footpaths across its third-rail track, the rail gapped (#1150)
                    MaxTracks = (int)c.Integer("max_tracks", d.MaxTracks, 1, 4),
                    AlsoRunsOn = ReadKinds(c, "also_runs_on", d.AlsoRunsOn),
                    JoinsWith = ReadKinds(c, "joins_with", d.JoinsWith),   // interchanges the rail editor allows (#433)
                    Look = d.Look,
                    Airlocks = c.Bool("airlocks", d.Airlocks),
                    AvailableYear = (int)c.Integer("available_from", d.AvailableYear, 0, 3000),
                });

                Core.Rail.Electrification[] ReadElectrifications(LuaTableReader table, Core.Rail.Electrification[] fallback)
                {
                    if (!table.Has("electrification"))
                    {
                        return fallback;
                    }

                    var list = new List<Core.Rail.Electrification>();
                    foreach (string word in table.Strings("electrification"))
                    {
                        list.Add(Core.Rail.ElectrificationExtensions.TryParse(word, out Core.Rail.Electrification e)
                            ? e
                            : throw table.Error($"'electrification' must name none, overhead or third-rail, not \"{word}\""));
                    }

                    return list.Count == 0 ? throw table.Error("'electrification' must name at least one") : list.Distinct().ToArray();
                }

                Core.Rail.ThirdRailPlacement ReadThirdRailSide(LuaTableReader table, Core.Rail.ThirdRailPlacement fallback)
                {
                    if (!table.Has("third_rail_side"))
                    {
                        return fallback;
                    }

                    string word = table.String("third_rail_side");
                    return word switch
                    {
                        "outer" => Core.Rail.ThirdRailPlacement.Outer,
                        "inner" => Core.Rail.ThirdRailPlacement.Inner,
                        "left" => Core.Rail.ThirdRailPlacement.Left,
                        "right" => Core.Rail.ThirdRailPlacement.Right,
                        "away-from-platform" => Core.Rail.ThirdRailPlacement.AwayFromPlatform,
                        _ => throw table.Error($"'third_rail_side' must be outer, inner, left, right or away-from-platform, not \"{word}\""),
                    };
                }

                Core.Rail.ThirdRailContact ReadThirdRailContact(LuaTableReader table, Core.Rail.ThirdRailContact fallback)
                {
                    if (!table.Has("third_rail_contact"))
                    {
                        return fallback;
                    }

                    string word = table.String("third_rail_contact");
                    return Core.Rail.ThirdRailLayout.TryParseContact(word, out Core.Rail.ThirdRailContact contact)
                        ? contact
                        : throw table.Error($"'third_rail_contact' must be top, side or bottom, not \"{word}\"");
                }

                Core.Rail.CatenaryFamily? ReadCatenary(LuaTableReader table, Core.Rail.CatenaryFamily? fallback)
                {
                    if (!table.Has("catenary"))
                    {
                        return fallback;
                    }

                    string word = table.String("catenary");
                    if (word == "auto") return null;
                    return Core.Rail.CatenaryFamilies.TryParse(word, out Core.Rail.CatenaryFamily family)
                        ? family
                        : throw table.Error($"'catenary' must be auto, ac-50hz, ac-16hz7, dc-3kv, dc-1500v or us-bridge, not \"{word}\"");
                }

                Core.Rail.RailKind[] ReadKinds(LuaTableReader table, string field, Core.Rail.RailKind[] fallback)
                {
                    if (!table.Has(field))
                    {
                        return fallback;
                    }

                    var list = new List<Core.Rail.RailKind>();
                    foreach (string word in table.Strings(field))
                    {
                        list.Add(kinds.TryGetValue(word, out Core.Rail.RailKind k) ? k : throw table.Error($"'{field}' must name kinds of line ({string.Join(", ", kinds.Keys)}), not \"{word}\""));
                    }

                    return list.ToArray();
                }
            }

            rules.ThirdRailMaxSpeed = t.Integer("third_rail_max_speed", (long)Math.Round(rules.ThirdRailMaxSpeed * 3.6f), 20, 400) / 3.6f;
            return rules;
        }

        static void RejectDuplicates(IEnumerable<string> ids, string what, string where)
        {
            string dup = ids.GroupBy(i => i).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (dup != null)
            {
                throw new ScriptException($"{where}: {what} '{dup}' is defined twice");
            }
        }

        // ---- hooks -----------------------------------------------------------

        /// <summary>
        /// Seats of an elected body for a municipality with
        /// <paramref name="electors"/> registered voters. Runs the body's
        /// seats function when it has one.
        /// </summary>
        public int SeatsFor(string bodyId, long electors, string municipality, in SimClock clock)
        {
            ElectedBody body = Body(bodyId) ?? throw new ArgumentException($"{FullId} has no elected body '{bodyId}'");
            if (body.SeatsFromBody != null)
            {
                return SeatsFor(body.SeatsFromBody, electors, municipality, clock) * body.SeatsMultiple;
            }

            if (body.SeatBrackets != null)
            {
                return body.SeatBrackets.First(b => electors <= b.upToElectors).seats;
            }

            if (body.SeatsFunction.Type != LuaValueType.Function)
            {
                return body.FixedSeats;
            }

            m_Sandbox.Enter(clock);
            LuaValue[] r = m_Sandbox.Call(body.SeatsFunction, $"seats of {bodyId}", (double)electors, municipality ?? string.Empty);
            if (r.Length == 0 || !r[0].TryRead(out double seats) || seats != Math.Floor(seats) || seats < 1 || seats > 1000)
            {
                throw new ScriptException($"{FullId}: seats of {bodyId} must return a whole number from 1 to 1000");
            }

            return (int)seats;
        }

        /// <summary>Shares out a body's seats from the votes per list, by the body's method, threshold and tie rule.</summary>
        public int[] AllocateSeats(string bodyId, long[] votes, int seats, uint seed)
        {
            ElectedBody body = Body(bodyId) ?? throw new ArgumentException($"{FullId} has no elected body '{bodyId}'");
            if (body.MajorityBonusBp > 0)
            {
                return Core.Politics.MajorityBonus.Allocate(votes, seats, body.MajorityBonusBp, seed,
                    (v, s) => SeatAllocation.Allocate(body.Method, v, s, body.ThresholdBp, body.TieBreak, seed));
            }

            return SeatAllocation.Allocate(body.Method, votes, seats, body.ThresholdBp, body.TieBreak, seed);
        }

        /// <summary>
        /// Tax owed, in cents, on a base amount in cents at a rate in basis
        /// points. Runs the ruleset's tax_due hook when it has one (for
        /// brackets, allowances and so on), otherwise base * rate. The hook
        /// sees euros (base / 100) and a fraction rate, plus optional
        /// <paramref name="details"/> (strings, bools or numbers, for example use = "own_home", dependents = 2);
        /// the result is rounded to whole cents and never negative.
        /// </summary>
        public long TaxDue(string taxId, long baseCents, int rateBp, in SimClock clock, IReadOnlyDictionary<string, object> details = null)
        {
            if (Tax(taxId) == null)
            {
                throw new ArgumentException($"{FullId} has no tax '{taxId}'");
            }

            if (!HasTaxHook)
            {
                return Math.Max(0, baseCents * rateBp / 10_000);
            }

            var detailTable = new LuaTable();
            if (details != null)
            {
                foreach (KeyValuePair<string, object> d in details.OrderBy(d => d.Key, StringComparer.Ordinal))
                {
                    switch (d.Value)
                    {
                        case string s: detailTable[d.Key] = s; break;
                        case bool b: detailTable[d.Key] = b; break;
                        case int i: detailTable[d.Key] = (double)i; break;
                        case long l: detailTable[d.Key] = (double)l; break;
                        case double x: detailTable[d.Key] = x; break;
                        default: throw new ArgumentException($"tax detail '{d.Key}' must be a string, bool or number");
                    }
                }
            }

            m_Sandbox.Enter(clock);
            LuaValue[] r = m_Sandbox.Call(m_TaxDue, "tax_due", taxId, baseCents / 100.0, rateBp / 10_000.0, detailTable);
            if (r.Length == 0 || !r[0].TryRead(out double owed) || double.IsNaN(owed) || double.IsInfinity(owed))
            {
                throw new ScriptException($"{FullId}: tax_due must return a number");
            }

            return Math.Max(0, ScriptValues.ToFixed(owed, 100));
        }

        /// <summary>Runs the calendar hooks that apply this tick. Called by <see cref="RulesetHookSystem"/>.</summary>
        public void RunCalendarHooks(in SimClock clock) => m_Hooks.Run(m_Sandbox, clock);

        /// <summary>For tests and tools: where this ruleset's game.command and print go.</summary>
        public LuaSandbox Sandbox => m_Sandbox;

        public void Dispose() => m_Sandbox.Dispose();

        public override string ToString() => FullId;
    }

    /// <summary>on_new_day, on_new_month and on_new_year hooks of a ruleset or scenario.</summary>
    internal sealed class CalendarHooks
    {
        readonly LuaValue m_Day;
        readonly LuaValue m_Month;
        readonly LuaValue m_Year;

        public CalendarHooks(LuaTableReader reader)
        {
            m_Day = reader.Function("on_new_day");
            m_Month = reader.Function("on_new_month");
            m_Year = reader.Function("on_new_year");
        }

        static bool Has(LuaValue f) => f.Type == LuaValueType.Function;

        public void Run(LuaSandbox sandbox, in SimClock clock)
        {
            if (!clock.StartedNewDay || (!Has(m_Day) && !Has(m_Month) && !Has(m_Year)))
            {
                return;
            }

            sandbox.Enter(clock);
            Core.Calendar.CalendarDate d = clock.Date;
            var date = new LuaTable();
            date["year"] = (double)d.Year;
            date["month"] = (double)d.Month;
            date["day"] = (double)d.Day;
            // The one place a ruleset or scenario may act (#509); only the chosen ones' hooks run.
            using IDisposable open = sandbox.OpenCommands();
            // A hook's error does not keep the later ones from running on the same day (#592);
            // the errors are reported together once all have run. A stop for time or memory still ends the day at once.
            List<string> errors = null;
            Call(sandbox, Has(m_Day) ? m_Day : LuaValue.Nil, "on_new_day", date, ref errors);
            Call(sandbox, clock.StartedNewMonth && Has(m_Month) ? m_Month : LuaValue.Nil, "on_new_month", date, ref errors);
            Call(sandbox, clock.StartedNewYear && Has(m_Year) ? m_Year : LuaValue.Nil, "on_new_year", date, ref errors);
            if (errors != null)
            {
                throw new ScriptException(string.Join("; ", errors));
            }
        }

        static void Call(LuaSandbox sandbox, LuaValue hook, string name, LuaTable date, ref List<string> errors)
        {
            if (!Has(hook))
            {
                return;
            }

            try
            {
                sandbox.Call(hook, name, date);
            }
            catch (ScriptException e) when (!e.OverBudget)
            {
                (errors ??= new List<string>()).Add(e.Message);
            }
        }
    }
}
