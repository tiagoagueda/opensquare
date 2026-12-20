using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Where the contact wires of one line hang (#1135, #1136, #1143, #1149):
    /// the path of the track or lane below, its supports along it, and the
    /// wire's point at each support. The path is the line's segments end to
    /// end, each sampled in the line's direction; where one segment's end does
    /// not meet the next one's start (a bend through a junction) the path runs
    /// on along a turn between them, built as the lanes' own turns are (a
    /// quadratic through the point where the two lines meet, else a cubic), so
    /// the wire follows the curved track across the junction instead of
    /// cutting the corner. A single turn through a junction is a line of one
    /// piece.
    /// <para>
    /// Wires are straight between supports. On a curve, more supports (pull-offs)
    /// go in wherever a wire would stray further from its own path than the
    /// pantograph's or trolley shoe's sweep allows (<see cref="TramSweep"/>,
    /// <see cref="RailSweep"/>, <see cref="TrolleySweep"/>). At each support a
    /// tram or railway contact wire is pulled to alternate sides (the zigzag,
    /// or stagger), every support of the line in turn, across segment joints,
    /// junction bends and tension lengths; the two ends of an open line hold it
    /// over the track's centre, where the wire runs on into a junction. A loop
    /// has an even number of supports, so the zigzag closes.
    /// </para>
    /// Pure maths in map metres (x east, y up, z north; a plan point is (x, z)),
    /// so it builds without Unity; the presenter draws it.
    /// </summary>
    public sealed class ContactWireLine
    {
        /// <summary>One wire of the line: its offset right of the path's centre, and how far it zigzags either side, metres.</summary>
        public struct Wire
        {
            public float Offset;
            public float Stagger;

            public Wire(float offset, float stagger)
            {
                Offset = offset;
                Stagger = stagger;
            }
        }

        /// <summary>
        /// How far a contact wire may stray from the centre of the track below
        /// it, metres: within the working width of a tram's pantograph (1.0 m
        /// of a 1.4 to 1.6 m head) and of a railway's (1.4 m of a 1.95 m head:
        /// the 0.3 m zigzag and 0.4 m of curve between masts), and for
        /// trolleybus wires the same as a tram's, so they visibly follow the lane.
        /// </summary>
        public const float TramSweep = 0.5f, RailSweep = 0.7f, TrolleySweep = 0.5f;

        /// <summary>
        /// How much larger than life the zigzag is drawn: the true 0.2 or 0.3 m
        /// bends a 2 cm wire by under half a degree, too little to see (#1143).
        /// Measurements (<see cref="Registered"/> with a scale of 1) keep the true figures.
        /// </summary>
        public const float DrawnStagger = 2.5f;

        /// <summary>Distance between the samples of a path, metres.</summary>
        public const float SampleStep = 1f;

        /// <summary>Two pieces whose ends lie further apart than this, in plan, are joined by a turn.</summary>
        const float JoinGap = 0.05f;

        /// <summary>A pull-off never stands nearer than this to another support, metres.</summary>
        const float ShortestPullOff = 1f;

        /// <summary>At most this many pull-offs on one line.</summary>
        public const int MaxPullOffs = 96;

        sealed class Part
        {
            public Vector3[] Points;
            public Vector2[] Rights;
            public float[] Table;
            public float Start;
            public bool Join;

            /// <summary>Which of the given pieces this is, or for a join the piece before it.</summary>
            public int Piece;

            // A join's ends: where it leaves the piece before and meets the piece after, their directions and rights.
            public Vector3 From, To;
            public Vector2 FromDirection, ToDirection, FromRight, ToRight;
            public Dictionary<float, (Vector3[] points, float[] table)> Offsets;

            public float Length => Table[Table.Length - 1];
        }

        readonly List<Part> m_Parts = new List<Part>();

        /// <summary>Length of the whole path, metres, junction turns included.</summary>
        public readonly float Length;

        /// <summary>A loop: the line comes back to where it started, its last support followed by its first.</summary>
        public readonly bool Closed;

        /// <param name="pieces">Each segment's path, sampled in the line's direction of travel (at least two points each).</param>
        /// <param name="closed">Whether the line closes on itself.</param>
        public ContactWireLine(IReadOnlyList<IReadOnlyList<Vector3>> pieces, bool closed)
        {
            var own = new List<Part>();
            for (int n = 0; n < pieces.Count; n++)
            {
                IReadOnlyList<Vector3> piece = pieces[n];
                if (piece == null || piece.Count < 2) continue;
                var points = new Vector3[piece.Count];
                for (int i = 0; i < points.Length; i++) points[i] = piece[i];
                Part part = Build(points);
                part.Piece = n;
                own.Add(part);
            }

            for (int i = 0; i < own.Count; i++)
            {
                if (i > 0) AddJoin(own[i - 1], own[i]);
                m_Parts.Add(own[i]);
            }

            Closed = closed && own.Count > 0;
            if (Closed && own.Count > 0) AddJoin(own[own.Count - 1], own[0]);
            float along = 0f;
            foreach (Part part in m_Parts)
            {
                part.Start = along;
                along += part.Length;
            }

            Length = along;
        }

        void AddJoin(Part before, Part after)
        {
            Vector3 from = before.Points[before.Points.Length - 1], to = after.Points[0];
            if (Plan(to - from).Length() <= JoinGap) return;
            Vector2 d0 = EndDirection(before, true), d3 = EndDirection(after, false);
            Part join = Build(Turn(from, d0, to, d3));
            join.Join = true;
            join.Piece = before.Piece;
            join.From = from;
            join.To = to;
            join.FromDirection = d0;
            join.ToDirection = d3;
            join.FromRight = before.Rights[before.Rights.Length - 1];
            join.ToRight = after.Rights[0];
            join.Offsets = new Dictionary<float, (Vector3[], float[])>();
            m_Parts.Add(join);
        }

        static Vector2 EndDirection(Part part, bool atEnd)
        {
            Vector3[] p = part.Points;
            Vector2 d = atEnd ? Plan(p[p.Length - 1] - p[p.Length - 2]) : Plan(p[1] - p[0]);
            return Normalise(d, new Vector2(0f, 1f));
        }

        static Part Build(Vector3[] points)
        {
            var part = new Part { Points = points, Rights = new Vector2[points.Length], Table = new float[points.Length] };
            for (int i = 1; i < points.Length; i++) part.Table[i] = part.Table[i - 1] + Distance(points[i - 1], points[i]);
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 d = Plan(points[Math.Min(points.Length - 1, i + 1)] - points[Math.Max(0, i - 1)]);
                part.Rights[i] = RightOf(Normalise(d, new Vector2(0f, 1f)));
            }

            return part;
        }

        /// <summary>
        /// A turn from one track's end to another's start, as the lanes turn
        /// through a junction (LaneNetworkBuilder's curvey turn): through the
        /// point where the two lines meet when it lies ahead of both, else a
        /// cubic with tangents half the gap long. Sampled about every <see cref="SampleStep"/>.
        /// </summary>
        public static Vector3[] Turn(Vector3 p0, Vector2 d0, Vector3 p3, Vector2 d3)
        {
            Vector2 a = Plan(p0), b = Plan(p3);
            float gap = (b - a).Length();
            Vector3 c1, c2;
            bool parallel = Math.Abs(Cross(d0, d3)) < (float)Math.Sin(5.0 * Math.PI / 180.0);
            if (!parallel && Meet(a, d0, b, d3, out Vector2 meet) && (meet - a).LengthSquared() > 1e-4f && (meet - b).LengthSquared() > 1e-4f &&
                Vector2.Dot(meet - a, d0) > 0f && Vector2.Dot(b - meet, d3) > 0f)
            {
                var control = new Vector3(meet.X, (p0.Y + p3.Y) * 0.5f, meet.Y);
                c1 = p0 + (control - p0) * (2f / 3f);
                c2 = p3 + (control - p3) * (2f / 3f);
            }
            else
            {
                float tangent = Math.Max(gap * 0.5f, 1f);
                c1 = p0 + new Vector3(d0.X, 0f, d0.Y) * tangent + new Vector3(0f, (p3.Y - p0.Y) / 3f, 0f);
                c2 = p3 - new Vector3(d3.X, 0f, d3.Y) * tangent - new Vector3(0f, (p3.Y - p0.Y) / 3f, 0f);
            }

            float rough = Distance(p0, c1) + Distance(c1, c2) + Distance(c2, p3);
            int steps = Math.Max(8, Math.Min(256, (int)Math.Ceiling(rough / SampleStep)));
            var points = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, u = 1f - t;
                points[i] = u * u * u * p0 + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * p3;
            }

            return points;
        }

        // ------------------------------------------------------------ along the path

        int PartAt(float along, out float local)
        {
            along = Clamp(along, 0f, Length);
            int lo = 0, hi = m_Parts.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (m_Parts[mid].Start <= along) lo = mid;
                else hi = mid - 1;
            }

            local = Clamp(along - m_Parts[lo].Start, 0f, m_Parts[lo].Length);
            return lo;
        }

        static int Locate(float[] table, float distance, out float f)
        {
            int last = table.Length - 1;
            if (distance <= 0f)
            {
                f = 0f;
                return 0;
            }

            if (distance >= table[last])
            {
                f = 1f;
                return last - 1;
            }

            int lo = 0, hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (table[mid] <= distance) lo = mid;
                else hi = mid;
            }

            float span = table[hi] - table[lo];
            f = span > 0f ? (distance - table[lo]) / span : 0f;
            return lo;
        }

        /// <summary>The point of the path's centre a distance along it.</summary>
        public Vector3 PositionAt(float along)
        {
            if (m_Parts.Count == 0) return Vector3.Zero;
            Part part = m_Parts[PartAt(along, out float local)];
            int i = Locate(part.Table, local, out float f);
            return Vector3.Lerp(part.Points[i], part.Points[i + 1], f);
        }

        /// <summary>The right of the path's direction of travel a distance along it, level, unit length.</summary>
        public Vector2 RightAt(float along)
        {
            if (m_Parts.Count == 0) return new Vector2(1f, 0f);
            Part part = m_Parts[PartAt(along, out float local)];
            int i = Locate(part.Table, local, out float f);
            return Normalise(Vector2.Lerp(part.Rights[i], part.Rights[i + 1], f), part.Rights[i]);
        }

        /// <summary>
        /// How far a wire's own path lies to the right of its usual line, from the distance along the line and the wire's
        /// offset, metres (#1322): where the tracks spread round a platform. Null where they run straight on. Not asked for
        /// in a junction.
        /// </summary>
        public Func<float, float, float> Aside;

        /// <summary>Where the given piece starts and ends along the line; false when it has no part in it.</summary>
        public bool PieceSpan(int piece, out float start, out float end)
        {
            foreach (Part part in m_Parts)
            {
                if (part.Join || part.Piece != piece) continue;
                start = part.Start;
                end = part.Start + part.Length;
                return true;
            }

            start = end = 0f;
            return false;
        }

        /// <summary>Added supports and those there already stand no nearer to each other than this, metres.</summary>
        const float LeastApart = 5f;

        /// <summary>
        /// The supports with those round tram stops whose tracks spread (#1322): one where the tracks start to bend, where
        /// they are clear of the platform, and the same at its other end, so the wires between follow them. None on the
        /// platform, but for one longer than a span and a half: two there, a third of the way from each end, clear of the
        /// shelter in its middle. <paramref name="stops"/> in metres along the line; the line's own ends stay.
        /// </summary>
        public List<float> AroundStops(IReadOnlyList<float> stations, IReadOnlyList<(float start, float from, float to, float end)> stops, float spacing)
        {
            var result = new List<float>(stations);
            if (result.Count == 0 || stops == null) return result;
            var order = new List<(float start, float from, float to, float end)>(stops);
            order.Sort((a, b) => a.start.CompareTo(b.start));
            float first = result[0], last = Closed ? float.NaN : result[result.Count - 1], done = float.NegativeInfinity;
            foreach ((float start, float from, float to, float end) in order)
            {
                if (start < done) continue;
                done = end;
                var places = new List<float> { start, from, to, end };
                if (to - from > spacing * 1.5f)
                {
                    places.Add(from + (to - from) / 3f);
                    places.Add(to - (to - from) / 3f);
                }

                result.RemoveAll(s => s != first && s != last && ((s > from && s < to) || places.Exists(p => Math.Abs(p - s) < LeastApart)));
                foreach (float place in places)
                {
                    if (place > 0f && place < Length && !result.Exists(s => Math.Abs(s - place) < LeastApart)) result.Add(place);
                }
            }

            result.Sort();
            return result;
        }

        /// <summary>Which of the given pieces a distance along the line falls on; in a junction turn, the piece before it.</summary>
        public int PieceAt(float along) => m_Parts.Count == 0 ? 0 : m_Parts[PartAt(along, out _)].Piece;

        /// <summary>Whether a distance along the line falls in a junction it turns through (a join between two of its pieces).</summary>
        public bool InJunction(float along) => m_Parts.Count > 0 && m_Parts[PartAt(along, out _)].Join;

        /// <summary>
        /// Which way is the outside of the bend a distance along the line, in
        /// plan: where the turn through a junction bulges away from the straight
        /// line between its ends; the path's right where it is straight or not in a junction.
        /// </summary>
        public Vector2 OutsideAt(float along)
        {
            Vector2 right = RightAt(along);
            if (m_Parts.Count == 0) return right;
            Part part = m_Parts[PartAt(along, out _)];
            if (!part.Join) return right;
            Vector2 middle = Plan(part.Points[part.Points.Length / 2]), chord = (Plan(part.From) + Plan(part.To)) * 0.5f;
            Vector2 bulge = middle - chord;
            if (bulge.Length() < 0.05f) return right;
            return Vector2.Dot(bulge, right) >= 0f ? right : -right;
        }

        /// <summary>
        /// The point of a wire's own path (the track or lane under it, <paramref name="offset"/>
        /// right of the centre) a distance along the line, at the height of the path's centre.
        /// Through a junction it follows its own turn between its own ends, as each lane does.
        /// </summary>
        public Vector3 WireAt(float along, float offset)
        {
            if (m_Parts.Count == 0) return Vector3.Zero;
            Part part = m_Parts[PartAt(along, out float local)];
            if (Aside != null && !part.Join) offset += Aside(along, offset);
            Vector3 result;
            if (!part.Join || Math.Abs(offset) < 1e-4f)
            {
                int i = Locate(part.Table, local, out float f);
                Vector3 a = part.Points[i] + Across(part.Rights[i], offset), b = part.Points[i + 1] + Across(part.Rights[i + 1], offset);
                result = Vector3.Lerp(a, b, f);
            }
            else
            {
                (Vector3[] points, float[] table) path = OffsetJoin(part, offset);
                float share = part.Length > 0f ? local / part.Length : 0f;
                int i = Locate(path.table, share * path.table[path.table.Length - 1], out float f);
                result = Vector3.Lerp(path.points[i], path.points[i + 1], f);
            }

            result.Y = PositionAt(along).Y;
            return result;
        }

        static (Vector3[] points, float[] table) OffsetJoin(Part join, float offset)
        {
            if (join.Offsets.TryGetValue(offset, out var cached)) return cached;
            Vector3[] points = Turn(join.From + Across(join.FromRight, offset), join.FromDirection, join.To + Across(join.ToRight, offset), join.ToDirection);
            var table = new float[points.Length];
            for (int i = 1; i < points.Length; i++) table[i] = table[i - 1] + Distance(points[i - 1], points[i]);
            join.Offsets[offset] = (points, table);
            return (points, table);
        }

        // ------------------------------------------------------------ supports

        /// <summary>
        /// Even distances along a line of this length about <paramref name="spacing"/>
        /// apart, from 0 to the length; a loop's last is left out, its first standing there.
        /// </summary>
        public static List<float> Even(float length, float spacing, bool closed)
        {
            int count = Math.Max(1, (int)Math.Round(length / Math.Max(1e-3f, spacing)));
            var result = new List<float>(count + 1);
            for (int i = 0; i <= count; i++)
            {
                if (closed && i == count) break;
                result.Add(length * i / count);
            }

            return result;
        }

        /// <summary>
        /// Where the supports stand before any pull-off: evenly about
        /// <paramref name="spacing"/> apart along the whole line, plus one
        /// wherever a wire hung <paramref name="lowestWire"/> above the path
        /// would sag nearer than the traction clearance to the path rising
        /// beneath it (at most <paramref name="maxAdded"/> of those).
        /// </summary>
        public List<float> Stations(float spacing, float lowestWire, int maxAdded)
        {
            List<float> along = Even(Length, spacing, Closed);
            if (Closed) along.Add(Length);
            for (int added = 0; added < maxAdded; added++)
            {
                int worstSpan = -1;
                float worstAlong = 0f, worst = 0f;
                for (int i = 0; i + 1 < along.Count; i++)
                {
                    if (along[i + 1] - along[i] < OverheadSpans.ShortestSpan * 2f) continue;
                    Vector3 from = PositionAt(along[i]) + new Vector3(0f, lowestWire, 0f);
                    Vector3 to = PositionAt(along[i + 1]) + new Vector3(0f, lowestWire, 0f);
                    for (int k = 1; k < 8; k++)
                    {
                        float f = k / 8f, d = along[i] + (along[i + 1] - along[i]) * f;
                        float shortfall = OverheadSpans.TractionClearance - (OverheadSpans.WireAt(from, to, f, OverheadSpans.TractionTautness).Y - PositionAt(d).Y);
                        if (shortfall > worst)
                        {
                            worst = shortfall;
                            worstSpan = i;
                            worstAlong = d;
                        }
                    }
                }

                if (worstSpan < 0) break;
                along.Insert(worstSpan + 1, worstAlong);
            }

            if (Closed) along.RemoveAt(along.Count - 1);
            return along;
        }

        /// <summary>How far, at most, the path strays sideways from the straight chord of any of its spans at this spacing, metres.</summary>
        public float LargestSweep(float spacing)
        {
            List<float> along = Even(Length, spacing, Closed);
            if (Closed) along.Add(Length);
            float largest = 0f;
            for (int i = 0; i + 1 < along.Count; i++)
            {
                Vector2 a = Plan(PositionAt(along[i])), b = Plan(PositionAt(along[i + 1]));
                for (int k = 1; k < 4; k++)
                {
                    Vector2 p = Plan(PositionAt(along[i] + (along[i + 1] - along[i]) * k / 4f));
                    largest = Math.Max(largest, ToSegment(p, a, b));
                }
            }

            return largest;
        }

        /// <summary>
        /// Which side a wire is pulled to at support <paramref name="k"/> of
        /// <paramref name="count"/>: -1 left, +1 right, alternately along the
        /// whole line; 0 at the two ends of an open line.
        /// </summary>
        public int Side(int k, int count)
        {
            if (!Closed && (k == 0 || k == count - 1)) return 0;
            return k % 2 == 0 ? -1 : 1;
        }

        /// <summary>
        /// Where a wire meets support <paramref name="k"/>: its own path there,
        /// pulled to the support's side by its zigzag times <paramref name="staggerScale"/>
        /// (1 for the true figure, <see cref="DrawnStagger"/> to draw), at the path's height.
        /// </summary>
        public Vector3 Registered(IReadOnlyList<float> stations, int k, Wire wire, float staggerScale = 1f)
        {
            float along = stations[k];
            float shift = Side(k, stations.Count) * wire.Stagger * staggerScale;
            return WireAt(along, wire.Offset) + Across(RightAt(along), shift);
        }

        /// <summary>
        /// The supports with pull-offs added (at most <see cref="MaxPullOffs"/>),
        /// so that no wire strays further than <paramref name="tolerance"/> from
        /// its own path between two supports, its zigzag at the true figure. A
        /// loop keeps an even number of supports.
        /// </summary>
        public List<float> PullOffs(IReadOnlyList<float> stations, IReadOnlyList<Wire> wires, float tolerance)
        {
            var s = new List<float>(stations);
            if (s.Count == 0 || wires.Count == 0) return s;
            if (Closed) s.Add(Length);
            int added = 0, k = 0;
            while (k + 1 < s.Count)
            {
                float worst = 0f, worstAlong = 0f;
                foreach (Wire wire in wires)
                {
                    float deviation = SpanDeviation(s, k, wire, out float at);
                    if (deviation > worst)
                    {
                        worst = deviation;
                        worstAlong = at;
                    }
                }

                if (worst > tolerance && added < MaxPullOffs && s[k + 1] - s[k] > ShortestPullOff * 2f)
                {
                    s.Insert(k + 1, Clamp(worstAlong, s[k] + ShortestPullOff, s[k + 1] - ShortestPullOff));
                    added++;
                    continue;
                }

                k++;
            }

            if (Closed)
            {
                s.RemoveAt(s.Count - 1);
                if (s.Count % 2 == 1) EvenUp(s);
            }

            return s;
        }

        /// <summary>A loop with an odd number of supports gets one more, in the middle of its longest span, so its zigzag alternates all the way round.</summary>
        void EvenUp(List<float> s)
        {
            int longest = 0;
            float span = -1f;
            for (int i = 0; i < s.Count; i++)
            {
                float next = i + 1 < s.Count ? s[i + 1] : Length + s[0];
                if (next - s[i] > span)
                {
                    span = next - s[i];
                    longest = i;
                }
            }

            float middle = s[longest] + span * 0.5f;
            if (middle >= Length) s.Add(middle - Length);
            else s.Insert(longest + 1, middle);
            s.Sort();
        }

        /// <summary>The furthest any wire strays from its own path between two supports, metres (its zigzag times <paramref name="staggerScale"/>).</summary>
        public float LargestDeviation(IReadOnlyList<float> stations, IReadOnlyList<Wire> wires, float staggerScale = 1f)
        {
            var s = new List<float>(stations);
            if (Closed && s.Count > 0) s.Add(Length);
            float largest = 0f;
            foreach (Wire wire in wires)
            {
                for (int k = 0; k + 1 < s.Count; k++) largest = Math.Max(largest, SpanDeviation(s, k, wire, out _, staggerScale));
            }

            return largest;
        }

        /// <summary>
        /// How far the straight wire between supports k and k+1 of <paramref name="s"/>
        /// strays from its own path, at most, and where along. For a loop the
        /// last entry of <paramref name="s"/> is the line's length, standing for its first support.
        /// </summary>
        float SpanDeviation(List<float> s, int k, Wire wire, out float worstAlong, float staggerScale = 1f)
        {
            int count = Closed ? s.Count - 1 : s.Count;
            int sideA = Side(k, count), sideB = Side(Closed && k + 1 == count ? 0 : k + 1, count);
            Vector2 a = Plan(WireAt(s[k], wire.Offset)) + RightAt(s[k]) * (sideA * wire.Stagger * staggerScale);
            Vector2 b = Plan(WireAt(s[k + 1], wire.Offset)) + RightAt(s[k + 1]) * (sideB * wire.Stagger * staggerScale);
            float length = s[k + 1] - s[k];
            int steps = Math.Max(4, (int)Math.Ceiling(length / SampleStep));
            float worst = 0f;
            worstAlong = s[k] + length * 0.5f;
            for (int i = 0; i <= steps; i++)
            {
                float d = s[k] + length * i / steps;
                float deviation = ToSegment(Plan(WireAt(d, wire.Offset)), a, b);
                if (deviation > worst)
                {
                    worst = deviation;
                    worstAlong = d;
                }
            }

            return worst;
        }

        // ------------------------------------------------------------ fittings

        /// <summary>
        /// Where two paths that start together (a turnout: one track parting into two)
        /// first lie <paramref name="apart"/> metres apart in plan, along the first;
        /// false if they never do. With <paramref name="fromEnd"/>, two paths that end
        /// together (a merge), searched back from their ends.
        /// </summary>
        public static bool Parting(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b, float apart, bool fromEnd, out Vector3 at)
        {
            at = default;
            if (a.Count < 2 || b.Count < 2) return false;
            for (int n = 0; n < a.Count; n++)
            {
                Vector3 p = a[fromEnd ? a.Count - 1 - n : n];
                if (Nearest(b, Plan(p)) >= apart)
                {
                    at = p;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Where two paths cross in plan, if they do (the height halfway between them there).</summary>
        public static bool Crossing(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b, out Vector3 at)
        {
            for (int i = 0; i + 1 < a.Count; i++)
            {
                Vector2 a0 = Plan(a[i]), a1 = Plan(a[i + 1]);
                for (int j = 0; j + 1 < b.Count; j++)
                {
                    Vector2 b0 = Plan(b[j]), b1 = Plan(b[j + 1]);
                    Vector2 r = a1 - a0, q = b1 - b0;
                    float denom = Cross(r, q);
                    if (Math.Abs(denom) < 1e-6f) continue;
                    Vector2 w = b0 - a0;
                    float u = Cross(w, q) / denom, v = Cross(w, r) / denom;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                    at = (Vector3.Lerp(a[i], a[i + 1], u) + Vector3.Lerp(b[j], b[j + 1], v)) * 0.5f;
                    return true;
                }
            }

            at = default;
            return false;
        }

        static float Nearest(IReadOnlyList<Vector3> path, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < path.Count; i++) best = Math.Min(best, ToSegment(p, Plan(path[i]), Plan(path[i + 1])));
            return best;
        }

        /// <summary>
        /// The nodes where wired railway track meets a street or path on the
        /// level (#1141): a node that has an end of a segment with railway
        /// overhead wires and one of a segment that is not railway. No railway
        /// mast may stand there, in the road or on its pavement. Each piece is a
        /// segment's two end nodes, whether it is wired railway, and whether it
        /// is a street, tram track or path instead; a node of <c>default</c> (none) is ignored.
        /// </summary>
        public static HashSet<T> LevelCrossingNodes<T>(IEnumerable<(T start, T end, bool wiredRailway, bool street)> segments)
            where T : IEquatable<T>
        {
            var wired = new HashSet<T>();
            var others = new HashSet<T>();
            var none = default(T);
            foreach ((T start, T end, bool wiredRailway, bool street) in segments)
            {
                if (!wiredRailway && !street) continue;
                HashSet<T> into = wiredRailway ? wired : others;
                if (!start.Equals(none)) into.Add(start);
                if (!end.Equals(none)) into.Add(end);
            }

            wired.IntersectWith(others);
            return wired;
        }

        /// <summary>A road crossing a line on the level, in plan: its centre line and half its full width, pavements included.</summary>
        public readonly struct Road
        {
            public readonly Vector3[] Centre;
            public readonly float HalfWidth;

            public Road(Vector3[] centre, float halfWidth)
            {
                Centre = centre;
                HalfWidth = halfWidth;
            }
        }

        /// <summary>How far clear of a road's edge (its pavement's outer edge) a railway mast stands at a level crossing, metres (#1141).</summary>
        public const float RoadClearance = 1f;

        /// <summary>
        /// At most this far back from a level crossing a mast is moved off the road, metres: a road
        /// that runs on beside the railway is not crossed, and the masts along it stay where they are.
        /// </summary>
        public const float LongestSetBack = 80f;

        /// <summary>Steps in which a support is moved back along the line off a road, metres.</summary>
        const float ClearStep = 0.5f;

        /// <summary>
        /// Whether supports with feet at these offsets right of the path's centre
        /// (<paramref name="feet"/>), a distance along the line, all stand at least
        /// <paramref name="margin"/> clear of every road's edge.
        /// </summary>
        public bool ClearAt(float along, IReadOnlyList<float> feet, IReadOnlyList<Road> roads, float margin = RoadClearance)
        {
            if (m_Parts.Count == 0) return true;
            Vector2 centre = Plan(PositionAt(along)), right = RightAt(along);
            foreach (float foot in feet)
            {
                Vector2 p = centre + right * foot;
                foreach (Road road in roads)
                {
                    if (road.Centre == null || road.Centre.Length < 2) continue;
                    if (Nearest(road.Centre, p) < road.HalfWidth + margin) return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The supports near one end of an open line that crosses roads on the
        /// level there (#1141), moved off them: every support but the end itself
        /// whose feet would stand on a road or its pavements is dropped, and one
        /// goes in where the feet first stand <paramref name="margin"/> clear of
        /// them, so the wires span the crossing from just beyond its edges. The
        /// end keeps its place (the wires run on from it over the crossing); the
        /// caller puts no mast there unless <see cref="ClearAt"/> says it is clear.
        /// A line no foot clears in the half of it nearer that end, or within <see cref="LongestSetBack"/>, is left as it is.
        /// </summary>
        public List<float> ClearOfRoads(IReadOnlyList<float> stations, bool atStart, IReadOnlyList<float> feet, IReadOnlyList<Road> roads, float margin = RoadClearance)
        {
            var s = new List<float>(stations);
            if (Closed || s.Count < 2 || roads == null || roads.Count == 0 || feet == null || feet.Count == 0) return s;
            float clear = -1f;
            for (float d = 0f; d <= Math.Min(Length * 0.5f, LongestSetBack); d += ClearStep)
            {
                if (ClearAt(atStart ? d : Length - d, feet, roads, margin))
                {
                    clear = d;
                    break;
                }
            }

            if (clear <= 0f) return s;
            if (atStart)
            {
                for (int k = s.Count - 2; k >= 1; k--)
                {
                    if (s[k] < clear) s.RemoveAt(k);
                }

                if (s[1] - clear > ShortestPullOff) s.Insert(1, clear);
            }
            else
            {
                float at = Length - clear;
                for (int k = s.Count - 2; k >= 1; k--)
                {
                    if (s[k] > at) s.RemoveAt(k);
                }

                if (at - s[s.Count - 2] > ShortestPullOff) s.Insert(s.Count - 1, at);
            }

            return s;
        }

        // ------------------------------------------------------------ what carries wires (#1119)

        /// <summary>The least length of track between a segment's two junctions that carries wires of its own, metres.</summary>
        public const float LeastStrung = 0.5f;

        /// <summary>
        /// Whether a segment carries wires of its own (#1119): only where its track
        /// is drawn, between the junctions at its two ends. A piece the junctions
        /// at its ends trim back further than it is long (two junctions at a
        /// narrow angle, close together) has no track of its own to hang wires
        /// over; its trimmed curve would run on beyond its ends, over empty ground.
        /// </summary>
        public static bool Strung(float length, float startTrim, float endTrim) =>
            length > 0f && !float.IsNaN(length) && length - Math.Max(0f, startTrim) - Math.Max(0f, endTrim) >= LeastStrung;

        // ------------------------------------------------------------ turnouts (#1149)

        /// <summary>
        /// How a turnout's branch wire meets the main line's wire over the switch:
        /// crossed, the branch wire starting on the far side of the main wire and
        /// crossing it as the tracks part, clamped to it there; or tangential,
        /// the branch wire starting beside the main wire on the branch's side,
        /// held clear above it, and never crossing it, so a fast pantograph runs
        /// smoothly from one onto the other.
        /// </summary>
        public enum TurnoutWiring : byte
        {
            Crossed,
            Tangential,
        }

        /// <summary>A switch whose branch is taken faster than this gets tangential wiring, m/s (80 km/h; switches for 100 km/h and up).</summary>
        public const float TangentialFrom = 80f / 3.6f;

        /// <summary>How far above the main contact wire a tangential branch wire starts, metres.</summary>
        public const float TangentialLift = 0.3f;

        /// <summary>
        /// Where a branch, fed from another section (another line, or the other
        /// track of a crossover), gets its section insulator: on its wire where
        /// its track lies this far from the main track, beyond the switch, metres.
        /// </summary>
        public const float InsulatorApart = 2f;

        /// <summary>The wiring over a switch whose branch is taken at <paramref name="branchSpeed"/> m/s (0: unknown, a slow switch).</summary>
        public static TurnoutWiring Wiring(float branchSpeed) => branchSpeed > TangentialFrom + 1e-3f ? TurnoutWiring.Tangential : TurnoutWiring.Crossed;

        /// <summary>
        /// Which way the branch lies from the main track at a switch, in plan, unit
        /// length: across the main track at its toe, towards the branch's far end.
        /// <paramref name="fromEnd"/> for a trailing switch (two tracks merging),
        /// whose toe is where the two paths end.
        /// </summary>
        public static Vector2 BranchSide(IReadOnlyList<Vector3> main, IReadOnlyList<Vector3> branch, bool fromEnd)
        {
            int n = main.Count;
            Vector2 toe = Plan(fromEnd ? main[n - 1] : main[0]);
            Vector2 into = Normalise(Plan(fromEnd ? main[n - 2] - main[n - 1] : main[1] - main[0]), new Vector2(0f, 1f));
            Vector2 right = RightOf(into);
            Vector2 far = Plan(fromEnd ? branch[0] : branch[branch.Count - 1]) - toe;
            return Vector2.Dot(far, right) >= 0f ? right : -right;
        }

        /// <summary>
        /// How far a branch's contact wire is moved from the toe of its switch,
        /// over the track's centre, as (x across, y up, z across) in map metres:
        /// <paramref name="across"/> to the far side of the main wire for a crossed
        /// turnout, to the branch's side and <see cref="TangentialLift"/> up for a tangential one.
        /// </summary>
        public static Vector3 BranchAtToe(IReadOnlyList<Vector3> main, IReadOnlyList<Vector3> branch, bool fromEnd, TurnoutWiring wiring, float across)
        {
            Vector2 side = BranchSide(main, branch, fromEnd);
            return wiring == TurnoutWiring.Tangential
                ? new Vector3(side.X * across, TangentialLift, side.Y * across)
                : new Vector3(-side.X * across, 0f, -side.Y * across);
        }

        // ------------------------------------------------------------ helpers

        /// <summary>Distance in plan from a point to a straight piece of wire.</summary>
        public static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.LengthSquared();
            float t = l2 > 1e-9f ? Clamp(Vector2.Dot(p - a, ab) / l2, 0f, 1f) : 0f;
            return (p - (a + ab * t)).Length();
        }

        public static Vector2 Plan(Vector3 v) => new Vector2(v.X, v.Z);

        /// <summary>The right of a direction in plan (as Bezier3.RightOf: (z, -x)).</summary>
        public static Vector2 RightOf(Vector2 d) => new Vector2(d.Y, -d.X);

        static Vector3 Across(Vector2 right, float offset) => new Vector3(right.X * offset, 0f, right.Y * offset);

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        static float Distance(Vector3 a, Vector3 b) => (b - a).Length();

        static float Clamp(float v, float lo, float hi) => Math.Min(hi, Math.Max(lo, v));

        static Vector2 Normalise(Vector2 v, Vector2 fallback)
        {
            float l = v.Length();
            return l > 1e-6f ? v / l : fallback;
        }

        static bool Meet(Vector2 p, Vector2 r, Vector2 q, Vector2 s, out Vector2 hit)
        {
            float denominator = Cross(r, s);
            hit = default;
            if (Math.Abs(denominator) < 1e-9f) return false;
            float u = Cross(q - p, s) / denominator;
            hit = p + r * u;
            return true;
        }
    }
}
