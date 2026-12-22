using System;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>
    /// SPAKE2 (RFC 9382) over ffdhe3072 for the game's password and admin
    /// secret (protocol 9, #1164): the key schedule against the RFC's own
    /// vectors, the group part against another implementation, and what a
    /// wrong password, a machine in between or a bad share gets. Plain C#.
    /// </summary>
    public class NetPakeTests
    {
        static string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();

        static byte[] Bytes(string hex) => NetKeyExchange.HexBytes(hex.ToUpperInvariant());

        static string Sha(byte[] b)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(b));
            }
        }

        // RFC 9382, appendix B (P256-SHA256-HKDF-HMAC): A, B, pA, pB, K, w, Ke, KcA, KcB, A conf, B conf.
        // The curve is not ours, but the transcript and key schedule are the same for every group.
        static readonly string[][] RfcVectors =
        {
            new[] { "server", "client", "04a56fa807caaa53a4d28dbb9853b9815c61a411118a6fe516a8798434751470f9010153ac33d0d5f2047ffdb1a3e42c9b4e6be662766e1eeb4116988ede5f912c", "0406557e482bd03097ad0cbaa5df82115460d951e3451962f1eaf4367a420676d09857ccbc522686c83d1852abfa8ed6e4a1155cf8f1543ceca528afb591a1e0b7", "0412af7e89717850671913e6b469ace67bd90a4df8ce45c2af19010175e37eed69f75897996d539356e2fa6a406d528501f907e04d97515fbe83db277b715d3325", "2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f", "0e0672dc86f8e45565d338b0540abe69", "00c12546835755c86d8c0db7851ae86f", "a9fa3406c3b781b93d804485430ca27a", "58ad4aa88e0b60d5061eb6b5dd93e80d9c4f00d127c65b3b35b1b5281fee38f0", "d3e2e547f1ae04f2dbdbf0fc4b79f8ecff2dff314b5d32fe9fcef2fb26dc459b" },
            new[] { "", "client", "04a897b769e681c62ac1c2357319a3d363f610839c4477720d24cbe32f5fd85f44fb92ba966578c1b712be6962498834078262caa5b441ecfa9d4a9485720e918a", "04e0f816fd1c35e22065d5556215c097e799390d16661c386e0ecc84593974a61b881a8c82327687d0501862970c64565560cb5671f696048050ca66ca5f8cc7fc", "048f83ec9f6e4f87cc6f9dc740bdc2769725f923364f01c84148c049a39a735ebda82eac03e00112fd6a5710682767cff5361f7e819e53d8d3c3a2922e0d837aa6", "0548d8729f730589e579b0475a582c1608138ddf7054b73b5381c7e883e2efae", "642f05c473c2cd79909f9a841e2f30a7", "c6be376fc7cd1301fd0a13adf3e7bffd", "b7243f4ae60440a49b3f8cab3c1fba07", "47d29e6666af1b7dd450d571233085d7a9866e4d49d2645e2df975489521232b", "3313c5cefc361d27fb16847a91c2a73b766ffa90a4839122a9b70a2f6bd1d6df" },
            new[] { "server", "", "04f88fb71c99bfffaea370966b7eb99cd4be0ff1a7d335caac4211c4afd855e2e15a873b298503ad8ba1d9cbb9a392d2ba309b48bfd7879aefd0f2cea6009763b0", "040c269d6be017dccb15182ac6bfcd9e2a14de019dd587eaf4bdfd353f031101e7cca177f8eb362a6e83e7d5e729c0732e1b528879c086f39ba0f31a9661bd34db", "0445ee233b8ecb51ebd6e7da3f307e88a1616bae2166121221fdc0dadb986afaf3ec8a988dc9c626fa3b99f58a7ca7c9b844bb3e8dd9554aafc5b53813504c1cbe", "626e0cdc7b14c9db3e52a0b1b3a768c98e37852d5db30febe0497b14eae8c254", "005184ff460da2ce59062c87733c299c", "f3da53604f0aeecea5a33be7bddf6edf", "9e3f86848736f159bd92b6e107ec6799", "bc9f9bbe99f26d0b2260e6456e05a86196a3307ec6663a18bf6ac825736533b2", "c2370e1bf813b086dff0d834e74425a06e6390f48f5411900276dcccc5a297ec" },
            new[] { "", "", "04a65b367a3f613cf9f0654b1b28a1e3a8a40387956c8ba6063e8658563890f46ca1ef6a676598889fc28de2950ab8120b79a5ef1ea4c9f44bc98f585634b46d66", "04589f13218822710d98d8b2123a079041052d9941b9cf88c6617ddb2fcc0494662eea8ba6b64692dc318250030c6af045cb738bc81ba35b043c3dcb46adf6f58d", "041a3c03d51b452537ca2a1fea6110353c6d5ed483c4f0f86f4492ca3f378d40a994b4477f93c64d928edbbcd3e85a7c709b7ea73ee97986ce3d1438e135543772", "7bf46c454b4c1b25799527d896508afd5fc62ef4ec59db1efb49113063d70cca", "fc6374762ba5cf11f4b2caa08b2cd1b9", "5dbd2f477166b7fb6d61febbd77a5563", "7689b4654407a5faeffdc8f18359d8a3", "dfb4db8d48ae5a675963ea5e6c19d98d4ea028d8e898dad96ea19a80ade95dca", "d0f0609d1613138d354f7e95f19fb556bf52d751947241e8c7118df5ef0ae175" },
        };

        [Test]
        public void TheKeyScheduleMatchesTheRfcsVectors()
        {
            Assert.That(RfcVectors.Length, Is.EqualTo(4));
            foreach (string[] v in RfcVectors)
            {
                Spake2.Keys k = Spake2.Schedule(Encoding.ASCII.GetBytes(v[0]), Encoding.ASCII.GetBytes(v[1]), Bytes(v[2]), Bytes(v[3]), Bytes(v[4]), Bytes(v[5]), null);
                string at = "A='" + v[0] + "', B='" + v[1] + "'";
                Assert.That(Hex(k.Ke), Is.EqualTo(v[6]), at);
                Assert.That(Hex(k.KcA), Is.EqualTo(v[7]), at);
                Assert.That(Hex(k.KcB), Is.EqualTo(v[8]), at);
                Assert.That(Hex(k.ConfirmA), Is.EqualTo(v[9]), at);
                Assert.That(Hex(k.ConfirmB), Is.EqualTo(v[10]), at);
            }
        }

        [Test]
        public void MAndNAreInTheGroupAndNobodyChoseThem()
        {
            BigInteger p = NetKeyExchange.Prime;
            Assert.That(Spake2.Q * 2 + 1, Is.EqualTo(p));
            Assert.That(BigInteger.ModPow(2, Spake2.Q, p), Is.EqualTo(BigInteger.One), "2 generates the subgroup of order q (RFC 7919)");
            Assert.That(BigInteger.ModPow(Spake2.M, Spake2.Q, p), Is.EqualTo(BigInteger.One));
            Assert.That(BigInteger.ModPow(Spake2.N, Spake2.Q, p), Is.EqualTo(BigInteger.One));
            Assert.That(Spake2.M, Is.Not.EqualTo(Spake2.N));
            Assert.That(Spake2.HashToGroup(Spake2.MSeed), Is.EqualTo(Spake2.M), "rebuilt from its seed");

            // Worked out with another implementation (Python's int, hmac and hashlib): SHA-256 of each, 384 bytes big-endian.
            Assert.That(Sha(NetKeyExchange.ToBigEndian(Spake2.M, Spake2.ElementBytes)), Is.EqualTo("359bf4d5cac537d9400831cd9c1e493ded7fd18ea40de11b3a41672d7f970c3e"));
            Assert.That(Sha(NetKeyExchange.ToBigEndian(Spake2.N, Spake2.ElementBytes)), Is.EqualTo("b9d68d748d4b65b51cbe0bb9bc6b4c3aecf4e99688c91ef8cad58a3b64f94557"));
        }

        [Test]
        public void AnExchangeIsTheSameOnEveryMachine()
        {
            // A pinned exchange, worked out with another implementation (Python): fixed w, x and y.
            byte[] salt = Enumerable.Range(0, Spake2.SaltBytes).Select(i => (byte)i).ToArray();
            byte[] binding = Enumerable.Range(100, 32).Select(i => (byte)i).ToArray();
            byte[] w = Spake2.SecretScalar("open sesame", salt);
            Assert.That(Hex(w), Is.EqualTo("0a6825f81be83736a498ae34962190862139a117faecf6cdc258ae267d952610"));
            var a = new Spake2.Exchange(new Spake2.Secret(w, true), NetKeyExchange.FromBigEndian(Bytes("2d711642b726b04401627ca9fbac32f5c8530fb1903cc4db02258717921a48815dde896887f6754c9b15bfe3a441ae48")));
            var b = new Spake2.Exchange(new Spake2.Secret(w, false), NetKeyExchange.FromBigEndian(Bytes("a1fce4363854ff888cff4b8e7875d600c2682390412a8cf79b37d0b11148b0faef90d9c1ec76b1edc9edfaf2c0c05359")));
            Assert.That(Sha(a.Share), Is.EqualTo("60b6aa96d7017165d532cf55c09fa9b65eda32812bcb5725e0a2b6fd39a76c00"));
            Assert.That(Sha(b.Share), Is.EqualTo("1176eed12158dc7ea224711c11b74ae708dc921a34692839f37c0ddf1f3b79ff"));
            Assert.That(a.TryFinish(b.Share, LockstepSession.PasswordAad(binding), out Spake2.Keys ka), Is.True);
            Assert.That(b.TryFinish(a.Share, LockstepSession.PasswordAad(binding), out Spake2.Keys kb), Is.True);
            Assert.That(Hex(ka.Ke), Is.EqualTo("1f988577e2843040d3e49608afcad11a"));
            Assert.That(Hex(ka.ConfirmA), Is.EqualTo("0875492e68a33df9f2a98dd86950f99da8c753400d7f86914013cbb33f1722fb"));
            Assert.That(Hex(ka.ConfirmB), Is.EqualTo("0b428c7dbe2e9ff041a99e35517ebec2bd107807f22d84365e87daa6ff5f98e8"));
            Assert.That(kb.ConfirmA, Is.EqualTo(ka.ConfirmA));
            Assert.That(kb.ConfirmB, Is.EqualTo(ka.ConfirmB));
        }

        [Test]
        public void BothSidesAgreeOnlyWithTheSamePassword()
        {
            byte[] salt = Spake2.NewSalt();
            byte[] aad = LockstepSession.PasswordAad(new byte[32]);
            Spake2.Secret host = LockstepSession.CoordinatorSecret("open sesame", salt);
            var b = new Spake2.Exchange(host);
            var right = new Spake2.Exchange(LockstepSession.JoinerSecret("  open sesame ", salt));
            Assert.That(right.TryFinish(b.Share, aad, out Spake2.Keys kr), Is.True);
            Assert.That(b.TryFinish(right.Share, aad, out Spake2.Keys kbr), Is.True);
            Assert.That(kr.ConfirmA, Is.EqualTo(kbr.ConfirmA), "spaces around it are dropped, as before");
            Assert.That(kr.Ke, Is.EqualTo(kbr.Ke));

            var b2 = new Spake2.Exchange(host);
            var wrong = new Spake2.Exchange(LockstepSession.JoinerSecret("open says me", salt));
            Assert.That(wrong.TryFinish(b2.Share, aad, out Spake2.Keys kw), Is.True, "a wrong password still gives keys");
            Assert.That(b2.TryFinish(wrong.Share, aad, out Spake2.Keys kbw), Is.True);
            Assert.That(kw.ConfirmA, Is.Not.EqualTo(kbw.ConfirmA), "but they do not match");
            Assert.That(kw.ConfirmB, Is.Not.EqualTo(kbw.ConfirmB));

            var other = new Spake2.Exchange(LockstepSession.JoinerSecret("open sesame", Spake2.NewSalt()));
            var b3 = new Spake2.Exchange(host);
            Assert.That(other.TryFinish(b3.Share, aad, out Spake2.Keys ko), Is.True);
            Assert.That(b3.TryFinish(other.Share, aad, out Spake2.Keys kbo), Is.True);
            Assert.That(ko.ConfirmA, Is.Not.EqualTo(kbo.ConfirmA), "the salt is part of w");
        }

        [Test]
        public void SharesDifferEveryTimeAndHideThePassword()
        {
            byte[] salt = Spake2.NewSalt();
            Spake2.Secret s = LockstepSession.JoinerSecret("open sesame", salt);
            Assert.That(new Spake2.Exchange(s).Share, Is.Not.EqualTo(new Spake2.Exchange(s).Share));
            Assert.That(new Spake2.Exchange(s).Share.Length, Is.EqualTo(Spake2.ElementBytes));
        }

        [Test]
        public void AShareTheGroupDoesNotTakeIsRefused()
        {
            var a = new Spake2.Exchange(LockstepSession.JoinerSecret("pw", new byte[Spake2.SaltBytes]));
            foreach (BigInteger bad in new[] { BigInteger.Zero, BigInteger.One, NetKeyExchange.Prime - 1, NetKeyExchange.Prime, NetKeyExchange.Prime + 1 })
            {
                byte[] share = bad <= NetKeyExchange.Prime ? NetKeyExchange.ToBigEndian(bad, Spake2.ElementBytes) : Enumerable.Repeat((byte)0xFF, Spake2.ElementBytes).ToArray();
                Assert.That(a.TryFinish(share, null, out Spake2.Keys k), Is.False, bad.ToString());
                Assert.That(k, Is.Null);
            }

            Assert.That(a.TryFinish(new byte[10], null, out _), Is.False, "too short");
            Assert.That(a.TryFinish(null, null, out _), Is.False);
        }

        [Test]
        public void ChallengeAndProofTravel()
        {
            var c = new ChallengeMessage { Salt = new byte[Spake2.SaltBytes], PasswordShare = Enumerable.Repeat((byte)5, Spake2.ElementBytes).ToArray() };
            var back = (ChallengeMessage)NetCodec.Decode(NetCodec.Encode(c));
            Assert.That(back.PasswordNeeded, Is.True);
            Assert.That(back.PasswordShare, Is.EqualTo(c.PasswordShare));
            Assert.That(back.AdminShare, Is.Empty);

            var proof = new ProofMessage { PasswordShare = c.PasswordShare, PasswordConfirm = new byte[32], AdminShare = c.PasswordShare, AdminConfirm = new byte[32], Token = new byte[16] };
            var pb = (ProofMessage)NetCodec.Decode(NetCodec.Encode(proof));
            Assert.That(pb.AdminShare, Is.EqualTo(proof.AdminShare));
            Assert.That(pb.PasswordConfirm.Length, Is.EqualTo(32));

            // A share of the wrong length, or a salt missing, is refused as it is read.
            Assert.That(NetCodec.TryDecode(NetCodec.Encode(new ChallengeMessage { Salt = new byte[Spake2.SaltBytes], PasswordShare = new byte[10] }), out _, out _), Is.False);
            Assert.That(NetCodec.TryDecode(NetCodec.Encode(new ChallengeMessage { Salt = new byte[3] }), out _, out _), Is.False);
            Assert.That(NetCodec.TryDecode(NetCodec.Encode(new ProofMessage { PasswordShare = new byte[10] }), out _, out _), Is.False);
        }
    }
}
