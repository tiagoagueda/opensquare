using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Traffic
{
    /// <summary>What a traced trip is for, as the trace card counts it in pictures (#666).</summary>
    public enum TraceKind : byte
    {
        Work,
        School,
        Shopping,
        Leisure,

        /// <summary>A delivery van or lorry.</summary>
        Freight,

        /// <summary>A bus, trolleybus, coach or tram of a line.</summary>
        Transit,

        /// <summary>Any other vehicle: a service, a taxi, an emergency.</summary>
        Service,

        /// <summary>From beyond the map to beyond the map.</summary>
        Through,
    }

    /// <summary>The kind of place a traced trip starts or ends at (#666): a disc of its own on the map.</summary>
    public enum TraceEnd : byte
    {
        Home,
        Work,
        School,
        Shop,
        Leisure,

        /// <summary>A firm or a freight yard.</summary>
        Firm,

        /// <summary>The map edge: in-commuters, out-commuters and through traffic.</summary>
        Edge,

        /// <summary>Where a vehicle's route starts or ends when nothing else is known.</summary>
        Other,
    }

    /// <summary>One end of a traced trip: what kind of place, and where, in metres on the ground.</summary>
    public readonly struct TracePlace
    {
        public readonly TraceEnd Kind;
        public readonly float X;
        public readonly float Z;

        public TracePlace(TraceEnd kind, float x, float z)
        {
            Kind = kind;
            X = x;
            Z = z;
        }
    }

    /// <summary>Trips' ends summed in one square of the grid: what kind, whether they start or end there, how many, and their mean place.</summary>
    public readonly struct TraceDisc
    {
        public readonly TraceEnd Kind;

        /// <summary>True where the trips came from, false where they go.</summary>
        public readonly bool Origin;
        public readonly long Count;
        public readonly float X;
        public readonly float Z;

        public TraceDisc(TraceEnd kind, bool origin, long count, float x, float z)
        {
            Kind = kind;
            Origin = origin;
            Count = count;
            X = x;
            Z = z;
        }
    }

    /// <summary>
    /// Route tracing (#666): where the traffic on a road or through a junction
    /// comes from and goes. While the trace is open, each vehicle seen there is
    /// added once, with the weight it stands for (the real trips of a sample, as
    /// the statistics count them): the lanes and turns of its way ahead and of its
    /// way behind, the turn it takes through the traced junction, the kind of trip,
    /// and its ends, summed in a grid of <see cref="EndCell"/> metres. It keeps at
    /// most <see cref="MaxVehicles"/> vehicles. Presentation only: nothing here is
    /// saved or sent, and each player traces on their own screen. Pure.
    /// </summary>
    public sealed class RouteTrace
    {
        /// <summary>The side of the squares trips' ends are summed in, metres.</summary>
        public const float EndCell = 100f;

        /// <summary>The most vehicles a trace keeps.</summary>
        public const int MaxVehicles = 2000;

        /// <summary>The kinds, in the order the card shows them.</summary>
        public static readonly TraceKind[] Kinds =
        {
            TraceKind.Work, TraceKind.School, TraceKind.Shopping, TraceKind.Leisure,
            TraceKind.Freight, TraceKind.Transit, TraceKind.Service, TraceKind.Through,
        };

        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly Dictionary<int, long> m_Ahead = new Dictionary<int, long>();
        readonly Dictionary<int, long> m_Behind = new Dictionary<int, long>();
        readonly Dictionary<int, long> m_Turns = new Dictionary<int, long>();
        readonly Dictionary<(int, int, TraceEnd, bool), (long count, double x, double z)> m_Ends = new Dictionary<(int, int, TraceEnd, bool), (long, double, double)>();
        readonly long[] m_ByKind = new long[Kinds.Length];

        /// <summary>Vehicles counted so far.</summary>
        public int Vehicles => m_Seen.Count;

        /// <summary>Real trips counted so far (the vehicles' weights).</summary>
        public long Trips { get; private set; }

        /// <summary>Whether any vehicle stood for more than one trip: at fast paces only a sample is driven.</summary>
        public bool Sampled { get; private set; }

        /// <summary>Whether it holds as many vehicles as it keeps.</summary>
        public bool Full => m_Seen.Count >= MaxVehicles;

        /// <summary>Whether a vehicle is already counted.</summary>
        public bool Has(int vehicle) => m_Seen.Contains(vehicle);

        /// <summary>Starts again, empty.</summary>
        public void Clear()
        {
            m_Seen.Clear();
            m_Ahead.Clear();
            m_Behind.Clear();
            m_Turns.Clear();
            m_Ends.Clear();
            Array.Clear(m_ByKind, 0, m_ByKind.Length);
            Trips = 0;
            Sampled = false;
        }

        /// <summary>
        /// Adds a vehicle seen on the traced road or junction: its weight (real trips, at
        /// least 1), its kind, the lanes and turns ahead of it and behind it (by their ids;
        /// each counted once per vehicle), the turn it takes through the traced junction
        /// (-1 for none), and its ends where known. False, and nothing added, when it is
        /// already counted or the trace is full.
        /// </summary>
        public bool Add(int vehicle, int weight, TraceKind kind, IEnumerable<int> ahead, IEnumerable<int> behind, int turn = -1,
            TracePlace? from = null, TracePlace? to = null)
        {
            if (Full || !m_Seen.Add(vehicle))
            {
                return false;
            }

            long w = Math.Max(1, weight);
            Sampled |= w > 1;
            Trips += w;
            m_ByKind[Array.IndexOf(Kinds, kind)] += w;
            AddOnce(m_Ahead, ahead, w);
            AddOnce(m_Behind, behind, w);
            if (turn >= 0) Bump(m_Turns, turn, w);
            if (from.HasValue) AddEnd(from.Value, true, w);
            if (to.HasValue) AddEnd(to.Value, false, w);
            return true;
        }

        /// <summary>Real trips of a kind so far.</summary>
        public long Count(TraceKind kind) => m_ByKind[Array.IndexOf(Kinds, kind)];

        /// <summary>Real trips that go on along each lane or turn, by its id.</summary>
        public IReadOnlyDictionary<int, long> Ahead => m_Ahead;

        /// <summary>Real trips that came along each lane or turn, by its id (as far as the way behind is known).</summary>
        public IReadOnlyDictionary<int, long> Behind => m_Behind;

        /// <summary>Real trips through each turn of the traced junction, by its id.</summary>
        public IReadOnlyDictionary<int, long> Turns => m_Turns;

        /// <summary>The most trips on any one lane or turn, ahead or behind, so the widest ribbon stands for it (at least 1).</summary>
        public long Busiest
        {
            get
            {
                long most = 1;
                foreach (long n in m_Ahead.Values) most = Math.Max(most, n);
                foreach (long n in m_Behind.Values) most = Math.Max(most, n);
                return most;
            }
        }

        /// <summary>The trips' ends summed per square of the grid, by kind and side: the most first, then by place, so the order is always the same.</summary>
        public List<TraceDisc> Discs()
        {
            var discs = new List<TraceDisc>(m_Ends.Count);
            foreach (KeyValuePair<(int, int, TraceEnd, bool), (long count, double x, double z)> kv in m_Ends)
            {
                (long count, double x, double z) = kv.Value;
                discs.Add(new TraceDisc(kv.Key.Item3, kv.Key.Item4, count, (float)(x / count), (float)(z / count)));
            }

            discs.Sort((a, b) =>
            {
                int c = b.Count.CompareTo(a.Count);
                if (c != 0) return c;
                c = a.X.CompareTo(b.X);
                if (c != 0) return c;
                c = a.Z.CompareTo(b.Z);
                if (c != 0) return c;
                c = a.Kind.CompareTo(b.Kind);
                return c != 0 ? c : b.Origin.CompareTo(a.Origin);
            });
            return discs;
        }

        /// <summary>
        /// The half width a lane's ribbon is drawn at, metres: <paramref name="thinnest"/> for one
        /// trip, growing with the square root of its share of the busiest to <paramref name="widest"/>.
        /// </summary>
        public static float HalfWidth(long trips, long busiest, float thinnest, float widest)
        {
            if (trips <= 0 || busiest <= 0) return thinnest;
            float t = (float)Math.Sqrt(Math.Min(1.0, trips / (double)busiest));
            return thinnest + (widest - thinnest) * t;
        }

        /// <summary>
        /// Whether the way behind a vehicle reaches back to where its trip started: false when its
        /// route begins more than <paramref name="reach"/> metres from the trip's origin (it was
        /// routed again on the way, and the first part of the way is not known).
        /// </summary>
        public static bool BehindReachesOrigin(float routeStartX, float routeStartZ, float originX, float originZ, float reach = 150f)
        {
            float dx = routeStartX - originX, dz = routeStartZ - originZ;
            return dx * dx + dz * dz <= reach * reach;
        }

        static void AddOnce(Dictionary<int, long> into, IEnumerable<int> ids, long w)
        {
            if (ids == null) return;
            HashSet<int> once = null;
            foreach (int id in ids)
            {
                once ??= new HashSet<int>();
                if (once.Add(id)) Bump(into, id, w);
            }
        }

        static void Bump(Dictionary<int, long> into, int id, long w) => into[id] = (into.TryGetValue(id, out long n) ? n : 0) + w;

        void AddEnd(TracePlace place, bool origin, long w)
        {
            var key = ((int)Math.Floor(place.X / EndCell), (int)Math.Floor(place.Z / EndCell), place.Kind, origin);
            (long count, double x, double z) = m_Ends.TryGetValue(key, out var sum) ? sum : (0L, 0.0, 0.0);
            m_Ends[key] = (count + w, x + place.X * (double)w, z + place.Z * (double)w);
        }
    }
}
