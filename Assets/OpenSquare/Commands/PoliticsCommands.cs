using System;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Who a player's command is proposed by, when it goes to politics (issue
    /// #546): the issuer's own party (<see cref="GovernanceState.PartyOf"/>,
    /// the one they changed to), else the player's party. An office the game
    /// runs works for the mayor and proposes as the mayor's party (issue
    /// #1796), the rules as the player's; with no politics running, <see cref="PoliticsSession.PlayerSponsor"/>.
    /// </summary>
    public static class CommandSponsor
    {
        /// <summary>The party <paramref name="issuer"/> acts for in <paramref name="w"/>.</summary>
        public static int PartyOf(PoliticsWorld w, int issuer)
        {
            if (w == null)
            {
                return PoliticsSession.PlayerSponsor;
            }

            if (!GovernanceActors.IsHuman(issuer))
            {
                return issuer == GovernanceActors.Ai ? w.MayorPartyId : w.PlayerPartyId;
            }

            int changed = GovernanceSession.Current?.PartyOf(issuer) ?? -1;
            return changed >= 0 && changed < w.Parties.Count ? changed : w.PlayerPartyId;
        }

        /// <summary>The sponsor of a command's proposal: its issuer's party (a command that carries none: the player's party).</summary>
        public static int Of(ISimCommand command) =>
            command is IIssuedCommand issued ? PartyOf(PoliticsSession.Current, issued.Issuer) : PoliticsSession.PlayerSponsor;
    }

    /// <summary>Puts player decisions through politics before they apply.</summary>
    public static class PoliticalGate
    {
        /// <summary>Tells whoever gave the order, and nobody else, why politics did not take it (<see cref="PoliticsSession.StandsProposed"/>).</summary>
        public static void TellTurnedDown(EntityManager em, int issuer, NotificationArea area, string source, string why)
        {
            if (why == null || issuer != GovernanceSession.LocalPlayer) return;
            // TRANSLATORS: A text in the economy command. Short text: keep the translation short too
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), area, Importance.Info, Translations.T("Not done"), why, null, source);
        }

        /// <summary>True when the tax change may apply now; otherwise it is on its way as a proposal (or changes nothing).</summary>
        public static bool TaxRate(EntityManager em, SetTaxRateCommand command, out Proposal answer)
        {
            answer = null;
            PoliticsWorld w = PoliticsSession.Current;
            TaxView tax = w.Rules.MunicipalTaxes.FirstOrDefault(t => t.Id == command.TaxId);
            // A neighbour's own rate (issue #442) is its budget's, not the main municipality's.
            int now = Core.Economy.BudgetScope.Override is Core.Economy.MunicipalBudget own && own.Rules.Taxes.Any(t => t.Id == command.TaxId)
                ? own.TaxRateBp(command.TaxId)
                : RulesStateAccess.TaxRateBp(em, command.TaxId, tax.Id != null ? tax.DefaultRateBp : command.RateBp);
            if (now == command.RateBp)
            {
                w.WithdrawPending(command.ProposalSubject, CommandSponsor.Of(command)); // back to the rate in force: nothing left to ask (#1791)
                return true;
            }

            return PoliticsSession.Gate(TaxRateRequest(command, tax.Name, now), out answer);
        }

        /// <summary>What <see cref="TaxRate"/> asks politics, also to forecast the vote before it is asked (issue #1791); <paramref name="taxName"/> English.</summary>
        public static ProposalRequest TaxRateRequest(SetTaxRateCommand command, string taxName, int now)
        {
            bool raise = command.RateBp > now;
            var city = new int[Topics.Count];
            city[(int)Topic.Taxes] = raise ? -2_000 : 2_000;
            city[(int)Topic.Services] = raise ? 800 : -800;
            LocalText rate = LocalText.Hundredths(command.RateBp); // a value, written in the reader's language when shown (#1018)
            return new ProposalRequest
            {
                Kind = Decisions.TaxRate,
                // TRANSLATORS: "Raise {0} to {1} %": A heading in the political gate. {0} is a value; {1} is a value | "Cut {0} to {1} %": A heading in the political gate. {0} is a value; {1} is a value
                Title = raise ? "Raise {0} to {1} %" : "Cut {0} to {1} %",
                TitleArgs = new object[] { taxName ?? command.TaxId, rate },
                SponsorParty = CommandSponsor.Of(command),
                Stance = new Ideology(raise ? -50 : 50, 0, 0, 0),
                CityImpactBp = city,
                Effect = new ProposalEffect { Kind = Decisions.TaxRate, Target = command.TaxId, Value = command.RateBp },
                Payload = command.AsApproved(),
            };
        }

        /// <summary>
        /// True when the loan may be taken now; otherwise it is on its way as a proposal (kind <c>loan</c>, by the tier for the
        /// amount and what was borrowed over the last twelve months, issue #1786).
        /// A town's first, small loan is put without a stance, so the assembly lets it through (issue #882).
        /// </summary>
        public static bool Loan(TakeLoanCommand command, out Proposal answer, Core.Economy.MunicipalBudget budget = null)
        {
            bool startUp = budget != null && PlayerRequests.IsStartUpLoan(budget.DebtCents, budget.DebtLimitCents, command.AmountCents);
            return PoliticsSession.Gate(PlayerRequests.Loan(CommandSponsor.Of(command), command.AmountCents, command.Years, command.AsApproved(), startUp,
                budget?.BorrowedLastYearCents ?? 0), out answer);
        }

        /// <summary>True when the fee may be set now; otherwise it is on its way as a proposal (kind <c>fees</c>).</summary>
        public static bool Fee(SetFeeCommand command, string feeName, long nowCents, out Proposal answer) =>
            PoliticsSession.Gate(PlayerRequests.Fee(CommandSponsor.Of(command), command.FeeId, feeName, nowCents, command.AmountCents, command.AsApproved()), out answer);

        /// <summary>True when the service's level may be set now; otherwise it is on its way as a proposal (kind <c>service_level</c>, issue #1796).</summary>
        public static bool ServiceLevel(SetServiceLevelCommand command, string categoryName, int nowBp, out Proposal answer) =>
            PoliticsSession.Gate(PlayerRequests.ServiceLevel(CommandSponsor.Of(command), command.Category, categoryName, nowBp, command.LevelBp, command.AsApproved()), out answer);

        /// <summary>As <see cref="ServiceLevel"/>, for the winter service.</summary>
        public static bool WinterService(SetWinterServiceCommand command, Core.Sky.WinterServiceLevel now, out Proposal answer) =>
            PoliticsSession.Gate(PlayerRequests.Winter(CommandSponsor.Of(command), Core.Sky.RoadSnow.Trucks(now), Core.Sky.RoadSnow.Trucks(command.Level),
                (int)command.Level, command.AsApproved()), out answer);

        /// <summary>Whether politics is still deciding a level of this service (a category, or <see cref="PlayerRequests.WinterService"/>).</summary>
        public static bool ServiceLevelPending(string target)
        {
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null) return false;
            foreach (Proposal p in w.Proposals)
            {
                if (p.IsOpen && p.Effect.Kind == Decisions.ServiceLevel && p.Effect.Target == target) return true;
            }

            return false;
        }

        /// <summary>True when the budget shares may be set now; otherwise they are on their way as a proposal (kind <c>budget</c>).</summary>
        public static bool BudgetShares(SetBudgetSharesCommand command, System.Collections.Generic.IReadOnlyList<int> nowShares, out Proposal answer) =>
            PoliticsSession.Gate(PlayerRequests.BudgetShares(CommandSponsor.Of(command), nowShares, command.SharesBp, command.AsApproved()), out answer);

        /// <summary>True when the fares may be set now; otherwise they are on their way as a proposal (kind <c>fees</c>).</summary>
        public static bool TransitFares(SetTransitFaresCommand command, long nowSingleCents, long singleCents, long passCents, out Proposal answer, long nowPassCents = -1) =>
            PoliticsSession.Gate(PlayerRequests.TransitFares(CommandSponsor.Of(command), nowSingleCents, singleCents, passCents, command.AsApproved(), nowPassCents), out answer);

        /// <summary>True when the line may open now; otherwise it is on its way as a proposal (kind <c>transit_line</c>).</summary>
        public static bool TransitLine(AddBusLineCommand command, out Proposal answer)
        {
            var depot = new Core.Economy.MapPoint((int)Math.Round(command.Depot.x), (int)Math.Round(command.Depot.z));
            return PoliticsSession.Gate(PlayerRequests.TransitLine(CommandSponsor.Of(command), command.Stops.Length, depot, command.AsApproved(),
                command.Stops.Select(s => new Core.Economy.MapPoint((int)Math.Round(s.x), (int)Math.Round(s.z))).ToList()), out answer);
        }

        /// <summary>The same for a line with both ends beyond the map (#1414).</summary>
        public static bool ThroughLine(AddThroughLineCommand command)
        {
            var near = new Core.Economy.MapPoint((int)Math.Round(command.Near.x), (int)Math.Round(command.Near.z));
            return PoliticsSession.Gate(PlayerRequests.ThroughLine(CommandSponsor.Of(command), command.Stops.Length, near, command.AsApproved()), out _);
        }

        /// <summary>
        /// True when the land-use plan change may apply now; otherwise it is on its
        /// way as a proposal (kind <c>land_use_plan_change</c>) carrying
        /// <paramref name="approved"/>. <paramref name="use"/> is the new class, or
        /// null for putting cells back as they were (undo).
        /// </summary>
        public static bool LandUsePlanChange(Core.Terrain.TerrainMap map, Core.Terrain.Layers.LandUse? use,
            System.Collections.Generic.IReadOnlyList<Core.Zoning.PlanCell> cells, object approved, out Proposal answer, int? sponsor = null)
        {
            Core.Terrain.Layers.CategoryLayer plan = map.LandUsePlan;
            Unity.Mathematics.float2 lo = float.MaxValue, hi = float.MinValue;
            foreach (Core.Zoning.PlanCell c in cells)
            {
                Unity.Mathematics.float2 p = plan.CellPosition(0, c.Cell.x, c.Cell.y);
                lo = Unity.Mathematics.math.min(lo, p);
                hi = Unity.Mathematics.math.max(hi, p);
            }

            Unity.Mathematics.float2 centre = cells.Count == 0 ? Unity.Mathematics.float2.zero : (lo + hi) * 0.5f;
            int radius = cells.Count == 0 ? 0 : (int)Math.Ceiling(Unity.Mathematics.math.distance(lo, hi) * 0.5f + plan.CellSize);
            double hectares = cells.Count * (double)plan.CellSize * plan.CellSize / 10_000.0;

            var city = new int[Topics.Count];
            var local = new int[Topics.Count];
            var stance = new Ideology(0, 0, 0, 0);
            bool contested = false;
            switch (use)
            {
                case Core.Terrain.Layers.LandUse.Residential:
                    city[(int)Topic.Housing] = 800;
                    local[(int)Topic.Noise] = -300;
                    stance = new Ideology(0, 0, 30, 0);
                    break;
                case Core.Terrain.Layers.LandUse.Commercial:
                    city[(int)Topic.Jobs] = 600;
                    local[(int)Topic.Noise] = -400;
                    stance = new Ideology(0, 0, 30, 0);
                    break;
                case Core.Terrain.Layers.LandUse.IndustrialLight:
                    city[(int)Topic.Jobs] = 800;
                    local[(int)Topic.Noise] = -800;
                    local[(int)Topic.Pollution] = -400;
                    stance = new Ideology(0, -10, 30, 0);
                    break;
                case Core.Terrain.Layers.LandUse.IndustrialHeavy:
                    city[(int)Topic.Jobs] = 1_000;
                    city[(int)Topic.Pollution] = -500;
                    local[(int)Topic.Pollution] = -2_500;
                    local[(int)Topic.Noise] = -1_500;
                    stance = new Ideology(0, -40, 40, 0);
                    contested = true;
                    break;
                case Core.Terrain.Layers.LandUse.Agricultural:
                    city[(int)Topic.Jobs] = 200;
                    break;
                case Core.Terrain.Layers.LandUse.Natural:
                case Core.Terrain.Layers.LandUse.Protected:
                case Core.Terrain.Layers.LandUse.Park:
                    city[(int)Topic.Pollution] = 500;
                    city[(int)Topic.Housing] = -300;
                    local[(int)Topic.Pollution] = 800;
                    stance = new Ideology(0, 40, -20, 0);
                    break;
                case Core.Terrain.Layers.LandUse.Transport:
                    city[(int)Topic.Commute] = 600;
                    local[(int)Topic.Noise] = -1_000;
                    stance = new Ideology(0, 0, 20, 0);
                    break;
            }

            // The wood the change puts at risk (issue #1823): nothing is felled yet, but the neighbours and the town mind it.
            double wood = 0;
            if (use.HasValue && !Core.Terrain.LandCover.IsWild((byte)use.Value))
            {
                Simulation.Zoning.WoodlandWorks.AtRisk(map, cells, out wood, out _);
                city[(int)Topic.Pollution] -= (int)Math.Min(2_000, wood * 20);   // 20 bp a hectare, as a dam's
                local[(int)Topic.Pollution] -= (int)Math.Min(4_000, wood * 40);
            }

            var location = new Core.Economy.MapPoint((int)Math.Round(centre.x), (int)Math.Round(centre.y));
            string english = use.HasValue ? Core.Terrain.Layers.LandUsePlan.Label(use.Value) : null;
            return PoliticsSession.Gate(PlayerRequests.LandUsePlanChange(sponsor ?? PoliticsSession.PlayerSponsor, english, hectares, location, radius,
                stance, city, local, contested, approved, wood), out answer);
        }
    }

    /// <summary>
    /// A player action in politics. Does nothing when no politics runs (no
    /// ruleset). It acts for the issuer's party (issue #546): the player's
    /// party, unless the issuer changed party (<see cref="GovernanceState.PartyOf"/>);
    /// what only the player's party does (its vote, petitions, promises,
    /// campaign, the mayor's decisions) is refused to a player who left it.
    /// A refusal is shown on the issuer's machine only.
    /// </summary>
    public abstract class PoliticsCommand : ISimCommand, IIssuedCommand
    {
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The party the issuer acts for: the one they changed to, else the player's party (the rules and the game's AI act for it too).</summary>
        public int PartyIn(PoliticsWorld w) => CommandSponsor.PartyOf(w, Issuer);

        /// <summary>Null when the issuer speaks for the player's party; otherwise why not.</summary>
        protected string ForPlayersParty(PoliticsWorld w) =>
            PartyIn(w) == w.PlayerPartyId ? null : Translations.Mark("You no longer speak for the party you left");

        /// <summary>
        /// The member town whose politics it acts on (issue #1409: the region's say in any of its
        /// towns), 0 or 1 for the issuer's own (the main municipality's, or their neighbour's).
        /// </summary>
        protected virtual byte ActsIn => 0;

        /// <summary>The world it is applied to, for one whose answer depends on what stands in it (#1677); only inside <see cref="Act"/>.</summary>
        protected EntityManager Entities { get; private set; }

        public void Apply(EntityManager em, ulong tick)
        {
            Entities = em;
            byte town = ActsIn;
            string refusal;
            if (town > GovernanceSession.HomeMunicipality && GovernanceSession.PoliticsOf(town) == null)
            {
                // TRANSLATORS: Why the region's say could not be given in a town (issue #1409): the town has no politics of its own in this game
                refusal = Translations.Mark("That town has no government of its own in this game.");
            }
            else
            {
                using (town > GovernanceSession.HomeMunicipality ? GovernanceSession.EnterMunicipality(town) : null)
                {
                    PoliticsWorld w = PoliticsSession.Current;
                    if (w == null)
                    {
                        return;
                    }

                    refusal = Act(w);
                }
            }

            if (refusal != null && Issuer == GovernanceSession.LocalPlayer)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
                NotificationFeed.Post(now, NotificationArea.Politics, Importance.Info, Translations.T(refusal), source: "politics");
            }
        }

        /// <summary>Does it; returns null, or English saying why it could not (shown to the player).</summary>
        protected abstract string Act(PoliticsWorld w);
    }

    /// <summary>How the player's party votes on a proposal (null: by the party's line).</summary>
    public sealed class SetPartyVoteCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly Vote? Vote;

        public SetPartyVoteCommand(int proposalId, Vote? vote)
        {
            ProposalId = proposalId;
            Vote = vote;
        }

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.SetPlayerVote(ProposalId, Vote) ? null : Translations.Mark("That vote is over"));
    }

    /// <summary>The mayor puts a proposal to a local referendum.</summary>
    public sealed class CallReferendumCommand : PoliticsCommand
    {
        public readonly int ProposalId;

        public CallReferendumCommand(int proposalId) => ProposalId = proposalId;

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.CallReferendum(ProposalId) ? null : Translations.Mark("A referendum cannot be called on this"));
    }

    /// <summary>The player's party starts a petition against a proposal.</summary>
    public sealed class StartPetitionCommand : PoliticsCommand
    {
        public readonly int ProposalId;

        public StartPetitionCommand(int proposalId) => ProposalId = proposalId;

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.StartPetition(ProposalId) ? null : Translations.Mark("A petition is already running, or it is too late"));
    }

    /// <summary>The player takes back a proposal of theirs.</summary>
    public sealed class WithdrawProposalCommand : PoliticsCommand
    {
        public readonly int ProposalId;

        public WithdrawProposalCommand(int proposalId) => ProposalId = proposalId;

        protected override string Act(PoliticsWorld w) => w.Withdraw(ProposalId, PartyIn(w)) ? null : Translations.Mark("Only its sponsor can withdraw it, before it is decided");
    }

    /// <summary>The player, as mayor, decides a proposal that is the mayor's to decide.</summary>
    public sealed class DecideProposalCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Approve;

        public DecideProposalCommand(int proposalId, bool approve)
        {
            ProposalId = proposalId;
            Approve = approve;
        }

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.DecideAsMayor(ProposalId, Approve) ? null : Translations.Mark("Only the mayor decides this"));
    }

    /// <summary>
    /// God mode: the player, as the state, decides a proposal the ruleset
    /// leaves to the state (issue #329). Needs <c>state.oversight</c>.
    /// </summary>
    public sealed class DecideAsStateCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Approve;

        public DecideAsStateCommand(int proposalId, bool approve)
        {
            ProposalId = proposalId;
            Approve = approve;
        }

        protected override string Act(PoliticsWorld w) => w.DecideAsState(ProposalId, Approve, Issuer) ? null : Translations.Mark("Only the state decides this");
    }

    /// <summary>
    /// God mode: the player, as the state, gives the state's opinion on a
    /// proposal waiting for it (issue #329). Needs <c>state.oversight</c>.
    /// </summary>
    public sealed class GiveStateOpinionCommand : PoliticsCommand
    {
        public readonly int ProposalId;
        public readonly bool Support;

        public GiveStateOpinionCommand(int proposalId, bool support)
        {
            ProposalId = proposalId;
            Support = support;
        }

        protected override string Act(PoliticsWorld w) => w.GiveStateOpinion(ProposalId, Support, Issuer) ? null : Translations.Mark("The state's opinion is not asked on this now");
    }

    /// <summary>The player, as mayor, asks a party into the government.</summary>
    public sealed class ProposeCoalitionCommand : PoliticsCommand
    {
        public readonly int PartyId;

        public ProposeCoalitionCommand(int partyId) => PartyId = partyId;

        protected override string Act(PoliticsWorld w)
        {
            string notOurs = ForPlayersParty(w);
            if (notOurs != null) return notOurs;
            return w.ProposeCoalition(PartyId, out string reason) ? null : reason;
        }
    }

    /// <summary>The player, as mayor, ends the coalition with a party.</summary>
    public sealed class EndCoalitionCommand : PoliticsCommand
    {
        public readonly int PartyId;

        public EndCoalitionCommand(int partyId) => PartyId = partyId;

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.EndCoalition(PartyId) ? null : Translations.Mark("That party is not in the government"));
    }

    /// <summary>The player's campaign makes a promise from the list.</summary>
    public sealed class MakePromiseCommand : PoliticsCommand
    {
        public readonly PromiseKind Kind;
        public readonly string Target;
        public readonly Topic Topic;

        public MakePromiseCommand(PromiseKind kind, string target, Topic topic)
        {
            Kind = kind;
            Target = target;
            Topic = topic;
        }

        protected override string Act(PoliticsWorld w)
        {
            string notOurs = ForPlayersParty(w);
            if (notOurs != null) return notOurs;
            var wanted = new PromiseSpec { Kind = Kind, Target = Target, Topic = Topic };
            PromiseSpec[] options = w.PromiseOptions().Where(o => o.Equals(wanted)).ToArray();
            if (options.Length == 0)
            {
                // TRANSLATORS: A name or label in the make promise command. Short text: keep the translation short too
                return Translations.Mark("Already promised");
            }

            return w.MakePromise(options[0], out string reason) ? null : reason;
        }
    }

    /// <summary>How much of the party funds the player's campaign spends.</summary>
    public sealed class SetCampaignSpendingCommand : PoliticsCommand
    {
        public readonly long Cents;

        public SetCampaignSpendingCommand(long cents) => Cents = cents;

        protected override string Act(PoliticsWorld w) => ForPlayersParty(w) ?? (w.SetCampaignSpending(Cents) ? null : Translations.Mark("The party does not have that much"));
    }

    /// <summary>The issuer's party (the player's, or the one they changed to), in opposition, tables a motion of no confidence in the mayor.</summary>
    public sealed class NoConfidenceCommand : PoliticsCommand
    {
        protected override string Act(PoliticsWorld w)
        {
            int party = PartyIn(w);
            // TRANSLATORS: Why the party may not table a motion of no confidence in the mayor now. Short text: keep the translation short too
            if (w.TabledNoConfidenceLately(party)) return Translations.Mark("Your party tabled one in the past year");
            return w.TableNoConfidence(party) != null ? null : Translations.Mark("A motion cannot be tabled now");
        }
    }
}
