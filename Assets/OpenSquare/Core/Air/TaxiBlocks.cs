using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>One block a plane's taxi route claims (issue #955), and where along the route's path it is near it, metres.</summary>
    public readonly struct TaxiClaim
    {
        public readonly int Block;

        /// <summary>The first and last distance along the path at which the plane is near the block.</summary>
        public readonly double From, To;

        public TaxiClaim(int block, double from, double to)
        {
            Block = block;
            From = from;
            To = to;
        }

        public override string ToString() => $"block {Block} {From:0.#}–{To:0.#} m";
    }

    /// <summary>
    /// A plane's way on the ground as blocks (issue #955): for a plane taxiing
    /// in, the blocks from the runway exit to its stand along its taxi-in path,
    /// and where it waits clear of the runway (<see cref="ExitStop"/>); for a
    /// plane leaving, the blocks its pushback sweeps and those of its taxi-out
    /// path to the holding point. Derived from the plane's airport, runway,
    /// direction, stand and type, so never saved.
    /// </summary>
    public sealed class TaxiRoute
    {
        internal TaxiBlocks Blocks;
        internal bool Outbound, FromA;
        internal int Stand, Runway;
        internal AircraftType Type;

        /// <summary>The blocks along the taxi-in or taxi-out path, in the order they are reached.</summary>
        public readonly List<TaxiClaim> Claims = new List<TaxiClaim>();

        /// <summary>Leaving: the blocks the pushback sweeps (held, with <see cref="Claims"/>, from the pushback's start).</summary>
        public readonly List<int> PushBlocks = new List<int>();

        /// <summary>Taxiing in: how far along the taxi-in path the plane is clear of its runway, where it waits for the way to its stand, metres.</summary>
        public double ExitStop;

        /// <summary>How far past a block's <see cref="TaxiClaim.To"/> the plane lets it go (its tail is clear), metres.</summary>
        public double Release;

        internal bool Fits(TaxiBlocks blocks, Aircraft a, bool outbound) =>
            ReferenceEquals(Blocks, blocks) && Outbound == outbound && FromA == a.FromA && Stand == a.Stand && Runway == a.Runway && ReferenceEquals(Type, a.Type);
    }

    /// <summary>
    /// A runway as shared ground (issue #955): who is on it from the ground
    /// side, and when it will be clear. It is held by a plane lining up or
    /// rolling for take-off, by one landing until it has turned off clear of
    /// the runway, and by a plane taxiing across it. Read live (the planes'
    /// phases and places as they are), so the answer holds within a step:
    /// the go-around (a landing whose runway is not clear in time) reads
    /// <see cref="FreeAt"/>. Times are seconds of <see cref="AirTraffic.Clock"/>.
    /// </summary>
    public sealed class RunwayBlock
    {
        readonly TaxiBlocks m_Owner;

        /// <summary>The runway's index in its airport.</summary>
        public readonly int Runway;

        internal RunwayBlock(TaxiBlocks owner, int runway)
        {
            m_Owner = owner;
            Runway = runway;
        }

        /// <summary>No plane is on the runway (lining up, rolling, landing, turning off) or crossing it.</summary>
        public bool IsFree => m_Owner.RunwayFreeAt(Runway, null) <= 0;

        /// <summary>As <see cref="IsFree"/>, leaving <paramref name="except"/> out (the plane asking).</summary>
        public bool IsFreeFor(Aircraft except) => m_Owner.RunwayFreeAt(Runway, except) <= 0;

        /// <summary>
        /// When the runway will be clear, seconds of <see cref="AirTraffic.Clock"/>:
        /// <paramref name="now"/> when it is free, later while planes are on
        /// it (each at taxiing or its take-off and landing speeds, as planned),
        /// <see cref="double.PositiveInfinity"/> while a plane on it is waiting
        /// to turn off (the runway exit is taken) and cannot say when.
        /// </summary>
        public double FreeAt(double now) => now + m_Owner.RunwayFreeAt(Runway, null);

        /// <summary>As <see cref="FreeAt"/>, leaving <paramref name="except"/> out (a landing plane asking about its own runway).</summary>
        public double FreeAtFor(double now, Aircraft except) => now + m_Owner.RunwayFreeAt(Runway, except);

        /// <summary>Whether the runway will be clear by <paramref name="when"/> (as <see cref="FreeAt"/> from <paramref name="now"/>).</summary>
        public bool IsFreeAt(double now, double when) => FreeAt(now) <= when;
    }

    /// <summary>
    /// An airport's taxiways, stands and runway crossings as blocks, as rail
    /// signalling has them (issue #955), so planes on the ground never taxi
    /// through each other. The blocks: the parallel taxiway cut into lengths
    /// of about <see cref="BlockM"/>; each stand's lead-in (from the stand to
    /// the taxiway); and for each runway the runway itself (<see cref="RunwayBlock"/>),
    /// its exit (where a landed plane waits clear of it) and its holding
    /// point. A plane claims every block it comes near (within
    /// <see cref="Reach"/> of its middle), and it moves only on blocks it holds.
    /// <para>
    /// No deadlock: a plane claims the whole way to its next waiting place at
    /// once (from its stand: the pushback and the way to the holding point,
    /// holding point included; from the runway exit: the way to its stand),
    /// and it never waits while holding a taxiway block, so the taxiway is
    /// only ever held by planes that are moving and will clear it. Two planes
    /// facing each other on one taxiway never meet: the second waits at its
    /// stand or at the runway exit until the first has passed. Landed planes
    /// waiting at the exit go first (they keep the runway clear); planes
    /// ready to push back go in turn by plane number, so no one waits for
    /// ever. Blocks are let go
    /// behind the plane as its tail clears them, as a train releases the
    /// blocks behind it.
    /// </para>
    /// <para>
    /// Deterministic and not saved: who holds and who waits for what is
    /// worked out again at the start of every step (<see cref="Begin"/>) from
    /// the planes' saved phase and place, in plane order; a plane taxiing in
    /// holds its way only once past its exit stop, so its place says what it
    /// holds. Plain C#.
    /// </para>
    /// </summary>
    public sealed class TaxiBlocks
    {
        /// <summary>The taxiway is cut into blocks of about this length, metres.</summary>
        public const double BlockM = 100;

        /// <summary>Kept clear around a plane beyond its own half size, metres.</summary>
        public const double ClearanceM = 20;

        /// <summary>A path is looked at every this many metres for the blocks it comes near.</summary>
        public const double SampleM = 5;

        /// <summary>A plane taxiing in that stands within this of its exit stop is waiting there, metres.</summary>
        const double AtStopM = 1e-6;

        readonly double[] m_TaxiAt;
        readonly double m_BlockLength;
        readonly double[] m_Lanes; // per stand: from x, z, to x, z
        readonly int[] m_Holder;
        readonly long[] m_Pending;
        readonly int[] m_PendingId;
        readonly RunwayBlock[] m_Runways;
        readonly List<Aircraft> m_Planes = new List<Aircraft>();
        readonly List<int> m_Group = new List<int>();
        readonly List<int> m_Near = new List<int>();

        /// <summary>The airport the blocks are of (rebuilt when it changes).</summary>
        public Airfield Airfield { get; }

        /// <summary>How many blocks the taxiway is cut into (0 without a taxiway).</summary>
        public int TaxiwayBlocks { get; }

        /// <summary>Every block: taxiway, then stands' lead-ins, then three for each runway.</summary>
        public int Count { get; }

        public TaxiBlocks(Airfield airfield)
        {
            Airfield = airfield ?? throw new ArgumentNullException(nameof(airfield));
            IReadOnlyList<FlightPoint> taxi = airfield.Taxiway;
            m_TaxiAt = new double[Math.Max(0, taxi.Count)];
            for (int i = 1; i < taxi.Count; i++) m_TaxiAt[i] = m_TaxiAt[i - 1] + taxi[i - 1].GroundDistanceTo(taxi[i]);
            double length = taxi.Count >= 2 ? m_TaxiAt[taxi.Count - 1] : 0;
            TaxiwayBlocks = length > 1e-6 ? Math.Max(1, (int)Math.Ceiling(length / BlockM - 1e-9)) : 0;
            m_BlockLength = TaxiwayBlocks > 0 ? length / TaxiwayBlocks : 0;

            m_Lanes = new double[airfield.Stands.Count * 4];
            for (int k = 0; k < airfield.Stands.Count; k++)
            {
                Stand s = airfield.Stands[k];
                FlightPoint from = s.Point;
                FlightPoint to = TaxiwayBlocks > 0 ? FlightPlans.Nearest(taxi, from, out _, out _) : from.Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -BlockM);
                m_Lanes[k * 4] = from.X;
                m_Lanes[k * 4 + 1] = from.Z;
                m_Lanes[k * 4 + 2] = to.X;
                m_Lanes[k * 4 + 3] = to.Z;
            }

            Count = TaxiwayBlocks + airfield.Stands.Count + 3 * airfield.Runways.Count;
            m_Holder = new int[Count];
            m_Pending = new long[Count];
            m_PendingId = new int[Count];
            m_Runways = new RunwayBlock[airfield.Runways.Count];
            for (int r = 0; r < m_Runways.Length; r++) m_Runways[r] = new RunwayBlock(this, r);
            Clear();
        }

        // ------------------------------------------------------------- the blocks

        /// <summary>The block of a stand's lead-in.</summary>
        public int StandBlock(int stand) => TaxiwayBlocks + stand;

        /// <summary>The block of a runway itself.</summary>
        public int RunwayBlockIndex(int runway) => TaxiwayBlocks + Airfield.Stands.Count + 3 * runway;

        /// <summary>A runway's exit: where a landed plane waits, clear of the runway, for the way to its stand.</summary>
        public int ExitBlock(int runway) => RunwayBlockIndex(runway) + 1;

        /// <summary>A runway's holding point: one departure waits there at a time.</summary>
        public int HoldBlock(int runway) => RunwayBlockIndex(runway) + 2;

        /// <summary>The runway <paramref name="runway"/> as shared ground; null for one the airport does not have.</summary>
        public RunwayBlock Runway(int runway) => runway >= 0 && runway < m_Runways.Length ? m_Runways[runway] : null;

        /// <summary>The plane holding a block now (by id), or 0.</summary>
        public int HolderOf(int block) => block >= 0 && block < Count ? m_Holder[block] : 0;

        /// <summary>How near a plane's middle a block is claimed, metres: half its larger size and <see cref="ClearanceM"/>.</summary>
        public static double Reach(AircraftType type) => (type != null ? Math.Max(type.Wingspan, type.Length) * 0.5 : 20) + ClearanceM;

        // ---------------------------------------------------------------- routes

        /// <summary>The plane's taxi route for its phase (cached on it; rebuilt when its airport, stand, runway, direction or type change), or null off the ground.</summary>
        public TaxiRoute RouteOf(Aircraft a)
        {
            bool outbound;
            switch (a.Phase)
            {
                case FlightPhase.TaxiIn:
                    outbound = false;
                    break;
                case FlightPhase.AtStand:
                case FlightPhase.Pushback:
                case FlightPhase.TaxiOut:
                case FlightPhase.Holding:
                    outbound = true;
                    break;
                default:
                    return null;
            }

            if (a.Taxi != null && a.Taxi.Fits(this, a, outbound)) return a.Taxi;
            if (a.Type == null || a.Runway < 0 || a.Runway >= Airfield.Runways.Count) return null;
            var route = new TaxiRoute { Blocks = this, Outbound = outbound, FromA = a.FromA, Stand = a.Stand, Runway = a.Runway, Type = a.Type };
            route.Release = a.Type.Length * 0.5 + ClearanceM;
            Runway runway = Airfield.Runways[a.Runway];
            if (outbound)
            {
                FlightPath push = FlightPlans.Pushback(Airfield, runway, a.FromA, a.Type, a.Stand);
                if (push != null)
                {
                    var swept = new List<TaxiClaim>();
                    Claim(push, a.Type, -1, swept, out _);
                    foreach (TaxiClaim c in swept) route.PushBlocks.Add(c.Block);
                }

                Claim(FlightPlans.TaxiOut(Airfield, runway, a.FromA, a.Type, a.Stand), a.Type, -1, route.Claims, out _);
            }
            else
            {
                FlightPath taxi = FlightPlans.TaxiIn(Airfield, runway, a.FromA, a.Type, a.Stand);
                Claim(taxi, a.Type, a.Runway, route.Claims, out double clear);
                double first = route.Claims.Count > 0 ? route.Claims[0].From : taxi.Length;
                // It waits clear of the runway, and short of the first block it will claim.
                route.ExitStop = Math.Max(Math.Min(1, taxi.Length), Math.Min(clear, first));
            }

            a.Taxi = route;
            return route;
        }

        /// <summary>
        /// The blocks a plane of <paramref name="type"/> comes near along
        /// <paramref name="path"/>, in the order reached. The runway
        /// <paramref name="ownRunway"/> (the one a landed plane starts on) is
        /// left out while the path starts on it; <paramref name="clear"/> is
        /// how far along the path the plane is first clear of it (0 when it
        /// does not start on it).
        /// </summary>
        void Claim(FlightPath path, AircraftType type, int ownRunway, List<TaxiClaim> into, out double clear)
        {
            clear = 0;
            if (path == null) return;
            double reach = Reach(type);
            var from = new Dictionary<int, double>();
            var to = new Dictionary<int, double>();
            var order = new List<int>();
            bool onOwn = ownRunway >= 0;
            int samples = Math.Max(1, (int)Math.Ceiling(path.Length / SampleM));
            for (int i = 0; i <= samples; i++)
            {
                double d = path.Length * i / samples;
                FlightPoint p = path.PointAt(d);
                m_Near.Clear();
                for (int r = 0; r < Airfield.Runways.Count; r++)
                {
                    if (!OnRunway(Airfield.Runways[r], p, reach)) continue;
                    if (r == ownRunway && onOwn) continue;
                    m_Near.Add(RunwayBlockIndex(r));
                }

                if (onOwn && !OnRunway(Airfield.Runways[ownRunway], p, reach))
                {
                    onOwn = false;
                    clear = d;
                }

                if (TaxiwayBlocks > 0)
                {
                    FlightPoint near = FlightPlans.Nearest(Airfield.Taxiway, p, out int piece, out double t);
                    if (near.GroundDistanceTo(p) <= reach)
                    {
                        double s = m_TaxiAt[piece] + t * (m_TaxiAt[piece + 1] - m_TaxiAt[piece]);
                        int b0 = TaxiwayBlockAt(s - reach), b1 = TaxiwayBlockAt(s + reach);
                        for (int b = b0; b <= b1; b++) m_Near.Add(b);
                    }
                }

                for (int k = 0; k < Airfield.Stands.Count; k++)
                {
                    if (LaneDistance(k, p) <= reach) m_Near.Add(StandBlock(k));
                }

                foreach (int b in m_Near)
                {
                    if (!from.ContainsKey(b))
                    {
                        from[b] = d;
                        order.Add(b);
                    }

                    to[b] = d;
                }
            }

            if (onOwn) clear = path.Length;
            // In the order reached, ties by block number (order holds them as first met, which is already deterministic).
            order.Sort((x, y) =>
            {
                int c = from[x].CompareTo(from[y]);
                return c != 0 ? c : x.CompareTo(y);
            });
            foreach (int b in order) into.Add(new TaxiClaim(b, from[b], to[b]));
        }

        int TaxiwayBlockAt(double s)
        {
            int b = (int)Math.Floor(s / m_BlockLength);
            return Math.Max(0, Math.Min(TaxiwayBlocks - 1, b));
        }

        static bool OnRunway(in Runway r, FlightPoint p, double reach)
        {
            r.Direction(true, out double ux, out double uz);
            double dx = p.X - r.X0, dz = p.Z - r.Z0;
            double along = dx * ux + dz * uz, across = Math.Abs(dx * -uz + dz * ux);
            return across <= r.Width * 0.5 + reach && along >= -reach && along <= r.Length + reach;
        }

        double LaneDistance(int k, FlightPoint p)
        {
            double ax = m_Lanes[k * 4], az = m_Lanes[k * 4 + 1], bx = m_Lanes[k * 4 + 2], bz = m_Lanes[k * 4 + 3];
            double dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            double u = l2 > 1e-12 ? Math.Max(0, Math.Min(1, ((p.X - ax) * dx + (p.Z - az) * dz) / l2)) : 0;
            double cx = ax + dx * u - p.X, cz = az + dz * u - p.Z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        // -------------------------------------------------------- holding, waiting

        void Clear()
        {
            Array.Clear(m_Holder, 0, m_Holder.Length);
            for (int i = 0; i < m_Pending.Length; i++) m_Pending[i] = long.MaxValue;
            Array.Clear(m_PendingId, 0, m_PendingId.Length);
        }

        /// <summary>Who goes first among planes waiting for the same block: landed planes at the exit, then by plane number.</summary>
        static long Priority(Aircraft a) => ((long)(a.Phase == FlightPhase.TaxiIn ? 0 : 1) << 32) | (uint)a.Id;

        static bool Ready(Aircraft a, bool shut) => a.Phase == FlightPhase.AtStand && a.Wait <= 0 && !shut;

        /// <summary>
        /// Works out, from the planes as they are, who holds which block and
        /// who waits for which: the start of every step, before any plane
        /// moves. <paramref name="planes"/> in id order (those of other
        /// airports are skipped); <paramref name="shut"/> when the airport is
        /// shut (no one pushes back).
        /// </summary>
        public void Begin(IReadOnlyList<Aircraft> planes, bool shut)
        {
            Clear();
            m_Planes.Clear();
            foreach (Aircraft a in planes)
            {
                if (a.AirfieldId == Airfield.Id) m_Planes.Add(a);
            }

            foreach (Aircraft a in m_Planes)
            {
                TaxiRoute route;
                double d = a.Agent.Distance;
                switch (a.Phase)
                {
                    case FlightPhase.AtStand:
                        // Departures leave in turn: the first ready waits for the holding point, the others behind it.
                        if (Ready(a, shut) && a.Runway >= 0 && a.Runway < Airfield.Runways.Count) Wait(HoldBlock(a.Runway), a);
                        break;
                    case FlightPhase.Pushback:
                        if ((route = RouteOf(a)) == null) break;
                        foreach (int b in OutboundGroup(route, a)) Hold(b, a);
                        break;
                    case FlightPhase.TaxiOut:
                        if ((route = RouteOf(a)) == null) break;
                        foreach (TaxiClaim c in route.Claims)
                        {
                            if (c.To + route.Release > d) Hold(c.Block, a);
                        }

                        Hold(HoldBlock(a.Runway), a);
                        break;
                    case FlightPhase.Holding:
                        Hold(HoldBlock(a.Runway), a);
                        break;
                    case FlightPhase.TaxiIn:
                        if ((route = RouteOf(a)) == null) break;
                        if (d <= AtStopM)
                        {
                            Wait(ExitBlock(a.Runway), a);
                            break;
                        }

                        if (d < route.ExitStop + route.Release) Hold(ExitBlock(a.Runway), a);
                        if (d <= route.ExitStop + AtStopM)
                        {
                            foreach (TaxiClaim c in route.Claims) Wait(c.Block, a);
                        }
                        else
                        {
                            foreach (TaxiClaim c in route.Claims)
                            {
                                if (c.To + route.Release > d) Hold(c.Block, a);
                            }
                        }

                        break;
                }
            }
        }

        /// <summary>Everything a plane leaving its stand claims at once, into <see cref="m_Group"/>: what its pushback sweeps, its way and the holding point.</summary>
        List<int> OutboundGroup(TaxiRoute route, Aircraft a)
        {
            m_Group.Clear();
            m_Group.AddRange(route.PushBlocks);
            foreach (TaxiClaim c in route.Claims) m_Group.Add(c.Block);
            m_Group.Add(HoldBlock(a.Runway));
            return m_Group;
        }

        void Hold(int block, Aircraft a)
        {
            if (m_Holder[block] == 0) m_Holder[block] = a.Id;
        }

        void Wait(int block, Aircraft a)
        {
            long p = Priority(a);
            if (p < m_Pending[block])
            {
                m_Pending[block] = p;
                m_PendingId[block] = a.Id;
            }
        }

        /// <summary>Whether <paramref name="a"/> may have <paramref name="block"/>: no one else holds it, no one ahead of it waits for it, and a runway is clear to cross.</summary>
        bool Free(int block, Aircraft a)
        {
            int holder = m_Holder[block];
            if (holder != 0 && holder != a.Id) return false;
            if (m_PendingId[block] != 0 && m_PendingId[block] != a.Id && m_Pending[block] < Priority(a)) return false;
            int rb = block - TaxiwayBlocks - Airfield.Stands.Count;
            if (rb >= 0 && rb % 3 == 0 && holder != a.Id) return ClearToCross(rb / 3, a);
            return true;
        }

        /// <summary>No one is on the runway and no arrival is about to touch down on it.</summary>
        bool ClearToCross(int runway, Aircraft a)
        {
            if (RunwayFreeAt(runway, a) > 0) return false;
            foreach (Aircraft o in m_Planes)
            {
                if (o.Runway != runway || o.Phase != FlightPhase.Approach || o.Path == null) continue;
                double left = (o.Path.Length - o.Agent.Distance) / Math.Max(1, o.Agent.Speed);
                if (left < FlightPlans.ArrivalGapS) return false;
            }

            return true;
        }

        bool TryTake(List<int> blocks, Aircraft a)
        {
            foreach (int b in blocks)
            {
                if (!Free(b, a)) return false;
            }

            foreach (int b in blocks) m_Holder[b] = a.Id;
            return true;
        }

        /// <summary>
        /// Whether a plane ready at its stand may push back now: the blocks its
        /// pushback sweeps, its way to the holding point and the holding point
        /// itself are all free, and taken for it when they are. So a plane
        /// waits to push back while another taxies behind its stand.
        /// </summary>
        public bool TryPushback(Aircraft a)
        {
            if (a.Runway < 0 || a.Runway >= Airfield.Runways.Count) return true;
            if (!Free(HoldBlock(a.Runway), a)) return false; // not first in line, or the holding point is taken
            TaxiRoute route = RouteOf(a);
            if (route == null) return true;
            return TryTake(OutboundGroup(route, a), a);
        }

        /// <summary>
        /// How far along its taxi-in path a landed plane may go now, metres
        /// (<see cref="double.PositiveInfinity"/>: to its stand). It takes the
        /// runway exit to leave the runway (or stays where it is), and the way
        /// to its stand before it passes its exit stop (or waits there).
        /// </summary>
        public double TaxiInLimit(Aircraft a)
        {
            TaxiRoute route = RouteOf(a);
            if (route == null) return double.PositiveInfinity;
            double d = a.Agent.Distance;
            if (d > route.ExitStop + AtStopM) return double.PositiveInfinity;
            if (d <= AtStopM)
            {
                m_Group.Clear();
                m_Group.Add(ExitBlock(a.Runway));
                if (!TryTake(m_Group, a)) return d;
            }

            m_Group.Clear();
            foreach (TaxiClaim c in route.Claims) m_Group.Add(c.Block);
            return TryTake(m_Group, a) ? double.PositiveInfinity : route.ExitStop;
        }

        // ------------------------------------------------------------- the runway

        /// <summary>
        /// Seconds from now until runway <paramref name="runway"/> is clear of
        /// every plane on it but <paramref name="except"/>: 0 when it is free,
        /// infinite while one waits on it for the exit.
        /// </summary>
        internal double RunwayFreeAt(int runway, Aircraft except)
        {
            double worst = 0;
            int block = RunwayBlockIndex(runway);
            foreach (Aircraft a in m_Planes)
            {
                if (a == except || a.Type == null) continue;
                double left = 0;
                double pathLeft = a.Path != null ? Math.Max(0, a.Path.Length - a.Agent.Distance) : 0;
                double taxi = FlightPlans.TaxiSpeed * 0.5;
                if (a.Runway == runway)
                {
                    switch (a.Phase)
                    {
                        case FlightPhase.LineUp:
                            left = pathLeft / taxi + a.Type.RotationSpeed / Math.Max(0.5, a.Type.Acceleration);
                            break;
                        case FlightPhase.TakeOffRoll:
                            left = Math.Max(0, a.Type.RotationSpeed - a.Agent.Speed) / Math.Max(0.5, a.Type.Acceleration) + 1e-3;
                            break;
                        case FlightPhase.Landing:
                            left = pathLeft / Math.Max(1, (a.Agent.Speed + FlightPlans.TaxiSpeed) * 0.5) +
                                   (Airfield.Runways[runway].Width * 0.5 + Reach(a.Type)) / taxi;
                            break;
                        case FlightPhase.TaxiIn:
                            TaxiRoute route = RouteOf(a);
                            if (route == null || a.Agent.Distance >= route.ExitStop) break;
                            if (a.Agent.Distance <= AtStopM && m_Holder[ExitBlock(runway)] != 0 && m_Holder[ExitBlock(runway)] != a.Id) return double.PositiveInfinity;
                            left = (route.ExitStop - a.Agent.Distance) / taxi + 1e-3;
                            break;
                    }
                }

                if (m_Holder[block] == a.Id && a.Phase != FlightPhase.LineUp && a.Phase != FlightPhase.TakeOffRoll && a.Phase != FlightPhase.Landing)
                {
                    // Crossing it: until its tail is clear of the runway's block.
                    TaxiRoute route = a.Taxi;
                    double to = 0;
                    if (route != null)
                    {
                        foreach (TaxiClaim c in route.Claims)
                        {
                            if (c.Block == block) to = c.To + route.Release;
                        }
                    }

                    double crossing = a.Phase == FlightPhase.Pushback || a.Phase == FlightPhase.AtStand
                        ? (to + pathLeft) / taxi
                        : Math.Max(0, to - a.Agent.Distance) / taxi;
                    left = Math.Max(left, crossing + 1e-3);
                }

                worst = Math.Max(worst, left);
            }

            return worst;
        }

        // --------------------------------------------------------------- moving

        /// <summary>
        /// As <see cref="FlyingAgent.Step"/> to a stop at <paramref name="limit"/>
        /// metres along <paramref name="path"/> (slowing in time, stopping there),
        /// or to the path's end when the limit is at or past it. True when at
        /// the path's end.
        /// </summary>
        public static bool Step(ref FlyingAgent agent, FlightPath path, double limit, double seconds, double cruise, double accel, double decel)
        {
            if (path == null) return false;
            if (!(limit < path.Length)) return agent.Step(path, seconds, cruise, 0, accel, decel);
            if (!(seconds > 0)) return false;
            double remaining = limit - agent.Distance;
            if (remaining <= 0)
            {
                agent.Speed = 0;
                return false;
            }

            double most = decel > 0 ? -decel * seconds + Math.Sqrt(decel * decel * seconds * seconds + 2 * decel * remaining) : cruise;
            double target = Math.Max(0, Math.Min(cruise, most));
            if (target < 0.5) target = 0.5;
            if (agent.Speed < target) agent.Speed = accel > 0 ? Math.Min(target, agent.Speed + accel * seconds) : target;
            else agent.Speed = decel > 0 ? Math.Max(target, agent.Speed - decel * seconds) : target;
            agent.Distance += agent.Speed * seconds;
            if (agent.Distance >= limit)
            {
                agent.Distance = limit;
                agent.Speed = 0;
            }

            return false;
        }
    }
}
