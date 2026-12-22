using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// The junction fixtures laid as the road meshes lay them (#1250, #1251, <see cref="MotorwayRibbons"/>): at every node
    /// without a plate the pieces' edges are the same points, no road's edge steps aside there, and nothing is moved far
    /// from the lanes the cars follow.
    /// </summary>
    [TestFixture]
    public class MotorwayRibbonFixtureTests
    {
        static MotorwayRibbons Lay(ImportedJunction j) => Lay(j, out _);

        /// <summary><paramref name="pieceOf"/>: each segment's piece, -1 for a road that is not laid.</summary>
        internal static MotorwayRibbons Lay(ImportedJunction j, out int[] pieceOf)
        {
            pieceOf = new int[j.Input.Segments.Count];
            var ribbons = new MotorwayRibbons { Side = j.Side };
            foreach (NetworkInput.Node n in j.Input.Nodes) ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = n.Position });
            for (int i = 0; i < j.Input.Segments.Count; i++)
            {
                NetworkInput.Segment s = j.Input.Segments[i];
                pieceOf[i] = -1;
                if (!MotorwayRibbons.IsLaid(s.Section))
                {
                    foreach (int n in new[] { s.Start, s.End })
                    {
                        MotorwayRibbons.Node at = ribbons.Nodes[n];
                        at.Others++;
                        ribbons.Nodes[n] = at;
                    }

                    continue;
                }

                pieceOf[i] = ribbons.Pieces.Count;
                ribbons.Pieces.Add(new MotorwayRibbons.Piece
                {
                    Start = s.Start, End = s.End, Curve = s.Curve, Length = s.Curve.Length(), Section = s.Section, StartTrim = s.StartTrim, EndTrim = s.EndTrim,
                    OffGround = s.Tunnel || j.SegmentPiece[i].Bridge || j.SegmentPiece[i].Lifted,   // a road that leads up to a bridge is on the ground
                });
            }

            ribbons.Solve();
            return ribbons;
        }

        /// <summary>The outer edges (hard shoulders and all) of a piece at one end as laid, left and right looking away from the node, and its driving edges.</summary>
        internal static void End(MotorwayRibbons ribbons, int piece, bool atStart, out float2 left, out float2 right, out float2 away)
        {
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            CrossSection section = ribbons.Pieces[piece].Section;
            LaneTaper taper = atStart ? r.StartTaper : r.EndTaper, over = atStart ? r.EndTaper : r.StartTaper;
            // A taper of several pieces may begin at this piece's other end and go on past this one.
            if (over?.From == null || (atStart ? r.EndTaperLength : r.StartTaperLength) < ribbons.Pieces[piece].Length - 0.01f) over = null;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (!LaneTaper.Moving(section.Lanes[i].Type)) continue;
                float2 e = taper != null ? taper.Target[i] : over != null ? over.From[i] : section.LaneEdges(i);
                low = math.min(low, e.x);
                high = math.max(high, e.y);
            }

            int k = atStart ? 0 : r.To.Length - 1;
            left = r.To[k] + r.ToRight[k] * low;
            right = r.To[k] + r.ToRight[k] * high;
            away = math.normalizesafe(atStart ? r.To[1] - r.To[0] : r.To[k - 1] - r.To[k]);
            if (!atStart) (left, right) = (right, left);
        }

        /// <summary>Four one-way roads at a node, two in and two out (<see cref="MotorwayRibbons.IsKnot"/>'s count; its angles are its own).</summary>
        internal static bool IsKnot(MotorwayRibbons ribbons, List<(int piece, bool atStart)> arms)
        {
            if (arms.Count != 4) return false;
            int leavingCount = 0;
            foreach ((int piece, bool atStart) in arms)
            {
                if (!MotorwayRibbons.OneWay(atStart ? ribbons.Pieces[piece].Section : ribbons.Pieces[piece].Section.Reversed(), out bool leaving)) return false;
                if (leaving) leavingCount++;
            }

            return leavingCount == 2;
        }

        [Test]
        public void PiecesMeetOnTheSameEdgesAtEveryNodeWithNoPlate()
        {
            int forks = 0, inLine = 0, open = 0, plated = 0, halves = 0, sideBySide = 0, knots = 0;
            var wrong = new List<string>();
            foreach (string name in ImportedJunction.Names())
            {
                MotorwayRibbons ribbons = Lay(ImportedJunction.Of(name));
                for (int n = 0; n < ribbons.Nodes.Count; n++)
                {
                    var arms = new List<(int piece, bool atStart)>();
                    for (int i = 0; i < ribbons.Pieces.Count; i++)
                    {
                        if (ribbons.Pieces[i].Start == n) arms.Add((i, true));
                        if (ribbons.Pieces[i].End == n) arms.Add((i, false));
                    }

                    if (!ribbons.Open[n])
                    {
                        if (arms.Count == 2 || arms.Count == 3) plated++;
                        continue;
                    }

                    open++;
                    // Find's default for none is piece 0, itself two-way in a clip where the first piece is.
                    int twoWay = arms.FindIndex(x => ribbons.Pieces[x.piece].TwoWay);
                    if (twoWay >= 0)
                    {
                        (int piece, bool atStart) both = arms[twoWay];
                        // One-way roads into the halves of a two-way one: each ends on that road's edge on its own side.
                        halves++;
                        End(ribbons, both.piece, both.atStart, out float2 left, out float2 right, out _);
                        foreach ((int piece, bool atStart) in arms)
                        {
                            if (piece == both.piece) continue;
                            End(ribbons, piece, atStart, out float2 oneLeft, out float2 oneRight, out _);
                            float off = math.min(math.distance(oneLeft, right), math.distance(oneRight, left));
                            if (off > 0.02f) wrong.Add($"{name} node {n}: {off:0.00} m off the two-way road's edge");
                        }

                        continue;
                    }

                    MotorwayRibbons.ForkPlan fork = ribbons.Forks[n];
                    if (fork == null && IsKnot(ribbons, arms))
                    {
                        // Two roads in and two out side by side (#1238, Ashford): each edge of a road in is an edge of a road out.
                        knots++;
                        var ends = new List<(float2 left, float2 right, bool leaving)>();
                        foreach ((int piece, bool atStart) in arms)
                        {
                            End(ribbons, piece, atStart, out float2 endLeft, out float2 endRight, out _);
                            MotorwayRibbons.OneWay(atStart ? ribbons.Pieces[piece].Section : ribbons.Pieces[piece].Section.Reversed(), out bool leaving);
                            ends.Add((endLeft, endRight, leaving));
                        }

                        float off = 0f;
                        foreach ((float2 left, float2 right, bool leaving) e in ends)
                        {
                            foreach (float2 corner in new[] { e.left, e.right })
                            {
                                float other = float.MaxValue;
                                foreach ((float2 left, float2 right, bool leaving) f in ends)
                                {
                                    if (f.leaving != e.leaving) other = math.min(other, math.min(math.distance(corner, f.left), math.distance(corner, f.right)));
                                }

                                off = math.max(off, other);
                            }
                        }

                        if (off > 0.02f) wrong.Add($"{name} node {n}: {off:0.00} m off at a knot");
                        continue;
                    }

                    if (fork == null && arms.Count > 2)
                    {
                        // One-way roads side by side into one: the outermost two end on its edges, and together they are as wide as it.
                        sideBySide++;
                        var ends = new List<(float2 left, float2 right)>();
                        foreach ((int piece, bool atStart) in arms)
                        {
                            End(ribbons, piece, atStart, out float2 endLeft, out float2 endRight, out _);
                            ends.Add((endLeft, endRight));
                        }

                        int widest = 0;
                        for (int i = 1; i < ends.Count; i++)
                        {
                            if (math.distance(ends[i].left, ends[i].right) > math.distance(ends[widest].left, ends[widest].right)) widest = i;
                        }

                        float sum = 0f, toLeft = float.MaxValue, toRight = float.MaxValue;
                        for (int i = 0; i < ends.Count; i++)
                        {
                            if (i == widest) continue;
                            sum += math.distance(ends[i].left, ends[i].right);
                            // Looking the other way, an arm's right is on the stem's left.
                            toLeft = math.min(toLeft, math.distance(ends[i].right, ends[widest].left));
                            toRight = math.min(toRight, math.distance(ends[i].left, ends[widest].right));
                        }

                        float off = math.max(math.abs(sum - math.distance(ends[widest].left, ends[widest].right)), math.max(toLeft, toRight));
                        if (off > 0.02f) wrong.Add($"{name} node {n}: {off:0.00} m off side by side");
                        continue;
                    }

                    (int piece, bool atStart) a = fork == null ? arms[0] : arms.Find(x => x.piece == fork.MainPiece), b = fork == null ? arms[1] : arms.Find(x => x.piece == fork.StemPiece);
                    End(ribbons, a.piece, a.atStart, out float2 aLeft, out float2 aRight, out float2 aAway);
                    End(ribbons, b.piece, b.atStart, out float2 bLeft, out float2 bRight, out float2 bAway);
                    float gap = fork == null ? math.max(math.distance(aLeft, bRight), math.distance(aRight, bLeft))
                        : fork.Side > 0 ? math.distance(aLeft, bRight) : math.distance(aRight, bLeft);
                    if (gap > 0.02f) wrong.Add($"{name} node {n}: {gap:0.00} m between the edges");
                    if (fork == null)
                    {
                        inLine++;
                        continue;
                    }

                    forks++;
                    // The slip road begins no further out than the single carriageway's edge.
                    (int piece, bool atStart) l = arms.Find(x => x.piece == fork.LinkPiece);
                    End(ribbons, l.piece, l.atStart, out float2 lLeft, out float2 lRight, out _);
                    float out1 = fork.Side > 0 ? math.distance(lRight, bLeft) : math.distance(lLeft, bRight);
                    if (out1 > 0.1f) TestContext.WriteLine($"{name} node {n}: the slip road starts {out1:0.00} m off the edge");
                }
            }

            TestContext.WriteLine($"{forks} forks, {inLine} in line, {open} open, {halves} into a two-way road, {sideBySide} side by side into one, {knots} knots, {plated} of two or three arms with a plate");
            foreach (string w in wrong) TestContext.WriteLine(w);
            Assert.That(wrong, Is.Empty);
            Assert.That(forks, Is.GreaterThan(50));
            Assert.That(inLine, Is.GreaterThan(100));
        }

        [Test]
        public void NoCarriagewayStepsAsideAtANode()
        {
            // How much a carriageway's laid line turns over two steps (4 m at most), along it and through the nodes it goes on through.
            var wrong = new List<string>();
            float furthest = 0f, sharpest = 0f, atKnots = 0f;
            string place = null;
            void Turn(string what, string where, float2 was, float2 now, float onTheMap)
            {
                float turned = math.abs(was.x * now.y - was.y * now.x);
                if (s_KnownSteps.Contains(what)) return;
                sharpest = math.max(sharpest, turned);
                if (turned > Sharp + onTheMap) wrong.Add($"{what}{where}: turns {turned:0.00}");
            }

            foreach (string name in ImportedJunction.Names())
            {
                MotorwayRibbons ribbons = Lay(ImportedJunction.Of(name));
                for (int i = 0; i < ribbons.Pieces.Count; i++)
                {
                    MotorwayRibbons.Ribbon r = ribbons.Ribbons[i];
                    if (r == null || ribbons.Pieces[i].Section.Link) continue;
                    for (int k = 0; k < r.To.Length; k++)
                    {
                        float moved = math.distance(r.To[k], r.From[k]), knot = KnotRoom(ribbons, i);
                        if (knot > 0f)
                        {
                            // Into a knot the roads are laid side by side where the map has their lines meet at a point.
                            atKnots = math.max(atKnots, moved);
                            if (moved > knot) wrong.Add($"{name} piece {i} at {r.From[k].x:0},{r.From[k].y:0}: moved {moved:0.00} m, more than {knot:0.00} into a knot");
                        }
                        else if (moved > furthest) (furthest, place) = (moved, $"{name} piece {i} at {r.From[k].x:0},{r.From[k].y:0}");
                        if (k < 2) continue;
                        Turn($"{name} piece {i}", $" at {r.From[k].x:0},{r.From[k].y:0}", math.normalizesafe(r.To[k - 1] - r.To[k - 2]), math.normalizesafe(r.To[k] - r.To[k - 1]),
                            math.abs(r.FromRight[k].x * r.FromRight[k - 2].y - r.FromRight[k].y * r.FromRight[k - 2].x) * 0.5f);
                    }
                }

                for (int n = 0; n < ribbons.Nodes.Count; n++)
                {
                    if (!ribbons.Open[n]) continue;
                    var arms = new List<(int piece, bool atStart)>();
                    for (int i = 0; i < ribbons.Pieces.Count; i++)
                    {
                        if (ribbons.Pieces[i].Section.Link || ribbons.Forks[n] != null && ribbons.Forks[n].LinkPiece == i) continue;
                        if (ribbons.Pieces[i].Start == n) arms.Add((i, true));
                        if (ribbons.Pieces[i].End == n) arms.Add((i, false));
                    }

                    if (arms.Count != 2) continue;
                    End(ribbons, arms[0].piece, arms[0].atStart, out _, out _, out float2 a);
                    End(ribbons, arms[1].piece, arms[1].atStart, out _, out _, out float2 b);
                    Turn($"{name} node {n}", "", -a, b, 0f);
                }
            }

            TestContext.WriteLine($"moved {furthest:0.00} m at most ({place}), {atKnots:0.00} m into a knot, turns {sharpest:0.000} at most");
            foreach (string w in wrong) TestContext.WriteLine(w);
            Assert.That(wrong, Is.Empty);
            Assert.That(furthest, Is.LessThan(6f), "where several forks follow each other within metres; elsewhere under half of that");
        }

        /// <summary>
        /// How far a piece with an end at a knot (<see cref="IsKnot"/>) may be moved, metres: half as far as the two roads in, or the two
        /// out, are wide together, whichever is more, as their lines meet at the node and they are laid side by side there. 0 for a piece
        /// at no knot.
        /// </summary>
        static float KnotRoom(MotorwayRibbons ribbons, int piece)
        {
            float room = 0f;
            foreach (int n in new[] { ribbons.Pieces[piece].Start, ribbons.Pieces[piece].End })
            {
                var arms = new List<(int piece, bool atStart)>();
                for (int i = 0; i < ribbons.Pieces.Count; i++)
                {
                    if (ribbons.Pieces[i].Start == n) arms.Add((i, true));
                    if (ribbons.Pieces[i].End == n) arms.Add((i, false));
                }

                if (!ribbons.Open[n] || ribbons.Forks[n] != null || !IsKnot(ribbons, arms)) continue;
                float ins = 0f, outs = 0f;
                foreach ((int i, bool atStart) in arms)
                {
                    MotorwayRibbons.OneWay(atStart ? ribbons.Pieces[i].Section : ribbons.Pieces[i].Section.Reversed(), out bool leaving);
                    if (leaving) outs += ribbons.Pieces[i].Section.TotalWidth;
                    else ins += ribbons.Pieces[i].Section.TotalWidth;
                }

                room = math.max(room, 0.5f * math.max(ins, outs));
            }

            return room;
        }

        /// <summary>
        /// Pieces and nodes of the Kent clips (#1238, Strood) that step aside, left for a later pass. Roundabouts there are drawn
        /// as trunk carriageways: where the ring parts into two roads as wide as itself, or a one-lane road leaves it, the arm
        /// that turns away is eased about a metre aside within the first metres of the fork (split pieces 19 and 31, teardrop
        /// piece 24); the west teardrop's ring keeps the kinks its short pieces had before this pass (pieces 25, 36, 40 to 42 and
        /// 48, node 46); where the east ring turns away from its exit going straight on, the ring bends 7 degrees at the fork
        /// (node 19) and 6 degrees at the next node (26).
        /// </summary>
        static readonly HashSet<string> s_KnownSteps = new HashSet<string>
        {
            "split-a2-roundabout-strood piece 19", "split-a2-roundabout-strood piece 31", "teardrop-m2-strood piece 24",
            "teardrop-m2-strood piece 25", "teardrop-m2-strood piece 36", "teardrop-m2-strood piece 40", "teardrop-m2-strood piece 41",
            "teardrop-m2-strood piece 42", "teardrop-m2-strood piece 48", "teardrop-m2-strood node 46",
            "teardrop-m2-strood node 19", "teardrop-m2-strood node 26",
        };

        /// <summary>A carriageway may turn this much more in 2 m than the map's own line does there (as a sine): it comes near that only where six lanes split four and two at the map's edge.</summary>
        const float Sharp = 0.1f;
    }
}
