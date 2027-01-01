using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Shipping
{
    /// <summary>
    /// A ship's place alongside a quay or a jetty (#2127): parallel to its front edge on the water side, the hull clear of it by
    /// <see cref="GapMetres"/>, the middle of the hull at the middle of its berth.
    /// </summary>
    public readonly struct ShipPlace
    {
        /// <summary>Metres between the hull and the front edge: the fenders.</summary>
        public const float GapMetres = 1.5f;

        /// <summary>How much further out a ship may lie at a quay shorter than itself, where its ends would touch the shore.</summary>
        public const float MostMetresOut = 12f;

        /// <summary>The middle of the hull.</summary>
        public readonly Vector2 At;

        /// <summary>Out to the water, square to the front edge; unit length.</summary>
        public readonly Vector2 Out;

        /// <summary>The front edge: from <see cref="From"/> to <see cref="To"/> metres along it (<see cref="Along"/>) from the point abreast of the ship, <see cref="Off"/> metres from the middle of the hull.</summary>
        public readonly float From, To, Off;

        /// <summary>Whether other ships lie at the same quay, whose places are kept clear.</summary>
        public readonly bool Shared;

        public ShipPlace(Vector2 at, Vector2 outward, float from, float to, float off, bool shared = false)
        {
            At = at;
            Out = outward;
            From = from;
            To = to;
            Off = off;
            Shared = shared;
        }

        /// <summary>Along the front edge, with the water to the left: a berth's +X (<see cref="PortBerth.Ship"/>).</summary>
        public Vector2 Along => new Vector2(Out.Y, -Out.X);

        static Vector2 Facing(float heading) => new Vector2((float)Math.Sin(heading * Math.PI / 180.0), (float)Math.Cos(heading * Math.PI / 180.0));

        /// <summary>
        /// The place of berth <paramref name="slot"/> of <paramref name="count"/> on a line of berths, which share its usable length
        /// evenly: the first at its +X end, the next towards -X, as their fleet has them off the quay
        /// (<see cref="Transit.SeaFreightBoats.BerthAt"/>: to the right of a ship that comes in from the sea). At a quay shorter than the ship it lies further out, <see cref="MostMetresOut"/> at most, if
        /// <paramref name="water"/> says its ends would touch the shore. False when no berth of the line is for ships alongside.
        /// </summary>
        public static bool TryAt(IReadOnlyList<PortBerth> berths, int slot, int count, float length, float beam, Func<Vector2, bool> water, out ShipPlace place)
        {
            place = default;
            float total = 0f;
            int first = -1, last = -1;
            for (int i = 0; i < (berths?.Count ?? 0); i++)
            {
                if (!berths[i].Usable || berths[i].Side != PortMooringSide.Alongside) continue;
                total += berths[i].LengthMetres;
                if (first < 0) first = i;
                last = i;
            }

            if (first < 0) return false;
            count = Math.Max(1, count);
            float want = total * (count - 1 - Math.Max(0, Math.Min(count - 1, slot)) + 0.5f) / count;
            int at = first;
            for (int i = first; i <= last; i++)
            {
                if (!berths[i].Usable || berths[i].Side != PortMooringSide.Alongside) continue;
                at = i;
                if (want <= berths[i].LengthMetres) break;
                want -= berths[i].LengthMetres;
            }

            PortBerth b = berths[at];
            Vector2 n = Facing(b.Heading), u = new Vector2(n.Y, -n.X);
            Vector2 front = new Vector2(b.X, b.Z) + u * (want - b.LengthMetres * 0.5f);
            float from = Vector2.Dot(new Vector2(berths[first].X, berths[first].Z) - front, u) - berths[first].LengthMetres * 0.5f;
            float to = Vector2.Dot(new Vector2(berths[last].X, berths[last].Z) - front, u) + berths[last].LengthMetres * 0.5f;
            float off = beam * 0.5f + GapMetres;
            place = new ShipPlace(front + n * off, n, from, to, off, count > 1);
            for (int m = 0; water != null && m <= MostMetresOut; m++)
            {
                var further = new ShipPlace(front + n * (off + m), n, from, to, off + m, count > 1);
                if (further.Ashore(further.At, u, length, beam, water) > 0) continue;
                place = further;
                break;
            }

            return true;
        }

        /// <summary>The place of a ship whose middle is to be at <paramref name="at"/> (<see cref="PortMooring"/>, a cruise ship's call), when that is alongside one of a line's berths; else false.</summary>
        public static bool TryNear(IReadOnlyList<PortBerth> berths, Vector2 at, float beam, out ShipPlace place)
        {
            place = default;
            for (int i = 0; i < (berths?.Count ?? 0); i++)
            {
                PortBerth b = berths[i];
                if (b.Side != PortMooringSide.Alongside) continue;
                Vector2 n = Facing(b.Heading), u = new Vector2(n.Y, -n.X), d = at - new Vector2(b.X, b.Z);
                float x = Vector2.Dot(d, u), z = Vector2.Dot(d, n), off = beam * 0.5f + GapMetres;
                if (Math.Abs(x) > b.LengthMetres * 0.5f + 1f || Math.Abs(z - off) > 3f) continue;
                float from = float.PositiveInfinity, to = float.NegativeInfinity;
                foreach (PortBerth o in berths)
                {
                    float m = Vector2.Dot(new Vector2(o.X, o.Z) - at, u);
                    from = Math.Min(from, m - o.LengthMetres * 0.5f);
                    to = Math.Max(to, m + o.LengthMetres * 0.5f);
                }

                place = new ShipPlace(at + n * (off - z), n, from, to, off);
                return true;
            }

            return false;
        }

        /// <summary>
        /// How many of the points round a hull are not on free water: over the quay, in another ship's place at it, or over land.
        /// Right at the front edge it is water, however coarse the map's water is there.
        /// </summary>
        public int Ashore(Vector2 at, Vector2 heading, float length, float beam, Func<Vector2, bool> water)
        {
            const int Steps = 8;
            var side = new Vector2(heading.Y, -heading.X);
            int ashore = 0;
            for (int i = 0; i <= Steps; i++)
            {
                for (int j = -1; j <= 1; j++)
                {
                    Vector2 p = at + heading * (length * ((float)i / Steps - 0.5f)) + side * (beam * 0.5f * j);
                    if (!Free(p, length, beam, water)) ashore++;
                }
            }

            return ashore;
        }

        bool Free(Vector2 p, float length, float beam, Func<Vector2, bool> water)
        {
            const float Edge = 12f;
            float x = Vector2.Dot(p - At, Along), z = Vector2.Dot(p - At, Out) + Off;
            if (x >= From && x <= To)
            {
                if (z < GapMetres * 0.5f && z > -Edge * 4f) return false;
                if (Shared && z >= 0f && z < beam + GapMetres * 2f && Math.Abs(x) > length * 0.5f + GapMetres) return false;
                if (z >= 0f && z <= Edge) return true;
            }

            return water == null || water(p);
        }
    }

    /// <summary>
    /// The last stretch of a ship's course to its place alongside, and the first away from it (#2127). The boats' traffic sails a
    /// ship to a point at the quay, bow first; this is the way it is seen to go instead: it leaves that course some lengths off,
    /// turns on the water until it is parallel to the quay, and goes sideways to its place, as with tugs; away from it the same
    /// backwards. It is where its course would have it at both ends of the stretch, so it takes as long and nothing of the
    /// simulation changes: only what is drawn reads it. Of several ways it takes the first whose hull touches neither
    /// the quay, another ship's place nor land: a curve; where there is no room for one, turned by tugs on the way; out of a
    /// basin too narrow to turn in, stern first until there is room. With none of them clear, the one that is most so.
    /// A whole function of its course, its place and the water: the same after a load.
    /// </summary>
    public sealed class BerthCourse
    {
        const int Samples = 32;

        /// <summary>The cosine of the most a ship turns on a curve in a twentieth of its length, 11.5 degrees: a circle a quarter of its length from the middle. Tighter is not taken; drawn only (an estimate).</summary>
        const float Tightest = 0.98f;

        const int TooTight = 1_000_000;

        enum Way : byte { Curve, Tugs, Astern }

        readonly Vector2[] m_Points;   // the course, from the berth outwards
        readonly float[] m_Runs;
        readonly bool m_Leaving;
        readonly ShipPlace m_Place;
        readonly float m_Length, m_Beam;
        readonly Vector2 m_Bow;        // its heading alongside

        // The way taken: metres of its course it is for, of those the ones sideways, and how far off the place these begin.
        Way m_Way;
        float m_Reach, m_Aside, m_Off, m_TurnAt;
        readonly Vector2[] m_Curve = new Vector2[Samples + 1];
        readonly float[] m_CurveRuns = new float[Samples + 1];

        /// <summary>Points of the hull that come over the quay, another ship's place or land on the way, over all steps looked at; 0 for a clear way.</summary>
        public int Ashore { get; private set; }

        /// <summary>The way its bow points alongside.</summary>
        public Vector2 Bow => m_Bow;

        /// <summary>Metres of the course from the berth within which the ship is not on it.</summary>
        public float Reach => m_Way == Way.Astern ? m_TurnAt + m_Length : m_Reach;

        /// <param name="path">Its course: to the berth, or away from it when <paramref name="leaving"/>.</param>
        /// <param name="water">Whether there is water at a point; null for water everywhere.</param>
        /// <param name="arrives">The way ships come in to the berth, for the way it lies there: the same for its course in and its
        /// course out, which may be others, or it would turn round as it leaves. Null: as <paramref name="path"/> itself goes.</param>
        public BerthCourse(IReadOnlyList<Vector2> path, bool leaving, in ShipPlace place, float length, float beam, Func<Vector2, bool> water, Vector2? arrives = null)
        {
            m_Leaving = leaving;
            m_Place = place;
            m_Length = length;
            m_Beam = beam;
            m_Points = new Vector2[path.Count];
            m_Runs = new float[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                m_Points[i] = path[leaving ? i : path.Count - 1 - i];
                if (i > 0) m_Runs[i] = m_Runs[i - 1] + Vector2.Distance(m_Points[i - 1], m_Points[i]);
            }

            // It lies the way it comes in, bow along the berth's +X when it comes straight at the quay; it came the way it leaves.
            Vector2 inward = arrives ?? (m_Points.Length > 0 ? m_Points[0] - Course(length * 2.5f, out _) : default);
            m_Bow = Vector2.Dot(inward, place.Along) >= -0.2f * inward.Length() ? place.Along : -place.Along;
            Choose(water);
        }

        float Total => m_Runs.Length == 0 ? 0f : m_Runs[m_Runs.Length - 1];

        // The course a distance from the berth, and the way outwards there.
        Vector2 Course(float x, out Vector2 outward)
        {
            outward = m_Place.Out;
            if (m_Points.Length == 0) return m_Place.At;
            int i = 1;
            while (i < m_Points.Length - 1 && m_Runs[i] < x) i++;
            if (i >= m_Points.Length) return m_Points[0];
            Vector2 d = m_Points[i] - m_Points[i - 1];
            float l = m_Runs[i] - m_Runs[i - 1];
            if (l > 1e-3f) outward = d / l;
            return Vector2.Lerp(m_Points[i - 1], m_Points[i], l > 1e-3f ? Math.Max(0f, Math.Min(1f, (x - m_Runs[i - 1]) / l)) : 0f);
        }

        void Choose(Func<Vector2, bool> water)
        {
            float[] reaches = { 2.5f, 4f, 1.5f }, offs = { Math.Max(m_Length * 0.6f, m_Beam * 1.5f + 3f), m_Beam * 1.5f + 3f };
            (Way way, float reach, float off) best = default;
            int least = int.MaxValue;
            // Where ships share a quay, straight first: one that leaves and one that comes would cross on their curves.
            Way[] ways = m_Place.Shared ? new[] { Way.Tugs, Way.Curve, Way.Astern } : new[] { Way.Curve, Way.Tugs, Way.Astern };
            for (int w = 0; w < (m_Leaving ? 3 : 2) && least > 0; w++)
            {
                for (int k = 0; k < reaches.Length * offs.Length && least > 0; k++)
                {
                    Take(ways[w], reaches[k / offs.Length], offs[k % offs.Length], water);
                    int ashore = Count(water, least);
                    if (ashore >= least) continue;
                    least = ashore;
                    best = (ways[w], reaches[k / offs.Length], offs[k % offs.Length]);
                }
            }

            Take(best.way, best.reach, best.off, water);
            Ashore = least;
        }

        void Take(Way way, float lengths, float off, Func<Vector2, bool> water)
        {
            m_Way = way;
            m_Off = off;
            m_Reach = Math.Min(Total, m_Length * lengths);
            m_Aside = Math.Min(off, m_Reach * 0.5f);
            m_TurnAt = 0f;
            Vector2 a = m_Place.At + m_Place.Out * off, b = Course(m_Reach, out Vector2 outward);
            Vector2 from = m_Leaving ? m_Bow : -m_Bow;
            float handle = way == Way.Curve ? Vector2.Distance(a, b) * 0.4f : 0f;
            Vector2 a1 = a + from * handle, b1 = b - outward * handle;
            for (int i = 0; i <= Samples; i++)
            {
                float t = (float)i / Samples, s = 1f - t;
                m_Curve[i] = way == Way.Curve ? a * (s * s * s) + a1 * (3f * s * s * t) + b1 * (3f * s * t * t) + b * (t * t * t) : Vector2.Lerp(a, b, t);
                m_CurveRuns[i] = i == 0 ? 0f : m_CurveRuns[i - 1] + Vector2.Distance(m_Curve[i - 1], m_Curve[i]);
            }

            if (way != Way.Astern) return;
            // Where it begins to turn round, over a length of its course: the first place from which there is room for it every way.
            m_TurnAt = Total + m_Length;
            for (float x = m_Reach; x < Total - m_Length; x += m_Length * 0.25f)
            {
                if (!Round(Course(x, out _), water) || !Round(Course(x + m_Length * 0.5f, out _), water) || !Round(Course(x + m_Length, out _), water)) continue;
                m_TurnAt = x;
                break;
            }
        }

        bool Round(Vector2 at, Func<Vector2, bool> water)
        {
            float corner = (float)Math.Sqrt(m_Length * m_Length + m_Beam * m_Beam) * 0.5f;
            for (int i = 0; water != null && i < 16; i++)
            {
                double a = i * Math.PI / 8.0;
                if (!water(at + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * corner)) return false;
            }

            return true;
        }

        int Count(Func<Vector2, bool> water, int enough)
        {
            // Alongside it lies where it lies, whatever the way: what is ashore there is no reason for another.
            int rest = m_Place.Ashore(m_Place.At, m_Bow, m_Length, m_Beam, water), ashore = 0;
            float step = Math.Max(1f, m_Length * 0.05f);
            Vector2 was = m_Bow;
            for (float x = step; x < m_Reach && ashore < enough; x += step)
            {
                At(x, out Vector2 at, out Vector2 heading);
                // A curve that turns on the spot is none: tugs do that better, whatever they come over.
                if (m_Way == Way.Curve && Vector2.Dot(heading, was) < Tightest) return TooTight;
                was = heading;
                ashore += Math.Max(0, m_Place.Ashore(at, heading, m_Length, m_Beam, water) - rest);
            }

            return ashore;
        }

        /// <summary>Where the ship is and the way its bow points, <paramref name="fromBerth"/> metres of its course from the berth.</summary>
        public void At(float fromBerth, out Vector2 at, out Vector2 heading)
        {
            float x = Math.Max(0f, fromBerth);
            heading = m_Bow;
            if (x <= m_Aside || m_Reach <= 0f)
            {
                at = m_Place.At + m_Place.Out * (m_Off * (m_Aside > 0f ? Smooth(x / m_Aside) : 0f));
                return;
            }

            Vector2 outward;
            if (x >= m_Reach)
            {
                at = Course(x, out outward);
                heading = m_Leaving ? outward : -outward;
                if (m_Way == Way.Astern) heading = Turned(-heading, heading, (x - m_TurnAt) / m_Length);
                return;
            }

            // From rest beside its place to the speed of its course where it joins that.
            float over = m_Reach - m_Aside, t = (x - m_Aside) / over, all = m_CurveRuns[Samples], end = Math.Min(over, all * 3f);
            float run = all * t * t * (3f - 2f * t) + end * t * t * (t - 1f);
            int i = 1;
            while (i < Samples && m_CurveRuns[i] < run) i++;
            float piece = m_CurveRuns[i] - m_CurveRuns[i - 1], u = piece > 1e-4f ? Math.Max(0f, Math.Min(1f, (run - m_CurveRuns[i - 1]) / piece)) : 0f;
            at = Vector2.Lerp(m_Curve[i - 1], m_Curve[i], u);
            if (m_Way == Way.Curve)
            {
                // Between the pieces' directions, so that it does not turn in steps.
                Vector2 d = Vector2.Lerp(Direction(i - 1), Direction(i), u);
                if (d.LengthSquared() > 1e-6f) heading = Vector2.Normalize(m_Leaving ? d : -d);
                return;
            }

            Course(m_Reach, out outward);
            Vector2 then = m_Leaving ? outward : -outward;
            heading = Turned(m_Bow, m_Way == Way.Astern ? -then : then, all > 0f ? run / all : 1f);
        }

        // The direction of the curve at a sample.
        Vector2 Direction(int i)
        {
            if (i == 0) return m_Leaving ? m_Bow : -m_Bow;
            if (i == Samples)
            {
                Course(m_Reach, out Vector2 outward);
                return outward;
            }

            Vector2 d = m_Curve[i + 1] - m_Curve[i - 1];
            float l = d.Length();
            return l > 1e-4f ? d / l : default;
        }

        static float Smooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }

        // From one heading to another the shorter way round, to starboard when they are opposite.
        static Vector2 Turned(Vector2 from, Vector2 to, float t)
        {
            double a = Math.Atan2(from.X, from.Y), d = Math.Atan2(to.X, to.Y) - a;
            while (d <= -Math.PI + 1e-4) d += 2.0 * Math.PI;
            while (d > Math.PI + 1e-4) d -= 2.0 * Math.PI;
            a += d * Smooth(t);
            return new Vector2((float)Math.Sin(a), (float)Math.Cos(a));
        }
    }
}
