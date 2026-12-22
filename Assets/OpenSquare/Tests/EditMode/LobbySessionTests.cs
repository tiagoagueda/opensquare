using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>The lobby over real sessions on the in-memory network: a mesh and a server game with a dedicated server.</summary>
    public class LobbySessionTests
    {
        long m_Now = 1000;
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

        static SessionSettings Settings(Core.Net.SessionKind kind) => new SessionSettings { Kind = kind, TimeoutMs = 3000, HeartbeatMs = 250 };

        static LocalIdentity Me(string name) => new LocalIdentity { PlayerName = name, GameVersion = "0.1.0", ModSetDigest = new byte[] { 7, 7 } };

        LobbyController Add(LockstepSession s, bool created)
        {
            var link = new LockstepLobbyLink(s);
            LobbyState initial = null;
            if (created)
            {
                initial = link.Dedicated
                    ? LobbyState.Create(Core.Multiplayer.LobbySessionKind.Server, null, new[] { (LobbyState.GovernedMunicipality, "") }, dedicated: true)
                    : LobbyState.Create(link.Kind, s.Players.FirstOrDefault().Name ?? "Host", new[] { (LobbyState.GovernedMunicipality, "") }, creatorNumber: Math.Max(0, link.LocalPlayer));
            }

            var c = new LobbyController(link, initial, Clock);
            m_Machines.Add((s, c));
            return c;
        }

        void Step()
        {
            m_Now += 33;
            foreach ((LockstepSession s, LobbyController c) in m_Machines)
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

        static bool Alike(params LobbyController[] cs) =>
            cs.All(c => c.State != null) && cs.Skip(1).All(c => c.State.ToBytes().SequenceEqual(cs[0].State.ToBytes()));

        [Test]
        public void AMeshLobbyAgreesOverRealSessions()
        {
            LockstepSession sa = LockstepSession.Create(Settings(Core.Net.SessionKind.Mesh), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LoopbackHost hb = m_Net.Host("b");
            LobbyController b = Add(LockstepSession.Join("a:1", Me("Rui"), hb, hb.Listen(0), LockstepSession.NoPlayer, null, Clock), false);
            LoopbackHost hc = m_Net.Host("c");
            LobbyController c = Add(LockstepSession.Join("a:1", Me("Eva"), hc, hc.Listen(0), LockstepSession.NoPlayer, null, Clock), false);

            StepUntil(() => Alike(a, b, c) && a.State.Players.Count(p => p.Connected) == 3);
            Assert.That(a.State.Player(b.LocalPlayer).Name, Is.EqualTo("Rui"));

            Assert.That(a.Request(LobbyChange.Seat(0, c.LocalPlayer, LobbyState.GovernedMunicipality, "treasurer")), Is.Null);
            Assert.That(b.Request(LobbyChange.SetReady(b.LocalPlayer, true)), Is.Null);
            Assert.That(c.Request(LobbyChange.SetReady(c.LocalPlayer, true)), Is.Null);
            StepUntil(() => Alike(a, b, c) && a.State.CanStart());
            Assert.That(a.StartGame(), Is.Null);
            StepUntil(() => b.Started && c.Started);
            Assert.That(LobbyStart.Plan(c.State, c.LocalPlayer).Roles.Single().Player, Is.EqualTo(c.LocalPlayer));
        }

        static string[] Heard(LobbyController c) => c.Chat.Messages.Select(m => m.Player + " " + m.Name + " (" + m.Role + "): " + m.Text).ToArray();

        [Test]
        public void ChatReachesEveryoneInAMeshWithNamesAndRolesAndCarriesNoCommand()
        {
            LockstepSession sa = LockstepSession.Create(Settings(Core.Net.SessionKind.Mesh), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LoopbackHost hb = m_Net.Host("b");
            LobbyController b = Add(LockstepSession.Join("a:1", Me("Rui"), hb, hb.Listen(0), LockstepSession.NoPlayer, null, Clock), false);
            LoopbackHost hc = m_Net.Host("c");
            LobbyController c = Add(LockstepSession.Join("a:1", Me("Eva"), hc, hc.Listen(0), LockstepSession.NoPlayer, null, Clock), false);
            // The lobby agrees before the two joiners have linked to each other: wait for the whole mesh.
            StepUntil(() => Alike(a, b, c) && a.State.Players.Count(p => p.Connected) == 3 &&
                            m_Machines.All(m => m.s.Phase == SessionPhase.Active && m.s.Players.Count(p => p.Connected) == 3));
            uint revision = a.State.Revision;

            Assert.That(b.Say("  hello\x202E\x0007\nthere  "), Is.Null);
            StepUntil(() => a.Chat.Messages.Count == 1 && c.Chat.Messages.Count == 1);
            string line = b.LocalPlayer + " Rui (Watching): hello there";
            Assert.That(Heard(a), Is.EqualTo(new[] { line }));
            Assert.That(Heard(b), Is.EqualTo(new[] { line }));
            Assert.That(Heard(c), Is.EqualTo(new[] { line }));
            Assert.That(b.Chat.Messages[0].Own, Is.True);
            Assert.That(a.Chat.Messages[0].Own, Is.False);

            Assert.That(a.Say("welcome"), Is.Null);
            StepUntil(() => c.Chat.Messages.Count == 2);
            Assert.That(c.Chat.Messages[1].Role, Is.EqualTo("Mayor"));

            // The lobby is untouched, and nothing joined the turn stream.
            Assert.That(a.State.Revision, Is.EqualTo(revision));
            for (int i = 0; i < 100; i++)
            {
                m_Now += 33;
                foreach ((LockstepSession s, LobbyController _) in m_Machines)
                {
                    s.Poll();
                    while (s.TryRunTick(out ulong _, out IReadOnlyList<TurnEntry> entries))
                    {
                        Assert.That(entries.Any(e => e.Kind == TurnEntryKind.Command), Is.False);
                        if (s.Phase == SessionPhase.Active) break;
                    }
                }
            }
        }

        [Test]
        public void APrivateLineReachesOnlyTheOnePlayerInAMesh()
        {
            LockstepSession sa = LockstepSession.Create(Settings(Core.Net.SessionKind.Mesh), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LoopbackHost hb = m_Net.Host("b");
            LobbyController b = Add(LockstepSession.Join("a:1", Me("Rui"), hb, hb.Listen(0), LockstepSession.NoPlayer, null, Clock), false);
            LoopbackHost hc = m_Net.Host("c");
            LobbyController c = Add(LockstepSession.Join("a:1", Me("Eva"), hc, hc.Listen(0), LockstepSession.NoPlayer, null, Clock), false);
            StepUntil(() => Alike(a, b, c) && a.State.Players.Count(p => p.Connected) == 3 &&
                            m_Machines.All(m => m.s.Phase == SessionPhase.Active && m.s.Players.Count(p => p.Connected) == 3));

            // Rui whispers to Eva. Only Eva's machine gets the bytes; Ana is never sent them.
            Assert.That(b.SayPrivately(c.LocalPlayer, "  psst\x202E  you "), Is.Null);
            StepUntil(() => c.Chat.Messages.Count == 1);
            for (int i = 0; i < 30; i++) Step();   // give a third player time to hear it, if it were sent
            Assert.That(a.Chat.Messages.Count, Is.EqualTo(0), "a third player sees nothing");
            Assert.That(b.Chat.Messages.Count, Is.EqualTo(1));

            ChatMessage heard = c.Chat.Messages[0];
            Assert.That(heard.IsPrivate, Is.True);
            Assert.That(heard.Own, Is.False);
            Assert.That(heard.Player, Is.EqualTo(b.LocalPlayer));
            Assert.That(heard.To, Is.EqualTo(c.LocalPlayer));
            Assert.That(heard.Text, Is.EqualTo("psst you"), "cleaned on the way in too");

            ChatMessage sent = b.Chat.Messages[0];
            Assert.That(sent.Own, Is.True);
            Assert.That(sent.IsPrivate, Is.True);
            Assert.That(sent.To, Is.EqualTo(c.LocalPlayer));
            Assert.That(sent.Text, Is.EqualTo("psst you"));

            Assert.That(b.SayPrivately(b.LocalPlayer, "to myself"), Is.Not.Null, "not to yourself");
            Assert.That(b.Chat.Messages.Count, Is.EqualTo(1), "a refused whisper is not shown");
        }

        [Test]
        public void APrivateLineThroughAStarServerReachesOnlyTheNamedPlayer()
        {
            // The host plays too, so it is a player the server can name or leave out. Rui and Eva link only to the server.
            LockstepSession sa = LockstepSession.Create(Settings(Core.Net.SessionKind.Star), Me("Ana"), m_Net.Host("a").Listen(1), true, Clock);
            LobbyController a = Add(sa, true);
            LobbyController b = Add(LockstepSession.Join("a:1", Me("Rui"), m_Net.Host("b"), null, LockstepSession.NoPlayer, null, Clock), false);
            LobbyController c = Add(LockstepSession.Join("a:1", Me("Eva"), m_Net.Host("c"), null, LockstepSession.NoPlayer, null, Clock), false);
            StepUntil(() => Alike(a, b, c) && a.State.Players.Count(p => p.Connected) == 3);

            // Rui whispers to Eva. The server relays it to Eva alone: the host (Ana) is not shown it.
            Assert.That(b.SayPrivately(c.LocalPlayer, "  psst\x202E  you "), Is.Null);
            StepUntil(() => c.Chat.Messages.Count == 1);
            for (int i = 0; i < 30; i++) Step();   // give the host time to hear it, if the server passed it on
            Assert.That(a.Chat.Messages.Count, Is.EqualTo(0), "the host is not named, so sees nothing");
            Assert.That(b.Chat.Messages.Count, Is.EqualTo(1));

            ChatMessage heard = c.Chat.Messages[0];
            Assert.That(heard.IsPrivate, Is.True);
            Assert.That(heard.Own, Is.False);
            Assert.That(heard.Player, Is.EqualTo(b.LocalPlayer));
            Assert.That(heard.To, Is.EqualTo(c.LocalPlayer));
            Assert.That(heard.Text, Is.EqualTo("psst you"), "cleaned on the way in too");

            // Eva whispers to the host: the host hears it, and Rui still sees only his own line.
            Assert.That(c.SayPrivately(a.LocalPlayer, "hi host"), Is.Null);
            StepUntil(() => a.Chat.Messages.Count == 1);
            for (int i = 0; i < 30; i++) Step();
            Assert.That(a.Chat.Messages[0].IsPrivate, Is.True);
            Assert.That(a.Chat.Messages[0].Player, Is.EqualTo(c.LocalPlayer));
            Assert.That(a.Chat.Messages[0].To, Is.EqualTo(a.LocalPlayer));
            Assert.That(a.Chat.Messages[0].Text, Is.EqualTo("hi host"));
            Assert.That(b.Chat.Messages.Count, Is.EqualTo(1), "a whisper to the host is not shown to Rui");
        }

        [Test]
        public void AServerPassesChatOnWithTheConnectionsPlayerAndBoundsAFlood()
        {
            LockstepSession server = LockstepSession.Create(Settings(Core.Net.SessionKind.Star), Me("Server"), m_Net.Host("s").Listen(1), false, Clock);
            LobbyController s = Add(server, true);
            LobbyController one = Add(LockstepSession.Join("s:1", Me("Rui"), m_Net.Host("one"), null, LockstepSession.NoPlayer, null, Clock), false);
            LobbyController two = Add(LockstepSession.Join("s:1", Me("Eva"), m_Net.Host("two"), null, LockstepSession.NoPlayer, null, Clock), false);
            StepUntil(() => Alike(s, one, two) && s.State.Players.Count(p => p.Connected) == 2);

            Assert.That(s.Say("I am nobody"), Is.EqualTo("Only players can chat."));

            // An honest sender is held back before anything goes out.
            for (int i = 0; i < LobbyController.SayBurst; i++) Assert.That(one.Say("n" + i), Is.Null);
            Assert.That(one.Say("one too many"), Is.Not.Null);
            StepUntil(() => two.Chat.Messages.Count == LobbyController.SayBurst);
            Assert.That(two.Chat.Messages.All(m => m.Player == one.LocalPlayer && m.Name == "Rui"), Is.True);
            m_Now += 1000;
            Assert.That(one.Say("a second later"), Is.Null);
            StepUntil(() => two.Chat.Messages.Count == LobbyController.SayBurst + 1);

            // A modified sender skips its own limit and its own cleaning: the listener keeps both.
            m_Now += 60000;
            int before = two.Chat.Messages.Count;
            for (int i = 0; i < 100; i++) one.Link.Send(ChatWire.Write("\x2066" + "flood " + i));
            for (int i = 0; i < 60; i++) Step();
            int shown = two.Chat.Messages.Count - before;
            Assert.That(shown, Is.GreaterThanOrEqualTo(LobbyController.HearBurst).And.LessThanOrEqualTo(LobbyController.HearBurst + 5));
            Assert.That(two.Chat.Messages[before].Text, Is.EqualTo("flood 0"));
            Assert.That(two.Chat.Messages[before].Player, Is.EqualTo(one.LocalPlayer));
        }

        [Test]
        public void ADedicatedServerLobbyAgreesOverRealSessions()
        {
            LockstepSession server = LockstepSession.Create(Settings(Core.Net.SessionKind.Star), Me("Server"), m_Net.Host("s").Listen(1), false, Clock);
            LobbyController s = Add(server, true);
            Assert.That(s.IsCoordinator, Is.True);
            LobbyController one = Add(LockstepSession.Join("s:1", Me("Rui"), m_Net.Host("one"), null, LockstepSession.NoPlayer, null, Clock), false);
            LobbyController two = Add(LockstepSession.Join("s:1", Me("Eva"), m_Net.Host("two"), null, LockstepSession.NoPlayer, null, Clock), false);

            StepUntil(() => Alike(s, one, two) && s.State.Players.Count(p => p.Connected) == 2);
            Assert.That(one.State.Coordinator, Is.EqualTo(LobbyState.DedicatedServer));
            Assert.That(s.Request(LobbyChange.Seat(0, one.LocalPlayer, LobbyState.GovernedMunicipality)), Is.Null);
            Assert.That(two.Request(LobbyChange.SetReady(two.LocalPlayer, true)), Is.Null);
            StepUntil(() => Alike(s, one, two) && two.State.Player(two.LocalPlayer).Ready);
            Assert.That(one.State.HeadOf(LobbyState.GovernedMunicipality), Is.EqualTo(one.LocalPlayer));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ADedicatedServerWithASecretSeatsOnlyItsAdminAsHead()
        {
            LocalIdentity me = Me("Server");
            me.Password = "pw";
            me.AdminSecret = "boss";
            LockstepSession server = LockstepSession.Create(Settings(Core.Net.SessionKind.Star), me, m_Net.Host("s").Listen(1), false, Clock);
            LobbyController s = Add(server, true);
            LocalIdentity rui = Me("Rui");
            rui.Password = "pw";
            LobbyController one = Add(LockstepSession.Join("s:1", rui, m_Net.Host("one"), null, LockstepSession.NoPlayer, null, Clock), false);
            StepUntil(() => Alike(s, one) && s.State.Players.Count(p => p.Connected) == 1);
            Step();
            Assert.That(s.State.HeadOf(LobbyState.GovernedMunicipality), Is.Not.EqualTo(one.LocalPlayer), "the first comer is no admin");

            LocalIdentity eva = Me("Eva");
            eva.Password = "pw";
            eva.AdminSecret = "boss";
            LobbyController two = Add(LockstepSession.Join("s:1", eva, m_Net.Host("two"), null, LockstepSession.NoPlayer, null, Clock), false);
            StepUntil(() => Alike(s, one, two) && s.State.HeadOf(LobbyState.GovernedMunicipality) == two.LocalPlayer);
        }
    }
}
