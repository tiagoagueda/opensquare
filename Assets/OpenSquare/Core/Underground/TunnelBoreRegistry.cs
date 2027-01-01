using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>Where a point is in a bore.</summary>
    public struct BoreSpot
    {
        public TunnelBore Bore;

        /// <summary>Metres from the bore's start along its path, to the right of it, and above its running surface.</summary>
        public float Along, Across, Up;

        /// <summary>Which way the bore runs here (level, towards its end), and the running surface below the point.</summary>
        public Vector2 Forward;
        public Vector3 Surface;
    }

    /// <summary>
    /// Every bore a camera may enter and the tunnel presenter draws (#1679), from the systems that have some
    /// (<see cref="ITunnelBores"/>). It joins bores end to end, so the way to the daylight is known in each, and finds
    /// the one a point is in. Main thread only; Unity-free.
    /// </summary>
    public static class TunnelBoreRegistry
    {
        sealed class Entry
        {
            public TunnelBore Bore;
            public Vector3 Low, High;

            /// <summary>Metres on from this end to the nearest daylight: 0 at an open mouth, infinite when there is none that way.</summary>
            public float BeyondStart, BeyondEnd;

            /// <summary>The same for all bores one can go between without daylight: <see cref="SameTunnel"/>.</summary>
            public int Way;
        }

        sealed class Source
        {
            public ITunnelBores From;
            public uint Version;
            public bool Read;
            public readonly List<TunnelBore> Bores = new List<TunnelBore>();
        }

        /// <summary>Two bores whose ends come this near each other, inside the ground, are one way through.</summary>
        public const float JointReach = 5f;

        /// <summary>How far in from an open mouth <see cref="NearMouth"/> reaches.</summary>
        public const float MouthZone = 64f;

        static readonly List<Source> s_Sources = new List<Source>();
        static readonly List<Entry> s_Entries = new List<Entry>();
        static readonly List<TunnelBore> s_Bores = new List<TunnelBore>();
        static readonly Dictionary<TunnelBore, Entry> s_ByBore = new Dictionary<TunnelBore, Entry>();
        static readonly HashSet<long> s_MouthCells = new HashSet<long>();
        static readonly Dictionary<long, List<(Entry e, bool atEnd)>> s_Ends = new Dictionary<long, List<(Entry e, bool atEnd)>>();
        /// <summary>By room, the stretches of other bores that run in it; and by bore, the rooms its own stretches run in.</summary>
        static readonly Dictionary<TunnelBore, List<(TunnelBore bore, float from, float to)>> s_Through = new Dictionary<TunnelBore, List<(TunnelBore bore, float from, float to)>>();
        static readonly Dictionary<TunnelBore, List<(TunnelBore room, float from, float to)>> s_Rooms = new Dictionary<TunnelBore, List<(TunnelBore room, float from, float to)>>();
        static readonly List<(TunnelBore, float, float)> s_None = new List<(TunnelBore, float, float)>();
        static readonly List<(Entry e, bool atEnd)> s_Joined = new List<(Entry e, bool atEnd)>();

        /// <summary>Changes whenever the bores do.</summary>
        public static uint Version { get; private set; }

        public static IReadOnlyList<TunnelBore> All => s_Bores;

        public static void Register(ITunnelBores source)
        {
            if (source == null || s_Sources.Exists(s => ReferenceEquals(s.From, source))) return;
            s_Sources.Add(new Source { From = source });
        }

        public static void Unregister(ITunnelBores source)
        {
            if (s_Sources.RemoveAll(s => ReferenceEquals(s.From, source)) > 0) Index();
        }

        /// <summary>Reads the sources whose version changed. The tunnel presenter calls it once a frame.</summary>
        public static void Refresh()
        {
            bool changed = false;
            foreach (Source s in s_Sources)
            {
                uint version = s.From.BoresVersion;
                if (s.Read && version == s.Version) continue;
                s.Bores.Clear();
                s.From.AddBores(s.Bores);
                s.Bores.RemoveAll(b => b?.Path == null || b.Path.Length < 2 || !(b.Length > 0.5f));
                s.Version = version;
                s.Read = true;
                changed = true;
            }

            if (changed) Index();
        }

        /// <summary>Forgets every source (play mode started again, tests).</summary>
        public static void Clear()
        {
            s_Sources.Clear();
            Index();
        }

        static void Index()
        {
            Version++;
            s_Entries.Clear();
            s_Bores.Clear();
            s_ByBore.Clear();
            s_MouthCells.Clear();
            foreach (Source s in s_Sources)
            {
                foreach (TunnelBore b in s.Bores)
                {
                    if (s_ByBore.ContainsKey(b)) continue;
                    float side = b.Outline.HalfWidth + b.Lining + 1f;
                    Vector3 low = b.Path[0], high = low;
                    foreach (Vector3 p in b.Path)
                    {
                        low = Vector3.Min(low, p);
                        high = Vector3.Max(high, p);
                    }

                    var e = new Entry
                    {
                        Bore = b,
                        Low = low + new Vector3(-side, b.Outline.Floor - 1f, -side),
                        High = high + new Vector3(side, b.Outline.Roof + 1f, side),
                        BeyondStart = b.Start.Open ? b.Start.Covered : float.PositiveInfinity,
                        BeyondEnd = b.End.Open ? b.End.Covered : float.PositiveInfinity,
                    };
                    s_Entries.Add(e);
                    s_Bores.Add(b);
                    s_ByBore.Add(b, e);
                    if (b.Start.Open) AddMouthCells(b, true);
                    if (b.End.Open) AddMouthCells(b, false);
                }
            }

            Join();
            Enter();
            Group();
        }

        /// <summary>Numbers the tunnels: bores joined end to end, or running through the same room, share one.</summary>
        static void Group()
        {
            foreach (Entry e in s_Entries) e.Way = -1;
            var open = new Stack<Entry>();
            int ways = 0;

            void Take(Entry e)
            {
                if (e.Way >= 0) return;
                e.Way = ways;
                open.Push(e);
            }

            foreach (Entry first in s_Entries)
            {
                if (first.Way >= 0) continue;
                Take(first);
                while (open.Count > 0)
                {
                    TunnelBore bore = open.Pop().Bore;
                    for (int i = 0; i < 2; i++)
                    {
                        if (i == 0 ? bore.Start.Open : bore.End.Open) continue;
                        foreach ((Entry other, bool _) in Joined(bore, i == 1)) Take(other);
                    }

                    foreach ((TunnelBore through, float _, float _) in Through(bore)) Take(s_ByBore[through]);
                    foreach ((TunnelBore room, float _, float _) in Rooms(bore)) Take(s_ByBore[room]);
                }

                ways++;
            }
        }

        /// <summary>
        /// Whether two bores are one tunnel: the same bore, joined ones, or ones through the same station room.
        /// Worked out when the bores change, so it costs two look-ups.
        /// </summary>
        public static bool SameTunnel(TunnelBore a, TunnelBore b) =>
            a != null && b != null && s_ByBore.TryGetValue(a, out Entry one) && s_ByBore.TryGetValue(b, out Entry other) && one.Way == other.Way;

        /// <summary>Finds which bores run in which rooms.</summary>
        static void Enter()
        {
            s_Through.Clear();
            s_Rooms.Clear();
            foreach (Entry r in s_Entries)
            {
                if (!r.Bore.Room) continue;
                var through = new List<(TunnelBore bore, float from, float to)>();
                foreach (Entry e in s_Entries)
                {
                    if (e.Bore.Room || e.Bore.Gaps == null || e.High.X < r.Low.X || e.Low.X > r.High.X || e.High.Z < r.Low.Z || e.Low.Z > r.High.Z) continue;
                    foreach ((float from, float to) in e.Bore.Gaps)
                    {
                        if (!RunsIn(r.Bore, e.Bore, from, to)) continue;
                        through.Add((e.Bore, from, to));
                        if (!s_Rooms.TryGetValue(e.Bore, out List<(TunnelBore room, float from, float to)> rooms)) s_Rooms.Add(e.Bore, rooms = new List<(TunnelBore room, float from, float to)>());
                        rooms.Add((r.Bore, from, to));
                    }
                }

                s_Through.Add(r.Bore, through);
            }
        }

        /// <summary>Whether a stretch of a bore lies in a room: its middle does.</summary>
        public static bool RunsIn(TunnelBore room, TunnelBore bore, float from, float to) =>
            Project(room, bore.At((from + to) * 0.5f, out _), out BoreSpot spot, out float past) && past <= 0f
            && Math.Abs(spot.Across) <= room.OutlineAt(spot.Along).HalfWidth && Math.Abs(spot.Up) <= 12f;

        /// <summary>The stretches of other bores that run in a room.</summary>
        public static IReadOnlyList<(TunnelBore bore, float from, float to)> Through(TunnelBore room) => room != null && s_Through.TryGetValue(room, out List<(TunnelBore bore, float from, float to)> t) ? t : s_None;

        /// <summary>The rooms a bore runs in, and where along it.</summary>
        public static IReadOnlyList<(TunnelBore room, float from, float to)> Rooms(TunnelBore bore) => bore != null && s_Rooms.TryGetValue(bore, out List<(TunnelBore room, float from, float to)> t) ? t : s_None;

        /// <summary>The room round a place along a bore, or null.</summary>
        public static TunnelBore RoomAt(TunnelBore bore, float along)
        {
            // Asked for every vehicle near the camera: over the list itself, since a walk over the interface allocates (#1932).
            if (bore == null || !s_Rooms.TryGetValue(bore, out List<(TunnelBore room, float from, float to)> rooms)) return null;
            foreach ((TunnelBore room, float from, float to) in rooms)
            {
                if (along >= from && along <= to) return room;
            }

            return null;
        }

        static void AddMouthCells(TunnelBore b, bool start)
        {
            for (float d = 0f; d <= Math.Min(MouthZone, b.Length); d += 8f)
            {
                Vector3 p = b.At(start ? d : b.Length - d, out _);
                for (int i = -1; i <= 1; i++)
                {
                    for (int j = -1; j <= 1; j++) s_MouthCells.Add(Cell(p.X + i * 16f, p.Z + j * 16f, 32f));
                }
            }
        }

        static long Cell(float x, float z, float size) => ((long)(int)Math.Floor(x / size) << 32) ^ (uint)(int)Math.Floor(z / size);

        /// <summary>Whether a point on the map may be in a bore near an open mouth: one look-up, for asking before <see cref="TryLocate"/>.</summary>
        public static bool NearMouth(float x, float z) => s_MouthCells.Count > 0 && s_MouthCells.Contains(Cell(x, z, 32f));

        // ---- Bores joined end to end ------------------------------------------------

        static Vector3 EndPoint(TunnelBore b, bool atEnd) => atEnd ? b.Path[b.Path.Length - 1] : b.Path[0];

        /// <summary>The closed ends within <see cref="JointReach"/> of each other, and the daylight carried through them.</summary>
        static void Join()
        {
            s_Ends.Clear();
            foreach (Entry e in s_Entries)
            {
                if (e.Bore.Room) continue;   // entered through its walls, not at its ends
                for (int i = 0; i < 2; i++)
                {
                    if (i == 0 ? e.Bore.Start.Open : e.Bore.End.Open) continue;
                    Vector3 p = EndPoint(e.Bore, i == 1);
                    long cell = Cell(p.X, p.Z, JointReach);
                    if (!s_Ends.TryGetValue(cell, out List<(Entry e, bool atEnd)> list)) s_Ends.Add(cell, list = new List<(Entry e, bool atEnd)>());
                    list.Add((e, i == 1));
                }
            }

            // From the daylight inwards, until nothing gets nearer: as many rounds as there are pieces in the longest chain.
            bool nearer = true;
            for (int round = 0; nearer && round < 1000; round++)
            {
                nearer = false;
                foreach (Entry e in s_Entries)
                {
                    if (!e.Bore.Start.Open) nearer |= Take(e.Bore, false, ref e.BeyondStart);
                    if (!e.Bore.End.Open) nearer |= Take(e.Bore, true, ref e.BeyondEnd);
                }
            }
        }

        static bool Take(TunnelBore bore, bool atEnd, ref float beyond)
        {
            bool nearer = false;
            foreach ((Entry other, bool otherEnd) in Joined(bore, atEnd))
            {
                float through = other.Bore.Length + (otherEnd ? other.BeyondStart : other.BeyondEnd);
                if (through < beyond - 0.01f)
                {
                    beyond = through;
                    nearer = true;
                }
            }

            return nearer;
        }

        static List<(Entry e, bool atEnd)> Joined(TunnelBore bore, bool atEnd)
        {
            s_Joined.Clear();
            if (bore.Room) return s_Joined;
            Vector3 p = EndPoint(bore, atEnd);
            for (int i = -1; i <= 1; i++)
            {
                for (int j = -1; j <= 1; j++)
                {
                    if (!s_Ends.TryGetValue(Cell(p.X + i * JointReach, p.Z + j * JointReach, JointReach), out List<(Entry e, bool atEnd)> list)) continue;
                    foreach ((Entry e, bool end) in list)
                    {
                        if (!ReferenceEquals(e.Bore, bore) && Vector3.Distance(EndPoint(e.Bore, end), p) <= JointReach) s_Joined.Add((e, end));
                    }
                }
            }

            return s_Joined;
        }

        /// <summary>
        /// The bore that goes on where <paramref name="bore"/> ends inside the ground: the one running straightest on. False at a blind end or an open mouth.
        /// </summary>
        public static bool TryNext(TunnelBore bore, bool atEnd, out TunnelBore next, out bool nextAtEnd)
        {
            next = null;
            nextAtEnd = false;
            if (atEnd ? bore.End.Open : bore.Start.Open) return false;
            bore.At(atEnd ? bore.Length : 0f, out Vector2 way);
            if (!atEnd) way = -way;
            float best = float.NegativeInfinity;
            foreach ((Entry e, bool end) in Joined(bore, atEnd))
            {
                e.Bore.At(end ? e.Bore.Length : 0f, out Vector2 on);
                if (end) on = -on;
                float straight = Vector2.Dot(way, on);
                if (straight <= best) continue;
                best = straight;
                next = e.Bore;
                nextAtEnd = end;
            }

            return next != null;
        }

        /// <summary>Metres on from an end of a bore to the nearest daylight that way (0 at an open mouth, the length of its hood where it has one, infinite when none).</summary>
        public static float Beyond(TunnelBore bore, bool atEnd) =>
            s_ByBore.TryGetValue(bore, out Entry e) ? (atEnd ? e.BeyondEnd : e.BeyondStart)
            : !(atEnd ? bore.End.Open : bore.Start.Open) ? float.PositiveInfinity : atEnd ? bore.End.Covered : bore.Start.Covered;

        /// <summary>Metres from a place in a bore to the nearest daylight, through whatever bores lie between.</summary>
        public static float ToDaylight(TunnelBore bore, float along) =>
            Math.Min(Math.Max(0f, along) + Beyond(bore, false), Math.Max(0f, bore.Length - along) + Beyond(bore, true));

        /// <summary>
        /// The stretches of bores within <paramref name="metres"/> of a place in one, along the bores and through every joint:
        /// what can be seen, and a little more, from there.
        /// </summary>
        public static void Reachable(TunnelBore bore, float along, float metres, List<(TunnelBore bore, float from, float to)> into)
        {
            into.Add((bore, Math.Max(0f, along - metres), Math.Min(bore.Length, along + metres)));
            var open = new Queue<(TunnelBore bore, bool atEnd, float left)>();
            var seen = new HashSet<TunnelBore> { bore };
            if (bore.Room)
            {
                // From a room, along everything that runs in it.
                foreach ((TunnelBore b, float gapFrom, float gapTo) in Through(bore))
                {
                    if (!seen.Add(b)) continue;
                    float middle = (gapFrom + gapTo) * 0.5f;
                    into.Add((b, Math.Max(0f, middle - metres), Math.Min(b.Length, middle + metres)));
                    if (metres > middle) open.Enqueue((b, false, metres - middle));
                    if (metres > b.Length - middle) open.Enqueue((b, true, metres - (b.Length - middle)));
                }
            }

            if (metres > along) open.Enqueue((bore, false, metres - along));
            if (metres > bore.Length - along) open.Enqueue((bore, true, metres - (bore.Length - along)));
            while (open.Count > 0)
            {
                (TunnelBore from, bool atEnd, float left) = open.Dequeue();
                if (atEnd ? from.End.Open : from.Start.Open) continue;
                foreach ((Entry e, bool end) in Joined(from, atEnd).ToArray())
                {
                    TunnelBore b = e.Bore;
                    if (!seen.Add(b)) continue;
                    into.Add(end ? (b, Math.Max(0f, b.Length - left), b.Length) : (b, 0f, Math.Min(b.Length, left)));
                    if (left > b.Length) open.Enqueue((b, !end, left - b.Length));
                }
            }
        }

        // ---- Where a point is ---------------------------------------------------------

        /// <summary>
        /// The bore a point is in, <paramref name="margin"/> metres grown all round (negative: that far from its walls).
        /// Where several hold it, the one whose middle is nearest.
        /// </summary>
        public static bool TryLocate(Vector3 p, float margin, out BoreSpot spot)
        {
            spot = default;
            float best = float.PositiveInfinity, m = Math.Max(0f, margin);
            foreach (Entry e in s_Entries)
            {
                if (p.X < e.Low.X - m || p.X > e.High.X + m || p.Z < e.Low.Z - m || p.Z > e.High.Z + m || p.Y < e.Low.Y - m || p.Y > e.High.Y + m) continue;
                if (!Project(e.Bore, p, out BoreSpot s, out float past) || past > m || !e.Bore.OutlineAt(s.Along).Grown(margin).Contains(s.Across, s.Up)) continue;
                // Where a bore runs through a room the room's walls count, not its own that are not there.
                float off = Math.Abs(s.Across) + past + (RoomAt(e.Bore, s.Along) != null ? 1e4f : 0f);
                if (off >= best) continue;
                best = off;
                spot = s;
            }

            return spot.Bore != null;
        }

        /// <summary>A point against one bore: along it, beside it, above its surface; <paramref name="past"/> is how far it lies beyond either end.</summary>
        public static bool Project(TunnelBore bore, Vector3 p, out BoreSpot spot, out float past)
        {
            spot = default;
            past = 0f;
            Vector3[] path = bore.Path;
            float[] along = bore.Along;
            float best = float.PositiveInfinity;
            for (int k = 1; k < path.Length; k++)
            {
                float dx = path[k].X - path[k - 1].X, dz = path[k].Z - path[k - 1].Z;
                float lengthSq = dx * dx + dz * dz;
                if (lengthSq < 1e-6f) continue;
                float raw = ((p.X - path[k - 1].X) * dx + (p.Z - path[k - 1].Z) * dz) / lengthSq;
                float t = Math.Max(0f, Math.Min(1f, raw));
                float qx = path[k - 1].X + dx * t - p.X, qz = path[k - 1].Z + dz * t - p.Z;
                float off = qx * qx + qz * qz;
                if (off >= best) continue;
                best = off;
                float length = (float)Math.Sqrt(lengthSq);
                var forward = new Vector2(dx / length, dz / length);
                Vector3 surface = Vector3.Lerp(path[k - 1], path[k], t);
                spot = new BoreSpot
                {
                    Bore = bore, Along = along[k - 1] + length * t, Forward = forward, Surface = surface, Up = p.Y - surface.Y,
                    Across = (p.X - surface.X) * forward.Y - (p.Z - surface.Z) * forward.X,
                };
                past = bore.Closed ? 0f : (k == 1 && raw < 0f ? -raw : k == path.Length - 1 && raw > 1f ? raw - 1f : 0f) * length;
            }

            return spot.Bore != null;
        }
    }
}
