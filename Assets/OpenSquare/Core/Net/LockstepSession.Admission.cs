using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// Who may come in (#1058, #1049, #1059, #1053): the game's password and a
    /// dedicated server's admin secret, proved over a nonce and never sent;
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

        // A joiner that proved a password: the challenge it answered, to check the coordinator's own proof in Welcome (#1069).
        byte[] m_ProvedNonce;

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
        /// Hashes a guess at a password costs (protocol 6, #1079): a proof is
        /// keyed by the password stretched with PBKDF2-HMAC-SHA256 over the
        /// challenge, so someone who saw a proof (a coordinator the joiner
        /// dialled, or a machine in between) pays this many hashes for every
        /// guess made offline. About 50 ms on a desktop, once per join on each side.
        /// </summary>
        public const int KeyIterations = 100_000;

        static readonly object s_KeyLock = new object();
        static string s_LastSecret;
        static byte[] s_LastNonce;
        static byte[] s_LastKey;

        /// <summary>
        /// The key a secret gives for one challenge: PBKDF2-HMAC-SHA256 of the
        /// secret's UTF-8 bytes, salted by a fixed label and the challenge's
        /// nonce, <see cref="KeyIterations"/> rounds, 32 bytes. Both ends work it out the same way,
        /// so the proofs agree. The last one is kept, so the proof, the admin
        /// proof and the host's proof of one join stretch the same secret once.
        /// </summary>
        internal static byte[] StretchedKey(string secret, byte[] nonce)
        {
            nonce = nonce ?? Array.Empty<byte>();
            lock (s_KeyLock)
            {
                if (s_LastKey != null && s_LastSecret == secret && SameBytes(s_LastNonce, nonce))
                {
                    return s_LastKey;
                }
            }

            byte[] label = Encoding.UTF8.GetBytes("OpenSquare key 6");
            var salt = new byte[label.Length + nonce.Length];
            Buffer.BlockCopy(label, 0, salt, 0, label.Length);
            Buffer.BlockCopy(nonce, 0, salt, label.Length, nonce.Length);
            byte[] key = NetKdf.Pbkdf2Sha256(Encoding.UTF8.GetBytes(secret), salt, KeyIterations);
            lock (s_KeyLock)
            {
                s_LastSecret = secret;
                s_LastNonce = (byte[])nonce.Clone();
                s_LastKey = key;
            }

            return key;
        }

        static byte[] Hmac(string key, string purpose, byte[] nonce, byte[] binding)
        {
            using (var h = new HMACSHA256(StretchedKey(key, nonce)))
            {
                byte[] p = Encoding.UTF8.GetBytes(purpose);
                nonce = nonce ?? Array.Empty<byte>();
                binding = binding ?? Array.Empty<byte>();
                var all = new byte[p.Length + 1 + nonce.Length + binding.Length];
                Buffer.BlockCopy(p, 0, all, 0, p.Length);
                Buffer.BlockCopy(nonce, 0, all, p.Length + 1, nonce.Length);
                Buffer.BlockCopy(binding, 0, all, p.Length + 1 + nonce.Length, binding.Length);
                return h.ComputeHash(all);
            }
        }

        /// <summary>
        /// What a joiner sends to prove it knows <paramref name="password"/>, for
        /// one challenge's <paramref name="nonce"/>: HMAC-SHA256 (#1058), over
        /// the connection's <paramref name="binding"/> too (protocol 5, #1069),
        /// so a proof heard or relayed is no use on any other connection.
        /// </summary>
        public static byte[] PasswordProof(string password, byte[] nonce, byte[] binding = null) => Hmac(CleanSecret(password), "OpenSquare password", nonce, binding);

        /// <summary>What a joiner sends to prove it knows a dedicated server's admin secret (#1058), bound to the connection like <see cref="PasswordProof"/>.</summary>
        public static byte[] AdminProof(string secret, byte[] nonce, byte[] binding = null) => Hmac(CleanSecret(secret), "OpenSquare admin", nonce, binding);

        /// <summary>
        /// The coordinator's answer to a joiner's password proof, in Welcome
        /// (#1069): it knows the password too, on this very connection. Sent
        /// only after the joiner proved it, so whoever dials learns nothing to
        /// guess the password from; a game in between that does not know the
        /// password cannot make it, and the joiner leaves.
        /// </summary>
        public static byte[] HostProof(string password, byte[] nonce, byte[] binding = null) => Hmac(CleanSecret(password), "OpenSquare host", nonce, binding);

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

        static byte[] NewNonce()
        {
            var b = new byte[ChallengeMessage.NonceBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(b);
            }

            return b;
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
                l.Nonce = NewNonce();
                l.Send(new ChallengeMessage { Nonce = l.Nonce, PasswordNeeded = HasPassword });
                return;
            }

            Admit(l, hello, false, Array.Empty<byte>(), Array.Empty<byte>());
        }

        /// <summary>The joiner answered our Challenge.</summary>
        void OnProof(Link l, ProofMessage proof)
        {
            HelloMessage hello = l.PendingHello;
            byte[] nonce = l.Nonce;
            if (hello == null || nonce == null)
            {
                throw new NetProtocolException("a proof nobody asked for");
            }

            l.PendingHello = null;
            l.Nonce = null;
            if (Phase != SessionPhase.Active || (Kind == SessionKind.Mesh && !IsCoordinator))
            {
                Refuse(l, NetRefusal.Busy, "the coordinator is changing; try again");
                return;
            }

            string address = AddressOfLink(l);
            byte[] binding = BindingOf(l);
            if (HasPassword)
            {
                if (proof.Password.Length == 0)
                {
                    Refuse(l, NetRefusal.PasswordNeeded, "this game has a password");
                    return;
                }

                if (!SameBytes(PasswordProof(m_Password, nonce, binding), proof.Password))
                {
                    Note(m_BadProofsByAddress, address);
                    Refuse(l, NetRefusal.WrongPassword, "wrong password");
                    return;
                }
            }

            bool admin = false;
            if (m_AdminSecret.Length > 0 && proof.Admin.Length > 0)
            {
                if (!SameBytes(AdminProof(m_AdminSecret, nonce, binding), proof.Admin))
                {
                    Note(m_BadProofsByAddress, address);
                    Refuse(l, NetRefusal.WrongPassword, "wrong admin secret");
                    return;
                }

                admin = true;
            }

            Admit(l, hello, admin, proof.Token, HasPassword ? HostProof(m_Password, nonce, binding) : Array.Empty<byte>());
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
            m_ProvedNonce = c.PasswordNeeded ? c.Nonce : null;
            byte[] binding = BindingOf(l);
            l.Send(new ProofMessage
            {
                Password = c.PasswordNeeded ? PasswordProof(m_JoinPassword, c.Nonce, binding) : Array.Empty<byte>(),
                Admin = m_JoinAdmin.Length > 0 ? AdminProof(m_JoinAdmin, c.Nonce, binding) : Array.Empty<byte>(),
                Token = m_Hello.ReturningPlayer >= 0 ? m_ReturnToken : Array.Empty<byte>(),
            });
        }

        /// <summary>
        /// The joiner, at Welcome (#1069): after proving a password, the
        /// coordinator must prove it too, on the same connection; otherwise
        /// this is not the game the player meant (someone in between, or a
        /// game of protocol 4 lacking the proof), and the join ends. Also
        /// keeps the game key this machine saw.
        /// </summary>
        bool CheckHost(Link l, WelcomeMessage w)
        {
            m_HostKeyFingerprint = (l.Conn as ISecureNetConnection)?.RemoteKeyFingerprint ?? "";
            if (m_ProvedNonce == null)
            {
                return true;
            }

            byte[] expected = HostProof(m_JoinPassword, m_ProvedNonce, BindingOf(l));
            m_ProvedNonce = null;
            if (SameBytes(expected, w.HostProof))
            {
                return true;
            }

            End(SessionEndReason.ConnectionFailed, "the game did not prove it knows the password: it is not the game you meant, or someone is in between");
            return false;
        }
    }
}
