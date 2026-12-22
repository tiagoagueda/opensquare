using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Drawing faults of the Kent acceptance run of the motorway plan (#1238, phase 4.2, gate 2), with traffic on the left as in
    /// Kent and on the right: the same faults showed both ways. Clips cut from the frozen Kent extract of 17 Dec 2026.
    /// <list type="bullet">
    /// <item>At the M20's junction 9 at Ashford two one-way roads come into one node and two leave it, where the map has a merge and
    /// a diverge a few metres apart (a knot of the loops): drawn as a plate, then as one crossroads' surface, it stayed a dark
    /// unmarked plate with overlapping chunks and lines crossing. The roads in and out lie side by side with no plate
    /// (<see cref="MotorwayRibbons.IsKnot"/>), and what is drawn is checked: no plate, no road on another, no line across another.</item>
    /// <item>On the A2070 a two-lane road opens into a dual carriageway of two lanes each way, a lane of a one-way road turns
    /// into a cycle lane, and a one-way road with a cycle lane joins a two-way road with one: each ended square, with a
    /// plate between.</item>
    /// </list>
    /// </summary>
    [TestFixture]
    public class KentJunctionFixtureTests
    {
        const string Gyratory = "gyratory-m20-j9-ashford", Widening = "widening-a2070-ashford";

        /// <summary>Round 15 (#1238): the A28's dual carriageway ending on the bridge road; the knot of a loop at the M20's junction 9; the slip road from the M25 to the M26 at Chevening.</summary>
        const string DualEnd = "dual-end-m20-ashford", LoopKnot = "loop-knot-m20-ashford", Chevening = "loop-stub-m25-m26-chevening";

        /// <summary>
        /// Round 16 (#1238): the knot of two loops of the M20's junction 9 where a slip road comes in (the dark plate of junctions 17 and
        /// 20 of the round-15 run); the link that leaves another such knot and drops a lane 37 m on (the square slab of junction 10).
        /// </summary>
        const string LoopMeet = "loop-meet-m20-ashford", LaneDrop = "lane-drop-m20-ashford";

        /// <summary>Where the two trunk carriageways of the loop meet over a 2 m piece, two in and two out, about 50 degrees apart.</summary>
        const long Knot = 26761087;

        /// <summary>Where the two-lane link out of the A20's knot goes on with one lane.</summary>
        const long LinkDropsALane = 1826358818;

        /// <summary>Where the A28's carriageways end on the two-way bridge road at the lights: its two nodes and the two-way road's.</summary>
        const long DualEndsIn = 6769171022, DualEndsOut = 26693767, BridgeRoad = 6383670869;

        /// <summary>The two-way stub of the bridge road between the dual carriageway's ends, which only one way can be driven.</summary>
        const long OneWayStub = 681652034;

        /// <summary>Where the slip road to the M26 leaves the M25's two lanes, which have no hard shoulder.</summary>
        const long CheveningDiverge = 273690;

        /// <summary>
        /// Knots of the loops: where the slip road (four lanes) and the loop (three) come in, 6 m before the A20 (two) and the loop
        /// (three) go on; where the A20's four lanes and the loop's three come in, 6 m before the link (two) and the loop (three) go on.
        /// </summary>
        const long SlipRoadAtTheLights = 26689379, A20AtTheLights = 1826358811;

        /// <summary>The two-lane road opening into a dual carriageway; a lane turning into a cycle lane; the one-way road with a cycle lane into the two-way road with one.</summary>
        const long DualCarriagewayStarts = 13714173017, LaneBecomesCycleLane = 31013592, CycleLaneJoinsTwoWayRoad = 324811294;

        static int NodeOf(ImportedJunction j, long osmNode)
        {
            foreach ((long id, NVector2 at, int _) in j.OsmJoins())
            {
                if (id == osmNode) return j.NodeNear(at, ImportedJunction.PlacedSnap);
            }

            return -1;
        }

        static List<(int piece, bool atStart)> Arms(MotorwayRibbons ribbons, int n)
        {
            var arms = new List<(int, bool)>();
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                if (ribbons.Pieces[i].Start == n) arms.Add((i, true));
                if (ribbons.Pieces[i].End == n) arms.Add((i, false));
            }

            return arms;
        }

        /// <summary>How far from a knot its roads are looked at for what is drawn, metres.</summary>
        const float KnotReach = 45f;

        [TestCase(LoopKnot, Knot, false)]
        [TestCase(LoopKnot, Knot, true)]
        [TestCase(LoopMeet, SlipRoadAtTheLights, false)]
        [TestCase(LoopMeet, SlipRoadAtTheLights, true)]
        [TestCase(LaneDrop, A20AtTheLights, false)]
        [TestCase(LaneDrop, A20AtTheLights, true)]
        [TestCase(Gyratory, SlipRoadAtTheLights, false)]
        [TestCase(Gyratory, SlipRoadAtTheLights, true)]
        [TestCase(Gyratory, A20AtTheLights, false)]
        [TestCase(Gyratory, A20AtTheLights, true)]
        public void AKnotIsLaidWithNoPlateTheRoadsInAndOutSideBySide(string clip, long osmNode, bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(clip, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, osmNode);
            Assert.That(n, Is.GreaterThanOrEqualTo(0), "a node stands at OSM's");
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            Assert.That(MotorwayRibbonFixtureTests.IsKnot(ribbons, arms), Is.True, "two roads in, two out");
            Assert.That(ribbons.Open[n], Is.True, "no plate");
            Assert.That(ribbons.Crossroads[n], Is.EqualTo(-1), "no crossroads' surface");
            Assert.That(ribbons.Forks[n], Is.Null);

            // Each edge of a road in is an edge of a road out; the two roads in touch at a corner of their surfaces, or the two out do.
            var ends = new List<(float2 left, float2 right, bool leaving, int piece, bool atStart)>();
            foreach ((int piece, bool atStart) in arms)
            {
                MotorwayRibbonFixtureTests.End(ribbons, piece, atStart, out float2 left, out float2 right, out _);
                MotorwayRibbons.OneWay(atStart ? ribbons.Pieces[piece].Section : ribbons.Pieces[piece].Section.Reversed(), out bool leaving);
                ends.Add((left, right, leaving, piece, atStart));
            }

            foreach (var e in ends)
            {
                foreach (float2 corner in new[] { e.left, e.right })
                {
                    float other = float.MaxValue;
                    foreach (var f in ends)
                    {
                        if (f.leaving != e.leaving) other = math.min(other, math.min(math.distance(corner, f.left), math.distance(corner, f.right)));
                    }

                    Assert.That(other, Is.LessThan(0.02f), $"piece {e.piece}'s corner at {corner.x:0.0},{corner.y:0.0} is a corner of a road the other way");
                }
            }

            float touchIn = Touch(ribbons, ends.FindAll(e => !e.leaving)), touchOut = Touch(ribbons, ends.FindAll(e => e.leaving));
            Assert.That(math.min(touchIn, touchOut), Is.LessThan(0.05f), "the two pairs touch");
            Assert.That(math.max(touchIn, touchOut), Is.LessThan(1f), "and are no more than a strip's width apart at the other side");
            Assert.That(DrawingFaults(ribbons, arms, Nodes(ribbons, n, KnotReach)), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhereTheLinkFromAKnotDropsALaneThereIsNoPlateAndItsEdgesMeet(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(LaneDrop, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, LinkDropsALane), knot = NodeOf(j, A20AtTheLights);
            Assert.That(n, Is.GreaterThanOrEqualTo(0));
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            Assert.That(arms, Has.Count.EqualTo(2));
            Assert.That(ribbons.Open[n], Is.True, "no plate");
            MotorwayRibbonFixtureTests.End(ribbons, arms[0].piece, arms[0].atStart, out float2 aLeft, out float2 aRight, out _);
            MotorwayRibbonFixtureTests.End(ribbons, arms[1].piece, arms[1].atStart, out float2 bLeft, out float2 bRight, out _);
            Assert.That(math.max(math.distance(aLeft, bRight), math.distance(aRight, bLeft)), Is.LessThan(0.02f), "the edges meet");
            (int piece, bool atStart) two = arms.Find(a => ribbons.Pieces[a.piece].Section.Count(LaneType.Driving, LaneDirection.Forward) == 2);
            LaneTaper taper = two.atStart ? ribbons.Ribbons[two.piece]?.StartTaper : ribbons.Ribbons[two.piece]?.EndTaper;
            Assert.That(taper?.EndsCount ?? 0, Is.EqualTo(1), "the lane that ends runs out along a taper");

            // From the drop back to the knot and the roads there: nothing drawn lies over anything else, and no plate.
            var near = Nodes(ribbons, n, 60f);
            Assert.That(near, Does.Contain(knot));
            var pieces = new List<(int piece, bool atStart)>();
            foreach (int m in near) pieces.AddRange(Arms(ribbons, m));
            Assert.That(DrawingFaults(ribbons, pieces, near), Is.Empty);
        }

        /// <summary>How far apart the nearest corners of two roads' surfaces are where they end at a node, metres.</summary>
        static float Touch(MotorwayRibbons ribbons, List<(float2 left, float2 right, bool leaving, int piece, bool atStart)> two)
        {
            float best = float.MaxValue;
            SurfaceEnd(ribbons, two[0].piece, two[0].atStart, out float2 a0, out float2 a1);
            SurfaceEnd(ribbons, two[1].piece, two[1].atStart, out float2 b0, out float2 b1);
            foreach (float2 a in new[] { a0, a1 })
            {
                foreach (float2 b in new[] { b0, b1 }) best = math.min(best, math.distance(a, b));
            }

            return best;
        }

        /// <summary>The two corners of a piece's whole surface at one end, as laid.</summary>
        static void SurfaceEnd(MotorwayRibbons ribbons, int piece, bool atStart, out float2 low, out float2 high)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            float s = atStart ? 0f : p.Length, lowest = float.MaxValue, highest = float.MinValue;
            for (int strip = 0; strip < p.Section.Lanes.Count; strip++)
            {
                float2 e = Edges(ribbons, piece, strip, s);
                lowest = math.min(lowest, e.x);
                highest = math.max(highest, e.y);
            }

            low = Laid(ribbons, piece, s, lowest);
            high = Laid(ribbons, piece, s, highest);
        }

        /// <summary>The nodes within <paramref name="reach"/> of node <paramref name="n"/> that two or more roads meet at.</summary>
        static List<int> Nodes(MotorwayRibbons ribbons, int n, float reach)
        {
            var near = new List<int>();
            for (int m = 0; m < ribbons.Nodes.Count; m++)
            {
                if (Arms(ribbons, m).Count >= 2 && math.distance(ribbons.Nodes[m].Position.xz, ribbons.Nodes[n].Position.xz) <= reach) near.Add(m);
            }

            return near;
        }

        /// <summary>
        /// What the road meshes draw wrong around some nodes, as they lay the roads (each strip's edges with its tapers, moved by
        /// <see cref="MotorwayRibbons.Ribbon.Lay"/>, less what its cuts take away): a plate at a node (drawn dark and unmarked);
        /// a lane of one road on another's surface (overlapping chunks); a painted line of one road across another's.
        /// </summary>
        static List<string> DrawingFaults(MotorwayRibbons ribbons, List<(int piece, bool atStart)> arms, List<int> nodes)
        {
            var faults = new List<string>();
            foreach (int m in nodes)
            {
                if (!ribbons.Open[m] || ribbons.Crossroads[m] >= 0) faults.Add($"node {m} at {ribbons.Nodes[m].Position.x:0},{ribbons.Nodes[m].Position.z:0} has a plate");
            }

            var pieces = new List<int>();
            foreach ((int piece, bool _) in arms)
            {
                if (!pieces.Contains(piece)) pieces.Add(piece);
            }

            var lines = new Dictionary<int, List<List<float2>>>();
            var centres = new Dictionary<int, List<float2>>();
            var surfaces = new Dictionary<int, List<(float2 left, float2 right)>>();
            foreach (int piece in pieces)
            {
                MotorwayRibbons.Piece p = ribbons.Pieces[piece];
                int count = math.max(2, (int)math.ceil(p.Length / 0.5f) + 1);
                var surface = new List<(float2, float2)>();
                var probes = new List<float2>();
                var own = new List<List<float2>>();
                List<int> lanes = DrivingLanes(p.Section);
                for (int k = 0; k <= lanes.Count; k++) own.Add(new List<float2>());
                for (int i = 0; i < count; i++)
                {
                    float s = p.Length * i / (count - 1), lowest = float.MaxValue, highest = float.MinValue;
                    for (int strip = 0; strip < p.Section.Lanes.Count; strip++)
                    {
                        float2 e = Edges(ribbons, piece, strip, s);
                        lowest = math.min(lowest, e.x);
                        highest = math.max(highest, e.y);
                    }

                    surface.Add((Laid(ribbons, piece, s, lowest), Laid(ribbons, piece, s, highest)));
                    for (int k = 0; k < lanes.Count; k++)
                    {
                        float2 e = Edges(ribbons, piece, lanes[k], s);
                        if (e.y - e.x > 0.5f) probes.Add(Laid(ribbons, piece, s, 0.5f * (e.x + e.y)));
                        own[k].Add(Laid(ribbons, piece, s, e.x));
                        if (k == lanes.Count - 1) own[k + 1].Add(Laid(ribbons, piece, s, e.y));
                    }
                }

                foreach (List<float2> line in own) probes.AddRange(line);
                surfaces[piece] = surface;
                centres[piece] = probes;
                lines[piece] = own;
            }

            foreach (int a in pieces)
            {
                foreach (int b in pieces)
                {
                    if (a == b) continue;
                    // Overlapping chunks: a lane or a line of a's, clear of where the two meet, on b's surface as drawn.
                    foreach (float2 c in centres[a])
                    {
                        if (Cut(ribbons, a, c) || Cut(ribbons, b, c) || NearEnds(ribbons, a, b, c, 1f)) continue;
                        if (OnSurface(surfaces[b], c, 0.3f)) faults.Add($"piece {a}'s lane or line at {c.x:0.0},{c.y:0.0} lies on piece {b}");
                    }

                    if (a > b) continue;
                    // Lines crossing: a painted line of a's across one of b's, clear of where their ends meet.
                    foreach (List<float2> la in lines[a])
                    {
                        foreach (List<float2> lb in lines[b])
                        {
                            if (Crossing(la, lb, out float2 x) && !NearEnds(ribbons, a, b, x, 0.3f) && !Cut(ribbons, a, x) && !Cut(ribbons, b, x))
                            {
                                faults.Add($"a line of piece {a} crosses one of piece {b} at {x.x:0.0},{x.y:0.0}");
                            }
                        }
                    }
                }
            }

            return faults;
        }

        /// <summary>A strip's edges <paramref name="s"/> metres from a piece's Start, its tapers applied as the mesh applies them.</summary>
        static float2 Edges(MotorwayRibbons ribbons, int piece, int strip, float s)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            float2 e = p.Section.LaneEdges(strip);
            if (r?.StartTaper != null && s < r.StartTaperLength + (r.StartTaper.From != null ? 0.01f : 0f)) e = r.StartTaper.At(strip, e, s, r.StartTaperLength);
            if (r?.EndTaper != null && p.Length - s < r.EndTaperLength + (r.EndTaper.From != null ? 0.01f : 0f)) e = r.EndTaper.At(strip, e, p.Length - s, r.EndTaperLength);
            return e;
        }

        /// <summary>Where the mesh lays a point <paramref name="across"/> metres right of a piece's line, <paramref name="s"/> metres from its Start.</summary>
        static float2 Laid(MotorwayRibbons ribbons, int piece, float s, float across)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            float t = math.saturate(s / p.Length);
            float2 point = p.Curve.Position(t).xz + math.normalizesafe(p.Curve.Right(t).xz) * across;
            return ribbons.Ribbons[piece]?.Lay(point) ?? point;
        }

        /// <summary>Whether a piece's surface is cut away at a point (<see cref="MotorwayRibbons.Ribbon.Cuts"/>).</summary>
        static bool Cut(MotorwayRibbons ribbons, int piece, float2 p)
        {
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            if (r == null) return false;
            foreach (MotorwayRibbons.Cut c in r.Cuts)
            {
                if (c.Beyond(p) < 0f) return true;
            }

            return false;
        }

        /// <summary>Whether a point is within <paramref name="within"/> of a corner of either piece's end at a node both end at, where they meet edge to edge.</summary>
        static bool NearEnds(MotorwayRibbons ribbons, int a, int b, float2 p, float within)
        {
            MotorwayRibbons.Piece pa = ribbons.Pieces[a], pb = ribbons.Pieces[b];
            foreach (int m in new[] { pa.Start, pa.End })
            {
                if (m != pb.Start && m != pb.End) continue;
                MotorwayRibbonFixtureTests.End(ribbons, a, pa.Start == m, out float2 l, out float2 r, out _);
                MotorwayRibbonFixtureTests.End(ribbons, b, pb.Start == m, out float2 l2, out float2 r2, out _);
                foreach (float2 corner in new[] { l, r, l2, r2 })
                {
                    if (math.distance(p, corner) < within) return true;
                }
            }

            return false;
        }

        /// <summary>Whether a point lies on a surface, at least <paramref name="inside"/> metres in from its edges.</summary>
        static bool OnSurface(List<(float2 left, float2 right)> surface, float2 p, float inside)
        {
            for (int i = 0; i + 1 < surface.Count; i++)
            {
                float2 a = surface[i].left, b = surface[i].right, c = surface[i + 1].right, d = surface[i + 1].left;
                if (math.distance(a, c) < 1e-3f && math.distance(b, d) < 1e-3f) continue;
                float least = float.MaxValue;
                float area = Cross(b - a, c - a) + Cross(c - a, d - a);
                float sign = area >= 0f ? 1f : -1f;
                foreach ((float2 from, float2 to) in new[] { (a, b), (b, c), (c, d), (d, a) })
                {
                    float2 dir = to - from;
                    float l = math.length(dir);
                    if (l < 1e-4f) continue;
                    least = math.min(least, sign * Cross(dir, p - from) / l);
                }

                if (least > inside) return true;
            }

            return false;
        }

        static float Cross(float2 a, float2 b) => a.x * b.y - a.y * b.x;

        /// <summary>Whether two lines cross (not merely touch), and where first.</summary>
        static bool Crossing(List<float2> a, List<float2> b, out float2 at)
        {
            at = default;
            for (int i = 0; i + 1 < a.Count; i++)
            {
                for (int k = 0; k + 1 < b.Count; k++)
                {
                    float2 p = a[i], r = a[i + 1] - a[i], q = b[k], s = b[k + 1] - b[k];
                    float d = Cross(r, s);
                    if (math.abs(d) < 1e-6f) continue;
                    float t = Cross(q - p, s) / d, u = Cross(q - p, r) / d;
                    if (t <= 1e-3f || t >= 1f - 1e-3f || u <= 1e-3f || u >= 1f - 1e-3f) continue;
                    at = p + r * t;
                    return true;
                }
            }

            return false;
        }
        [TestCase(false)]
        [TestCase(true)]
        public void ALaneThatBecomesACycleLaneTapersWithNoPlate(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(Widening, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, LaneBecomesCycleLane);
            Assert.That(n, Is.GreaterThanOrEqualTo(0));
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            Assert.That(arms, Has.Count.EqualTo(2), "the cycle lane's road is laid too");
            Assert.That(ribbons.Open[n], Is.True, "no plate");
            MotorwayRibbonFixtureTests.End(ribbons, arms[0].piece, arms[0].atStart, out float2 aLeft, out float2 aRight, out _);
            MotorwayRibbonFixtureTests.End(ribbons, arms[1].piece, arms[1].atStart, out float2 bLeft, out float2 bRight, out _);
            Assert.That(math.max(math.distance(aLeft, bRight), math.distance(aRight, bLeft)), Is.LessThan(0.02f), "the edges meet");
            MotorwayRibbons.Ribbon wide = ribbons.Ribbons[arms.Find(a => ribbons.Pieces[a.piece].Section.Count(LaneType.Driving, LaneDirection.Forward) == 2).piece];
            Assert.That(wide?.EndTaper ?? wide?.StartTaper, Is.Not.Null, "the lane that ends runs out along a taper");
        }

        [TestCase(DualCarriagewayStarts, 1, false)]
        [TestCase(DualCarriagewayStarts, 1, true)]
        [TestCase(CycleLaneJoinsTwoWayRoad, 0, false)]
        [TestCase(CycleLaneJoinsTwoWayRoad, 0, true)]
        public void OneWayRoadsRunIntoTheHalvesOfATwoWayRoadWithNoPlate(long osmNode, int lanesEnding, bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(Widening, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, osmNode);
            Assert.That(n, Is.GreaterThanOrEqualTo(0));
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            Assert.That(arms, Has.Count.EqualTo(3));
            Assert.That(ribbons.Open[n], Is.True, "no plate");
            (int piece, bool atStart) both = arms.Find(a => ribbons.Pieces[a.piece].TwoWay);
            Assert.That(ribbons.Pieces[both.piece].TwoWay, Is.True);
            MotorwayRibbonFixtureTests.End(ribbons, both.piece, both.atStart, out float2 left, out float2 right, out _);
            foreach ((int piece, bool atStart) in arms)
            {
                if (piece == both.piece) continue;
                MotorwayRibbonFixtureTests.End(ribbons, piece, atStart, out float2 oneLeft, out float2 oneRight, out _);
                Assert.That(math.min(math.distance(oneLeft, right), math.distance(oneRight, left)), Is.LessThan(0.02f), $"piece {piece} ends on the two-way road's edge");
                LaneTaper taper = atStart ? ribbons.Ribbons[piece].StartTaper : ribbons.Ribbons[piece].EndTaper;
                Assert.That(taper?.EndsCount ?? 0, Is.EqualTo(lanesEnding), $"lanes of piece {piece} that run out");
            }
        }

        static List<int> DrivingLanes(CrossSection s)
        {
            var lanes = new List<int>();
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                if (s.Lanes[i].Type == LaneType.Driving) lanes.Add(i);
            }

            return lanes;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhereADualCarriagewayEndsOnATwoWayRoadItsNodesAreOneCrossroads(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(DualEnd, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int a = NodeOf(j, DualEndsIn), b = NodeOf(j, DualEndsOut), c = NodeOf(j, BridgeRoad);
            Assert.That(new[] { a, b, c }, Has.All.GreaterThanOrEqualTo(0));
            Assert.That(ribbons.Crossroads[a], Is.GreaterThanOrEqualTo(0), "a crossroads, with the two-way road among its roads");
            Assert.That(ribbons.Crossroads[b], Is.EqualTo(ribbons.Crossroads[a]), "one surface, not a plate and a slab each");
            Assert.That(ribbons.Crossroads[c], Is.EqualTo(ribbons.Crossroads[a]));
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                MotorwayRibbons.Piece p = ribbons.Pieces[i];
                bool between = (p.Start == a || p.Start == b || p.Start == c) && (p.End == a || p.End == b || p.End == c);
                if (between) Assert.That(ribbons.Within(i), Is.True, $"piece {i} between them lies within the surface");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ATwoWayStubThatOnlyOneWayCanBeDrivenIsImportedOneWay(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(DualEnd, leftHand);
            Assert.That(j.Streets.OneWayStubs, Is.GreaterThanOrEqualTo(1));
            int found = 0;
            for (int s = 0; s < j.Input.Segments.Count; s++)
            {
                if (j.SegmentPiece[s].WayId != OneWayStub) continue;
                found++;
                CrossSection section = j.Input.Segments[s].Section;
                int forward = section.Count(LaneType.Driving, LaneDirection.Forward), backward = section.Count(LaneType.Driving, LaneDirection.Backward);
                Assert.That(forward > 0 && backward > 0, Is.False, $"its lanes all one way ({forward} and {backward})");
                Assert.That(forward + backward, Is.EqualTo(2), "it keeps both lanes");
            }

            Assert.That(found, Is.GreaterThan(0), "the stub is imported");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AtADivergeTheHardShouldersStartAsWideAsTheSingleCarriageways(bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(Chevening, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, CheveningDiverge);
            Assert.That(n, Is.GreaterThanOrEqualTo(0));
            Assert.That(ribbons.Forks[n], Is.Not.Null, "a diverge");
            MotorwayRibbons.ForkPlan fork = ribbons.Forks[n];
            int stretched = 0;
            foreach (int piece in new[] { fork.MainPiece, fork.LinkPiece })
            {
                MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
                bool atStart = ribbons.Pieces[piece].Start == n;
                // Its strips beyond its lanes on the slip road's side, looking out of the node.
                CrossSection seen = atStart ? ribbons.Pieces[piece].Section : ribbons.Pieces[piece].Section.Reversed();
                float2 driving = LaneTaper.DrivingEdges(seen);
                float shoulder = 0f;
                for (int i = 0; i < seen.Lanes.Count; i++)
                {
                    float2 e = seen.LaneEdges(i);
                    if (fork.Side > 0 ? e.x >= driving.y - 1e-3f : e.y <= driving.x + 1e-3f) shoulder += e.y - e.x;
                }

                if (shoulder < 0.2f) continue;
                stretched++;
                Assert.That(r?.Band, Is.Not.Null, $"piece {piece}'s hard shoulder is stretched");
                float first = atStart ? r.Band[0] : r.Band[r.Band.Length - 1];
                Assert.That(first, Is.LessThan(0.05f), $"piece {piece}'s hard shoulder starts at none, as the M25's two lanes have none");
                float last = atStart ? r.Band[r.Band.Length - 1] : r.Band[0];
                Assert.That(last, Is.EqualTo(1f).Within(0.01f), $"piece {piece}'s is its own width further on");
            }

            Assert.That(stretched, Is.GreaterThan(0), "a hard shoulder on the slip road's side");
        }
    }
}
