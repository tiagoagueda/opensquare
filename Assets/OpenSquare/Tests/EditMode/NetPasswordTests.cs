using System;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The password is stretched (protocol 6, #1079), the same on every machine, then proved by
    /// SPAKE2 (protocol 9, #1164), and the password mark reaches the LAN list and the probe answer. Plain C#.
    /// </summary>
    public class NetPasswordTests
    {
        static readonly byte[] Salt = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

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
        public void TheSecretIsStretchedTheSameOnEveryMachine()
        {
            // Worked out with another implementation (Python's hashlib.pbkdf2_hmac): w for SPAKE2 (#1164).
            Assert.That(Hex(Spake2.SecretScalar("open sesame", Salt)), Is.EqualTo("0a6825f81be83736a498ae34962190862139a117faecf6cdc258ae267d952610"));
            Assert.That(LockstepSession.KeyIterations, Is.GreaterThanOrEqualTo(50_000), "each guess at w costs real work");
        }

        [Test]
        public void NothingOnTheWireLetsAGuessBeTestedOffline()
        {
            // Before protocol 9 a joiner's proof was an HMAC under the stretched password:
            // whoever saw it could try passwords against it. Now what the joiner sends is
            // its SPAKE2 share and a confirmation under a key that needs the other side's
            // secret exponent too: the same password, guessed right, still does not give it.
            byte[] salt = Salt;
            var host = new Spake2.Exchange(LockstepSession.CoordinatorSecret("open sesame", salt));
            var joiner = new Spake2.Exchange(LockstepSession.JoinerSecret("open sesame", salt));
            Assert.That(joiner.TryFinish(host.Share, LockstepSession.PasswordAad(Binding()), out Spake2.Keys sent), Is.True);

            // An eavesdropper who guesses right and plays the coordinator's side with its own exponent.
            var guess = new Spake2.Exchange(LockstepSession.CoordinatorSecret("open sesame", salt));
            Assert.That(guess.TryFinish(joiner.Share, LockstepSession.PasswordAad(Binding()), out Spake2.Keys tried), Is.True);
            Assert.That(tried.ConfirmA, Is.Not.EqualTo(sent.ConfirmA), "a right guess cannot be told from a wrong one");
        }

        [Test]
        public void ProtocolNineIsNotSpokenWithEight()
        {
            // 7 since the PeerHello's proof is bound to its connection (#1090); 8 since track gauges are real millimetres, 0 the central guide rail (#1307); 9 since SPAKE2 proves the password and the admin secret (#1164).
            Assert.That(NetCodec.ProtocolVersion, Is.EqualTo(9));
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
