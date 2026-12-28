using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>A concession contract in force, on the <see cref="UtilityNetworks"/> singleton; one per layer, in layer order.</summary>
    [InternalBufferCapacity(0)]
    public struct ConcessionContractElement : IBufferElementData
    {
        public ConcessionContract Contract;
    }

    /// <summary>
    /// The concession contracts of the game (issue #243), kept on the
    /// <see cref="UtilityNetworks"/> singleton: signed when a layer is handed
    /// to a concessionaire, ended when the city takes it back or the term
    /// runs out unrenewed. See <see cref="UtilityConcessions"/> for the terms.
    /// </summary>
    public static class ConcessionContracts
    {
        /// <summary>The contract for a whole layer, if one is in force (not a project of it).</summary>
        public static bool TryGet(EntityManager em, UtilityLayer layer, out ConcessionContract contract) => TryGet(em, layer, 0, out contract);

        /// <summary>The project contract for a facility (its persistent id), if one is in force.</summary>
        public static bool TryGetProject(EntityManager em, ulong facility, out ConcessionContract contract)
        {
            contract = default;
            if (facility == 0) return false;
            foreach (ConcessionContract c in All(em))
            {
                if (c.Facility == facility)
                {
                    contract = c;
                    return true;
                }
            }

            return false;
        }

        /// <summary>The contract for a layer (<paramref name="facility"/> 0) or for one facility of it, if one is in force.</summary>
        public static bool TryGet(EntityManager em, UtilityLayer layer, ulong facility, out ConcessionContract contract)
        {
            contract = default;
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            if (!em.HasBuffer<ConcessionContractElement>(e)) return false;
            DynamicBuffer<ConcessionContractElement> all = em.GetBuffer<ConcessionContractElement>(e, true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Contract.Layer == layer && all[i].Contract.Facility == facility)
                {
                    contract = all[i].Contract;
                    return true;
                }
            }

            return false;
        }

        /// <summary>The persistent ids of the facilities under a project concession: their upkeep and staff are the concessionaire's.</summary>
        public static HashSet<ulong> ProjectFacilities(EntityManager em)
        {
            var ids = new HashSet<ulong>();
            foreach (ConcessionContract c in All(em))
            {
                if (c.IsProject) ids.Add(c.Facility);
            }

            return ids;
        }

        /// <summary>Every contract in force, in layer order (a layer's own first, then its projects by facility).</summary>
        public static List<ConcessionContract> All(EntityManager em)
        {
            var list = new List<ConcessionContract>();
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            if (!em.HasBuffer<ConcessionContractElement>(e)) return list;
            foreach (ConcessionContractElement c in em.GetBuffer<ConcessionContractElement>(e, true)) list.Add(c.Contract);
            return list;
        }

        /// <summary>Puts a contract in force, replacing the one for its layer (or, for a project, its facility).</summary>
        public static void Set(EntityManager em, in ConcessionContract contract)
        {
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            DynamicBuffer<ConcessionContractElement> all = em.HasBuffer<ConcessionContractElement>(e)
                ? em.GetBuffer<ConcessionContractElement>(e)
                : em.AddBuffer<ConcessionContractElement>(e);
            int at = 0;
            for (; at < all.Length; at++)
            {
                ConcessionContract here = all[at].Contract;
                if (here.SameAs(contract))
                {
                    all[at] = new ConcessionContractElement { Contract = contract };
                    return;
                }

                if (here.Layer > contract.Layer || (here.Layer == contract.Layer && here.Facility > contract.Facility)) break;
            }

            all.Insert(at, new ConcessionContractElement { Contract = contract });
        }

        /// <summary>Signs a contract for a layer under the current rules' terms, dated <paramref name="nowMs"/>.</summary>
        public static ConcessionContract Sign(EntityManager em, UtilityLayer layer, long nowMs)
        {
            UtilityRules rules = UtilityRules.Current;
            // A company that failed before pays less rent for the network it takes on (issue #1786).
            int price = CompanyAccounts.Current.PriceBp(Economy.CompanyBooks.OfLayer(layer)?.Id);
            ConcessionContract c = UtilityConcessions.Sign(layer, rules.Concessions, nowMs, (int)(rules.ConcessionRentFor(layer) * 10_000L / price));
            Set(em, c);
            return c;
        }

        /// <summary>
        /// A project contract (M13 decision 6) for facility <paramref name="facility"/> (a
        /// persistent id), which the concessionaire built for <paramref name="builtCents"/>, under
        /// the current rules' terms, dated <paramref name="nowMs"/>.
        /// </summary>
        public static ConcessionContract SignProject(EntityManager em, UtilityLayer layer, ulong facility, long builtCents, long nowMs)
        {
            ConcessionContract c = UtilityConcessions.SignProject(layer, facility, builtCents, UtilityRules.Current.Concessions, nowMs);
            Set(em, c);
            return c;
        }

        /// <summary>
        /// A project contract on the terms of the concessionaire's <paramref name="bid"/> the mayor took (M13 wave 2). While a
        /// person plays the utility company only its own bid is its (issue #1412), and none while it is out of business; while nobody does, every bidder's is, as before.
        /// </summary>
        public static ConcessionContract SignProject(EntityManager em, UtilityLayer layer, ulong facility, long builtCents, in ConcessionBid bid, long nowMs)
        {
            ConcessionContract c = UtilityConcessions.SignProject(layer, facility, builtCents, bid, UtilityRules.Current.Concessions, nowMs);
            OrganisationDefinition company = Economy.CompanyBooks.OfLayer(layer);
            c.Outside = bid.Bidder != ConcessionBids.CompanyBidder && (Economy.CompanyBooks.IsPlayed(company) || Economy.CompanyBooks.IsOut(company));
            Set(em, c);
            return c;
        }

        /// <summary>The world's seed, from the clock (0 without one): what the concessionaires' offers are drawn from.</summary>
        public static uint WorldSeed(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().WorldSeed : 0u;
        }

        /// <summary>
        /// The offers concessionaires make to build a facility of <paramref name="type"/> at <paramref name="position"/> as a
        /// project (M13 wave 2; <see cref="ConcessionBids.Offers"/>): the same on every machine of a game, for the interface to
        /// show and for the command to check the mayor's pick against.
        /// </summary>
        public static List<ConcessionBid> Offers(EntityManager em, string type, float3 position)
        {
            List<ConcessionBid> offers = ConcessionBids.Offers(UtilityRules.Current.Concessions,
                ConcessionBids.Seed(WorldSeed(em), type, (long)math.floor(position.x), (long)math.floor(position.z)));
            if (CompanyBid(type) is ConcessionBid own) offers.Add(own);
            return offers;
        }

        /// <summary>
        /// The played utility company's own bid for a facility of <paramref name="type"/> (issue #1412): on the terms its player
        /// set for the layer, while its cash pays for building it; null otherwise.
        /// </summary>
        static ConcessionBid? CompanyBid(string type)
        {
            FacilityType facility = UtilityCatalog.Facility(type);
            if (facility == null) return null;
            OrganisationDefinition company = Economy.CompanyBooks.OfLayer(facility.Layer);
            if (!Economy.CompanyBooks.IsPlayed(company) || Economy.CompanyBooks.IsOut(company) || !Economy.CompanyBooks.CanAfford(company, facility.CostCents)) return null;
            return CompanyTerms.Current.BidOn(DataTable.SnakeCase(facility.Layer.ToString())) is ProjectBidTerms bid
                ? new ConcessionBid(ConcessionBids.CompanyBidder, bid.TermYears, (int)((long)bid.MarginBp * CompanyAccounts.Current.PriceBp(company.Id) / 10_000))
                : (ConcessionBid?)null;
        }

        /// <summary>
        /// Why the utility company cannot build a facility of <paramref name="type"/> on its bid that was put to the vote
        /// (issue #1792), or null (English, marked). The bid holds as it was approved, whatever the company offers now;
        /// it falls only with the company: nobody plays it, it failed, or its cash no longer pays for the works.
        /// </summary>
        public static string ApprovedBidRefusal(FacilityType type)
        {
            OrganisationDefinition company = Economy.CompanyBooks.OfLayer(type.Layer);
            if (!Economy.CompanyBooks.IsPlayed(company)) return Translations.Mark("The company that made this offer is no longer in business here.");
            return Economy.CompanyBooks.OutRefusal(company)
                ?? (Economy.CompanyBooks.CanAfford(company, type.CostCents) ? null : Translations.Mark("The company that made this offer can no longer pay for it."));
        }

        /// <summary>Books what the city paid to end a contract early to the company that held it (issue #1412); nothing when it was another firm's.</summary>
        public static void PayCompany(EntityManager em, in ConcessionContract contract, long cents)
        {
            if (!contract.Outside) Economy.CompanyBooks.Book(Economy.CompanyBooks.OfLayer(contract.Layer), Economy.CompanyBooks.Month(em), CompanyMoney.Contract, cents);
        }

        /// <summary>
        /// What removing the facility at a point costs to buy its project concession back first (M13 wave 2): what
        /// the fees have not yet paid back and the terms' compensation on it; 0 when no project concession is
        /// there, without a clock, or in the scenario editor; <paramref name="contract"/> is the project's contract, if any.
        /// </summary>
        public static long BuyOutBeforeRemoval(EntityManager em, float3 point, float radius, bool editor, out ConcessionContract contract)
        {
            contract = default;
            Entity e = UtilityEditor.FindFacility(em, point, radius);
            if (e == Entity.Null || !em.HasComponent<PersistentId>(e)) return 0;
            if (!TryGetProject(em, em.GetComponentData<PersistentId>(e).Value, out contract)) return 0;
            long? now = Now(em);
            return editor || !now.HasValue ? 0 : UtilityConcessions.Compensation(contract, now.Value);
        }

        /// <summary>Ends the contract for a whole layer, if any (its projects stay).</summary>
        public static void End(EntityManager em, UtilityLayer layer) => End(em, layer, 0);

        /// <summary>Ends the contract for a layer (<paramref name="facility"/> 0) or for one facility of it, if any.</summary>
        public static void End(EntityManager em, UtilityLayer layer, ulong facility)
        {
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            if (!em.HasBuffer<ConcessionContractElement>(e)) return;
            DynamicBuffer<ConcessionContractElement> all = em.GetBuffer<ConcessionContractElement>(e);
            for (int i = all.Length - 1; i >= 0; i--)
            {
                if (all[i].Contract.Layer == layer && all[i].Contract.Facility == facility) all.RemoveAt(i);
            }
        }

        /// <summary>The facility a project contract is for (its persistent id), or <see cref="Entity.Null"/> when it is gone.</summary>
        public static Entity FacilityOf(EntityManager em, ulong facility)
        {
            if (facility == 0) return Entity.Null;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (ids[i].Value == facility) return entities[i];
            }

            return Entity.Null;
        }

        /// <summary>What the city owes to take a whole layer back now (0 without a contract, or with one in default).</summary>
        public static long CompensationDue(EntityManager em, UtilityLayer layer, long nowMs) =>
            TryGet(em, layer, out ConcessionContract c) ? UtilityConcessions.Compensation(c, nowMs) : 0;

        /// <summary>Calendar time now, or null without a clock (tests, the menu).</summary>
        public static long? Now(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : (long?)null;
        }
    }

    /// <summary>
    /// Runs the concession contracts (issue #243). Each layer a concessionaire
    /// runs has a contract (one is signed for a layer handed over without one:
    /// an old save, a ruleset's default). When a month is over, each contract
    /// is settled: the concessionaire pays the city its rent, a share of what
    /// it billed its customers that month ("concession:rent"), and a penalty
    /// when fewer of its connected customers are served than the contract asks
    /// ("concession:penalties"); billing is the month of what buildings used at
    /// the last solve, at the ruleset's tariffs, as <see cref="UtilityBilling"/>
    /// bills them. At the end of its term a contract is renewed if the mayor
    /// chose to, or the layer returns to the municipality. A project concession
    /// (M13 decision 6) is paid its fee ("concession:fees"), and its facility is
    /// the city's at the end. A year before a contract ends unrenewed, and when
    /// it ends, the timeline says so. Nothing is booked in the scenario editor.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(UtilityCostSystem))]
    public sealed partial class UtilityConcessionSystem : SystemBase
    {
        public const string RentLine = "concession:rent";
        public const string PenaltyLine = "concession:penalties";
        public const string CompensationLine = "concession:compensation";

        /// <summary>What the city pays for its project concessions each month (M13 decision 6).</summary>
        public const string FeeLine = "concession:fees";

        /// <summary>Changes when a contract is signed, settled, renewed or ends, for panels.</summary>
        public static uint Revision { get; private set; }

        EntityQuery m_Clock;
        EntityQuery m_Networks;

        protected override void OnCreate()
        {
            m_Clock = GetEntityQuery(ComponentType.ReadOnly<SimClock>());
            m_Networks = GetEntityQuery(ComponentType.ReadOnly<UtilityNetworks>());
        }

        protected override void OnUpdate()
        {
            if (m_Clock.CalculateEntityCount() != 1 || m_Networks.CalculateEntityCount() != 1) return;
            Step(EntityManager, m_Clock.GetSingleton<SimClock>().CalendarMs);
        }

        /// <summary>
        /// Signs missing contracts, drops stale ones and settles every contract whose month is over:
        /// a layer's rent and penalties, a project's fee (M13 decision 6); a project whose facility
        /// is gone ends then.
        /// </summary>
        public static void Step(EntityManager em, long nowMs)
        {
            UtilityRules rules = UtilityRules.Current;
            UtilityNetworks networks = UtilityEditor.GetNetworks(em);

            // Contracts follow who runs each layer.
            List<ConcessionContract> due = ConcessionContracts.All(em);
            uint signedBits = 0;
            foreach (ConcessionContract c in due)
            {
                if (!c.IsProject) signedBits |= 1u << (int)c.Layer;
            }

            uint concededBits = 0;
            foreach (UtilityLayerRule rule in rules.Layers)
            {
                if (rule.Owner == UtilityOwner.Municipal && networks.Operator(rule.Layer, rules) == UtilityOperator.Concession) concededBits |= 1u << (int)rule.Layer;
            }

            if (concededBits != signedBits)
            {
                foreach (UtilityLayerRule rule in rules.Layers)
                {
                    uint bit = 1u << (int)rule.Layer;
                    if ((concededBits & bit) != 0 && (signedBits & bit) == 0) ConcessionContracts.Sign(em, rule.Layer, nowMs);
                    else if ((concededBits & bit) == 0 && (signedBits & bit) != 0) ConcessionContracts.End(em, rule.Layer);
                }

                Revision++;
                due = ConcessionContracts.All(em);
            }

            due.RemoveAll(c => !UtilityConcessions.Due(c, nowMs));
            if (due.Count == 0) return;

            Dictionary<UtilityLayer, Tally> tallies = Count(em, rules, networks);
            MunicipalBudget budget = GameSession.IsScenarioEditor ? null : EconomySession.Current?.Budget;
            foreach (ConcessionContract before in due)
            {
                ConcessionContract c = before;
                if (c.IsProject && ConcessionContracts.FacilityOf(em, c.Facility) == Entity.Null)
                {
                    // The project's facility is gone (pulled down, washed away): nothing left to pay for.
                    ConcessionContracts.End(em, c.Layer, c.Facility);
                    continue;
                }

                // Nobody plays its company any more: it runs the network as it needs, and leaves renewal to the town (issue #1412).
                Core.Politics.OrganisationDefinition company = c.Outside ? null : Economy.CompanyBooks.OfLayer(c.Layer);
                if (!Economy.CompanyBooks.IsPlayed(company))
                {
                    c.Upkeep = ConcessionUpkeep.Standard;
                    c.Stance = ConcessionStance.Open;
                }

                tallies.TryGetValue(c.Layer, out Tally t);
                ConcessionMonth month = UtilityConcessions.Settle(ref c, t.BillingCents, UtilityConcessions.ServedBp(t.Served, t.Customers), nowMs);
                if (budget != null)
                {
                    budget.Receive(RentLine, month.RentCents);
                    budget.Receive(PenaltyLine, month.PenaltyCents);
                    budget.Pay(FeeLine, month.FeeCents);
                }

                // The concessionaire's side, in its company's own books (issue #1411): its bills, the rent and penalties it paid, a project's fee.
                if (company != null)
                {
                    int booked = Economy.CompanyBooks.MonthOf(nowMs);
                    Economy.CompanyBooks.Book(company, booked, Core.Politics.CompanyMoney.Billing, month.BillingCents);
                    Economy.CompanyBooks.Book(company, booked, Core.Politics.CompanyMoney.Rent, month.RentCents + month.PenaltyCents);
                    Economy.CompanyBooks.Book(company, booked, Core.Politics.CompanyMoney.Contract, month.FeeCents);
                    // What the facility it built costs to run, for the months the fee is for (issue #1412).
                    if (c.IsProject) Economy.CompanyBooks.Book(company, booked, Core.Politics.CompanyMoney.Upkeep, month.Months * ProjectCostCents(em, c.Facility));
                }

                if (month.Expired)
                {
                    ConcessionContracts.End(em, c.Layer, c.Facility);
                    if (!c.IsProject) UtilityEditor.SetOperator(em, c.Layer, UtilityOperator.Direct);
                }
                else
                {
                    ConcessionContracts.Set(em, c);
                }

                if (!GameSession.IsScenarioEditor) Tell(em, c, month, nowMs);
            }

            Revision++;
        }

        /// <summary>What a project's facility costs its concessionaire a month (<see cref="UtilityCosts.ProjectMonthCents"/>), cents.</summary>
        public static long ProjectCostCents(EntityManager em, ulong facility)
        {
            Entity e = ConcessionContracts.FacilityOf(em, facility);
            if (e == Entity.Null) return 0;
            return UtilityCosts.ProjectMonthCents(UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(e).Type.ToString()),
                em.HasComponent<SolarSite>(e) ? em.GetComponentData<SolarSite>(e).BuiltCents : 0);
        }

        /// <summary>The notices of a month settled: a year before a contract ends unrenewed, and when it ends (M13 decision 6).</summary>
        static void Tell(EntityManager em, in ConcessionContract c, in ConcessionMonth month, long nowMs)
        {
            if (!month.YearLeft && !month.Expired && !month.Renewed) return;
            var what = new LocalText(UtilityConcessions.LayerName(c.Layer)); // i18n-ignore: marked in LayerName
            float3? where = null;
            Entity facility = ConcessionContracts.FacilityOf(em, c.Facility);
            if (facility != Entity.Null)
            {
                FacilityType type = UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString());
                if (type != null) what = type.TitleText;
                where = em.GetComponentData<UtilityFacility>(facility).Position;
            }

            LocalText title = month.Expired
                ? c.IsProject
                    // TRANSLATORS: A text in the utility concession system. {0} is a value
                    ? new LocalText("The concession for {0} has ended: it is the city's now.", what)
                    // TRANSLATORS: A text in the utility concession system. {0} is a value
                    : new LocalText("The concession for {0} has ended: the city runs it again.", what)
                : month.Renewed
                    // TRANSLATORS: A text in the utility concession system. {0} is a value
                    ? new LocalText("The concession for {0} was renewed.", what)
                    : c.IsProject
                        // TRANSLATORS: A text in the utility concession system. {0} is a value
                        ? new LocalText("The concession for {0} ends in a year: then it is the city's.", what)
                        // TRANSLATORS: A text in the utility concession system. {0} is a value
                        : new LocalText("The concession for {0} ends in a year: renew it, or the city takes it back.", what);
            NotificationFeed.Post(nowMs, NotificationArea.Utilities, month.YearLeft ? Importance.Notable : Importance.Info, title, location: where, source: "concessions");
        }

        struct Tally
        {
            public long BillingCents;
            public long Customers;
            public long Served;
        }

        /// <summary>A month of each layer's billing and its customers served now.</summary>
        static Dictionary<UtilityLayer, Tally> Count(EntityManager em, UtilityRules rules, UtilityNetworks networks)
        {
            var tallies = new Dictionary<UtilityLayer, Tally>();
            RoadCostRules tariffs = RoadCostRules.Current;
            UtilityOperator OperatorOf(UtilityLayer layer) => networks.Operator(layer, rules);

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityConsumer>(), ComponentType.ReadOnly<UtilityService>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityConsumer> consumers = query.ToComponentDataArray<UtilityConsumer>(Allocator.Temp);
            using NativeArray<UtilityService> services = query.ToComponentDataArray<UtilityService>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                UtilityService s = services[i];
                foreach (UtilityLayerRule rule in rules.Layers)
                {
                    if (!Served(rule.Layer, s, out bool served)) continue;
                    tallies.TryGetValue(rule.Layer, out Tally t);
                    t.Customers++;
                    if (served) t.Served++;
                    tallies[rule.Layer] = t;
                }

                // Billed as UtilityBilling bills: each home of a block its share, firms their premises.
                UtilityBill bill;
                long times = 1;
                if (consumers[i].Category == ConsumerCategory.Residential)
                {
                    UtilityMeter each = UtilityTariffs.TypicalHome(new[] { (s.Meter, consumers[i].Units) }, out long homes);
                    bill = UtilityTariffs.Bill(each, tariffs, rules, OperatorOf);
                    times = homes;
                }
                else if (em.HasComponent<FirmSiteSlot>(entities[i]))
                {
                    bill = UtilityTariffs.Bill(s.Meter, tariffs, rules, OperatorOf);
                }
                else
                {
                    continue;
                }

                foreach (UtilityBillLine line in UtilityTariffs.Lines)
                {
                    UtilityLayer layer = UtilityTariffs.LayerOf(line);
                    tallies.TryGetValue(layer, out Tally t);
                    t.BillingCents += bill[line] * times;
                    tallies[layer] = t;
                }
            }

            return tallies;
        }

        /// <summary>Whether a building is a customer of a layer's network (connected to it), and whether it is served now.</summary>
        static bool Served(UtilityLayer layer, in UtilityService s, out bool served)
        {
            switch (layer)
            {
                case UtilityLayer.PowerGeneration:
                case UtilityLayer.PowerTransmission:
                case UtilityLayer.PowerHighVoltage:
                case UtilityLayer.PowerMediumVoltage:
                case UtilityLayer.PowerLowVoltage:
                    served = s.Power == PowerService.On;
                    return s.Power != PowerService.NotConnected;
                case UtilityLayer.WaterSources:
                case UtilityLayer.WaterBulk:
                case UtilityLayer.WaterDistribution:
                    served = s.Water == WaterService.Ok;
                    return s.Water != WaterService.NotConnected;
                case UtilityLayer.SewageCollection:
                case UtilityLayer.SewageTreatment:
                    served = s.Sewage == DrainService.Ok;
                    return s.Sewage != DrainService.NotConnected;
                case UtilityLayer.StormDrainage:
                    served = s.Storm == DrainService.Ok;
                    return s.Storm != DrainService.NotConnected;
                case UtilityLayer.GasTransmission:
                case UtilityLayer.GasDistribution:
                    served = s.Gas == PowerService.On;
                    return s.Gas != PowerService.NotConnected;
                case UtilityLayer.HeatingProduction:
                case UtilityLayer.HeatingDistribution:
                    served = s.Heat == PowerService.On;
                    return s.Heat != PowerService.NotConnected;
                default:
                    // Telecommunications: a line, and as fast as people expect.
                    served = !s.BroadbandShort;
                    return s.Data != TelecomTechnology.None;
            }
        }
    }

    /// <summary>
    /// The concession contracts in force (issue #243), in layer order: each
    /// one's layer, months signed, ending and next to settle, terms, renewals,
    /// months below the standard, last month's billing and service, and the
    /// rent and penalties paid. Version 2 (M13 decision 6): the project's
    /// facility (0 for a whole layer), what it cost to build, its monthly fee
    /// and the fees paid, and whether the terms allow renewal; a version 1
    /// contract renews as it did (its terms allowed it and it was set to).
    /// Version 3 (M13 wave 2): the concessionaire whose bid a project took;
    /// an older project's is none named. Version 4 (issue #1412): how the
    /// network is kept up, its condition, what the company says about another
    /// term, and whether a project is another firm's; older contracts are kept
    /// up as they need, in good condition, and the company's.
    /// After <c>utilities.networks</c>, whose singleton holds them. A save
    /// without it signs a contract, dated the month it opens in, for each layer
    /// already under a concession.
    /// </summary>
    [SaveSection]
    public sealed class UtilityConcessionSaveSection : SaveSection
    {
        public override string Id => "utilities.concessions";
        public override int Version => 4;

        /// <summary>After the networks (150) and solar plants (151).</summary>
        public override int Order => 153;

        public override void Write(SaveWriter w)
        {
            List<ConcessionContract> all = ConcessionContracts.All(w.EntityManager);
            w.Out.Write(all.Count);
            foreach (ConcessionContract c in all)
            {
                w.Out.Write((byte)c.Layer);
                w.Out.Write(c.SignedMonth);
                w.Out.Write(c.EndsMonth);
                w.Out.Write(c.NextMonth);
                w.Out.Write(c.TermYears);
                w.Out.Write(c.RentBp);
                w.Out.Write(c.ServiceTargetBp);
                w.Out.Write(c.PenaltyBp);
                w.Out.Write(c.CompensationBp);
                w.Out.Write(c.DefaultMonths);
                w.Out.Write(c.Renew);
                w.Out.Write(c.Renewals);
                w.Out.Write(c.BreachMonths);
                w.Out.Write(c.LastBillingCents);
                w.Out.Write(c.LastServedBp);
                w.Out.Write(c.RentPaidCents);
                w.Out.Write(c.PenaltiesPaidCents);
                w.Out.Write(c.Facility);       // version 2 (M13 decision 6)
                w.Out.Write(c.BuiltCents);
                w.Out.Write(c.FeeCents);
                w.Out.Write(c.FeesPaidCents);
                w.Out.Write(c.RenewAllowed);
                w.Out.Write(c.Bidder);         // version 3 (M13 wave 2)
                w.Out.Write((byte)c.Upkeep);   // version 4 (issue #1412)
                w.Out.Write(c.ConditionBp);
                w.Out.Write((byte)c.Stance);
                w.Out.Write(c.Outside);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            if (em.HasBuffer<ConcessionContractElement>(e)) em.GetBuffer<ConcessionContractElement>(e).Clear();
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var c = new ConcessionContract
                {
                    Layer = (UtilityLayer)r.In.ReadByte(),
                    SignedMonth = r.In.ReadInt64(),
                    EndsMonth = r.In.ReadInt64(),
                    NextMonth = r.In.ReadInt64(),
                    TermYears = r.In.ReadInt32(),
                    RentBp = r.In.ReadInt32(),
                    ServiceTargetBp = r.In.ReadInt32(),
                    PenaltyBp = r.In.ReadInt32(),
                    CompensationBp = r.In.ReadInt32(),
                    DefaultMonths = r.In.ReadInt32(),
                    Renew = r.In.ReadBoolean(),
                    Renewals = r.In.ReadInt32(),
                    BreachMonths = r.In.ReadInt32(),
                    LastBillingCents = r.In.ReadInt64(),
                    LastServedBp = r.In.ReadInt32(),
                    RentPaidCents = r.In.ReadInt64(),
                    PenaltiesPaidCents = r.In.ReadInt64(),
                };

                if (r.Version >= 2)
                {
                    c.Facility = r.In.ReadUInt64();
                    c.BuiltCents = r.In.ReadInt64();
                    c.FeeCents = r.In.ReadInt64();
                    c.FeesPaidCents = r.In.ReadInt64();
                    c.RenewAllowed = r.In.ReadBoolean();
                    if (r.Version >= 3) c.Bidder = r.In.ReadInt32();
                }
                else
                {
                    c.RenewAllowed = c.Renew;   // before the mayor chose, a contract renewed when its terms said so
                }

                c.ConditionBp = 10_000;
                if (r.Version >= 4)
                {
                    c.Upkeep = (ConcessionUpkeep)r.In.ReadByte();
                    c.ConditionBp = System.Math.Max(0, System.Math.Min(10_000, r.In.ReadInt32()));
                    c.Stance = (ConcessionStance)r.In.ReadByte();
                    c.Outside = r.In.ReadBoolean();
                }

                ConcessionContracts.Set(em, c);
            }
        }

        public override void ReadMissing(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            if (em.HasBuffer<ConcessionContractElement>(e)) em.GetBuffer<ConcessionContractElement>(e).Clear();
        }
    }
}
