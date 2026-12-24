using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// Warnings of the network threads, which have no log of their own: the
    /// game passes them on to its log. Raised on those threads.
    /// </summary>
    public static class NetLog
    {
        public static event Action<string> Warning;

        internal static void Warn(string text)
        {
            try
            {
                Warning?.Invoke(text);
            }
            catch (Exception)
            {
                // A logger that throws must not end a network thread.
            }
        }
    }

    /// <summary>
    /// A framed, encrypted connection over TCP (protocol 5, #1069 F27). A
    /// reader thread cuts the stream into frames, does the key exchange
    /// (<see cref="NetHandshake"/>), then opens every frame
    /// (<see cref="NetCipher"/>) and queues it; a writer thread seals and
    /// sends what <see cref="Send"/> queued, once the keys are there. The
    /// game polls <see cref="TryReceive"/> from its main thread and sees
    /// plain frames. A bad frame, or one that fails its check, closes the
    /// connection with a reason.
    /// </summary>
    public sealed class TcpNetConnection : INetConnection, ISecureNetConnection, IBoundedNetConnection
    {
        const int ConnectTimeoutMs = 10_000;
        const int SendTimeoutMs = 10_000;
        const int LingerMs = 2_000;

        /// <summary>How long the key exchange may take from when the connection opened.</summary>
        public const int HandshakeTimeoutMs = 10_000;

        /// <summary>After this long with nothing to send, the writer sends a keepalive.</summary>
        public const int KeepaliveMs = 1_000;

        /// <summary>
        /// What may wait in the inbox for the game to read, in bytes (each
        /// frame counted at least <see cref="FrameOverheadBytes"/>), before the
        /// reader stops reading the socket until the game catches up (#502):
        /// the sender then waits, as TCP makes it.
        /// </summary>
        public const int DefaultMaxInboxBytes = 64 * 1024 * 1024;
        const int FrameOverheadBytes = 64;

        /// <summary>
        /// What may wait in the outbox for the writer, in bytes, before the
        /// peer is dropped as too far behind (#1079): a slow or stalled peer
        /// would otherwise make the queue grow without end. Raised by a save's
        /// size while a save is sent to it (<see cref="IBoundedNetConnection"/>).
        /// </summary>
        /// <summary>The close reason of a peer that fell too far behind (#1079).</summary>
        public const string TooFarBehindReason = "too far behind: this machine's messages to it piled up, so it was dropped";

        public const long DefaultMaxOutboxBytes = 64L * 1024 * 1024;

        readonly int m_MaxFrameBytes;
        readonly long m_MaxInboxBytes;
        readonly ConcurrentQueue<byte[]> m_Inbox = new ConcurrentQueue<byte[]>();
        readonly ManualResetEventSlim m_InboxRoom = new ManualResetEventSlim(true);
        long m_InboxBytes;
        long m_OutboxBytes;
        long m_MaxOutboxBytes = DefaultMaxOutboxBytes;
        readonly BlockingCollection<byte[]> m_Outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        readonly ManualResetEventSlim m_ReaderDone = new ManualResetEventSlim(false);
        readonly object m_Lock = new object();

        /// <summary>Tests: set as <see cref="State"/> becomes Closed, so that they wait for the close itself and not for a length of time (#1526).</summary>
        internal readonly ManualResetEventSlim ClosedEvent = new ManualResetEventSlim(false);

        Socket m_Socket;
        volatile NetConnectionState m_State;
        volatile string m_CloseReason;
        volatile bool m_Closing;
        string m_RemoteHost;
        long m_Activity;

        // The key exchange. The dialler: its key and first frame. The listener's side: its key and answer.
        readonly bool m_Dialled;
        NetKeyExchange.KeyPair m_Key;
        byte[] m_ClientHello;
        readonly byte[] m_ServerHello;

        // Set by the reader when the exchange is done (or refused); the writer waits for it.
        readonly ManualResetEventSlim m_KeysReady = new ManualResetEventSlim(false);
        volatile NetCipher m_SendCipher;
        NetCipher m_ReceiveCipher; // the reader's alone
        volatile byte[] m_Reply;
        volatile bool m_ReplyEndsIt;
        volatile byte[] m_Binding;
        volatile string m_RemoteFingerprint = "";

        TcpNetConnection(int maxFrameBytes, long maxInboxBytes, bool dialled, NetKeyExchange.KeyPair key, byte[] serverHello)
        {
            m_MaxFrameBytes = maxFrameBytes;
            m_MaxInboxBytes = Math.Max(1, maxInboxBytes);
            m_Dialled = dialled;
            m_Key = key;
            m_ServerHello = serverHello;
        }

        /// <summary>Bytes waiting in the inbox (frame overheads included).</summary>
        public long InboxBytes => Interlocked.Read(ref m_InboxBytes);

        static long Cost(byte[] frame) => frame.Length + FrameOverheadBytes;

        public long OutboxBytes => Interlocked.Read(ref m_OutboxBytes);

        public long MaxOutboxBytes
        {
            get => Interlocked.Read(ref m_MaxOutboxBytes);
            set => Interlocked.Exchange(ref m_MaxOutboxBytes, Math.Max(1, value));
        }

        public NetConnectionState State => m_State;
        public string RemoteHost => m_RemoteHost;
        public string CloseReason => m_CloseReason;
        public long Activity => Interlocked.Read(ref m_Activity);
        public bool FromLocalNetwork => NetAddress.IsLocalNetwork(m_RemoteHost);

        /// <summary>The keys are agreed: every frame from now on is sealed.</summary>
        public bool Secure => m_Binding != null;

        public byte[] ChannelBinding => (byte[])m_Binding?.Clone();

        public string RemoteKeyFingerprint => m_RemoteFingerprint;

        internal static TcpNetConnection Accepted(Socket socket, int maxFrameBytes, long maxInboxBytes, NetKeyExchange.KeyPair hostKey, byte[] serverHello)
        {
            var c = new TcpNetConnection(maxFrameBytes, maxInboxBytes, false, hostKey, serverHello) { m_Socket = socket, m_State = NetConnectionState.Open };
            string remote;
            try
            {
                remote = (socket.RemoteEndPoint as IPEndPoint)?.Address.ToString();
            }
            catch (Exception)
            {
                remote = null; // reset before we looked (#1027)
            }

            c.m_RemoteHost = remote ?? "?";
            Configure(socket);
            c.StartThreads();
            return c;
        }

        /// <summary>Dials <paramref name="host"/>:<paramref name="port"/> in the background; frames sent meanwhile wait.</summary>
        public static TcpNetConnection Connect(string host, int port, int maxFrameBytes = NetFrames.DefaultMaxFrameBytes)
        {
            var c = new TcpNetConnection(maxFrameBytes, DefaultMaxInboxBytes, true, null, null) { m_State = NetConnectionState.Connecting, m_RemoteHost = host };
            var t = new Thread(() => c.ConnectThread(host, port)) { IsBackground = true, Name = "os-net-connect" };
            t.Start();
            return c;
        }

        void ConnectThread(string host, int port)
        {
            try
            {
                // This side's key for this one connection, made here, off the main thread.
                m_Key = NetKeyExchange.NewKey();
                m_ClientHello = NetHandshake.ClientHello(m_Key.Public);

                IPAddress[] addresses = IPAddress.TryParse(host, out IPAddress literal) ? new[] { literal } : Dns.GetHostAddresses(host);
                foreach (IPAddress address in addresses)
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        var task = socket.ConnectAsync(new IPEndPoint(address, port));
                        if (task.Wait(ConnectTimeoutMs) && socket.Connected)
                        {
                            lock (m_Lock)
                            {
                                if (m_State == NetConnectionState.Closed)
                                {
                                    socket.Dispose();
                                    return;
                                }

                                m_Socket = socket;
                                m_RemoteHost = address.ToString();
                                Configure(socket);
                                m_State = NetConnectionState.Open;
                            }

                            StartThreads();
                            return;
                        }
                    }
                    catch (Exception)
                    {
                        // Try the next address.
                    }

                    socket.Dispose();
                }

                Fail($"could not connect to {NetAddress.Join(host, port)}");
            }
            catch (Exception e)
            {
                Fail($"could not connect to {NetAddress.Join(host, port)}: {e.Message}");
            }
        }

        static void Configure(Socket socket)
        {
            socket.NoDelay = true;
            socket.SendTimeout = SendTimeoutMs;
        }

        void StartThreads()
        {
            new Thread(ReadLoop) { IsBackground = true, Name = "os-net-read" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "os-net-write" }.Start();
        }

        void ReadLoop()
        {
            var buffer = new byte[64 * 1024];

            // Before the key exchange only small frames: a stranger cannot make us hold a full one.
            var framer = new NetFrameReader(NetHandshake.MaxFrameBytes);
            string failure = null;
            bool ignoreRest = false;
            try
            {
                while (true)
                {
                    // The game is behind (stalled, or a peer streams big frames): stop
                    // reading until it catches up, so the inbox stays bounded (#502).
                    while (Interlocked.Read(ref m_InboxBytes) >= m_MaxInboxBytes)
                    {
                        if (m_State == NetConnectionState.Closed)
                        {
                            return;
                        }

                        m_InboxRoom.Reset();
                        if (Interlocked.Read(ref m_InboxBytes) < m_MaxInboxBytes)
                        {
                            break;
                        }

                        m_InboxRoom.Wait(250);
                    }

                    Socket socket = m_Socket;
                    if (socket == null)
                    {
                        return;
                    }

                    int n = socket.Receive(buffer);
                    if (n == 0)
                    {
                        Fail("closed by the other side");
                        return;
                    }

                    Interlocked.Increment(ref m_Activity);

                    bool ok = framer.Push(buffer, 0, n, f =>
                    {
                        if (failure != null || ignoreRest)
                        {
                            return;
                        }

                        if (m_ReceiveCipher == null)
                        {
                            failure = OnKeyExchange(f, framer, out ignoreRest);
                            return;
                        }

                        if (!m_ReceiveCipher.TryOpen(f, out byte[] payload))
                        {
                            failure = "a frame failed its check: altered, replayed or out of order on the way";
                            return;
                        }

                        if (payload.Length > 0)
                        {
                            Enqueue(payload);
                        }
                    });

                    if (!ok)
                    {
                        Fail(framer.Error);
                        return;
                    }

                    if (failure != null)
                    {
                        Fail(failure);
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                Fail(m_Closing ? "closed" : "connection lost: " + e.Message);
            }
            finally
            {
                m_ReaderDone.Set();
                m_ReceiveCipher?.Dispose();
            }
        }

        void Enqueue(byte[] payload)
        {
            Interlocked.Add(ref m_InboxBytes, Cost(payload));
            m_Inbox.Enqueue(payload);
        }

        /// <summary>The reader's first frame. Null when the exchange is done (or the other side will be refused plainly); otherwise why the connection ends.</summary>
        string OnKeyExchange(byte[] frame, NetFrameReader framer, out bool ignoreRest)
        {
            ignoreRest = false;
            if (m_Dialled)
            {
                if (NetHandshake.TryReadServerHello(frame, out byte[] theirs) && NetKeyExchange.TryAgree(m_Key, theirs, out byte[] shared))
                {
                    NetChannelKeys keys = NetHandshake.Derive(shared, m_ClientHello, frame);
                    Array.Clear(shared, 0, shared.Length);
                    Secured(keys, framer, NetHandshake.Fingerprint(theirs));
                    return null;
                }

                // A game of another protocol refuses ours plainly, in a frame it and we both read:
                // let the session read why (Refused: ProtocolMismatch), then close.
                if (frame.Length > 0 && (frame[0] == (byte)NetMessageKind.Refused || frame[0] == (byte)NetMessageKind.Leave) && NetCodec.TryDecode(frame, out NetMessage _, out string _))
                {
                    Enqueue(frame);
                    return "refused by the other game: another protocol";
                }

                return "no key exchange: not an OpenSquare game, or not of this version";
            }

            if (NetHandshake.TryReadClientHello(frame, out int protocol, out byte[] key))
            {
                if (!NetKeyExchange.TryAgree(m_Key, key, out byte[] shared))
                {
                    return "a key share this game cannot use";
                }

                NetChannelKeys keys = NetHandshake.Derive(shared, frame, m_ServerHello);
                Array.Clear(shared, 0, shared.Length);
                m_Reply = m_ServerHello;
                Secured(keys, framer, "");
                return null;
            }

            if (protocol >= 0 && protocol != NetCodec.ProtocolVersion)
            {
                // An OpenSquare Hello of another version (protocol 4 sends its Hello in the
                // clear): tell it why, plainly, in a frame it reads, then close.
                lock (m_Lock)
                {
                    m_CloseReason ??= $"refused: protocol {protocol}, not {NetCodec.ProtocolVersion}";
                }

                m_Reply = NetCodec.Encode(new RefusedMessage
                {
                    Reason = NetRefusal.ProtocolMismatch,
                    Text = $"protocol {protocol}, not {NetCodec.ProtocolVersion}: this game is " + (protocol < NetCodec.ProtocolVersion ? "newer; update OpenSquare to join it" : "older"),
                });
                m_ReplyEndsIt = true;
                ignoreRest = true;
                m_KeysReady.Set();
                return null;
            }

            return protocol == NetCodec.ProtocolVersion ? "a key share this game cannot use" : "no key exchange: an older game, or not OpenSquare";
        }

        void Secured(NetChannelKeys keys, NetFrameReader framer, string fingerprint)
        {
            m_ReceiveCipher = keys.ForReceiving(m_Dialled);
            m_SendCipher = keys.ForSending(m_Dialled);
            m_RemoteFingerprint = fingerprint;
            m_Binding = keys.Binding;
            framer.MaxFrameBytes = m_MaxFrameBytes + NetCipher.Overhead;
            m_KeysReady.Set();
        }

        void WriteRaw(byte[] frame)
        {
            int sent = 0;
            while (sent < frame.Length)
            {
                sent += m_Socket.Send(frame, sent, frame.Length - sent, SocketFlags.None);
            }
        }

        void WriteLoop()
        {
            NetCipher cipher = null;
            try
            {
                if (m_Dialled)
                {
                    WriteRaw(NetFrames.Encode(m_ClientHello, NetHandshake.MaxFrameBytes));
                }

                // Nothing the game queued goes out before the keys are there.
                var watch = Stopwatch.StartNew();
                while (!m_KeysReady.Wait(KeepaliveMs))
                {
                    if (m_State == NetConnectionState.Closed)
                    {
                        DisposeSocket();
                        return;
                    }

                    if (watch.ElapsedMilliseconds > HandshakeTimeoutMs)
                    {
                        Fail("no key exchange within " + (HandshakeTimeoutMs / 1000) + " s");
                        return;
                    }

                    WriteRaw(NetFrames.Keepalive);
                }

                byte[] reply = m_Reply;
                if (reply != null)
                {
                    WriteRaw(NetFrames.Encode(reply, NetHandshake.MaxFrameBytes));
                }

                if (m_ReplyEndsIt)
                {
                    m_Socket.Shutdown(SocketShutdown.Send);
                    m_ReaderDone.Wait(LingerMs);
                    Fail("refused: another protocol");
                    return;
                }

                cipher = m_SendCipher;
                if (cipher == null)
                {
                    // Failed or closed before the keys were agreed.
                    DisposeSocket();
                    return;
                }

                // Quiet for a second: a keepalive, so the other side knows this
                // process and the network are alive even while the game is busy.
                while (!m_Outbox.IsCompleted)
                {
                    byte[] frame;
                    try
                    {
                        if (m_Outbox.TryTake(out byte[] payload, KeepaliveMs))
                        {
                            Interlocked.Add(ref m_OutboxBytes, -Cost(payload));
                            frame = NetFrames.Encode(cipher.Seal(payload), m_MaxFrameBytes + NetCipher.Overhead);
                        }
                        else
                        {
                            frame = NetFrames.Keepalive;
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        break; // completed while waiting
                    }

                    WriteRaw(frame);
                }

                // Closing gracefully: everything queued is out. Tell the other
                // side, wait briefly for it to close, then let go.
                m_Socket.Shutdown(SocketShutdown.Send);
                m_ReaderDone.Wait(LingerMs);
                DisposeSocket();
            }
            catch (Exception e)
            {
                Fail(m_Closing ? "closed" : "send failed: " + e.Message);
            }
            finally
            {
                cipher?.Dispose();
            }
        }

        void Fail(string reason)
        {
            lock (m_Lock)
            {
                if (m_CloseReason == null)
                {
                    m_CloseReason = reason;
                }

                m_State = NetConnectionState.Closed;
            }

            ClosedEvent.Set();
            m_Outbox.CompleteAdding();
            DisposeSocket();
            m_ReaderDone.Set();
            m_KeysReady.Set();
        }

        void DisposeSocket()
        {
            Socket s;
            lock (m_Lock)
            {
                s = m_Socket;
                m_Socket = null;
            }

            try
            {
                s?.Dispose();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }

        public void Send(byte[] payload)
        {
            NetFrames.Check(payload, m_MaxFrameBytes);
            if (m_State == NetConnectionState.Closed || m_Closing)
            {
                return;
            }

            try
            {
                // Sealed and framed by the writer thread, in order.
                m_Outbox.Add(payload);
                if (Interlocked.Add(ref m_OutboxBytes, Cost(payload)) > MaxOutboxBytes)
                {
                    Fail(TooFarBehindReason);
                }
            }
            catch (InvalidOperationException)
            {
                // Closed meanwhile.
            }
        }

        public bool TryReceive(out byte[] payload)
        {
            if (!m_Inbox.TryDequeue(out payload))
            {
                return false;
            }

            Interlocked.Add(ref m_InboxBytes, -Cost(payload));
            m_InboxRoom.Set();
            return true;
        }

        public void Close()
        {
            lock (m_Lock)
            {
                if (m_State == NetConnectionState.Closed || m_Closing)
                {
                    return;
                }

                m_Closing = true;
                m_CloseReason = "closed";

                // Still dialling: the connect thread sees this and gives up.
                m_State = NetConnectionState.Closed;
            }

            ClosedEvent.Set();

            // The writer drains the queue, shuts the socket down and disposes it
            // (before the keys are agreed there is nothing it may send: it just lets go).
            m_Outbox.CompleteAdding();
            if (m_Socket == null)
            {
                m_ReaderDone.Set();
            }

            if (m_SendCipher == null)
            {
                m_KeysReady.Set();
            }
        }

        public void Dispose()
        {
            m_Closing = true;
            Fail("closed");
        }
    }

    /// <summary>
    /// Listens for TCP connections on a port, accepting them on a background
    /// thread. One key for its lifetime answers every key exchange; its
    /// <see cref="KeyFingerprint"/> is the game key players compare.
    /// </summary>
    public sealed class TcpNetListener : INetListener, ISecureNetListener
    {
        readonly TcpListener m_Listener;
        readonly ConcurrentQueue<INetConnection> m_Accepted = new ConcurrentQueue<INetConnection>();
        readonly int m_MaxFrameBytes;
        readonly long m_MaxInboxBytes;
        readonly NetKeyExchange.KeyPair m_Key;
        readonly byte[] m_ServerHello;
        volatile bool m_Stopped;
        int m_AcceptErrors;

        /// <summary>Accepted connections the game has not taken yet, at most; more are closed at once (#502: each holds two threads).</summary>
        public const int MaxQueuedConnections = 32;

        /// <summary>After a failed accept, the accept thread waits this long times the failures in a row (at most a second), then goes on (#1027).</summary>
        const int AcceptRetryMs = 50;

        /// <summary>Starts listening; throws a SocketException when the port is taken. Port 0 lets the system choose (see <see cref="Port"/>).</summary>
        public TcpNetListener(int port = NetAddress.DefaultPort, IPAddress address = null, int maxFrameBytes = NetFrames.DefaultMaxFrameBytes, long maxInboxBytes = TcpNetConnection.DefaultMaxInboxBytes)
        {
            m_MaxFrameBytes = maxFrameBytes;
            m_MaxInboxBytes = maxInboxBytes;
            m_Key = NetKeyExchange.NewKey();
            m_ServerHello = NetHandshake.ServerHello(m_Key.Public);
            KeyFingerprint = NetHandshake.Fingerprint(m_Key.Public);
            m_Listener = new TcpListener(address ?? IPAddress.Any, port);
            m_Listener.Start();
            Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            new Thread(AcceptLoop) { IsBackground = true, Name = "os-net-accept" }.Start();
        }

        public int Port { get; }

        public string KeyFingerprint { get; }

        /// <summary>Accepts or connection setups that failed since listening began; the listener went on after each (#1027).</summary>
        public int AcceptErrors => Volatile.Read(ref m_AcceptErrors);

        /// <summary>Tests: runs for each accepted socket before it becomes a connection; an exception it throws counts as a failed setup.</summary>
        internal Action<Socket> BeforeAccepting;

        void AcceptLoop()
        {
            int inARow = 0;
            while (!m_Stopped)
            {
                Socket s;
                try
                {
                    s = m_Listener.AcceptSocket();
                }
                catch (Exception e)
                {
                    if (m_Stopped || e is ObjectDisposedException)
                    {
                        return; // stopped
                    }

                    // A transient error (a connection reset before we took it, no buffers):
                    // never the end of accepting while the game listens (#1027).
                    NoteError("accept failed", e);
                    Thread.Sleep(Math.Min(1000, AcceptRetryMs * ++inARow));
                    continue;
                }

                inARow = 0;
                if (m_Stopped)
                {
                    Discard(s);
                    return;
                }

                if (m_Accepted.Count >= MaxQueuedConnections)
                {
                    Discard(s); // the game is not taking them: no threads for more
                    continue;
                }

                try
                {
                    BeforeAccepting?.Invoke(s);
                    m_Accepted.Enqueue(TcpNetConnection.Accepted(s, m_MaxFrameBytes, m_MaxInboxBytes, m_Key, m_ServerHello));
                }
                catch (Exception e)
                {
                    // That one connection is lost (reset by the other side as we took it); the next is not (#1027).
                    Discard(s);
                    NoteError("a connection could not be set up", e);
                }
            }
        }

        void NoteError(string what, Exception e)
        {
            // Logged once per listener; counted always.
            if (Interlocked.Increment(ref m_AcceptErrors) == 1)
            {
                NetLog.Warn($"Multiplayer listener on port {Port}: {what} ({e.GetType().Name}: {e.Message}); still accepting.");
            }
        }

        static void Discard(Socket s)
        {
            try
            {
                s.Dispose();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }

        public bool TryAccept(out INetConnection connection) => m_Accepted.TryDequeue(out connection);

        public void Dispose()
        {
            m_Stopped = true;
            try
            {
                m_Listener.Stop();
            }
            catch (Exception)
            {
                // Already stopped.
            }

            while (m_Accepted.TryDequeue(out INetConnection c))
            {
                c.Dispose();
            }
        }
    }

    /// <summary>Dials "host:port" over TCP.</summary>
    public sealed class TcpNetDialer : INetDialer
    {
        readonly int m_MaxFrameBytes;

        public TcpNetDialer(int maxFrameBytes = NetFrames.DefaultMaxFrameBytes)
        {
            m_MaxFrameBytes = maxFrameBytes;
        }

        public INetConnection Dial(string address)
        {
            if (!NetAddress.TryParse(address, out string host, out int port))
            {
                var bad = LoopbackConnection.Pair(m_MaxFrameBytes, "?", "?").Item1;
                bad.FailWith("not an address: " + address);
                return bad;
            }

            return TcpNetConnection.Connect(host, port, m_MaxFrameBytes);
        }
    }
}
