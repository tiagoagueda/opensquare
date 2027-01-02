using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>The mayor's legacy across terms (issue #656) and the goals of an opposition (issue #764).</summary>
    public class MayorLegacyTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public int Tax = 40;
            public long MoneyCents => 0;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 700;
            public int TaxRateBp(string taxId) => Tax;
        }

        static PoliticsServices Services() => new PoliticsServices { Voters = new StubVoters { Count = () => 1_500, Seed = 3 }, City = new City() };

        static PoliticsWorld World()
        {
            var w = new PoliticsWorld(new SimpleRules(), Services(), 3, Start, new PoliticsSetup());
            w.StepDay(Start);
            return w;
        }

        static void RunDays(PoliticsWorld w, int days)
        {
            for (int i = 0; i < days; i++) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
        }

        static void RunToElection(PoliticsWorld w)
        {
            int held = w.Elections.Count;
            while (w.Elections.Count == held) RunDays(w, 1);
        }

        /// <summary>The player's party goes where nobody follows it: trust alone does not lose a town (issue #1789).</summary>
        static void Forsake(PoliticsWorld w)
        {
            w.PlayerParty.Ideology = new Ideology(100, -100, 100, -100);
            foreach (Party p in w.Parties) p.TrustBp = p.IsPlayer ? 0 : 10_000;
        }

        /// <summary>The next election goes against the player.</summary>
        static void Lose(PoliticsWorld w)
        {
            Forsake(w);
            RunToElection(w);
            Assert.That(w.PlayerIsMayor, Is.False, "the player should have lost");
        }

        static void Win(PoliticsWorld w)
        {
            w.PlayerKeepsOffice = true;
            RunToElection(w);
            w.PlayerKeepsOffice = false;
        }

        static byte[] Save(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes)) w.Write(o);
            return bytes.ToArray();
        }

        static PoliticsWorld Load(byte[] saved, int version = PoliticsWorld.SaveVersion)
        {
            using var reader = new BinaryReader(new MemoryStream(saved));
            return PoliticsWorld.Read(reader, new SimpleRules(), Services(), version);
        }

        static string Says(TermRecord t) =>
            $"{t.StartDay} {t.EndDay} {t.PartyId} {t.ApprovalBp} {t.BestApprovalBp} {t.EndApprovalBp} {t.Kept} {t.Broken} {t.How}";

        [Test]
        public void ANewTownHasOneTermUnderWay()
        {
            PoliticsWorld w = World();
            RunDays(w, 70);
            Assert.That(w.FinishedTerms, Is.Empty);
            TermRecord now = w.LegacyTerms().Single();
            Assert.That(now.How, Is.EqualTo(TermEnd.Ongoing));
            Assert.That(now.PartyId, Is.EqualTo(w.PlayerPartyId));
            Assert.That(now.StartDay, Is.EqualTo(GameCalendar.DayNumber(Start)));
            Assert.That(now.EndDay, Is.EqualTo(w.Day));
            Assert.That(now.ApprovalBp, Is.InRange(1, 10_000));
            Assert.That(now.BestApprovalBp, Is.GreaterThanOrEqualTo(now.ApprovalBp));
            Assert.That(w.WinBackGoals(), Is.Empty, "no way back is needed in office");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryElectionPutsATermOnRecordAndAReturnIsAComeback()
        {
            PoliticsWorld w = World();
            Lose(w);
            Win(w);
            Win(w);
            Assert.That(w.FinishedTerms.Count, Is.EqualTo(3));
            Assert.That(w.FinishedTerms.All(t => t.How == TermEnd.Election), Is.True);
            Assert.That(w.FinishedTerms[1].PartyId, Is.Not.EqualTo(w.PlayerPartyId));
            Assert.That(w.FinishedTerms[1].StartDay, Is.EqualTo(w.FinishedTerms[0].EndDay));
            List<TermRecord> all = w.LegacyTerms();
            Assert.That(all.Select((t, i) => MayorLegacy.IsComeback(all, i, w.PlayerPartyId)), Is.EqualTo(new[] { false, false, true, false }));
            LegacySummary s = MayorLegacy.Summarise(all, w.PlayerPartyId, null);
            Assert.That(s.Terms, Is.EqualTo(3));
            Assert.That(s.Comebacks, Is.EqualTo(1));
        }

        /// <summary>A lost motion cannot be tabled again and again for the news of it (issue #1796).</summary>
        [Test]
        public void APartyTablesOneMotionOfNoConfidenceAYear()
        {
            PoliticsWorld w = World();
            RunDays(w, 40);
            w.PlayerKeepsOffice = true; // whatever the parties think of the mayor: trust alone no longer saves one (issue #1789)
            Proposal motion = w.TableNoConfidence(1);
            Assert.That(motion, Is.Not.Null);
            long tabled = w.Day;
            for (int i = 0; i < 200 && motion.IsOpen; i++) RunDays(w, 1);
            Assert.That(motion.Stage, Is.EqualTo(ProposalStage.Rejected), "the mayor survives");
            w.PlayerKeepsOffice = false;
            Assert.That(w.TableNoConfidence(1), Is.Null);
            Assert.That(Load(Save(w)).TableNoConfidence(1), Is.Null, "nor by loading the game");
            Assert.That(w.TabledNoConfidenceLately(2), Is.False, "another party still may");

            // A busy town: more proposals settled since than the settled history keeps do not push the motion out.
            for (int n = 0; n < PoliticsWorld.MaxSettledHistory + 20; n++) w.Submit(PlayerRequests.Fee(w.PlayerPartyId, "waste", "Waste collection", 1_000, 1_001 + n, null));
            RunDays(w, (int)(tabled + PoliticsWorld.NoConfidenceIntervalDays - 1 - w.Day));
            Assert.That(w.TabledNoConfidenceLately(1), Is.True, "on the last day of the year");
            RunDays(w, 1);
            Assert.That(w.TabledNoConfidenceLately(1), Is.False, "a year later it may again");
        }

        [Test]
        public void AMotionOfNoConfidenceEndsTheTerm()
        {
            PoliticsWorld w = World();
            RunDays(w, 40);
            Forsake(w);
            RunDays(w, 8); // every household is asked again within a week
            Proposal motion = w.TableNoConfidence(1);
            Assert.That(motion, Is.Not.Null);
            for (int i = 0; i < 200 && motion.IsOpen; i++) RunDays(w, 1);
            Assert.That(w.PlayerIsMayor, Is.False, "the motion should have passed");
            Assert.That(w.Elections, Is.Empty);
            TermRecord ended = w.FinishedTerms.Single();
            Assert.That(ended.How, Is.EqualTo(TermEnd.NoConfidence));
            Assert.That(ended.PartyId, Is.EqualTo(w.PlayerPartyId));
            Assert.That(ended.StartDay, Is.EqualTo(GameCalendar.DayNumber(Start)));
            Assert.That(w.CurrentTerm().StartDay, Is.EqualTo(ended.EndDay));
            Assert.That(w.CurrentTerm().PartyId, Is.EqualTo(w.MayorPartyId));
            Assert.That(w.WinBackGoals(), Is.Not.Empty);
            Assert.That(Load(Save(w)).LegacyTerms().Select(Says), Is.EqualTo(w.LegacyTerms().Select(Says)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ATermCountsThePromisesJudgedInIt()
        {
            PoliticsWorld w = World();
            while (!w.InCampaign) RunDays(w, 1);
            PromiseSpec park = PromiseCatalog.General[0];
            Assert.That(w.MakePromise(park, out string reason), Is.True, reason);
            Win(w);
            Assert.That(w.CurrentTerm().Kept + w.CurrentTerm().Broken, Is.Zero);
            w.ReportBuilt("park");
            RunDays(w, 2);
            Assert.That(w.CurrentTerm().Kept, Is.EqualTo(1));
            Win(w);
            Assert.That(w.FinishedTerms[0].Kept, Is.Zero);
            Assert.That(w.FinishedTerms[1].Kept, Is.EqualTo(1));
            Assert.That(MayorLegacy.Summarise(w.LegacyTerms(), w.PlayerPartyId, null).KeptShareBp, Is.EqualTo(10_000));
        }

        [Test]
        public void LandmarksAreTheBigBuildsOfTheTerm()
        {
            static ChronicleEvent Built(long day, ChronicleKind kind = ChronicleKind.BigBuild) =>
                new ChronicleEvent { CalendarMs = day * GameCalendar.MsPerDay + 1, Kind = kind, Name = "services", Place = string.Empty };

            var events = new List<ChronicleEvent> { Built(5), Built(10), Built(15, ChronicleKind.Opening), Built(20) };
            var first = new TermRecord { StartDay = TermRecord.UnknownDay, EndDay = 10, PartyId = 0, How = TermEnd.Election };
            var second = new TermRecord { StartDay = 10, EndDay = 20, PartyId = 0, How = TermEnd.Ongoing };
            Assert.That(MayorLegacy.Landmarks(events, first).Count, Is.EqualTo(1), "the day a term ends belongs to the next");
            Assert.That(MayorLegacy.Landmarks(events, second).Count, Is.EqualTo(2), "the term under way counts today's");
            Assert.That(MayorLegacy.Summarise(new[] { first, second }, 0, events).Landmarks, Is.EqualTo(3));
            Assert.That(MayorLegacy.Summarise(new[] { first, second }, 1, events).Terms, Is.Zero);
        }

        [Test]
        public void TermsAreSaved()
        {
            PoliticsWorld w = World();
            Lose(w);
            RunDays(w, 100);
            byte[] saved = Save(w);
            PoliticsWorld b = Load(saved);
            Assert.That(Save(b), Is.EqualTo(saved));
            Assert.That(b.LegacyTerms().Select(Says), Is.EqualTo(w.LegacyTerms().Select(Says)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AnOlderSaveWorksItsTermsOutFromItsElections()
        {
            PoliticsWorld w = World();
            Lose(w);
            Win(w);
            RunDays(w, 70);
            byte[] current = Save(w);
            using var tail = new MemoryStream();
            using (var o = new BinaryWriter(tail)) w.WriteLegacy(o);
            byte[] older = current.Take(current.Length - PoliticsSaveBytes.Version19(w) - (int)tail.ToArray().Length).ToArray();
            PoliticsWorld b = Load(older, 16);
            Assert.That(b.FinishedTerms.Count, Is.EqualTo(2));
            Assert.That(b.FinishedTerms.Select(t => t.PartyId), Is.EqualTo(w.FinishedTerms.Select(t => t.PartyId)));
            Assert.That(b.FinishedTerms[0].StartDay, Is.EqualTo(TermRecord.UnknownDay), "from before records");
            Assert.That(b.FinishedTerms[1].StartDay, Is.EqualTo(w.FinishedTerms[1].StartDay));
            Assert.That(b.CurrentTerm().StartDay, Is.EqualTo(w.CurrentTerm().StartDay));
            Assert.That(b.CurrentTerm().ApprovalBp, Is.InRange(1, 10_000));

            // The save section's migration appends the block's flag alone (and version 19's empty blocks), which reads the same.
            PoliticsWorld c = Load(older.Concat(new byte[1 + PoliticsSaveBytes.EmptyVersion19]).ToArray());
            Assert.That(c.LegacyTerms().Select(Says), Is.EqualTo(b.LegacyTerms().Select(Says)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AnOlderSaveWithADamagedElectionStillLoadsAndSaves()
        {
            PoliticsWorld w = World();
            Win(w);
            Win(w);
            w.Elections[0].MayorParty = 99;
            using var tail = new MemoryStream();
            using (var o = new BinaryWriter(tail)) w.WriteLegacy(o);
            byte[] current = Save(w);
            PoliticsWorld b = Load(current.Take(current.Length - PoliticsSaveBytes.Version19(w) - tail.ToArray().Length).ToArray(), 16);
            Assert.That(b.LegacyTerms().All(t => t.PartyId >= 0 && t.PartyId < b.Parties.Count), Is.True);
            Assert.DoesNotThrow(() => Load(Save(b)));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheOppositionHasGoalsItCanMeet()
        {
            PoliticsWorld w = World();
            Lose(w);
            RunDays(w, 14);
            Dictionary<WinBackKind, WinBackGoal> goals = w.WinBackGoals().ToDictionary(g => g.Kind);
            Assert.That(goals.Keys, Is.EquivalentTo(new[] { WinBackKind.Polls, WinBackKind.Petition, WinBackKind.Promises, WinBackKind.Endorsement }));
            Assert.That(goals[WinBackKind.Petition].Met, Is.False);
            Assert.That(goals[WinBackKind.Petition].ProgressBp, Is.Zero);
            Assert.That(goals[WinBackKind.Polls].Have, Is.LessThanOrEqualTo(goals[WinBackKind.Polls].Need));
            Assert.That(goals[WinBackKind.Polls].ProgressBp, Is.LessThan(10_000));

            Proposal target = w.Submit(new ProposalRequest { Kind = Decisions.NoConfidence, Title = "No confidence in the mayor", SponsorParty = w.MayorPartyId });
            Assert.That(w.StartPetition(target.Id), Is.True);
            Assert.That(w.WinBackGoals().Single(g => g.Kind == WinBackKind.Petition).Met, Is.True);
            Assert.That(Load(Save(w)).WinBackGoals().Single(g => g.Kind == WinBackKind.Petition).Met, Is.True, "saved");

            while (!w.InCampaign) RunDays(w, 1);
            foreach (PromiseSpec option in w.PromiseOptions().Take(PoliticsWorld.MaxCampaignPromises))
            {
                Assert.That(w.MakePromise(option, out string reason), Is.True, reason);
            }

            Assert.That(w.WinBackGoals().Single(g => g.Kind == WinBackKind.Promises).Met, Is.True);
            foreach (InterestGroup g in w.Groups) g.EndorsedParty = w.PlayerPartyId;
            Assert.That(w.WinBackGoals().Single(g => g.Kind == WinBackKind.Endorsement).Met, Is.True);

            Win(w);
            Assert.That(w.WinBackGoals(), Is.Empty);
        }
    }
}
