using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The joints of imported motorways and trunk roads that are neither two pieces in line nor a fork (#1250):
    /// <list type="bullet">
    /// <item><b>Extra lanes over a short stretch</b>: a lane that opens and closes again within <see cref="ShortStretch"/> is never
    /// opened, and a taper runs on over the next pieces where its own is too short for it (<see cref="SpanTapers"/>).</item>
    /// <item><b>Bends</b>: where two pieces meet at a sharper angle than roads in line, both are laid round one curve
    /// (<see cref="LayBends"/>), so no corner sticks out and no plate lies between them.</item>
    /// <item><b>One-way roads that become one two-way road</b>: each runs into its own half of it (<see cref="JoinTwoWay"/>).</item>
    /// </list>
    /// </summary>
    public sealed partial class MotorwayRibbons
    {
        /// <summary>Lanes that open and close again within this many metres are not opened.</summary>
        public const float ShortStretch = 100f;

        /// <summary>A bend's inner edge is a curve this wide where there is room, metres, and at least the second.</summary>
        const float BendInner = 5f, BendInnerLeast = 0.4f;

        /// <summary>A bend reaches this far along each road at most, metres.</summary>
        const float BendReach = 45f;

        /// <summary>Two roads that meet more sharply than this, degrees off straight on, are no bend: carriageways side by side that end together. A slip road may turn back on itself.</summary>
        const float BendDegrees = 140f;

        /// <summary>One-way roads are led into a two-way road over this many metres.</summary>
        const float MergeReach = 28f;

        /// <summary>
        /// The roads of a knot are led to their places over this many metres (<see cref="JoinKnot"/>): each turns by up to half the
        /// angle between the road in and the road out on its side, 45 degrees at Ashford, and over less it bent more sharply than the map.
        /// </summary>
        const float KnotReach = 40f;

        /// <summary>
        /// At a landmark's deck over their whole last piece, up to this many metres: the import bends a map's carriageways, which lie as far
        /// apart as the deck's halves, over that piece to the one node at the deck's end, and undoing it over less would wind them in and out.
        /// </summary>
        const float DeckReach = 120f;

        /// <summary>No taper reaches further than this along the road, metres.</summary>
        const float TaperReach = 400f;

        /// <summary>Nodes whose two roads are laid round a curve; nodes the roads' lines go through squarely.</summary>
        bool[] m_Bends, m_Squared;

        struct Merge
        {
            public Way Out;
            public float2 At, Along;
            public float Reach;

            /// <summary>
            /// Over the whole first piece however near the next node: at a landmark's deck the import bent that piece to the deck's end,
            /// and led out over less it would swing in towards the deck's middle and out again, a V in its edge (#1238).
            /// </summary>
            public bool Whole;
        }

        readonly List<Merge> m_Merges = new List<Merge>();

        /// <summary>
        /// Two slip roads that begin at one place beside a carriageway at a landmark's deck (<see cref="JoinTwoWay"/>), and the way
        /// out from the carriageway there: the one further out is cut at the other's edge (<see cref="CutBeside"/>).
        /// </summary>
        readonly List<((int piece, bool atStart) One, (int piece, bool atStart) Other, float2 Outward)> m_Beside =
            new List<((int piece, bool atStart), (int piece, bool atStart), float2)>();

        bool AnyTwoWay(int n)
        {
            foreach ((int piece, bool _) in m_Arms[n])
            {
                if (Pieces[piece].TwoWay) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a motorway or trunk road is one carriageway one way (<see cref="MotorwayForks.OneWayCarriageway"/>), a cycle lane beside
        /// it a strip of its edge: the roads of Kent's trunk roads with a cycle lane ended in plates and square steps (#1238).
        /// </summary>
        public static bool OneWay(CrossSection section, out bool leaving) => MotorwayForks.OneWayCarriageway(section, out _, out leaving, cycleLanes: true);

        /// <summary>Whether an imported road of this cross-section is laid as a ribbon: a one-way carriageway or a two-way road.</summary>
        public static bool IsLaid(CrossSection section) => OneWay(section, out _) || IsTwoWay(section);

        /// <summary>Whether a motorway or trunk road has driving lanes both ways, those of each way side by side and next to the others.</summary>
        public static bool IsTwoWay(CrossSection section) =>
            section != null && (section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk) &&
            Half(section, LaneDirection.Forward, out int f0, out int f1) && Half(section, LaneDirection.Backward, out int b0, out int b1) && (b1 + 1 == f0 || f1 + 1 == b0);

        /// <summary>
        /// Whether a landmark's deck has both ways of a motorway or trunk road on it, the lanes of each way side by side, with or without
        /// a reserve between the two ways. Where a map's carriageways end at one, each is led onto its own half of it (#1238).
        /// </summary>
        public static bool IsTwoWayDeck(CrossSection section) =>
            section != null && (section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk) &&
            Half(section, LaneDirection.Forward, out _, out _) && Half(section, LaneDirection.Backward, out _, out _);

        /// <summary>The run of driving lanes of one way; false where there is none, or other lanes lie between or are driven both ways.</summary>
        static bool Half(CrossSection s, LaneDirection way, out int first, out int last)
        {
            first = last = -1;
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                LaneSpec lane = s.Lanes[i];
                if (!LaneTaper.Moving(lane.Type))
                {
                    // A cycle lane is a strip of the road's edge; one between the lanes breaks their run below.
                    if (lane.Type.IsForMovingVehicles() && lane.Type != LaneType.Biking) return false;
                    continue;
                }

                if (lane.Direction == LaneDirection.Both) return false;
                if (lane.Direction != way) continue;
                if (first < 0) first = i;
                else if (last != i - 1) return false;
                last = i;
            }

            return first >= 0;
        }

        // ---------------------------------------------------------------- one-way roads into a two-way one

        /// <summary>
        /// Where one or two one-way roads end at the end of a two-way one: each is led into the half of it with its own way
        /// (<see cref="LaneTaper.IntoHalf"/>), and the half no road leads to runs out. A road with more lanes than its half runs the extra
        /// ones out at the half's outer side. Nothing where the lanes do not go together; but a landmark's deck stays as it is, and a road
        /// with more lanes or fewer than its half of it ends as wide as it is, in the half's middle.
        /// </summary>
        void JoinTwoWay(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            int road = -1;
            for (int i = 0; i < arms.Count; i++)
            {
                if (!Pieces[arms[i].piece].TwoWay) continue;
                if (road >= 0) return;
                road = i;
            }

            (int tp, bool ts) = arms[road];
            CrossSection two = Seen(tp, ts);
            float2 along = Away(tp, ts), right = RightOf(along);
            var plans = new LaneTaper[arms.Count];
            var shifts = new float[arms.Count];
            var seen = new CrossSection[arms.Count];
            // Each way once: the road coming in on the lanes that go on, the one going out on the others. At a landmark's deck slip
            // roads may join or leave beside their carriageway there, as the bridge the deck stands for has it (#1238): one, or
            // several that the bridge brings together on its deck before they reach the carriageway (the Vasco da Gama Bridge's north
            // viaduct, where two slip roads come up to one collector lane; the third road was taken for no join at all, and the node
            // kept a plate with jagged edges and no markings).
            int[] main = { -1, -1 };
            var ways = new List<int>[2];
            for (int i = 0; i < arms.Count; i++)
            {
                if (i == road) continue;
                (int piece, bool atStart) = arms[i];
                CrossSection from = seen[i] = Seen(piece, atStart).Reversed();
                if (!OneWay(from, out bool on) || -math.dot(Away(piece, atStart), along) < Cos(MaxSingleLinkDegrees)) return;
                int w = on ? 0 : 1;
                (ways[w] ??= new List<int>()).Add(i);
            }

            for (int w = 0; w < 2; w++)
            {
                if (ways[w] == null) continue;
                if (ways[w].Count == 1)
                {
                    main[w] = ways[w][0];
                    continue;
                }

                // Several: one carriageway and its slip roads, at a landmark's deck only.
                if (!Pieces[tp].Fixed) return;
                foreach (int i in ways[w])
                {
                    if (seen[i].Link) continue;
                    if (main[w] >= 0) return;
                    main[w] = i;
                }

                if (main[w] < 0) return;
            }

            for (int w = 0; w < 2; w++)
            {
                int i = main[w];
                if (i < 0) continue;
                CrossSection from = seen[i];
                LaneDirection way = w == 0 ? LaneDirection.Forward : LaneDirection.Backward;
                bool into = LaneTaper.IntoHalf(from, two, way, out plans[i], out shifts[i]);
                if (into && Pieces[tp].Fixed && plans[i] != null && plans[i].EndsCount > 0)
                {
                    // A landmark's deck has no room for lanes to run out on: the road ends as wide as it is.
                    into = false;
                    plans[i] = null;
                }

                if (!into)
                {
                    if (!Pieces[tp].Fixed || !Half(two, way, out int h0, out int h1)) return;
                    float2 driving = LaneTaper.DrivingEdges(from);
                    shifts[i] = 0.5f * (two.LaneEdges(h0).x + two.LaneEdges(h1).y - driving.x - driving.y);
                }

                // A slip road lies against the carriageway's outer edge, and opens out of nothing there: the deck has no room for it.
                // Each of several does, as wide as nothing where the next begins.
                // The carriageway's edges at the deck are its half's where its lanes are led into them, as wide as the deck's.
                float2 carriageway = into && Half(two, way, out int c0, out int c1)
                    ? new float2(two.LaneEdges(c0).x, two.LaneEdges(c1).y)
                    : LaneTaper.DrivingEdges(from) + shifts[i];
                bool outerRight = OuterRight(two, way);
                foreach (int s in ways[w])
                {
                    if (s == i) continue;
                    float2 slipEdges = LaneTaper.DrivingEdges(seen[s]);
                    float line = outerRight ? slipEdges.x : slipEdges.y;
                    shifts[s] = (outerRight ? carriageway.y : carriageway.x) - line;
                    plans[s] = LaneTaper.OutOf(seen[s], line);
                    foreach (int t in ways[w])
                    {
                        if (t > s && t != i) m_Beside.Add((arms[s], arms[t], outerRight ? right : -right));
                    }
                }
            }

            CrossSection forward = main[0] >= 0 ? seen[main[0]] : null, backward = main[1] >= 0 ? seen[main[1]] : null;

            LaneTaper own = Pieces[tp].Fixed ? null : LaneTaper.ToHalves(two, forward, backward);
            Open[n] = m_Squared[n] = true;
            m_Across[n] = right;
            for (int i = 0; i < arms.Count; i++)
            {
                (int piece, bool atStart) = arms[i];
                LaneTaper plan = i == road ? own : plans[i];
                // The two-way road's is seen out of the node, the others' into it.
                SetTaper(piece, atStart, (i == road) == atStart ? plan : plan?.Reversed());
                OpenEnd(piece, atStart);
                float reach = Pieces[tp].Fixed ? math.clamp(Pieces[piece].Length, MergeReach, DeckReach) : MergeReach;
                if (i != road) m_Merges.Add(new Merge { Out = new Way(piece, atStart), At = Nodes[n].Position.xz + right * shifts[i], Along = along, Reach = reach, Whole = Pieces[tp].Fixed });
            }
        }

        /// <summary>
        /// Whether the lanes of one way of a two-way road have their outer edge on the right, seen along the road: its own way's
        /// where traffic keeps right, the other way's where it keeps left. By where the lanes lie, not by the traffic side.
        /// </summary>
        static bool OuterRight(CrossSection two, LaneDirection way)
        {
            LaneDirection other = way == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward;
            if (!Half(two, way, out int h0, out int h1)) return way == LaneDirection.Forward;
            float own = two.LaneEdges(h0).x + two.LaneEdges(h1).y;
            float others = Half(two, other, out int o0, out int o1) ? two.LaneEdges(o0).x + two.LaneEdges(o1).y : 0f;
            return own > others;
        }

        /// <summary>How far from the deck two slip roads that begin at one place are compared for which lies further out, metres.</summary>
        const float BesideAt = 30f;

        /// <summary>
        /// Slip roads that begin at one place beside a carriageway at a landmark's deck open out of nothing there, each as the map
        /// has it go on: for their first metres they lie over each other. The one further out is cut at the edge of the other, as a
        /// slip road is at its carriageway's, so it grows out of that edge and neither's lane line runs over the other's lane.
        /// </summary>
        void CutBeside()
        {
            foreach (((int piece, bool atStart) one, (int piece, bool atStart) other, float2 outward) in m_Beside)
            {
                float2 apart = PlaceAlong(new Way(other.piece, other.atStart), BesideAt) - PlaceAlong(new Way(one.piece, one.atStart), BesideAt);
                if (math.dot(apart, outward) >= 0f) CutAt(one, other, outward);
                else CutAt(other, one, outward);
            }
        }

        // ---------------------------------------------------------------- one-way roads side by side into one

        /// <summary>
        /// Where three or four one-way roads end at the end of one carriageway, all the same way and in line with it, and their lanes
        /// add up to its: each is led into its own lanes of it, side by side in the order they lie across (#1238, Lille: two slip roads
        /// and a carriageway merge into the five lanes of the A1 at one node, drawn under a plate with jagged edges). Nothing otherwise.
        /// </summary>
        void JoinSideBySide(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            int stem = -1;
            for (int i = 0; i < arms.Count; i++)
            {
                (int piece, bool atStart) = arms[i];
                if (!MotorwayForks.OneWayCarriageway(Seen(piece, atStart), out _, out bool leaving)) return;
                // The stem is the one road alone in its way.
                int same = 0;
                for (int j = 0; j < arms.Count; j++)
                {
                    MotorwayForks.OneWayCarriageway(Seen(arms[j].piece, arms[j].atStart), out _, out bool other);
                    if (other == leaving) same++;
                }

                if (same != 1) continue;
                if (stem >= 0) return;
                stem = i;
            }

            if (stem < 0) return;
            (int sp, bool ss) = arms[stem];
            CrossSection wide = Seen(sp, ss);
            if (!MotorwayForks.OneWayCarriageway(wide, out _, out bool stemLeaving) || !Driving(wide, out int w0, out int w1)) return;
            float2 along = Away(sp, ss), right = RightOf(along), at = Nodes[n].Position.xz;
            var order = new List<(float across, int arm, int lanes)>();
            for (int i = 0; i < arms.Count; i++)
            {
                if (i == stem) continue;
                (int piece, bool atStart) = arms[i];
                CrossSection from = Seen(piece, atStart).Reversed();
                if (!MotorwayForks.OneWayCarriageway(from, out _, out bool on) || on != stemLeaving || !Driving(from, out int r0, out int r1)) return;
                if (-math.dot(Away(piece, atStart), along) < Cos(MaxLinkDegrees)) return;
                float2 driving = LaneTaper.DrivingEdges(Seen(piece, atStart));
                float2 ahead = MotorwayForks.AheadOnCurve(Pieces[piece].Curve, Pieces[piece].Length, atStart, (driving.x + driving.y) * 0.5f);
                order.Add((math.dot(ahead - at, right), i, r1 - r0 + 1));
            }

            int total = 0;
            foreach ((float _, int _, int lanes) in order) total += lanes;
            if (total != w1 - w0 + 1) return;
            order.Sort((a, b) => a.across.CompareTo(b.across));
            var plans = new LaneTaper[arms.Count];
            var shifts = new float[arms.Count];
            int next = w0;
            foreach ((float _, int i, int lanes) in order)
            {
                (int piece, bool atStart) = arms[i];
                if (!LaneTaper.IntoLanes(Seen(piece, atStart).Reversed(), wide, next, next + lanes - 1, out plans[i], out shifts[i])) return;
                next += lanes;
            }

            Open[n] = m_Squared[n] = true;
            m_Across[n] = right;
            OpenEnd(sp, ss);
            foreach ((float _, int i, int _) in order)
            {
                (int piece, bool atStart) = arms[i];
                // Seen along the stem out of the node, so turned round where the piece starts here.
                SetTaper(piece, atStart, atStart ? plans[i]?.Reversed() : plans[i]);
                OpenEnd(piece, atStart);
                m_Merges.Add(new Merge { Out = new Way(piece, atStart), At = at + right * shifts[i], Along = along, Reach = MergeReach });
            }

            static bool Driving(CrossSection s, out int first, out int last)
            {
                first = last = -1;
                for (int k = 0; k < s.Lanes.Count; k++)
                {
                    if (!LaneTaper.Moving(s.Lanes[k].Type)) continue;
                    if (first < 0) first = k;
                    else if (last != k - 1) return false;
                    last = k;
                }

                return first >= 0;
            }
        }

        // ---------------------------------------------------------------- knots: two roads in and two out, side by side

        /// <summary>
        /// Where a knot's two roads in meet its two roads out at one node (<see cref="IsKnot"/>): the map's short merge and diverge, a
        /// weave of a few metres (#1238, Ashford: three loops of the M20's junction 9, where it is 2 to 6 m long, which the import makes
        /// one node of). Each road in goes on as the road out on its own side, in line with it, their lanes matched from the side the
        /// other two lie on (<see cref="LaneTaper.FromInnerEdge"/>): lanes that end or open lie at the outer side. The two pairs lie side by
        /// side across one line at the node, their surfaces touching there, so they meet like two roads that touch at a point and part
        /// again: no plate, the edge and lane lines of each run on through the node, and nothing of one lies over the other. All four are
        /// led to their places along the line, square to it, over <see cref="KnotReach"/>. Nothing where a road's lanes are not together.
        /// </summary>
        void JoinKnot(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            var ins = new List<int>(2);
            var outs = new List<int>(2);
            float2 along = float2.zero;
            for (int i = 0; i < arms.Count; i++)
            {
                (int piece, bool atStart) = arms[i];
                if (!OneWay(Seen(piece, atStart), out bool leaving)) return;
                (leaving ? outs : ins).Add(i);
                along += leaving ? Away(piece, atStart) : -Away(piece, atStart);
            }

            if (ins.Count != 2 || outs.Count != 2 || math.lengthsq(along) < 1e-4f) return;
            along = math.normalizesafe(along);
            float2 right = RightOf(along), at = Nodes[n].Position.xz;
            float Across(int i)
            {
                (int piece, bool atStart) = arms[i];
                float2 driving = LaneTaper.DrivingEdges(Seen(piece, atStart));
                return math.dot(MotorwayForks.AheadOnCurve(Pieces[piece].Curve, Pieces[piece].Length, atStart, (driving.x + driving.y) * 0.5f) - at, right);
            }

            ins.Sort((x, y) => Across(x).CompareTo(Across(y)));
            outs.Sort((x, y) => Across(x).CompareTo(Across(y)));

            // Each pair seen along the traffic, the one on the left (pair 0) lying against the other at its right.
            var plans = new LaneTaper[arms.Count];
            var edge = new float[arms.Count];
            var widths = new float[2];
            float ins0 = 0f, outs0 = 0f;
            for (int pair = 0; pair < 2; pair++)
            {
                int inner = pair == 0 ? 1 : -1;
                (int ip, bool ia) = arms[ins[pair]];
                (int op, bool oa) = arms[outs[pair]];
                CrossSection into = Seen(ip, ia).Reversed(), outOf = Seen(op, oa);
                if (!LaneTaper.FromInnerEdge(into, outOf, inner, out plans[ins[pair]], out plans[outs[pair]], out widths[pair])) return;
                edge[ins[pair]] = InnerEdge(into, inner, out float inStrips);
                edge[outs[pair]] = InnerEdge(outOf, inner, out float outStrips);
                ins0 += inStrips;
                outs0 += outStrips;
            }

            // The pairs' lanes lie apart by the strips between them, of the roads in or of those out, whichever are wider; and where the
            // road that has to be moved furthest is moved least (each is led from its own line to the node's).
            float gap = math.max(ins0, outs0), least = float.MaxValue, most = float.MinValue;
            for (int pair = 0; pair < 2; pair++)
            {
                foreach (int i in new[] { ins[pair], outs[pair] })
                {
                    float moved = (pair == 0 ? 0f : gap) - edge[i];
                    least = math.min(least, moved);
                    most = math.max(most, moved);
                }
            }

            float between = -0.5f * (least + most);
            float[] lanesEdge = { between, between + gap };
            Open[n] = m_Squared[n] = true;
            m_Across[n] = right;
            for (int pair = 0; pair < 2; pair++)
            {
                foreach (int i in new[] { ins[pair], outs[pair] })
                {
                    (int piece, bool atStart) = arms[i];
                    bool leaving = i == outs[pair];
                    // Seen along the traffic: as the piece runs where it leaves from its Start or comes in at its End.
                    SetTaper(piece, atStart, leaving == atStart ? plans[i] : plans[i]?.Reversed());
                    OpenEnd(piece, atStart);
                    m_Merges.Add(new Merge { Out = new Way(piece, atStart), At = at + right * (lanesEdge[pair] - edge[i]), Along = leaving ? -along : along, Reach = KnotReach });
                }
            }

            // A road's driving edge at its inner side, as an offset to the right of its line, and how wide its strips beyond it are.
            static float InnerEdge(CrossSection s, int inner, out float strips)
            {
                float2 driving = LaneTaper.DrivingEdges(s);
                strips = inner > 0 ? s.LaneEdges(s.Lanes.Count - 1).y - driving.y : driving.x - s.LaneEdges(0).x;
                return inner > 0 ? driving.y : driving.x;
            }
        }

        // ---------------------------------------------------------------- tapers over several pieces

        /// <summary>The piece after a node where the road goes on just as it is, its Start at this one's End; -1 for none.</summary>
        int SameAfter(int piece)
        {
            int n = Pieces[piece].End;
            if (!InLine(n) || m_Work[piece].EndTaper != null) return -1;
            (int next, bool atStart) = m_Arms[n][0].piece == piece ? m_Arms[n][1] : m_Arms[n][0];
            return atStart && next != piece && m_Work[next].StartTaper == null && Pieces[next].Section.Lanes.Count == Pieces[piece].Section.Lanes.Count ? next : -1;
        }

        int SameBefore(int piece)
        {
            int n = Pieces[piece].Start;
            if (!InLine(n)) return -1;
            (int last, bool atStart) = m_Arms[n][0].piece == piece ? m_Arms[n][1] : m_Arms[n][0];
            return !atStart && last != piece && SameAfter(last) == piece ? last : -1;
        }

        bool InLine(int n) => Open[n] && Forks[n] == null && !m_Bends[n] && m_Arms[n].Count == 2 && !AnyTwoWay(n);

        /// <summary>
        /// Where the same road goes on over several pieces, the tapers at its two ends share its whole length; and lanes that
        /// would open at one end and close at the other within <see cref="ShortStretch"/> stay shut, the rest moving straight
        /// across from where they are at the one end to where they are at the other.
        /// </summary>
        void SpanTapers()
        {
            var stretches = new List<List<int>>();
            for (int i = 0; i < Pieces.Count; i++)
            {
                bool start = m_Work[i].StartTaper != null, end = m_Work[i].EndTaper != null;
                if (start)
                {
                    var stretch = new List<int> { i };
                    float on = Pieces[i].Length;
                    for (int at = SameAfter(i); at >= 0 && on < TaperReach && !stretch.Contains(at); at = SameAfter(at))
                    {
                        stretch.Add(at);
                        on += Pieces[at].Length;
                    }

                    stretches.Add(stretch);
                }
                else if (end)
                {
                    var stretch = new List<int> { i };
                    float back = Pieces[i].Length;
                    for (int at = SameBefore(i); at >= 0 && back < TaperReach && !stretch.Contains(at); at = SameBefore(at))
                    {
                        stretch.Insert(0, at);
                        back += Pieces[at].Length;
                    }

                    // One that begins with a taper is laid from there.
                    if (m_Work[stretch[0]].StartTaper == null) stretches.Add(stretch);
                }
            }

            foreach (List<int> stretch in stretches) SpanTaper(stretch);
        }

        void SpanTaper(List<int> stretch)
        {
            LaneTaper a = m_Work[stretch[0]].StartTaper, b = m_Work[stretch[stretch.Count - 1]].EndTaper;
            float length = 0f;
            foreach (int piece in stretch) length += Pieces[piece].Length;
            bool shut = a != null && b != null && length < ShortStretch && BothEnd(a, b);
            if (!shut && stretch.Count == 1) return;
            float la = a?.Length ?? 0f, lb = b?.Length ?? 0f, scale = la + lb > length * 0.95f ? length * 0.95f / (la + lb) : 1f;
            la *= scale;
            lb *= scale;
            CrossSection section = Pieces[stretch[0]].Section;

            float2[] EdgesAfter(float s)
            {
                var edges = new float2[section.Lanes.Count];
                for (int k = 0; k < edges.Length; k++)
                {
                    float2 e = section.LaneEdges(k);
                    if (shut) e = math.lerp(a.Target[k], b.Target[k], math.saturate(s / length));
                    else if (a != null && s < la) e = LaneTaper.EdgesAt(e, a.Target[k], s, la);
                    else if (b != null && length - s < lb) e = LaneTaper.EdgesAt(e, b.Target[k], length - s, lb);
                    edges[k] = e;
                }

                return edges;
            }

            float from = 0f;
            foreach (int piece in stretch)
            {
                Ribbon r = m_Work[piece];
                float l = Pieces[piece].Length, to = from + l;
                if (shut)
                {
                    r.EndTaper = null;
                    r.EndTaperLength = 0f;
                }

                if (shut || from < la)
                {
                    float over = shut ? l : math.min(l, la - from);
                    r.StartTaper = a.Over(EdgesAfter(from), EdgesAfter(from + over), over);
                    r.StartTaperLength = over;
                }

                if (!shut && to > length - lb)
                {
                    float over = math.min(l - r.StartTaperLength, to - (length - lb));
                    r.EndTaper = over > 0.01f ? b.Over(EdgesAfter(to), EdgesAfter(to - over), over) : null;
                    r.EndTaperLength = math.max(0f, over);
                }

                from = to;
            }
        }

        static bool BothEnd(LaneTaper a, LaneTaper b)
        {
            for (int k = 0; k < a.Target.Length && k < b.Target.Length; k++)
            {
                if (a.Ends(k) && b.Ends(k)) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- bends

        /// <summary>The nodes where two one-way roads meet at an angle, with room for a curve.</summary>
        void FindBends()
        {
            var found = new List<int>();
            for (int n = 0; n < Nodes.Count; n++)
            {
                if (IsCorner(n) && BendAt(n, out _, out _)) found.Add(n);
            }

            foreach (int n in found)
            {
                (int piece, bool atStart) a = m_Arms[n][0], b = m_Arms[n][1];
                CrossSection sa = Seen(a.piece, a.atStart), sb = Seen(b.piece, b.atStart).Reversed();
                if (!LaneTaper.Meet(sa, sb, Side, out LaneTaper forA, out LaneTaper forB)) continue;
                Open[n] = m_Bends[n] = m_Squared[n] = true;
                SetTaper(a.piece, a.atStart, a.atStart ? forA : forA?.Reversed());
                SetTaper(b.piece, b.atStart, b.atStart ? forB?.Reversed() : forB);
                OpenEnd(a.piece, a.atStart);
                OpenEnd(b.piece, b.atStart);
            }
        }

        bool IsCorner(int n)
        {
            if (Open[n] && !m_Bends[n] || Nodes[n].Others > 0 || m_Arms[n].Count != 2) return false;
            (int piece, bool atStart) a = m_Arms[n][0], b = m_Arms[n][1];
            if (a.piece == b.piece) return false;
            bool slip = Pieces[a.piece].Section.Link && Pieces[b.piece].Section.Link;
            if (!slip && math.dot(Away(a.piece, a.atStart), Away(b.piece, b.atStart)) >= -Cos(BendDegrees)) return false;
            return OneWay(Seen(a.piece, a.atStart), out bool la) &&
                OneWay(Seen(b.piece, b.atStart).Reversed(), out bool lb) && la == lb;
        }

        /// <summary>How far each road is laid round the bend at a node, and the curve's middle; false where there is no room for one.</summary>
        bool BendAt(int n, out float reach, out float2 middle)
        {
            Way a = ArmWay(n, 0), b = ArmWay(n, 1);
            float2 at = Nodes[n].Position.xz;
            float half = math.max(Pieces[a.Piece].Section.HalfWidth, Pieces[b.Piece].Section.HalfWidth);
            float room = math.min(BendReach, math.min(RoomAlong(a), RoomAlong(b))), radius = 0f;
            reach = 0f;
            middle = at;
            // How sharply they meet depends on how far along them one looks: the shortest reach with a wide curve, or the widest there is.
            for (float tried = math.min(room, 4f); tried > 0.1f; tried = math.min(room, tried + 1f))
            {
                float2 da = math.normalizesafe(PlaceAlong(a, tried) - at), db = math.normalizesafe(PlaceAlong(b, tried) - at);
                float cos = math.clamp(-math.dot(da, db), -1f, 1f), turn = math.sqrt(math.max(0f, (1f - cos) / math.max(1e-4f, 1f + cos)));
                float wide = tried / math.max(1e-3f, turn);
                if (wide > radius)
                {
                    radius = wide;
                    reach = tried;
                    middle = at + math.normalizesafe(da + db) * (wide * (math.sqrt(1f + turn * turn) - 1f));
                }

                if (radius >= half + BendInner || tried >= room) break;
            }

            return reach >= 2f && radius >= half + BendInnerLeast;
        }

        /// <summary>How much of the roads along a walk a curve at its start may take, metres.</summary>
        float RoomAlong(Way w)
        {
            float s = 0f;
            for (int hops = 0; hops < 32; hops++)
            {
                int n = NodeAhead(w);
                float length = Pieces[w.Piece].Length;
                if (m_Arms[n].Count + Nodes[n].Others < 2) return s + length * 0.9f;
                if (IsCorner(n)) return (s + length) * 0.49f;
                if (!Open[n]) return math.max(0f, s + length - HeldAt(w));
                if (Forks[n] != null || AnyTwoWay(n) || m_Arms[n].Count > 2) return (s + length) * 0.6f;
                s += length;
                if (s >= BendReach || !Next(w, out w)) return s;
            }

            return s;
        }

        /// <summary>The place this many metres along a walk, as laid so far.</summary>
        float2 PlaceAlong(Way w, float s)
        {
            for (int hops = 0; hops < 32 && s > Pieces[w.Piece].Length && Next(w, out Way next); hops++)
            {
                s -= Pieces[w.Piece].Length;
                w = next;
            }

            float2[] from = m_From[w.Piece], move = m_Move[w.Piece];
            int last = from.Length - 1;
            float k = math.saturate(s / Pieces[w.Piece].Length) * last;
            if (!w.Forward) k = last - k;
            int i = math.min(last - 1, (int)k);
            return math.lerp(from[i] + move[i], from[i + 1] + move[i + 1], k - i);
        }

        void LayBends()
        {
            for (int n = 0; n < Nodes.Count; n++)
            {
                if (!m_Bends[n]) continue;
                BendAt(n, out float reach, out float2 middle);
                Way a = ArmWay(n, 0), b = ArmWay(n, 1);
                float2 through = math.normalizesafe(PlaceAlong(b, reach) - PlaceAlong(a, reach));
                m_Across[n] = RightOf(through);
                LeadInto(a, reach, middle, -through);
                LeadInto(b, reach, middle, through);
            }

            foreach (Merge m in m_Merges)
            {
                float room = RoomAlong(m.Out);
                if (m.Whole) room = math.max(room, Pieces[m.Out.Piece].Length);
                LeadInto(m.Out, math.min(m.Reach, room), m.At, -m.Along);
            }
        }

        /// <summary>
        /// Lays the first <paramref name="reach"/> metres of a walk along one smooth curve, from <paramref name="at"/> with the
        /// direction <paramref name="along"/> (out of the node) to where the road is that far along.
        /// </summary>
        void LeadInto(Way w, float reach, float2 at, float2 along)
        {
            float2 end = PlaceAlong(w, reach), ahead = math.normalizesafe(PlaceAlong(w, reach + 2f) - PlaceAlong(w, math.max(0f, reach - 2f)), math.normalizesafe(end - at));
            float chord = math.distance(at, end), angle = math.acos(math.clamp(math.dot(along, ahead), -1f, 1f));
            // The handles that make a circle's arc of the two directions.
            float handle = angle < 1e-3f ? chord / 3f : 4f / 3f * math.tan(angle / 4f) * chord / (2f * math.sin(angle / 2f));
            float2 h0 = at + along * handle, h1 = end - ahead * handle;
            float s0 = 0f;
            for (int hops = 0; hops < 32; hops++)
            {
                int count = m_From[w.Piece].Length;
                float length = Pieces[w.Piece].Length;
                for (int j = 0; j < count; j++)
                {
                    float s = s0 + length * j / (count - 1);
                    if (s >= reach) return;
                    float t = s / reach, v = 1f - t;
                    int k = w.Forward ? j : count - 1 - j;
                    m_Move[w.Piece][k] = at * (v * v * v) + h0 * (3f * v * v * t) + h1 * (3f * v * t * t) + end * (t * t * t) - m_From[w.Piece][k];
                }

                s0 += length;
                int n = NodeAhead(w);
                if (!Next(w, out w)) return;
                float u = s0 / reach, q = 1f - u;
                float2 d = (h0 - at) * (q * q) + (h1 - h0) * (2f * q * u) + (end - h1) * (u * u);
                m_Across[n] = RightOf(math.normalizesafe(d));
                m_Squared[n] = true;
            }
        }

        // ---------------------------------------------------------------- slip roads kept clear of a carriageway beside them

        /// <summary>The gap kept between a slip road's edge and that of a carriageway it runs beside without meeting it, metres.</summary>
        const float ClearGap = 0.5f;

        /// <summary>A slip road is moved aside at most this far, metres, turning off its line by at most <see cref="ClearSlope"/> metres per metre.</summary>
        const float ClearMost = 4f, ClearSlope = 0.12f;

        /// <summary>
        /// A slip road on the ground that runs beside a carriageway on the ground, within 20 degrees, with no node of theirs shared, is
        /// moved aside where their edges come closer than <see cref="ClearGap"/>: square to the carriageway, eased in and out along it,
        /// and not at all at a fork, a plate or a bend at either end of its run (#1238, Lumiar: the import kept the slip road under the
        /// viaduct clear of the carriageway, but laying the carriageway into its next merge and the slip road into its own moved each
        /// a metre or two towards the other, and the slip road lay over the carriageway's edge with a wall in the roadway). It is moved
        /// no nearer than ClearGap to any road on its other side, and not where it lies more than ClearMost over a carriageway.
        /// </summary>
        void KeepClear()
        {
            const float cell = ClearCell;
            var grid = new Dictionary<(int, int), List<(int piece, int k)>>();
            for (int i = 0; i < Pieces.Count; i++)
            {
                if (Pieces[i].Section.Link || Pieces[i].OffGround || Pieces[i].Deck || !OneWay(Pieces[i].Section, out _)) continue;
                for (int k = 0; k < m_From[i].Length; k++)
                {
                    float2 at = m_From[i][k] + m_Move[i][k];
                    var key = ((int)math.floor(at.x / cell), (int)math.floor(at.y / cell));
                    if (!grid.TryGetValue(key, out List<(int, int)> list)) grid[key] = list = new List<(int, int)>();
                    list.Add((i, k));
                }
            }

            if (grid.Count == 0) return;
            // Every other road, for the room on the far side: a slip road is not moved off a carriageway onto a ramp or a deck beside it.
            var all = new Dictionary<(int, int), List<(int piece, int k)>>();
            for (int i = 0; i < Pieces.Count; i++) AddTo(all, i, cell);
            var done = new bool[Pieces.Count];
            var runs = new List<(List<Way> run, float from)>();
            for (int i = 0; i < Pieces.Count; i++)
            {
                if (done[i] || !Slip(i)) continue;
                // The run of slip-road pieces through plain joints, from where it begins.
                var first = new Way(i, true);
                for (int hops = 0; hops < 64 && Plain(StartOf(first)) && Back(first, out Way back) && Slip(back.Piece) && back.Piece != i; hops++) first = back;
                var run = new List<Way>();
                for (Way w = first; !done[w.Piece] && Slip(w.Piece);)
                {
                    done[w.Piece] = true;
                    run.Add(w);
                    if (!Plain(NodeAhead(w)) || !Next(w, out Way next)) break;
                    w = next;
                }

                runs.Add((run, FromCarriageways(run, grid, cell)));
            }

            // Nearest the carriageways first; each one cleared is kept clear of by the next (a slip road beside a slip road beside a carriageway).
            runs.Sort((x, y) => x.from != y.from ? x.from.CompareTo(y.from) : x.run[0].Piece.CompareTo(y.run[0].Piece));
            foreach ((List<Way> run, float _) in runs)
            {
                ClearRun(run, grid, all, cell);
                foreach (Way w in run) AddTo(grid, w.Piece, cell);
                foreach (Way w in run) AddTo(all, w.Piece, cell);
            }
        }

        int StartOf(Way w) => w.Forward ? Pieces[w.Piece].Start : Pieces[w.Piece].End;

        void AddTo(Dictionary<(int, int), List<(int piece, int k)>> grid, int piece, float cell)
        {
            for (int k = 0; k < m_From[piece].Length; k++)
            {
                float2 at = m_From[piece][k] + m_Move[piece][k];
                var key = ((int)math.floor(at.x / cell), (int)math.floor(at.y / cell));
                if (!grid.TryGetValue(key, out List<(int, int)> list)) grid[key] = list = new List<(int, int)>();
                list.Add((piece, k));
            }
        }

        /// <summary>How far a run lies from the carriageways near it on average, metres; far for none near.</summary>
        float FromCarriageways(List<Way> run, Dictionary<(int, int), List<(int piece, int k)>> grid, float cell)
        {
            float sum = 0f;
            int count = 0;
            foreach (Way w in run)
            {
                for (int k = 0; k < m_From[w.Piece].Length; k++)
                {
                    float2 at = m_From[w.Piece][k] + m_Move[w.Piece][k];
                    int cx = (int)math.floor(at.x / cell), cz = (int)math.floor(at.y / cell);
                    float least = float.MaxValue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue((cx + dx, cz + dz), out List<(int piece, int k)> near)) continue;
                            foreach ((int other, int j) in near) least = math.min(least, math.distance(at, m_From[other][j] + m_Move[other][j]));
                        }
                    }

                    if (least == float.MaxValue) continue;
                    sum += least;
                    count++;
                }
            }

            return count == 0 ? float.MaxValue : sum / count;
        }

        bool Slip(int piece) => MayBeKeptClear(Pieces[piece]);

        /// <summary>A slip road that <see cref="KeepClear"/> may move: one way, on the ground and no deck.</summary>
        public static bool MayBeKeptClear(Piece piece) =>
            piece.Section.Link && !piece.Deck && !piece.OffGround && OneWay(piece.Section, out _);

        /// <summary>
        /// How far from a slip road, metres, the roads lie that can move it (<see cref="KeepClear"/>): the carriageways and other roads
        /// it is kept clear of, and those that decide which it is cleared of first. They are laid with it, however far apart along the roads.
        /// </summary>
        public const float ClearReach = 3f * ClearCell;

        /// <summary>The side of the squares roads are found by in <see cref="KeepClear"/>, metres.</summary>
        const float ClearCell = 16f;

        /// <summary>A node two pieces go straight through, with nothing else there.</summary>
        bool Plain(int n) => Open[n] && Forks[n] == null && !m_Bends[n] && m_Arms[n].Count == 2 && Nodes[n].Others == 0 && !AnyTwoWay(n);

        /// <summary>The piece before a walk's first, walked the same way; false where there is none.</summary>
        bool Back(Way w, out Way back)
        {
            back = default;
            if (!Next(new Way(w.Piece, !w.Forward), out Way behind)) return false;
            back = new Way(behind.Piece, !behind.Forward);
            return true;
        }

        void ClearRun(List<Way> run, Dictionary<(int, int), List<(int piece, int k)>> grid, Dictionary<(int, int), List<(int piece, int k)>> all, float cell)
        {
            var mine = new HashSet<int>();
            foreach (Way w in run) mine.Add(w.Piece);
            float cos = math.cos(math.radians(20f));
            // Each point of the run, and the point of the piece before it at the same joint (-1 for none), moved with it.
            var points = new List<(int piece, int k, float s, float2 push)>();
            var also = new List<(int piece, int k)>();
            var pinned = new List<int>();
            float s0 = 0f;
            for (int r = 0; r < run.Count; r++)
            {
                Way w = run[r];
                int count = m_From[w.Piece].Length;
                float length = Pieces[w.Piece].Length;
                for (int j = r == 0 ? 0 : 1; j < count; j++)
                {
                    int k = w.Forward ? j : count - 1 - j;
                    if (j == count - 1 && r + 1 < run.Count) also.Add((run[r + 1].Piece, run[r + 1].Forward ? 0 : m_From[run[r + 1].Piece].Length - 1));
                    else also.Add((-1, 0));
                    float2 push = Push(w.Piece, k, out bool over);
                    if (over) pinned.Add(points.Count);
                    float l = math.length(push);
                    if (l > 0.01f) push *= math.min(l, Room(w.Piece, k, push / l)) / l;
                    points.Add((w.Piece, k, s0 + length * j / (count - 1), push));
                }

                s0 += length;
            }

            // Eased: no further than ClearSlope times the way to a point that does not move; none at the run's ends but dead ends.
            Way head = run[0], tail = run[run.Count - 1];
            int n0 = head.Forward ? Pieces[head.Piece].Start : Pieces[head.Piece].End, n1 = NodeAhead(tail);
            var most = new float[points.Count];
            for (int x = 0; x < points.Count; x++) most[x] = math.length(points[x].push);
            if (m_Arms[n0].Count + Nodes[n0].Others != 1) most[0] = 0f;
            if (m_Arms[n1].Count + Nodes[n1].Others != 1) most[points.Count - 1] = 0f;
            foreach (int x in pinned) most[x] = 0f;
            for (int x = 1; x < points.Count; x++) most[x] = math.min(most[x], most[x - 1] + ClearSlope * (points[x].s - points[x - 1].s));
            for (int x = points.Count - 2; x >= 0; x--) most[x] = math.min(most[x], most[x + 1] + ClearSlope * (points[x + 1].s - points[x].s));
            for (int x = 0; x < points.Count; x++)
            {
                float2 push = points[x].push;
                float l = math.length(push);
                if (l < 0.01f || most[x] < 0.01f) continue;
                m_Move[points[x].piece][points[x].k] += push * (most[x] / l);
                if (also[x].piece >= 0) m_Move[also[x].piece][also[x].k] += push * (most[x] / l);
            }

            // How far this point may move towards dir before its edge comes within ClearGap of another road's on that side, metres.
            float Room(int piece, int k, float2 dir)
            {
                float room = ClearMost;
                Beside(piece, k, all, (other, side, across, need) =>
                {
                    if (mine.Contains(other) || math.dot(across * side, dir) > -0.7f) return;   // only roads on the side it moves to
                    room = math.min(room, math.max(0f, -need));
                });
                return room;
            }

            // Away from the carriageways it overlaps; over is set where it lies more than ClearMost over one, as the map draws a road
            // on another level or one mapped on top of it: that is left as it is.
            float2 Push(int piece, int k, out bool over)
            {
                float2 push = float2.zero;
                bool on = false;
                Beside(piece, k, grid, (other, side, across, need) =>
                {
                    on |= need > ClearMost;
                    if (need <= 0f) return;
                    float2 off = across * side * math.min(need, ClearMost);
                    if (math.lengthsq(off) > math.lengthsq(push)) push = off;
                });
                over = on;
                return push;
            }

            // Each other road beside this point, within 20 degrees and level with it: its side (+1 where this point lies to its right),
            // its right vector, and how far this point must move away for ClearGap between their edges (negative: the room there is).
            void Beside(int piece, int k, Dictionary<(int, int), List<(int piece, int k)>> near0, System.Action<int, float, float2, float> each)
            {
                float2 at = m_From[piece][k] + m_Move[piece][k], along = new float2(-m_Right[piece][k].y, m_Right[piece][k].x);
                Edges(piece, k, out _, out _, out float ol, out float or);
                float2 right = AcrossAt(piece, k);
                int cx = (int)math.floor(at.x / cell), cz = (int)math.floor(at.y / cell);
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!near0.TryGetValue((cx + dx, cz + dz), out List<(int piece, int k)> near)) continue;
                        foreach ((int other, int j) in near)
                        {
                            if (other == piece) continue;
                            Piece o = Pieces[other];
                            if (o.Section.Link ? NearShared(piece, other, at) : Joined(piece, other)) continue;
                            if (math.abs(m_Height[piece][k] - m_Height[other][j]) > StackedApart) continue;   // one over the other
                            float2 q = m_From[other][j] + m_Move[other][j], across = AcrossAt(other, j);
                            float2 oalong = new float2(-across.y, across.x);
                            if (math.abs(math.dot(oalong, math.normalizesafe(along))) < cos) continue;
                            float lateral = math.dot(at - q, across), alongOff = math.dot(at - q, oalong);
                            if (math.abs(alongOff) > 1.5f || math.abs(lateral) < 0.5f) continue;
                            Edges(other, j, out _, out _, out float ool, out float oor);
                            float side = math.sign(lateral);
                            float theirs = side > 0f ? oor : -ool;
                            // This road's edge towards the carriageway.
                            float toward = math.dot(right, -across * side);
                            float edge = toward > 0f ? or : -ol;
                            each(other, side, across, theirs + edge + ClearGap - math.abs(lateral));
                        }
                    }
                }
            }
        }

        /// <summary>A slip road's place near a node it shares with another slip road, or near one of a piece next to it: where the two join or part.</summary>
        bool NearShared(int a, int b, float2 at)
        {
            foreach (int n in new[] { Pieces[a].Start, Pieces[a].End })
            {
                bool shared = n == Pieces[b].Start || n == Pieces[b].End;
                foreach ((int piece, bool _) in m_Arms[n]) shared |= Pieces[piece].Start == Pieces[b].Start || Pieces[piece].Start == Pieces[b].End || Pieces[piece].End == Pieces[b].Start || Pieces[piece].End == Pieces[b].End;
                if (shared && math.distance(at, Nodes[n].Position.xz) < ApartNear) return true;
            }

            return false;
        }

        /// <summary>Roads this many metres apart in height are one over the other, not beside each other.</summary>
        const float StackedApart = 4f;

        /// <summary>Two slip roads are not kept apart this near where they join or part, metres: the fork draws them as one there.</summary>
        const float ApartNear = 20f;

        /// <summary>Whether two pieces meet through one node of the other's run within a few pieces: a slip road that leaves or joins it.</summary>
        bool Joined(int a, int b)
        {
            foreach (int n in new[] { Pieces[a].Start, Pieces[a].End })
            {
                foreach ((int piece, bool _) in m_Arms[n])
                {
                    Piece q = Pieces[piece];
                    if (q.Start == Pieces[b].Start || q.Start == Pieces[b].End || q.End == Pieces[b].Start || q.End == Pieces[b].End) return true;
                }
            }

            return false;
        }
    }
}
