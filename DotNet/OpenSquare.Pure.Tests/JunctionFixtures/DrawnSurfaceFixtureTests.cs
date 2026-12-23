using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// What the cuts leave of a road's surface (#1238, <see cref="MotorwayRibbons.BareStretches()"/>). A road is cut where another
    /// road's surface lies over it; cut where none does, it is not drawn and the ground shows through it, with every route
    /// whole and its heights sound, so nothing else finds it.
    /// </summary>
    [TestFixture]
    public class DrawnSurfaceFixtureTests
    {
        /// <summary>The pieces of a way, in the clip's order.</summary>
        static List<int> PiecesOf(ImportedJunction j, int[] pieceOf, long way)
        {
            var pieces = new List<int>();
            for (int i = 0; i < pieceOf.Length; i++)
            {
                if (pieceOf[i] >= 0 && j.SegmentPiece[i].WayId == way) pieces.Add(pieceOf[i]);
            }

            return pieces;
        }

        /// <summary>The node two ways have in common that is nearest a place, -1 for none.</summary>
        static int NodeOf(MotorwayRibbons ribbons, List<int> a, List<int> b, float2 near)
        {
            int best = -1;
            foreach (int x in a)
            foreach (int n in new[] { ribbons.Pieces[x].Start, ribbons.Pieces[x].End })
            {
                if (!b.Any(y => ribbons.Pieces[y].Start == n || ribbons.Pieces[y].End == n)) continue;
                if (best < 0 || math.distance(ribbons.Nodes[n].Position.xz, near) < math.distance(ribbons.Nodes[best].Position.xz, near)) best = n;
            }

            return best;
        }

        /// <summary>How many metres of a piece's lanes are cut away at its widest cut within <paramref name="reach"/> metres of a place.</summary>
        static float MostCut(MotorwayRibbons ribbons, int piece, float2 at, float reach)
        {
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            if (r == null || r.Cuts.Count == 0) return 0f;
            float2 lanes = LaneTaper.DrivingEdges(ribbons.Pieces[piece].Section);
            const int across = 20;
            float most = 0f;
            for (int k = 0; k < r.From.Length; k++)
            {
                if (math.distance(r.Lay(r.From[k]), at) > reach) continue;
                int cut = 0;
                for (int c = 0; c < across; c++)
                {
                    float2 p = r.Lay(r.From[k] + r.FromRight[k] * math.lerp(lanes.x, lanes.y, (c + 0.5f) / across));
                    if (r.Cuts.Any(x => x.Beyond(p) < 0f)) cut++;
                }

                most = math.max(most, cut * (lanes.y - lanes.x) / across);
            }

            return most;
        }

        static string Told(ImportedJunction j, int[] pieceOf, MotorwayRibbons ribbons, MotorwayRibbons.BareStretch b)
        {
            int segment = System.Array.IndexOf(pieceOf, b.Piece);
            float2 lanes = LaneTaper.DrivingEdges(ribbons.Pieces[b.Piece].Section);
            return $"way {j.SegmentPiece[segment].WayId} at ({b.At.x:0},{b.At.y:0}): {b.Width:0.0} m of {lanes.y - lanes.x:0.0} m not drawn for {b.Length:0} m";
        }

        /// <summary>
        /// Where the A1 meets the 2a Circular in Lisbon a one-lane slip road (way 405524318) parts into two roads of two lanes
        /// (ways 720101933 and 720101934), which end side by side at one junction of six roads 56 m on. There the two touch,
        /// and the lesser is cut at the other's edge, each followed back 80 m for it: past the fork both walks ran on along
        /// the slip road, which was then cut at its own edge line. Its last 24 m before the fork were not drawn but for one
        /// shoulder, the ground showing between a carriageway and a loop (wave 17, Sacavem box; every route was found and
        /// the audit said nothing). On both traffic sides.
        /// Waits for the clip <c>fork-before-junction-a1-2circ-lisbon</c> (its row is in Tools/osm/junction_clips.tsv).
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ASlipRoadThatPartsInTwoBeforeAJunctionKeepsItsLanes(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of("fork-before-junction-a1-2circ-lisbon", leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out int[] pieceOf);
            List<int> stem = PiecesOf(j, pieceOf, 405524318), one = PiecesOf(j, pieceOf, 720101933), other = PiecesOf(j, pieceOf, 720101934);
            Assert.That(stem, Is.Not.Empty);
            Assert.That(one, Is.Not.Empty);
            Assert.That(other, Is.Not.Empty);

            // What the clip was cut for: the two part at a fork and end at one node of four roads or more, less than 80 m on.
            int fork = NodeOf(ribbons, stem, one, float2.zero);
            Assert.That(fork, Is.GreaterThanOrEqualTo(0));
            Assert.That(NodeOf(ribbons, stem, other, float2.zero), Is.EqualTo(fork), "both leave the slip road at one node");
            Assert.That(ribbons.Forks[fork], Is.Not.Null, "a fork with no plate");
            float2 at = ribbons.Nodes[fork].Position.xz;
            int meet = -1;
            foreach (int x in one)
            foreach (int n in new[] { ribbons.Pieces[x].Start, ribbons.Pieces[x].End })
            {
                if (n != fork && other.Any(y => ribbons.Pieces[y].Start == n || ribbons.Pieces[y].End == n)) meet = n;
            }

            Assert.That(meet, Is.GreaterThanOrEqualTo(0), "the two end at one node");
            Assert.That(ribbons.Pieces.Count(p => p.Start == meet || p.End == meet), Is.GreaterThanOrEqualTo(4), "a junction of four roads or more");
            Assert.That(one.Sum(x => ribbons.Pieces[x].Length), Is.LessThan(MotorwayRibbons.TouchReach), "nearer than the two are followed");
            Assert.That(one.Concat(other).Any(x => ribbons.Ribbons[x] != null && ribbons.Ribbons[x].Cuts.Count > 0), Is.True, "one of the two is cut at the other's edge");

            // The slip road before the fork keeps every lane.
            foreach (int piece in stem)
            {
                Assert.That(MostCut(ribbons, piece, at, 40f), Is.Zero, "metres of the slip road's lanes cut away within 40 m of the fork");
            }

            // And of the two after it, neither is cut where the other is not drawn.
            var mine = new HashSet<int>(stem.Concat(one).Concat(other));
            List<string> bare = ribbons.BareStretches().Where(b => mine.Contains(b.Piece)).Select(b => Told(j, pieceOf, ribbons, b)).ToList();
            Assert.That(bare, Is.Empty);
        }

        /// <summary>
        /// The A2's toll plaza at Palmela: a two-lane slip road (way 405330694) parts into two pairs of lanes (ways 1041635766
        /// and 1370507261, 1042078076 and 1042078075) that run side by side for 165 m and come together again (way 405330695).
        /// Each pair is the other's slip road at one end and never parts from it, so each end took the fork at the far end
        /// for one of its slip road's own and cut "both its arms" at its carriageway's edge line: the carriageway itself and
        /// the road both run into. 60 m before the plaza and 44 m after it were not drawn, nor the pairs' own first metres.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TwoRoadsThatPartAndComeTogetherAgainAreDrawnFromEndToEnd(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of("trumpet-a2-palmela", leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out int[] pieceOf);
            List<int> before = PiecesOf(j, pieceOf, 405330694), after = PiecesOf(j, pieceOf, 405330695);
            List<int> south = PiecesOf(j, pieceOf, 1041635766), north = PiecesOf(j, pieceOf, 1042078076);
            List<int> southOn = PiecesOf(j, pieceOf, 1370507261), northOn = PiecesOf(j, pieceOf, 1042078075);
            int parts = NodeOf(ribbons, before, south, float2.zero), meets = NodeOf(ribbons, after, southOn, float2.zero);
            Assert.That(parts, Is.GreaterThanOrEqualTo(0));
            Assert.That(meets, Is.GreaterThanOrEqualTo(0));
            Assert.That(NodeOf(ribbons, before, north, float2.zero), Is.EqualTo(parts), "the two pairs part at one node");
            Assert.That(NodeOf(ribbons, after, northOn, float2.zero), Is.EqualTo(meets), "and come together at one node");
            Assert.That(ribbons.Forks[parts], Is.Not.Null, "a fork with no plate where they part");
            Assert.That(ribbons.Forks[meets], Is.Not.Null, "and where they come together");

            // The road before the plaza and the road after it keep every lane.
            foreach (int piece in before) Assert.That(MostCut(ribbons, piece, ribbons.Nodes[parts].Position.xz, 80f), Is.Zero, "metres cut away of the road before the plaza");
            foreach (int piece in after) Assert.That(MostCut(ribbons, piece, ribbons.Nodes[meets].Position.xz, 80f), Is.Zero, "metres cut away of the road after it");

            // Each pair is whole where it is the carriageway: for the first 20 m from the end it does not leave as the slip road.
            foreach ((int node, List<int> pair) in new[] { (parts, south), (parts, north), (meets, southOn), (meets, northOn) })
            {
                MotorwayRibbons.ForkPlan fork = ribbons.Forks[node];
                if (!pair.Contains(fork.MainPiece)) continue;
                Assert.That(MostCut(ribbons, fork.MainPiece, ribbons.Nodes[node].Position.xz, 20f), Is.Zero, $"metres cut away of the carriageway at node {node}");
            }

            var mine = new HashSet<int>(before.Concat(after).Concat(south).Concat(north).Concat(southOn).Concat(northOn));
            List<string> bare = ribbons.BareStretches().Where(b => mine.Contains(b.Piece)).Select(b => Told(j, pieceOf, ribbons, b)).ToList();
            Assert.That(bare, Is.Empty);
        }

        /// <summary>No clip has a stretch of road whose lanes are cut away with no other road drawn there, on either traffic side.</summary>
        [Test]
        public void NoRoadIsCutAwayWhereNoOtherRoadIsDrawn()
        {
            var bare = new List<string>();
            int cut = 0;
            foreach (string name in ImportedJunction.Names())
            {
                foreach (bool leftHand in new[] { false, true })
                {
                    ImportedJunction j = ImportedJunction.Of(name, leftHand);
                    MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out int[] pieceOf);
                    foreach (MotorwayRibbons.Ribbon r in ribbons.Ribbons)
                    {
                        if (r != null && r.Cuts.Count > 0) cut++;
                    }

                    foreach (MotorwayRibbons.BareStretch b in ribbons.BareStretches()) bare.Add($"{name}{(leftHand ? " (left)" : "")}: {Told(j, pieceOf, ribbons, b)}");
                }
            }

            Assert.That(cut, Is.GreaterThan(100), "pieces with a cut looked at");
            Assert.That(bare, Is.Empty);
        }

        /// <summary>
        /// The measure itself, on the middle third of a plain carriageway: a cut across all its lanes with nothing else
        /// there is a stretch as long as the cut; one that leaves a lane's width is none; nor is one shorter than the least.
        /// </summary>
        [Test]
        public void ACutAcrossARoadsLanesWithNothingElseThereIsABareStretch()
        {
            ImportedJunction j = ImportedJunction.Of("lanegain-a1-vila-franca");
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            Assert.That(ribbons.BareStretches(), Is.Empty, "the clip as it is");

            // The longest piece that is laid: its middle third.
            int piece = -1;
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                if (ribbons.Ribbons[i] == null || ribbons.Within(i) || ribbons.Pieces[i].Fixed) continue;
                if (piece < 0 || ribbons.Pieces[i].Length > ribbons.Pieces[piece].Length) piece = i;
            }

            Assert.That(piece, Is.GreaterThanOrEqualTo(0));
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            float length = ribbons.Pieces[piece].Length;
            Assert.That(length, Is.GreaterThan(45f), "room for the cut far from both ends");
            float2 lanes = LaneTaper.DrivingEdges(ribbons.Pieces[piece].Section);
            int n = r.From.Length, from = n / 3, to = 2 * n / 3;

            // The kept side of a cut is to its right looking along it: one along a line `across` metres from the road's
            // middle, with the sign turned, cuts what lies to its right.
            MotorwayRibbons.Cut Along(float across, int first, int last)
            {
                var points = new List<float2>();
                for (int k = first; k <= last; k++) points.Add(r.Lay(r.From[k] + r.FromRight[k] * across));
                return new MotorwayRibbons.Cut { Points = points.ToArray(), Sign = -1f, Before = false };
            }

            float cutLength = 0f;
            for (int k = from + 1; k <= to; k++) cutLength += math.distance(r.From[k - 1], r.From[k]);

            r.Cuts.Add(Along(lanes.x - 0.25f, from, to));
            List<MotorwayRibbons.BareStretch> bare = ribbons.BareStretches();
            Assert.That(bare.Count, Is.EqualTo(1), "all the lanes cut away for a third of the piece");
            Assert.That(bare[0].Piece, Is.EqualTo(piece));
            Assert.That(bare[0].Length, Is.EqualTo(cutLength).Within(2f * MotorwayRibbons.Step));
            Assert.That(bare[0].Width, Is.EqualTo(lanes.y - lanes.x).Within(0.6f));
            Assert.That(math.distance(bare[0].At, r.Lay(r.From[n / 2])), Is.LessThan(cutLength));

            // A lane's width left: the road is narrower there, not gone.
            r.Cuts.Clear();
            r.Cuts.Add(Along(lanes.x + 3.5f, from, to));
            Assert.That(ribbons.BareStretches(), Is.Empty, "3.5 m of lanes left");

            // Less than the least left, but too short to count.
            r.Cuts.Clear();
            int few = math.max(1, (int)(2f * (n - 1) / length));
            r.Cuts.Add(Along(lanes.x - 0.25f, n / 2, n / 2 + few));
            Assert.That(ribbons.BareStretches(), Is.Empty, "a cut of some 2 m along");
        }
    }
}
