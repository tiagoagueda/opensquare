using System;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// A connection whose frames travel encrypted and authenticated (protocol 5,
    /// #1069 F27): what the session binds its proofs to, and what the player
    /// compares to know they reached the right game. See docs/MULTIPLAYER.md,
    /// "Encryption".
    /// </summary>
    public interface ISecureNetConnection
    {
        /// <summary>
        /// 32 bytes both ends of this one connection share after the key
        /// exchange and nobody else has; null before it. A password proof made
        /// over it is good on this connection only (<see cref="LockstepSession.PasswordProof"/>).
        /// </summary>
        byte[] ChannelBinding { get; }

        /// <summary>The game key of the machine that accepted this connection, as <see cref="NetHandshake.Fingerprint"/> shows it; empty on that machine's side and before the key exchange.</summary>
        string RemoteKeyFingerprint { get; }
    }

    /// <summary>A listener whose connections are encrypted with one key exchange key for its lifetime: the game key players compare.</summary>
    public interface ISecureNetListener
    {
        /// <summary>The fingerprint of this listener's key (<see cref="NetHandshake.Fingerprint"/>): "3F2A 91C0 77DE".</summary>
        string KeyFingerprint { get; }
    }

    /// <summary>
    /// Finite-field Diffie-Hellman in RFC 7919's ffdhe3072 group (the group
    /// TLS 1.3 uses), with the platform's <see cref="BigInteger"/>: the .NET
    /// Standard 2.1 profile of Unity's Mono and IL2CPP has no elliptic-curve
    /// Diffie-Hellman and no X25519, and nothing here is hand-made crypto.
    /// Private exponents are 384 random bits (RFC 7919 asks for at least 275
    /// in this group). A public value from the network is refused unless it
    /// lies in 2..p-2 (RFC 7919, 5.1).
    /// </summary>
    public static class NetKeyExchange
    {
        /// <summary>Bytes of a public value and of the shared secret (big-endian, fixed length).</summary>
        public const int KeyBytes = 384;

        const int ExponentBytes = 48;

        /// <summary>The ffdhe3072 prime of RFC 7919, appendix A.2 (generator 2); a test rebuilds it from the RFC's definition.</summary>
        public const string PrimeHex =
            "FFFFFFFFFFFFFFFFADF85458A2BB4A9AAFDC5620273D3CF1D8B9C583CE2D3695A9E13641146433FBCC939DCE249B3EF9" +
            "7D2FE363630C75D8F681B202AEC4617AD3DF1ED5D5FD65612433F51F5F066ED0856365553DED1AF3B557135E7F57C935" +
            "984F0C70E0E68B77E2A689DAF3EFE8721DF158A136ADE73530ACCA4F483A797ABC0AB182B324FB61D108A94BB2C8E3FB" +
            "B96ADAB760D7F4681D4F42A3DE394DF4AE56EDE76372BB190B07A7C8EE0A6D709E02FCE1CDF7E2ECC03404CD28342F61" +
            "9172FE9CE98583FF8E4F1232EEF28183C3FE3B1B4C6FAD733BB5FCBC2EC22005C58EF1837D1683B2C6F34A26C1B2EFFA" +
            "886B4238611FCFDCDE355B3B6519035BBC34F4DEF99C023861B46FC9D6E6C9077AD91D2691F7F7EE598CB0FAC186D91C" +
            "AEFE130985139270B4130C93BC437944F4FD4452E2D74DD364F2E21E71F54BFF5CAE82AB9C9DF69EE86D2BC522363A0D" +
            "ABC521979B0DEADA1DBF9A42D5C4484E0ABCD06BFA53DDEF3C1B20EE3FD59D7C25E41D2B66C62E37FFFFFFFFFFFFFFFF";

        internal static readonly BigInteger Prime = FromBigEndian(HexBytes(PrimeHex));
        static readonly BigInteger s_Generator = new BigInteger(2);

        /// <summary>One side's key: a random private exponent and its public value.</summary>
        public sealed class KeyPair
        {
            internal BigInteger Private;

            /// <summary><see cref="KeyBytes"/> bytes, big-endian.</summary>
            public byte[] Public;
        }

        /// <summary>A fresh key (a few milliseconds of work: call it off the main thread where it matters).</summary>
        public static KeyPair NewKey()
        {
            var secret = new byte[ExponentBytes];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                BigInteger x;
                do
                {
                    rng.GetBytes(secret);
                    x = FromBigEndian(secret);
                }
                while (x < 2);

                Array.Clear(secret, 0, secret.Length);
                return new KeyPair { Private = x, Public = ToBigEndian(BigInteger.ModPow(s_Generator, x, Prime), KeyBytes) };
            }
        }

        /// <summary>Whether <paramref name="value"/> is a public value this group takes: exactly <see cref="KeyBytes"/> bytes, in 2..p-2.</summary>
        public static bool IsValidPublic(byte[] value)
        {
            if (value == null || value.Length != KeyBytes)
            {
                return false;
            }

            BigInteger y = FromBigEndian(value);
            return y >= 2 && y <= Prime - 2;
        }

        /// <summary>The secret both sides share: their public value to our private exponent; false when their value is not one this group takes.</summary>
        public static bool TryAgree(KeyPair mine, byte[] theirs, out byte[] shared)
        {
            shared = null;
            if (mine == null || !IsValidPublic(theirs))
            {
                return false;
            }

            BigInteger z = BigInteger.ModPow(FromBigEndian(theirs), mine.Private, Prime);
            if (z <= 1 || z == Prime - 1)
            {
                return false;
            }

            shared = ToBigEndian(z, KeyBytes);
            return true;
        }

        internal static BigInteger FromBigEndian(byte[] bigEndian)
        {
            // BigInteger reads little-endian two's complement: reverse, and a zero byte on top keeps it positive.
            var le = new byte[bigEndian.Length + 1];
            for (int i = 0; i < bigEndian.Length; i++)
            {
                le[i] = bigEndian[bigEndian.Length - 1 - i];
            }

            return new BigInteger(le);
        }

        internal static byte[] ToBigEndian(BigInteger v, int length)
        {
            byte[] le = v.ToByteArray();
            int n = le.Length;
            while (n > 0 && le[n - 1] == 0)
            {
                n--;
            }

            if (n > length)
            {
                throw new ArgumentException("value too large", nameof(v));
            }

            var be = new byte[length];
            for (int i = 0; i < n; i++)
            {
                be[length - 1 - i] = le[i];
            }

            return be;
        }

        internal static byte[] HexBytes(string hex)
        {
            var b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++)
            {
                b[i] = byte.Parse(hex.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }

            return b;
        }
    }

    /// <summary>HKDF with HMAC-SHA256 (RFC 5869), built on the platform's HMAC.</summary>
    public static class NetKdf
    {
        /// <summary>
        /// PBKDF2 with HMAC-SHA256 (RFC 8018), one 32-byte block, built on the
        /// platform's HMAC like <see cref="Extract"/> (the .NET Standard 2.1
        /// profile Unity builds against has no static PBKDF2). Slow on purpose:
        /// it makes each guess at a password cost <paramref name="iterations"/>
        /// hashes (#1079). Same input, same output on every machine.
        /// </summary>
        public static byte[] Pbkdf2Sha256(byte[] password, byte[] salt, int iterations)
        {
            if (iterations < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(iterations));
            }

            salt = salt ?? Array.Empty<byte>();
            using (var h = new HMACSHA256(password ?? Array.Empty<byte>()))
            {
                var first = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, first, 0, salt.Length);
                first[first.Length - 1] = 1; // the block number, big-endian
                byte[] u = h.ComputeHash(first);
                var result = (byte[])u.Clone();
                for (int i = 1; i < iterations; i++)
                {
                    u = h.ComputeHash(u);
                    for (int j = 0; j < result.Length; j++)
                    {
                        result[j] ^= u[j];
                    }
                }

                return result;
            }
        }

        public static byte[] Extract(byte[] salt, byte[] inputKey)
        {
            using (var h = new HMACSHA256(salt == null || salt.Length == 0 ? new byte[32] : salt))
            {
                return h.ComputeHash(inputKey ?? Array.Empty<byte>());
            }
        }

        public static byte[] Expand(byte[] prk, byte[] info, int length)
        {
            if (length < 0 || length > 255 * 32)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }

            info = info ?? Array.Empty<byte>();
            var okm = new byte[length];
            var t = Array.Empty<byte>();
            using (var h = new HMACSHA256(prk))
            {
                int done = 0;
                for (byte i = 1; done < length; i++)
                {
                    var input = new byte[t.Length + info.Length + 1];
                    Buffer.BlockCopy(t, 0, input, 0, t.Length);
                    Buffer.BlockCopy(info, 0, input, t.Length, info.Length);
                    input[input.Length - 1] = i;
                    t = h.ComputeHash(input);
                    int take = Math.Min(t.Length, length - done);
                    Buffer.BlockCopy(t, 0, okm, done, take);
                    done += take;
                }
            }

            return okm;
        }
    }

    /// <summary>
    /// One direction of an encrypted connection: AES-256 in counter mode
    /// (NIST SP 800-38A), then HMAC-SHA256 over the frame's sequence number
    /// and the ciphertext (encrypt-then-MAC), the construction of SSH's
    /// aes256-ctr with hmac-sha2-256-etm. The sequence number is not sent:
    /// each side counts the frames of its direction, so a frame altered,
    /// dropped, replayed or reordered on the way fails its check. The
    /// counter block of frame s, block i, is s then i (8 bytes each,
    /// big-endian): never the same twice under one key. One thread at a time.
    /// </summary>
    public sealed class NetCipher : IDisposable
    {
        public const int TagBytes = 32;

        /// <summary>What sealing adds to a payload.</summary>
        public const int Overhead = TagBytes;

        const int Block = 16;

        readonly Aes m_Aes;
        readonly ICryptoTransform m_Blocks;
        readonly HMACSHA256 m_Mac;
        readonly byte[] m_SequenceBytes = new byte[8];
        ulong m_Sequence;

        public NetCipher(byte[] encryptionKey, byte[] macKey)
        {
            if (encryptionKey == null || encryptionKey.Length != 32 || macKey == null || macKey.Length != 32)
            {
                throw new ArgumentException("keys are 32 bytes");
            }

            m_Aes = Aes.Create();
            m_Aes.Mode = CipherMode.ECB;
            m_Aes.Padding = PaddingMode.None;
            m_Aes.Key = encryptionKey;
            m_Blocks = m_Aes.CreateEncryptor();
            m_Mac = new HMACSHA256(macKey);
        }

        /// <summary>Frames sealed or opened so far.</summary>
        public ulong Sequence => m_Sequence;

        /// <summary>The ciphertext of <paramref name="payload"/> and its tag; the next sequence number is used up.</summary>
        public byte[] Seal(byte[] payload)
        {
            payload = payload ?? Array.Empty<byte>();
            var frame = new byte[payload.Length + TagBytes];
            Buffer.BlockCopy(payload, 0, frame, 0, payload.Length);
            CounterXor(m_Blocks, m_Sequence, 0, frame, payload.Length);
            byte[] tag = Tag(frame, payload.Length);
            Buffer.BlockCopy(tag, 0, frame, payload.Length, TagBytes);
            m_Sequence++;
            return frame;
        }

        /// <summary>The payload of <paramref name="frame"/> when its tag checks for the next sequence number; false (and nothing used up) when it does not.</summary>
        public bool TryOpen(byte[] frame, out byte[] payload)
        {
            payload = null;
            if (frame == null || frame.Length < TagBytes)
            {
                return false;
            }

            int n = frame.Length - TagBytes;
            byte[] tag = Tag(frame, n);
            int diff = 0;
            for (int i = 0; i < TagBytes; i++)
            {
                diff |= tag[i] ^ frame[n + i];
            }

            if (diff != 0)
            {
                return false;
            }

            payload = new byte[n];
            Buffer.BlockCopy(frame, 0, payload, 0, n);
            CounterXor(m_Blocks, m_Sequence, 0, payload, n);
            m_Sequence++;
            return true;
        }

        byte[] Tag(byte[] data, int count)
        {
            for (int i = 0; i < 8; i++)
            {
                m_SequenceBytes[i] = (byte)(m_Sequence >> (56 - 8 * i));
            }

            m_Mac.Initialize();
            m_Mac.TransformBlock(m_SequenceBytes, 0, 8, null, 0);
            m_Mac.TransformFinalBlock(data, 0, count);
            return m_Mac.Hash;
        }

        /// <summary>XORs the first <paramref name="count"/> bytes of <paramref name="data"/> with the AES keystream of counter blocks (<paramref name="high"/>, <paramref name="firstLow"/> + i).</summary>
        internal static void CounterXor(ICryptoTransform blocks, ulong high, ulong firstLow, byte[] data, int count)
        {
            int nBlocks = (count + Block - 1) / Block;
            if (nBlocks == 0)
            {
                return;
            }

            var counters = new byte[nBlocks * Block];
            for (int b = 0; b < nBlocks; b++)
            {
                ulong low = unchecked(firstLow + (ulong)b);
                int at = b * Block;
                for (int i = 0; i < 8; i++)
                {
                    counters[at + i] = (byte)(high >> (56 - 8 * i));
                    counters[at + 8 + i] = (byte)(low >> (56 - 8 * i));
                }
            }

            var stream = new byte[counters.Length];
            blocks.TransformBlock(counters, 0, counters.Length, stream, 0);
            for (int i = 0; i < count; i++)
            {
                data[i] ^= stream[i];
            }
        }

        public void Dispose()
        {
            m_Blocks.Dispose();
            m_Aes.Dispose();
            m_Mac.Dispose();
        }
    }

    /// <summary>What one key exchange gives both ends: a cipher for each direction and the channel binding.</summary>
    public sealed class NetChannelKeys
    {
        internal byte[] ClientToHostKey;
        internal byte[] ClientToHostMac;
        internal byte[] HostToClientKey;
        internal byte[] HostToClientMac;

        /// <summary>See <see cref="ISecureNetConnection.ChannelBinding"/>.</summary>
        public byte[] Binding;

        /// <summary>The cipher this end seals with (<paramref name="client"/>: the end that dialled).</summary>
        public NetCipher ForSending(bool client) => client ? new NetCipher(ClientToHostKey, ClientToHostMac) : new NetCipher(HostToClientKey, HostToClientMac);

        /// <summary>The cipher this end opens with.</summary>
        public NetCipher ForReceiving(bool client) => ForSending(!client);
    }

    /// <summary>
    /// The key exchange at the start of every connection (protocol 5): the
    /// dialler's first frame is its key share, laid out like an older Hello
    /// (kind, magic <c>OSKY</c>, protocol) so a game of protocol 4 refuses it
    /// by version, plainly; the listener answers with its own share, or, to a
    /// game of another protocol, with a plain Refused it can read. Then both
    /// derive keys (HKDF over the shared secret, salted with the hash of both
    /// shares) and every later frame is sealed (<see cref="NetCipher"/>).
    /// </summary>
    public static class NetHandshake
    {
        /// <summary>The cipher suite: ffdhe3072, AES-256-CTR, HMAC-SHA256, HKDF-SHA256.</summary>
        public const byte Suite = 1;

        /// <summary>The largest frame taken before the key exchange: room for an older game's Hello, nothing like a full frame.</summary>
        public const int MaxFrameBytes = 72 * 1024;

        const int HeaderBytes = 1 + 4 + 2 + 1;

        static readonly byte[] s_Info = Encoding.ASCII.GetBytes("OpenSquare 5 channel keys");
        static readonly byte[] s_FingerprintLabel = Encoding.ASCII.GetBytes("OpenSquare game key\0");

        public static byte[] ClientHello(byte[] publicKey) => Hello(NetMessageKind.Hello, publicKey);

        public static byte[] ServerHello(byte[] publicKey) => Hello(NetMessageKind.KeyExchange, publicKey);

        static byte[] Hello(NetMessageKind kind, byte[] publicKey)
        {
            var w = new NetWriter(HeaderBytes + NetKeyExchange.KeyBytes);
            w.U8((byte)kind);
            w.U32(HelloMessage.Magic);
            w.U16((ushort)NetCodec.ProtocolVersion);
            w.U8(Suite);
            byte[] head = w.ToArray();
            var all = new byte[head.Length + publicKey.Length];
            Buffer.BlockCopy(head, 0, all, 0, head.Length);
            Buffer.BlockCopy(publicKey, 0, all, head.Length, publicKey.Length);
            return all;
        }

        /// <summary>
        /// Reads a dialler's first frame. <paramref name="protocol"/> is the
        /// version it speaks (-1: not an OpenSquare Hello at all, a Probe of an
        /// older game included); <paramref name="publicKey"/> is set only for
        /// this protocol, with this suite and a whole key.
        /// </summary>
        public static bool TryReadClientHello(byte[] frame, out int protocol, out byte[] publicKey) => TryRead(frame, NetMessageKind.Hello, out protocol, out publicKey);

        /// <summary>Reads a listener's answer; false when it is anything but a key share of this protocol.</summary>
        public static bool TryReadServerHello(byte[] frame, out byte[] publicKey) => TryRead(frame, NetMessageKind.KeyExchange, out int protocol, out publicKey) && protocol == NetCodec.ProtocolVersion;

        static bool TryRead(byte[] frame, NetMessageKind kind, out int protocol, out byte[] publicKey)
        {
            protocol = -1;
            publicKey = null;
            if (frame == null || frame.Length < 7 || frame[0] != (byte)kind)
            {
                return false;
            }

            var r = new NetReader(frame, 1);
            if (r.U32() != HelloMessage.Magic)
            {
                return false;
            }

            protocol = r.U16();
            if (protocol != NetCodec.ProtocolVersion)
            {
                return false;
            }

            if (frame.Length != HeaderBytes + NetKeyExchange.KeyBytes || frame[HeaderBytes - 1] != Suite)
            {
                return false;
            }

            publicKey = new byte[NetKeyExchange.KeyBytes];
            Buffer.BlockCopy(frame, HeaderBytes, publicKey, 0, publicKey.Length);
            return NetKeyExchange.IsValidPublic(publicKey);
        }

        /// <summary>The keys of a connection from its shared secret and both hello frames, exactly as sent.</summary>
        public static NetChannelKeys Derive(byte[] shared, byte[] clientHello, byte[] serverHello)
        {
            byte[] transcript;
            using (SHA256 sha = SHA256.Create())
            {
                var both = new byte[clientHello.Length + serverHello.Length];
                Buffer.BlockCopy(clientHello, 0, both, 0, clientHello.Length);
                Buffer.BlockCopy(serverHello, 0, both, clientHello.Length, serverHello.Length);
                transcript = sha.ComputeHash(both);
            }

            byte[] okm = NetKdf.Expand(NetKdf.Extract(transcript, shared), s_Info, 5 * 32);
            byte[] Part(int i)
            {
                var p = new byte[32];
                Buffer.BlockCopy(okm, 32 * i, p, 0, 32);
                return p;
            }

            var keys = new NetChannelKeys
            {
                ClientToHostKey = Part(0),
                ClientToHostMac = Part(1),
                HostToClientKey = Part(2),
                HostToClientMac = Part(3),
                Binding = Part(4),
            };
            Array.Clear(okm, 0, okm.Length);
            return keys;
        }

        /// <summary>
        /// What players compare to know they reached the right game: 48 bits
        /// of the SHA-256 of a listener's public key, as three groups of four
        /// hex digits ("3F2A 91C0 77DE"). Anyone between them would have to
        /// show their own key, and finding one with the same 48 bits takes far
        /// more key exchanges than a game lasts.
        /// </summary>
        public static string Fingerprint(byte[] publicKey)
        {
            if (publicKey == null || publicKey.Length == 0)
            {
                return "";
            }

            byte[] h;
            using (SHA256 sha = SHA256.Create())
            {
                var all = new byte[s_FingerprintLabel.Length + publicKey.Length];
                Buffer.BlockCopy(s_FingerprintLabel, 0, all, 0, s_FingerprintLabel.Length);
                Buffer.BlockCopy(publicKey, 0, all, s_FingerprintLabel.Length, publicKey.Length);
                h = sha.ComputeHash(all);
            }

            var sb = new StringBuilder(14);
            for (int i = 0; i < 6; i++)
            {
                if (i > 0 && i % 2 == 0)
                {
                    sb.Append(' ');
                }

                sb.Append(h[i].ToString("X2", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }
    }
}
