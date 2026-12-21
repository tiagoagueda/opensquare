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

        [TestCase(SlipRoadAtTheLights, false)]
        [TestCase(SlipRoadAtTheLights, true)]
        [TestCase(A20AtTheLights, false)]
        [TestCase(A20AtTheLights, true)]
        public void WhereOneWayRoadsTouchAndPartTheJunctionIsOneSurfaceUnderEveryRoadsEnd(long osmNode, bool leftHand)
        {
            ImportedJunction j = ImportedJunction.Of(Gyratory, leftHand);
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
    }
}
