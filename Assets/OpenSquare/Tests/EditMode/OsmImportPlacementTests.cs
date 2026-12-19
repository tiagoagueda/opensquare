using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Imported roads' lanes on the OSM line (issue #1252): a road's line is the middle of its whole width, OSM's the
    /// middle of its driving lanes or where <c>placement</c> says, so the importer moves each line, and each junction,
    /// by the difference (<see cref="ImportPlacement"/>). Free of Unity.
    /// </summary>
    public class OsmImportPlacementTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static OsmStreetProfile Street(params string[] tags) => Street(false, tags);

        static OsmStreetProfile Street(bool leftHand, params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(d, leftHand);
        }

        static OsmStreetNetwork Network(Dictionary<long, Vector2> positions, params (long id, OsmStreetProfile profile, long[] nodes)[] ways) =>
            OsmStreetNetwork.FromWays(ways, positions, Min, Max);

        /// <summary>The one point where pieces of the two ways meet.</summary>
        static Vector2 Meeting(OsmStreetNetwork n, long a, long b)
        {
            var ends = n.Pieces.Where(p => p.WayId == a).SelectMany(p => new[] { p.A, p.D }).ToList();
            return n.Pieces.Where(p => p.WayId == b).SelectMany(p => new[] { p.A, p.D }).First(q => ends.Any(e => Vector2.Distance(e, q) < 1e-3f));
        }

        // ---------------------------------------------------------------- the offset of each placement

        [Test]
        public void AMotorwaysDrivingLanesAreOnTheLineNotItsShoulders()
        {
            // Two 3.75 m lanes between a 1 m shoulder by the central reserve and a 3 m hard shoulder: 11.5 m, its middle
            // 1 m right of the lanes' middle. OSM's line is the lanes' middle, so the road is laid 1 m to the right of it.
            OsmStreetProfile motorway = Street("highway", "motorway", "oneway", "yes", "lanes", "2");
            Assert.That(motorway.TotalWidth, Is.EqualTo(11.5f).Within(1e-4f));
            Assert.That(motorway.PlacementOffset, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ImportPlacement.DrivingMiddle(motorway.Lanes), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void LeftHandTrafficMirrorsIt()
        {
            OsmStreetProfile motorway = Street(true, "highway", "motorway", "oneway", "yes", "lanes", "2");
            Assert.That(motorway.PlacementOffset, Is.EqualTo(-1f).Within(1e-4f), "the hard shoulder is on the left: the road is laid to the left");
        }

        [Test]
        public void ASymmetricStreetIsLaidOnItsLine()
        {
            Assert.That(Street("highway", "residential").PlacementOffset, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(Street("highway", "pedestrian").PlacementOffset, Is.EqualTo(0f).Within(1e-4f), "no driving lanes");
        }

        [TestCase("left_of:1", 4.75f)]
        [TestCase("middle_of:1", 2.875f)]
        [TestCase("right_of:1", 1f)]
        [TestCase("middle_of:2", -0.875f)]
        [TestCase("right_of:2", -2.75f)]
        [TestCase("transition", 1f)]
        [TestCase("middle_of:9", 1f)]
        [TestCase("nonsense", 1f)]
        public void EachPlacementMovesTheRoadToItsLine(string placement, float offset)
        {
            // The same motorway: 1 m shoulder, lanes at 1 to 4.75 and 4.75 to 8.5 m, its middle at 5.75 m. Transition,
            // a lane it does not have, and a value OSM does not define keep the driving lanes' middle.
            Assert.That(Street("highway", "motorway", "oneway", "yes", "lanes", "2", "placement", placement).PlacementOffset,
                Is.EqualTo(offset).Within(1e-4f));
        }

        // ---------------------------------------------------------------- junctions

        static ImportPlacement.Arm Arm(float degrees, float wants, bool oneWay = true, bool link = false, bool road = true)
        {
            double a = degrees * Math.PI / 180.0;
            var away = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
            return new ImportPlacement.Arm { Away = away, Wants = new Vector2(0f, -wants), OneWay = oneWay, Link = link, Road = road };
        }

        [Test]
        public void AJunctionOfTwoMovesByTheMeanAndADeadEndStays()
        {
            Vector2 two = ImportPlacement.JunctionShift(new[] { Arm(180f, 1f), Arm(0f, 3f) });
            Assert.That(two.Y, Is.EqualTo(-2f).Within(1e-5f));
            Assert.That(ImportPlacement.JunctionShift(new[] { Arm(0f, 1f) }), Is.EqualTo(Vector2.Zero), "a dead end, or a road cut at the map's edge");
            Assert.That(ImportPlacement.JunctionShift(new[] { Arm(180f, 1f), Arm(0f, 1f), Arm(90f, 0f, road: false) }), Is.EqualTo(Vector2.Zero),
                "a railway holds the junction where OSM puts it");
        }

        [Test]
        public void ASplitMovesAsItsSingleCarriagewayWants()
        {
            // One carriageway coming in from the west splits in two leaving to the east: the junction moves as the one
            // coming in wants, so it runs on straight, whatever the two wants.
            int? stem = ImportPlacement.Stem(new[] { Arm(180f, 1f), Arm(5f, 3f), Arm(-20f, 0.75f, link: true) });
            Assert.That(stem, Is.EqualTo(0));
            Vector2 shift = ImportPlacement.JunctionShift(new[] { Arm(180f, 1f), Arm(5f, 3f), Arm(-20f, 0.75f, link: true) });
            Assert.That(shift.Y, Is.EqualTo(-1f).Within(1e-5f));
            Assert.That(ImportPlacement.Stem(new[] { Arm(180f, 1f, oneWay: false), Arm(5f, 3f), Arm(-20f, 1f) }), Is.Null, "two-way: not a split");
        }

        [Test]
        public void ACrossroadsMovesAsItsStraightestRoadsWantLinksLast()
        {
            // A road straight through and a slip road, both straight on: the road, not the slip road.
            Vector2 shift = ImportPlacement.JunctionShift(new[]
            {
                Arm(180f, 1f, false), Arm(0f, 1f, false), Arm(178f, 3f, false, link: true), Arm(90f, 0f, false),
            });
            Assert.That(shift.Y, Is.EqualTo(-1f).Within(1e-5f));
            Assert.That(ImportPlacement.JunctionShift(new[] { Arm(0f, 1f, false), Arm(120f, 1f, false), Arm(240f, 1f, false) }),
                Is.EqualTo(Vector2.Zero), "no pair runs on: it stays");
        }

        [Test]
        public void ALineEasesFromItsJunctionToItsOffsetWithoutAStep()
        {
            var line = new[] { new Vector2(0f, 0f), new Vector2(300f, 0f) };
            Vector2[] laid = ImportPlacement.Lay(line, 1f, new Vector2(0f, -2f), Vector2.Zero);
            Assert.That(laid[0], Is.EqualTo(new Vector2(0f, -2f)), "the start moves with its junction");
            Assert.That(laid[laid.Length - 1], Is.EqualTo(new Vector2(300f, 0f)), "the end stays with its");
            Assert.That(laid.Length, Is.EqualTo(4), "a point where each easing ends");
            Assert.That(laid[1].X, Is.EqualTo(ImportPlacement.Ramp).Within(1e-3f));
            Assert.That(laid[1].Y, Is.EqualTo(-1f).Within(1e-3f), "1 m to the right of an eastward line");
            Assert.That(laid[2].Y, Is.EqualTo(-1f).Within(1e-3f));
            Assert.That(ImportPlacement.Lay(line, 0.01f, Vector2.Zero, Vector2.Zero), Is.SameAs(line), "nothing to move");
        }

        // ---------------------------------------------------------------- the network

        [Test]
        public void AMotorwayIsLaidWithItsLanesOnTheLineAndItsJunctionsMoved()
        {
            // An eastward motorway in two ways, lanes 2 then 3, meeting at the origin: the junction moves 1 m south (to
            // the right), so both run on straight; their far ends, which nothing else meets, stay.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(300f, 0f),
            };
            OsmStreetNetwork n = Network(positions,
                (10L, Street("highway", "motorway", "oneway", "yes", "lanes", "2"), new long[] { 1, 2 }),
                (11L, Street("highway", "motorway", "oneway", "yes", "lanes", "3"), new long[] { 2, 3 }));
            Vector2 junction = Meeting(n, 10, 11);
            Assert.That(junction.X, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(junction.Y, Is.EqualTo(-1f).Within(1e-3f));
            Assert.That(n.JunctionsPlaced, Is.EqualTo(1));
            Assert.That(n.Pieces.Any(p => p.A == positions[1]) && n.Pieces.Any(p => p.D == positions[3]), Is.True, "the dead ends stay");
            Assert.That(n.Pieces.Where(p => p.WayId == 10).Select(p => p.D.Y).Max(), Is.LessThan(-0.99f), "laid 1 m right, past its first 40 m");
        }

        [Test]
        public void PiecesOfOneRoadThatChangePlacementJoinWithoutAStep()
        {
            // The first way's line runs along its lanes' left edge (placement=left_of:1, 4.75 m to the right), the next
            // along their middle (1 m): they meet half way, 2.875 m to the right, and ease to their own offsets.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(300f, 0f),
            };
            OsmStreetNetwork n = Network(positions,
                (10L, Street("highway", "motorway", "oneway", "yes", "lanes", "2", "placement", "left_of:1"), new long[] { 1, 2 }),
                (11L, Street("highway", "motorway", "oneway", "yes", "lanes", "2"), new long[] { 2, 3 }));
            Vector2 junction = Meeting(n, 10, 11);
            Assert.That(junction.Y, Is.EqualTo(-2.875f).Within(1e-3f));
            List<Vector2> first = n.Pieces.Where(p => p.WayId == 10).SelectMany(p => p.Points).ToList();
            List<Vector2> next = n.Pieces.Where(p => p.WayId == 11).SelectMany(p => p.Points).ToList();
            Assert.That(first.Any(q => Math.Abs(q.X + ImportPlacement.Ramp) < 0.01f && Math.Abs(q.Y + 4.75f) < 0.01f), Is.True,
                "the first at its own offset where its easing from the junction starts");
            Assert.That(next.Any(q => Math.Abs(q.X - ImportPlacement.Ramp) < 0.01f && Math.Abs(q.Y + 1f) < 0.01f), Is.True,
                "the next at its own where its easing ends");
        }

        [Test]
        public void ADivergeRunsOnStraightAndItsSlipRoadLeavesFromIt()
        {
            // Three lanes split into two and a one-lane slip road on the right, with no placement: the junction moves as
            // the three-lane carriageway wants, 1 m to its right, so its lanes run on straight into the two-lane one.
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(300f, 0f), [4] = new Vector2(250f, -80f),
            };
            OsmStreetProfile three = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetNetwork n = Network(positions,
                (10L, three, new long[] { 1, 2 }),
                (11L, Street("highway", "motorway", "oneway", "yes", "lanes", "2"), new long[] { 2, 3 }),
                (12L, Street("highway", "motorway_link", "oneway", "yes"), new long[] { 2, 4 }));
            Vector2 junction = Meeting(n, 10, 12);
            Assert.That(Meeting(n, 11, 12), Is.EqualTo(junction), "all three meet at one junction");
            Assert.That(junction.Y, Is.EqualTo(-three.PlacementOffset).Within(1e-3f));

            // Tagged on the carriageway after it, the junction still follows the one before (placement=left_of:1 there).
            n = Network(positions,
                (10L, three, new long[] { 1, 2 }),
                (11L, Street("highway", "motorway", "oneway", "yes", "lanes", "2", "placement", "left_of:1"), new long[] { 2, 3 }),
                (12L, Street("highway", "motorway_link", "oneway", "yes"), new long[] { 2, 4 }));
            Assert.That(Meeting(n, 10, 12).Y, Is.EqualTo(-three.PlacementOffset).Within(1e-3f));
        }

        [Test]
        public void LeftHandTrafficLaysItToTheLeft()
        {
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300f, 0f), [2] = new Vector2(0f, 0f), [3] = new Vector2(300f, 0f),
            };
            OsmStreetProfile motorway = Street(true, "highway", "motorway", "oneway", "yes", "lanes", "2");
            OsmStreetNetwork n = Network(positions, (10L, motorway, new long[] { 1, 2 }), (11L, motorway, new long[] { 2, 3 }));
            Assert.That(Meeting(n, 10, 11).Y, Is.EqualTo(1f).Within(1e-3f), "1 m north, to the left of an eastward road");
        }
    }
}
