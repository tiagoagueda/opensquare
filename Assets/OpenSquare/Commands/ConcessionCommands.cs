using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What the concession commands share when they go to politics (issue #1792; <see cref="ConcessionRequests"/>).</summary>
    static class ConcessionVotes
    {
        [Localised]
        public const string Proposed = "Proposed: the concession changes once it is approved.";

        /// <summary>Whether politics is asked: not in the scenario editor, once it approved, or with god mode.</summary>
        public static bool Asks(bool editor, bool approved) => !editor && !approved && !GameSetup.Current.Has(Cheats.GodModeGovernment);

        /// <summary>The persistent id of the utility facility at a point, or 0.</summary>
        public static ulong FacilityAt(EntityManager em, float3 point, float radius)
        {
            Entity e = UtilityEditor.FindFacility(em, point, radius);
            return e != Entity.Null && em.HasComponent<PersistentId>(e) ? em.GetComponentData<PersistentId>(e).Value : 0;
        }

        /// <summary>What a contract is about, for a proposal's title: the facility, or the whole network.</summary>
        public static LocalText NameOf(EntityManager em, in ConcessionContract c)
        {
            if (c.IsProject)
            {
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<PersistentId>());
                using NativeArray<UtilityFacility> facilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
                using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i].Value == c.Facility && UtilityCatalog.Facility(facilities[i].Type.ToString()) is FacilityType type) return new LocalText(type.EnglishName);
                }
            }

            return ConcessionRequests.Name(c.Layer);
        }

        /// <summary>
        /// What became of a contract put to the vote: true, with <see cref="Proposed"/>, while its proposal is open;
        /// false when it was turned down, with why, which whoever asked is told.
        /// </summary>
        public static bool Answered(EntityManager em, Proposal answer, int issuer, out string reason)
        {
            bool stands = PoliticsSession.StandsProposed(answer, out string why);
            reason = why ?? Proposed;
            if (!stands) Tell(em, issuer, why, true, false);
            return stands;
        }

        /// <summary>Tells the player who asked what became of it, on the utilities timeline; an approved copy's refusal everybody hears.</summary>
        public static void Tell(EntityManager em, int issuer, string reason, bool proposed, bool approved)
        {
            if (string.IsNullOrEmpty(reason) || !(proposed || approved)) return;
            // An approved copy no longer says who asked: it is the town's decision that failed.
            if (!approved && GovernanceActors.IsHuman(issuer) && issuer != GovernanceSession.LocalPlayer) return;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Info, Translations.T(reason), source: "utilities");
        }
    }

    /// <summary>
    /// A project concession (M13 decision 6; docs/design/NETWORKS.md, "Concession
    /// contracts"): a concessionaire builds one utility facility the town could not
    /// pay for, and runs it. The city pays nothing now; it pays the concessionaire a
    /// fee each month of the project term (<see cref="UtilityConcessions.ProjectFee"/>)
    /// and the facility is the city's at the end, or sooner if the mayor buys it back
    /// (<see cref="BuyBackConcessionCommand"/>). Only where the ruleset lets the
    /// municipality hand the facility's layer to a concessionaire, on a layer the town
    /// runs itself, and not for a contested project (that goes to the vote first). The
    /// checks of the site are the facility's own (<see cref="UtilityEditor.CheckFacility"/>).
    /// Two or three concessionaires bid, each with its own term and margin
    /// (<see cref="ConcessionContracts.Offers"/>, drawn from the world's seed); the command
    /// carries the bid the mayor took, and is refused when that bid was not one of the offers (a played company's
    /// is held to what was approved: <see cref="ConcessionContracts.ApprovedBidRefusal"/>).
    /// It is the ruleset's <c>concession</c> decision, by all the fees together (issue #1792):
    /// where that wants a vote, its approved copy builds it once enacted.
    /// </summary>
    public sealed class ConcedeFacilityCommand : ISimCommand, IMultiGovernedCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;

        /// <summary>The bid the mayor took (M13 wave 2): its bidder, term (years) and margin (basis points).</summary>
        public readonly int Bidder;
        public readonly int TermYears;
        public readonly int MarginBp;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Politics approved it (the copy a proposal carries).</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>Politics took it as a proposal: nothing is built yet.</summary>
        public bool Proposed { get; private set; }

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What the concessionaire paid to build it, cents.</summary>
        public long BuiltCents { get; private set; }

        /// <summary>Building it, and handing it to a concessionaire.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Permissions.UtilitiesBuild;
            yield return Permissions.UtilitiesOperator;
        }

        public ConcedeFacilityCommand(string type, float3 position, float yaw, ConcessionBid bid) : this(type, position, yaw, bid, GameSession.IsScenarioEditor)
        {
        }

        public ConcedeFacilityCommand(string type, float3 position, float yaw, ConcessionBid bid, bool editor, bool approved = false)
        {
            Type = type;
            Position = position;
            Yaw = yaw;
            Bidder = bid.Bidder;
            TermYears = bid.TermYears;
            MarginBp = bid.MarginBp;
            Editor = editor;
            Approved = approved;
        }

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.concede";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write(Type ?? string.Empty);
            o.Write(Position.x);
            o.Write(Position.y);
            o.Write(Position.z);
            o.Write(Yaw);
            o.Write(Bidder);
            o.Write(TermYears);
            o.Write(MarginBp);
        }

        [ProposalPayloadReader("utilities.concede")]
        static ConcedeFacilityCommand ReadPayload(System.IO.BinaryReader i)
        {
            string type = i.ReadString();
            var position = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            float yaw = i.ReadSingle();
            return new ConcedeFacilityCommand(type, position, yaw, new ConcessionBid(i.ReadInt32(), i.ReadInt32(), i.ReadInt32()), editor: false, approved: true);
        }

        /// <summary>The bid the command carries.</summary>
        public ConcessionBid Bid => new ConcessionBid(Bidder, TermYears, MarginBp);

        /// <summary>Why a facility of <paramref name="type"/> may not be built under a project concession now, or null (English, marked).</summary>
        public static string Refusal(EntityManager em, FacilityType type, bool editor)
        {
            if (type == null) return Translations.Mark("Unknown facility type.");
            if (editor) return Translations.Mark("Concessions are for a city in play, not the scenario editor.");
            if (type.SolarSite) return Translations.Mark("A solar power plant is built by drawing its site.");
            if (type.CostCents <= 0) return Translations.Mark("This costs nothing to build: no concession is needed.");
            UtilityLayerRule rule = UtilityRules.Current.Layer(type.Layer);
            if (rule == null || rule.Owner != UtilityOwner.Municipal || !rule.ConcessionAllowed)
            {
                return Translations.Mark("The rules do not let the town hand this to a concessionaire.");
            }

            if (UtilityEditor.OperatorOf(em, type.Layer) == UtilityOperator.Concession)
            {
                return Translations.Mark("A concessionaire already runs this network: it builds this itself.");
            }

            if (ContestedProjects.Listed(ContestedProjects.OfUtility(type.Id)))
            {
                return Translations.Mark("A contested project goes to the vote first.");
            }

            return null;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Carry(entityManager);
            ConcessionVotes.Tell(entityManager, Issuer, Reason, Proposed, Approved);
        }

        void Carry(EntityManager entityManager)
        {
            FacilityType type = UtilityCatalog.Facility(Type);
            if ((Reason = Refusal(entityManager, type, Editor)) != null)
            {
                return;
            }

            if (Approved && Bidder == ConcessionBids.CompanyBidder)
            {
                // The company's own bid was one of the offers when it was put to the vote; its terms may have changed since.
                if ((Reason = ConcessionContracts.ApprovedBidRefusal(type)) != null)
                {
                    return;
                }
            }
            else if (!ConcessionBids.Offered(ConcessionContracts.Offers(entityManager, Type, Position), Bid))
            {
                Reason = Translations.Mark("No concessionaire made that offer.");
                return;
            }

            if (Core.Terrain.MapSession.HasMap &&
                (Reason = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, Position.xz, Core.Terrain.Layers.ProtectedBuilding.Utility, false)) != null)
            {
                return;
            }

            if (ConcessionVotes.Asks(Editor, Approved) && PoliticsSession.Current != null)
            {
                // Only a site it could be built on is put to the vote.
                if ((Reason = UtilityEditor.CheckFacility(entityManager, type, Position, false)) != null)
                {
                    return;
                }

                var at = new MapPoint((int)math.round(Position.x), (int)math.round(Position.z));
                if (!PoliticsSession.Gate(ConcessionRequests.Facility(CommandSponsor.Of(this), type.EnglishName, Bid.TotalCents(type.CostCents), TermYears, at,
                        new ConcedeFacilityCommand(Type, Position, Yaw, Bid, Editor, approved: true)), out Proposal answer))
                {
                    Proposed = ConcessionVotes.Answered(entityManager, answer, Issuer, out string said);
                    Reason = said;
                    return;
                }
            }

            Placed = UtilityEditor.PlaceFacility(entityManager, type, Position, Yaw, false, 0, out string reason, out long cost);
            Reason = reason;
            if (Placed == Entity.Null)
            {
                return;
            }

            // The concessionaire pays to build it: nothing for the city, nothing to refund if it comes down.
            BuiltCents = cost;
            GameSession.ConcessionSpent += cost / 100.0;
            // The utility company's own bid is built out of its own cash (issue #1412).
            if (Bidder == ConcessionBids.CompanyBidder)
            {
                Simulation.Economy.CompanyBooks.Book(Simulation.Economy.CompanyBooks.OfLayer(type.Layer), Simulation.Economy.CompanyBooks.Month(entityManager), CompanyMoney.Works, cost);
            }

            NetworkBuilt.Stamp(entityManager, Placed, 0);
            long now = ConcessionContracts.Now(entityManager) ?? 0;
            ConcessionContracts.SignProject(entityManager, type.Layer, PersistentIds.Assign(entityManager, Placed), cost, Bid, now);
        }
    }

    /// <summary>
    /// Buys a concession back before its term ends (M13 decision 6): a whole layer
    /// (<see cref="Facility"/> 0), as <see cref="SetUtilityOperatorCommand"/> to direct
    /// operation does, paying the concessionaire's lost margin; or one project, paying
    /// what its fees have not yet paid back and the terms' compensation on that
    /// (<see cref="UtilityConcessions.Compensation"/>). Refused when the city cannot
    /// afford it. The facility, or the network, is the city's from then on.
    /// The ruleset's <c>concession</c> decision, by what it costs (issue #1792):
    /// where that wants a vote, its approved copy buys it back once enacted, at
    /// that day's price.
    /// </summary>
    public sealed class BuyBackConcessionCommand : ISimCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly UtilityLayer Layer;

        /// <summary>The project's facility (a persistent id); 0 for the whole layer.</summary>
        public readonly ulong Facility;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Politics approved it (the copy a proposal carries).</summary>
        [Net.RulesOnly] public readonly bool Approved;

        public string Reason { get; private set; }

        /// <summary>Politics took it as a proposal: nothing changed yet.</summary>
        public bool Proposed { get; private set; }

        /// <summary>What the city paid to buy it back, cents.</summary>
        public long PaidCents { get; private set; }

        public BuyBackConcessionCommand(UtilityLayer layer, ulong facility) : this(layer, facility, GameSession.IsScenarioEditor)
        {
        }

        public BuyBackConcessionCommand(UtilityLayer layer, ulong facility, bool editor, bool approved = false)
        {
            Layer = layer;
            Facility = facility;
            Editor = editor;
            Approved = approved;
        }

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.buy_back";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write((int)Layer);
            o.Write(Facility);
        }

        [ProposalPayloadReader("utilities.buy_back")]
        static BuyBackConcessionCommand ReadPayload(System.IO.BinaryReader i) =>
            new BuyBackConcessionCommand((UtilityLayer)i.ReadInt32(), i.ReadUInt64(), editor: false, approved: true);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Facility == 0)
            {
                if (!ConcessionContracts.TryGet(entityManager, Layer, out _) && UtilityEditor.OperatorOf(entityManager, Layer) != UtilityOperator.Concession)
                {
                    Reason = Translations.Mark("There is no concession to buy back.");
                    return;
                }

                // The whole network: the same decision, put to politics by the command that does it.
                var back = new SetUtilityOperatorCommand(Layer, UtilityOperator.Direct, Editor, Approved) { Issuer = Issuer };
                back.Apply(entityManager, tick);
                Reason = back.Reason;
                Proposed = back.Proposed;
                PaidCents = back.CompensationCents;
                return;
            }

            CarryProject(entityManager);
            ConcessionVotes.Tell(entityManager, Issuer, Reason, Proposed, Approved);
        }

        void CarryProject(EntityManager entityManager)
        {
            if (!ConcessionContracts.TryGet(entityManager, Layer, Facility, out ConcessionContract c))
            {
                Reason = Translations.Mark("There is no concession to buy back.");
                return;
            }

            long? now = ConcessionContracts.Now(entityManager);
            MunicipalBudget budget = Editor ? null : EconomySession.Current?.Budget;
            long due = now.HasValue && budget != null ? UtilityConcessions.Compensation(c, now.Value) : 0;
            if (due > 0 && !budget.CanAfford(due))
            {
                Reason = Translations.Mark("The city cannot afford to buy out the concession.");
                return;
            }

            if (ConcessionVotes.Asks(Editor, Approved) && !PoliticsSession.Gate(ConcessionRequests.BuyBack(CommandSponsor.Of(this), ConcessionVotes.NameOf(entityManager, c), due,
                    new BuyBackConcessionCommand(Layer, Facility, Editor, approved: true), Facility), out Proposal answer))
            {
                Proposed = ConcessionVotes.Answered(entityManager, answer, Issuer, out string said);
                Reason = said;
                return;
            }

            ConcessionContracts.End(entityManager, Layer, Facility);
            if (due > 0)
            {
                budget.Pay(UtilityConcessionSystem.CompensationLine, due);
                ConcessionContracts.PayCompany(entityManager, c, due);
                PaidCents = due;
            }
        }
    }

    /// <summary>
    /// Removing a facility under a project concession (M13 wave 2): allowed, and the contract is
    /// bought back first, at the price a buy-back costs (<see cref="UtilityConcessions.Compensation"/>:
    /// what the fees have not yet paid back and the terms' compensation on it). Refused when the
    /// city cannot pay it. <see cref="RemoveUtilityCommand"/> asks here, as the remove tool's price
    /// card does before the click.
    /// </summary>
    public static class ProjectRemoval
    {
        /// <summary>
        /// What removing the facility at <paramref name="point"/> costs to buy its project concession back
        /// (<paramref name="priceCents"/>, 0 for none), and why it cannot be paid now, or null (English, marked).
        /// </summary>
        public static string Refusal(EntityManager em, float3 point, float radius, bool editor, out long priceCents)
        {
            priceCents = ConcessionContracts.BuyOutBeforeRemoval(em, point, radius, editor, out _);
            MunicipalBudget budget = editor ? null : EconomySession.Current?.Budget;
            if (budget == null) priceCents = 0;
            return priceCents > 0 && !budget.CanAfford(priceCents) ? Translations.Mark("The city cannot afford to buy out the concession.") : null;
        }

        /// <summary>
        /// Buys back the project concession of the facility at <paramref name="point"/>, if it has one, and ends
        /// the contract; returns what the city paid, cents. Call when <see cref="Refusal"/> has nothing against it.
        /// </summary>
        public static long BuyOut(EntityManager em, float3 point, float radius, bool editor)
        {
            long price = ConcessionContracts.BuyOutBeforeRemoval(em, point, radius, editor, out ConcessionContract c);
            if (!c.IsProject) return 0;
            ConcessionContracts.End(em, c.Layer, c.Facility);
            MunicipalBudget budget = editor ? null : EconomySession.Current?.Budget;
            if (price <= 0 || budget == null) return 0;
            budget.Pay(UtilityConcessionSystem.CompensationLine, price);
            ConcessionContracts.PayCompany(em, c, price);
            return price;
        }
    }

    /// <summary>
    /// Renews a layer's concession at the end of its term, or lets it lapse so the
    /// service comes back to the city then (M13 decision 6). A contract lapses unless
    /// renewed; only one whose terms allow renewal, and not in default, can be.
    /// Renewing is the ruleset's <c>concession</c> decision (issue #1792);
    /// letting it lapse is what happens with no decision, and needs none.
    /// </summary>
    public sealed class SetConcessionRenewalCommand : ISimCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly UtilityLayer Layer;
        public readonly bool Renew;

        /// <summary>Politics approved it (the copy a proposal carries), or it was made in the scenario editor.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        public string Reason { get; private set; }

        /// <summary>Politics took it as a proposal: nothing changed yet.</summary>
        public bool Proposed { get; private set; }

        public SetConcessionRenewalCommand(UtilityLayer layer, bool renew) : this(layer, renew, GameSession.IsScenarioEditor)
        {
        }

        public SetConcessionRenewalCommand(UtilityLayer layer, bool renew, bool approved)
        {
            Layer = layer;
            Renew = renew;
            Approved = approved;
        }

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.renew_concession";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write((int)Layer);
            o.Write(Renew);
        }

        [ProposalPayloadReader("utilities.renew_concession")]
        static SetConcessionRenewalCommand ReadPayload(System.IO.BinaryReader i) => new SetConcessionRenewalCommand((UtilityLayer)i.ReadInt32(), i.ReadBoolean(), approved: true);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Carry(entityManager);
            ConcessionVotes.Tell(entityManager, Issuer, Reason, Proposed, Approved);
        }

        void Carry(EntityManager entityManager)
        {
            if (!ConcessionContracts.TryGet(entityManager, Layer, out ConcessionContract c))
            {
                Reason = Translations.Mark("There is no concession to renew.");
                return;
            }

            if (Renew && !UtilityConcessions.MayRenew(c))
            {
                Reason = c.InDefault
                    ? Translations.Mark("The concessionaire is in default: its contract cannot be renewed.")
                    : Translations.Mark("The rules do not let this contract be renewed.");
                return;
            }

            if (Renew && c.Stance == ConcessionStance.Declines)
            {
                Reason = Translations.Mark("The company does not want another term.");
                return;
            }

            if (Renew && !c.Renew && ConcessionVotes.Asks(false, Approved) && !PoliticsSession.Gate(ConcessionRequests.Renewal(CommandSponsor.Of(this), Layer, c.TermYears,
                    new SetConcessionRenewalCommand(Layer, true, approved: true)), out Proposal answer))
            {
                Proposed = ConcessionVotes.Answered(entityManager, answer, Issuer, out string said);
                Reason = said;
                return;
            }

            c.Renew = Renew;
            ConcessionContracts.Set(entityManager, c);
        }
    }
}
