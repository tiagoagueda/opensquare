using System;
using System.Collections.Generic;
using System.Threading;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Finds the lorries' way through a goods terminal (#2068): from the gate to each served part, over free ground. It keeps
    /// clear of buildings, roads and the other parts, goes round tracks or straight over the terminal's own at a right angle,
    /// and uses what it has laid already for the next part. Where none fits there is none. For the eye only: lorries are
    /// reckoned by the freight rules, not driven along it. Unity-free.
    /// </summary>
    sealed class TerminalWays
    {
        /// <summary>A lorry each way at a walking pace, and the ground kept free beside it, metres (estimates).</summary>
        public const float Width = 6f, Margin = 0.25f;

        /// <summary>The side of the squares it looks through, metres; larger ones in a large terminal, and no way at all in one that would need more.</summary>
        const float FineCell = 1.5f, CoarseCell = 3f;
        const int MostCells = 100_000;

        /// <summary>How far round the parts a way may go, metres.</summary>
        const float Around = 40f;

        /// <summary>What crossing a track counts for, in metres of detour; and the longest run over several tracks at once.</summary>
        const float CrossingMetres = 60f, LongestCrossing = 60f;

        /// <summary>The steepest ground it goes up.</summary>
        const float MostGrade = 0.12f;

        /// <summary>How near a right angle a crossing is: the cosine of 20 degrees.</summary>
        const float Square = 0.94f;

        /// <summary>The level part of a crossing beyond the track's own width, metres.</summary>
        const float Shoulder = 0.3f;

        const float Clear = Width * 0.5f + Margin;

        // Ramp down from a crossing to the ordinary lift.
        const float RampMetres = (TerminalGround.CrossingTop - SurfaceMesher.GroundLift) / TerminalGround.RampGrade;

        const byte Blocked = 1, Rail = 2, Asked = 4, Shut = 8, Inside = 16, Leaving = 32;

        readonly TerminalSite m_Site;
        readonly List<PavedPart> m_Parts;
        readonly TerminalGround m_Ground;
        readonly CancellationToken m_Stop;

        // Served parts, those lorries drive straight from one onto the other together.
        readonly List<List<PavedPart>> m_Groups = new List<List<PavedPart>>();
        readonly HashSet<PavedPart> m_Grouped = new HashSet<PavedPart>();
        bool[] m_Reached, m_GateReached;

        float2 m_Corner, m_X, m_Y;
        float m_Cell;
        int m_Nx, m_Ny;
        byte[] m_Flags;
        short[] m_Owner;      // 0 none, g + 1 a group, -1 more than one
        int[] m_RailOf;
        float[] m_RailOff, m_Cost, m_Height;
        int[] m_From;
        bool[] m_Jumped;      // it came over tracks
        int m_Start;
        float2 m_StartGate;
        readonly List<(float cost, int cell)> m_Heap = new List<(float, int)>();
        readonly Dictionary<int, int> m_GateAt = new Dictionary<int, int>();

        public TerminalWays(TerminalSite site, List<PavedPart> parts, TerminalGround ground, CancellationToken stop)
        {
            m_Stop = stop;
            m_Site = site;
            m_Parts = parts;
            m_Ground = ground;
        }

        public void Find()
        {
            Group();
            m_Reached = new bool[m_Groups.Count];
            m_GateReached = new bool[m_Site.Gates.Count];
            if (m_Groups.Count > 0 && m_Site.Gates.Count > 0 && Grid()) Search();
            foreach (bool reached in m_Reached)
            {
                if (!reached) m_Ground.Unreached++;
            }
        }

        /// <summary>Open parts within a lorry's step of each other count as one place.</summary>
        void Group()
        {
            const float near = 1.5f;
            foreach (PavedPart p in m_Parts)
            {
                if (!p.Served || p.HasApron) continue;
                var group = new List<PavedPart> { p };
                for (int g = m_Groups.Count - 1; p.Open && g >= 0; g--)
                {
                    if (!m_Groups[g].Exists(o => o.Open && Near(o, p, near))) continue;
                    group.AddRange(m_Groups[g]);
                    m_Groups.RemoveAt(g);
                }

                m_Groups.Add(group);
            }

            // A shed right behind a dock is the dock's own back: the lorries come to its wall.
            foreach (List<PavedPart> group in m_Groups)
            {
                if (group[0].Track == null || !group[0].Doors) continue;
                foreach (PavedPart p in m_Parts)
                {
                    if (!p.Served && p.Doors && !m_Grouped.Contains(p) && Near(group[0], p, near)) group.Add(p);
                }

                m_Grouped.UnionWith(group);
            }

            foreach (List<PavedPart> group in m_Groups) m_Grouped.UnionWith(group);
        }

        static bool Near(PavedPart a, PavedPart b, float metres)
        {
            foreach (Rect2 r in a.Rects)
            {
                var grown = new Rect2(r.Centre, r.Forward, r.HalfSize + metres);
                foreach (Rect2 o in b.Rects)
                {
                    if (Rect2.Overlap(grown, o)) return true;
                }
            }

            return false;
        }

        // ---- the squares ---------------------------------------------------------------------

        bool Grid()
        {
            // Square to the gate, as most terminals are laid out.
            m_Y = m_Site.Gates[0].Forward;
            m_X = m_Site.Gates[0].Right;
            float2 lo = new float2(float.MaxValue, float.MaxValue), hi = -lo;
            void Take(in Rect2 r)
            {
                Span<float2> corners = stackalloc float2[4];
                r.Corners(corners);
                foreach (float2 c in corners)
                {
                    var l = new float2(math.dot(c, m_X), math.dot(c, m_Y));
                    lo = math.min(lo, l);
                    hi = math.max(hi, l);
                }
            }

            foreach (Rect2 r in m_Site.Gates) Take(r);
            foreach (PavedPart p in m_Parts)
            {
                foreach (Rect2 r in p.Rects) Take(r);
            }

            lo -= Around;
            hi += Around;
            float2 size = hi - lo;
            m_Cell = math.max(FineCell, math.sqrt(size.x * size.y / MostCells));
            if (!(m_Cell <= CoarseCell)) return false;
            // The middle of a square on the gate's own line: behind a gate there is often no room to spare.
            lo.x -= m_Cell - Part(math.dot(m_Site.Gates[0].Centre, m_X) - lo.x - m_Cell * 0.5f, m_Cell);
            // And one as near behind it as a way may turn.
            lo.y -= m_Cell - Part(math.dot(m_Site.Gates[0].Centre, m_Y) - m_Site.Gates[0].HalfSize.y - Clear - 0.01f - lo.y - m_Cell * 0.5f, m_Cell);
            size = hi - lo;
            m_Nx = (int)math.ceil(size.x / m_Cell);
            m_Ny = (int)math.ceil(size.y / m_Cell);
            m_Corner = m_X * lo.x + m_Y * lo.y;
            int n = m_Nx * m_Ny;
            m_Flags = new byte[n];
            m_Owner = new short[n];
            m_RailOf = new int[n];
            m_RailOff = new float[n];
            m_Cost = new float[n];
            m_Height = new float[n];
            m_From = new int[n];
            m_Jumped = new bool[n];
            for (int i = 0; i < n; i++)
            {
                m_Cost[i] = float.PositiveInfinity;
                m_Height[i] = float.NaN;
                m_RailOff[i] = float.PositiveInfinity;
                m_From[i] = -1;
            }

            foreach (Rect2 r in m_Site.Blocks) Stamp(r, Clear, (k, _) => m_Flags[k] |= Blocked);
            foreach (Rect2 r in m_Site.Gates) Stamp(r, Clear, (k, _) => m_Flags[k] |= Blocked);
            foreach (SiteLine l in m_Site.Roads) Stamp(l, (k, _) => m_Flags[k] |= Blocked);
            for (int i = 0; i < m_Site.Tracks.Count; i++)
            {
                int track = i;
                if (m_Site.Tracks[i].Crossable)
                {
                    Stamp(m_Site.Tracks[i], (k, off) =>
                    {
                        m_Flags[k] |= Rail;
                        if (off >= m_RailOff[k]) return;
                        m_RailOff[k] = off;
                        m_RailOf[k] = track;
                    });
                }
                else
                {
                    Stamp(m_Site.Tracks[i], (k, _) => m_Flags[k] |= Blocked);
                }
            }

            foreach (PavedPart p in m_Parts)
            {
                if (m_Grouped.Contains(p)) continue;
                foreach (Rect2 r in p.Rects) Stamp(r, Clear, (k, _) => m_Flags[k] |= Blocked);
            }

            for (int g = 0; g < m_Groups.Count; g++)
            {
                short own = (short)(g + 1);
                foreach (PavedPart p in m_Groups[g])
                {
                    foreach (Rect2 r in p.Rects)
                    {
                        Stamp(r, Clear, (k, _) => m_Owner[k] = m_Owner[k] == 0 || m_Owner[k] == own ? own : (short)-1);
                        Stamp(r, 0f, (k, _) => m_Flags[k] |= p.Open ? Inside : Blocked);
                    }
                }
            }

            return true;
        }

        /// <summary>What is left of a length after whole steps.</summary>
        static float Part(float length, float step) => length - math.floor(length / step) * step;

        void Stamp(SiteLine line, Action<int, float> hit)
        {
            for (int i = 1; i < line.Points.Length; i++)
            {
                float2 a = line.Points[i - 1].xz, b = line.Points[i].xz;
                Stamp(new Rect2((a + b) * 0.5f, b - a, new float2(0f, math.distance(a, b) * 0.5f)), line.HalfWidth + Clear, hit);
            }
        }

        /// <summary>Every square whose middle is within some metres of a rectangle, and how far it is.</summary>
        void Stamp(in Rect2 r, float within, Action<int, float> hit)
        {
            float2 at = r.Centre - m_Corner;
            float x = math.dot(at, m_X), y = math.dot(at, m_Y);
            float ex = math.abs(math.dot(r.Right, m_X)) * r.HalfSize.x + math.abs(math.dot(r.Forward, m_X)) * r.HalfSize.y + within;
            float ey = math.abs(math.dot(r.Right, m_Y)) * r.HalfSize.x + math.abs(math.dot(r.Forward, m_Y)) * r.HalfSize.y + within;
            int i0 = math.max(0, (int)math.floor((x - ex) / m_Cell)), i1 = math.min(m_Nx - 1, (int)math.floor((x + ex) / m_Cell));
            int j0 = math.max(0, (int)math.floor((y - ey) / m_Cell)), j1 = math.min(m_Ny - 1, (int)math.floor((y + ey) / m_Cell));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * m_Nx + i;
                    float off = Distance(r, Middle(k));
                    if (off <= within) hit(k, off);
                }
            }
        }

        static float Distance(in Rect2 r, float2 p)
        {
            float2 d = p - r.Centre;
            return math.length(math.max(new float2(math.abs(math.dot(d, r.Right)), math.abs(math.dot(d, r.Forward))) - r.HalfSize, 0f));
        }

        float2 Middle(int k) => m_Corner + m_X * ((k % m_Nx + 0.5f) * m_Cell) + m_Y * ((k / m_Nx + 0.5f) * m_Cell);

        int CellAt(float2 p)
        {
            float2 d = p - m_Corner;
            int i = (int)math.floor(math.dot(d, m_X) / m_Cell), j = (int)math.floor(math.dot(d, m_Y) / m_Cell);
            return i < 0 || j < 0 || i >= m_Nx || j >= m_Ny ? -1 : j * m_Nx + i;
        }

        float HeightOf(int k)
        {
            if (float.IsNaN(m_Height[k])) m_Height[k] = m_Site.HeightAt(Middle(k));
            return m_Height[k];
        }

        /// <summary>Nothing stands there and it is no water: asked once a square, when a way first comes by.</summary>
        bool IsDry(int k)
        {
            if ((m_Flags[k] & Blocked) != 0) return false;
            if ((m_Flags[k] & Asked) == 0) m_Flags[k] |= m_Site.Closed != null && m_Site.Closed(Middle(k)) ? (byte)(Asked | Shut) : Asked;
            return (m_Flags[k] & Shut) == 0;
        }

        /// <summary>Whether a way may run there: free ground, or a place it has reached that lorries drive on.</summary>
        bool IsFree(int k) => k >= 0 && (m_Flags[k] & Rail) == 0 && IsOurs(k) && IsDry(k);

        bool IsOurs(int k) => m_Owner[k] == 0 || (m_Owner[k] > 0 && m_Reached[m_Owner[k] - 1] && IsOpen(m_Owner[k] - 1));

        bool IsOpen(int group) => m_Groups[group][0].Open;   // one that is not stands alone

        /// <summary>The group not reached yet whose edge is at a square; -1 for none.</summary>
        int GoalAt(int k) => m_Owner[k] > 0 && !m_Reached[m_Owner[k] - 1] ? m_Owner[k] - 1 : -1;

        // ---- the search ----------------------------------------------------------------------

        void Search()
        {
            // The first gate with room behind it; any other joins like a place.
            int first = -1;
            for (int g = 0; g < m_Site.Gates.Count; g++)
            {
                int k = Behind(m_Site.Gates[g]);
                if (k < 0) continue;
                if (first >= 0)
                {
                    m_GateAt[k] = g;
                    continue;
                }

                first = g;
                m_GateReached[g] = true;
                m_StartGate = m_Site.Gates[g].Centre;
                m_Start = k;
                m_Flags[k] |= Leaving;   // it may be close to a place: the search goes on from it all the same
                Seed(k);
            }

            if (first < 0) return;
            // Each one reached opens new ground to start from, and the search goes over it all again: not after the last.
            int left = m_Groups.Count + m_GateAt.Count;
            while (m_Heap.Count > 0 && left > 0)
            {
                m_Stop.ThrowIfCancellationRequested();
                (float cost, int k) = Pop();
                if (cost > m_Cost[k]) continue;
                int goal = GoalAt(k);
                bool leaving = (m_Flags[k] & Leaving) != 0;
                if (goal >= 0)
                {
                    if (Leg(k, goal, out float2 end))
                    {
                        Reach(k, goal, end);
                        left--;
                    }

                    if (!leaving) continue;
                }

                if (m_GateAt.TryGetValue(k, out int gate) && !m_GateReached[gate])
                {
                    m_GateReached[gate] = true;
                    left--;
                    Lay(k, m_Site.Gates[gate].Centre);
                    continue;
                }

                int i = k % m_Nx, j = k / m_Nx;
                for (int dj = -1; dj <= 1; dj++)
                {
                    for (int di = -1; di <= 1; di++)
                    {
                        if ((di == 0 && dj == 0) || i + di < 0 || j + dj < 0 || i + di >= m_Nx || j + dj >= m_Ny) continue;
                        int to = k + dj * m_Nx + di;
                        if ((m_Flags[to] & Rail) != 0)
                        {
                            if (di == 0 || dj == 0) Cross(k, m_X * di + m_Y * dj, m_Site.Tracks[m_RailOf[to]]);
                            continue;
                        }

                        bool free = IsFree(to);
                        if (leaving && m_Owner[k] != 0)
                        {
                            // Out of the ground kept free round the places by the gate, where the way itself has room.
                            bool room = (free || IsDry(to)) && HasRoom(Middle(k), Middle(to));
                            if (room && !free) m_Flags[to] |= Leaving;
                            if (!room && GoalAt(to) < 0) continue;
                            free = room;
                        }

                        if (!free && !(GoalAt(to) >= 0 && IsDry(to))) continue;
                        float step = math.length(new float2(di, dj)) * m_Cell;
                        if (math.abs(HeightOf(to) - HeightOf(k)) > MostGrade * step) continue;
                        Offer(to, cost + step, k, false);
                    }
                }
            }
        }

        void Offer(int k, float cost, int from, bool jumped)
        {
            if (!(cost < m_Cost[k])) return;
            m_Cost[k] = cost;
            m_From[k] = from;
            m_Jumped[k] = jumped;
            Push(cost, k);
        }

        /// <summary>A square ways may start from.</summary>
        void Seed(int k) => Offer(k, 0f, -1, false);

        /// <summary>The first free square straight behind a gate; -1 for none.</summary>
        int Behind(in Rect2 gate)
        {
            float from = gate.HalfSize.y + Clear;
            for (float metres = from; metres <= from + 6f; metres += m_Cell * 0.5f)
            {
                float2 p = gate.Centre - gate.Forward * metres;
                int k = CellAt(p);
                if (k < 0 || (m_Flags[k] & Rail) != 0 || m_Owner[k] < 0 || !IsDry(k)) continue;
                return IsClear(gate.Centre, Middle(k), null) ? k : -1;
            }

            return -1;
        }

        /// <summary>From a square at the edge of a group, straight on to it: onto a place lorries drive on, up to the wall of another.</summary>
        bool Leg(int k, int goal, out float2 end)
        {
            float2 p = Middle(k);
            end = p;
            if ((m_Flags[k] & Inside) != 0) return true;   // over a track right onto it
            PavedPart part = null;
            Rect2 at = default;
            float best = float.PositiveInfinity;
            foreach (PavedPart o in m_Groups[goal])
            {
                foreach (Rect2 r in o.Rects)
                {
                    float off = Distance(r, p);
                    if (off >= best) continue;
                    best = off;
                    part = o;
                    at = r;
                }
            }

            if (part == null || best < 0.01f) return false;
            float2 d = p - at.Centre;
            float2 edge = at.Point(math.clamp(new float2(math.dot(d, at.Right), math.dot(d, at.Forward)), -at.HalfSize, at.HalfSize));
            float2 onward = (edge - p) / best;
            // Never from its track's side; a building has its lorry doors on the other.
            if (!part.Open && part.Side != 0 && math.dot(onward, at.Right) * -part.Side < (part.Doors ? 0.7f : -0.1f)) return false;
            end = edge + onward * (part.Open ? 1f : 0.2f);
            foreach (List<SiteLine> lines in new[] { m_Site.Roads, m_Site.Tracks })
            {
                foreach (SiteLine l in lines)
                {
                    if (TerminalGround.DistanceTo(l, end) < l.HalfWidth + 1.5f) return false;
                }
            }

            return IsClear(p, end, m_Groups[goal]);
        }

        /// <summary>Whether a way from a to b meets no block and no part but those of <paramref name="but"/>.</summary>
        bool IsClear(float2 a, float2 b, List<PavedPart> but)
        {
            if (math.distance(a, b) < 0.01f) return true;
            var way = new Rect2((a + b) * 0.5f, b - a, new float2(Width, math.distance(a, b)) * 0.5f);
            foreach (Rect2 r in m_Site.Blocks)
            {
                if (Rect2.Overlap(r, way)) return false;
            }

            foreach (PavedPart p in m_Parts)
            {
                if (but != null && but.Contains(p)) continue;
                foreach (Rect2 r in p.Rects)
                {
                    if (Rect2.Overlap(r, way)) return false;
                }
            }

            return true;
        }

        /// <summary>Whether a way from a to b, with a corner at each, meets no block and no place lorries do not drive onto.</summary>
        bool HasRoom(float2 a, float2 b)
        {
            var way = new Rect2((a + b) * 0.5f, b - a, new float2(Width, math.distance(a, b) + Width) * 0.5f);
            foreach (Rect2 r in m_Site.Blocks)
            {
                if (Rect2.Overlap(r, way)) return false;
            }

            foreach (PavedPart p in m_Parts)
            {
                if (!p.Open && Meets(p.Rects, way)) return false;
            }

            return true;
        }

        static bool Meets(List<Rect2> rects, in Rect2 r)
        {
            foreach (Rect2 o in rects)
            {
                if (Rect2.Overlap(o, r)) return true;
            }

            return false;
        }

        // ---- over the tracks -----------------------------------------------------------------

        /// <summary>
        /// Straight over the track beside a square, and over any so near behind it that no lorry has room between: to the
        /// first free ground, or well onto a place on the far side.
        /// </summary>
        void Cross(int k, float2 towards, SiteLine track)
        {
            float2 from = Middle(k), on = default;
            float2 along = default;
            float near = float.PositiveInfinity;
            for (int i = 1; i < track.Points.Length; i++)
            {
                float2 a = track.Points[i - 1].xz, b = track.Points[i].xz, q = SurfaceGeometry.Nearest(a, b, from);
                float off = math.distance(q, from);
                if (off >= near) continue;
                near = off;
                on = q;
                along = b - a;
            }

            float2 dir = math.normalizesafe(new float2(along.y, -along.x));
            if (math.dot(dir, on - from) < 0f) dir = -dir;
            if (math.dot(dir, towards) < 0.7f) return;
            int goal = -1;
            for (float metres = m_Cell * 0.5f; metres <= LongestCrossing; metres += m_Cell * 0.5f)
            {
                int to = CellAt(from + dir * metres);
                if (to < 0 || !IsDry(to)) return;
                if (to == k) continue;
                int g = GoalAt(to);
                if (goal >= 0 && g != goal) return;   // past the place, or by another
                if (g >= 0)
                {
                    // Onto the place behind the track, far enough for the way to come down to it.
                    goal = g;
                    if (!IsOpen(goal)) return;
                    if ((m_Flags[to] & (Rail | Inside)) != Inside) continue;
                }
                else
                {
                    if (!IsOurs(to)) return;
                    if ((m_Flags[to] & Rail) != 0) continue;
                }

                if (!Over(from, Middle(to), null, out int tracks, out float past)) return;
                if (goal >= 0 && past < RampMetres) continue;
                Offer(to, m_Cost[k] + math.distance(from, Middle(to)) + tracks * CrossingMetres, k, true);
                return;
            }
        }

        /// <summary>
        /// Whether a way may go from a to b over what tracks lie there, and its crossings. Each is square to its track, at a
        /// place where that may be crossed, and none buries the rails of the next.
        /// </summary>
        /// <param name="past">Metres from the level part of the last crossing to b.</param>
        bool Over(float2 a, float2 b, List<WayCrossing> into, out int tracks, out float past)
        {
            tracks = 0;
            past = float.PositiveInfinity;
            float2 dir = math.normalizesafe(b - a);
            var found = new List<WayCrossing>();
            foreach (SiteLine l in m_Site.Tracks)
            {
                float metres = 0f, least = float.PositiveInfinity;
                bool crossed = false;
                for (int i = 1; i < l.Points.Length; i++)
                {
                    float3 p = l.Points[i - 1], q = l.Points[i];
                    float length = math.distance(p.xz, q.xz);
                    least = math.min(least, math.min(math.distance(p.xz, SurfaceGeometry.Nearest(a, b, p.xz)), math.distance(q.xz, SurfaceGeometry.Nearest(a, b, q.xz))));
                    if (!crossed && SurfaceGeometry.Meets(a, b, p.xz, q.xz))
                    {
                        crossed = true;
                        double s = SurfaceGeometry.Cross(a, b, p.xz), t = SurfaceGeometry.Cross(a, b, q.xz);
                        float share = (float)(s / (s - t));
                        float at = metres + share * length;
                        float2 track = (q.xz - p.xz) / math.max(length, 1e-4f);
                        if (!l.Crossable || at < l.CrossFrom || at > l.CrossTo || math.abs(track.x * dir.y - track.y * dir.x) < Square) return false;
                        float3 on = math.lerp(p, q, share);
                        float top = on.y + TerminalGround.CrossingTop, flat = l.HalfWidth + Shoulder;
                        float2 rise = dir * (flat + RampMetres);
                        // A track in a cutting or on a bank is no place to drive over it.
                        if (m_Site.HeightAt(on.xz) > top - 0.02f) return false;
                        foreach (float side in s_Sides)
                        {
                            if (top - m_Site.HeightAt(on.xz + rise * side) > 1f || top - m_Site.HeightAt(on.xz + dir * (flat * side)) > 1f) return false;
                        }

                        found.Add(new WayCrossing { At = on.xz, Along = dir, Flat = flat, Top = top });
                        past = math.min(past, math.distance(on.xz, b) - flat);
                    }

                    metres += length;
                }

                // The end of a track, or one beside the way.
                if (!crossed && least < l.HalfWidth + Width * 0.5f) return false;
            }

            foreach (WayCrossing c in found)
            {
                foreach (WayCrossing o in found)
                {
                    if (TerminalGround.Over(o, c.At) > c.Top + 0.01f) return false;
                }
            }

            tracks = found.Count;
            into?.AddRange(found);
            return tracks > 0;
        }

        // ---- laying --------------------------------------------------------------------------

        void Reach(int k, int goal, float2 end)
        {
            m_Reached[goal] = true;
            Lay(k, end);
            if (!IsOpen(goal)) return;
            // Lorries go on from it.
            for (int i = 0; i < m_Flags.Length; i++)
            {
                if (m_Owner[i] == goal + 1 && (m_Flags[i] & (Inside | Rail)) == Inside && IsDry(i)) Seed(i);
            }
        }

        /// <summary>The way to a square and on to a point: straightened, its corners rounded, and open for others to branch from.</summary>
        void Lay(int k, float2 end)
        {
            var cells = new List<int>();
            for (int c = k; c >= 0; c = m_From[c]) cells.Add(c);
            cells.Reverse();
            var line = new List<float2>();
            var kept = new List<bool>();   // corners that stay as they are
            void Add(float2 p, bool keep)
            {
                line.Add(p);
                kept.Add(keep);
            }

            if (cells[0] == m_Start) Add(m_StartGate, true);
            Add(Middle(cells[0]), cells.Count > 1 && m_Jumped[cells[1]]);
            for (int i = 0; i < cells.Count - 1;)
            {
                int to = i + 1;
                if (m_Jumped[cells[to]])
                {
                    Over(Middle(cells[i]), Middle(cells[to]), m_Ground.Crossings, out _, out _);
                    Add(Middle(cells[to]), true);
                    i = to;
                    continue;
                }

                while (to + 1 < cells.Count && !m_Jumped[cells[to + 1]] && IsStraight(Middle(cells[i]), Middle(cells[to + 1]), cells[to + 1])) to++;
                Add(Middle(cells[to]), to + 1 < cells.Count && m_Jumped[cells[to + 1]]);
                i = to;
            }

            if (math.distance(line[line.Count - 1], end) > 0.05f) Add(end, true);
            if (line.Count < 2) return;
            m_Ground.AddWay(Rounded(line, kept));
            foreach (int c in cells) Seed(c);
            for (int i = 1; i < line.Count; i++)
            {
                float length = math.distance(line[i - 1], line[i]);
                for (float at = 0f; at < length; at += m_Cell)
                {
                    int c = CellAt(math.lerp(line[i - 1], line[i], at / length));
                    if (IsFree(c)) Seed(c);
                }
            }
        }

        /// <summary>Whether a way may run straight from a to b, where <paramref name="last"/> may be at the edge of the place it goes to.</summary>
        bool IsStraight(float2 a, float2 b, int last)
        {
            float length = math.distance(a, b);
            int n = math.max(1, (int)math.ceil(length / (m_Cell * 0.5f)));
            float before = m_Site.HeightAt(a);
            for (int i = 1; i <= n; i++)
            {
                int k = CellAt(math.lerp(a, b, i / (float)n));
                if (k < 0 || (k != last && !IsFree(k))) return false;
                // By the squares' heights, over a few at a time: one step says little.
                if (i % 4 != 0) continue;
                float height = HeightOf(k);
                if (math.abs(height - before) > MostGrade * (length * 4f / n + m_Cell)) return false;
                before = height;
            }

            return true;
        }

        /// <summary>Corners as wide as a lorry likes them where there is room, and as they are where there is none.</summary>
        List<float2> Rounded(List<float2> line, List<bool> kept)
        {
            var round = new List<float2> { line[0] };
            for (int i = 1; i < line.Count - 1; i++)
            {
                float2 into = line[i] - line[i - 1], on = line[i + 1] - line[i];
                float a = math.length(into), b = math.length(on);
                into /= a;
                on /= b;
                float turn = math.acos(math.clamp(math.dot(into, on), -1f, 1f));
                bool rounded = false, sharp = kept[i] || turn < 0.05f || turn > 2.6f;
                foreach (float wanted in s_Radii)
                {
                    if (sharp || rounded) break;
                    float back = wanted * math.tan(turn * 0.5f);
                    if (back > math.min(a, b) * 0.48f) continue;
                    var arc = new List<float2>();
                    int n = math.max(2, (int)math.ceil(turn / 0.2f));
                    float2 from = line[i] - into * back, to = line[i] + on * back;
                    bool free = true;
                    for (int s = 0; s <= n && free; s++)
                    {
                        // A parabola between the two straights: near enough a curve at this size.
                        float t = s / (float)n;
                        float2 p = math.lerp(math.lerp(from, line[i], t), math.lerp(line[i], to, t), t);
                        arc.Add(p);
                        free = IsFree(CellAt(p));
                    }

                    if (!free) continue;
                    round.AddRange(arc);
                    rounded = true;
                }

                if (!rounded) round.Add(line[i]);
            }

            round.Add(line[line.Count - 1]);
            return round;
        }

        static readonly float[] s_Radii = { 15f, 10f, 6f }, s_Sides = { -1f, 1f };

        // ---- the heap ------------------------------------------------------------------------

        void Push(float cost, int cell)
        {
            m_Heap.Add((cost, cell));
            int i = m_Heap.Count - 1;
            while (i > 0)
            {
                int up = (i - 1) / 2;
                if (m_Heap[up].cost <= m_Heap[i].cost) break;
                (m_Heap[up], m_Heap[i]) = (m_Heap[i], m_Heap[up]);
                i = up;
            }
        }

        (float cost, int cell) Pop()
        {
            (float, int) top = m_Heap[0];
            int last = m_Heap.Count - 1;
            m_Heap[0] = m_Heap[last];
            m_Heap.RemoveAt(last);
            for (int i = 0; ;)
            {
                int least = i, l = i * 2 + 1;
                for (int c = l; c <= l + 1 && c < last; c++)
                {
                    if (m_Heap[c].cost < m_Heap[least].cost) least = c;
                }

                if (least == i) return top;
                (m_Heap[least], m_Heap[i]) = (m_Heap[i], m_Heap[least]);
                i = least;
            }
        }
    }
}
