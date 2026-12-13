using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Net;
using NetKind = OpenSquare.Core.Net.SessionKind;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The multiplayer session findings of #1069 (and #1078's desync section
    /// ids): section ids a peer sends cannot forge report lines or fill the
    /// screen (F41), a name cannot pass for another player's (F40), a joiner
    /// does not dial whatever a game names (F57), and Remove puts a player out
    /// (F59). Plain C#; runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class MultiplayerSessionGuardTests
    {
        // ---------------------------------------------------------------- F41, #1078: section ids

        static SectionHashSet Own(long turn, params (string id, ulong hash)[] sections) =>
            new SectionHashSet(turn, sections.Select(s => new NetSectionHash(s.id, s.hash)));

        static DesyncFinding Find(SectionHashSet mine, IReadOnlyList<NetSectionHash> theirs)
        {
            var t = new DesyncTracker(() => 0) { LocalPlayer = 0, Coordinator = 0, Members = () => new[] { 0, 1 } };
            DesyncFinding found = null;
            t.Found += f => found = f;
            t.OwnHash(mine);
            t.PeerHash(1, mine.Turn, mine.Combined ^ 1);
            t.PeerSections(1, mine.Turn, theirs);
            t.Update();
            Assert.That(found, Is.Not.Null);
            return found;
        }

        [Test]
        public void APeersSectionIdsCannotForgeLinesOfTheReport()
        {
            SectionHashSet mine = Own(9, ("core.clock", 1), ("people.households", 2));
            const string forged = "x\n[hashes]\nplayer 0 (Host): 0000000000000000 diverged";
            var theirs = new List<NetSectionHash> { new NetSectionHash("core.clock", 1), new NetSectionHash("people.households", 3), new NetSectionHash(forged, 4) };
            for (int i = 0; i < 40; i++) theirs.Add(new NetSectionHash("mod.junk" + i, 5));

            DesyncFinding f = Find(mine, theirs);
            Assert.That(f.DifferingByPlayer[1], Is.EqualTo(new[] { "people.households" }), "only ids this machine hashes itself are named");
            Assert.That(f.UnnamedDiffering, Is.EqualTo(41), "the others are counted");
            Assert.That(f.Sections[1].Select(s => s.Id), Is.EquivalentTo(new[] { "core.clock", "people.households" }));

            var report = new DesyncReport { Finding = f, TimeUtc = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc) };
            string[] lines = report.Format().Split('\n');
            Assert.That(lines, Has.Member("sections that differ: people.households and 41 more"));
            Assert.That(lines.Count(l => l == "[hashes]"), Is.EqualTo(1), "no forged block");
            Assert.That(lines.Any(l => l.StartsWith("player 0 (Host)", StringComparison.Ordinal)), Is.False, "no forged line");
            Assert.That(DesyncReport.DifferingText(f), Does.Not.Contain("\n"));
        }

        [Test]
        public void ADesyncNamesAtMostADozenSections()
        {
            var mine = new List<(string, ulong)>();
            var theirs = new List<NetSectionHash>();
            for (int i = 0; i < 30; i++)
            {
                string id = "test.s" + i.ToString("D2");
                mine.Add((id, (ulong)i));
                theirs.Add(new NetSectionHash(id, (ulong)i + 100));
            }

            DesyncFinding f = Find(Own(19, mine.ToArray()), theirs);
            List<string> shown = f.ShownDiffering(out int more);
            Assert.That(shown.Count, Is.EqualTo(DesyncSections.MaxNamed));
            Assert.That(more, Is.EqualTo(30 - DesyncSections.MaxNamed));
            Assert.That(DesyncReport.DifferingText(f), Does.EndWith(" and 18 more"));
        }

        [Test]
        public void OnlyIdsMadeLikeTheGamesOwnAreNamed()
        {
            Assert.That(DesyncSections.IsWellFormed("core.clock"), Is.True);
            Assert.That(DesyncSections.IsWellFormed("disasters.coastal-flood"), Is.True);
            Assert.That(DesyncSections.IsWellFormed("economy.budget_shares"), Is.True);
            Assert.That(DesyncSections.IsWellFormed("manager:metro"), Is.True);
            Assert.That(DesyncSections.IsWellFormed(""), Is.False);
            Assert.That(DesyncSections.IsWellFormed("two words"), Is.False);
            Assert.That(DesyncSections.IsWellFormed("x\ny"), Is.False);
            Assert.That(DesyncSections.IsWellFormed("café"), Is.False);
            Assert.That(DesyncSections.IsWellFormed(new string('a', DesyncSections.MaxIdChars + 1)), Is.False);
        }

        // ---------------------------------------------------------------- F40: one name, one player

        static LobbyState AnaAndRui()
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (LobbyState.GovernedMunicipality, "") });
            Assert.That(s.Sequence(LobbyChange.Join(0, 1, "Rui")), Is.Null);
            return s;
        }

        [Test]
        public void APlayerCannotTakeAnothersNameOrOneThatLooksTheSame()
        {
            LobbyState s = AnaAndRui();
            Assert.That(s.Sequence(LobbyChange.Rename(1, 1, "ana")), Is.EqualTo("Another player already has that name."), "case ignored");
            Assert.That(s.Sequence(LobbyChange.Rename(1, 1, "Ａｎａ")), Is.Not.Null, "full-width letters are the same name");
            Assert.That(s.Sequence(LobbyChange.Rename(1, 1, "A​na")), Is.Not.Null, "an invisible character is refused");
            Assert.That(s.Sequence(LobbyChange.Rename(1, 1, "A‮na")), Is.Not.Null);
            Assert.That(s.Sequence(LobbyChange.Rename(1, 1, "Rui Ana")), Is.Null);
            Assert.That(s.Sequence(LobbyChange.Rename(0, 0, "Ana")), Is.Null, "a player keeps their own name");
            Assert.That(s.Sequence(LobbyChange.Join(0, 2, "ANA")), Is.Not.Null, "nor is anyone admitted under it");

            // The coordinator admits a second Ana under another name.
            Assert.That(s.FreeName("Ana", 2), Is.EqualTo("Ana 3"));
            Assert.That(s.FreeName("  ", 2), Is.EqualTo("Player 3"));
            Assert.That(s.FreeName("Eva", 2), Is.EqualTo("Eva"));
        }

        [Test]
        public void AMessageByNameGoesToTheOnePlayerWithThatName()
        {
            LobbyState s = AnaAndRui();
            Assert.That(ChatMute.Find(s, "ＡＮＡ").Number, Is.EqualTo(0));
            Assert.That(ChatMute.Resolve(s, "rui", out bool ambiguous).Number, Is.EqualTo(1));
            Assert.That(ambiguous, Is.False);
            Assert.That(ChatMute.Resolve(s, "Eva", out ambiguous), Is.Null);
        }

        sealed class OneLink : ILobbyLink
        {
            public readonly List<LobbyMember> Heard = new List<LobbyMember>();
            public readonly List<int> Removed = new List<int>();
            public LobbySessionKind Kind => LobbySessionKind.Mesh;
            public int LocalPlayer => 0;
            public int Coordinator => 0;
            public IReadOnlyList<LobbyMember> Members => Heard;
            public event Action<int, byte[]> Received;
            public void Send(byte[] data) { }
            public void Remove(int player) => Removed.Add(player);
            public void Hear(int from, byte[] data) => Received?.Invoke(from, data);
        }

        [Test]
        public void TheCoordinatorAdmitsASecondAnaUnderAnotherName()
        {
            var link = new OneLink();
            link.Heard.Add(new LobbyMember { Number = 0, Name = "Ana", Connected = true });
            link.Heard.Add(new LobbyMember { Number = 2, Name = "ana", Connected = true });
            var c = new LobbyController(link, LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (LobbyState.GovernedMunicipality, "") }), () => 0);
            c.Poll();
            Assert.That(c.State.Player(2).Name, Is.EqualTo("ana 3"));
        }

        // ---------------------------------------------------------------- F59: Remove removes

        [Test]
        public void ARemovedPlayerIsNotLetBackInNorHeard()
        {
            var link = new OneLink();
            link.Heard.Add(new LobbyMember { Number = 0, Name = "Ana", Connected = true });
            var rui = new LobbyMember { Number = 1, Name = "Rui", Connected = true };
            link.Heard.Add(rui);
            long now = 0;
            var c = new LobbyController(link, LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (LobbyState.GovernedMunicipality, "") }), () => now);
            c.Poll();
            Assert.That(c.State.Player(1), Is.Not.Null);

            Assert.That(c.Request(LobbyChange.Remove(0, 1)), Is.Null);
            Assert.That(link.Removed, Is.EqualTo(new[] { 1 }), "the session is told");
            for (int i = 0; i < 5; i++) c.Poll();
            Assert.That(c.State.Player(1), Is.Null, "the next poll does not admit them again");
            Assert.That(c.IsKeptOut(1), Is.True);

            link.Hear(1, ChatWire.Write("still here"));
            Assert.That(c.Chat.Messages, Is.Empty, "nor is their chat shown");

            // Their link closes: the number is the session's to give again.
            rui.Connected = false;
            c.Poll();
            Assert.That(c.IsKeptOut(1), Is.False);
            rui.Connected = true;
            c.Poll();
            Assert.That(c.State.Player(1), Is.Not.Null, "someone the session admits afresh comes in");
        }

        long m_Now;
        LoopbackNetwork m_Net;
        readonly List<(LockstepSession s, LobbyController c)> m_Machines = new List<(LockstepSession, LobbyController)>();

        [SetUp]
        public void SetUp()
        {
            m_Now = 1000;
            m_Net = new LoopbackNetwork();
            m_Machines.Clear();
        }

        long Clock() => m_Now;

        static SessionSettings Settings(NetKind kind) => new SessionSettings { Kind = kind, TimeoutMs = 3000, HeartbeatMs = 250 };

        static LocalIdentity Me(string name) => new LocalIdentity { PlayerName = name, GameVersion = "0.1.0", ModSetDigest = new byte[] { 7, 7 } };

        LobbyController Add(LockstepSession s, bool created)
        {
            var link = new LockstepLobbyLink(s);
            LobbyState initial = created
                ? LobbyState.Create(link.Kind, s.Players.FirstOrDefault().Name ?? "Host", new[] { (LobbyState.GovernedMunicipality, "") }, creatorNumber: Math.Max(0, link.LocalPlayer))
                : null;
            var c = new LobbyController(link, initial, Clock);
            m_Machines.Add((s, c));
            return c;
        }

        void Step()
        {
            m_Now += 33;
            foreach ((LockstepSession s, LobbyController c) in m_Machines.ToList())
            {
                if (s.Phase == SessionPhase.Ended) continue;
                s.Poll();
                foreach (int p in s.SnapshotRequests.ToArray()) s.SendSnapshot(p, new byte[] { 1 });
                s.TryTakeSnapshot(out _, out _);
                while (s.TryRunTick(out _, out _))
                {
                    if (s.Phase == SessionPhase.Active) break;
                }

                c.Poll();
            }
        }

        void StepUntil(Func<bool> done)
        {
            for (int i = 0; i < 3000 && !done(); i++) Step();
            Assert.That(done(), Is.True, "not reached in time");
        }

        [Test]
        public void TheHostOfAServerGameRemovesAPlayerForGood()
        {
            LockstepSession sa = LockstepSession.Create(Settings(NetKind.Star), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LockstepSession sb = LockstepSession.Join("a:1", Me("Rui"), m_Net.Host("b"), null, LockstepSession.NoPlayer, null, Clock);
            LobbyController b = Add(sb, false);
            StepUntil(() => b.State != null && a.State.Players.Count(p => p.Connected) == 2);
            int rui = b.LocalPlayer;
            byte[] token = sb.RejoinToken;

            Assert.That(a.Request(LobbyChange.Remove(a.LocalPlayer, rui)), Is.Null);
            StepUntil(() => sb.Phase == SessionPhase.Ended);
            Assert.That(sb.EndReason, Is.EqualTo(SessionEndReason.Dropped), "told, and put out");
            for (int i = 0; i < 30; i++) Step();
            Assert.That(a.State.Player(rui), Is.Null, "not admitted again");

            // Their old token no longer brings them back as that player.
            LockstepSession again = LockstepSession.Join("a:1", Me("Rui"), m_Net.Host("b2"), null, rui, token, Clock);
            Add(again, false);
            StepUntil(() => again.Phase == SessionPhase.Ended);
            Assert.That(again.EndReason, Is.EqualTo(SessionEndReason.Refused));
            Assert.That(a.State.Player(rui), Is.Null);
        }

        [Test]
        public void TheCoordinatorOfAMeshRemovesAPlayerWhoPlays()
        {
            LockstepSession sa = LockstepSession.Create(Settings(NetKind.Mesh), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LoopbackHost hb = m_Net.Host("b");
            LockstepSession sb = LockstepSession.Join("a:1", Me("Rui"), hb, hb.Listen(0), LockstepSession.NoPlayer, null, Clock);
            LobbyController b = Add(sb, false);
            LoopbackHost hc = m_Net.Host("c");
            LockstepSession sc = LockstepSession.Join("a:1", Me("Eva"), hc, hc.Listen(0), LockstepSession.NoPlayer, null, Clock);
            LobbyController c = Add(sc, false);
            StepUntil(() => a.State.Players.Count(p => p.Connected) == 3 &&
                            m_Machines.All(m => m.s.Phase == SessionPhase.Active && m.s.Players.Count(p => p.Connected) == 3));
            int eva = c.LocalPlayer;

            Assert.That(a.Request(LobbyChange.Remove(a.LocalPlayer, eva)), Is.Null);
            StepUntil(() => sc.Phase == SessionPhase.Ended);
            for (int i = 0; i < 30; i++) Step();
            Assert.That(sa.Phase, Is.EqualTo(SessionPhase.Active), "the others play on");
            Assert.That(sb.Phase, Is.EqualTo(SessionPhase.Active));
            Assert.That(sa.Players.Single(p => p.Player == eva).Connected, Is.False);
            Assert.That(a.State.Player(eva), Is.Null);
            Assert.That(b.State.Player(eva), Is.Null);
        }

        // ---------------------------------------------------------------- F57: addresses a joiner dials

        [Test]
        public void AJoinerDialsOnlyAddressesAGameMayName()
        {
            // A game reached over the internet.
            Assert.That(LockstepSession.PeerAddressRefusal("198.51.100.4:47625", "203.0.113.7"), Is.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("192.168.1.1:47625", "203.0.113.7"), Is.Not.Null, "not the player's own network");
            Assert.That(LockstepSession.PeerAddressRefusal("10.0.0.5:8080", "203.0.113.7"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("127.0.0.1:47625", "203.0.113.7"), Is.Not.Null, "not this machine");
            Assert.That(LockstepSession.PeerAddressRefusal("[::1]:47625", "203.0.113.7"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("198.51.100.4:22", "203.0.113.7"), Is.Not.Null, "not a service's port");
            Assert.That(LockstepSession.PeerAddressRefusal("router.lan:47625", "203.0.113.7"), Is.Not.Null, "not a name");

            // Addresses that are no one machine's.
            Assert.That(LockstepSession.PeerAddressRefusal("0.0.0.0:47625", "192.168.1.2"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("255.255.255.255:47625", "192.168.1.2"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("224.0.0.1:47625", "192.168.1.2"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("[ff02::1]:47625", "192.168.1.2"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("not an address:x", "192.168.1.2"), Is.Not.Null);

            // A game on the local network, or on this machine.
            Assert.That(LockstepSession.PeerAddressRefusal("192.168.1.9:50000", "192.168.1.2"), Is.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("100.64.3.4:47625", "100.64.1.1"), Is.Null, "a VPN's shared addresses");
            Assert.That(LockstepSession.PeerAddressRefusal("127.0.0.1:47625", "192.168.1.2"), Is.Not.Null);
            Assert.That(LockstepSession.PeerAddressRefusal("127.0.0.1:50000", "127.0.0.1"), Is.Null);

            // The in-memory network's machines have names only.
            Assert.That(LockstepSession.PeerAddressRefusal("b:1", "a"), Is.Null);
        }
    }
}
