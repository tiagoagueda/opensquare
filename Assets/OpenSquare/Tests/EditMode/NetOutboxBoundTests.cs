using System.Net;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>The bound on what waits to be sent to a peer (#1079). Plain C#, over loopback TCP.</summary>
    public class NetOutboxBoundTests
    {
        [Test]
        public void APeerThatDoesNotReadIsDroppedWithAReason()
        {
            // The listener's side stops reading almost at once (an inbox of one byte), so what we send backs up.
            using (var listener = new TcpNetListener(0, IPAddress.Loopback, NetFrames.DefaultMaxFrameBytes, 1))
            {
                INetConnection client = new TcpNetDialer().Dial("127.0.0.1:" + listener.Port);
                INetConnection server = null;
                NetTransportTests.Wait(() => listener.TryAccept(out server));
                Assert.That(server, Is.Not.Null);
                var bounded = (IBoundedNetConnection)client;
                bounded.MaxOutboxBytes = 3 * 1024 * 1024;
                NetTransportTests.Wait(() => client.State == NetConnectionState.Open);

                var frame = new byte[512 * 1024];
                for (int i = 0; i < 400 && client.State != NetConnectionState.Closed; i++)
                {
                    client.Send(frame);
                }

                Assert.That(client.State, Is.EqualTo(NetConnectionState.Closed), "dropped, not queued without end");
                Assert.That(client.CloseReason, Is.EqualTo(TcpNetConnection.TooFarBehindReason));
                Assert.That(bounded.OutboxBytes, Is.LessThan(100L * 1024 * 1024));
                client.Dispose();
                server.Dispose();
            }
        }

        [Test]
        public void AReadingPeerNeverHitsTheBound()
        {
            using (var listener = new TcpNetListener(0, IPAddress.Loopback))
            {
                INetConnection client = new TcpNetDialer().Dial("127.0.0.1:" + listener.Port);
                INetConnection server = null;
                NetTransportTests.Wait(() => listener.TryAccept(out server));
                var bounded = (IBoundedNetConnection)client;
                bounded.MaxOutboxBytes = 4 * 1024 * 1024;
                NetTransportTests.Wait(() => client.State == NetConnectionState.Open);
                int got = 0;
                var frame = new byte[256 * 1024];
                for (int i = 0; i < 40; i++)
                {
                    client.Send(frame);
                    NetTransportTests.Wait(() => bounded.OutboxBytes < 1024 * 1024);
                    while (server.TryReceive(out _))
                    {
                        got++;
                    }
                }

                NetTransportTests.Wait(() =>
                {
                    while (server.TryReceive(out _))
                    {
                        got++;
                    }

                    return got >= 40;
                });
                Assert.That(client.State, Is.EqualTo(NetConnectionState.Open));
                Assert.That(got, Is.EqualTo(40));
                client.Dispose();
                server.Dispose();
            }
        }
    }
}
