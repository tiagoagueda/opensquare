using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// Who may come in (#1058, #1049, #1059, #1053): the game's password and a
    /// dedicated server's admin secret, proved by SPAKE2 and never sent (#1164);
    /// rejoin tokens that only the coordinator ever sees, with peers holding
    /// only hashes and per-peer link proofs; player numbers of joins that never
    /// finished given out again; and how often one address may try. See
    /// docs/MULTIPLAYER.md, "Who may join".
    /// </summary>
    public sealed partial class LockstepSession
    {
        /// <summary>A password or admin secret is at most this long (characters); longer ones are cut.</summary>
        public const int MaxPasswordChars = 128;

        /// <summary>New player numbers one address may get in <see cref="AddressWindowMs"/> by default (#1059); a dedicated server may raise it (<see cref="NewPlayersPerAddress"/>, #1079).</summary>
        public const int MaxNewPlayersPerAddress = 4;

        /// <summary>The most <see cref="NewPlayersPerAddress"/> may be set to (#1079).</summary>
        public const int MostNewPlayersPerAddress = 64;

        /// <summary>Wrong passwords or admin secrets one address may give in <see cref="AddressWindowMs"/> before it is refused for a while (#1058).</summary>
        internal const int MaxBadProofsPerAddress = 5;

        internal const int AddressWindowMs = 60_000;

        /// <summary>Accepted connections from one address that have not said who they are, at most (#1053).</summary>
        internal const int MaxUnidentifiedLinksPerAddress = 4;

        /// <summary>How long a link whose PeerHello names nobody this machine knows may wait for the coordinator's Admitted, from when it was accepted (#1053).</summary>
        internal const int UnknownPeerWaitMs = HelloWaitMs * 2;

        // This machine's view: the game's password (empty: open), a dedicated server's admin secret.
        string m_Password = "";
        string m_AdminSecret = "";

        // A joiner's answers to a Challenge.
        string m_JoinPassword = "";
        string m_JoinAdmin = "";
        byte[] m_ReturnToken = Array.Empty<byte>();
        bool m_Challenged;

        // A joiner that proved a password: the coordinator's SPAKE2 confirmation it expects in Welcome (#1069, #1164).
        byte[] m_ExpectedHostConfirm;

        // The game key of the machine that let this one in (#1069); null on the machine that created the game.
        string m_HostKeyFingerprint;

        readonly Dictionary<string, List<long>> m_NewPlayersByAddress = new Dictionary<string, List<long>>();
        int m_NewPlayersPerAddress = MaxNewPlayersPerAddress;

        /// <summary>
        /// New player numbers one address may get a minute on this machine
        /// when it admits (#1079): <see cref="MaxNewPlayersPerAddress"/> unless
        /// a dedicated server raised it (-osperaddress), for a group behind one
        /// public address. Kept within 1 to <see cref="MostNewPlayersPerAddress"/>.
        /// Local to this machine: it changes nothing anyone else runs.
        /// </summary>
        public int NewPlayersPerAddress
        {
            get => m_NewPlayersPerAddress;
            set => m_NewPlayersPerAddress = ClampNewPlayersPerAddress(value);
        }

        /// <summary><paramref name="n"/> kept within 1 to <see cref="MostNewPlayersPerAddress"/>.</summary>
        public static int ClampNewPlayersPerAddress(int n) => Math.Max(1, Math.Min(MostNewPlayersPerAddress, n));
        readonly Dictionary<string, List<long>> m_BadProofsByAddress = new Dictionary<string, List<long>>();

        /// <summary>The game has a password (#1058); false: it is open to the local network only.</summary>
        public bool HasPassword => m_Password.Length > 0;

        /// <summary>The game's password as this machine knows it (the host's, or what a joiner proved), for the lobby to show; empty when open.</summary>
        public string Password => m_Password;

        /// <summary>
        /// Whether <paramref name="player"/> may be seated as head by a
        /// dedicated server's lobby (#1058): one who proved the server's admin
        /// secret. A server without a secret is open to its local network
        /// only (a server with a password must have one), and keeps the old
        /// rule there: anyone.
        /// </summary>
        public bool IsAdmin(int player)
        {
            if (m_AdminSecret.Length == 0)
            {
                return !HasPassword;
            }

            return m_Roster.TryGetValue(player, out RosterEntry r) && r.Admin;
        }

        public static string CleanSecret(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > MaxPasswordChars ? s.Substring(0, MaxPasswordChars) : s;
        }

        // ---------------------------------------------------------------- proofs

        /// <summary>
        /// Rounds of PBKDF2 a secret is stretched with before SPAKE2 (#1079,
        /// kept by #1164): <see cref="Spake2.Iterations"/>.
        /// </summary>
        public const int KeyIterations = Spake2.Iterations; // gitleaks:allow (an iteration count, not a key)

        // The coordinator's side (#1164): its game's salt, drawn when it first challenges a joiner, and its SPAKE2 secrets for the password and the admin secret, worked out once (100,000 rounds each) and kept while the secret and the salt stay.
        byte[] m_Salt;
        Spake2.Secret m_PasswordPake;
        string m_PasswordPakeFor;
        Spake2.Secret m_AdminPake;
        string m_AdminPakeFor;

        /// <summary>The salt this machine gives joiners when it coordinates (#1164): <see cref="Spake2.SaltBytes"/> random bytes, the same for the whole game on this machine.</summary>
        byte[] GameSalt => m_Salt ?? (m_Salt = Spake2.NewSalt());

        Spake2.Secret CoordinatorPake(ref Spake2.Secret kept, ref string keptFor, string secret)
        {
            if (kept == null || keptFor != secret)
            {
                kept = CoordinatorSecret(secret, GameSalt);
                keptFor = secret;
            }

            return kept;
        }

        /// <summary>The coordinator's (B's) SPAKE2 secret for <paramref name="secret"/> (cleaned like every password) in a game with <paramref name="salt"/> (#1164).</summary>
        public static Spake2.Secret CoordinatorSecret(string secret, byte[] salt) => new Spake2.Secret(Spake2.SecretScalar(CleanSecret(secret), salt), false);

        /// <summary>The joiner's (A's) SPAKE2 secret for <paramref name="secret"/> (cleaned like every password) in a game with <paramref name="salt"/> (#1164).</summary>
        public static Spake2.Secret JoinerSecret(string secret, byte[] salt) => new Spake2.Secret(Spake2.SecretScalar(CleanSecret(secret), salt), true);

        /// <summary>The associated data of the password's exchange on a connection with <paramref name="binding"/>: a confirmation is good on that one connection only (#1069, #1164).</summary>
        public static byte[] PasswordAad(byte[] binding) => Spake2.Aad("password", binding);

        /// <summary>The associated data of the admin secret's exchange (#1058, #1164).</summary>
        public static byte[] AdminAad(byte[] binding) => Spake2.Aad("admin", binding);

        /// <summary>The binding of <paramref name="l"/>'s connection (#1069); empty when it is not encrypted (the in-memory network of tests).</summary>
        static byte[] BindingOf(Link l) => (l.Conn as ISecureNetConnection)?.ChannelBinding ?? Array.Empty<byte>();

        /// <summary>The game key of this machine's listener (#1069): what players who joined through it see as the game key; empty without one.</summary>
        public string LocalKeyFingerprint => (m_Listener as ISecureNetListener)?.KeyFingerprint ?? "";

        /// <summary>
        /// The game key to compare (#1069): on the machine that created the
        /// game its own; on a joiner, that of the machine that let it in, as
        /// this machine saw it. When they differ, someone is in between.
        /// Empty when not known (not over TCP).
        /// </summary>
        public string GameKeyFingerprint => m_HostKeyFingerprint ?? LocalKeyFingerprint;

        /// <summary>
        /// What peers keep of a player's rejoin token (#1049): its SHA-256,
        /// enough to check a return, useless to make one.
        /// </summary>
        public static byte[] RejoinCheckOf(byte[] token)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] p = Encoding.UTF8.GetBytes("OpenSquare rejoin");
                byte[] t = token ?? Array.Empty<byte>();
                var all = new byte[p.Length + 1 + t.Length];
                Buffer.BlockCopy(p, 0, all, 0, p.Length);
                Buffer.BlockCopy(t, 0, all, p.Length + 1, t.Length);
                return sha.ComputeHash(all);
            }
        }

        /// <summary>
        /// What a mesh joiner holding <paramref name="token"/> shows peer
        /// <paramref name="peer"/> in its PeerHello (#1049): a value only for
        /// that peer, which it cannot use anywhere else.
        /// </summary>
        public static byte[] LinkProof(byte[] token, int peer)
        {
            using (var h = new HMACSHA256(token ?? Array.Empty<byte>()))
            {
                byte[] p = Encoding.UTF8.GetBytes("OpenSquare link " + peer.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return h.ComputeHash(p);
            }
        }

        /// <summary>
        /// What a mesh joiner actually sends in its PeerHello (protocol 7,
        /// #1090): the <see cref="LinkProof"/> for that peer, bound to the
        /// connection's <paramref name="binding"/> as the password proofs are.
        /// The peer works out the same from the link proof the coordinator
        /// announced and its own end of the connection, so a PeerHello heard
        /// or passed on by a machine in between is no use on any other
        /// connection.
        /// </summary>
        public static byte[] BoundLinkProof(byte[] linkProof, byte[] binding)
        {
            using (var h = new HMACSHA256(linkProof ?? Array.Empty<byte>()))
            {
                byte[] p = Encoding.UTF8.GetBytes("OpenSquare peer");
                binding = binding ?? Array.Empty<byte>();
                var all = new byte[p.Length + 1 + binding.Length];
                Buffer.BlockCopy(p, 0, all, 0, p.Length);
                Buffer.BlockCopy(binding, 0, all, p.Length + 1, binding.Length);
                return h.ComputeHash(all);
            }
        }

        // ---------------------------------------------------------------- per address

        static string AddressOfLink(Link l) => l.Conn.RemoteHost ?? "";

        int CountRecent(Dictionary<string, List<long>> d, string address)
        {
            if (!d.TryGetValue(address, out List<long> times))
            {
                return 0;
            }

            times.RemoveAll(t => m_Now - t >= AddressWindowMs);
            if (times.Count == 0)
            {
                d.Remove(address);
            }

            return times.Count;
        }

        void Note(Dictionary<string, List<long>> d, string address)
        {
            if (!d.TryGetValue(address, out List<long> times))
            {
                if (d.Count >= 256)
                {
                    // Bounded: forget whoever is quiet now.
                    foreach (string k in new List<string>(d.Keys))
                    {
                        CountRecent(d, k);
                    }

                    if (d.Count >= 256)
                    {
                        d.Clear();
                    }
                }

                times = new List<long>();
                d[address] = times;
            }

            times.Add(m_Now);
        }

        int UnidentifiedLinksFrom(string address)
        {
            int n = 0;
            foreach (Link l in m_Links)
            {
                if (!l.Closed && l.Kind == LinkKind.Incoming && AddressOfLink(l) == address)
                {
                    n++;
                }
            }

            return n;
        }

        // ---------------------------------------------------------------- the coordinator's side

        /// <summary>
        /// A Hello passed the version, content and listener checks: a game
        /// without a password takes only local joiners; then either a Challenge
        /// (a password, an admin secret, or a return), or straight in.
        /// </summary>
        void OnCheckedHello(Link l, HelloMessage hello)
        {
            if (l.PendingHello != null || l.WaitingPeerHello != null)
            {
                throw new NetProtocolException("a second hello");
            }

            string address = AddressOfLink(l);
            if (!HasPassword && !l.Conn.FromLocalNetwork)
            {
                Refuse(l, NetRefusal.NotLocal, "this game has no password, so it takes players from its local network only");
                return;
            }

            if (CountRecent(m_BadProofsByAddress, address) >= MaxBadProofsPerAddress)
            {
                Refuse(l, NetRefusal.TooMany, "too many wrong passwords from this address; try again in a minute");
                return;
            }

            if (HasPassword || m_AdminSecret.Length > 0 || hello.ReturningPlayer >= 0)
            {
                l.PendingHello = hello;
                l.PasswordExchange = HasPassword ? new Spake2.Exchange(CoordinatorPake(ref m_PasswordPake, ref m_PasswordPakeFor, m_Password)) : null;
                l.AdminExchange = m_AdminSecret.Length > 0 ? new Spake2.Exchange(CoordinatorPake(ref m_AdminPake, ref m_AdminPakeFor, m_AdminSecret)) : null;
                l.Send(new ChallengeMessage
                {
                    Salt = GameSalt,
                    PasswordShare = l.PasswordExchange?.Share ?? Array.Empty<byte>(),
                    AdminShare = l.AdminExchange?.Share ?? Array.Empty<byte>(),
                });
                return;
            }

            Admit(l, hello, false, Array.Empty<byte>(), Array.Empty<byte>());
        }

        /// <summary>The joiner answered our Challenge.</summary>
        void OnProof(Link l, ProofMessage proof)
        {
            HelloMessage hello = l.PendingHello;
            Spake2.Exchange passwordExchange = l.PasswordExchange;
            Spake2.Exchange adminExchange = l.AdminExchange;
            if (hello == null)
            {
                throw new NetProtocolException("a proof nobody asked for");
            }

            l.PendingHello = null;
            l.PasswordExchange = null;
            l.AdminExchange = null;
            if (Phase != SessionPhase.Active || (Kind == SessionKind.Mesh && !IsCoordinator))
            {
                Refuse(l, NetRefusal.Busy, "the coordinator is changing; try again");
                return;
            }

            string address = AddressOfLink(l);
            byte[] binding = BindingOf(l);
            byte[] hostConfirm = Array.Empty<byte>();
            if (HasPassword)
            {
                if (proof.PasswordShare.Length == 0)
                {
                    Refuse(l, NetRefusal.PasswordNeeded, "this game has a password");
                    return;
                }

                // SPAKE2 (#1164): a wrong password gives other keys, so the joiner's confirmation does not match; a share the group does not take counts as wrong too.
                if (passwordExchange == null
                    || !passwordExchange.TryFinish(proof.PasswordShare, PasswordAad(binding), out Spake2.Keys keys)
                    || !SameBytes(keys.ConfirmA, proof.PasswordConfirm))
                {
                    Note(m_BadProofsByAddress, address);
                    Refuse(l, NetRefusal.WrongPassword, "wrong password");
                    return;
                }

                hostConfirm = keys.ConfirmB;
            }

            bool admin = false;
            if (adminExchange != null && proof.AdminShare.Length > 0)
            {
                if (!adminExchange.TryFinish(proof.AdminShare, AdminAad(binding), out Spake2.Keys keys)
                    || !SameBytes(keys.ConfirmA, proof.AdminConfirm))
                {
                    Note(m_BadProofsByAddress, address);
                    Refuse(l, NetRefusal.WrongPassword, "wrong admin secret");
                    return;
                }

                admin = true;
            }

            Admit(l, hello, admin, proof.Token, hostConfirm);
        }

        /// <summary>
        /// Whether player number <paramref name="p"/> is spoken for (#1059):
        /// this machine's, someone's on a live link, a player who has played
        /// (they keep it for coming back), or one whose join is under way.
        /// A number given to a joiner who left before playing is free again.
        /// </summary>
        bool NumberHeld(int p)
        {
            if (p == LocalPlayer || LinkOf(p) != null)
            {
                return true;
            }

            if (Kind == SessionKind.Mesh)
            {
                if (m_Members.ContainsKey(p) || m_PendingControls.Exists(c => c.Player == p))
                {
                    return true;
                }

                foreach (Dictionary<int, InputMessage> d in m_Inputs.Values)
                {
                    foreach (InputMessage input in d.Values)
                    {
                        if (input.Controls.Exists(c => c.Player == p))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }

            return m_StarMembers.Contains(p) || m_EverMembers.Contains(p) || m_ServerControls.Exists(c => c.Player == p);
        }

        /// <summary>The coordinator, on losing a player's link: a joiner who never played gives its number back (#1059).</summary>
        void ForgetUnfinishedJoin(int player)
        {
            if (player < 0 || player == LocalPlayer || !(m_IsServer || IsCoordinator) || NumberHeld(player))
            {
                return;
            }

            m_Roster.Remove(player);
        }

        /// <summary>Gives the joiner on <paramref name="l"/> its number (its old one, coming back), a new token, and the game.</summary>
        void Admit(Link l, HelloMessage hello, bool admin, byte[] returningToken, byte[] hostProof)
        {
            string address = AddressOfLink(l);
            int player;
            if (hello.ReturningPlayer >= 0)
            {
                if (!m_Roster.TryGetValue(hello.ReturningPlayer, out RosterEntry old) || hello.ReturningPlayer == LocalPlayer
                    || old.RejoinCheck == null || old.RejoinCheck.Length == 0 || returningToken == null || returningToken.Length == 0
                    || !SameBytes(old.RejoinCheck, RejoinCheckOf(returningToken)))
                {
                    Note(m_BadProofsByAddress, address);
                    Refuse(l, NetRefusal.BadRejoin, "not a player of this game");
                    return;
                }

                if (IsPlayingMember(hello.ReturningPlayer) || LinkOf(hello.ReturningPlayer) != null)
                {
                    Refuse(l, NetRefusal.Busy, "that player is still in the game; try again shortly");
                    return;
                }

                player = old.Player;
            }
            else
            {
                // The lowest number nobody holds: a player who played keeps theirs for coming back.
                player = 0;
                while (player < NetLimits.MaxPlayers && NumberHeld(player))
                {
                    player++;
                }

                if (player >= NetLimits.MaxPlayers)
                {
                    Refuse(l, NetRefusal.Full, "no player numbers left");
                    return;
                }

                if (CountRecent(m_NewPlayersByAddress, address) >= m_NewPlayersPerAddress)
                {
                    Refuse(l, NetRefusal.TooMany, "too many new players from this address; try again in a minute");
                    return;
                }
            }

            if (PlayerCount() >= Settings.MaxPlayers)
            {
                Refuse(l, NetRefusal.Full, "the game is full");
                return;
            }

            if (hello.ReturningPlayer < 0)
            {
                Note(m_NewPlayersByAddress, address);
            }

            // A new token at every admission: whatever the coordinator saw of the old one is no use any more (#1049).
            byte[] token = NewToken();
            byte[] check = RejoinCheckOf(token);
            string name = NetNames.Clean(hello.PlayerName, player);
            string listen = hello.ListenPort > 0 ? NetAddress.Join(l.Conn.RemoteHost ?? "", hello.ListenPort) : "";
            m_Roster[player] = new RosterEntry { Player = player, Name = name, Address = listen, RejoinCheck = check, Admin = admin };
            l.Kind = LinkKind.Player;
            l.Player = player;
            l.ListenPort = hello.ListenPort;

            bool mesh = Kind == SessionKind.Mesh;
            var welcome = new WelcomeMessage { Player = player, Token = token, Settings = Settings, Coordinator = LocalPlayer, HostProof = hostProof ?? Array.Empty<byte>() };
            foreach (RosterEntry r in m_Roster.Values)
            {
                if (r.Player != player)
                {
                    // A star client never dials or admits anyone: no addresses or rejoin checks of others (#494, #505).
                    // A mesh peer gets only the others' rejoin checks, never their tokens (#1049).
                    welcome.Peers.Add(new NetPeerEntry
                    {
                        Player = r.Player,
                        Name = r.Name,
                        Address = r.Player == LocalPlayer || !mesh ? "" : r.Address,
                        RejoinCheck = mesh ? r.RejoinCheck ?? Array.Empty<byte>() : Array.Empty<byte>(),
                        Dial = r.Player == LocalPlayer || (LinkOf(r.Player) is Link pl && IsAlive(pl)),
                    });
                }
            }

            if (mesh)
            {
                foreach (Link other in m_Links)
                {
                    if (other != l && other.Identified && other.Player >= 0)
                    {
                        // Each peer its own proof of this joiner (#1049).
                        other.Send(new AdmittedMessage { Player = player, Name = name, Address = listen, LinkProof = LinkProof(token, other.Player), RejoinCheck = check });
                    }
                }

                l.Send(welcome);
                MeshAdmitted(l);
            }
            else
            {
                l.Send(welcome);
                RequestSnapshot(player);
            }
        }

        // ---------------------------------------------------------------- the joiner's side

        void OnChallenge(Link l, ChallengeMessage c)
        {
            if (m_Challenged)
            {
                throw new NetProtocolException("a second challenge");
            }

            m_Challenged = true;
            if (c.PasswordNeeded && m_JoinPassword.Length == 0)
            {
                End(SessionEndReason.Refused, NetRefusal.PasswordNeeded + ": this game has a password");
                return;
            }

            // The password counts only in a game that has one: a game without one stays open when this machine coordinates it.
            m_Password = c.PasswordNeeded ? m_JoinPassword : "";
            m_ExpectedHostConfirm = null;
            byte[] binding = BindingOf(l);
            var proof = new ProofMessage { Token = m_Hello.ReturningPlayer >= 0 ? m_ReturnToken : Array.Empty<byte>() };
            if (c.PasswordNeeded)
            {
                // SPAKE2 (#1164): our share and confirmation; the coordinator's confirmation comes in Welcome (CheckHost).
                var exchange = new Spake2.Exchange(JoinerSecret(m_JoinPassword, c.Salt));
                if (!exchange.TryFinish(c.PasswordShare, PasswordAad(binding), out Spake2.Keys keys))
                {
                    End(SessionEndReason.ConnectionFailed, "the game's answer to the password is not valid: it is not the game you meant, or someone is in between");
                    return;
                }

                proof.PasswordShare = exchange.Share;
                proof.PasswordConfirm = keys.ConfirmA;
                m_ExpectedHostConfirm = keys.ConfirmB;
            }

            // The admin secret only to a server that has one, in its own exchange: a game that is not the one meant learns nothing to guess it from (#1164).
            if (c.AdminShare.Length > 0 && m_JoinAdmin.Length > 0)
            {
                var exchange = new Spake2.Exchange(JoinerSecret(m_JoinAdmin, c.Salt));
                if (exchange.TryFinish(c.AdminShare, AdminAad(binding), out Spake2.Keys keys))
                {
                    proof.AdminShare = exchange.Share;
                    proof.AdminConfirm = keys.ConfirmA;
                }
            }

            l.Send(proof);
        }

        /// <summary>
        /// The joiner, at Welcome (#1069): after proving a password, the
        /// coordinator must prove it too, on the same connection (its SPAKE2
        /// confirmation, #1164); otherwise
        /// this is not the game the player meant (someone in between, or a
        /// game of protocol 4 lacking the proof), and the join ends. Also
        /// keeps the game key this machine saw.
        /// </summary>
        bool CheckHost(Link l, WelcomeMessage w)
        {
            m_HostKeyFingerprint = (l.Conn as ISecureNetConnection)?.RemoteKeyFingerprint ?? "";
            if (m_ExpectedHostConfirm == null)
            {
                return true;
            }

            byte[] expected = m_ExpectedHostConfirm;
            m_ExpectedHostConfirm = null;
            if (SameBytes(expected, w.HostProof))
            {
                return true;
            }

            End(SessionEndReason.ConnectionFailed, "the game did not prove it knows the password: it is not the game you meant, or someone is in between");
            return false;
        }
    }
}
