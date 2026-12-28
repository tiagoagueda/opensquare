using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Transport;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What is pending when a game is saved comes back with it: the scenario's
    /// unlocks, objectives and tax rates (<see cref="RulesSaveSection"/>), and
    /// the commands proposals carry out once approved (<see cref="IProposalPayload"/>).
    /// </summary>
    public class PendingDecisionsSaveTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            PoliticsSession.Reset();
            GovernanceSession.EndGame();
            TransportRules.Current = null;
            m_World = new World("Pending decisions test");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(42, Start));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            CommandQueue.Clear();
            PoliticsSession.Reset();
            GovernanceSession.EndGame();
            TransportRules.Current = null;
            NotificationFeed.Clear();
        }

        /// <summary>Applies a command; roads it builds open at once (their works, #152, are not what these tests are about).</summary>
        void Apply(ISimCommand command)
        {
            command.Apply(Em, 0);
            OpenSquare.Simulation.Roads.RoadWorksSystem.FinishAll(Em);
        }

        static List<SaveChunk> Capture(EntityManager em, params SaveSection[] sections)
        {
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, warnings);
            Assert.That(warnings, Is.Empty);
            return chunks;
        }

        static void Restore(EntityManager em, List<SaveChunk> chunks, params SaveSection[] sections)
        {
            var warnings = new List<string>();
            WorldSaver.Restore(em, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
        }

        // ---------- #68: rule state ----------

        [Test]
        public void UnlockedFeaturesMetObjectivesAndTaxRatesStaySoAfterALoad()
        {
            Apply(new BeginRulesCommand(UnlockMode.ScenarioUnlocks, new[] { Features.Metro, Features.Rail }));
            Apply(new UnlockFeatureCommand(Features.Metro, "Metro unlocked"));
            Apply(new ObjectiveResultCommand("population_5000", false, ScenarioOutcome.Running, "Met"));
            Apply(new ObjectiveResultCommand("no_debt", true, ScenarioOutcome.Lost, "Failed"));
            Apply(new SetTaxRateCommand("property_residential", 55, 10, 200, approved: true));
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Metro), Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Rail), Is.False);

            List<SaveChunk> chunks = Capture(Em, new RulesSaveSection());
            using var loaded = new World("Loaded rules");
            EntityManager em = loaded.EntityManager;
            Restore(em, chunks, new RulesSaveSection());

            Assert.That(RulesStateAccess.State(em).Mode, Is.EqualTo(UnlockMode.ScenarioUnlocks));
            Assert.That(RulesStateAccess.State(em).Outcome, Is.EqualTo(RulesStateAccess.State(Em).Outcome));
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Metro), Is.True, "unlocked before the save");
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Rail), Is.False, "still locked");
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Bus), Is.True, "never locked");
            Assert.That(RulesStateAccess.HasObjective(em, "population_5000", out bool failed) && !failed, Is.True, "met");
            Assert.That(RulesStateAccess.HasObjective(em, "no_debt", out failed) && failed, Is.True, "failed");
            Assert.That(RulesStateAccess.HasObjective(em, "other", out _), Is.False);
            Assert.That(RulesStateAccess.TaxRateBp(em, "property_residential", 40), Is.EqualTo(55));
            CollectionAssert.AreEqual(RulesBytes(Em), RulesBytes(em), "a loaded game saves the same rule state");

            // #86: a lost game not yet answered is asked again after a load; once the player plays on, it stays so.
            Assert.That(RulesStateAccess.State(em).PlayingOn, Is.False);
            Apply(new PlayOnAfterScenarioCommand(UnlockMode.AllUnlocked));
            Restore(em, Capture(Em, new RulesSaveSection()), new RulesSaveSection());
            Assert.That(RulesStateAccess.State(em).PlayingOn, Is.True);
            Assert.That(RulesStateAccess.State(em).Mode, Is.EqualTo(UnlockMode.AllUnlocked));

            // A save from before rule state was saved: no singleton, everything open, as it was then.
            chunks.RemoveAll(c => c.Id == "rules.state");
            Restore(em, chunks, new RulesSaveSection());
            Assert.That(RulesStateAccess.TryGet(em, out _), Is.False);
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Rail), Is.True);
        }

        [Test]
        public void SchoolsLockAndUnlockByEitherName()
        {
            Assert.That(Features.EducationPrimary, Is.EqualTo(Features.Service("education.primary")), "what the services menu asks");
            Assert.That(Features.EducationSecondary, Is.EqualTo(Features.Service("education.secondary")));
            Apply(new BeginRulesCommand(UnlockMode.ScenarioUnlocks, new[] { "service.education_primary", "service.education.secondary" }));
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.EducationPrimary), Is.False, "locked by its old name");
            Assert.That(RulesStateAccess.IsUnlocked(Em, "service.education_secondary"), Is.False, "asked by its old name");
            Apply(new UnlockFeatureCommand("service.education_secondary"));
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.EducationSecondary), Is.True);
            Apply(new UnlockFeatureCommand(Features.EducationPrimary));
            Assert.That(RulesStateAccess.IsUnlocked(Em, "service.education_primary"), Is.True);
        }

        [Test]
        public void ACareerLocksSchoolsUntilTheirStep()
        {
            Apply(new BeginRulesCommand(UnlockMode.CareerUnlocks, CareerMilestones.LockedAtStart()));
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Service("education.primary")), Is.False);
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Service("education.secondary")), Is.False);
            Apply(new CareerMilestoneCommand("small-town"));
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Service("education.primary")), Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(Em, Features.Service("education.secondary")), Is.False);
        }

        /// <summary>A save from before #1583 holds the locks under the old names, which nothing followed: the town may have schools, so they stay open in it.</summary>
        [Test]
        public void AnOlderSaveKeepsItsSchoolsOpen()
        {
            Entity e = RulesStateAccess.GetOrCreate(Em);
            Em.SetComponentData(e, new RulesState { Mode = UnlockMode.CareerUnlocks });
            foreach (string id in new[] { "service.police", "service.education_primary", "service.education_secondary" })
            {
                Em.GetBuffer<LockedFeature>(e).Add(new LockedFeature { Id = new Unity.Collections.FixedString64Bytes(id) });
            }

            using var loaded = new World("Loaded rules");
            EntityManager em = loaded.EntityManager;
            Restore(em, Capture(Em, new RulesSaveSection()), new RulesSaveSection());
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.Police), Is.False, "a lock that held stays");
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.EducationPrimary), Is.True);
            Assert.That(RulesStateAccess.IsUnlocked(em, Features.EducationSecondary), Is.True);
        }

        static byte[] RulesBytes(EntityManager em) => Capture(em, new RulesSaveSection()).Single(c => c.Id == "rules.state").Data;

        // ---------- #69: proposals' payloads ----------

        static PoliticsWorld StartPolitics(SimpleRules rules)
        {
            PoliticsSession.Services.Voters = new StubVoters { Count = () => 400, Seed = 5 };
            PoliticsWorld w = PoliticsSession.Start(rules, 42, Start);
            w.StepDay(Start);
            return w;
        }

        /// <summary>Gives the player's party partners until its votes pass (as in PoliticsModelTests).</summary>
        static void GoverningMajority(PoliticsWorld w)
        {
            foreach (Party p in w.Parties.OrderBy(p => p.Ideology.DistanceTo(w.PlayerParty.Ideology)))
            {
                if (w.CoalitionHasMajority) break;
                if (!p.IsPlayer)
                {
                    p.Ideology = w.PlayerParty.Ideology; // of one mind with the player: any party would join (issue #1790)
                    w.ProposeCoalition(p.Id, out _);
                }
            }
        }

        /// <summary>Plays days until the proposal is decided, carrying out what is enacted as <see cref="PoliticsSystem"/> does.</summary>
        void RunUntilDecided(PoliticsWorld w, Proposal p)
        {
            w.Enacted += enacted =>
            {
                if (enacted.Payload is ISimCommand command)
                {
                    Apply(command);
                }
            };

            for (int i = 0; i < 60 && p.IsOpen; i++)
            {
                w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
            }

            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Enacted));
        }

        [Test]
        public void ATransitLineProposedBeforeASaveOpensWhenApprovedAfterTheLoad()
        {
            Apply(new BuildRoadCommand(Bezier3.Line(new float3(-300, 0, 0), new float3(300, 0, 0)),
                Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)));
            float3 Placed(string type, float3 at, float yaw = 0f)
            {
                var c = new PlaceTransportFacilityCommand(type, at, yaw, 0, editor: false);
                Apply(c);
                Assert.That(c.Placed, Is.Not.EqualTo(Entity.Null), c.Reason);
                return Em.GetComponentData<TransportFacility>(c.Placed).Position;
            }

            float3 depot = Placed("bus.depot", new float3(0, 0, 60), math.PI);
            float3 a = Placed("bus.stop", new float3(-150, 0, 15));
            float3 b = Placed("bus.stop", new float3(150, 0, -15));

            var rules = new SimpleRules();
            rules.Approvals[Decisions.TransitLine] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            PoliticsWorld w = StartPolitics(rules);
            GoverningMajority(w);
            var line = new AddBusLineCommand(depot, new[] { a, b }, 2, 15f, editor: false, kind: Core.Transit.TransitMode.Bus);
            Apply(line);
            Assert.That(line.Proposed, Is.True);
            int proposalId = w.Proposals.Single(p => p.Kind == Decisions.TransitLine).Id;

            // Saved and loaded: the payload comes back through the politics section. (The
            // roads, depot and stops stay in this world; their own sections save them.)
            List<SaveChunk> chunks = Capture(Em, new PoliticsSaveSection());
            PoliticsSession.EndGame();
            using (var scratch = new World("Loaded politics"))
            {
                Restore(scratch.EntityManager, chunks, new PoliticsSaveSection());
            }

            PoliticsWorld loaded = PoliticsSession.Start(rules, 42, Start);
            Assert.That(loaded, Is.Not.SameAs(w));
            Assert.That(loaded.LoadWarnings, Is.Empty);
            Proposal p = loaded.Proposal(proposalId);
            var kept = p.Payload as AddBusLineCommand;
            Assert.That(kept, Is.Not.Null, "the line's command was saved");
            Assert.That(kept.Approved, Is.True);
            Assert.That(kept.Depot, Is.EqualTo(depot));
            Assert.That(kept.Stops, Is.EqualTo(new[] { a, b }));
            Assert.That(kept.Buses, Is.EqualTo(2));
            Assert.That(kept.Kind, Is.EqualTo(Core.Transit.TransitMode.Bus), "the kind chosen in the line tool is kept");
            Assert.That(TransportEditor.Lines(Em), Is.Empty, "nothing opens before the vote");

            RunUntilDecided(loaded, p);
            Assert.That(kept.Line, Is.Not.EqualTo(Entity.Null), kept.Reason);
            Assert.That(TransportEditor.Lines(Em).Count, Is.EqualTo(1), "approved after the load, the line opens");
        }

        [Test]
        public void ALineProposalSavedBeforeLineKindsLoadsAsAutomatic()
        {
            // Layout 1 of "transport.line": depot, stops, buses, radius, editor, approved; no kind byte.
            var bytes = new System.IO.MemoryStream();
            using (var o = new System.IO.BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
            {
                foreach (float v in new[] { 1f, 0f, 2f }) o.Write(v);
                o.Write(2);
                foreach (float v in new[] { 10f, 0f, 0f, 20f, 0f, 0f }) o.Write(v);
                o.Write(3);
                o.Write(15f);
                o.Write(false);
                o.Write(true);
            }

            bytes.Position = 0;
            var old = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new System.IO.BinaryReader(bytes));
            Assert.That(old.Buses, Is.EqualTo(3));
            Assert.That(old.Approved, Is.True);
            Assert.That(old.Kind, Is.Null);

            // Layout 2 keeps a chosen kind.
            var metro = new AddBusLineCommand(new float3(1, 0, 2), new[] { new float3(10, 0, 0), new float3(20, 0, 0) }, 3, 15f, false, kind: Core.Transit.TransitMode.Metro);
            var written = new System.IO.MemoryStream();
            using (var o = new System.IO.BinaryWriter(written, System.Text.Encoding.UTF8, true))
            {
                metro.WritePayload(o);
            }

            written.Position = 0;
            var back = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new System.IO.BinaryReader(written));
            Assert.That(back.Kind, Is.EqualTo(Core.Transit.TransitMode.Metro));
            Assert.That(back.Stops, Is.EqualTo(metro.Stops));
        }

        /// <summary>The bytes the version 19 reader expects after a version 18 save: no transfers yet, nobody else asked, no partners, nobody who left, no matters (#1789, #1790, #1794, #1796).</summary>
        [Test]
        public void AVersion18SaveOfPoliticsIsBroughtUpWithEmptyBlocks()
        {
            int newest = new PoliticsSaveSection().Version;
            var saved = new SaveChunk("politics", 18, new byte[] { 1, 7, 7 });
            Assert.That(SaveMigrations.UpgradeSection(saved, newest), Is.EqualTo(newest));
            Assert.That(saved.Data, Is.EqualTo(new byte[] { 1, 7, 7 }.Concat(new byte[PoliticsSaveBytes.EmptyVersion19]).ToArray()));
            var none = new SaveChunk("politics", 18, new byte[] { 0 });
            SaveMigrations.UpgradeSection(none, newest);
            Assert.That(none.Data, Is.EqualTo(new byte[] { 0 }), "politics had not begun");
        }

        [Test]
        public void AskingAgainForAMergerStillBeingDecidedCostsNothing()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            MapSession.Open(map, "merger");
            try
            {
                const byte East = 3;
                var book = new AgreementBook(7);
                AgreementSession.Set(map, book);
                var rules = new SimpleRules();
                rules.Approvals[Decisions.Merger] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
                PoliticsWorld w = StartPolitics(rules);
                Proposal open = w.Submit(PlayerRequests.Merger(w.PlayerPartyId, "East", East, 1_000, new MergeNeighbourCommand(East, approved: true)));
                Assert.That(open.IsOpen, Is.True);
                int before = book.Relations(East);
                var again = new MergeNeighbourCommand(East);
                Apply(again);
                Assert.That(again.Proposed, Is.True);
                Assert.That(book.Relations(East), Is.EqualTo(before));
            }
            finally
            {
                AgreementSession.Clear();
                NeighbourSession.Clear();
                MapSession.Close();
            }
        }

        [Test]
        public void AskingANeighbourToMergeCostsRelationsUnlessTheCityWouldNotHearOfIt()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            MapSession.Open(map, "merger");
            try
            {
                const byte East = 3;
                var book = new AgreementBook(7);
                AgreementSession.Set(map, book);
                PoliticsWorld w = StartPolitics(new SimpleRules());
                int before = book.Relations(East);
                Apply(new MergeNeighbourCommand(East));
                Assert.That(book.Relations(East), Is.EqualTo(before + AgreementBook.AskedForLandRelations), "asking costs, whatever the answer (#1789)");

                Proposal merger = w.Proposals.FirstOrDefault(p => p.Kind == Decisions.Merger) ?? w.Submit(PlayerRequests.Merger(w.PlayerPartyId, "East", East, 1_000, null));
                merger.Stage = ProposalStage.Rejected;
                merger.SettledDay = w.Day;
                before = book.Relations(East);
                Apply(new MergeNeighbourCommand(East));
                Assert.That(book.Relations(East), Is.EqualTo(before), "the neighbour is not asked for what waits in the city");
                var waiting = new MergeNeighbourCommand(East);
                Apply(waiting);
                Assert.That(waiting.Proposed, Is.False, "turned down: not on its way");
                Assert.That(waiting.Error, Is.Not.Null);
            }
            finally
            {
                AgreementSession.Clear();
                NeighbourSession.Clear();
                MapSession.Close();
            }
        }

        static GovernanceDefinition TownWithAVotedAdjoint()
        {
            static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);
            static IReadOnlyList<object> List(params object[] items) => items;
            return GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "pm"), ("level", "nation"), ("head", true), ("playable", "god_mode"), ("permissions", List("state.*"))),
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                        ("permissions", List("politics.*", "team.*", "finance.budget"))),
                    Map(("id", "adjoint"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("appointment_vote", true),
                        ("permissions", List("politics.vote"))),
                    Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true),
                        ("max_holders", 21.0), ("permissions", List("politics.vote"))))),
                ("opposition_office", "councillor")), "test"), "test");
        }

        [Test]
        public void AnAppointmentPutToTheVoteBeforeASaveIsMadeWhenApprovedAfterTheLoad()
        {
            const int Friend = 1;
            GovernanceDefinition town = TownWithAVotedAdjoint();
            GovernanceSession.Start(town, VacancyPolicy.AppointerActs).SyncElection(GovernanceActors.LocalPlayer, true);
            var rules = new SimpleRules();
            rules.Approvals[GovernanceDecisions.Appointment] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            PoliticsWorld w = StartPolitics(rules);
            GoverningMajority(w);

            var appoint = new AppointCommand("adjoint", Friend);
            Apply(appoint);
            Assert.That(appoint.Error, Is.Null);
            Assert.That(GovernanceSession.Current.IsVacant("adjoint"), Is.True, "nothing changes before the vote");
            Proposal put = w.Proposals.Single(p => p.Kind == GovernanceDecisions.Appointment);
            Assert.That(put.Matter.SameAs(ProposalMatter.Office("adjoint", 0, Friend)), Is.True, "it says whom it is about (#1789)");
            int proposalId = put.Id;

            List<SaveChunk> chunks = Capture(Em, new PoliticsSaveSection(), new GovernanceSaveSection());
            PoliticsSession.EndGame();
            GovernanceSession.EndGame();
            using (var scratch = new World("Loaded politics"))
            {
                Restore(scratch.EntityManager, chunks, new PoliticsSaveSection(), new GovernanceSaveSection());
            }

            GovernanceState government = GovernanceSession.Start(town, VacancyPolicy.AppointerActs);
            PoliticsWorld loaded = PoliticsSession.Start(rules, 42, Start);
            Proposal p = loaded.Proposal(proposalId);
            var kept = p.Payload as AppointCommand;
            Assert.That(kept, Is.Not.Null, "the appointment was saved");
            Assert.That(kept.Approved, Is.True);
            Assert.That(kept.Issuer, Is.EqualTo(GovernanceActors.LocalPlayer));
            Assert.That(kept.Office, Is.EqualTo("adjoint"));
            Assert.That(kept.Target, Is.EqualTo(Friend));

            RunUntilDecided(loaded, p);
            Assert.That(kept.Error, Is.Null);
            Assert.That(government.Holds(Friend, "adjoint"), Is.True, "approved after the load, the adjoint takes office");
        }
    }
}
