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
    /// <item>At the M20's junction 9 at Ashford two one-way roads touch at one node and part again (the slip road and the A20
    /// at the lights): the plate's fan cut each pair of roads leaving side by side far back, and their ends stood as offset slabs.
    /// Such a node is one surface, as the nodes of a crossroads are (<see cref="MotorwayRibbons.TouchDegrees"/>).</item>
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

        /// <summary>Where the two trunk carriageways of the loop meet over a 2 m piece, two in and two out, about 50 degrees apart.</summary>
        const long Knot = 26761087;

        /// <summary>Where the A28's carriageways end on the two-way bridge road at the lights: its two nodes and the two-way road's.</summary>
        const long DualEndsIn = 6769171022, DualEndsOut = 26693767, BridgeRoad = 6383670869;

        /// <summary>The two-way stub of the bridge road between the dual carriageway's ends, which only one way can be driven.</summary>
        const long OneWayStub = 681652034;

        /// <summary>Where the slip road to the M26 leaves the M25's two lanes, which have no hard shoulder.</summary>
        const long CheveningDiverge = 273690;

        /// <summary>Where the slip road (four lanes) and the A20 (three) come in and the A20 (two and three) goes on; where the A20's four and three lanes come in and the slip road (two) and the A20 (three) go on.</summary>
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

        static bool Inside(List<NVector2> ring, float2 p, float within)
        {
            for (int i = 0; i < ring.Count; i++)
            {
                NVector2 a = ring[i], b = ring[(i + 1) % ring.Count];
                float2 ab = new float2(b.X - a.X, b.Y - a.Y), ap = new float2(p.x - a.X, p.y - a.Y);
                // Counter-clockwise: the inside is to the left of every edge.
                if ((ab.x * ap.y - ab.y * ap.x) / math.max(1e-4f, math.length(ab)) < -within) return false;
            }

            return true;
        }

        [TestCase(Gyratory, SlipRoadAtTheLights, false)]
        [TestCase(Gyratory, SlipRoadAtTheLights, true)]
        [TestCase(Gyratory, A20AtTheLights, false)]
        [TestCase(Gyratory, A20AtTheLights, true)]
        [TestCase(LoopKnot, Knot, false)]
        [TestCase(LoopKnot, Knot, true)]
        public void WhereOneWayRoadsTouchAndPartTheJunctionIsOneSurfaceUnderEveryRoadsEnd(string clip, long osmNode, bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(clip, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, osmNode);
            Assert.That(n, Is.GreaterThanOrEqualTo(0), "a node stands at OSM's");
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            Assert.That(arms, Has.Count.EqualTo(4), "two roads in, two out");
            Assert.That(ribbons.Open[n], Is.False);
            Assert.That(ribbons.Crossroads[n], Is.EqualTo(n), "a crossroads of its own");

            List<NVector2> ring = ribbons.CrossroadsOutline(n);
            foreach ((int piece, bool atStart) in arms)
            {
                MotorwayRibbons.Piece p = ribbons.Pieces[piece];
                float trim = atStart ? p.StartTrim : p.EndTrim;
                float t = math.saturate(trim / math.max(0.1f, p.Length));
                float3 at = p.Curve.Position(atStart ? t : 1f - t), right = math.normalizesafe(p.Curve.Right(atStart ? t : 1f - t));
                float2 driving = LaneTaper.DrivingEdges(p.Section);
                foreach (float side in new[] { driving.x, 0f, driving.y })
                {
                    float2 point = at.xz + right.xz * side;
                    Assert.That(Inside(ring, point, 0.6f), Is.True, $"piece {piece}'s end at {side:0.0} m across lies on the surface");
                }
            }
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

        /// <summary>A point's place across a piece's first <paramref name="reach"/> metres from a node: how far along and how far right of its line, the nearest of its points.</summary>
        static bool Across(MotorwayRibbons.Piece p, bool atStart, float2 point, float reach, out float along, out float across)
        {
            along = across = 0f;
            float best = float.MaxValue;
            int count = math.max(2, (int)math.ceil(math.min(reach, p.Length) / 0.5f) + 1);
            for (int k = 0; k < count; k++)
            {
                float s = math.min(reach, p.Length) * k / (count - 1);
                float t = atStart ? s / p.Length : 1f - s / p.Length;
                float2 at = p.Curve.Position(t).xz, right = math.normalizesafe(p.Curve.Right(t).xz);
                float d = math.distancesq(at, point);
                if (d >= best) continue;
                best = d;
                along = s;
                across = math.dot(point - at, right);
            }

            return best < float.MaxValue;
        }

        [TestCase(SlipRoadAtTheLights, false)]
        [TestCase(SlipRoadAtTheLights, true)]
        [TestCase(A20AtTheLights, false)]
        [TestCase(A20AtTheLights, true)]
        public void WhereTwoRoadsLeaveATouchingNodeSideBySideTheLesserIsCutAtTheOthersEdge(long osmNode, bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(Gyratory, leftHand);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            int n = NodeOf(j, osmNode);
            Assert.That(n, Is.GreaterThanOrEqualTo(0));
            List<(int piece, bool atStart)> arms = Arms(ribbons, n);
            List<NVector2> ring = ribbons.CrossroadsOutline(n);
            float close = (float)System.Math.Cos(MotorwayRibbons.TouchDegrees * System.Math.PI / 180.0);
            int pairs = 0;
            for (int a = 0; a < arms.Count; a++)
            {
                for (int b = 0; b < arms.Count; b++)
                {
                    if (a == b) continue;
                    MotorwayRibbons.Piece greater = ribbons.Pieces[arms[a].piece], lesser = ribbons.Pieces[arms[b].piece];
                    float3 ga = arms[a].atStart ? greater.Curve.Direction(0f) : -greater.Curve.Direction(1f);
                    float3 la = arms[b].atStart ? lesser.Curve.Direction(0f) : -lesser.Curve.Direction(1f);
                    if (math.dot(math.normalizesafe(ga.xz), math.normalizesafe(la.xz)) <= close) continue;
                    if (DrivingLanes(greater.Section).Count <= DrivingLanes(lesser.Section).Count) continue;
                    pairs++;
                    MotorwayRibbons.Ribbon r = ribbons.Ribbons[arms[b].piece];
                    float2 band = LaneTaper.DrivingEdges(greater.Section);
                    // The lesser's lane centres over its first 40 m: none outside the surface lies on the greater's lanes uncut.
                    for (float s = 0f; s <= math.min(40f, lesser.Length); s += 1f)
                    {
                        float t = arms[b].atStart ? s / lesser.Length : 1f - s / lesser.Length;
                        float2 at = lesser.Curve.Position(t).xz, right = math.normalizesafe(lesser.Curve.Right(t).xz);
                        foreach (int lane in DrivingLanes(lesser.Section))
                        {
                            float2 e = lesser.Section.LaneEdges(lane);
                            float2 point = at + right * (0.5f * (e.x + e.y));
                            if (Inside(ring, point, 0f) || !Across(greater, arms[a].atStart, point, 60f, out float along, out float across)) continue;
                            if (along < 0.5f || across < band.x + 0.5f || across > band.y - 0.5f) continue;
                            bool cut = false;
                            foreach (MotorwayRibbons.Cut c in r?.Cuts ?? new List<MotorwayRibbons.Cut>()) cut |= c.Beyond(point) < 0f;
                            Assert.That(cut, Is.True, $"piece {arms[b].piece}'s lane {lane} at {s:0} m lies on piece {arms[a].piece}'s lanes, {across:0.0} m across, uncut");
                        }
                    }
                }
            }

            Assert.That(pairs, Is.GreaterThan(0), "two roads leave or come in side by side");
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
