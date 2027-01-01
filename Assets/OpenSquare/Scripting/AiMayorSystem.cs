using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The AI mayor acts on its agenda (issue #317, docs/POLITICS.md "The AI
    /// mayor"). While the player is in opposition, on the second day of each
    /// month (a day after the month's service assignment) it builds at most
    /// one thing <see cref="PoliticsWorld.MayorAgenda"/> asks for, as
    /// <see cref="MayorPlanner"/> ranks it: social housing it promised, or a
    /// public service building where homes go unserved (promised parks and
    /// schools first, then what its party line weighs). It issues the same
    /// commands the player would, as <see cref="GovernanceActors.Ai"/>, so the
    /// head office's permissions, the money and the site rules apply; a
    /// building of the same category put up in the last month holds it back.
    /// Everything it reads is saved simulation state, so it keeps no state of
    /// its own and replays and loads decide the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(GovernanceSystem))]
    public partial class AiMayorSystem : SystemBase
    {
        /// <summary>The day of the month the AI mayor builds.</summary>
        public const int BuildDayOfMonth = 2;

        /// <summary>A category the city built for this recently waits for the next assignment.</summary>
        public const int RecentBuildDays = 30;

        /// <summary>At most this many needs are tried in a month before giving up.</summary>
        public const int NeedsTried = 3;

        // Commands sent and not yet heard back from: only for the timeline, so not saved.
        readonly List<(ISimCommand command, string what)> m_Sent = new List<(ISimCommand, string)>();

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            ReportSent(clock.CalendarMs);
            if (!clock.StartedNewDay || GameSession.IsScenarioEditor)
            {
                return;
            }

            PoliticsWorld politics = PoliticsSession.Current;
            if (politics == null || !politics.Started || politics.MayorParty == null)
            {
                return;
            }

            // A mayor who dropped out of a live game (issue #376): the AI mayor governs for them by their party's line,
            // and decides what is the mayor's to decide before it lapses.
            bool covering = politics.PlayerIsMayor && GovernanceSession.Current != null && GovernanceSession.Current.HeadCovered;
            if (covering)
            {
                foreach (Proposal p in AiCover.DecisionsDue(politics))
                {
                    CommandQueue.Enqueue(new DecideProposalCommand(p.Id, AiCover.Approves(politics, p)), GovernanceActors.Ai);
                }
            }

            if (clock.Date.Day != BuildDayOfMonth)
            {
                return;
            }

            if (politics.PlayerIsMayor && !covering)
            {
                // A coalition partner runs the services by its own line (issue #1790): it builds once a quarter.
                CoalitionPartner partner = clock.Date.Month % 3 == 1 ? politics.RunnerOf(PartnerDepartment.Services) : null;
                if (partner != null) Act(EntityManager, politics, (int)clock.DayNumber, politics.AgendaOf(politics.Parties[partner.PartyId]), politics.Parties[partner.PartyId]);
                return;
            }

            Act(EntityManager, politics, (int)clock.DayNumber, covering ? AiCover.Agenda(politics) : politics.MayorAgenda);
        }

        /// <summary>The month's one act by an agenda. <paramref name="partner"/>: the coalition partner who runs the services, and builds nothing else; null for the mayor.</summary>
        void Act(EntityManager em, PoliticsWorld politics, int today, IReadOnlyList<string> agenda, Party partner = null)
        {
            Ideology stance = MayorPlanner.StanceOf(agenda);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            long money = budget?.BalanceCents ?? long.MaxValue;
            bool unlimited = budget == null || budget.UnlimitedMoney;
            List<ServiceSite> sites = ServiceMonthSystem.Sites(em);

            List<string> promised = MayorPlanner.PromisedBuilds(agenda);
            if (partner == null && promised.Contains(MayorPlanner.SocialHousing) && TrySocialHousing(em, sites, stance, money, unlimited))
            {
                return;
            }

            // Promised roads and lines (issue #579): one thing a month, as for the rest.
            if (partner == null && ((promised.Contains(PromiseTags.Road) && TryRoad(em)) || (promised.Contains(PromiseTags.Transit) && TryTransit(em, politics))))
            {
                return;
            }

            ServiceRegistry registry = ServiceRegistry.Current;
            ServiceCoverageMap coverage = ServiceBuildings.Coverage(em);
            List<ServiceBuilding> buildings = ServiceBuildings.All(em);
            var recent = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (ServiceBuilding b in buildings)
            {
                if (today - b.BuiltDay < RecentBuildDays && registry.Find(b.TypeKey) is ServiceType t) recent.Add(t.CategoryId);
            }

            // A building already put to politics waits for its vote.
            foreach (Proposal p in politics.Proposals)
            {
                if (p.IsOpen && p.Payload is PlaceServiceBuildingCommand pending && (registry.Find(pending.Service) ?? registry.ForAsset(pending.Service)) is ServiceType t)
                {
                    recent.Add(t.CategoryId);
                }
            }

            List<MayorNeed> needs = MayorPlanner.Needs(registry, sites, (s, category) => coverage.ServedBy(s.X, s.Z, category) != 0, agenda,
                t => !recent.Contains(t.CategoryId) && Buildable(em, t));
            for (int n = 0; n < needs.Count && n < NeedsTried; n++)
            {
                if (TryBuild(em, politics, registry, coverage, sites, needs[n], stance, money, unlimited, partner))
                {
                    return;
                }
            }

            // Nothing of its own to build: it asks the state for what the state runs and homes lack (issue #579).
            if (partner == null) TryLobbyForStateService(em, politics, today);
        }

        bool TryBuild(EntityManager em, PoliticsWorld politics, ServiceRegistry registry, ServiceCoverageMap coverage, List<ServiceSite> sites,
            MayorNeed need, Ideology stance, long money, bool unlimited, Party partner)
        {
            var types = new List<ServiceType>();
            foreach (ServiceType t in registry.TypesOf(need.CategoryId))
            {
                if (Buildable(em, t)) types.Add(t);
            }

            // Region first (#962): where the game's regions have a type of their own (a kōban), the mayor builds that.
            Core.Regions.ServiceRegions.Filter(types, true);
            if (types.Count == 0) return false;
            ServiceType probe = types[0];
            float radius = probe.RangeMetres * 0.5f;
            if (!MayorPlanner.TryPickCentre(sites, s => coverage.ServedBy(s.X, s.Z, need.CategoryId) == 0, probe.Demand, radius, out float cx, out float cz, out int reached))
            {
                return false;
            }

            ServiceType type = MayorPlanner.PickType(types, reached, t => ServiceOwnership.CityCost(t.CategoryId, t.BuildCostCents), money, stance, unlimited);
            if (type == null) return false;
            CatalogAsset asset = ServiceSiteCheck.AssetOf(type);
            string service = ServiceSiteCheck.NameOf(type, asset);
            // Where the command itself lets it stand (#1868), on a road, or he would choose the same spot again each month;
            // the lines in the way of its basements are part of the price (#1688).
            foreach (ServiceSpot spot in ServiceSiteCheck.Free(em, asset, new float2(cx, cz)))
            {
                long lines = PlaceServiceBuildingCommand.LineCost(type, spot.Below);
                long cost = ServiceOwnership.CityCost(type.CategoryId, type.BuildCostCents) + lines;
                if (!unlimited && lines > 0 && money - cost < MayorPlanner.ReserveCents(stance, cost)) continue;
                // The mayor's office asks consent itself (the command would ask it for the player's party):
                // within its own tier it builds at once, above it the works go to politics as the mayor's.
                var approved = new PlaceServiceBuildingCommand(service, spot.Position, spot.Yaw, false, approved: true);
                bool own = PublicWorks.MayorsOwn(politics, -1, cost);
                ProposalRequest works = PublicWorks.Request(politics.MayorPartyId, type.Name, cost, spot.Position.x, spot.Position.y, 300, approved);
                if (!own && politics.RetryDay(works) > 0) continue; // turned down here not long ago (issue #1789): elsewhere, or something else
                if (own || PoliticsSession.Gate(works, out _))
                {
                    Send(approved, partner == null
                        // TRANSLATORS: A text in the ai mayor system. {0} is a name (of the type)
                        ? Translations.T("The mayor builds: {0}", type.Name)
                        // TRANSLATORS: A notification: the coalition partner who runs the town's services builds something. {0} is the party's name; {1} is what it builds, such as a school
                        : Translations.T("{0}, in charge of services, builds: {1}", partner.Name, type.Name));
                }

                return true;
            }

            return false;
        }

        bool TrySocialHousing(EntityManager em, List<ServiceSite> sites, Ideology stance, long money, bool unlimited)
        {
            SocialHousingRules rules = SocialHousingRules.Current;
            if (rules == null || !rules.PlayerRuns) return false;
            foreach (ServiceSite s in MayorPlanner.SocialHousingCandidates(sites))
            {
                var point = new float2(s.X, s.Z);
                Entity building = SocialHousingOps.BuildingAt(em, point);
                if (SocialHousingOps.CheckBuilding(em, building, out int homeId, out OpenSquare.Core.Zoning.Building b) != null || SocialHousingOps.Contains(em, homeId)) continue;
                long cost = rules.MunicipalShare(rules.PriceCents(b.HousingArea));
                if (!unlimited && cost > 0 && money - cost < MayorPlanner.ReserveCents(stance, cost)) continue;
                Send(new TakeIntoSocialHousingCommand(point, false), Translations.T("The mayor takes homes into social housing"));
                return true;
            }

            return false;
        }

        void Send(ISimCommand command, string what)
        {
            CommandQueue.Enqueue(command, GovernanceActors.Ai);
            m_Sent.Add((command, what));
        }

        /// <summary>Posts what the mayor built once its command was carried out.</summary>
        void ReportSent(long calendarMs)
        {
            for (int i = m_Sent.Count - 1; i >= 0; i--)
            {
                (ISimCommand command, string what) = m_Sent[i];
                bool done;
                float3? at = null;
                switch (command)
                {
                    case PlaceServiceBuildingCommand place:
                        done = place.Placed != 0;
                        if (done) at = new float3(place.Position.x, MapSession.GroundHeight(place.Position.x, place.Position.y), place.Position.y);
                        else if (place.Reason != null) { m_Sent.RemoveAt(i); continue; }
                        break;
                    case TakeIntoSocialHousingCommand take:
                        done = take.HomeId >= 0;
                        if (!done && take.Reason != null) { m_Sent.RemoveAt(i); continue; }
                        break;
                    default:
                        done = true;
                        break;
                }

                if (!done)
                {
                    // Refused (applied without a result, or by the office's permissions while nothing is left to apply), or not applied yet.
                    if (InHistory(command) || CommandQueue.PendingCount == 0) m_Sent.RemoveAt(i);
                    continue;
                }

                NotificationFeed.Post(calendarMs, NotificationArea.Politics, Importance.Info, what, null, at, "politics");
                m_Sent.RemoveAt(i);
            }
        }

        static bool InHistory(ISimCommand command)
        {
            IReadOnlyList<CommandQueue.Entry> history = CommandQueue.History;
            for (int i = history.Count - 1; i >= CommandQueue.HistoryStart && i >= history.Count - 64; i--)
            {
                if (ReferenceEquals(history[i].Command, command)) return true;
            }

            return false;
        }

        /// <summary>Whether the mayor may put up a type: the city runs it, the scenario has unlocked it and it has a model on offer (or needs none).</summary>
        static bool Buildable(EntityManager em, ServiceType type)
        {
            if (type == null || !ServiceOwnership.PlayerRuns(type.CategoryId)) return false;
            if (type.Capacity <= 0) return false; // it takes no clients (an ambulance station), so it never meets the need it is built for
            if (!Core.Regions.ServiceRegions.Shows(type)) return false; // another world region's (#962)
            if (!RulesStateAccess.IsUnlocked(em, Features.Service(type.CategoryId))) return false;
            // A contested project (a landfill) is never the AI's idea: it waits for someone to propose it.
            if (ContestedProjects.Listed(ContestedProjects.OfService(type.Id))) return false;
            if (type.Demand != ServiceDemand.Residents && type.Demand != ServiceDemand.Households && type.Demand != ServiceDemand.Pupils
                && type.Demand != ServiceDemand.PrimaryPupils && type.Demand != ServiceDemand.SecondaryPupils && type.Demand != ServiceDemand.Students
                && type.Demand != ServiceDemand.Infants)
            {
                return false; // city-wide services (courts, cemeteries, sorting, waste) are not about homes
            }

            return type.AssetIds.Count == 0 || ServiceSiteCheck.AssetOf(type) != null;
        }
    }
}
