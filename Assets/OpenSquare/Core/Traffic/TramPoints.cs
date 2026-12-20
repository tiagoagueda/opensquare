using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Traffic
{
    /// <summary>Which way a set of tram points lies, as its indicator shows it.</summary>
    public enum PointsLie : byte
    {
        /// <summary>Not known yet, or moving: the indicator is dark (or shows "not locked").</summary>
        Unknown,
        Straight,
        Left,
        Right,
    }

    /// <summary>
    /// Tram points and their indicators (#1259; docs/design/TRAFFIC.md "Tram signals"): at a facing
    /// switch on tram track the tram asks for its route (radio, or a loop before the points); the
    /// points move if they lie the other way, take <see cref="ThrowTicks"/>, lock for that tram, and
    /// the indicator beside the track shows which way they lie (a bar leaning left, upright or leaning
    /// right, as Germany's W signals and most of Europe's) once they are locked. A tram's lock lasts
    /// while it keeps asking, and <see cref="StaleTicks"/> after (it has gone over).
    ///
    /// <para>Pure; the traffic keys each set of points by the tram lane whose end it stands at, and
    /// asks every tick for each tram coming up to one. The indicator is information: the traffic does
    /// not hold a tram for its points, so this needs no saving (after a load the points lie the way
    /// the next tram asks).</para>
    /// </summary>
    public sealed class TramPoints
    {
        /// <summary>Electric tram points move in about two seconds.</summary>
        public static readonly int ThrowTicks = 2 * SimConstants.TicksPerSecond;

        /// <summary>A lock not asked for again within this long is let go (the tram has gone over).</summary>
        public static readonly int StaleTicks = 2 * SimConstants.TicksPerSecond;

        struct Entry
        {
            public int Branch;
            public PointsLie Lie;
            public ulong SetAt;
            public int LockedBy;
            public ulong LastCall;
        }

        readonly SortedDictionary<int, Entry> m_Points = new SortedDictionary<int, Entry>();

        /// <summary>Sets of points asked for at least once.</summary>
        public int Count => m_Points.Count;

        /// <summary>Times the points moved.</summary>
        public long Throws { get; private set; }

        /// <summary>
        /// Tram <paramref name="tram"/> asks points <paramref name="points"/> for its branch
        /// <paramref name="branch"/> (an id the caller keeps, e.g. the turn), which goes
        /// <paramref name="lie"/>, at <paramref name="tick"/>. True when they lie its way and are locked for
        /// it; false while they move, or while another tram holds them.
        /// </summary>
        public bool Request(int points, int branch, PointsLie lie, int tram, ulong tick)
        {
            if (!m_Points.TryGetValue(points, out Entry e))
            {
                e = new Entry { Branch = branch, Lie = lie, SetAt = tick, LockedBy = tram, LastCall = tick };
                m_Points[points] = e;
                return true; // laid its way at the start
            }

            if (e.LockedBy >= 0 && e.LockedBy != tram && tick <= e.LastCall + (ulong)StaleTicks)
            {
                return false; // another tram's
            }

            if (e.Branch != branch)
            {
                e.Branch = branch;
                e.Lie = lie;
                e.SetAt = tick + (ulong)ThrowTicks;
                Throws++;
            }

            e.LockedBy = tram;
            e.LastCall = tick;
            m_Points[points] = e;
            return tick >= e.SetAt;
        }

        /// <summary>The tram has gone over: the points are free for the next.</summary>
        public void Release(int points, int tram)
        {
            if (m_Points.TryGetValue(points, out Entry e) && e.LockedBy == tram)
            {
                e.LockedBy = -1;
                m_Points[points] = e;
            }
        }

        /// <summary>
        /// What the indicator at <paramref name="points"/> shows at <paramref name="tick"/>: the way they lie
        /// (<see cref="PointsLie.Unknown"/> while they move or before any tram asked), and whether they are
        /// locked for a tram.
        /// </summary>
        public (PointsLie lie, bool locked) Indication(int points, ulong tick)
        {
            if (!m_Points.TryGetValue(points, out Entry e)) return (PointsLie.Unknown, false);
            if (tick < e.SetAt) return (PointsLie.Unknown, false);
            bool locked = e.LockedBy >= 0 && tick <= e.LastCall + (ulong)StaleTicks;
            return (e.Lie, locked);
        }

        /// <summary>The indicator's lamps, drawn as a European head's bars (a bar leaning the way the points lie; the dot while they move).</summary>
        public TramLamps LampsAt(int points, ulong tick)
        {
            (PointsLie lie, bool locked) = Indication(points, tick);
            TramLamps lamps = lie switch
            {
                PointsLie.Straight => TramLamps.BarVertical,
                PointsLie.Left => TramLamps.BarLeft,
                PointsLie.Right => TramLamps.BarRight,
                _ => TramLamps.None,
            };
            return locked ? lamps : lamps == TramLamps.None ? TramLamps.None : lamps | TramLamps.Flashing;
        }

        /// <summary>Forgets every set of points (the traffic was rebuilt).</summary>
        public void Clear() => m_Points.Clear();

        /// <summary>
        /// Which way each branch out of a set of points goes, from the heading into the points
        /// (<paramref name="hx"/>, <paramref name="hz"/>, on the ground; +x east, +z north) and each branch's
        /// heading out of them: the branch nearest straight on is <see cref="PointsLie.Straight"/> when it
        /// bends less than <paramref name="straightDegrees"/> or when every branch bends the same way; the
        /// others <see cref="PointsLie.Left"/> or <see cref="PointsLie.Right"/> by the side they bend to.
        /// </summary>
        public static PointsLie[] LiesOf(double hx, double hz, IReadOnlyList<(double x, double z)> branches, double straightDegrees = 12.0)
        {
            int n = branches.Count;
            var lies = new PointsLie[n];
            var angles = new double[n];
            int nearest = -1;
            bool anyLeft = false, anyRight = false;
            for (int i = 0; i < n; i++)
            {
                (double bx, double bz) = branches[i];
                double cross = hx * bz - hz * bx; // > 0: the branch bends to the left (anticlockwise seen from above)
                double dot = hx * bx + hz * bz;
                angles[i] = Math.Atan2(cross, dot) * 180.0 / Math.PI;
                if (nearest < 0 || Math.Abs(angles[i]) < Math.Abs(angles[nearest])) nearest = i;
                anyLeft |= angles[i] > 0;
                anyRight |= angles[i] < 0;
            }

            for (int i = 0; i < n; i++)
            {
                lies[i] = angles[i] > 0 ? PointsLie.Left : angles[i] < 0 ? PointsLie.Right : PointsLie.Straight;
            }

            if (n > 1 && nearest >= 0 && (Math.Abs(angles[nearest]) < straightDegrees || !(anyLeft && anyRight)))
            {
                lies[nearest] = PointsLie.Straight;
            }

            return lies;
        }
    }
}
