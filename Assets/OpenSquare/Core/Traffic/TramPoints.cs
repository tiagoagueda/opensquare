using System;
using System.Collections.Generic;
using System.IO;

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
    /// How a set of tram points lies (<see cref="TramPoints.At"/>, #1295): what a drawing needs to lay the
    /// switch blade (#1284). A branch is the number the traffic keeps for it: the turn the tram takes.
    /// </summary>
    public readonly struct PointsState
    {
        /// <summary>Whether any tram has asked the points yet; until one has they lie no known way.</summary>
        public readonly bool Known;

        /// <summary>The branch they lie for, or are moving to; -1 when not known.</summary>
        public readonly int Branch;

        /// <summary>The branch they lay for before that; the same as <see cref="Branch"/> when they never moved.</summary>
        public readonly int FromBranch;

        /// <summary>Which way <see cref="Branch"/> goes.</summary>
        public readonly PointsLie Lie;

        /// <summary>How far they have moved from <see cref="FromBranch"/> to <see cref="Branch"/>, 0 to 1 (1: they lie there).</summary>
        public readonly float Thrown;

        /// <summary>Locked for a tram: they lie its way and stay so until it has gone over.</summary>
        public readonly bool Locked;

        public PointsState(int branch, int fromBranch, PointsLie lie, float thrown, bool locked)
        {
            Known = branch >= 0;
            Branch = branch;
            FromBranch = fromBranch;
            Lie = lie;
            Thrown = thrown;
            Locked = locked;
        }

        /// <summary>Moving now: no tram may go over them.</summary>
        public bool Moving => Known && Thrown < 1f;
    }

    /// <summary>A tram at a set of points and the branch it takes there (<see cref="TramPoints.Serve"/>).</summary>
    public readonly struct PointsCall
    {
        /// <summary>No tram.</summary>
        public static readonly PointsCall None = new PointsCall(-1, -1, PointsLie.Unknown);

        public readonly int Tram, Branch;
        public readonly PointsLie Lie;

        public PointsCall(int tram, int branch, PointsLie lie)
        {
            Tram = tram;
            Branch = branch;
            Lie = lie;
        }

        /// <summary>Whether there is a tram.</summary>
        public bool Any => Tram >= 0;
    }

    /// <summary>
    /// Tram points and their indicators (#1259; docs/design/TRAFFIC.md "Tram signals"): at a facing
    /// switch on tram track the tram asks for its route (radio, or a loop before the points); the
    /// points move if they lie the other way, take <see cref="ThrowTicks"/>, lock for that tram, and
    /// the indicator beside the track shows which way they lie (a bar leaning left, upright or leaning
    /// right, as Germany's W signals and most of Europe's) once they are locked. A tram's lock lasts
    /// while it keeps asking, and <see cref="StaleTicks"/> after (it has gone over).
    ///
    /// <para>Pure; the traffic keys each set of points by the tram lane whose end it stands at, and each
    /// tick serves it for the tram on it and the first tram coming up to it (<see cref="Serve"/>). A tram
    /// goes over only when they lie its way and have stopped moving (<see cref="MayPass"/>, #1295), and
    /// they never move under one. Only the first tram on the track asks, so of two trams wanting
    /// different branches the one behind waits for the one in front and never the other way round:
    /// nobody waits for good. Holding trams makes the lie part of the traffic's state, so it is saved
    /// (<see cref="Write"/>).</para>
    /// </summary>
    public sealed class TramPoints
    {
        /// <summary>Electric tram points move in about two seconds.</summary>
        public static readonly int ThrowTicks = 2 * SimConstants.TicksPerSecond;

        /// <summary>A lock not asked for again within this long is let go (the tram has gone over).</summary>
        public static readonly int StaleTicks = 2 * SimConstants.TicksPerSecond;

        /// <summary>1: the first (#1295).</summary>
        public const int SaveVersion = 1;

        struct Entry
        {
            public int Branch, FromBranch;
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
                e = new Entry { Branch = branch, FromBranch = branch, Lie = lie, SetAt = tick, LockedBy = tram, LastCall = tick };
                m_Points[points] = e;
                return true; // laid its way at the start
            }

            if (e.LockedBy >= 0 && e.LockedBy != tram && tick <= e.LastCall + (ulong)StaleTicks)
            {
                return false; // another tram's
            }

            if (e.Branch != branch)
            {
                e.FromBranch = e.Branch;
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

        /// <summary>
        /// One tick of a set of points (#1295): <paramref name="over"/> the tram standing or running over
        /// them (its front past them, its tail not), <paramref name="next"/> the first tram coming up to them
        /// on their track. A tram over them keeps them as they lie for it, whoever else asks; once nobody is,
        /// they are the next tram's at once (no need to wait for the last one's lock to run out), and move
        /// for it if they lie another way. With neither they are let go as they lie.
        /// </summary>
        public void Serve(int points, PointsCall over, PointsCall next, ulong tick)
        {
            bool known = m_Points.TryGetValue(points, out Entry e);
            if (over.Any)
            {
                if (!known || e.Branch != over.Branch)
                {
                    // It is on them already (a save from before trams were held, its track rebuilt under it): they lie its way.
                    e = new Entry { Branch = over.Branch, FromBranch = over.Branch, Lie = over.Lie, SetAt = tick };
                }

                e.LockedBy = over.Tram;
                e.LastCall = tick;
                m_Points[points] = e;
                return;
            }

            if (known && e.LockedBy >= 0 && e.LockedBy != next.Tram)
            {
                e.LockedBy = -1;
                m_Points[points] = e;
            }

            if (next.Any)
            {
                Request(points, next.Branch, next.Lie, next.Tram, tick);
            }
        }

        /// <summary>
        /// Whether a tram may go over the points to <paramref name="branch"/> now: they lie that way and have
        /// stopped moving. True too for a tram following another to the same branch; points no tram has asked
        /// yet say no (the next tick's <see cref="Serve"/> lays them).
        /// </summary>
        public bool MayPass(int points, int branch, ulong tick) =>
            m_Points.TryGetValue(points, out Entry e) && e.Branch == branch && tick >= e.SetAt;

        /// <summary>How the points lie at <paramref name="tick"/>, moving or not, and for whom: for drawing the switch.</summary>
        public PointsState At(int points, ulong tick)
        {
            if (!m_Points.TryGetValue(points, out Entry e)) return new PointsState(-1, -1, PointsLie.Unknown, 1f, false);
            float thrown = tick >= e.SetAt ? 1f : Math.Clamp(1f - (e.SetAt - tick) / (float)ThrowTicks, 0f, 1f);
            return new PointsState(e.Branch, e.FromBranch, e.Lie, thrown, tick >= e.SetAt && IsLocked(e, tick));
        }

        static bool IsLocked(in Entry e, ulong tick) => e.LockedBy >= 0 && tick <= e.LastCall + (ulong)StaleTicks;

        /// <summary>The sets of points asked at least once, in order.</summary>
        public void PointsInto(List<int> into)
        {
            into.Clear();
            into.AddRange(m_Points.Keys);
        }

        /// <summary>
        /// After a road edit: points <paramref name="oldPoints"/> of <paramref name="old"/> are
        /// <paramref name="points"/> here, with <paramref name="branch"/> for the branch they lay for, as they
        /// were (a move under way goes on).
        /// </summary>
        public void Carry(TramPoints old, int oldPoints, int points, int branch)
        {
            if (!old.m_Points.TryGetValue(oldPoints, out Entry e)) return;
            e.Branch = e.FromBranch = branch;
            m_Points[points] = e;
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
            return (e.Lie, IsLocked(e, tick));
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

        /// <summary>Saves every set of points, in order.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(Throws);
            w.Write(m_Points.Count);
            foreach (KeyValuePair<int, Entry> kv in m_Points)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Branch);
                w.Write(kv.Value.FromBranch);
                w.Write((byte)kv.Value.Lie);
                w.Write(kv.Value.SetAt);
                w.Write(kv.Value.LockedBy);
                w.Write(kv.Value.LastCall);
            }
        }

        /// <summary>
        /// Reads what <see cref="Write"/> saved, replacing what there was. Points the traffic no longer has
        /// (<paramref name="keep"/>, by points and branch, says no) are left out.
        /// </summary>
        public void Read(BinaryReader r, int version, Func<int, int, bool> keep = null)
        {
            m_Points.Clear();
            Throws = r.ReadInt64();
            int count = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 33, 1 << 20, "tram points");
            for (int i = 0; i < count; i++)
            {
                int points = r.ReadInt32();
                var e = new Entry
                {
                    Branch = r.ReadInt32(), FromBranch = r.ReadInt32(), Lie = (PointsLie)r.ReadByte(),
                    SetAt = r.ReadUInt64(), LockedBy = r.ReadInt32(), LastCall = r.ReadUInt64(),
                };
                if (keep == null || keep(points, e.Branch)) m_Points[points] = e;
            }
        }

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
