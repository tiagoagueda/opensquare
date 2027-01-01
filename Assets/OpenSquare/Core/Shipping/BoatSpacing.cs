using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Shipping
{
    /// <summary>What holds a boat back from its free speed this step (issue #955).</summary>
    public enum BoatHold : byte
    {
        /// <summary>Nothing: it sails at its speed and the lane's limit.</summary>
        None,

        /// <summary>Keeping a safe gap behind the boat ahead, or waiting in line behind it.</summary>
        Following,

        /// <summary>Meeting a boat head-on that it cannot pass yet (both slow, then stand aside).</summary>
        Meeting,

        /// <summary>Crossing courses with a boat on its starboard side: it slows to let it pass.</summary>
        GivingWay,

        /// <summary>Waiting at the end of a lane too narrow for two until the boat coming the other way has passed.</summary>
        OneWay,

        /// <summary>Waiting off its berth until the boat moored there leaves.</summary>
        Berth,
    }

    /// <summary>The tunables of boats keeping clear of each other (<see cref="BoatSpacing"/>).</summary>
    public sealed class BoatSpacingRules
    {
        /// <summary>Off: boats sail through each other, as before issue #955 (tests of other things).</summary>
        public bool Enabled = true;

        /// <summary>Least gap, bow to stern, metres; plus <see cref="GapPerLength"/> of the boat's own length.</summary>
        public float MinGap = 15f;
        public float GapPerLength = 0.25f;

        /// <summary>Time gap kept behind the boat ahead, seconds (the gap grows with speed).</summary>
        public float Headway = 8f;

        /// <summary>Water kept between two boats side by side, and from a lane's bank, metres.</summary>
        public float SideMargin = 5f;

        /// <summary>How far a boat may stand aside off a course with no width (open legs off the network), metres.</summary>
        public float OpenWaterSide = 100f;

        /// <summary>How fast a boat moves across its lane to stand aside, metres a second.</summary>
        public float LateralRate = 1f;

        /// <summary>How far ahead in time crossing courses are looked at, seconds.</summary>
        public float CrossingHorizon = 30f;

        /// <summary>
        /// How often each boat looks again at the boats around it, seconds
        /// (boats are slow: at most a few metres between looks). Boats look
        /// in turns, by id, so a tick plans only some of them.
        /// </summary>
        public float PlanSeconds = 0.5f;

        /// <summary>The approach to a one-way lane in which two boats decide who goes first, metres (plus their stopping distances).</summary>
        public float NarrowEntry = 200f;

        /// <summary>The longest stretch of a one-way lane looked along, metres.</summary>
        public float NarrowRun = 3000f;

        /// <summary>The farthest any boat looks for others, metres.</summary>
        public float MaxLook = 2000f;

        /// <summary>The longest half length of a boat looked for (the farthest a stern reaches from its centre), metres.</summary>
        public float MaxHalfLength = 175f;

        /// <summary>
        /// After this long stopped in a stand-off (meeting head-on with no
        /// room to pass, or crossing in a ring of boats each giving way to the
        /// next), a boat squeezes past slowly, so the water never locks up, seconds.
        /// </summary>
        public float GiveUpSeconds = 180f;

        /// <summary>The cells of the index boats are found by, metres.</summary>
        public float CellSize = 250f;

        public float GapFor(BoatType type) => MinGap + GapPerLength * type.LengthM;
    }

    /// <summary>
    /// How boats keep clear of each other (issue #955), worked out for every
    /// boat at the start of each <see cref="BoatTraffic.Step"/> from where all
    /// boats were then, so the order boats move in does not matter:
    /// <list type="bullet">
    /// <item><b>Keeping apart:</b> behind a boat going the same way, a boat
    /// keeps a gap that grows with its speed (<see cref="BoatSpacingRules.Headway"/>)
    /// and with how far the boat ahead needs to stop, so it can always stop
    /// behind it (a safe-distance form of the road traffic's car-following,
    /// #11, #141). Boats wait in line one behind another at movable bridges,
    /// locks and berths this way.</item>
    /// <item><b>Passing:</b> boats meeting head-on each stand aside to their
    /// starboard, as far as the lane's width allows; a faster boat overtakes
    /// a slower one on its port side where the lane is wide enough for both,
    /// and otherwise follows it.</item>
    /// <item><b>One-way lanes:</b> a lane too narrow for two of a boat is
    /// sailed in turns: a boat waits short of it while one comes the other
    /// way through it; two arriving at its ends together go by id.</item>
    /// <item><b>Crossings:</b> the boat with the other on its starboard side
    /// gives way when their courses would bring them together.</item>
    /// <item><b>Berths:</b> a boat bound for where another is moored waits
    /// off it until it leaves. Not a cargo ship for another: their fleet gives
    /// each its own berth, and keeps those without one at anchor.</item>
    /// </list>
    /// Boats are found through a grid of cells (sorted keys, no hashing), so a
    /// step costs about the boats near each boat, not every pair.
    /// Deterministic: it reads only the boats' saved state, in id order.
    /// </summary>
    public sealed class BoatSpacing
    {
        public readonly BoatSpacingRules Rules;

        const int IndexBits = 20;
        const long IndexMask = (1L << IndexBits) - 1;

        /// <summary>One boat as the others see it this step, side by side in memory so looking around stays cheap.</summary>
        struct Snap
        {
            public Vector2 Pos, Centre, Head;
            public float Side, Half, Beam, Speed, Accel, Lateral, Cruise;
            public int Id;
            public BoatState State;
        }

        Snap[] m_Snap = Array.Empty<Snap>();
        long[] m_Keys = Array.Empty<long>();
        int[] m_Stamp = Array.Empty<int>();
        int m_KeyCount;
        int m_StampNow;
        IReadOnlyList<Boat> m_Boats;
        readonly List<int> m_Found = new List<int>();

        /// <summary>How many boats looked around in the last step (for the cost check).</summary>
        public int LastPlanned { get; private set; }

        public BoatSpacing(BoatSpacingRules rules = null)
        {
            Rules = rules ?? new BoatSpacingRules();
        }

        /// <summary>
        /// Works out what holds back each boat under way whose turn it is to
        /// look (<see cref="Boat.Hold"/>; every <see cref="BoatSpacingRules.PlanSeconds"/>,
        /// and at once on a new route), from where every boat is now.
        /// </summary>
        public void Plan(IReadOnlyList<Boat> boats, float stopShort, float seconds)
        {
            m_Boats = boats;
            int n = boats.Count;
            if (m_Snap.Length < n)
            {
                int size = Math.Max(n, m_Snap.Length * 2);
                m_Snap = new Snap[size];
                m_Keys = new long[size];
                m_Stamp = new int[size];
            }

            m_KeyCount = 0;
            for (int i = 0; i < n; i++)
            {
                Boat b = boats[i];
                Vector2 h = b.Heading;
                Vector2 c = b.PointAt(b.Along);
                ref Snap x = ref m_Snap[i];
                x.Head = h;
                x.Centre = c;
                x.Pos = c + BoatGiveWay.Starboard(h) * b.Lateral;
                x.Side = SideRoom(b);
                x.Id = b.Id;
                x.State = b.State;
                x.Speed = b.Speed;
                x.Lateral = b.Lateral;
                if (b.State != BoatState.Arrived && b.Type != null)
                {
                    x.Half = b.Type.LengthM * 0.5f;
                    x.Beam = b.Type.BeamM * 0.5f;
                    x.Accel = Math.Max(0.01f, b.Type.AccelerationMs2);
                    x.Cruise = Math.Min(b.Type.SpeedMs, b.LimitAt(b.Along));
                    m_Keys[m_KeyCount++] = Key(CellOf(x.Pos.X), CellOf(x.Pos.Y)) | (long)i;
                }
            }

            Array.Sort(m_Keys, 0, m_KeyCount);
            LastPlanned = 0;
            for (int i = 0; i < n; i++)
            {
                Boat b = boats[i];
                if (!Rules.Enabled)
                {
                    b.ClearPlan();
                    continue;
                }

                if (b.Type == null || b.State == BoatState.Docked || b.State == BoatState.Arrived) continue;
                b.m_PlanAge += seconds;
                b.m_SincePlan += seconds;
                if (b.m_SincePlan < Rules.PlanSeconds) continue;
                bool first = float.IsPositiveInfinity(b.m_SincePlan);
                b.ClearPlan();
                PlanOne(i, stopShort);
                LastPlanned++;
                // The first look on a route sets the boat's turn among the others, by its id.
                b.m_SincePlan = first ? Rules.PlanSeconds * (b.Id % 16) / 16f : 0f;
                b.m_PlanAge = 0f;
            }

            m_Boats = null;
        }

        /// <summary>How far a boat may stand aside of its course where it is now, metres.</summary>
        float SideRoom(Boat b)
        {
            if (b.Type == null) return 0f;
            float w = b.WidthAt(b.Along);
            if (float.IsPositiveInfinity(w)) return Rules.OpenWaterSide;
            return Math.Max(0f, w * 0.5f - b.Type.BeamM * 0.5f - Rules.SideMargin);
        }

        /// <summary>Whether a piece of this width is too narrow for two of a boat side by side.</summary>
        public bool IsNarrow(float width, BoatType type) => width < 2f * type.BeamM + 3f * Rules.SideMargin;

        void PlanOne(int i, float stopShort)
        {
            Boat b = m_Boats[i];
            BoatType t = b.Type;
            float half = t.LengthM * 0.5f;
            float beam = t.BeamM * 0.5f;
            float v = b.Speed;
            float a = Math.Max(0.01f, t.AccelerationMs2);
            float cruise = Math.Min(t.SpeedMs, b.LimitAt(b.Along));
            float gapMin = Rules.GapFor(t);
            float look = Math.Min(Rules.MaxLook, half + Rules.MaxHalfLength + v * v / (2f * a) + v * Rules.Headway + gapMin + 50f);
            float reach = Math.Min(Rules.MaxLook, Math.Max(look, cruise * Rules.CrossingHorizon + half + Rules.MaxHalfLength));
            Vector2 p = m_Snap[i].Pos;
            Vector2 h = m_Snap[i].Head;
            float sideRoom = m_Snap[i].Side;
            Vector2 s = BoatGiveWay.Starboard(h);

            float hard = float.PositiveInfinity, soft = float.PositiveInfinity;
            BoatHold hardWhy = BoatHold.None, softWhy = BoatHold.None;
            int leader = 0;
            float leadSpeed = 0f, leadBrake = 1f;
            bool meeting = false, overtaking = false, abeam = false;
            float meetTarget = 0f, overTarget = 0f, abeamTarget = 0f;

            Find(p, reach);
            foreach (int j in m_Found)
            {
                if (j == i) continue;
                ref Snap o = ref m_Snap[j];
                float oHalf = o.Half;
                if (o.State == BoatState.Docked)
                {
                    // Cargo ships have a berth each, given out by their fleet, side by side at one quay (#2132).
                    if (b.Owner == Transit.SeaFreightBoats.Owner && m_Boats[j].Owner == b.Owner) continue;
                    // A busy berth: wait off it while another is moored where this one is bound.
                    float need = half + oHalf + gapMin;
                    float off = Vector2.Distance(o.Pos, b.Destination);
                    if (off < need)
                    {
                        float line = Math.Max(b.Along, b.Length - (need - off));
                        Keep(ref hard, ref hardWhy, line, BoatHold.Berth);
                    }

                    continue;
                }

                Vector2 d = o.Pos - p;
                float ahead = Vector2.Dot(d, h);
                if (ahead < -(half + oHalf + gapMin)) continue;   // well astern: its own look sees this one
                float side = Vector2.Dot(d, s);
                Vector2 g = o.Head;
                float cos = Vector2.Dot(h, g);
                if (Vector2.Dot(d, d) > look * look && (cos > 0.7f || cos < -0.7f || side <= 0f)) continue;   // far off: only a crossing from starboard counts
                float sin = Math.Abs(Vector2.Dot(g, s));
                float across = sin * oHalf + Math.Abs(cos) * o.Beam;   // its half extent across this boat's course
                float along = Math.Abs(cos) * oHalf + sin * o.Beam;    // and along it
                float clear = beam + across + Rules.SideMargin;
                bool overlap = Math.Abs(side) < clear;
                bool inFront = ahead > 0.5f || (ahead > -0.5f && o.Id < b.Id);   // two at the same place: the older goes first
                float gap = ahead - half - along;
                bool sameLane = Math.Abs(Vector2.Dot(o.Centre - m_Snap[i].Centre, s)) < clear;

                if (cos > 0.7f)
                {
                    // Going the same way.
                    if (inFront && overlap)
                    {
                        float oa = o.Accel;
                        float lead = Math.Max(0f, o.Speed * cos);
                        // Able to stop behind where it would stop, a time gap back; never nearer than the least gap.
                        float room = Math.Min(gap - gapMin, gap - gapMin - v * Rules.Headway + lead * lead / (4f * oa));
                        float line = b.Along + Math.Max(0f, room);
                        if (line < hard || (line == hard && hardWhy == BoatHold.Following && o.Id < leader))
                        {
                            hard = line;
                            hardWhy = BoatHold.Following;
                            leader = o.Id;
                            leadSpeed = lead;
                            leadBrake = 2f * oa;
                        }
                    }

                    if (sameLane && ahead < look)
                    {
                        // Overtake a slower boat under way (not one waiting in a line) on its port side where the lane is wide enough for both.
                        float pass = o.Lateral - clear;
                        if (inFront && o.State == BoatState.Sailing && o.Speed > 0.5f && o.Cruise < cruise - 0.5f && -pass <= sideRoom)
                        {
                            if (!overtaking || pass < overTarget) overTarget = pass;
                            overtaking = true;
                        }
                        else if (b.Lateral < -0.5f && Math.Abs(ahead) < half + oHalf + gapMin && -pass <= sideRoom)
                        {
                            // Still alongside the one being overtaken: keep out.
                            if (!abeam || pass < abeamTarget) abeamTarget = pass;
                            abeam = true;
                        }
                    }
                }
                else if (cos < -0.7f)
                {
                    // Coming the other way.
                    if (sameLane && ahead > -(half + along))
                    {
                        // Each stands aside to starboard: half the clearance each, more when the other has no room.
                        float mine = Math.Max(clear * 0.5f, clear - o.Side);
                        meetTarget = Math.Max(meetTarget, mine);
                        meeting = true;
                    }

                    if (inFront && overlap)
                    {
                        // Not yet clear of each other: both slow to meet half way, standing aside.
                        float line = b.Along + Math.Max(0f, (gap - gapMin) * 0.5f);
                        Keep(ref soft, ref softWhy, line, BoatHold.Meeting);
                    }
                }
                else
                {
                    // Crossing.
                    if (inFront && overlap)
                    {
                        // Across this boat's course now: wait until it is clear.
                        Keep(ref soft, ref softWhy, b.Along + Math.Max(0f, gap - gapMin), BoatHold.GivingWay);
                    }
                    else if (BoatGiveWay.MustGiveWay(p, h, Math.Max(cruise, v), o.Pos, g, o.Speed,
                                 half + oHalf + Rules.SideMargin, Rules.CrossingHorizon, out float toTrack))
                    {
                        float room = toTrack - half - along - Rules.SideMargin;
                        if (room > 0f)
                        {
                            Keep(ref soft, ref softWhy, b.Along + room, BoatHold.GivingWay);
                        }
                    }
                }
            }

            OneWay(i, stopShort, ref hard, ref hardWhy);

            // Squeezes past a stand-off after waiting long enough.
            b.m_SoftHeld = softWhy != BoatHold.None;
            bool givenUp = b.HeldSeconds >= Rules.GiveUpSeconds;
            if (!givenUp && soft < hard)
            {
                hard = soft;
                hardWhy = softWhy;
            }

            b.m_TrafficStop = hard;
            b.Hold = hardWhy;
            b.m_LeaderId = hardWhy == BoatHold.Following ? leader : 0;
            if (hardWhy == BoatHold.Following)
            {
                // Till its next look, the line moves on no slower than the boat ahead could stop.
                b.m_StopSpeed = leadSpeed;
                b.m_StopBrake = leadBrake;
            }

            float target = meeting ? meetTarget : overtaking ? overTarget : abeam ? abeamTarget : 0f;
            b.m_LateralTarget = Math.Max(-sideRoom, Math.Min(sideRoom, target));
        }

        static void Keep(ref float line, ref BoatHold why, float candidate, BoatHold reason)
        {
            if (candidate < line)
            {
                line = candidate;
                why = reason;
            }
        }

        /// <summary>
        /// A lane too narrow for two ahead: waits short of it while a boat
        /// coming the other way is in it, or arrives at its far end first by id.
        /// </summary>
        void OneWay(int i, float stopShort, ref float hard, ref BoatHold why)
        {
            Boat b = m_Boats[i];
            BoatType t = b.Type;
            if (b.Widths.Count == 0) return;
            int k0 = b.PieceIndex(b.Along);
            int pieces = b.Path.Count - 1;
            if (k0 >= pieces || IsNarrow(b.WidthOfPiece(k0), t)) return;   // in it already (or at the end): committed

            float half = t.LengthM * 0.5f;
            float a = Math.Max(0.01f, t.AccelerationMs2);
            float myStop = t.SpeedMs * t.SpeedMs / (2f * a);
            float lookFor = Rules.NarrowEntry + myStop + half + stopShort;
            int kn = -1;
            for (int k = k0 + 1; k < pieces && b.CumulativeAt(k) - b.Along < lookFor; k++)
            {
                if (IsNarrow(b.WidthOfPiece(k), t))
                {
                    kn = k;
                    break;
                }
            }

            if (kn < 0) return;
            float s0 = b.CumulativeAt(kn);
            int ke = kn;
            while (ke + 1 < pieces && IsNarrow(b.WidthOfPiece(ke + 1), t) && b.CumulativeAt(ke + 1) - s0 < Rules.NarrowRun) ke++;
            float s1 = b.CumulativeAt(ke + 1);
            float scanTo = Math.Min(b.Length, s1 + Rules.NarrowEntry + 1500f);
            float myDistance = s0 - (b.Along + half);

            m_StampNow++;
            float stride = Rules.CellSize * 0.5f;
            bool wait = false;
            for (float at = s0; at <= scanTo + stride && !wait; at += stride)
            {
                float sample = Math.Min(at, scanTo);
                int piece = b.PieceIndex(sample);
                Find(b.PointAt(sample), stride + Rules.MaxHalfLength);
                foreach (int j in m_Found)
                {
                    if (j == i || m_Stamp[j] == m_StampNow) continue;
                    m_Stamp[j] = m_StampNow;
                    ref Snap o = ref m_Snap[j];
                    if (o.State == BoatState.Docked) continue;
                    if (!Project(b, piece, o.Centre, out float sj, out float off, out Vector2 dir)) continue;
                    float w = b.WidthAt(sj);
                    float tol = (float.IsPositiveInfinity(w) ? t.BeamM : w * 0.5f) + o.Beam;
                    if (off > tol || Vector2.Dot(o.Head, dir) > -0.7f) continue;   // not on this course, or not coming this way
                    float oHalf = o.Half;
                    if (sj - oHalf <= s1 && sj + oHalf >= s0)
                    {
                        wait = true;   // in it now
                        break;
                    }

                    if (sj > s1 && o.Id < b.Id)
                    {
                        float zone = Rules.NarrowEntry + Math.Max(myStop, m_Boats[j].Type.SpeedMs * m_Boats[j].Type.SpeedMs / (2f * o.Accel));
                        if (sj - oHalf - s1 <= zone && myDistance <= zone)
                        {
                            wait = true;   // both at its ends: the older goes first
                            break;
                        }
                    }
                }
            }

            if (!wait) return;
            float line = Math.Max(b.Along, s0 - half - stopShort);
            Keep(ref hard, ref why, line, BoatHold.OneWay);
        }

        /// <summary>A point's place along a boat's course near a piece: metres along, metres off it, and the way the course runs there.</summary>
        static bool Project(Boat b, int piece, Vector2 point, out float along, out float off, out Vector2 dir)
        {
            along = 0f;
            off = float.PositiveInfinity;
            dir = Vector2.Zero;
            int last = b.Path.Count - 2;
            for (int k = Math.Max(0, piece - 1); k <= Math.Min(last, piece + 1); k++)
            {
                Vector2 p0 = b.Path[k], p1 = b.Path[k + 1];
                Vector2 seg = p1 - p0;
                float len = seg.Length();
                if (len < 1e-4f) continue;
                Vector2 u = seg / len;
                float x = Math.Max(0f, Math.Min(len, Vector2.Dot(point - p0, u)));
                float dist = Vector2.Distance(point, p0 + u * x);
                if (dist < off)
                {
                    off = dist;
                    along = b.CumulativeAt(k) + x;
                    dir = u;
                }
            }

            return !float.IsPositiveInfinity(off);
        }

        // ------------------------------------------------------------------ the index

        int CellOf(float x)
        {
            double c = Math.Floor(x / Rules.CellSize);
            return (int)Math.Max(-32768.0, Math.Min(32767.0, c));
        }

        static long Key(int cx, int cz) => ((long)(cx + 32768) << 36) | ((long)(cz + 32768) << IndexBits);

        /// <summary>The boats (their indices, in id order) whose place lies within <paramref name="radius"/> of a point.</summary>
        void Find(Vector2 at, float radius)
        {
            m_Found.Clear();
            int x0 = CellOf(at.X - radius), x1 = CellOf(at.X + radius);
            int z0 = CellOf(at.Y - radius), z1 = CellOf(at.Y + radius);
            float r2 = radius * radius;
            for (int cx = x0; cx <= x1; cx++)
            {
                int lo = LowerBound(Key(cx, z0));
                int hi = LowerBound(z1 >= 32767 ? Key(cx + 1, -32768) : Key(cx, z1 + 1));
                for (int k = lo; k < hi; k++)
                {
                    int j = (int)(m_Keys[k] & IndexMask);
                    if (Vector2.DistanceSquared(m_Snap[j].Pos, at) <= r2) m_Found.Add(j);
                }
            }

        }

        int LowerBound(long key)
        {
            int lo = 0, hi = m_KeyCount;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (m_Keys[mid] < key) lo = mid + 1;
                else hi = mid;
            }

            return lo;
        }
    }
}
