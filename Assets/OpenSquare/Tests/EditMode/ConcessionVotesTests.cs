using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Issue #1792: handing a network or a facility to a concessionaire, buying it back, renewing its contract and
    /// removing a conceded facility all need the approval the ruleset names; nothing moves and nothing is paid before.
    /// </summary>
    public class ConcessionVotesTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 4, 14, 12);
        static readonly float3 Site = new float3(300, 0, 300);

        static readonly string[] Shipped = { "core.rules", "core.rules-france", "core.rules-north-america", "core.rules-portugal" };

        World m_World;
        Ruleset m_Ruleset;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Concession votes test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            PoliticsSession.Reset();
            EconomySession.Reset();
            UtilityRules.Current = null;
            GameSetup.Current = new GameSetup();
            m_Ruleset?.Dispose();
            m_Ruleset = null;
            m_World.Dispose();
        }

        void Apply(ISimCommand command) => command.Apply(Em, 0);

        static MunicipalBudget Budget()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, Start, false).Budget;
            budget.Receive("grants:test", 50_000_000_00);
            return budget;
        }

        /// <summary>The town's politics under a shipped ruleset.</summary>
        PoliticsWorld Politics(string packageId)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", packageId));
            m_Ruleset = Ruleset.Load(package, package.Manifest.Rulesets[0], SimClock.Create(42, Start));
            var rules = new RulesetPolitics(m_Ruleset) { Clock = SimClock.Create(42, Start), Municipality = "Test" };
            var w = new PoliticsWorld(rules, new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, 42, Start);
            w.StepDay(Start);
            PoliticsSession.Use(w);
            return w;
        }

        /// <summary>The one open concession proposal, read back as a save keeps it.</summary>
        static ISimCommand Kept(PoliticsWorld w)
        {
            Proposal p = w.Proposals.Single(x => x.IsOpen && x.Kind == Decisions.Concession);
            Assert.That(p.Rule.By, Is.EqualTo(Approver.Body), "every shipped ruleset leaves concessions to an elected body");
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) ProposalPayloads.Write(o, (IProposalPayload)p.Payload);
            bytes.Position = 0;
            using var i = new BinaryReader(bytes);
            object back = ProposalPayloads.Read(i, out string warning);
            Assert.That(warning, Is.Null);
            Assert.That(back, Is.InstanceOf(p.Payload.GetType()));
            w.Withdraw(p.Id, w.PlayerPartyId);
            return (ISimCommand)back;
        }

        ConcedeFacilityCommand Tower() => new ConcedeFacilityCommand("water.tower", Site, 0f, ConcessionContracts.Offers(Em, "water.tower", Site)[0], editor: false);

        [Test]
        public void HandingANetworkOverAndTakingItBackAreVoted([ValueSource(nameof(Shipped))] string rules)
        {
            MunicipalBudget budget = Budget();
            PoliticsWorld w = Politics(rules);
            const UtilityLayer layer = UtilityLayer.WaterDistribution;

            var give = new SetUtilityOperatorCommand(layer, UtilityOperator.Concession, editor: false);
            Apply(give);
            Assert.That(give.Proposed, Is.True);
            Assert.That(UtilityEditor.OperatorOf(Em, layer), Is.EqualTo(UtilityOperator.Direct), "not before the vote");
            Apply(Kept(w));
            Assert.That(UtilityEditor.OperatorOf(Em, layer), Is.EqualTo(UtilityOperator.Concession));

            long before = budget.BalanceCents;
            var renew = new SetConcessionRenewalCommand(layer, true, approved: false);
            Apply(renew);
            Assert.That(renew.Proposed, Is.True);
            Assert.That(ConcessionContracts.TryGet(Em, layer, out ConcessionContract c) && c.Renew, Is.False);
            Apply(Kept(w));
            ConcessionContracts.TryGet(Em, layer, out c);
            Assert.That(c.Renew, Is.True);
            var lapse = new SetConcessionRenewalCommand(layer, false, approved: false);
            Apply(lapse);
            Assert.That(lapse.Proposed, Is.False, "letting it lapse needs no decision");

            var back = new BuyBackConcessionCommand(layer, 0, editor: false);
            Apply(back);
            Assert.That(back.Proposed, Is.True);
            Assert.That(UtilityEditor.OperatorOf(Em, layer), Is.EqualTo(UtilityOperator.Concession));
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing is paid before the vote");
            Apply(Kept(w));
            Assert.That(UtilityEditor.OperatorOf(Em, layer), Is.EqualTo(UtilityOperator.Direct));
        }

        [Test]
        public void ARefusedConcessionIsNotShownAsProposed([ValueSource(nameof(Shipped))] string rules)
        {
            Budget();
            PoliticsWorld w = Politics(rules);
            const UtilityLayer layer = UtilityLayer.WaterDistribution;
            Apply(new SetUtilityOperatorCommand(layer, UtilityOperator.Concession, editor: false));
            Proposal p = w.Proposals.Single(x => x.IsOpen && x.Kind == Decisions.Concession);
            p.Stage = ProposalStage.Rejected;
            p.SettledDay = w.Day;

            var again = new SetUtilityOperatorCommand(layer, UtilityOperator.Concession, editor: false);
            Apply(again);
            Assert.That(again.Proposed, Is.False);
            Assert.That(again.Reason, Is.Not.Null.And.Not.StartsWith("Proposed"));
        }

        [Test]
        public void AFacilityIsConcededAndBoughtBackByVote([ValueSource(nameof(Shipped))] string rules)
        {
            MunicipalBudget budget = Budget();
            PoliticsWorld w = Politics(rules);

            ConcedeFacilityCommand concede = Tower();
            Apply(concede);
            Assert.That(concede.Proposed, Is.True);
            Assert.That(concede.Placed, Is.EqualTo(Entity.Null));
            var approved = (ConcedeFacilityCommand)Kept(w);
            Apply(approved);
            Assert.That(approved.Placed, Is.Not.EqualTo(Entity.Null), approved.Reason);
            ulong id = PersistentIds.Of(Em, approved.Placed);
            ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c);
            long price = UtilityConcessions.Compensation(c, Start);

            long before = budget.BalanceCents;
            var back = new BuyBackConcessionCommand(c.Layer, id, editor: false);
            Apply(back);
            Assert.That(back.Proposed, Is.True);
            Assert.That(budget.BalanceCents, Is.EqualTo(before));
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.True);

            Apply(Kept(w));
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.False);
            Assert.That(budget.BalanceCents, Is.EqualTo(before - price), "paid once, when approved");
        }

        [Test]
        public void RemovingAConcededFacilityIsVotedAndNamesTheFacility()
        {
            MunicipalBudget budget = Budget();
            var built = Tower();
            Apply(built); // no politics yet
            Assert.That(built.Placed, Is.Not.EqualTo(Entity.Null), built.Reason);
            PoliticsWorld w = Politics("core.rules");
            long before = budget.BalanceCents;

            var remove = new RemoveUtilityCommand(Site, 10f);
            Apply(remove);
            Assert.That(remove.Proposed, Is.True);
            Assert.That(Em.Exists(built.Placed), Is.True);
            Assert.That(budget.BalanceCents, Is.EqualTo(before));

            var approved = (RemoveUtilityCommand)Kept(w);
            Assert.That(approved.Facility, Is.EqualTo(PersistentIds.Of(Em, built.Placed)));
            Apply(approved);
            Assert.That(Em.Exists(built.Placed), Is.False);
            Assert.That(budget.BalanceCents, Is.LessThan(before), "bought back first");
            Apply(approved);
            Assert.That(approved.Reason, Is.Not.Null, "it is no longer there");
        }

        [Test]
        public void EveryPlayerHearsThatAnApprovedDecisionCouldNotBeCarriedOut()
        {
            int local = GovernanceSession.LocalPlayer;
            NotificationFeed.Clear();
            try
            {
                GovernanceSession.LocalPlayer = 1; // the approved copy carries no issuer: it says player 0
                var renew = new SetConcessionRenewalCommand(UtilityLayer.WaterDistribution, true, approved: true);
                Apply(renew);
                Assert.That(renew.Reason, Is.Not.Null, "there is no contract any more");
                Assert.That(NotificationFeed.Items.Count(n => n.Source == "utilities"), Is.EqualTo(1));
            }
            finally
            {
                GovernanceSession.LocalPlayer = local;
                NotificationFeed.Clear();
            }
        }

        [Test]
        public void TheEditorAndGodModeAskNobody()
        {
            Budget();
            PoliticsWorld w = Politics("core.rules");
            Apply(new SetUtilityOperatorCommand(UtilityLayer.WaterDistribution, UtilityOperator.Concession, editor: true));
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.WaterDistribution), Is.EqualTo(UtilityOperator.Concession));

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Apply(new SetUtilityOperatorCommand(UtilityLayer.SewageCollection, UtilityOperator.Concession, editor: false));
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.SewageCollection), Is.EqualTo(UtilityOperator.Concession));
            Assert.That(w.Proposals.Where(p => p.Kind == Decisions.Concession), Is.Empty);
        }
    }
}
