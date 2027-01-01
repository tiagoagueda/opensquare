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
    public sealed partial class TaxiRoute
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

        /// <summary>Leaving: the places of the holding bay it may wait at behind the holding point (0: none), how far apart they are, and the taxi-out path's length, metres.</summary>
        public int BayPlaces;

        public double Spacing, OutLength;

        /// <summary>Leaving: how far along the taxi-out path bay place <paramref name="place"/> is (0: the holding point, its end).</summary>
        public double PlaceAt(int place) => OutLength - place * Spacing;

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
    /// its exit (where a landed plane waits clear of it), its holding point
    /// and the places of its holding bay behind it (<see cref="SizeBay"/>).
    /// A plane claims every block it comes near (within
    /// <see cref="Reach"/> of its middle), and it moves only on blocks it holds.
    /// <para>
    /// No deadlock: a plane claims the whole way to its next waiting place at
    /// once (from its stand: the pushback, the way to the holding bay and
    /// its last place; from the runway exit: the way to its stand), and it
    /// never waits while holding a taxiway block, so the taxiway is only ever
    /// held by planes that are moving and will clear it. In the bay a
    /// departure holds only its place and waits only for the place ahead,
    /// and the one at the holding point only for the runway or an airspace
    /// slot, none of which waits on a departure; the bay lines up first
    /// come, first served. Two planes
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
    /// <para>
    /// An airport of parts has its whole taxiway network as blocks and each
    /// plane its own way over it (issue #1427): see the other half of the class.
    /// </para>
    /// </summary>
    public sealed partial class TaxiBlocks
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
        readonly int[] m_Base, m_Bay;
        readonly double[] m_BaySpacing, m_BayLength;
        readonly int[] m_RunwayOf;
        readonly List<Aircraft> m_Planes = new List<Aircraft>();
        readonly List<int> m_Group = new List<int>();
        readonly List<int> m_Near = new List<int>();

        /// <summary>The airport the blocks are of (rebuilt when it changes).</summary>
        public Airfield Airfield { get; private set; }

        /// <summary>How many blocks the taxiway is cut into (0 without a taxiway).</summary>
        public int TaxiwayBlocks { get; }

        /// <summary>Every block: taxiway, then stands' lead-ins, then for each runway the runway, its exit, its holding point and its bay's places.</summary>
        public int Count { get; }

        /// <summary>The plane types the bays were sized for (rebuilt when they change).</summary>
        public IReadOnlyList<AircraftType> Types { get; }

        /// <summary>The most places a holding bay has behind the holding point.</summary>
        public const int MaxBayPlaces = 4;

        public TaxiBlocks(Airfield airfield, IReadOnlyList<AircraftType> types = null)
        {
            Airfield = airfield ?? throw new ArgumentNullException(nameof(airfield));
            Types = types;
            IReadOnlyList<FlightPoint> taxi = airfield.Taxiway;
            m_Net = airfield.Router;
            m_TaxiAt = new double[Math.Max(0, taxi.Count)];
            for (int i = 1; i < taxi.Count; i++) m_TaxiAt[i] = m_TaxiAt[i - 1] + taxi[i - 1].GroundDistanceTo(taxi[i]);
            double length = taxi.Count >= 2 ? m_TaxiAt[taxi.Count - 1] : 0;
            TaxiwayBlocks = length > 1e-6 ? Math.Max(1, (int)Math.Ceiling(length / BlockM - 1e-9)) : 0;
            m_BlockLength = TaxiwayBlocks > 0 ? length / TaxiwayBlocks : 0;
            if (m_Net != null) TaxiwayBlocks = CutNetwork();

            m_Lanes = new double[airfield.Stands.Count * 4];
            for (int k = 0; k < airfield.Stands.Count; k++)
            {
                Stand s = airfield.Stands[k];
                FlightPoint from = s.Point;
                FlightPoint to = m_Net != null ? m_Net.NearestTaxiway(from) : TaxiwayBlocks > 0 ? FlightPlans.Nearest(taxi, from, out _, out _) : from.Moved(Math.Sin(s.Yaw), Math.Cos(s.Yaw), -BlockM);
                m_Lanes[k * 4] = from.X;
                m_Lanes[k * 4 + 1] = from.Z;
                m_Lanes[k * 4 + 2] = to.X;
                m_Lanes[k * 4 + 3] = to.Z;
            }

            int runways = airfield.Runways.Count;
            m_Base = new int[runways];
            m_Bay = new int[runways];
            m_BaySpacing = new double[runways];
            m_BayLength = new double[runways];
            int next = TaxiwayBlocks + airfield.Stands.Count;
            for (int r = 0; r < runways; r++)
            {
                // Over a network departures wait in line on their way instead (issue #1427, QueueOf).
                if (m_Net == null) SizeBay(r, types);
                m_Base[r] = next;
                next += 3 + m_Bay[r];
            }

            Count = next;
            m_RunwayOf = new int[Count];
            for (int i = 0; i < Count; i++) m_RunwayOf[i] = -1;
            for (int r = 0; r < runways; r++) m_RunwayOf[m_Base[r]] = r;
            m_Holder = new int[Count];
            m_Shared = new int[Count];
            m_In = new bool[Count];
            if (m_Net != null)
            {
                m_Queues = new TaxiQueue[runways * 2];
                m_Taken = TakenBy();
            }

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
        public int RunwayBlockIndex(int runway) => m_Base[runway];

        /// <summary>A runway's exit: where a landed plane waits, clear of the runway, for the way to its stand.</summary>
        public int ExitBlock(int runway) => RunwayBlockIndex(runway) + 1;

        /// <summary>A runway's holding point: one departure waits there at a time.</summary>
        public int HoldBlock(int runway) => RunwayBlockIndex(runway) + 2;

        /// <summary>A place of a runway's holding bay: 0 the holding point itself, 1 to <see cref="BayPlaces"/> the places behind it, in line.</summary>
        public int PlaceBlock(int runway, int place) => place <= 0 ? HoldBlock(runway) : RunwayBlockIndex(runway) + 2 + Math.Min(place, m_Bay[runway]);

        /// <summary>How many departures wait in a runway's holding bay behind the one at the holding point.</summary>
        public int BayPlaces(int runway) => runway < 0 || runway >= m_Bay.Length ? 0
            : m_Net != null ? Math.Max(QueueOf(runway, true).Places, QueueOf(runway, false).Places) : m_Bay[runway];

        /// <summary>How far apart the bay's places are, metres.</summary>
        public double BaySpacing(int runway) => runway < 0 || runway >= m_BaySpacing.Length ? 0
            : m_Net != null ? QueueOf(runway, true).Spacing : m_BaySpacing[runway];

        /// <summary>
        /// How long the bay's line is, from the holding point back to where
        /// planes turn into it, metres (0: no bay); the taxi-out path ends
        /// along it (<see cref="FlightPlans.TaxiOut"/>).
        /// </summary>
        public double BayLength(int runway) => runway >= 0 && runway < m_BayLength.Length ? m_BayLength[runway] : 0;

        /// <summary>
        /// Sizes a runway's holding bay: a line of places behind the holding
        /// point, beside the runway and parallel to it. A place is as long as
        /// the longest plane the airport takes on that runway and
        /// <see cref="ClearanceM"/>; planes turn into the line a turn, half a
        /// plane and a reach before its last place, so they have let go of the
        /// taxiway by then. As many places as fit (at most <see cref="MaxBayPlaces"/>)
        /// short of the nearest runway exit, and only where the line keeps a
        /// reach clear of the taxiway, the stands and the other runways, either
        /// way the runway is used; none where it cannot.
        /// </summary>
        void SizeBay(int r, IReadOnlyList<AircraftType> types)
        {
            Runway runway = Airfield.Runways[r];
            double longest = 0, reach = 0, shortestRun = double.PositiveInfinity;
            if (types != null)
            {
                foreach (AircraftType t in types)
                {
                    if (t == null || !t.Suits(runway) || !Airfield.Takes(t)) continue;
                    longest = Math.Max(longest, t.Length);
                    reach = Math.Max(reach, Reach(t));
                    shortestRun = Math.Min(shortestRun, t.LandingRun);
                }
            }

            if (!(longest > 0)) return;
            double spacing = longest + ClearanceM;
            double entry = FlightPlans.TaxiTurnRadiusM + longest * 0.5 + ClearanceM + reach;
            double exit = Math.Min(FlightPlans.AimPointM + shortestRun, runway.Length - FlightPlans.RunwayMarginM);
            double room = exit - FlightPlans.LineUpM - 2 * reach - entry;
            int places = Math.Max(0, Math.Min(MaxBayPlaces, (int)Math.Floor(room / spacing)));
            while (places > 0 && !(BayClear(r, true, places * spacing + entry, reach) && BayClear(r, false, places * spacing + entry, reach))) places--;
            if (places == 0) return;
            m_Bay[r] = places;
            m_BaySpacing[r] = spacing;
            m_BayLength[r] = places * spacing + entry;
        }

        /// <summary>Whether the bay's line of <paramref name="length"/> metres keeps <paramref name="reach"/> clear of the taxiway, the stands and the other runways.</summary>
        bool BayClear(int r, bool fromA, double length, double reach)
        {
            Runway runway = Airfield.Runways[r];
            runway.Direction(fromA, out double ux, out double uz);
            FlightPoint hold = FlightPlans.HoldingPoint(Airfield, runway, fromA);
            for (double d = 0; d <= length + 1e-9; d += SampleM)
            {
                FlightPoint p = hold.Moved(ux, uz, d);
                if (TaxiwayBlocks > 0 && FlightPlans.Nearest(Airfield.Taxiway, p, out _, out _).GroundDistanceTo(p) <= reach) return false;
                for (int k = 0; k < Airfield.Stands.Count; k++)
                {
                    if (LaneDistance(k, p) <= reach) return false;
                }

                for (int o = 0; o < Airfield.Runways.Count; o++)
                {
                    if (OnRunway(Airfield.Runways[o], p, reach)) return false;
                }
            }

            return true;
        }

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
            if (m_Net != null) return NetworkRoute(a);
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
            int stand = Airfield.StandIndex(a.Stand);
            if (outbound)
            {
                FlightPath push = FlightPlans.Pushback(Airfield, runway, a.FromA, a.Type, stand);
                if (push != null)
                {
                    var swept = new List<TaxiClaim>();
                    Claim(push, a.Type, -1, swept, out _);
                    foreach (TaxiClaim c in swept) route.PushBlocks.Add(c.Block);
                }

                FlightPath taxiOut = FlightPlans.TaxiOut(Airfield, runway, a.FromA, a.Type, stand, BayLength(a.Runway), a.Runway);
                Claim(taxiOut, a.Type, -1, route.Claims, out _);
                route.OutLength = taxiOut.Length;
                route.Spacing = BaySpacing(a.Runway);
                // Only places past where it has let go of every taxiway block: waiting there, it holds none.
                double letGo = 0;
                foreach (TaxiClaim c in route.Claims) letGo = Math.Max(letGo, c.To + route.Release);
                int places = BayPlaces(a.Runway);
                while (places > 0 && route.PlaceAt(places) < letGo) places--;
                route.BayPlaces = places;
            }
            else
            {
                FlightPath taxi = FlightPlans.TaxiIn(Airfield, runway, a.FromA, a.Type, stand, a.Runway);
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
            Array.Clear(m_Shared, 0, m_Shared.Length);
            Array.Clear(m_In, 0, m_In.Length);
            for (int i = 0; i < m_Pending.Length; i++) m_Pending[i] = long.MaxValue;
            Array.Clear(m_PendingId, 0, m_PendingId.Length);
        }

        /// <summary>Who goes first among planes waiting for the same block: landed planes at the exit, then by plane number; over a network by how long they wait (<see cref="Turn"/>).</summary>
        long Priority(Aircraft a) => m_Net != null ? Turn(a) : ((long)(a.Phase == FlightPhase.TaxiIn ? 0 : 1) << 32) | (uint)a.Id;

        bool Ready(Aircraft a, bool shut) => a.Phase == FlightPhase.AtStand && a.Wait <= 0 && !(a.Cargo.Class == MovementClass.NightWave ? m_WaveShut : shut);

        /// <summary>Whether the airport is shut to an integrator's night wave (issue #1421): a curfew may let it through.</summary>
        bool m_WaveShut;

        /// <summary>
        /// Works out, from the planes as they are, who holds which block and
        /// who waits for which: the start of every step, before any plane
        /// moves. <paramref name="planes"/> in id order (those of other
        /// airports are skipped); <paramref name="shut"/> when the airport is
        /// shut (no one pushes back).
        /// </summary>
        public void Begin(IReadOnlyList<Aircraft> planes, bool shut) => Begin(planes, shut, shut);

        /// <summary>The same, <paramref name="waveShut"/> when it is shut to a night wave (issue #1421).</summary>
        public void Begin(IReadOnlyList<Aircraft> planes, bool shut, bool waveShut)
        {
            m_WaveShut = waveShut;
            Clear();
            See(planes);

            if (m_Net != null)
            {
                BeginNetwork(shut);
                return;
            }

            foreach (Aircraft a in m_Planes)
            {
                TaxiRoute route;
                double d = a.Agent.Distance;
                switch (a.Phase)
                {
                    case FlightPhase.AtStand:
                        // Departures leave in turn: the first ready waits for the last place of the bay, the others behind it.
                        if (Ready(a, shut) && a.Runway >= 0 && a.Runway < Airfield.Runways.Count) Wait(PlaceBlock(a.Runway, BayPlaces(a.Runway)), a);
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

                        for (int place = 0; place <= route.BayPlaces; place++)
                        {
                            if (BayHolds(route, place, d)) Hold(PlaceBlock(a.Runway, place), a);
                        }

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

        /// <summary>The planes the blocks are asked about: those of this airport, as they are now.</summary>
        public void See(IReadOnlyList<Aircraft> planes)
        {
            m_Planes.Clear();
            foreach (Aircraft a in planes)
            {
                if (a.AirfieldId == Airfield.Id) m_Planes.Add(a);
            }
        }

        /// <summary>Everything a plane leaving its stand claims at once, into <see cref="m_Group"/>: what its pushback sweeps, its way and the holding point.</summary>
        List<int> OutboundGroup(TaxiRoute route, Aircraft a)
        {
            m_Group.Clear();
            m_Group.AddRange(route.PushBlocks);
            foreach (TaxiClaim c in route.Claims) m_Group.Add(c.Block);
            m_Group.Add(PlaceBlock(a.Runway, route.BayPlaces));
            return m_Group;
        }

        /// <summary>
        /// Whether a plane taxiing out, <paramref name="d"/> metres along its
        /// path, holds bay place <paramref name="place"/>: the last place from
        /// its pushback until it reaches it, then each place it is within a
        /// place's length of (two while it moves up from one to the next).
        /// </summary>
        static bool BayHolds(TaxiRoute route, int place, double d)
        {
            if (place == route.BayPlaces && d < route.PlaceAt(place)) return true;
            if (route.BayPlaces == 0) return true;
            return Math.Abs(d - route.PlaceAt(place)) < route.Spacing;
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
            int runway = m_RunwayOf[block];
            if (runway >= 0 && holder != a.Id) return ClearToCross(runway, a);
            return true;
        }

        /// <summary>What else keeps the runways (the light aircraft, <see cref="AirTraffic.RunwayOccupancy"/>) or null, and the movement clock: set before every step.</summary>
        internal IRunwayOccupancy Others;

        internal double Clock;

        /// <summary>No one is on the runway and no arrival is about to touch down on it.</summary>
        bool ClearToCross(int runway, Aircraft a)
        {
            if (RunwayFreeAt(runway, a) > 0) return false;
            if (Others != null && !Others.MayCross(Airfield.Id, runway, Clock)) return false;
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
            if (m_Net != null) return TryPushbackNetwork(a);
            if (!Free(PlaceBlock(a.Runway, BayPlaces(a.Runway)), a)) return false; // not first in line, or the bay is full
            TaxiRoute route = RouteOf(a);
            if (route == null) return true;
            return TryTake(OutboundGroup(route, a), a);
        }

        /// <summary>
        /// How far along its taxi-out path a departure may go now, metres
        /// (<see cref="double.PositiveInfinity"/>: to the holding point). In
        /// the bay it moves up a place, or several, as the places ahead of it
        /// come free; the bay is a line, so they line up first come, first
        /// served.
        /// </summary>
        public double TaxiOutLimit(Aircraft a)
        {
            TaxiRoute route = RouteOf(a);
            if (route == null) return double.PositiveInfinity;
            if (m_Net != null) return TaxiOutLimitNetwork(route, a);
            if (route.BayPlaces == 0) return double.PositiveInfinity;
            double d = a.Agent.Distance;
            // The place it is at or has been given: the nearest at or ahead of it, its reserved last place before it gets there.
            int at = Math.Min(route.BayPlaces, (int)Math.Floor((route.OutLength - d) / route.Spacing + 1e-6));
            int to = at;
            while (to > 0 && Free(PlaceBlock(a.Runway, to - 1), a)) to--;
            for (int place = to; place <= at; place++) m_Holder[PlaceBlock(a.Runway, place)] = a.Id;
            return to == 0 ? double.PositiveInfinity : route.PlaceAt(to);
        }

        /// <summary>
        /// How far along its taxi-in path a landed plane may go now, metres
        /// (<see cref="double.PositiveInfinity"/>: to its stand). It takes the
        /// runway exit to leave the runway (or stays where it is), and the way
        /// to its stand before it passes its exit stop (or waits there).
        /// </summary>
        public double TaxiInLimit(Aircraft a)
        {
            if (m_Net != null) return TaxiInLimitNetwork(a);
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
                if (a.Runway == runway && m_Net != null) left = SecondsOnRunway(a);
                else if (a.Runway == runway)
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
