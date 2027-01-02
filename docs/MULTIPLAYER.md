# Multiplayer

Every machine runs the same deterministic simulation and applies the same
commands at the same ticks (lockstep, see "Determinism" in
[ARCHITECTURE.md](ARCHITECTURE.md)). Only commands travel, never state,
except the one save a joiner loads. The session code (#371) is pure .NET in
`Assets/OpenSquare/Core/Net/` (namespace `OpenSquare.Core.Net`), tested
in `NetTransportTests` and `LockstepSessionTests`.

## Two kinds of game

The kind is chosen when the game is created (`SessionSettings.Kind`), sent
to every joiner in Welcome, and followed by them. Both run behind one API
(`LockstepSession`), so the game loop, lobby, AI cover, desync and join code
do not care which one runs.

- **Serverless (mesh, the default).** No server of any kind: no dedicated
  server, no relay, no matchmaking, and no machine that decides the order
  of commands. Every peer connects to every other peer and sends its own
  input for every turn to all of them. Choose it for a few friends (up to
  about 8: each peer keeps a connection to each other one, so traffic grows
  with the square of the players), on a LAN or over a VPN.
- **Server game (star, an option).** Clients connect only to the server,
  which orders everyone's commands into turns and sends them out. The server
  is a player's game (hosting while playing) or a dedicated instance with no
  player of its own (to be run headless, e.g. `-osserver <port>`, in the
  game-loop wiring). Choose it when players sit behind routers they cannot
  open (only the server needs a reachable address; clients only connect
  out), for more players than a mesh suits, or for an always-on game.

**Why serverless by default.** Nothing to run, pay for or trust besides the
players' own machines; a game goes on when its creator leaves.

**Addresses.** Players connect to each other directly by `host:port`
(default port **47625**, TCP; `NetAddress.DefaultPort`). That works on a LAN,
with a forwarded port, or over a VPN that gives every machine an address
(NetBird, Tailscale, ZeroTier). There is no NAT hole punching: it needs a
rendezvous server, which a serverless game does not have. In a mesh every
peer must be reachable by every other; in a server game only the server.
Games on the same network find each other by themselves (below).

## Finding games on the local network

The Multiplayer page lists the games hosted on the same network, so nobody
types an address (#449). Code: `Core/Net/LanDiscovery.cs`; tests in
`LanDiscoveryTests`.

- **Announcing.** The machine that hosts a game sends a small UDP datagram
  (`LanAnnouncement`) every 2 seconds (`LanAnnouncer`, never more than once a
  second) to port **47626** (`LanAnnouncement.DefaultPort`, the game's port
  plus one) at the broadcast address 255.255.255.255 and at each IPv4
  interface's own broadcast address (8 at most). It is **on by default for a
  host** (the Host card's "Show the game to players on this network";
  `-osnoannounce` turns it off) and **off for a dedicated server** unless it
  is given `-osannounce`. Only the machine that hosted announces, while it
  hosts (a mesh game whose creator left is no longer announced; its players
  can still be joined by address). A network error never stops the game: it
  just announces nothing.
- **What it says** (at most 256 bytes): `OSLA`, format 1, the kind
  (serverless, with a server, a dedicated server), the game's TCP port, the
  players now and at most, whether the game is in progress and whether it
  has a password (two flag bits, #1079), the game version
  (64 bytes at most) and the host's name (96 bytes at most; strict UTF-8, no
  control characters). The address is never in the bytes: a listener takes
  it from where the datagram came from.
- **Listening.** While the page is shown, `LanBrowser` listens on port 47626
  (shared with other games on the same machine) and lists what it heard:
  name, address, kind, players, in progress, and the version when it is not
  this machine's. Join is disabled for another version or a full game.
  Everything is bounded and untrusted: a datagram that is not exactly an
  announcement is ignored, it reads 64 datagrams per poll at most, keeps 32
  games at most, takes one update per game every 250 ms, forgets a game not
  heard for 7 seconds, and shows names as plain text (no markup). Joining
  from the list is the same as joining by address.
- **Limits.** Broadcasts stay on one network segment: a game on another
  subnet, behind a router, or across a VPN does not show up (most VPNs do
  not carry broadcasts); join those by address. A firewall must let UDP
  47626 in for the list to fill.

## Content before joining

A joiner sees which of the game's packages it lacks before it joins, and can
get them (#587). Code: `Core/Net/SessionPackages.cs`; tests in
`SessionPackagesTests`.

- **What the game tells** (`SessionPackages`, at most 4 096 bytes): `OSPK`,
  format 1, the SHA-256 of the coordinator's whole mod-set digest (the
  handshake's bytes, #377: a joiner whose own digest hashes the same matches
  exactly), how many community packages it runs, and as many of them as fit,
  each its id and the versions that join (`=2.1.0`, a range so a later
  format can loosen it). The game's own `core.*` packages come with the game
  and are not listed. Untrusted: every length and count is bounded, ids and
  ranges are checked, a core id or an id listed twice is refused, a later
  format is not read, and reading never throws.
- **On the local network** the host sends a second datagram beside each
  announcement (`LanPackages`, at most 1 200 bytes): `OSLP`, format 1, the
  game's TCP port, then the list (cut to fit; it says how many more). The
  announcement's own format is unchanged, so an older game ignores the new
  datagram (another magic) and an older host just never sends it. The
  browser keeps it on the game heard from that address and port (`LanGame.Packages`)
  and ignores one for a game it has not heard.
- **At an address**, the join card's "Check its content" opens a connection
  and sends `Probe` (message 25) instead of Hello (`SessionProbe`); any
  machine of the game answers `SessionInfo` (26: a format byte, the game
  version, kind, players now and at most, and the list) and closes the
  connection: the probe joins nothing. An older game does not know the
  message and closes the connection, so the probe ends with no answer after
  at most 4 seconds and joining goes on as before. The protocol version is
  unchanged: Hello and everything after it are as they were.
- **The join screen** compares the list with what is installed and switched
  on (`SessionPackages.Check`): each package not installed, installed at
  another version, or installed but switched off; packages switched on here
  that the game does not run (when its list is whole); and how many it did
  not list. Where a repository or git source this machine knows has a
  version that joins (`GameFlow.CanGetPackage`), it offers "Get", which
  installs it the way the content pre-flight does (`GameFlow.GetPackage`).
  The join's own handshake still compares every file, as before.

## Playing across routers

Decision (#450): **no relay or rendezvous server**. A serverless game stays
serverless, and a server game already needs only the server to be
reachable, so the ways to play from behind a router are these. The
Multiplayer page and the "Could not connect" notice say so in short.

- **Forward a port.** On the router of the machine others connect to, forward
  TCP **47625** (or the port chosen when hosting) to that machine's address on
  the local network, and let the game through the machine's firewall. Others
  then join at the router's public address (`203.0.113.7:47625`). In a
  serverless game every player must be reachable by every other, so each
  needs a forwarded port: a joiner listens on any port by default; give it a
  fixed one to forward with `-oslisten port`. Carrier-grade NAT (some mobile
  and fibre providers) cannot be forwarded: use one of the next two.
- **A VPN that gives every machine an address**, then join at the VPN
  address. Nothing to forward, and a serverless game works as on a LAN:
  - [NetBird](https://netbird.io) (open source, self-hostable): install it on
    every machine, join the same network (`netbird up`), and use the
    `100.x.y.z` address `netbird status` shows.
  - [Tailscale](https://tailscale.com): every player in one tailnet (or the
    host shares their machine), then the machine's `100.x.y.z` address or its
    MagicDNS name.
  - [ZeroTier](https://www.zerotier.com): every player joins the same network
    id; the network's admin authorises them; use the managed address shown
    for the host.
  LAN discovery does not cross these VPNs (they do not carry broadcasts):
  type the address.
- **A dedicated server on a rented machine** (a VPS with a public address):
  a server game, so only the server must be reachable and players only
  connect out, from behind any router. On the VPS: open TCP 47625 in its
  firewall, then run the game headless, for example
  `OpenSquare -batchmode -nographics -osserver 47625 -osnewmap 4000,4000 -ospassword WORD -osadmin SECRET -osroles roles.txt`
  (or `-osload city.ossave`). The new map starts with its road to the outside and
  the grid and water connections, as from the menu; give a seed and a grid after the
  size, or the code of a map copied on the New game page ([COMMANDS.md](COMMANDS.md)). Players join at the VPS's address with the
  password; whoever also gives the admin secret may be its mayor ("Who may
  join"). The game
  needs the same content on the server as on the players' machines ("Same
  content for everyone").

## Who may join

Decision (#1058, #1165): **a picture code the game draws, a password chosen
by the host, or a game open to the local network only.** The Host card's
choice is "Picture code" (the default), "Password" or "This network only".

- **A picture code** (#1165). The host's game draws 6 pictures from a set
  of 256 with the system's cryptographic generator (`SessionCode.Draw`,
  `RandomNumberGenerator`): 48 bits. Since SPAKE2 (#1164) nobody can test a
  guess offline, only one per connection, and the per-address limits count
  those, so 48 bits are far out of reach (until #1164 it was 8 pictures, 64
  bits, against guessing offline). The pictures are Noto Emoji images (Apache
  2.0) the game ships as one atlas (`StreamingAssets/SessionCode/pictures.png`,
  built from `SessionCode`'s table by `Tools/sessioncode/build_pictures.py`),
  the same on every system; each has a short name, translated, shown on
  mouse-over, so a code can be read aloud. The set has no look-alikes, skin
  tones, flags, or pictures that are rude or belong to one culture. The code
  is the game's password: its canonical form (`pictures:` and the six
  indices in hex, `SessionCode.ToPassword`) is what the proofs are keyed
  on, so nothing on the wire changes. The host and every player who joined
  see the pictures on the Multiplayer page, with a button that copies them
  as words. A joiner clicks them in order in "Picture code, to join" (a grid
  of the 256, with a button to take the last back), or pastes the code into
  "Game password, to join" as names (English or the shown language, any
  case and spacing) or emoji (`SessionCode.TryParse`); `-ospassword` takes
  the same. Text that reads as a code counts as that code on the host and
  the joiner alike (`SessionCode.Normalise`). The length and the set's size
  are `SessionCode.Length` and `SessionCode.SetSize`.
- **A password.** The host may give the game a password (the Host card's
  Password, `-ospassword WORD`; at most 128 characters, spaces around it
  dropped). A joiner gives it in "Game password, to join" (or
  `-ospassword`). It never travels, and nothing that does lets anyone test
  a guess at it offline: the two sides run SPAKE2 ("Password-authenticated
  key exchange", #1164). The coordinator answers a Hello with a Challenge
  (the game's salt and its share), the joiner answers with a Proof (its
  share and its confirmation, bound to the connection's binding, so good
  on that one connection only), and the coordinator proves the password
  too, with its own confirmation in Welcome (`HostProof`); a joiner whose
  game cannot ends ("the game did not prove it knows the password"). Without the password the joiner ends
  with `PasswordNeeded`; with a wrong one, `WrongPassword`. The host sees the
  password on the Multiplayer page while it hosts, to pass on; so does every
  player who joined, since in a serverless game anyone may become the
  coordinator, and then asks for it in turn.
- **No password: this network only.** A game without one takes joiners
  only from loopback, private, link-local and shared (100.64.0.0/10, used by
  VPNs like Tailscale and NetBird) addresses (`NetAddress.IsLocalNetwork`);
  anyone else is refused with `NotLocal`. The host must choose that on
  purpose (the Host card's "This network only");
  hosting with neither is refused. From the command line, `-oshost` and
  `-osserver` without `-ospassword` host such a game.
- **A dedicated server's admin secret** (`-osadmin SECRET`, needed with a
  password). A joiner who also gives it (`-osadmin`, proved like the
  password, in a SPAKE2 exchange of its own that the server opens in its
  Challenge only when it has a secret, #1164) is the server's admin (`LockstepSession.IsAdmin`): only an admin
  is seated as head by the server's lobby, first come or by a plan
  ("Lobby"). On a dedicated server without an admin secret (so without a
  password: open to its own network only) anyone may head, as before.
- **Rejoin tokens** (#1049). A returning player proves its token in the
  same Proof. Only the coordinator that admits a player sees its token, and
  it gives a new one at every admission, so a token is good once. Peers keep
  only its SHA-256 (`RejoinCheck`), enough to check a return if they later
  coordinate, useless to make one. Each mesh peer gets from the coordinator
  its own proof of a joiner (`LinkProof`: an HMAC of its number keyed by the
  joiner's token), which the joiner shows in its PeerHello; a peer takes it
  once. From protocol 7 (#1090) the PeerHello carries it bound to that
  connection, like the password proof: an HMAC of the connection's binding
  keyed by the link proof (`LockstepSession.BoundLinkProof`). The joiner
  sends its PeerHello once the link's key exchange is over, and a PeerHello
  heard and passed on over another connection is refused.
- **Password-authenticated key exchange** (protocol 9, #1164). Decision
  (#1164): SPAKE2 (RFC 9382), our own, on the platform's crypto, no new
  library; the admin secret has its own exchange. Before it, whoever a
  joiner dialled saw a proof it could try passwords against offline
  (protocol 6 made each try cost 100,000 hashes, #1079). With SPAKE2 what
  travels is a share masked by the password and a confirmation under a key
  that needs both sides' secret exponents: someone who does not know the
  password, in between or posing as the game, gets one guess per
  connection, which the coordinator counts against the address ("Per
  address") and a joiner sees fail.
  - *Why our own.* The game's profile (.NET Standard 2.1 on Unity's Mono
    and IL2CPP) has no elliptic curves, so no library's SPAKE2, CPace or
    OPAQUE runs on it; BouncyCastle (MIT) has only J-PAKE, which needs one
    more round trip and a 6 MB library, and SRP, which (like OPAQUE) is
    for a server that stores a verifier: in a serverless game every player
    may coordinate and knows the password, so the exchange is balanced.
    `Spake2` (`NetPake.cs`) is the RFC's construction in the prime-order
    subgroup of ffdhe3072, the group of the connection's own key exchange,
    with `BigInteger`, SHA-256, HKDF and HMAC only.
  - *The group*: the squares mod p (order q = (p-1)/2, generator 2,
    cofactor 2), elements as 384 bytes big-endian. M and N are hashed from
    the seeds `OpenSquare SPAKE2 ffdhe3072 M` and `... N` (HKDF-SHA256 to
    400 bytes, mod p, squared), so nobody knows their logarithms.
  - *w*: PBKDF2-HMAC-SHA256 of the cleaned secret's UTF-8 bytes, salted
    with `OpenSquare spake2 9`, a zero byte and the game's salt (16 random
    bytes the coordinator draws once), 100,000 rounds, 32 bytes
    (`Spake2.SecretScalar`; the RFC asks for a slow hash). The coordinator
    works it out once per game; a joiner once per join, about 50 ms each.
  - *The exchange*: the joiner (A) sends pA = g^x·M^w, the coordinator (B)
    pB = g^y·N^w, x and y 384 random bits (as RFC 7919 allows for this
    group); K = ((pB·N^-w)^x)^2 = ((pA·M^-w)^y)^2, the square taking out
    the cofactor. A share outside 2..p-2, or a K of 1, ends the exchange.
  - *Keys*: the transcript, Ke, Ka, KcA, KcB and the confirmations are the
    RFC's (section 4), with identities `OpenSquare joiner` and
    `OpenSquare coordinator` and as associated data `OpenSquare password`
    (or `admin`), a zero byte and the connection's binding. A test checks
    the key schedule against the RFC's own vectors, another pins a whole
    exchange worked out with another implementation.
  - *Cost*: the coordinator's work per joiner is a few short powers, less
    than the 100,000 hashes each Proof cost it before.
- **Per address.** One address gets at most 4 new player numbers a minute
  (`MaxNewPlayersPerAddress`) and may give 5 wrong passwords, admin secrets
  or rejoin tokens a minute (`MaxBadProofsPerAddress`); past either it is
  refused with `TooMany` until the minute is over (#1058, #1059). A group
  behind one public address joining a rented server may hit the 4, so a
  dedicated server may raise it with `-osperaddress N`, 1 to 64
  (`LockstepSession.NewPlayersPerAddress`, #1079). It counts only on the
  server: nothing on the wire changes.
- **Password mark.** A game with a password says so before anyone tries:
  the LAN list shows "password needed" and the probe answer
  (`SessionInfo`, "Content before joining") carries the flag, which the
  Check its content line shows as "This game has a password.".
- **Numbers come back** (#1059). A joiner who goes before it ever played
  (left during the save, never linked) gives its number back; a player who
  played keeps theirs for coming back.
- **Limits.** The password is shared: anyone who has it can join and pass
  it on. A game a joiner dials that is not the one it meant gets one guess
  at the password from it (#1164), nothing to guess with offline. Switches are visible to other users of the same machine (a process list).
  A password cannot start with `-` on the command line.

## Transport

- `INetConnection`, `INetListener`, `INetDialer`: whole frames, pollable from
  the main thread. Sending only queues, receiving only dequeues.
- **Framing**: a 4-byte little-endian length, then the payload; 1 byte to
  1 MiB (`NetFrames.DefaultMaxFrameBytes`). A length of zero is a keepalive
  (never delivered); an oversized length closes the connection with a
  reason; nothing bigger is ever allocated.
- **TCP** (`TcpNetListener`, `TcpNetDialer`, `TcpNetConnection`): one reader
  and one writer thread per connection, an accept thread per listener,
  dialling in the background (10 s). `Close` sends what is queued, shuts the
  socket down and lets go after 2 s at most; `Dispose` closes at once.
  Nagle is off. Port 0 lets the system choose (`Port` says which). The
  writer thread sends a keepalive after a second with nothing to send
  (`KeepaliveMs`); the reader thread counts everything that arrives
  (`Activity`). The inbox holds at most 64 MiB the game has not read
  (`DefaultMaxInboxBytes`, each frame counted at least 64 bytes): past it
  the reader stops reading the socket until the game catches up, and TCP
  makes the sender wait. A listener keeps at most 32 accepted connections
  the game has not taken (`MaxQueuedConnections`) and closes more at once
  (#502). A connection that fails as it is taken (reset by the other side)
  is dropped alone: the accept thread goes on, waits a little after an
  accept error, logs the first one (`NetLog.Warning`) and counts them all
  (`AcceptErrors`); only `Dispose` ends it (#1027). Every TCP connection is
  encrypted ("Encryption").
- **Strangers.** A session takes at most 8 accepted connections that have
  not said who they are (`MaxUnidentifiedLinks`; the rest wait in the
  listener), at most 4 of them from one address (more are closed at once,
  #1053), and closes one that sends no Hello or PeerHello within 5 s
  (`HelloWaitMs`), however alive its keepalives keep it (#502). A link says
  Hello or PeerHello once; a second one closes it. A PeerHello whose proof
  does not match what the coordinator announced is refused at once; one
  naming a player nobody announced waits at most 10 s from when the link
  was accepted (`UnknownPeerWaitMs`), whatever it sends meanwhile.
- **Loopback** (`LoopbackNetwork`): in-memory hosts by name, for tests. A
  link is alive until closed, cut (`Cut(a, b)`, a network split) or its host
  killed (`Kill(host)`, a dead process); a host whose game merely stops
  polling stays alive, as over TCP. Both ends of a loopback connection
  share a channel binding of their own, so proofs bound to a connection are
  checked in tests too.
- **Heartbeats** are session messages: a Ping every `HeartbeatMs` (1 s) on
  every connection, answered by a Pong (round-trip time for the UI).

### Encryption

Decision (#1069, F27): from protocol 5 every TCP connection is encrypted
and authenticated, chat, rejoin tokens, proofs, commands and saves alike.
Nothing in it is home-made: the game's profile (.NET Standard 2.1 on Unity's
Mono and IL2CPP) has no elliptic-curve Diffie-Hellman, X25519, AES-GCM or
ChaCha20-Poly1305, so it uses standard pieces the profile has
(`NetCrypto.cs`):

- **Key exchange**: finite-field Diffie-Hellman in RFC 7919's ffdhe3072
  group (the one TLS 1.3 uses) with the platform's `BigInteger`; 384-bit
  private exponents; a public value outside 2..p-2 is refused.
- **Keys**: HKDF-SHA256 (RFC 5869) over the shared secret, salted with the
  SHA-256 of both key shares: a key and a MAC key for each direction, and a
  32-byte channel binding.
- **Frames**: AES-256 in counter mode, then HMAC-SHA256 over the frame's
  sequence number and the ciphertext (encrypt-then-MAC), as SSH's
  `aes256-ctr` with `hmac-sha2-256-etm`. Sequence numbers are counted, not
  sent: a frame altered, dropped, repeated or reordered on the way fails its
  check and closes the connection ("a frame failed its check"). 32 bytes
  per frame. Keepalives stay four zero bytes.

**The exchange.** The dialler's first frame is its key share, laid out like
a Hello (kind 1, magic `OSKY`, protocol 5, suite 1, 384 bytes); the
listener answers with its own (kind 29, `KeyExchange`). Until then only
frames of 72 KiB at most are taken (`NetHandshake.MaxFrameBytes`), and the
exchange must end within 10 s (`HandshakeTimeoutMs`). The work is done on
the connection's own threads, never the game's: the dialler makes a key for
each connection; a listener makes one when it starts and answers every
connection with it.

**Older games.** A game of protocol 4 reads the key share as a Hello of
protocol 5 and refuses it, in the clear; the joiner shows that refusal
(`ProtocolMismatch`). A protocol-4 joiner's Hello, in the clear, gets a
plain Refused it can read ("protocol 4, not 5: this game is newer; update
OpenSquare to join it"), then the connection closes. An older game's Probe
is simply closed.

**The right game.** Encryption alone does not say who is at the other end.
- *With a password*, the joiner's proof is bound to its own connection and
  the coordinator answers with its own proof in Welcome: a machine in
  between that does not know the password can neither pass the joiner's
  proof on nor make the coordinator's, and the join ends.
- *Without one* (a game for its own network), the **game key** says it: the
  fingerprint of the key of the machine that let a player in, 48 bits as
  three groups of hex digits (`LockstepSession.GameKeyFingerprint`). The
  Multiplayer page shows it to everyone in a game ("Game key: 3F2A 91C0
  77DE"); on the host it is its own. Players who compare it (by voice, in a
  chat elsewhere) and see the same know nobody is in between.

**Limits.** The
key of a game lasts as long as its listener; nothing is remembered between
games. A password is no longer open to guessing offline, even by whoever a
joiner dials (SPAKE2, protocol 9, #1164; "Who may join"). Someone on the path can still cut a connection, or
delay it.

### A peer that falls behind

What waits to be sent to one peer is bounded (#1079): a slow or stalled
peer would otherwise make the queue grow without end. A connection that
holds more than 64 MiB unsent
(`TcpNetConnection.DefaultMaxOutboxBytes`) is closed with the reason "too
far behind", and the other players see "Player N was dropped" with that
reason. A save sent to a joiner raises the bound by its own size until it
is out, so a big city still goes. The bound is `IBoundedNetConnection`.

### Liveness

A peer is taken for dead only when its **process or the network** is: when
nothing at all has arrived on its connection, keepalives included, for
`TimeoutMs` (10 s; six times longer for a player still loading a save).
Each `Poll` reads the connection's `Activity`, which the transport's own
threads keep growing (the other side's writer thread sends a keepalive every
second of quiet, whatever its game is doing), and counts a link as heard
whenever it grew.

- **A busy peer** (a long frame, the hourly economy step, a big load: its
  main thread does not poll, its network threads run) is never dropped for
  it: lockstep waits, and every machine shows "Waiting for NAME".
- **A machine that was stalled itself**: when the gap since its own previous
  `Poll` is over half the timeout, it counts every link as heard now and
  restarts every wait (drop rounds, slow-peer and lag timers), instead of
  blaming the others for what it did not read.
- **A dead process or a cut network** sends nothing, keepalives included,
  and is dropped after the timeout as before.
- **A hung game** (its network alive, its game never sending again) is
  dropped after `StallDropMs` (2 minutes) of everyone waiting for it.

Over TCP, the keepalive keeps an idle link visibly alive within a second;
the in-memory network does the same for tests (`ABusyMeshPeerIsWaitedForNotDropped`,
`ABusyStarClientIsWaitedForNotDropped`, `AMachineThatStallsItselfDropsNobody`,
`ADeadMeshPeerIsDroppedAtTheSameTurnEverywhere`, `AnIdleTcpLinkKeepsShowingActivity`).

## Protocol

Every message is one frame: a kind byte (`NetMessageKind`) and a
little-endian body, sealed on TCP ("Encryption"). `NetCodec.ProtocolVersion`
(9) is in the key exchange and in Hello; peers of different versions refuse
each other there. Reading checks every bound
(`NetLimits`): names 96 bytes, texts 512, a command 512 KiB, 1024 commands and
768 KiB of commands per message, a save chunk 256 KiB, a save 512 MiB, 16
players, turns and player numbers in range, no trailing bytes. Anything else
throws `NetProtocolException`, which closes that one connection with a
`Leave(ProtocolError)`; the session goes on. Peers never name types, files or
paths: commands, lobby data, mod digests and saves are opaque bytes here.

| Message | From, to | Body |
| --- | --- | --- |
| Hello | joiner, anyone | magic `OSKY`, protocol, game version, name, mod-set digest, listen port, returning player |
| Challenge | coordinator, joiner | the game's salt (16 bytes), its SPAKE2 share for the password and for the admin secret (384 bytes each; empty when the game has none) (sent when the game has a password or admin secret, or for a return; #1164) |
| Proof | joiner, coordinator | SPAKE2 share and confirmation for the password, the same for the admin secret (384 and 32 bytes; empty when not asked or not known), rejoin token (32 bytes at most) |
| KeyExchange | listener, dialler (first frame, in the clear) | magic, protocol, suite, its key share ("Encryption") |
| Welcome | coordinator, joiner | player number, its new rejoin token, the coordinator's SPAKE2 confirmation for the password (empty without a password), session settings (kind, ticks per turn, delay, players, heartbeat, timeout, base tick, hash interval, opaque game settings), coordinator, peers (number, name, address, rejoin check in a mesh, connect-to) |
| Refused | coordinator, joiner | reason (`NetRefusal`), text |
| Redirect | mesh peer, joiner | the coordinator's address |
| PeerHello | mesh joiner, peer (and back) | player, link proof bound to the connection (empty on the way back), listen port |
| Admitted | coordinator, mesh peers | a joiner's number, name, address, link proof for this peer, rejoin check |
| Linked, Ready | joiner, coordinator | (none) |
| Lobby | anyone | opaque lobby bytes (the sender is set from the connection): the lobby's messages, and the chat's ("Chat") |
| SnapshotBegin / Chunk / End | coordinator, joiner | the save's tick, first turn, size and membership table; chunks; FNV-1a checksum |
| Input | mesh peer, all (or relayed) | player, turn, controls (joins), commands (issuer, bytes) |
| ClientCommands | star client, server | commands (the issuer is always the sender) |
| Turn | server, clients | turn, controls (joined, returned, dropped), commands in order |
| Ack | star client, server | the last turn run |
| Hash | anyone | player, turn, state hash |
| SectionHashes | anyone, after a desync (a server passes them on) | player, turn, per save section its id (at most 96 bytes) and hash; at most 512 |
| Ping, Pong | anyone | sequence, time |
| Leave | anyone | reason (`NetLeaveReason`), text |
| DropQuery, DropReport, Drop | mesh coordinator and peers | player, round; player and cut turn |
| Probe, SessionInfo | someone deciding whether to join, any machine of the game | (none); format (2), game version, kind, players, whether it has a password, packages ("Content before joining") |

## Turns and delay

Time is cut into **turns of 3 ticks** (100 ms at 1x; `TicksPerTurn`), from
`BaseTick`. Commands apply only at a turn's first tick. A command queued
during turn T runs in turn T + 2 or T + 3 (**input delay of 2 turns**,
200 to 300 ms; `InputDelayTurns`). A machine runs turn T only once it holds
the whole of turn T; until then `TryRunTick` returns false and
`WaitingFor` says whom it waits for.

Each frame the game loop calls `Poll()`, then `TryRunTick(out tick, out
entries)` as many times as its clock wants ticks, and applies the entries at
that tick: first membership changes (`PlayerJoined`, `PlayerReturned`,
`PlayerDropped`) by player number, then commands. The same entries come out
on every machine at the same tick. Commands go in with `QueueCommand(bytes)`,
always as this machine's player. A machine behind the others (`TurnsAhead()`
above the delay) should run extra ticks per frame to catch up.

**Issuers.** A command's issuer is always the player who sent it, in both
kinds of game: a mesh peer's input carries only its own commands (any other
issuer is skipped on every machine), and a server stamps each client's
commands with that client. Nothing travels as the rules or the AI. What
every machine must apply from the rules comes from the session's own
entries: at `PlayerDropped(P)` and `PlayerReturned(P)` each machine queues
`PlayerDroppedCommand(P)` / `PlayerReturnedCommand(P)` from the rules for
that tick (the runtime does it, see "The game loop").

**Player numbers** are the lobby's: 0 to 15, a cap of 16 players, given as
the lowest number nobody holds (a player who played keeps theirs for coming
back; a joiner who went before playing gives its back, #1059). A dedicated server is `LockstepSession.NoPlayer`, which is
`LobbyState.DedicatedServer` (-16), and its own commands carry that actor.

**The pace is a command** (`SetGameSpeedCommand`) like any other, so every
machine pauses and changes speed at the same tick (see "Pace").

## Mesh: symmetric lockstep

- **Inputs.** Each peer sends its input for every turn up to its current turn
  plus the delay to every other peer: its queued commands, or nothing, so the
  others know it is complete. Turn T runs once every member's input for T is
  here. Commands are applied by player number, then each player's own order;
  nobody reorders anyone else's. A command whose issuer is not the sending
  player is skipped everywhere alike.
- **A slow peer stalls everyone**, and every machine shows whom it waits for.
  The coordinator drops a peer that keeps everyone waiting more than
  `StallDropMs` (2 minutes) while still connected (see "Liveness").
- **The coordinator** is the lowest-numbered active member a machine hears
  from: the creator at first, then whoever is next when it goes, with no
  election. It holds no authority over order; it only does the bookkeeping
  that must be agreed: it admits joiners and gives them numbers, schedules
  their join in its own input, sends them the save, and drops peers that went
  silent. A joiner who knocks at another peer is redirected to it.
- **Joining.** The joiner sends Hello to any peer and is redirected to the
  coordinator, which checks versions and mods, the password ("Who may
  join"), gives a number and token (Welcome, with every peer's address) and
  tells every peer (Admitted, with a proof for that peer). The joiner
  connects to every other peer (PeerHello, checked against that proof),
  then says Linked; the coordinator asks the game for a save
  (`SnapshotRequested`, answered with `SendSnapshot` between ticks) and sends
  it with the membership table and every input it holds from that turn on;
  the other peers send it their own recent inputs when it connects. The
  joiner loads it (`TryTakeSnapshot`), catches up, says Ready, and the
  coordinator puts "join P" in its next input C. Every machine, running turn
  C, starts waiting for P's input from turn C + 1, where everyone sees
  `PlayerJoined(P)`. A player who comes back (Hello with their number,
  proving their token) is the same, and sees `PlayerReturned`.
- **Which addresses a joiner dials** (#1069 F57). The Welcome's peer
  addresses come from the game joined, so the joiner checks all of them
  before it dials any (`PeerAddressRefusal`): an IP address (a coordinator
  names its peers by the address it sees them at), not one that is no one
  machine's (unspecified, multicast, broadcast), not a port below 1024;
  never this machine itself unless the game was reached there; never an
  address on the local network when the game was reached over the internet.
  One refused address ends the join ("does not dial").
- **Drops.** When the coordinator stops hearing an active member P (timeout,
  Leave, or too slow), it runs a drop round: it asks every other member it
  hears (DropQuery); each relays every input of P it holds and answers
  (DropReport); the coordinator then holds the union of what P managed to
  send anyone, relays it to all, and announces `Drop(P, cut)`, the turn after
  the last input of P anyone holds. Every machine then needs P's input up to
  that turn (all of which it now has) and not after, so all see
  `PlayerDropped(P)` at the same tick, where each machine queues the AI
  cover's `PlayerDroppedCommand(P)` from the rules. A peer obeys queries and drops only from the machine it takes for
  coordinator (leaving P out). A machine that already ran a turn with P past
  the cut can no longer agree and ends (`Diverged`). The dropped machine, if
  it is still alive, is told (`Leave(Dropped)`) or finds all its
  connections gone, and ends; it can come back by joining again.
- **Splits.** A side may drop the others only if it holds more than half of
  the active members, or exactly half including the lowest-numbered one. The
  other side cannot run (its turns lack the others' inputs), says so
  (`HasQuorum` false, `WaitingFor` lists the missing players) and ends once
  it has no connection left. So in a split of 0 and 1 against 2, the side
  with 0 and 1 goes on; in a two-player game player 0's side goes on. The
  players on the stopped side can save and rejoin.
- **Hashes.** Every peer reports its state hash after every
  `HashEveryTurns`-th turn (`IsHashTurn`, `ReportHash`) to all; every machine
  compares each one with its own (`DesyncDetected`: player, turn, theirs,
  ours). What is hashed, and what happens when they differ: "Desync
  detection" below. Hashes and section hashes count only for turns from
  2000 behind this machine's next turn to 2048 ahead
  (`HashLedger.InWindow`); others are dropped, and a server does not pass
  them on, so a hash for a far turn cannot push the real ones out (#497).
  They also count only for hash turns that may have run: in a mesh, not
  past this machine's own sent input; once per sender and turn, in order
  (#1054, #1056).
- **Who may say what** (#493, #495, #496, #503). A peer's input counts only
  from that peer's own link; the exceptions are the coordinator's save
  stream to a joiner (every player's input, until the joiner is active), and
  a drop round's replies to the coordinator (the gone player's input, from
  the members it asked). The coordinator's relay of a gone player's input
  before its Drop is held apart, per link and bounded, and taken only when
  that link's Drop is applied. At most 8 MiB of input is held per player
  (more closes the link). Joins (`Joined` controls) count only in the input
  of the lowest-numbered member of that turn, the same on every machine, so
  the coordinator keeps a join until it is that member. Admitted counts only
  from this machine's coordinator, and never for an active player or one
  with a live link. Leave(Dropped) ends a peer only from its coordinator (on
  any other link it is that peer leaving; on a link that never said who it
  is, the link is closed), and so does a Drop of itself. Waiting drop
  queries and drops keep one per link and player, and an arriving one is
  checked alone (the rest at the next poll).
- **Limits.** Every peer must accept connections from every other; links are
  not remade once lost (a peer that loses one is dropped by one side); the
  join fails if the joiner cannot reach every peer; a joiner caught by a
  coordinator change during its join is refused or retries; a peer could
  send different inputs to different peers, which the hashes would catch.
  No peer sees another's rejoin token ("Who may join").

## Server game: server-ordered turns

- The server is always the coordinator and never hands over: if it goes,
  the clients end (`ServerLost`), and players can continue from the last save.
- A client sends its commands to the server (ClientCommands). Entering turn T,
  the server closes every turn up to T + delay: each takes the waiting
  commands round-robin, one from each issuer in turn, starting from a
  different issuer each turn, at most what fits a message (an issuer whose
  next command does not fit waits for the next turn), so a client that keeps
  its queue full delays only itself (#504); the turn lists them by issuer,
  then as they came, and goes to every client. A client may have at most
  4096 commands and 8 MiB of them waiting (`MaxPendingBytesPerClient`);
  more closes its connection. The issuer of a client's command is always that
  client.
- Clients acknowledge each turn they run. The server waits (and every client
  with it) for a member more than `MaxLagTurns` (30) behind, and drops one
  that stays behind for `StallDropMs`; one that goes silent is dropped after
  the timeout. Joins (after the joiner caught up and said Ready), returns and
  drops are controls in the next turn the server closes.
- A joiner gets Welcome, then at once the save (`SnapshotRequested` on the
  server) and every closed turn from there on. A dedicated server has no
  player (`LocalPlayer` is `NoPlayer`), numbers clients from 0, still runs
  the simulation (it sends saves and reports hashes), and may queue commands
  of its own actor (the shared pace, at the start). Hashes go to the
  server, which passes them on to every client: only from a member, for a
  hash turn it has already closed, once per client and turn; section hashes
  within 128 KiB at once and 16 KiB a second per client (#1054).
- A client serves nobody (#494). The game's Join opens a listener before it
  knows the kind; once welcomed into a server game the session closes it
  (`IsListening` false, and the runtime's `ListenPort` reads 0) and refuses
  any connection it had accepted. A client takes lobby data, hashes and
  section hashes only from the server's link, and its Welcome carries no
  other player's address or rejoin token.

## The game loop

`MultiplayerRuntime` (`Commands/Multiplayer/`, in the Commands assembly
because it needs the command queue and codec; Simulation holds only the
gate) is the one place a session meets the game. Nothing changes outside a
session.

- **Ticks.** `SimTickRateManager` asks `SimTickGate.BeforeTick` before every
  tick its clock wants. The runtime answers with `TryRunTick`: false while
  the turn is not here (the tick waits, the frame ends, the backlog is kept
  to a frame's worth), true with the turn's entries queued for that tick.
  `SimTickGate.CatchUpTicks` lets a machine more than the delay behind run
  extra ticks per frame (up to 30, 240 while catching up after a join).
  Ticks run only while a city runs (`MultiplayerRuntime.CityRunning`, set
  by the UI) and nothing is loading.
- **Commands.** `CommandQueue.Outgoing` takes every command queued outside a
  simulation tick (`SimTickGate.InTick` false: the player's tools, panels,
  keys), encodes it (`CommandCodec`) and gives it to the session; it never
  applies from the local object. Each tick, the entries are decoded and
  queued with `CommandQueue.EnqueueFromTurn(command, sender)`, the sender
  included (decision 2: every machine applies the decoded copy). Commands
  queued during a tick come from the simulation itself (AI offices, scripts),
  the same on every machine, and stay local. While a game is being set up
  (before its city runs), commands stay local too, so a new game's start
  applies before its save goes out. A rules or AI command queued from the UI
  in play (an import) would apply on one machine only: it is dropped, with a
  warning. A command that cannot be encoded, or is over 512 KiB, is dropped
  with a notification.
- **Results.** Since the copy applies, not the tool's object, a tool or panel
  that reads what its command did (a refusal, a cost, a new district, a
  finished roundabout) sends it with `SentCommands.Send` and reads
  `SentCommands.Result(sent)`: the decoded copy once it has applied, else the
  command itself (alone, the one that applies). `ApplyCommandsSystem.Applied`
  (command, issuer, applied or refused) is raised after each command;
  `SentCommandMatcher` (Core, tested in .NET) pairs this player's applied
  copies with what was sent by type and wire bytes (results are not sent, so a
  copy has its original's bytes), drops older ones of the type that never
  reached a turn, and keeps at most 64 waiting (issue #544).
  `SentCommands.Refused(sent)` says when the issuer's office refused it.
- **Membership.** `PlayerDropped(P)` / `PlayerReturned(P)` queue
  `PlayerDroppedCommand(P)` / `PlayerReturnedCommand(P)` from the rules at
  that tick; every membership entry is also raised as
  `MultiplayerRuntime.MembershipChanged(kind, player, tick)`.
- **Starting.** The creator starts a game locally (new map, scenario, save);
  once its city has run a tick and nothing is pending, the runtime answers
  every save request with the join agent's `SnapshotProvider` and sends it.
  Every other player joins from that save, exactly as a join in progress. The
  creator's runtime then starts the shared clock (`SetGameSpeedCommand(false,
  1)`, through the stream).

### Pace

In a session the pace is shared (`GameSpeed.Shared`). The speed button,
keys and console ask for a pace (`GameSpeed.RequestPace`), which travels as
`SetGameSpeedCommand` (permission `game.pace`, held by `GovernanceState.Host`:
the coordinator, or on a dedicated server the seated mayor); it applies at the
same tick everywhere and from the next tick on the game runs at that pace.
The command carries who asked (`Issuer`, set where it applies), kept as
`GameSpeed.SharedRequester`; the top bar names that player while the game is paused or
another player set the speed (issue #472).
Local writes to `GameSpeed.Paused` or `Multiplier` (a menu that pauses,
photo mode) change nothing: a live game does not stop for one player's menu.
The auto-pause rules (issue #709, [UI.md](UI.md) "Pausing") are each player's
own settings, but only a player who may set the pace acts on theirs, asking
for the pause outside the tick that posted the alert.
The shared speed may be any of the steps up to 16×. A machine whose ticks are
too slow for it ends its frames early (`FrameTickBudget`, [UI.md](UI.md),
"Pace and speed"), falls behind and holds the others to what it can run.
"Run until something needs me" (`Simulation.RunUntil`) asks for the shared
pace like the speed button, so only the host's request is carried out; another
pace applied for everyone ends it.
While paused, turns keep running (decision 6): the runtime runs them as
ticks that only apply commands (`ApplyCommandsSystem` alone, at 1x), so the
simulation does not advance but the command that resumes it arrives. Which
ticks are paused is decided by the pace at the tick's start, the same on
every machine. The save a joiner receives carries the pace in front of it
(`OSMP`, a format byte, paused, multiplier), so it knows how its catch-up
ticks run. When the session ends, the city stays, paused, on this machine's
own pace.

### Hooks for the other parts

All static on `MultiplayerRuntime`; set them once at start-up.

| Hook | Owner | What |
| --- | --- | --- |
| `Func<byte[]> SnapshotProvider` | join | The save as bytes now (between ticks, at the session's `NextTick`); null when there is nothing to send yet (the request waits). |
| `Action<ulong, byte[]> SnapshotLoader` | join | Load a received save (for session tick `tick`); call `NotifyLoaded()` once the city runs. Must not queue commands. |
| `Func<ulong> HashSource` | desync | The hash to report after a hash turn (every `HashEveryTurns` = 10 turns, called between ticks). Unset: `WorldSaver.StateHash` of the whole world. Set by `UI/MultiplayerDesyncHooks.cs` to `MultiplayerHash.Compute` ("Desync detection"). |
| (none: called) | lobby | The runtime calls `LobbySession.OpenOver(session, name, created)` after `Host` and at Welcome, and `LobbySession.End()` when the session ends; the UI sets `LobbyScreen.LeaveSession` to `Leave`. Saves go to joiners only once the coordinator's lobby has started (`LobbyController.Started`). |
| `Action OpenLobby` | lobby | Optional, after the lobby opened. |
| `LobbyState Lobby { set; }` | lobby | Optional: setting it calls `PlayerNames.Use`; the session's end calls `PlayerNames.Clear`. |
| `Func<byte[]> ModSetDigest`, `Func<byte[], byte[], string> CheckModSet` | mod set | Fallbacks; the Host/Join dialogs fill the identity with `MultiplayerContent.Fill` (`MultiplayerHostOptions.Identity`). |
| `Func<bool> CityRunning` | UI (set) | A city is open, not the start menu. |
| `event SessionCreated(LockstepSession)` | anyone | Subscribe to the session's own events (`DesyncDetected`, `HashReceived`, `LobbyReceived`, `SnapshotRequested`). |
| `event Welcomed`, `event SessionEnded(reason, text)`, `event MembershipChanged(kind, player, tick)` | anyone | |
| `Session`, `InSession`, `GameRunning`, `AwaitingLoad`, `ListenPort`, `LastEndReason`/`LastEndText` | anyone | State, for screens. |

Calls: `Host(MultiplayerHostOptions)` and `Join(MultiplayerJoinOptions)`
(null on success, else the reason to show; both refuse while
`CommandCodec.BuildProblem` says this build lost command fields),
`Leave()`, `NotifyLoaded()`. `GovernanceSession.LocalPlayer` follows the
session's number from Host or Welcome, and goes back to 0 at the end.

### Running a game

- **Menu:** Multiplayer page: a name and the password to join with; host
  a game (serverless or with a server, a port, a password or open to this
  network only, shown to the local network or not), join one from the
  games found on this network, or join one by address; a line on reaching a
  game across routers ("Playing across routers"). The dialogs fill the identity with
  this machine's mod set (`MultiplayerContent.Fill`) and set
  `GameFlow.MultiplayerMods` to exactly that list. Once connected the lobby
  opens.
  Going back to the start menu from a city leaves the session.
- **Command line** (`UI/MultiplayerFlow.cs`): `-osplayername NAME` (without
  it, and with the menu's name field left empty, the others see "Player N":
  never the computer's account or machine name, #1069 F92),
  `-oshost [port]` (serverless; with `-oskind server` a server game you play
  in), `-osserver [port]` (dedicated, no player; for batch mode, e.g.
  `-batchmode -nographics -osserver -osload city.ossave`), `-osjoin host:port`,
  `-oslisten port` (a joiner's port for the other peers; default any),
  `-osmaxplayers N`, `-osload path` (after hosting, open a saved game; or
  start one with `-osnewmap`/`-osmap`, or from the menu), `-osroles
  plan|file` (a dedicated server's seating plan, "Lobby"), `-osannounce` (a
  dedicated server shows itself on the local network), `-osnoannounce` (a
  host does not), `-ospassword WORD` (the game's password, hosting or
  joining), `-osadmin SECRET` (a dedicated server's admin secret, and a
  joiner's; "Who may join") and `-osperaddress N` (a dedicated server's new
  players a minute from one address, default 4; "Who may join"). When the game comes from these switches, the host starts
  its lobby itself (`LobbyController.StartGame`); a dedicated server retries
  each second until its lobby may start (with a plan that names a mayor,
  once that mayor is seated).
- **Smoke test on one machine:** `OpenSquare.exe -oshost -osnewmap
  4000,4000 -osplayername A` and `OpenSquare.exe -osjoin 127.0.0.1:47625
  -osplayername B`. Each log (Player.log) shows joins, drops, waits and
  any `DESYNC`. The state hashes (`turn T tick N hash H`, and the other
  players' `player P reports turn T hash H`) are not written by default
  (a line a second a player made the log unreadable, #1024): they are kept
  in memory (`HashTrace`, the last 400) and go into the desync report
  under `[recent hashes]`. With `-osnetlog` each is also written to the
  log, for this check: the same turn must show the same hash on both.
  Plain log lines carry no stack trace in a player build; warnings and
  errors keep theirs.
- **Notices** (`UI/MultiplayerNotices.cs`): connecting, receiving and
  opening the city, catching up, "Waiting for NAME…" after a second of
  waiting, a lost quorum, and how a session ended (refused, could not
  connect, with a hint on forwarding, VPNs and server games; the server
  gone, dropped, diverged); a refusal for content opens the content refusal
  screen.

### Still to do

A joiner's own listen port shown for port forwarding; a headless dedicated server's console (it is driven by switches only);
rejoining from the menu with the saved number and token.

## Join in progress

A player who joins a running game (#373) gets the coordinator's city as a
save, opens it, then catches up on the turns played meanwhile. Starting a
game is the same (decision 5): the creator starts it on its own machine and
every other player opens its first save. A diverged peer is resynced the
same way (#372). Code: `Simulation/Multiplayer/MultiplayerSnapshots.cs`
(provider and loader), `Core/Multiplayer/SaveSnapshot.cs` (the bytes and
their checks, pure), `UI/Saves/MultiplayerSnapshotHooks.cs` (installs the
game's save and load code and the runtime's two hooks); tests in
`SaveSnapshotTests` (pure) and `MultiplayerSnapshotTests` (EditMode: a city
saved to bytes, loaded into a fresh world, the same `StateHash`; the same
decoded commands on both, the same hash again).

**What travels.** An ordinary `.ossave` (docs/SAVES.md), made by the save
menu's own code (`SaveGames.Capture`) between ticks: the exact state the
session's next tick starts from. It is written with fast compression (half
the time of a save file's, about 1 % bigger). The runtime puts the shared
pace in front of it (`OSMP`, see "Pace"); the session sends it in 256 KiB
chunks with a checksum, then every turn from its tick on.

**The provider** (`MultiplayerSnapshots.TryCapture`, behind
`MultiplayerRuntime.SnapshotProvider`) gives nothing yet (the request waits
for a later frame) while there is no city, while this machine is itself
loading, or while commands queued by the simulation in the last tick wait
for the next one (`CommandQueue.PendingCount`): no turn carries them and the
save does not hold them, so a joiner would never apply them. A save gives
persistent ids to owned entities that lack one; only the coordinator would
have done so, so it is logged (`LastCaptureAssignedIds`). The session's tick
and the game clock's are not the same number (turns run on while the game
is paused, the clock does not), but their difference is the same on every
machine, so the snapshot is simply taken at the clock's tick.

**The map's folder** is part of the save (`core.map`), and a path on the
sender's disk means nothing to the receiver (and is the sender's business).
It travels as a name under a root every machine has: `maps:Lisboa`,
`packages:core.scenarios/maps/porto` (roots `maps`, `packages`, `mods`,
`cache`, `scenarios`, `exports`, `MultiplayerSnapshots.ContentRoots`). A
folder anywhere else is not sent; the receiver then finds the map as the
load dialog does, by its `map.json` under its Maps folder or from its
description. A copy of the same real place built from other data, such as other
rivers, land use or climate (the `"Data"` hash of `map.json` differs,
[MAPS.md](MAPS.md)), is refused, and the player is told to ask the host for the
map's folder (issue #1819).

**The loader** (`MultiplayerSnapshots.Load`, behind
`MultiplayerRuntime.SnapshotLoader`). The bytes are untrusted:

- at most 512 MiB arrive (the session), and they may unpack to at most
  1 GiB (`SaveSnapshot.MaxContentBytes`; `SaveFile.Read(stream, max)` refuses
  a section longer than what is left before allocating it);
- a newer save format, a section twice, no entity table or clock, or a
  header whose tick is not the clock's, is refused;
- the portable map folder becomes a folder under this machine's own roots
  or none: never `..`, a drive, an absolute path or a character a path
  cannot hold (`SaveSnapshot.Local`). Sections are found by id, never by a
  type the save names.

Then the city opens through the load dialog's own flow
(`GameFlow.OpenSessionSave`: the save's packages and ruleset, or at a lobby
start exactly the handshake's set; a fresh world, the map, every section),
from the menu or from a running city, but quietly: nothing is posted to the
timeline, which every machine must keep alike (warnings go to the log).
Once the city scene is up it checks the clock is the save's, makes the
session's player this machine's (`GovernanceSession.LocalPlayer`; a
dedicated server is `LobbyState.DedicatedServer`) and calls
`MultiplayerRuntime.NotifyLoaded()`; the runtime then catches up on the
held turns (up to 240 extra ticks a frame). `MultiplayerSnapshots.IsLoading`
is true meanwhile. A city that does not open is logged and leaves the
session.

**For the desync code (#372).** Resync with the same calls: `TryCapture` on
a sound machine, `Load` on the diverged one; `RestoreInto(em, bytes, player,
errors, warnings)` restores straight into a world already on the same map
with the same packages, without the load flow (nothing else is reset).
`PortableStateHash(em)` is `WorldSaver.StateHash` with the map folder made
portable.

**What the save does not hold, and why a joined machine still hashes
alike.**

- Commands queued for the next tick: the snapshot waits until there are none.
- The command history (`CommandQueue.History`): only for replays and the
  "unsaved changes" question, not state; a joiner's starts empty.
- `GovernanceSession.PendingLoad`, `PoliticsSession.PendingLoad`: the loaded
  government and politics, waiting for the first tick, written back as read
  if hashed before it, rebuilt at its start (`ApplyCommandsSystem`), before
  any command and any system that reads them, as on every load.
- `GovernanceSession.LocalPlayer`: this machine's, by design; set by the
  loader (and by the runtime each frame).
- The clocks and random numbers: saved (`core.clock`); every random stream
  comes from the seed, a stream id and the tick, Lua's `math.random` too.
- The shared pace: in front of the save (the runtime's prefix).
- Plugins and Lua: loaded again by the load flow, `on_load` included; they
  must keep no state of their own (MODDING.md, "Plugins"). One that keeps
  state in a global behaves differently on the joiner; the hash shows it.
  Panels and tools run in a Lua state of their own, so what one player's
  UI leaves in a global never reaches the hooks (#513); which plugins'
  handlers were turned off for their budget is saved (`plugins`, #512).
- Caches built at start (lanes, derived layers, plots, the economy session,
  markets, the neighbours): rebuilt from the save, as on every load. The
  same holds for every system's own fields: what the round trip tests
  (`SaveLoadTests`) prove for a single-player load is what makes a join
  sound. A system that keeps state outside its section diverges after a
  join; the desync report's per-section hashes find which.

**Handled by the desync hash** (see "Desync detection"):

- **The timeline** (`core.notifications`) is not the same on every machine:
  some posts are for the local player only (a refused command is posted to
  its issuer), and texts are translated into each player's language as they
  are posted. A joiner starts from the coordinator's, then they drift; the
  hash leaves `core.notifications` out.
- **The map folder** is in `core.map`, and machines keep the map in
  different folders; the hash takes `core.map` with its folder made portable.

**Checked tick by tick.** `SnapshotDeterminismTests` (EditMode) runs a city,
takes its snapshot, lets the original run on alone and records every save
section each tick, then loads the snapshot into a fresh world after
resetting the session as a load does, and compares every section each
tick; at the first difference it dumps every field of the systems and
static sessions of that section's namespace in both worlds
(`TrafficSnapshotDeterminismTests` does the same for the traffic alone,
with a second load to tell "not saved" from "not deterministic"). What
they found, and how it was fixed, the rule being that a loaded game must
behave exactly as the one that ran on:

- A city with no roads loaded with an empty road network, so it started an
  empty lane network and traffic the original did not have
  (`core.roads` version 6 saves whether the network exists).
- The storm system bumped the utility networks' version the first time it
  saw the downed lines, which on a loaded game is its first tick, so a
  joiner's `utilities.networks` differed by one (it now takes a set of
  lines it has not seen as it is).
- The utility networks' solve schedule lived only in memory, so a loaded
  game solved on its first tick as if ten minutes had passed (reservoirs,
  rivers, groundwater and street water moved on, `utilities.sanitation`
  differed). The schedule is now saved (`utilities.solve`), consumers count
  as changed by who they are rather than by the ECS order version, and a
  loaded game's first tick repeats its last solve, at that solve's time and
  weather and moving nothing on, to put the consumers' services back.
- A loaded economy wrote its stand-in services (virtual firm sites, synthetic
  households...) until the real systems hooked up on the first tick, so a
  machine that had just loaded saved and hashed `economy.world` unlike the
  one it joined (GameFlow resets the economy's services before every load).
  A slot the save ran on a real system is now written as the save wrote it
  until that system takes over.
- The economy saved its outside connections' version, a number of this
  process (it mixes in object hashes), so at a loaded game's first calendar
  hour the economy read its links again and saved its own number: the smoke
  test desynced in `economy.world` at the first hour after the start. The
  version is no longer saved (written as 0); a loaded game reads its links
  again at its first hour, keeping each link's use that day, which gives
  the same links. The fallback road links are numbered by the node's
  persistent id instead of its entity index.
- `core.number-layers` wrote every saved layer, empty ones too, so its bytes
  depended on which empty layers some system had made already: a game loaded
  into a world that had more (a resync in place) wrote an extra empty one.
  Empty layers are no longer written; reading still empties a saved layer
  the save does not have, so a layer emptied in play reads back empty.
- The traffic demo grid (`StartTrafficDemoCommand`, used by `-ospropdemo`)
  was never saved, so a joiner ran the town's own traffic while the host
  ran the demo's 600 trips (`traffic.agents` and `transport.taxis` differed
  in the demo town's smoke test). `traffic.agents` version 11 saves the
  demo's grid options and its traffic, and a load builds the grid again.
  The rest of the demo switches (`-osdemo`, `-oszoningdemo`) only queue
  ordinary commands from the host's machine, so a joiner gets their result
  through the save and the turns like any player's actions.

**Known gaps** (outside this issue):

- **Scenario scripts** (fixed by #443): the save names the scenario
  (`scripting.scenario`) and every load starts its script again
  (`Scenarios.Resume`), read with the same clock as a new start, so the
  coordinator and its joiners run the same script. What a script keeps in
  its own Lua variables between hooks is not saved (docs/RULESETS.md), nor
  are plugins' (they are loaded again by every load, as by a new game).
- **Losing alone** (#1414): in a scenario with `lose_on_insolvency`, the
  players who run the company lose when it goes insolvent, and the others go
  on ([RULESETS.md](RULESETS.md) "A scenario's own rules, towns and events").
  Who lost is kept in the save by player number (`ScenarioLoser`), so a player
  who rejoins finds it as they left it. A saved game opened from a new lobby
  numbers its players afresh: give the seats in the same order.
- **Section readers** (#444): each reads its bytes as hostile, counts
  checked against the bytes left before anything is allocated (docs/SAVES.md
  "Reading untrusted saves"); `SaveSectionFuzzTests` feeds every section
  hostile bytes.

**Costs.** Measured for the container with .NET 8 on a desktop; Unity was
not run, so the rest is estimated. A synthetic mid-size city of about 50,000
residents (20,000 households, 6,000 buildings, 8,000 road segments, 3,000
vehicles on the road, eleven saved 250 by 250 number layers) is 9.5 MiB of
sections and 5.7 MiB sent (its fields are random; a real city packs
smaller), 23 chunks: 185 ms to compress (361 ms at a save file's level),
46 ms to unpack and check. The sections themselves take an estimated 0.2 to
1 s more in Unity's Mono, during which the coordinator's frame stops and,
in a mesh, everyone waits for its next turn. Sending takes about 0.5 s over
a 100 Mbit LAN and 2.5 s over a 20 Mbit VPN. The joiner then needs as long
as opening the same save from the menu (packages, map, sections, the city
scene: seconds), and catches up on the ticks the others ran meanwhile (30 a
second at 1x). The coordinator holds the snapshot twice for a moment (the
bytes and the session's chunks). Every snapshot logs its real size and time
("snapshot of tick T: N KB in M ms", "opened the city at tick T in M ms").

## Undo

Undo (issue #484) is an ordinary command, `UndoBuildCommand`, sent and
applied like the build it takes back, so every machine undoes the same
thing. Each player has their own stack, on their own machine, of what they
built themselves (commands applied with their number as issuer), and undoes
only that; nobody undoes another player's work. The command names what to
take back by where it is and when it was built, never by entity ids:

- roads by four points on each segment, which give its whole line back, and
  the calendar millisecond they were built (`RoadBuilt`, saved): every
  segment with that stamp lying along such a line goes, whole or in pieces
  (`RoadNetworkEditor.PiecesOf`); one built at another time stays, and so
  does one that only crosses the line, which has the same stamp when both
  were built in one pause (#1604). It also names the points where the build
  split an older road, to be joined again there;
- zoning by cells, what each was and what was painted: a cell zoned again
  since stays;
- props and service buildings by their ids, which every machine gives alike;
- utility lines by their two ends (every span's, for one that follows a road, #696), and utility buildings, stops, depots and
  car parks by where they stand, with the calendar millisecond they were
  built (`NetworkBuilt`, saved; issue #902).
- network piece edits (#435, `UndoNetworkEditCommand`) by each piece's
  middle, with what it was and what it became: a piece changed again since
  stays. What comes back is what was paid, capped at what the change costs
  now, so a forged copy cannot ask for more;
- a move of something placed by hand (#1688, `UndoMoveAssetCommand`) by its id,
  with where it stood and where the move put it: moved again or removed since,
  it stays.

The minute to undo in is real time, which differs between machines, so it
is checked by the player's own machine only, before it sends the command.
The command reads no clock: whatever of the build is still there goes, on
every machine, with all it cost back (the roads' price as paid, a service
building's city share, what moving the pipes and cables under a placed building
cost, #1688). Against a stale or forged command, every machine
refuses one whose build is more than `UndoBuildCommand.MaxTicks` ticks old
(the minute at 16x, twice over: 57,600 ticks), by the build's tick the
command carries and the tick it applies at, which every machine shares. A
peer's copy is checked for its sizes like any command (issue #500), and
needs the permissions of a bulldozer there (state roads the state's),
`planning.zone`, `props.place`, the building's `services.build`,
`utilities.remove` (`state.grid` for the state's lines and buildings) or
`transport.remove`. The
stacks are not saved, and a joiner's starts empty.

The build's tick in the command is the sender's word, so it is not the
proof (issue #1070). Every undo is proved from state every machine has:

- roads, grids and the network kinds by their stamps, which must be no older
  than `UndoBuildCommand.MaxStampAgeMs` on the calendar (`MaxTicks` at the
  fastest pace); only what was paid comes back, nothing when that is not
  known;
- service buildings, zoning, network piece edits, canal locks placed by hand
  (issue #1094), trees, props and woodland replaced over an area (issue #692)
  and an area bulldoze's stops, walls, canals and freight terminal parts
  (#1363) have no stamp, so as each build, edit or removal
  applies, every machine notes a proof for its player (`UndoLedger`: the
  player, the tick and a fingerprint of the undo, or of what builds the
  removed thing again; for a drawn street stop also its drawing, #1552, which
  the undo itself does not carry). Platforms an area bulldoze cleared (#1580)
  need one too. The undo applies only when it matches a proof of its
  sender's, no older than `MaxTicks`, and uses it up once it took something
  back (#2006). The proofs are saved
  (`commands.undo-proofs`), so a joiner holds the same ones;
- what each player's stroke of the terraform brush has relaid so far (#1808, `RelayStrokes`) is worked
  out from the commands, their player and the stroke's number in them, and saved
  (`terrain.relay-strokes`), so every machine charges the same. A client that never raises the number
  gains nothing over one who holds the button: a stroke ends after 3,000 steps or 144,000 ticks;
- what moving pipes and cables cost under a placed or a service building
  (#1688) is kept with such a proof, by building. Placed buildings are undone
  without one, but that money comes back only with it, and only for those still
  standing. An area bulldoze's undo puts a building back without paying for its
  lines again only with the sender's proof of having taken it there. A move's
  undo needs a proof itself, and what its lines cost is kept with it;
- a zoning undo, proof or not, puts back only the cells the zoning tools
  would zone now (issue #1094): a zone the rules know, the land-use plan and
  protected areas allowing it, inside the city's boundary; and every cell,
  not a sample, counts for where it acts (a territorial office's district).

Whether an undo is refused is known only as it applies, on every machine
alike (#2006). One that takes nothing back leaves its proof
(`UndoLedger.Holds` reads it, `UndoLedger.Use` uses it up), so its player can
send it again when what was in its way is gone. The wood its command felled stays
felled and paid for as well (`WoodlandWorks.TakeBack`). One that takes back any part of
what it names uses the proof up: the rest is an ordinary demolition, and nothing
is paid back twice. Each undo command says which it was (`IUndoCommand.Answer`:
applied, refused, or gone for good), and the sender's own machine keeps or drops
the step by that (see [UI.md](UI.md), "Undo"). The answer is not in the wire
bytes, as no result is.

So a modified client cannot undo what was never built, what another player
built, or what was built long ago, nor ask for a refund it was never owed.

## Desync detection

Every machine should hold the same state after the same turn. Every
`HashEveryTurns` turns (10, once a second at 1x) each reports a hash of it
and compares everyone's (#372).

**What is hashed.** What the save sections write, as a save writes it, so
"the same hash" means "would save to the same bytes". A full
`WorldSaver.StateHash` costs as much as a save, far too much for every
second: the synthetic mid-size city above is 9.5 MiB of sections, an
estimated 0.2 to 1 s to write in Unity's Mono, against the 5 ms the M11
budget allows ([PERFORMANCE.md](PERFORMANCE.md)). Writing the bytes is the
cost, not hashing them. Measured in .NET 8 on a desktop: `BinaryWriter` about
3.5 to 5 ns a byte, FNV-1a (the save files' hash) 1.1 to 1.8 ns a byte,
`StateDigest` (8 bytes a step, used here) 0.25 to 0.55 ns a byte. Unity was
not run on a real city; `MultiplayerHash.LastCostMs`/`WorstCostMs` and the
report's `hash cost` line give the real figures.

So each hash round covers a **rotating window** (`DesyncHashPlan`):

- `core.clock` (tick, seed, calendar) every round;
- of the other sections, sorted by id, every `cycle`-th one, 8 a round
  (`MultiplayerHash.SectionsPerRound`, the same on every machine): with
  about 130 sections each one is hashed every 17 rounds (17 s at 1x);
- never a machine's own state: `core.notifications` (translated and routed
  per player, the gap noted under "Join in progress"), `camera.bookmarks`,
  `camera.cinematic`, `statistics.chronicle` (events and the year in
  review of this machine's municipality)
  (`DesyncHashPlan.LocalOnly`; a mod adds its own there);
- `core.map` with its folder made portable (`SaveSnapshot.MakeMapFolderPortable`),
  since each machine keeps its maps elsewhere.

The trade-off: a desync is caught up to a cycle (about 17 s) late, and a
round that holds one of the big sections (households, buildings, traffic)
still costs that section's write, tens of milliseconds in a large city.
Fewer sections a round gives more rounds without a big one and a longer
cycle; a longer `HashEveryTurns` spaces rounds out. Each section is hashed
with its id and layout version (`SectionHashSet.HashSection`); the reported
hash combines the window's (`SectionHashSet.Combined`).

Capturing, like a save, gives persistent ids to owned entities that have
none; every machine does it for the same sections at the same turn. A
section whose entities get no id when they are created (as
[SAVES.md](SAVES.md) asks) numbers them in entity order, which differs on a
machine that loaded a snapshot: it shows up as diverged after a join, which
is a bug in that section, and the report names it.

**Finding the culprit.** A machine that sees hashes differ for a turn sends
its section hashes for that turn to everyone, once (`SectionHashes`, through
`LockstepSession.ReportSectionHashes`; a server passes clients' on), and
waits up to 5 s for those of the diverged players and of one reference
player. The sections whose hashes differ (or that only one side hashed) are
the systems that diverged.

**Who is right** (`DesyncJudge`). A server game: the server, always; the
clients that differ from it are the diverged ones. A mesh: the largest group
of equal hashes; a tie goes to the group with the coordinator (so in a
two-player game the coordinator wins), failing that to the group with the
lowest player number. Only members' hashes and this machine's own count
(#1056). A turn is judged once every member reported it, or 5 s after this
machine's own hash for it (early hashes from others do not hurry it); before
everyone, a mesh judges only when the largest group of equal hashes holds
more than half its members, and a server game waits for the server's. Every machine judges by itself from the same
hashes (`DesyncTracker`).

**The report.** Every machine that sees a desync:

- posts a critical notification: the turn, who no longer matched whom, the
  sections that differ, and the report's path;
- writes `<persistent data>/Desyncs/desync-<UTC time>-turn<T>.txt`
  (`DesyncReport`, format 1, plain text; the 30 newest are kept): time, game
  version, protocol, session kind, this machine, the coordinator, the turn and
  tick, the reference hash and its players, the diverged players, the
  sections that differ, how often each diverged lately and the hash cost;
  then `[mod set]` (the digest's hash and size, each package's id, version and
  content hash), `[hashes]` (each player's), `[sections]` (each section's hash
  per player, `differs` where they do) and `[commands]` (the last 50 turns of
  applied commands: tick, issuer and type name only, never their fields).
  Names are cleaned of control characters; the file name is made locally
  from the time and turn. A section id is named only when this machine
  hashes that section itself and the id is made like the game's own
  (letters, digits and `. _ - : /`, at most 64 characters); the others are
  only counted. The report's "sections that differ" line, the notice and the
  player log name at most 12, then "and N more" (`DesyncSections`, #1069
  F41, #1078): a peer's ids cannot add lines or fill the screen;
- with the setting `MultiplayerSaveOnDesync` (settings.json, off by
  default), a machine that reloads also saves its state beside the report
  (`.ossave`). Only one that reloads: on a machine that plays on, capturing
  every section would hand out persistent ids the others do not.

**Recovery.** The diverged machine reloads the coordinator's game: it leaves
the session and joins again as the same player (number and rejoin token),
so it gets a snapshot, loads it and catches up exactly as a join in progress
(`MultiplayerSnapshots`). The others play on meanwhile; the AI covers its
offices for the seconds it is away (`PlayerDropped`/`PlayerReturned`,
through the stream as always). A diverged mesh coordinator does the same and
the next player coordinates. A machine is reported once until a later hash
finds it back in sync.

**A machine that keeps diverging.** Three times within 10 minutes
(`DesyncStrikes`): every other machine posts "Player N keeps going out of
sync: the simulation is not deterministic on that machine"; that machine
posts "Determinism is broken on this machine", stops reloading and leaves
the game. The others play on; the player can join again.

**Wiring.** `UI/MultiplayerDesyncHooks.cs` sets
`MultiplayerRuntime.HashSource` to `MultiplayerHash.Compute` (for the turn
just run, from `NextTick`), attaches `MultiplayerDesync` to each new session
(`SessionCreated`; detached at `SessionEnded`), and gives it the command
history (`CommandQueue.History`), the mod-set digest and the setting. The
runtime sets `MultiplayerDesync.Resync`: it notes the request (it is called
from inside `Poll`), then after the poll leaves the session and joins again
with its number and rejoin token, through the coordinator's address (a mesh
coordinator or the game's creator through the lowest-numbered other player it
hears whose hash was right, who coordinates once it has left). Refused as busy (the others are
still dropping its old session), it tries again every 2 s, ten times. It
returns false, and the player is told to leave and join again, on a server
(always the reference) or with nobody to rejoin through. The setting is
the Settings screen's General tab, "Save this city when it goes out of sync"
(#451); changing it during a game counts from the next desync.

**Limits.** A desync is named by section, not by entity or field (comparing
the saved states goes further). The hash is not cryptographic: it catches
bugs, not cheaters; a peer that sends different inputs to different peers
shows up as a desync.

Code: `Core/Multiplayer/StateDigest.cs`, `DesyncJudge.cs` (plan, section
sets, judge, strikes), `DesyncTracker.cs`, `DesyncReport.cs`;
`Simulation/Multiplayer/MultiplayerHash.cs`, `MultiplayerDesync.cs`;
`UI/MultiplayerDesyncHooks.cs`. Tests: `DesyncDetectionTests` (pure: the
plan, the judge, the tracker, the report, the message, and whole mesh and
server sessions on the in-memory network) and `MultiplayerHashTests` (Unity:
two worlds, one changed out of band; the section hashes name its system).

## Same content for everyone

A multiplayer game runs the same simulation on every machine, so every
player must run exactly the same content as the coordinator (#377; in a
server game, the server). A game does
not start, and a join is refused, unless every player has:

- the same **game version**, plugin APIs and **command layouts**
  (`CommandCodec.Schema.Fingerprint()`: the same packages on another build
  of the game may still encode commands differently);
- the same **packages**: the game's own (`core.*`) and the enabled community
  ones, by id, version and **content hash**. The content hash covers every
  file of the package, so Lua plugins, rulesets and assets are covered too,
  and a folder edited locally or a git package at another commit differs
  even at the same version number;
- the same **C# plugins**: the same assemblies (`TrustedCode.Hash`), and run
  on both sides or on neither. A player who has not allowed (#368) a C#
  package the coordinator runs cannot join until they allow it, or the
  coordinator plays without it.

The coordinator's set is the reference. The refusal screen lists every
difference in words, with what to do: install a missing package (from the
repository or the git address and commit the coordinator installed it from,
when known), install the coordinator's version or copy, switch an extra
package off on the Content page, allow or take back a C# permission, or
install the same game version as the coordinator.

**How.** The multiplayer menus fill the session's `LocalIdentity` with
`MultiplayerContent.Fill(identity, UserSettings.Current.LastSetup.EnabledMods, errors)`
(Scripting) before hosting or joining; false means this machine's own set
cannot be resolved, and the errors say why. It sets:

- `GameVersion`: the build's `BuildInfo.Handshake`, its version and commit
  (`0.1.0-alpha+1a2b3c4`, issue #1008), which the session compares first
  (refusal `GameVersionMismatch`). Two builds of different code may simulate
  differently even with the same packages and command layouts, so two alpha
  builds from different commits do not play together; the LAN list and
  "Content before joining" compare the same text;
- `ModSetDigest`: the bytes of a `ModSetDigest` of the set a multiplayer game
  loads here: every `core.*` package and the enabled community ones
  (`MultiplayerContent.Requests`), resolved like a new game, with each C#
  package's code hash and whether it would run here (signed by a trusted key,
  allowed, and a build that can load C#), where each package came from
  (`ModSetSources.Lookup` over `repositories.toml` and `git-sources.toml`),
  and the command schema fingerprint. A set too large for the handshake's
  64 KiB (several hundred packages) is refused before connecting;
- `CheckModSet`: `ModSetHandshake.Check(mine, theirs)`, run by the
  coordinator on each Hello. It reads both digests (a joiner's that cannot
  be read counts as another game version), compares them with
  `ModSetMatch.Compare(coordinator's, joiner's)` and returns null on a match, else the
  refusal text (`ModSetMismatch`).

A multiplayer game must then start with exactly that set:
`GameContent.StartGame(MultiplayerContent.Requests(installed, enabledMods), ...)`
on the coordinator; the others load its save, which records the same set.

**The refusal.** `ModSetMatch` gives structured differences (`GameVersion`,
`PluginApi`, `CommandSchema`, `Unreadable`, `Missing`, `Extra`,
`OtherVersion`, `OtherContent`, `CodeDiffers`, `CodeAllowed`), each with the
facts (id, both versions, the coordinator's source, who runs the code). The
sentence (`ModSetDifference.Message`) is made where it is shown, so the
coordinator sends facts, not its own language: `ModSetRefusal.Encode` writes
them as short lines (`osmodset1`, then e.g. `M a.metro 2.1.0 r https://...`,
`V b.trams 1.2.0 1.1.0 g <address> <commit>`, `N 12` for those that did not
fit) within 500 bytes (the protocol's refusal text is 512 at most). Sources
are dropped first when room runs short. The joiner reads them with
`ModSetRefusal.TryDecode`, which checks every field again (ids, versions,
addresses through the repository and git address checks), skips unknown
lines and never throws.

**The refusal screen** (`UI/Menu/ModSetRefusalView.cs`). When a join ends
with `SessionEndReason.Refused`, the multiplayer notices
(`UI/MultiplayerNotices.cs`) show it with the session's end text:

```csharp
if (ModSetRefusalView.IsContentRefusal(endText))
    ModSetRefusalView.Show(root, endText, openContent: OpenContentPage, closed: BackToMenu); // your own two callbacks
```

`root` is any UI document's root; `openContent` (optional) opens the Content
page and leaves the button out when null; `closed` runs when it is closed.
`Build(...)` returns the same element without adding it. It shows a heading,
one line per difference in this player's language, "Copy the list" (so
addresses can be pasted), "Open the Content page" and "Close". It also turns
the session's own `GameVersionMismatch` refusal into words, and shows any
other refusal's text as it is.

- **Content hash** (`ModContentHash`): SHA-256 over one line per file (its
  SHA-256 and its path, sorted), as signing lists files, without
  `signature.toml`. A folder package hashes as it would be packed (no `.meta`,
  no `.git/`), so a packed and an unpacked copy of the same files match, and
  so do a signed and an unsigned one.
- **Bytes** (format 2, little-endian): `OSMS`, the format byte, the game
  version, the APIs, the command schema fingerprint, then per package (sorted by id) its id, version, name,
  flags (has code, code runs), content hash, code hash and source. Every
  length and count is bounded (1 MiB in all, 4096 packages, texts capped),
  ids and versions are checked, a source address that fails the repository or
  git address checks is dropped, trailing bytes are refused. `TryRead` never
  throws. Only a newer game writes another format, so a digest that cannot be
  read should be refused as "another game version".
- **Cost.** Hashing reads every file of the set once: the base game's 43
  packages are about 80 MB in 1,239 files, about 0.65 s the first time
  (.NET 8 on a desktop; Unity's Mono is slower). File hashes are then
  remembered per path by size and last write time
  (`ModContentHashCache.Shared`; a packed `.osmod` is one entry, checked by
  its own size and time), so a digest at each later join costs
  a directory listing and one stat per file: about 0.1 s for the base game.
  An edit that keeps both size and time is not noticed until the game
  restarts. The digest is about 85 bytes per package (3.6 KB for the base
  game), more for packages with C# code or a source address.

Code: `Assets/OpenSquare/Core/Modding/ModSetDigest.cs`,
`ModSetMatch.cs` and `ModSetHandshake.cs` (the check and the refusal text);
`Assets/OpenSquare/Scripting/MultiplayerContent.cs`;
`Assets/OpenSquare/UI/Menu/ModSetRefusalView.cs`. Tests in
`ModSetDigestTests`. Before a join, the join card shows which of the game's
packages a player lacks ("Content before joining" above, #587).

## AI cover

A player who drops out of a live game keeps their place: the game runs
their municipality or co-op role until they come back (#376).

- **While they are away** they keep every office they hold, but the game
  acts in it, as it does in an office nobody holds in co-op: the office AI
  does its monthly duties with their seat's powers (a treasurer borrows when
  the city is overdrawn), and if they are the mayor the AI mayor governs by
  their party's line and promises and decides the matters waiting for the
  mayor before they lapse. The AI does not reshuffle their team. Everyone
  sees "Player N dropped out: the game runs ... until they return" on the
  timeline.
- **What they left in flight.** Their open proposals carry on through
  politics as usual. Their commands that reach the shared stream after the
  drop is applied are refused on every machine, never applied.
- **When they return** they take back exactly the offices they still hold
  ("Player N is back as ..."). An office they lost meanwhile by the rules
  (an election, a dismissal) stays lost, and whatever the game decided while
  covering stays.
- **Saves.** A game saved mid-drop loads with the same players covered.

**For the session code.** Drops and returns change the simulation, so they
go through the command stream like everything else, but nobody sends them
over the network (a command decoded from a peer always carries its sender
as issuer, never the rules). They come from the session's own turn
entries: when `TryRunTick` gives `PlayerDropped(P)` for a tick, every
machine queues `PlayerDroppedCommand(P)` from the rules for that tick (the
runtime, with `CommandQueue.EnqueueFromTurn(command, GovernanceActors.Rules)`,
which bypasses the outgoing hook), and likewise
`PlayerReturnedCommand(P)` for `PlayerReturned(P)` (once P has loaded the
current state and is back in sync). So every machine applies them at the
same tick. A copy with any other issuer is refused by the command itself.
The payload is one `int` field, `Player`.
A drop of a player who already dropped, or a return of one who did not,
changes nothing. Code: `Commands/MultiplayerCommands.cs`,
`Core/Politics/Governance/GovernanceCover.cs`; the rules are in
[GOVERNANCE.md](GOVERNANCE.md#ai-cover); tests in `GovernanceCoverTests`.

## Co-op roles

In co-op several players share one municipality's government, each in an
office (mayor, treasurer, transport manager...; [GOVERNANCE.md](GOVERNANCE.md)).
Each player sees the panels and hears the advisors of their own role
(#375). Nothing here changes the simulation: it is what one machine shows
its player, read from the offices every machine holds alike.

**When it applies.** A game is co-op when a government runs and either the
game runs vacant offices (`VacancyPolicy.Ai`, set by the co-op lobby) or
another person holds or runs an office. Otherwise (single player, or no
government yet) everything is shown and heard exactly as before.

**The toolbar and the panels.**

- A tool outside the player's offices stays greyed, as before
  ("not your office's"); in co-op its tooltip also names who holds it:
  "Bus line (not your office's: Player 3 (Public transport manager))", or
  "run by the game" for an office nobody holds.
- A panel that needs no permission to open but belongs to an area (the
  budget and economy panels are finance's, the politics panel is
  politics') still opens, to look, but its button is dimmed and its tooltip
  names whose it is; the budget and economy panels also say so in a line
  under their header (`CoopRoles.PanelNote`). Its controls are refused by
  the command check like any other.
- **Names.** Players are named as they chose in the lobby: `PlayerNames.Use(lobby)`
  when a game starts and `PlayerNames.Clear()` when it ends; `GovernanceText.Who` (team panel, timeline, tooltips) asks
  `PlayerNames.Of`, which falls back to "Player N". Names are display only
  (bounded, control characters and `<` `>` replaced), never simulation
  state, so they may differ between machines.
- Toolbar groups that are wholly another role's move to the end of the
  toolbar, set apart by a line; the player's own groups and everyone's
  (cameras, statistics, the team) keep their place.
- The toolbar is rebuilt when offices change hands: the HUD compares
  `CoopRoles.Signature` (who holds which office, delegations, the vacancy
  rule, who dropped out) four times a second, so appointments, dismissals,
  elections and AI cover show at once.

**The advisors.** Each advisor's advice goes to the role that can fix it
(`CoopRoles.Hears`, called by `AdvisorSystem` through `AdvisorBoard.Run`'s
route):

- A player hears advice they can act on: each check names the permissions
  that fix what it found (`CoopRoles.FixersOf`: a deficit is taxes, fees or
  loans; crowded buses are `transport.lines`; snow on the roads is the winter
  service, `services.level`; a department over its share is
  `finance.budget`; approval, decisions and promises are `politics.decide`).
  A check not in the table (a mod's) goes by its area.
- **The mayor** (whoever acts as the head office) answers for the whole
  town, so they also hear what no person can fix (an office the game runs,
  a teammate who dropped out, the general advisor), and advice a teammate
  is responsible for once it gets serious (severity 2 and up), with a line
  naming who is responsible. Below that it stays with the teammate, so the
  mayor's timeline is a summary, not a copy of everyone's.
- Everyone else hears only their own.
- Mutes are still each player's own and win over routing: a muted advisor
  is not evaluated at all on that machine.
- Advice dropped by routing is forgotten, so it is posted as news as soon
  as it reaches the player (they took the office, or it got serious).

Code: `Core/Politics/CoopRoles.cs` (pure), `Core/Advisors/AdvisorBoard.cs`
(`AdvisorRoute`, `AdvisorHearing`), `Simulation/Advisors/AdvisorSystem.cs`,
`UI/Hud/Hud.Submenus.cs` (toolbar order, dimming and tooltips),
`UI/Economy/EconomyPanels.cs` (the panel line), `Core/Politics/PlayerNames.cs`;
tests in `CoopRolesTests`. `PlayerNames.Use` is called when the lobby
starts the game (`LobbySession.Begin`), and the names go back to "Player N"
when the session ends (`LobbySession.End`, called by the runtime). Still to
do: a panel line in other panels when one becomes another role's (today only
the budget and economy panels can be).

### The players panel

In the city, the Players button (beside Chat, only in a multiplayer game)
opens a panel in the manage slot with one row per player (#451): a picture
(a person, or the game's when it covers for them), the name as the lobby
gave it, and what they hold, every office in every municipality ("Mayor",
"District manager, Old Town", "Treasurer, Hills"; "acting" for a vacant
office they run as appointer; "watching" for none). Badges say who
coordinates, who the game is waiting for, who is still joining, who is away
and who the AI covers (AI cover above); the round trip to each player shows
on mouse-over. A player who holds an office but has left the game is still
listed, as away. Offices come from the governments every machine holds
alike; who is connected or waited for is what this machine hears. The rows
are `PlayersRoster.Build` (pure, `Core/Multiplayer/PlayersRoster.cs`, tested
in `MultiplayerViewsTests`); the panel is `UI/MultiplayerPlayersHud.cs`,
refreshed twice a second while open and redrawn only when a row changes.

## Lobby

Before a game starts, its players meet in the lobby and the coordinator
says who runs each municipality (#374, #338). Both ways of playing mix in
one game: a municipality can be one player's, shared in co-op, an AI
mayor's, or left static.

**What it holds** (`LobbyState`):

- **The session kind.** `Mesh` (serverless, the default) or `Server` (a
  star: clients connect to a server that orders the turns; the server is a
  player's game or a dedicated instance with no player).
- **The players**, numbered 0 to 15 (the number is their actor id in the
  government): name (at most 32 characters, no control characters),
  connected, ready, and which one created the session.
- **The city's name** (#626): the city's own name as the new game set it
  (`LobbyState.CityName`, at most 100 letters, empty for the map's). The lobby
  screen shows it under the title, or the governed municipality's name when
  the city has none (`CityLabel`). A joiner gets it in the lobby's bytes
  (wire version 3, which added it).
- **The scenario** (#1414): the full id of the scenario to be played
  (`LobbyState.ScenarioId`, at most 128 characters), or empty for any game. The
  coordinator sets it (`LobbyChange.SetScenario`, which clears the ready flags).
  The lobby then offers that scenario's offices: the main town's with the
  companies the scenario adds, and in each neighbour the scenario gives a
  ruleset of its own, that ruleset's (`Scripting/ScenarioOffices.cs`;
  `LobbyRoles.List` and `StartProblems` take a neighbour's hierarchy as a
  function). In the lobby's bytes since wire version 4.
- **The municipalities**: the governed one (number 1 on the territory
  layer) and the neighbours that could be governed (2 to 254, with their
  names), and who runs each one nobody is seated in: `Static` (summed, as in
  single player; every neighbour's default) or `AiMayor` (simulated in full,
  issue #305). The governed one is never static.
- **The seats**: a player in a municipality, as its head (the mayor, the
  empty office id, whatever the ruleset calls it) or in an office of the
  ruleset's hierarchy (a co-op role; a territorial office with its district).
  A municipality with seats is run by people (`RunnerOf` gives `Humans`);
  offices nobody takes are run by the AI.

**The coordinator** edits the assignments. In a mesh game it is the
lowest-numbered connected player: the creator (player 0) at first, and when
they leave it passes by itself to the next lowest, with no vote and no
message of its own. In a server game it is always the server and never hands
over: a player's number, or `LobbyState.DedicatedServer` (-16), an actor that
is no player and holds no municipality or role.

**The rules.**

- A player holds one seat at most: one municipality, or one role in one.
  Seating a player again moves them. A municipality has one head.
- The coordinator admits players (`Join`, under `FreeNumber()`; a player who
  left comes back under their number, to their seat; never under a name
  another player holds, #1069 F40), removes them, seats and
  unseats them, and sets who runs empty municipalities. A player sets their
  own ready flag and name, leaves, and may give up their own seat.
- Any change of who runs what clears every ready flag.
- The game can start (`StartProblems(definition)` is empty) when: someone
  coordinates; a coordinator who is a player holds a seat (a dedicated server:
  at least someone is seated); every seated player is connected; every
  connected player but the coordinator is ready; and with the ruleset's
  hierarchy, every role exists, is playable, is not held ex officio, has a
  free place, and a territorial one names its district. People may be
  seated in a neighbour the lobby lists: it gets a government of its own
  when the game starts ("Neighbours governed by players" below, issue #442).
- **Above the town** (issue #1408). The roles list ends the main
  municipality's roles with the heads of the levels above it that the
  hierarchy marks playable (the regional president: `LobbyRoles.AboveTown`,
  labelled "Above the town: …"). Above the town only a level's head is
  seated, and only in the main municipality: one region over it, none for
  the neighbours (`SeatProblem`; at the start `LobbyStart` skips such a seat
  elsewhere). Nobody seated there: the game runs the region. What the seat
  gives: "Above the town" in [GOVERNANCE.md](GOVERNANCE.md#above-the-town).
  Since issue #1409 the seat is in the region's own government, over the
  main municipality and every neighbour governed by players: the player
  belongs to no town (`GovernanceSession.AboveTown`), acts in every member
  town with the region's powers only, and the players panel lists them
  with the region's office ([GOVERNANCE.md](GOVERNANCE.md#one-region-over-the-towns)).

**Changes are broadcast, not private.** Every peer keeps a copy of the
lobby and changes it only by applying `LobbyChange`s (`Join`, `Leave`,
`Remove`, `Rename`, `Ready`, `Seat`, `Unseat`, `SetFallback`,
`ListMunicipality`, `SetScenario`) in the same order:

1. A player sends their request to the coordinator. The network layer sets
   its `Issuer` from the connection it came from, never from the bytes.
2. The coordinator calls `lobby.Sequence(change)`: it checks the change
   (`Check`), stamps it with the lobby's `Revision` and applies it. A refusal
   comes back as an English reason (translate with `Translations.T`) and
   changes nothing.
3. The coordinator sends the stamped change to every peer, which applies it
   with `lobby.Apply(change)`; a change stamped for another revision is
   refused, and peers take stamped changes from the coordinator only.
4. A joiner gets the whole lobby (`Write`/`ToBytes`, read with
   `TryRead`). When a mesh coordinator drops, the next one says so
   (`LobbyChange.Leave(newCoordinator, old)`, which `Check` allows to exactly
   the player who coordinates once the old one is gone) and then sends the
   whole lobby to everyone, so peers that missed the old coordinator's last
   change agree again.

**Remove puts a player out** (#1069 F59). Applying `Remove`, every machine
tells its session (`ILobbyLink.Remove`, `LockstepSession.RemovePlayer`): each
forgets the player's rejoin check, so they cannot come back as that player.
The coordinator also puts them out: a star server says so and closes their
link; a mesh coordinator closes the link of one not yet playing, and drops one
who plays through the usual drop round. Until the session no longer hears
them, the coordinator does not admit them again and nobody shows their chat.
They can still join afresh, as a new player, if the game lets anyone in
(a password keeps strangers out).

Once the game runs, the lobby is done: changes of who holds what go through
the command stream (appointments, AI cover, `GovernNeighbourCommand`).

**The neighbours.** A lobby made in the menu does not know the map yet,
so it lists only the governed municipality; one choice covers every
neighbour it does not list (`NeighbourFallback`, set with
`LobbyChange.SetFallback(by, 0, runner)`): simulated as a whole (the
default, as in single player) or an AI mayor each. Neighbours it does list
keep their own choice. The coordinator lists the map's neighbours one by
one (`LobbyChange.ListMunicipality(by, number, name)`, 2 to 254, a name of
at most 100 characters; listing one again renames it; it starts with the
default runner, so listing alone changes nothing): the screen's "List a
neighbour" takes the loaded map's next neighbour, or with no map yet the
next number. A listed neighbour then has its own runner, or players seated
in it.

**Neighbours governed by players** (issue #442). Each neighbour with seats
gets a `GovernanceState` of its own when the game starts, under the same
hierarchy as the governed municipality: its head (a player, or the AI when
only roles are seated) and its roles, the AI running offices nobody holds
when it is shared (`LobbyStartPlan.NeighbourSeats`,
`LobbyStart.ApplyToNeighbourGovernments`, after `ApplyToGovernance`, on the
coordinator's machine as the rest of the seating; a neighbour the map does
not have is skipped and reported as `player:@number`). Its land becomes
fully simulated like an AI mayor's (`GovernNeighbourCommand`). Each player
seated there belongs to it (`GovernanceSession.MunicipalityOf`): their
commands are checked against its government and paid from its own budget,
its politics holds its own votes and elections, and the team panel, the
toolbar's greying, the budget and politics panels, the advisors and the top
bar follow it (`GovernanceSession.Local`, `LocalMunicipality`). The governments and who
sits in them come with the save ([GOVERNANCE.md](GOVERNANCE.md), "One
government per municipality"), so joiners get them like the rest.

**Bytes.** The lobby (format 2, little-endian): `OSLB`, the format byte, the
session kind, the server's number, the revision, the neighbours' default;
the players (at most 16: number, name, flags), the municipalities (at most
254: number, name, who runs it), the seats (at most 16: player,
municipality, office, district). Strings are a 16-bit byte length and
strict UTF-8, bounded (names 32 characters, municipality names 100, offices
64). Reading checks the whole result (numbers in range and unique, seats of
known players in known municipalities, one seat each, one head each) and
throws `InvalidDataException` for anything else; `TryRead` never throws. A
change (`LobbyChange.Write`/`Read`) is its own format byte, kind, issuer,
revision and fields, bounded the same way.

**Over the session.** Lobby messages travel as the session's opaque Lobby
bytes (`SendLobby`, `LobbyReceived`, whose sender the session sets from the
connection): a kind byte (`LobbyEnvelope`: `Request`, `Applied`, `Full`,
`Start`, `Reopen`, `NeedFull`), then a change or a whole lobby. Anything
malformed, or with bytes left over, is dropped. `LobbyController` runs it on
each machine:

- A player's request (`controller.Request(change)`, issuer set to the local
  player) is checked against their copy and sent; only the coordinator acts
  on it, with the sender as issuer whatever the bytes say, and sends the
  applied change to everyone. Peers take `Applied`, `Full`, `Start` and
  `Reopen` from the session's coordinator only; one whose copy cannot apply
  a change asks for the whole lobby (`NeedFull`). A request to mark someone
  else as gone is dropped: a player says only that they themselves left,
  and others' leaves come from the coordinator's own roster (`Poll`), or
  player 1 could mark player 0 gone and take the lobby over (#498).
  `NeedFull` is answered at most once a second
  (`LobbyController.FullAnswerEveryMs`; asks meanwhile wait for the next),
  and a star server passes on each client's lobby bytes only up to 64 KiB
  at once, refilled 16 KiB a second, each message counting at least 64
  bytes (`NetRateBudget`; a client's requests are tens of bytes).
- `Poll()` (once a frame) on the coordinator follows the session's roster:
  it admits each player the session knows and the lobby does not (their
  Hello name, or "Player N"), marks the ones it no longer hears as gone
  (leaves first, so after a mesh hand-over the new coordinator is the
  lobby's too), and after any such change or taking over sends its whole
  copy.
- `LockstepLobbyLink` wraps a `LockstepSession` (`ILobbyLink`: kind, local
  player, coordinator, members, send, received), mapping the session's "no
  player" (a dedicated server) to `LobbyState.DedicatedServer`.

**The runtime's one call.** Once a session is up, the runtime calls
`LobbySession.OpenOver(session, playerName, created)` (`created`: this
machine made the session; it creates the lobby, its player seated as mayor,
or an empty one on a dedicated server). The lobby screen (`UI/Menu/LobbyScreen.cs`)
then opens by itself over the menu and polls the controller every frame.
`LobbyScreen.LeaveSession` is what its Leave button does (set it to leave
the session; by default it only closes the lobby), and `LobbySession.End()`
goes back to single player when the session ends (local player 0, vacancy
rule and player names back to their defaults).

**The screen.** The scenario, or "Any game" (a list for the coordinator;
picking one also lists the neighbours it gives rules of their own, and the New
game page then opens on it); the players, each with their badges (coordinator, away,
ready) and role: watching, the mayor, or one of the ruleset's playable
offices of the municipality's level (the coordinator picks from a list),
a territorial office in one district, or the head or a role of a listed
neighbour, with Remove; the neighbours' default, then each listed neighbour
with its own runner (or "players"), and "List a neighbour"; your name; Ready (the others) or "Choose the game and start" (the
coordinator, enabled once `StartProblems` is empty, which it lists). Offices
come from the default hierarchy (`core.rules/generic`, else the built-in
minimal one): the ruleset is chosen with the game, after the lobby. The list
is `LobbyRoles.List` (pure, tested in `MultiplayerViewsTests`).

**Territorial roles** (#451). A territorial office (the generic ruleset's
district manager) is listed once per district of the governed municipality:
"District manager, Old Town". With a map loaded those are its districts by
name; every district someone is already seated in stays listed; and the
lowest number no district has yet is offered too ("District manager,
district 2"). Districts are drawn in the game and take the lowest free
number, so that is the next district drawn: before a map is loaded the list
offers district 1, then 2 once someone serves 1, and so on. The seat carries
the district (`LobbySeat.Territory`), and the game start seats the player
there (`LobbyStart.ApplyToGovernance`). The office's free places count per
district, as in the game. Neighbours list no territorial offices: their
districts are not known to the lobby.

**Company roles** (#1410). The hierarchy's organisations (the town's
transport company, a transit concessionaire, a utility concessionaire: [GOVERNANCE.md](GOVERNANCE.md#organisations))
list their playable offices in a section of their own, after the town's
offices and districts and the roles above the town, before the neighbours, named with the company: "Chief executive, Transit
concessionaire" (`LobbyRoles.Companies`). Seated, the player runs what
the company owns (its lines, its fleet, the networks it holds) and nothing
else; the town's offices no longer act on it meanwhile. A company nobody
takes is run by the town as before. The town's own company's head is
appointed by the mayor, so in the game the mayor may also appoint or
dismiss them from the team panel.

**Starting the game** (decision: starting a game is joining from a
snapshot):

1. The coordinator presses Start: `controller.StartGame()` freezes the
   assignments (players may still come and go) and sends `Start` with the
   lobby. On every machine `GameStarting` fires once, and `LobbySession`
   takes the plan (`LobbyStart.Plan(lobby, localPlayer)`, then
   `ApplyToSession`: the local player and vacancy rule; and the lobby's
   names for the interface). The coordinator also arms it
   (`LobbyStart.Arm`).
2. The coordinator chooses the game on the menu's New game or Load page as
   usual (a banner says so; "Back to the lobby" sends `Reopen` and disarms).
   While armed, the game loads exactly the content set compared at the
   handshake: `GameContent.StartGame(MultiplayerContent.Requests(installed,
   GameFlow.MultiplayerMods()), ...)` for a new game and for a save alike
   (`GameFlow.MultiplayerMods` defaults to the Content page's choice; the
   runtime may set it to what it hashed).
3. When its government starts (`GovernanceSystem.Begin`), the armed plan
   seats it (`LobbyStart.ApplyToGovernance`: the coordinator as
   `GovernanceState.Host`, the lobby's head or the AI, then each role by
   player number; a loaded save's offices are reassigned too), and the
   neighbours the lobby gave AI mayors become fully simulated: one
   `GovernNeighbourCommand(number, true)` from the rules each
   (`LobbyStartPlan.NeighboursToGovern(map's neighbours)`).
4. The others wait ("Waiting for ... to start the game") and join from its
   save exactly as a join in progress (#373): offices, neighbours and all
   come with it. A player who joins later gets `Start` with the current
   lobby, watches, and can be appointed in the game.

**A game that already runs.** A dedicated server, or a host whose game
comes from the command line (`-osload`, `-osnewmap`), has its city before
its lobby starts. It is still alone in it (joiners get its save only once
the lobby started), so when the lobby starts there the plan seats the
running government at once (`LobbyStart.ApplyToGovernance`) and the
neighbours are queued as `GovernNeighbourCommand`s from the rules
(`LobbySession.TakeOverNeighbours`, set by `GovernanceSystem`), which the
runtime applies before it sends the first save.

**On a dedicated server** nobody can assign roles, so the lobby does
(`LobbyController.AutoSeat`, on by default): the lowest-numbered connected
player who may head (on a server with an admin secret, an admin: "Who may
join") becomes the governed municipality's mayor, and everyone else
watches until the mayor appoints them in the game. A mayor who leaves before
the start makes way for the next player; coming back does not take the job
back. Ready flags are not asked for (the game already runs; players join
it as they come), so the lobby may start as soon as someone is seated, and
the runtime's retry each second starts it then. The pace and weather
(`GovernanceState.Host`) go to that mayor, since the server plays no one.
The same rule on every run: the order of player numbers decides.

**A seating plan for a dedicated server** (#448): `-osroles` says at start
who gets which office (`DedicatedSeating`, set as `LobbyController.Seating`).
Its value is the plan itself when it has an `=`, else a file of it (16 384
characters at most). Entries are `who=what`, separated by commas,
semicolons or lines; a line starting with `#` and a space is a comment:

```text
# roles.txt
Ana=mayor
Rui=treasurer
#3=transport
Eva=watch
```

- `who` is a player's name as they give it (matched ignoring case) or a
  slot: `#1` is the first player number, as the lobby shows it ("Player 1").
  A slot's entry wins over a name's.
- `what` is `mayor` (or `head`: the head of the governed municipality,
  whatever the ruleset calls it), `watch` (never seated by the lobby), or an
  office id of the ruleset (`treasurer`; lower-case, as in the ruleset's
  `offices`).
- A mayor entry seats only an admin on a server with an admin secret.
- Each player who comes and matches an entry is seated there; a seated
  player who leaves before the start is unseated, and seated again on coming
  back. When the plan names a mayor, nobody becomes mayor by coming first,
  and the server's lobby does not start until that mayor is seated (logged
  as "the lobby cannot start yet"); other planned players are seated as they
  come before then. When it names none, the first connected player with no
  entry is mayor, as without a plan.
- A plan with a wrong entry (no `=`, a slot outside 1 to 16, a name over 32
  characters, two mayors, someone named twice, an office id that is not
  well formed, more than 64 entries) stops the server at start with the
  reasons. An office id the ruleset does not have, or that cannot be played,
  is skipped when the game seats the government (`LobbyStart.ApplyToGovernance`):
  that player watches. Territorial offices are not planned (they need a
  district); they are given in the game.
- Only the lobby before the start: players who join a game already started
  watch, and the mayor appoints them in the game, as before. Names are not
  checked: anyone may join under any name, so use a plan on servers whose
  players you know. Tests in `DedicatedSeatingTests`.

**Elections and god mode in multiplayer.** `GovernanceSystem` gave the
head office to each machine's local player at the first tick and after each
election, which would differ per machine. With a lobby plan it uses the
lobby's head instead (`LobbySession.ElectionPlayer`, the same on every
machine); with an AI head elections move no person. The god-mode state
office goes to the head if a person, else the coordinator
(`LobbySession.GodModePlayer`), set as the government starts
(`GovernanceSession.NextGodMode`) so the lobby's other seats survive its
election. In a god-mode game the lobby also offers the state's sector
ministers (transport, telecoms, energy; issue #1413) as roles of the
governed municipality: `LobbyRoles.List(..., godMode)`, `SeatProblem` and
`StartProblems` take the lobby screen's guess (the running game's god
mode, else the god-mode cheat of the coordinator's last new game), and the
game start seats a minister only if the game really is in god mode
(otherwise that player watches, reported as skipped). Each player acts as
the state through their own office ([GOVERNANCE.md](GOVERNANCE.md#god-mode-ministers)),
and the town's requests to the state wait for the minister of their sector
(else the head of government) to answer them with `AnswerLobbyCommand`, a
command like any other, so every machine grants or refuses alike; who
answers a waiting request is in the politics save.
`GovernanceSystem.Begin` also restores the
plan's local player, since tearing down a world on the way
(`GovernanceSession.EndGame`) resets it. Single player is unchanged: with no
plan, both are the local player as before.

Single player calls none of this; a one-player lobby
(`LobbyState.SinglePlayer`) plans exactly the single-player defaults.

## Chat

Players talk in text (#805), in the lobby, while they wait for the
coordinator's game, and in the city.

**Never part of the simulation.** A message is not a command: it takes no
turn, applies at no tick, is not saved and is not hashed, so it cannot cause
a desync. A message goes to the machines its sender is linked to at that
moment, so a joiner sees only what is said once it is linked (in a mesh, to
each peer in turn); a rejoin
(a resync included) starts with an empty chat. The log keeps the last 100
lines (`ChatLog`).

**Over the session.** A message travels in the session's existing Lobby
message, as lobby bytes of kind `LobbyEnvelopeKind.Chat` (7): the kind, a
16-bit length and that much strict UTF-8, at most 600 bytes, nothing after
(`ChatWire`). The protocol is unchanged. The sender is the connection's
player (a star server stamps it, within its relay budget, "Lobby"); the
bytes name nobody. `LobbyController` sends (`Say`) and receives; a
dedicated server passes messages on and cannot say any.

**Network input is untrusted**, so every listener does for itself what an
honest sender already did:

- **Text** (`ChatText.Clean`): one line of at most 200 characters (UTF-16
  units). Control characters, bidirectional marks, overrides and isolates,
  and other invisible format characters and fillers are removed (the zero
  width joiner and non-joiner stay: some scripts and emoji need them),
  unpaired surrogates too; runs of spaces and line breaks become one space,
  and at most 8 combining marks stack in a row. A message with nothing left
  to read is dropped. Names are cleaned the same way (32 characters).
- **Rate:** a player may say 5 messages at once, then one a second ("You are
  sending messages too fast"). A listener shows up to 10 at once from one
  sender, then two a second, and drops the rest.
- **Who:** only players the lobby or the session knows. A line from anyone
  else, or an echo of one's own, is dropped.
- **Display:** plain text, with rich text off (`enableRichText = false`), so
  markup shows as typed.

**Names and roles.** Each line reads "Name (role): text". Both come from what
the listening machine holds when the line arrives, never from the sender:
the name from the lobby, the role (`ChatRoles.Of`) from the lobby's seat
before the game runs, then from the offices the player holds in their
municipality's government (the head's first), or "Watching".

**The screens** (`UI/ChatView.cs`): in the lobby and under the "waiting for
the coordinator" banner (`LobbyScreen`); in the city, the toolbar's Chat
button opens a panel in the manage slot (`UI/Hud/ChatHud.cs`; Enter sends,
Esc leaves the field, and game keys stay quiet while typing). With the panel
closed, the latest line another player wrote shows for 8 seconds in the
multiplayer notice line.

**Muting** (#805). In the chat field, `/mute Name` hides that player's lines on
this machine and `/unmute Name` shows them again (`ChatMute`, `ChatLog.SetMuted`;
the name as the lobby shows it, without case; the lines are not kept while
hidden). Nothing is sent to anyone, and a mute lasts for the session.

**One name, one player** (#1069 F40). Names are compared without case, without
what does not show (format characters, runs of spaces) and after compatibility
normalisation (NFKC, `LobbyState.NameKey`). The lobby refuses a `Rename` to a
name another player holds, connected or not ("Another player already has that
name."), and a name with invisible characters; the coordinator admits a second
"Ana" as "Ana 3" (`LobbyState.FreeName`). A private message or a mute picks
the player by number: the one whose line was clicked, while the field still
names them; a typed name that more than one player matches is refused ("click
one of their lines instead"), never sent to the first.

**Private messages** (#805). Click another player's line, or type `/w Name text`
(also `/msg`, `/whisper`; a name with spaces goes in double quotes), to say
something to that player alone. The line is marked "private" in italics for
both of you, and a muted player's private lines are hidden like the rest. On the
wire it is its own lobby kind, `PrivateChat` (8): the kind, the one player it is
for, a 16-bit length and strict UTF-8 (`ChatWire.WritePrivate`). A mesh sends it
over the link to that player only (`ILobbyLink.SendTo`, `LockstepSession.SendLobbyTo`);
a star server passes it on to that player alone and not to the others. Builds
without this kind drop it, so it never shows there as a public line. The sender
is still the connection's player, and the addressee must be in the lobby.

**Not yet:** per-municipality messages, a key that opens the chat, and M12's HUD
layout for it.

Code: `Core/Multiplayer/Chat.cs`, `LobbyController.cs`. Tests: `ChatTests`
(cleaning, the bytes, roles) and `LobbySessionTests` (a mesh and a dedicated
server on the in-memory network).

**Still to do.** Territorial roles in a dedicated server's seating plan
(`-osroles`). What a neighbour shares with
the main municipality on purpose (one economy of households and firms, one
map) is in [GOVERNANCE.md](GOVERNANCE.md#one-government-per-municipality).

Code: `Core/Multiplayer/LobbyState.cs`, `LobbyChange.cs`, `LobbyWire.cs`,
`LobbyStart.cs`, `LobbyController.cs` (`ILobbyLink`, `LobbyEnvelope`),
`LobbyLinks.cs` (`LockstepLobbyLink`, `LobbySession`);
`UI/Menu/LobbyScreen.cs`; `Scripting/GovernanceSystem.cs`; `UI/GameFlow.cs`
(the content set). Tests: `LobbyStateTests`, `LobbyControllerTests` (a
stand-in network), `LobbySessionTests` (real sessions on the in-memory
network, mesh and dedicated server).
