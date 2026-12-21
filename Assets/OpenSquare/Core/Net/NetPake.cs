using System;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// SPAKE2 (RFC 9382), a password-authenticated key exchange, for the game's
    /// password and a dedicated server's admin secret (protocol 9, #1164). Each
    /// side sends a share masked by the password; only someone who knows the
    /// password can work out the key and the confirmation that proves it, and
    /// neither what goes over the wire nor a failed try lets anyone test
    /// password guesses offline: a machine in between, or a game that is not
    /// the one meant, gets one guess per connection, and the per-address limits
    /// count those.
    ///
    /// The RFC names elliptic curves; the game's profile (.NET Standard 2.1 on
    /// Unity's Mono and IL2CPP) has none, so this is the RFC's construction in
    /// the prime-order subgroup of RFC 7919's ffdhe3072 group, the group the
    /// connection's own key exchange uses (<see cref="NetKeyExchange"/>), with
    /// the platform's <see cref="BigInteger"/>, SHA-256, HKDF and HMAC:
    /// <list type="bullet">
    /// <item>The group: the squares mod p, of prime order q = (p-1)/2, generator 2 (RFC 7919); the cofactor h is 2. Elements travel as 384 bytes, big-endian.</item>
    /// <item>M and N: a fixed seed hashed to the group (<see cref="HashToGroup"/>: HKDF-SHA256 to 400 bytes, mod p, squared), so nobody knows their discrete logarithm (RFC 9382, 3.2).</item>
    /// <item>w: PBKDF2-HMAC-SHA256 of the secret, 100,000 rounds, salted with a label and the game's salt (<see cref="SecretScalar"/>): 256 bits, below q, so no reduction.</item>
    /// <item>x and y: 384 random bits, as in the connection's key exchange (RFC 7919, 5.2).</item>
    /// <item>K = h·x·(pB − w·N) (or h·y·(pA − w·M)): here a square, the cofactor taken out (RFC 9382, 3.3); a share outside 2..p-2, or a K of 1, ends the exchange.</item>
    /// <item>The transcript, Ke, Ka, KcA, KcB and the confirmations exactly as RFC 9382, sections 3.3 and 4, with SHA-256, HKDF-SHA256 and HMAC-SHA256 (<see cref="Schedule"/>; a test checks it against the RFC's own vectors).</item>
    /// </list>
    /// A is the joiner, B the coordinator. See docs/MULTIPLAYER.md, "Who may join".
    /// </summary>
    public static class Spake2
    {
        /// <summary>Bytes of a share (and of K, and of w in the transcript): the group's elements, big-endian.</summary>
        public const int ElementBytes = NetKeyExchange.KeyBytes;

        /// <summary>Bytes of a confirmation: HMAC-SHA256.</summary>
        public const int ConfirmBytes = 32;

        /// <summary>Bytes of the salt a coordinator draws for its game (<see cref="SecretScalar"/>).</summary>
        public const int SaltBytes = 16;

        /// <summary>
        /// Rounds of PBKDF2 for w (#1079, kept by #1164 as RFC 9382 asks for a
        /// slow hash of the password): about 50 ms on a desktop, once per join
        /// on the joiner and once per game on the coordinator.
        /// </summary>
        public const int Iterations = 100_000;

        const int ExponentBytes = 48;

        /// <summary>The seeds M and N are hashed from (<see cref="HashToGroup"/>).</summary>
        public const string MSeed = "OpenSquare SPAKE2 ffdhe3072 M";
        public const string NSeed = "OpenSquare SPAKE2 ffdhe3072 N";

        /// <summary>The identities in the transcript: the joiner (A) and the coordinator (B).</summary>
        public static readonly byte[] JoinerId = Encoding.ASCII.GetBytes("OpenSquare joiner");
        public static readonly byte[] CoordinatorId = Encoding.ASCII.GetBytes("OpenSquare coordinator");

        static BigInteger P => NetKeyExchange.Prime;

        /// <summary>The order of the group's prime-order subgroup: (p-1)/2.</summary>
        internal static readonly BigInteger Q = (NetKeyExchange.Prime - 1) / 2;

        static readonly BigInteger s_Generator = new BigInteger(2);
        internal static readonly BigInteger M = HashToGroup(MSeed);
        internal static readonly BigInteger N = HashToGroup(NSeed);
        static readonly BigInteger s_MInverse = BigInteger.ModPow(M, NetKeyExchange.Prime - 2, NetKeyExchange.Prime);
        static readonly BigInteger s_NInverse = BigInteger.ModPow(N, NetKeyExchange.Prime - 2, NetKeyExchange.Prime);

        /// <summary>
        /// An element of the prime-order subgroup from a seed: HKDF-SHA256
        /// (no salt, the seed as key, info "hash to group") to 400 bytes, 128
        /// bits more than p so the reduction mod p is even, then squared mod
        /// p. Same seed, same element, on every machine.
        /// </summary>
        internal static BigInteger HashToGroup(string seed)
        {
            byte[] prk = NetKdf.Extract(null, Encoding.ASCII.GetBytes(seed));
            byte[] wide = NetKdf.Expand(prk, Encoding.ASCII.GetBytes("hash to group"), ElementBytes + 16);
            BigInteger u = NetKeyExchange.FromBigEndian(wide) % NetKeyExchange.Prime;
            BigInteger e = BigInteger.ModPow(u, 2, NetKeyExchange.Prime);
            if (e <= 1)
            {
                throw new InvalidOperationException("seed gives no element");
            }

            return e;
        }

        /// <summary>
        /// w for <paramref name="secret"/> (already cleaned: <see cref="LockstepSession.CleanSecret"/>)
        /// in a game with <paramref name="salt"/>: PBKDF2-HMAC-SHA256 of its
        /// UTF-8 bytes, salted with "OpenSquare spake2 9", a zero and the salt,
        /// <see cref="Iterations"/> rounds, 32 bytes, big-endian.
        /// </summary>
        public static byte[] SecretScalar(string secret, byte[] salt)
        {
            byte[] label = Encoding.ASCII.GetBytes("OpenSquare spake2 9");
            salt = salt ?? Array.Empty<byte>();
            var s = new byte[label.Length + 1 + salt.Length];
            Buffer.BlockCopy(label, 0, s, 0, label.Length);
            Buffer.BlockCopy(salt, 0, s, label.Length + 1, salt.Length);
            return NetKdf.Pbkdf2Sha256(Encoding.UTF8.GetBytes(secret ?? ""), s, Iterations);
        }

        /// <summary>
        /// One side's knowledge of a secret, worked out once and used for every
        /// exchange with it: w, and the two powers of M or N that side needs.
        /// </summary>
        public sealed class Secret
        {
            internal readonly bool Joiner;
            internal readonly byte[] W;
            internal readonly BigInteger Mask;   // the joiner: M^w; the coordinator: N^w
            internal readonly BigInteger Unmask; // the joiner: N^-w; the coordinator: M^-w

            /// <summary>The secret's scalar w (<see cref="SecretScalar"/>) for the joiner's side (A) or the coordinator's (B).</summary>
            public Secret(byte[] w, bool joiner)
            {
                if (w == null || w.Length == 0 || w.Length > ElementBytes)
                {
                    throw new ArgumentException("bad scalar", nameof(w));
                }

                Joiner = joiner;
                W = (byte[])w.Clone();
                BigInteger s = NetKeyExchange.FromBigEndian(w);
                Mask = BigInteger.ModPow(joiner ? M : N, s, P);
                Unmask = BigInteger.ModPow(joiner ? s_NInverse : s_MInverse, s, P);
            }
        }

        /// <summary>
        /// One exchange on one side: a random exponent and the share it sends.
        /// <see cref="TryFinish"/> takes the other side's share.
        /// </summary>
        public sealed class Exchange
        {
            readonly Secret m_Secret;
            readonly BigInteger m_Exponent;

            /// <summary>This side's share (pA or pB), <see cref="ElementBytes"/> bytes.</summary>
            public readonly byte[] Share;

            public Exchange(Secret secret) : this(secret, RandomExponent())
            {
            }

            internal Exchange(Secret secret, BigInteger exponent)
            {
                m_Secret = secret ?? throw new ArgumentNullException(nameof(secret));
                m_Exponent = exponent;
                BigInteger share = BigInteger.ModPow(s_Generator, exponent, P) * secret.Mask % P;
                Share = NetKeyExchange.ToBigEndian(share, ElementBytes);
            }

            /// <summary>
            /// The keys of this exchange, from the other side's share and the
            /// associated data both sides give (<paramref name="aad"/>: what the
            /// secret is for, and the connection's binding); false when the share
            /// is not one this group takes. Wrong passwords give keys that do not
            /// match, which only the confirmations show.
            /// </summary>
            public bool TryFinish(byte[] theirShare, byte[] aad, out Keys keys)
            {
                keys = null;
                if (!NetKeyExchange.IsValidPublic(theirShare))
                {
                    return false;
                }

                BigInteger unmasked = NetKeyExchange.FromBigEndian(theirShare) * m_Secret.Unmask % P;
                BigInteger k = BigInteger.ModPow(unmasked, m_Exponent * 2, P);
                if (k <= 1)
                {
                    return false;
                }

                byte[] kBytes = NetKeyExchange.ToBigEndian(k, ElementBytes);
                byte[] pA = m_Secret.Joiner ? Share : theirShare;
                byte[] pB = m_Secret.Joiner ? theirShare : Share;
                var w = new byte[ElementBytes];
                Buffer.BlockCopy(m_Secret.W, 0, w, ElementBytes - m_Secret.W.Length, m_Secret.W.Length);
                keys = Schedule(JoinerId, CoordinatorId, pA, pB, kBytes, w, aad);
                return true;
            }
        }

        /// <summary>What an exchange gives (RFC 9382, section 4).</summary>
        public sealed class Keys
        {
            /// <summary>The shared secret, half of SHA-256 of the transcript.</summary>
            public byte[] Ke;
            public byte[] KcA;
            public byte[] KcB;

            /// <summary>The joiner's confirmation, HMAC(KcA, TT): sent in the Proof.</summary>
            public byte[] ConfirmA;

            /// <summary>The coordinator's confirmation, HMAC(KcB, TT): sent in the Welcome.</summary>
            public byte[] ConfirmB;
        }

        /// <summary>
        /// RFC 9382's transcript and key schedule: TT = len(A)‖A‖len(B)‖B‖len(pA)‖pA‖len(pB)‖pB‖len(K)‖K‖len(w)‖w
        /// (lengths as 8 bytes little-endian), Ke‖Ka = SHA-256(TT),
        /// KcA‖KcB = HKDF-SHA256(Ka, no salt, "ConfirmationKeys"‖AAD, 32),
        /// cA = HMAC-SHA256(KcA, TT), cB = HMAC-SHA256(KcB, TT).
        /// </summary>
        public static Keys Schedule(byte[] idA, byte[] idB, byte[] pA, byte[] pB, byte[] k, byte[] w, byte[] aad)
        {
            byte[] tt = Transcript(idA, idB, pA, pB, k, w);
            byte[] hash;
            using (SHA256 sha = SHA256.Create())
            {
                hash = sha.ComputeHash(tt);
            }

            var ke = new byte[16];
            var ka = new byte[16];
            Buffer.BlockCopy(hash, 0, ke, 0, 16);
            Buffer.BlockCopy(hash, 16, ka, 0, 16);
            byte[] label = Encoding.ASCII.GetBytes("ConfirmationKeys");
            aad = aad ?? Array.Empty<byte>();
            var info = new byte[label.Length + aad.Length];
            Buffer.BlockCopy(label, 0, info, 0, label.Length);
            Buffer.BlockCopy(aad, 0, info, label.Length, aad.Length);
            byte[] kc = NetKdf.Expand(NetKdf.Extract(null, ka), info, 32);
            var kcA = new byte[16];
            var kcB = new byte[16];
            Buffer.BlockCopy(kc, 0, kcA, 0, 16);
            Buffer.BlockCopy(kc, 16, kcB, 0, 16);
            var keys = new Keys { Ke = ke, KcA = kcA, KcB = kcB };
            using (var h = new HMACSHA256(kcA))
            {
                keys.ConfirmA = h.ComputeHash(tt);
            }

            using (var h = new HMACSHA256(kcB))
            {
                keys.ConfirmB = h.ComputeHash(tt);
            }

            return keys;
        }

        internal static byte[] Transcript(params byte[][] parts)
        {
            int n = 0;
            foreach (byte[] p in parts)
            {
                n += 8 + (p?.Length ?? 0);
            }

            var tt = new byte[n];
            int at = 0;
            foreach (byte[] p in parts)
            {
                ulong len = (ulong)(p?.Length ?? 0);
                for (int i = 0; i < 8; i++)
                {
                    tt[at + i] = (byte)(len >> (8 * i));
                }

                at += 8;
                if (p != null && p.Length > 0)
                {
                    Buffer.BlockCopy(p, 0, tt, at, p.Length);
                    at += p.Length;
                }
            }

            return tt;
        }

        /// <summary>
        /// The associated data of one exchange: what the secret is for
        /// ("password" or "admin"), a zero, and the connection's binding, so a
        /// confirmation is good for that purpose on that one connection.
        /// </summary>
        public static byte[] Aad(string purpose, byte[] binding)
        {
            byte[] p = Encoding.ASCII.GetBytes("OpenSquare " + purpose);
            binding = binding ?? Array.Empty<byte>();
            var all = new byte[p.Length + 1 + binding.Length];
            Buffer.BlockCopy(p, 0, all, 0, p.Length);
            Buffer.BlockCopy(binding, 0, all, p.Length + 1, binding.Length);
            return all;
        }

        /// <summary>A fresh salt for a game (<see cref="SaltBytes"/> random bytes).</summary>
        public static byte[] NewSalt()
        {
            var b = new byte[SaltBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(b);
            }

            return b;
        }

        static BigInteger RandomExponent()
        {
            var bytes = new byte[ExponentBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                BigInteger x;
                do
                {
                    rng.GetBytes(bytes);
                    x = NetKeyExchange.FromBigEndian(bytes);
                }
                while (x < 2);
                return x;
            }
        }
    }
}
