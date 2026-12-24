using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Encrypted multiplayer links, protocol 5 (#1069 F27): the primitives
    /// against their published test vectors, frames altered or replayed on the
    /// wire, peers of protocol 4 told why, password proofs bound to the
    /// connection, the game key; and the accept loop that outlives a failed
    /// connection (#1027). Plain C#, real TCP on 127.0.0.1.
    /// </summary>
    public class NetEncryptionTests
    {
        // ---------------------------------------------------------------- the primitives

        [Test]
        public void TheGroupIsRfc7919Ffdhe3072()
        {
            // p = 2^3072 - 2^3008 + ([2^2942 * e] + 2625351) * 2^64 - 1 (RFC 7919, A.2), e from its series.
            const int guard = 3300;
            BigInteger sum = BigInteger.Zero;
            BigInteger term = BigInteger.One << guard;
            for (int k = 1; !term.IsZero; k++)
            {
                sum += term;
                term /= k;
            }

            BigInteger e2942 = sum >> (guard - 2942);
            BigInteger p = (BigInteger.One << 3072) - (BigInteger.One << 3008) + (e2942 + 2625351) * (BigInteger.One << 64) - 1;
            Assert.That(NetKeyExchange.Prime == p, Is.True, "the prime is RFC 7919's ffdhe3072");

            // 2 generates the subgroup of order q = (p - 1) / 2.
            Assert.That(BigInteger.ModPow(2, (p - 1) / 2, p).IsOne, Is.True);
        }

        [Test]
        public void HkdfGivesRfc5869sFirstTestCase()
        {
            byte[] ikm = Enumerable.Repeat((byte)0x0b, 22).ToArray();
            byte[] salt = Enumerable.Range(0, 13).Select(i => (byte)i).ToArray();
            byte[] info = Enumerable.Range(0xf0, 10).Select(i => (byte)i).ToArray();
            byte[] prk = NetKdf.Extract(salt, ikm);
            Assert.That(Hex(prk), Is.EqualTo("077709362c2e32df0ddc3f0dc47bba6390b6c73bb50f9c3122ec844ad7c2b3e5"));
            Assert.That(Hex(NetKdf.Expand(prk, info, 42)), Is.EqualTo("3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865"));
        }

        [Test]
        public void CounterModeGivesSp80038asVector()
        {
            // NIST SP 800-38A, F.5.5 CTR-AES256.Encrypt: counter f0f1..f7 | f8f9..ff, the low half counting.
            using (Aes aes = Aes.Create())
            {
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = Bytes("603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4");
                using (ICryptoTransform blocks = aes.CreateEncryptor())
                {
                    byte[] data = Bytes("6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e5130c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710");
                    NetCipher.CounterXor(blocks, 0xf0f1f2f3f4f5f6f7UL, 0xf8f9fafbfcfdfeffUL, data, data.Length);
                    Assert.That(Hex(data), Is.EqualTo("601ec313775789a5b7a7f504bbf3d228f443e3ca4d62b59aca84e990cacaf5c52b0930daa23de94ce87017ba2d84988ddfc9c58db67aada613c2dd08457941a6"));
                }
            }
        }

        [Test]
        public void BothSidesAgreeAndBadPublicValuesAreRefused()
        {
            NetKeyExchange.KeyPair a = NetKeyExchange.NewKey();
            NetKeyExchange.KeyPair b = NetKeyExchange.NewKey();
            Assert.That(a.Public.Length, Is.EqualTo(NetKeyExchange.KeyBytes));
            Assert.That(NetKeyExchange.TryAgree(a, b.Public, out byte[] ab), Is.True);
            Assert.That(NetKeyExchange.TryAgree(b, a.Public, out byte[] ba), Is.True);
            Assert.That(ab, Is.EqualTo(ba));
            Assert.That(a.Public, Is.Not.EqualTo(b.Public));

            BigInteger p = NetKeyExchange.Prime;
            foreach (BigInteger bad in new[] { BigInteger.Zero, BigInteger.One, p - 1, p })
            {
                byte[] value = bad == p ? NetKeyExchange.HexBytes(NetKeyExchange.PrimeHex) : NetKeyExchange.ToBigEndian(bad, NetKeyExchange.KeyBytes);
                Assert.That(NetKeyExchange.TryAgree(a, value, out _), Is.False, "refused: " + bad.ToString().Substring(0, Math.Min(12, bad.ToString().Length)));
            }

            Assert.That(NetKeyExchange.TryAgree(a, new byte[10], out _), Is.False, "too short");
            Assert.That(NetKeyExchange.TryAgree(a, null, out _), Is.False);
        }

        [Test]
        public void ASealedFrameOpensOnceInOrderAndAlteredOnesAreRefused()
        {
            NetChannelKeys keys = NetHandshake.Derive(new byte[NetKeyExchange.KeyBytes], new byte[] { 1 }, new byte[] { 2 });
            NetCipher send = keys.ForSending(true);
            byte[] first = send.Seal(Encoding.UTF8.GetBytes("meet at the square"));
            byte[] second = send.Seal(Encoding.UTF8.GetBytes("bring the plans"));
            Assert.That(first.Length, Is.EqualTo(18 + NetCipher.Overhead));
            Assert.That(Encoding.UTF8.GetString(first).Contains("square"), Is.False, "not in the clear");

            Assert.That(keys.ForReceiving(true).TryOpen(first, out _), Is.False, "the other direction's keys do not open it");

            // Altered: any bit, in the text or the tag.
            foreach (int at in new[] { 0, 10, first.Length - 1 })
            {
                byte[] altered = (byte[])first.Clone();
                altered[at] ^= 0x01;
                Assert.That(keys.ForReceiving(false).TryOpen(altered, out _), Is.False, "altered at " + at);
            }

            // Out of order, cut short.
            Assert.That(keys.ForReceiving(false).TryOpen(second, out _), Is.False, "the second frame first");
            Assert.That(keys.ForReceiving(false).TryOpen(first.Take(first.Length - 1).ToArray(), out _), Is.False);

            // In order, each once: a replay fails.
            NetCipher receive = keys.ForReceiving(false);
            Assert.That(receive.TryOpen(first, out byte[] a), Is.True);
            Assert.That(Encoding.UTF8.GetString(a), Is.EqualTo("meet at the square"));
            Assert.That(receive.TryOpen(first, out _), Is.False, "replayed");
            Assert.That(receive.TryOpen(second, out byte[] b), Is.True, "a refused frame uses nothing up");
            Assert.That(Encoding.UTF8.GetString(b), Is.EqualTo("bring the plans"));
        }

        [Test]
        public void HelloFramesCarryTheKeyAndAnOlderHelloSaysItsProtocol()
        {
            NetKeyExchange.KeyPair k = NetKeyExchange.NewKey();
            byte[] hello = NetHandshake.ClientHello(k.Public);
            Assert.That(NetHandshake.TryReadClientHello(hello, out int protocol, out byte[] key), Is.True);
            Assert.That(protocol, Is.EqualTo(NetCodec.ProtocolVersion));
            Assert.That(key, Is.EqualTo(k.Public));
            Assert.That(NetHandshake.TryReadServerHello(hello, out _), Is.False, "a client's hello is not an answer");
            Assert.That(NetHandshake.TryReadServerHello(NetHandshake.ServerHello(k.Public), out byte[] back), Is.True);
            Assert.That(back, Is.EqualTo(k.Public));

            byte[] old = NetCodec.Encode(new HelloMessage { ProtocolVersion = 4, GameVersion = "0.1.0", PlayerName = "Old" });
            Assert.That(NetHandshake.TryReadClientHello(old, out int oldProtocol, out _), Is.False);
            Assert.That(oldProtocol, Is.EqualTo(4));
            Assert.That(NetHandshake.TryReadClientHello(NetCodec.Encode(new SignalMessage(NetMessageKind.Probe)), out int none, out _), Is.False);
            Assert.That(none, Is.EqualTo(-1));

            string fp = NetHandshake.Fingerprint(k.Public);
            Assert.That(fp, Does.Match("^[0-9A-F]{4} [0-9A-F]{4} [0-9A-F]{4}$"));
            Assert.That(NetHandshake.Fingerprint(NetKeyExchange.NewKey().Public), Is.Not.EqualTo(fp));
        }

        [Test]
        public void ProofsAreBoundToTheirConnection()
        {
            byte[] salt = new byte[Spake2.SaltBytes];
            byte[] one = Enumerable.Repeat((byte)1, 32).ToArray();
            byte[] two = Enumerable.Repeat((byte)2, 32).ToArray();
            var a = new Spake2.Exchange(LockstepSession.JoinerSecret("pw", salt));
            var b = new Spake2.Exchange(LockstepSession.CoordinatorSecret("pw", salt));
            Assert.That(a.TryFinish(b.Share, LockstepSession.PasswordAad(one), out Spake2.Keys k1), Is.True);
            Assert.That(a.TryFinish(b.Share, LockstepSession.PasswordAad(two), out Spake2.Keys k2), Is.True);
            Assert.That(a.TryFinish(b.Share, LockstepSession.AdminAad(one), out Spake2.Keys k3), Is.True);
            Assert.That(k1.ConfirmA, Is.Not.EqualTo(k2.ConfirmA), "SPAKE2's confirmations are bound to the connection (#1164)");
            Assert.That(k1.ConfirmA, Is.Not.EqualTo(k3.ConfirmA), "and to what the secret is for");
            Assert.That(k1.ConfirmB, Is.Not.EqualTo(k1.ConfirmA), "the host's confirmation is not the joiner's");

            // A mesh joiner's PeerHello too (#1090).
            byte[] link = LockstepSession.LinkProof(new byte[] { 9, 9 }, 3);
            Assert.That(LockstepSession.BoundLinkProof(link, one), Is.Not.EqualTo(LockstepSession.BoundLinkProof(link, two)));
            Assert.That(LockstepSession.BoundLinkProof(link, one), Is.Not.EqualTo(link), "never the link proof itself");
            Assert.That(LockstepSession.BoundLinkProof(link, one), Is.EqualTo(LockstepSession.BoundLinkProof(link, (byte[])one.Clone())), "both ends work out the same");
        }

        // ---------------------------------------------------------------- frames on the wire

        [Test]
        public void TcpFramesTravelEncrypted()
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            using (var relay = new Relay(listener.Port))
            {
                INetConnection client = new TcpNetDialer().Dial("127.0.0.1:" + relay.Port);
                INetConnection server = WaitAccept(listener);
                byte[] secret = Encoding.UTF8.GetBytes("a private word for player three only");
                client.Send(secret);
                Assert.That(WaitReceive(server), Is.EqualTo(secret));
                server.Send(secret);
                Assert.That(WaitReceive(client), Is.EqualTo(secret));
                Assert.That(Encoding.UTF8.GetString(relay.SeenUp()).Contains("player three"), Is.False, "nothing in the clear on the way up");
                Assert.That(Encoding.UTF8.GetString(relay.SeenDown()).Contains("player three"), Is.False, "nor on the way down");

                // Both ends agree on the binding and on the listener's key.
                var c = (ISecureNetConnection)client;
                var s = (ISecureNetConnection)server;
                Assert.That(c.ChannelBinding, Is.EqualTo(s.ChannelBinding));
                Assert.That(c.RemoteKeyFingerprint, Is.EqualTo(listener.KeyFingerprint));
                client.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void AFrameAlteredOnTheWireIsRefused()
        {
            // Frame 0 is the key share, 1 the first payload, 2 the second: flip a bit of the second.
            WireAttack((i, f) =>
            {
                if (i == 2)
                {
                    f[3] ^= 0x20;
                }

                return new[] { f };
            });
        }

        [Test]
        public void AReplayedFrameIsRefused()
        {
            // The first payload, sent again where the second was: a valid frame, but not the next one.
            byte[] kept = null;
            WireAttack((i, f) =>
            {
                if (i == 1)
                {
                    kept = (byte[])f.Clone();
                }

                return i == 2 ? new[] { kept } : new[] { f };
            });
        }

        void WireAttack(Func<int, byte[], byte[][]> upstream)
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            using (var relay = new Relay(listener.Port) { Upstream = upstream })
            {
                INetConnection client = new TcpNetDialer().Dial("127.0.0.1:" + relay.Port);
                INetConnection server = WaitAccept(listener);
                client.Send(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                Assert.That(WaitReceive(server), Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
                client.Send(new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 });
                NetTransportTests.WaitClosed(server);
                Assert.That(server.State, Is.EqualTo(NetConnectionState.Closed));
                Assert.That(server.CloseReason, Does.Contain("failed its check"));
                Assert.That(server.TryReceive(out _), Is.False, "nothing of it reaches the game");
                client.Dispose();
            }
        }

        // ---------------------------------------------------------------- protocol 4

        [Test]
        public void AProtocol4JoinerIsToldWhy()
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            using (var raw = new TcpClient())
            {
                raw.Connect(IPAddress.Loopback, listener.Port);
                NetworkStream stream = raw.GetStream();
                stream.ReadTimeout = NetTransportTests.HangMs;

                // A game of protocol 4 says Hello in the clear.
                byte[] hello = NetCodec.Encode(new HelloMessage { ProtocolVersion = 4, GameVersion = "0.1.0", PlayerName = "Old" });
                stream.Write(NetFrames.Encode(hello), 0, hello.Length + NetFrames.HeaderBytes);
                byte[] answer = ReadFrame(stream);
                Assert.That(answer, Is.Not.Null);
                Assert.That(NetCodec.TryDecode(answer, out NetMessage m, out string error), Is.True, error);
                var refused = m as RefusedMessage;
                Assert.That(refused, Is.Not.Null, "a Refused it can read");
                Assert.That(refused.Reason, Is.EqualTo(NetRefusal.ProtocolMismatch));
                Assert.That(refused.Text, Does.Contain("protocol 4, not " + NetCodec.ProtocolVersion));
                Assert.That(ReadFrame(stream), Is.Null, "then the connection closes");
            }
        }

        [Test]
        public void AJoinerReachingAProtocol4GameIsToldWhy()
        {
            var old = new TcpListener(IPAddress.Loopback, 0);
            old.Start();
            int port = ((IPEndPoint)old.LocalEndpoint).Port;
            byte[] first = null;
            var host = new Thread(() =>
            {
                try
                {
                    using (TcpClient c = old.AcceptTcpClient())
                    {
                        NetworkStream stream = c.GetStream();
                        stream.ReadTimeout = NetTransportTests.HangMs;
                        first = ReadFrame(stream);

                        // What a game of protocol 4 answers a Hello of another version.
                        byte[] refused = NetCodec.Encode(new RefusedMessage { Reason = NetRefusal.ProtocolMismatch, Text = "protocol " + NetCodec.ProtocolVersion + ", not 4" });
                        stream.Write(NetFrames.Encode(refused), 0, refused.Length + NetFrames.HeaderBytes);

                        // Open until the joiner has read it and leaves: closing on what it still sends could reset the connection first.
                        while (ReadFrame(stream) != null)
                        {
                        }
                    }
                }
                catch (Exception)
                {
                    // The test fails on what the joiner saw.
                }
            }) { IsBackground = true };
            host.Start();

            try
            {
                LockstepSession s = LockstepSession.Join("127.0.0.1:" + port, Me("New", ""), new TcpNetDialer());
                var watch = Stopwatch.StartNew();
                while (s.Phase != SessionPhase.Ended && watch.ElapsedMilliseconds < NetTransportTests.HangMs)
                {
                    s.Poll();
                    Thread.Sleep(5);
                }

                Assert.That(s.Phase, Is.EqualTo(SessionPhase.Ended));
                Assert.That(s.EndReason, Is.EqualTo(SessionEndReason.Refused));
                Assert.That(s.EndText, Does.Contain("ProtocolMismatch"));

                // The key share reads, to protocol 4, as a Hello of protocol 5.
                Assert.That(first, Is.Not.Null);
                Assert.That(first[0], Is.EqualTo((byte)NetMessageKind.Hello));
                Assert.That(BitConverter.ToUInt32(first, 1), Is.EqualTo(HelloMessage.Magic));
                Assert.That(first[5] | first[6] << 8, Is.EqualTo(NetCodec.ProtocolVersion));
                s.Dispose();
            }
            finally
            {
                old.Stop();
            }
        }

        // ---------------------------------------------------------------- the accept loop (#1027)

        [Test]
        public void AConnectionThatFailsAsItIsTakenDoesNotEndAccepting()
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            {
                int seen = 0;
                listener.BeforeAccepting = s =>
                {
                    if (Interlocked.Increment(ref seen) == 1)
                    {
                        throw new SocketException((int)SocketError.ConnectionReset);
                    }
                };

                INetConnection lost = new TcpNetDialer().Dial("127.0.0.1:" + listener.Port);
                NetTransportTests.WaitClosed(lost);
                Assert.That(lost.State, Is.EqualTo(NetConnectionState.Closed), "the first is dropped");

                INetConnection next = new TcpNetDialer().Dial("127.0.0.1:" + listener.Port);
                INetConnection server = WaitAccept(listener);
                next.Send(new byte[] { 42 });
                Assert.That(WaitReceive(server), Is.EqualTo(new byte[] { 42 }), "the next is accepted and works");
                Assert.That(listener.AcceptErrors, Is.EqualTo(1));
                next.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void AResetConnectionDoesNotEndAccepting()
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            {
                for (int i = 0; i < 3; i++)
                {
                    using (var raw = new TcpClient())
                    {
                        raw.LingerState = new LingerOption(true, 0); // closing sends a reset
                        raw.Connect(IPAddress.Loopback, listener.Port);
                    }
                }

                INetConnection client = new TcpNetDialer().Dial("127.0.0.1:" + listener.Port);
                var accepted = new List<INetConnection>();
                NetTransportTests.Wait(() =>
                {
                    while (listener.TryAccept(out INetConnection c))
                    {
                        accepted.Add(c);
                    }

                    return accepted.Any(c => c is TcpNetConnection t && t.Secure);
                });
                Assert.That(accepted.Any(c => c is TcpNetConnection t && t.Secure), Is.True, "a real joiner still gets in after resets");
                client.Dispose();
                foreach (INetConnection c in accepted)
                {
                    c.Dispose();
                }
            }
        }

        // ---------------------------------------------------------------- sessions

        static LocalIdentity Me(string name, string password) => new LocalIdentity { PlayerName = name, GameVersion = "0.1.0", ModSetDigest = new byte[] { 7, 7 }, Password = password };

        [TestCase(SessionKind.Mesh)]
        [TestCase(SessionKind.Star)]
        [Category(TestCategories.Slow)]
        public void APasswordGameLinksOverTcpAndEveryoneSeesTheSameGameKey(SessionKind kind)
        {
            // A long timeout: a busy machine may stall for seconds, and a run that passes never waits for it (#1040, #1526).
            var settings = new SessionSettings { Kind = kind, TimeoutMs = 20_000, HeartbeatMs = 200 };
            var listeners = new List<TcpNetListener>();
            TcpNetListener NewListener()
            {
                var l = new TcpNetListener(0, IPAddress.Loopback);
                listeners.Add(l);
                return l;
            }

            var sessions = new List<LockstepSession>();
            try
            {
                TcpNetListener hostListener = NewListener();
                LockstepSession host = LockstepSession.Create(settings, Me("Host", "open sesame"), hostListener);
                sessions.Add(host);
                string address = "127.0.0.1:" + hostListener.Port;
                LockstepSession one = LockstepSession.Join(address, Me("One", "open sesame"), new TcpNetDialer(), kind == SessionKind.Mesh ? NewListener() : null);
                LockstepSession two = LockstepSession.Join(address, Me("Two", "open sesame"), new TcpNetDialer(), kind == SessionKind.Mesh ? NewListener() : null);
                sessions.Add(one);
                sessions.Add(two);
                RunUntil(sessions, () => one.Phase == SessionPhase.Active && two.Phase == SessionPhase.Active);
                Assert.That(one.Phase, Is.EqualTo(SessionPhase.Active), one.EndText);
                Assert.That(two.Phase, Is.EqualTo(SessionPhase.Active), two.EndText);

                Assert.That(host.GameKeyFingerprint, Is.EqualTo(hostListener.KeyFingerprint));
                Assert.That(host.GameKeyFingerprint, Is.Not.Empty);
                Assert.That(one.GameKeyFingerprint, Is.EqualTo(host.GameKeyFingerprint), "the joiner reached the host's key");
                Assert.That(two.GameKeyFingerprint, Is.EqualTo(host.GameKeyFingerprint));
            }
            finally
            {
                foreach (LockstepSession s in sessions)
                {
                    s.Dispose();
                }

                foreach (TcpNetListener l in listeners)
                {
                    l.Dispose();
                }
            }
        }

        [Test]
        public void SomeoneInBetweenCannotPassThePasswordProofOn()
        {
            // A relay that ends both encrypted links and passes every message on, as a
            // machine between the players would: it reads them, but the joiner's proof
            // was made for the joiner's link, and the game refuses it on the relay's.
            var settings = new SessionSettings { Kind = SessionKind.Star, TimeoutMs = 20_000, HeartbeatMs = 200 };
            using (var hostListener = new TcpNetListener(0, IPAddress.Loopback))
            using (var middle = new TcpNetListener(0, IPAddress.Loopback))
            {
                LockstepSession host = LockstepSession.Create(settings, Me("Host", "open sesame"), hostListener);
                LockstepSession joiner = LockstepSession.Join("127.0.0.1:" + middle.Port, Me("One", "open sesame"), new TcpNetDialer());
                INetConnection fromJoiner = null;
                INetConnection toHost = null;
                var watch = Stopwatch.StartNew();
                while (joiner.Phase != SessionPhase.Ended && joiner.Phase != SessionPhase.Active && watch.ElapsedMilliseconds < NetTransportTests.HangMs)
                {
                    host.Poll();
                    joiner.Poll();
                    if (fromJoiner == null && middle.TryAccept(out fromJoiner))
                    {
                        toHost = new TcpNetDialer().Dial("127.0.0.1:" + hostListener.Port);
                    }

                    while (fromJoiner != null && fromJoiner.TryReceive(out byte[] up))
                    {
                        toHost.Send(up);
                    }

                    while (toHost != null && toHost.TryReceive(out byte[] down))
                    {
                        fromJoiner.Send(down);
                    }

                    Thread.Sleep(5);
                }

                Assert.That(joiner.Phase, Is.EqualTo(SessionPhase.Ended));
                Assert.That(joiner.EndText, Does.Contain("WrongPassword"), "the game refused the passed-on proof");
                Assert.That(((ISecureNetConnection)toHost).RemoteKeyFingerprint, Is.EqualTo(hostListener.KeyFingerprint));
                Assert.That(middle.KeyFingerprint, Is.Not.EqualTo(hostListener.KeyFingerprint), "and the joiner would have seen another game key");
                fromJoiner?.Dispose();
                toHost?.Dispose();
                host.Dispose();
                joiner.Dispose();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AGameThatCannotProveThePasswordIsLeft(bool proves)
        {
            // A stand-in coordinator over TCP: it asks for the password, then welcomes
            // the joiner with its own proof, right or missing.
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            {
                LockstepSession joiner = LockstepSession.Join("127.0.0.1:" + listener.Port, Me("One", "open sesame"), new TcpNetDialer());
                INetConnection c = null;
                byte[] salt = Enumerable.Range(1, Spake2.SaltBytes).Select(i => (byte)i).ToArray();
                var exchange = new Spake2.Exchange(LockstepSession.CoordinatorSecret("open sesame", salt));
                bool challenged = false;
                bool welcomed = false;
                var watch = Stopwatch.StartNew();
                while (joiner.Phase == SessionPhase.Joining && watch.ElapsedMilliseconds < NetTransportTests.HangMs)
                {
                    joiner.Poll();
                    if (c == null)
                    {
                        listener.TryAccept(out c);
                    }

                    while (c != null && c.TryReceive(out byte[] payload))
                    {
                        NetMessage m = NetCodec.Decode(payload);
                        if (m is HelloMessage && !challenged)
                        {
                            challenged = true;
                            c.Send(NetCodec.Encode(new ChallengeMessage { Salt = salt, PasswordShare = exchange.Share }));
                        }
                        else if (m is ProofMessage proof && !welcomed)
                        {
                            welcomed = true;
                            byte[] binding = ((ISecureNetConnection)c).ChannelBinding;
                            Assert.That(exchange.TryFinish(proof.PasswordShare, LockstepSession.PasswordAad(binding), out Spake2.Keys keys), Is.True);
                            Assert.That(proof.PasswordConfirm, Is.EqualTo(keys.ConfirmA), "the joiner's confirmation is bound to this connection");
                            c.Send(NetCodec.Encode(new WelcomeMessage
                            {
                                Player = 1,
                                Token = new byte[16],
                                Settings = new SessionSettings { Kind = SessionKind.Star },
                                Coordinator = 0,
                                HostProof = proves ? keys.ConfirmB : Array.Empty<byte>(),
                            }));
                        }
                    }

                    Thread.Sleep(5);
                }

                if (proves)
                {
                    Assert.That(joiner.Phase, Is.EqualTo(SessionPhase.AwaitingSnapshot), joiner.EndText);
                    Assert.That(joiner.GameKeyFingerprint, Is.EqualTo(listener.KeyFingerprint));
                }
                else
                {
                    Assert.That(joiner.Phase, Is.EqualTo(SessionPhase.Ended));
                    Assert.That(joiner.EndText, Does.Contain("did not prove"));
                }

                joiner.Dispose();
                c?.Dispose();
            }
        }

        static void RunUntil(List<LockstepSession> sessions, Func<bool> done)
        {
            var watch = Stopwatch.StartNew();
            while (!done() && watch.ElapsedMilliseconds < NetTransportTests.HangMs)
            {
                foreach (LockstepSession s in sessions)
                {
                    if (s.Phase == SessionPhase.Ended)
                    {
                        continue;
                    }

                    s.Poll();
                    foreach (int p in s.SnapshotRequests.ToArray())
                    {
                        s.SendSnapshot(p, new byte[] { 1, 2, 3 });
                    }

                    s.TryTakeSnapshot(out _, out _);

                    // Like the game (MultiplayerRuntime): a machine behind the others runs extra
                    // ticks to catch up. Without them a joiner catching up runs only as fast as
                    // the game moves on, may never come within the delay, and never says Ready.
                    int behind = s.TurnsAhead() - (s.Settings.InputDelayTurns + 1);
                    int extra = behind <= 0 ? 0 : Math.Min(behind * s.Settings.TicksPerTurn, s.Phase == SessionPhase.CatchingUp ? 240 : 30);
                    for (int i = 0; i < 3 + extra && s.TryRunTick(out _, out _); i++)
                    {
                    }
                }

                Thread.Sleep(5);
            }
        }

        // ---------------------------------------------------------------- helpers

        static INetConnection WaitAccept(INetListener l)
        {
            INetConnection c = null;
            NetTransportTests.Wait(() => l.TryAccept(out c));
            Assert.That(c, Is.Not.Null, "accepted");
            return c;
        }

        static byte[] WaitReceive(INetConnection c)
        {
            byte[] f = null;
            NetTransportTests.Wait(() => c.TryReceive(out f));
            Assert.That(f, Is.Not.Null, "received");
            return f;
        }

        /// <summary>The next frame that is not a keepalive; null when the stream ends.</summary>
        static byte[] ReadFrame(Stream stream)
        {
            while (true)
            {
                var header = new byte[NetFrames.HeaderBytes];
                if (!ReadExactly(stream, header))
                {
                    return null;
                }

                int n = BitConverter.ToInt32(header, 0);
                if (n == 0)
                {
                    continue;
                }

                var body = new byte[n];
                return ReadExactly(stream, body) ? body : null;
            }
        }

        static bool ReadExactly(Stream stream, byte[] into)
        {
            int at = 0;
            try
            {
                while (at < into.Length)
                {
                    int n = stream.Read(into, at, into.Length - at);
                    if (n <= 0)
                    {
                        return false;
                    }

                    at += n;
                }
            }
            catch (IOException)
            {
                return false;
            }

            return true;
        }

        static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));

        static byte[] Bytes(string hex) => NetKeyExchange.HexBytes(hex);

        /// <summary>
        /// A machine on the path between a dialler and a listener: it passes
        /// the byte stream on, frame by frame upwards (where <see cref="Upstream"/>
        /// may alter, drop or repeat frames; keepalives are not counted), and
        /// keeps everything it saw.
        /// </summary>
        sealed class Relay : IDisposable
        {
            readonly TcpListener m_Listener;
            readonly MemoryStream m_Up = new MemoryStream();
            readonly MemoryStream m_Down = new MemoryStream();
            readonly List<TcpClient> m_Clients = new List<TcpClient>();

            public Func<int, byte[], byte[][]> Upstream = (i, f) => new[] { f };

            public Relay(int targetPort)
            {
                m_Listener = new TcpListener(IPAddress.Loopback, 0);
                m_Listener.Start();
                Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
                new Thread(() =>
                {
                    try
                    {
                        TcpClient from = m_Listener.AcceptTcpClient();
                        var to = new TcpClient();
                        to.Connect(IPAddress.Loopback, targetPort);
                        lock (m_Clients)
                        {
                            m_Clients.Add(from);
                            m_Clients.Add(to);
                        }

                        new Thread(() => PumpFrames(from.GetStream(), to.GetStream())) { IsBackground = true }.Start();
                        PumpBytes(to.GetStream(), from.GetStream());
                    }
                    catch (Exception)
                    {
                        // Closed.
                    }
                }) { IsBackground = true }.Start();
            }

            public int Port { get; }

            public byte[] SeenUp()
            {
                lock (m_Up)
                {
                    return m_Up.ToArray();
                }
            }

            public byte[] SeenDown()
            {
                lock (m_Down)
                {
                    return m_Down.ToArray();
                }
            }

            void PumpFrames(Stream from, Stream to)
            {
                try
                {
                    int index = 0;
                    var header = new byte[NetFrames.HeaderBytes];
                    while (ReadExactly(from, header))
                    {
                        int n = BitConverter.ToInt32(header, 0);
                        if (n == 0)
                        {
                            to.Write(header, 0, header.Length);
                            continue;
                        }

                        var body = new byte[n];
                        if (!ReadExactly(from, body))
                        {
                            return;
                        }

                        foreach (byte[] f in Upstream(index++, body))
                        {
                            byte[] frame = NetFrames.Encode(f, int.MaxValue);
                            lock (m_Up)
                            {
                                m_Up.Write(frame, 0, frame.Length);
                            }

                            to.Write(frame, 0, frame.Length);
                        }
                    }
                }
                catch (Exception)
                {
                    // Closed.
                }
            }

            void PumpBytes(Stream from, Stream to)
            {
                var buffer = new byte[64 * 1024];
                try
                {
                    int n;
                    while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        lock (m_Down)
                        {
                            m_Down.Write(buffer, 0, n);
                        }

                        to.Write(buffer, 0, n);
                    }
                }
                catch (Exception)
                {
                    // Closed.
                }
            }

            public void Dispose()
            {
                m_Listener.Stop();
                lock (m_Clients)
                {
                    foreach (TcpClient c in m_Clients)
                    {
                        c.Dispose();
                    }
                }
            }
        }
    }
}
