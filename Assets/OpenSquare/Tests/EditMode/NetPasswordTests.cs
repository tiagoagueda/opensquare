using System;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The password proofs are stretched (protocol 6, #1079), the same on every machine, and the
    /// password mark reaches the LAN list and the probe answer. Plain C#.
    /// </summary>
    public class NetPasswordTests
    {
        static readonly byte[] Nonce = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

        static byte[] Binding()
        {
            var b = new byte[32];
            for (int i = 0; i < b.Length; i++) b[i] = (byte)(100 + i);
            return b;
        }

        static string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();

        [Test]
        public void Pbkdf2MatchesTheKnownVector()
        {
            // PBKDF2-HMAC-SHA256, "passwd", "salt", one round (RFC 7914, section 11, first vector's first block).
            byte[] k = NetKdf.Pbkdf2Sha256(Encoding.ASCII.GetBytes("passwd"), Encoding.ASCII.GetBytes("salt"), 1);
            Assert.That(Hex(k), Is.EqualTo("55ac046e56e3089fec1691c22544b605f94185216dde0465e68b9d57c20dacbc"));
        }

        [Test]
        public void Pbkdf2MatchesThePlatformsOwn()
        {
            byte[] salt = Encoding.UTF8.GetBytes("a salt of some length");
            using (var r = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes("correct horse"), salt, 3000, HashAlgorithmName.SHA256))
            {
                Assert.That(NetKdf.Pbkdf2Sha256(Encoding.UTF8.GetBytes("correct horse"), salt, 3000), Is.EqualTo(r.GetBytes(32)));
            }
        }

        [Test]
        public void TheProofIsTheSameOnEveryMachine()
        {
            // Worked out with another implementation (Python's hashlib.pbkdf2_hmac and hmac): a pinned vector.
            Assert.That(Hex(LockstepSession.PasswordProof("open sesame", Nonce, Binding())),
                Is.EqualTo("4529dd1d15be0358e826fc98e6df355c7de35cf87d4bbf915860ed953a95bf48"));
            Assert.That(LockstepSession.PasswordProof("  open sesame ", Nonce, Binding()), Is.EqualTo(LockstepSession.PasswordProof("open sesame", Nonce, Binding())), "spaces around it are dropped, as before");
        }

        [Test]
        public void ProofsDifferByPasswordNonceAndPurpose()
        {
            byte[] a = LockstepSession.PasswordProof("pw one", Nonce, Binding());
            Assert.That(LockstepSession.PasswordProof("pw two", Nonce, Binding()), Is.Not.EqualTo(a));
            byte[] other = (byte[])Nonce.Clone();
            other[0] ^= 1;
            Assert.That(LockstepSession.PasswordProof("pw one", other, Binding()), Is.Not.EqualTo(a));
            Assert.That(LockstepSession.HostProof("pw one", Nonce, Binding()), Is.Not.EqualTo(a));
            Assert.That(LockstepSession.AdminProof("pw one", Nonce, Binding()), Is.Not.EqualTo(a));
            Assert.That(LockstepSession.PasswordProof("pw one", Nonce, Binding()), Is.EqualTo(a), "the cached key gives the same proof");
        }

        [Test]
        public void AGuessMadeTheOldCheapWayNoLongerMatches()
        {
            // What an eavesdropper's offline guess cost before protocol 6: one HMAC keyed by the password itself.
            byte[] message = Encoding.UTF8.GetBytes("OpenSquare password");
            var all = new byte[message.Length + 1 + Nonce.Length + 32];
            Buffer.BlockCopy(message, 0, all, 0, message.Length);
            Buffer.BlockCopy(Nonce, 0, all, message.Length + 1, Nonce.Length);
            Buffer.BlockCopy(Binding(), 0, all, message.Length + 1 + Nonce.Length, 32);
            byte[] cheap;
            using (var h = new HMACSHA256(Encoding.UTF8.GetBytes("open sesame")))
            {
                cheap = h.ComputeHash(all);
            }

            Assert.That(LockstepSession.PasswordProof("open sesame", Nonce, Binding()), Is.Not.EqualTo(cheap));
            Assert.That(LockstepSession.KeyIterations, Is.GreaterThanOrEqualTo(50_000), "each guess costs real work");
        }

        [Test]
        public void ProtocolSixIsNotSpokenWithFive()
        {
            // 7 since the PeerHello's proof is bound to its connection (#1090); 8 since track gauges are real millimetres, 0 the central guide rail (#1307).
            Assert.That(NetCodec.ProtocolVersion, Is.EqualTo(8));
        }

        [Test]
        public void TheProbeAnswerSaysAPasswordIsNeeded()
        {
            var info = new SessionInfoMessage { GameVersion = "0.11.0", SessionKind = SessionKind.Star, Players = 2, MaxPlayers = 8, PasswordNeeded = true };
            var back = (SessionInfoMessage)NetCodec.Decode(NetCodec.Encode(info));
            Assert.That(back.PasswordNeeded, Is.True);
            Assert.That(back.Players, Is.EqualTo(2));
            info.PasswordNeeded = false;
            Assert.That(((SessionInfoMessage)NetCodec.Decode(NetCodec.Encode(info))).PasswordNeeded, Is.False);

            // The old format (1) has no such byte: it is refused, not read as something else.
            byte[] old = NetCodec.Encode(info);
            old[1] = 1;
            Assert.That(NetCodec.TryDecode(old, out _, out _), Is.False);
        }

        [Test]
        public void TheLanAnnouncementCarriesThePasswordMark()
        {
            var a = new LanAnnouncement { Kind = LanGameKind.Server, Players = 1, MaxPlayers = 4, GameVersion = "0.11.0", Name = "Ana", PasswordNeeded = true };
            byte[] bytes = a.ToBytes();
            Assert.That(LanAnnouncement.TryRead(bytes, bytes.Length, out LanAnnouncement back), Is.True);
            Assert.That(back.PasswordNeeded, Is.True);
            Assert.That(back.InProgress, Is.False);
            a.PasswordNeeded = false;
            a.InProgress = true;
            bytes = a.ToBytes();
            Assert.That(LanAnnouncement.TryRead(bytes, bytes.Length, out back), Is.True);
            Assert.That(back.PasswordNeeded, Is.False);
            Assert.That(back.InProgress, Is.True);

            // A flag nobody defined is still refused.
            bytes[4 + 1 + 1 + 2 + 1 + 1] = 4;
            Assert.That(LanAnnouncement.TryRead(bytes, bytes.Length, out _), Is.False);
        }
    }
}
