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

        bool AnyTwoWay(int n)
        {
            foreach ((int piece, bool _) in m_Arms[n])
            {
                if (Pieces[piece].TwoWay) return true;
            }

            return false;
        }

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
                    if (lane.Type.IsForMovingVehicles()) return false;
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
        /// (<see cref="LaneTaper.IntoHalf"/>), and the half no road leads to runs out. Nothing where the lanes do not go together; but a
        /// landmark's deck stays as it is, and a road with more lanes or fewer than its half of it ends as wide as it is, in the half's middle.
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
            // Each way once: the road coming in on the lanes that go on, the one going out on the others. At a landmark's deck a slip
            // road may join or leave beside its carriageway there, as the bridge the deck stands for has it (#1238).
            int[] main = { -1, -1 }, slip = { -1, -1 };
            for (int i = 0; i < arms.Count; i++)
            {
                if (i == road) continue;
                (int piece, bool atStart) = arms[i];
                CrossSection from = seen[i] = Seen(piece, atStart).Reversed();
                if (!MotorwayForks.OneWayCarriageway(from, out _, out bool on) || -math.dot(Away(piece, atStart), along) < Cos(MaxSingleLinkDegrees)) return;
                int w = on ? 0 : 1;
                if (main[w] < 0) main[w] = i;
                else if (Pieces[tp].Fixed && slip[w] < 0 && seen[main[w]].Link != from.Link)
                {
                    if (from.Link) slip[w] = i;
                    else (slip[w], main[w]) = (main[w], i);
                }
                else return;
            }

            for (int w = 0; w < 2; w++)
            {
                int i = main[w];
                if (i < 0) continue;
                CrossSection from = seen[i];
                LaneDirection way = w == 0 ? LaneDirection.Forward : LaneDirection.Backward;
                if (!LaneTaper.IntoHalf(from, two, way, out plans[i], out shifts[i]))
                {
                    if (!Pieces[tp].Fixed || !Half(two, way, out int h0, out int h1)) return;
                    float2 driving = LaneTaper.DrivingEdges(from);
                    shifts[i] = 0.5f * (two.LaneEdges(h0).x + two.LaneEdges(h1).y - driving.x - driving.y);
                }

                int s = slip[w];
                if (s < 0) continue;
                // The slip road lies against the carriageway's outer edge, and opens out of nothing there: the deck has no room for it.
                float2 carriageway = LaneTaper.DrivingEdges(from) + shifts[i], slipEdges = LaneTaper.DrivingEdges(seen[s]);
                float line = w == 0 ? slipEdges.x : slipEdges.y;
                shifts[s] = (w == 0 ? carriageway.y : carriageway.x) - line;
                plans[s] = LaneTaper.OutOf(seen[s], line);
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
            return MotorwayForks.OneWayCarriageway(Seen(a.piece, a.atStart), out _, out bool la) &&
                MotorwayForks.OneWayCarriageway(Seen(b.piece, b.atStart).Reversed(), out _, out bool lb) && la == lb;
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
                if (Forks[n] != null || AnyTwoWay(n)) return (s + length) * 0.6f;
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
    }
}
