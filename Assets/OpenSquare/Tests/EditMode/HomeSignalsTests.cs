using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>Home signals and the routes set through railway junctions (#1148): where they stand, what they show, which routes are never cleared together.</summary>
    public class HomeSignalsTests
    {
        // Turn 1 and 2 leave lane 10 (the two roads of one switch); turn 3 leaves lane 11 and merges with turn 1; turn 4 crosses turn 2.
        static readonly Dictionary<int, int[]> Conflicts = new Dictionary<int, int[]>
        {
            { 1, new[] { 3 } }, { 2, new[] { 4 } }, { 3, new[] { 1 } }, { 4, new[] { 2 } },
        };

        static IEnumerable<int> ConflictsOf(int turn) => Conflicts[turn];

        [Test]
        public void HomeSignalStandsBeforeTheToeAndOnlyWhereThereIsAJunction()
        {
            Assert.IsTrue(HomeSignals.NeedsHome(2, false, 300f), "points");
            Assert.IsTrue(HomeSignals.NeedsHome(1, true, 300f), "a merge or a crossing");
            Assert.IsFalse(HomeSignals.NeedsHome(1, false, 300f), "a plain joint has no switch to protect");
            Assert.IsFalse(HomeSignals.NeedsHome(2, false, 6f), "too short a lane: the signal before it covers it");
            Assert.AreEqual(297f, HomeSignals.PositionOn(300f), 1e-3f, "clear of the toe");
            Assert.AreEqual(0f, HomeSignals.PositionOn(2f), 1e-3f);
        }

        [Test]
        public void SpeedIndicatorShowsTheDivergingSpeed()
        {
            Assert.AreEqual(0, HomeSignals.SpeedLamps(false, 10f), "straight: no indicator");
            Assert.AreEqual(2, HomeSignals.SpeedLamps(true, 40f / 3.6f), "a 1:9 switch, 40 km/h: two lamps");
            Assert.AreEqual(5, HomeSignals.SpeedLamps(true, 100f / 3.6f), "100 km/h: five lamps");
            Assert.AreEqual(HomeSignals.MaxLamps, HomeSignals.SpeedLamps(true, 220f / 3.6f), "a feather has six at most");
            Assert.AreEqual(1, HomeSignals.SpeedLamps(true, 5f / 3.6f), "always at least one lamp");
        }

        [Test]
        public void AspectIsRedWhenEveryRouteIsHeld()
        {
            Assert.AreEqual(0, HomeSignals.Aspect(true, 2, 2), "route set: cleared");
            Assert.AreEqual(2, HomeSignals.Aspect(false, 2, 2), "every route held: danger");
            Assert.AreEqual(1, HomeSignals.Aspect(false, 1, 2), "one route held: caution");
            Assert.AreEqual(0, HomeSignals.Aspect(false, 0, 2), "nothing held");
        }

        [Test]
        public void ConflictingRoutesAreNeverClearedTogether()
        {
            var claims = new RouteClaims();
            claims.Add(1, holder: 7, fromLane: 10);
            Assert.IsFalse(claims.CanClaim(3, 8, ConflictsOf), "another train's merging route is held");
            Assert.IsTrue(claims.CanClaim(3, 7, ConflictsOf), "a train's own routes never block it");
            Assert.IsTrue(claims.CanClaim(4, 8, ConflictsOf), "a route crossing nothing held is clear");
            Assert.IsTrue(claims.CanClaim(2, 8, ConflictsOf), "the other road of the same switch: the train in front holds the lane, not the route");
            Assert.AreEqual(1, claims.SetFrom(10), "the signal shows the route set");
            Assert.AreEqual(-1, claims.SetFrom(11));
        }

        [Test]
        public void PointsStayLockedUnderTheTrainThatSetThem()
        {
            // Turn 1 and 2 are the two roads of one switch (lane 10).
            System.Func<int, IEnumerable<int>> siblings = t => t == 1 ? new[] { 2 } : t == 2 ? new[] { 1 } : new int[0];
            var claims = new RouteClaims();
            claims.Add(1, 7, 10);
            Assert.IsFalse(claims.CanClaim(2, 8, ConflictsOf, siblings), "another train cannot have the points thrown under the first");
            Assert.IsTrue(claims.CanClaim(1, 8, ConflictsOf, siblings), "the same road of the switch is the same route");
            Assert.IsTrue(claims.CanClaim(2, 7, ConflictsOf, siblings), "the holder itself is never blocked");
            claims.Clear();
            Assert.IsTrue(claims.CanClaim(2, 8, ConflictsOf, siblings), "free once the tail has cleared");
        }

        [Test]
        public void DistantSignalStandsAtBrakingDistance()
        {
            float v = 160f / 3.6f;
            Assert.AreEqual(v * v / 1.8f, HomeSignals.DistantBack(v), 1e-2f, "braking distance at 0.9 m/s2");
            Assert.AreEqual(HomeSignals.MinDistant, HomeSignals.DistantBack(5f), "a slow line: the minimum");
            Assert.AreEqual(HomeSignals.MaxDistant, HomeSignals.DistantBack(120f), "a very fast one: the maximum");
            Assert.IsTrue(HomeSignals.NeedsDistant(false, v, 300f), "the main signal before it stands too near to warn");
            Assert.IsFalse(HomeSignals.NeedsDistant(false, v, 2500f), "a main signal a block back warns in time");
            Assert.IsFalse(HomeSignals.NeedsDistant(true, v, 10f), "moving blocks have none");
            Assert.AreEqual(0, HomeSignals.DistantAspect(0));
            Assert.AreEqual(1, HomeSignals.DistantAspect(2), "a red home: the distant warns, it never shows red");
        }

        static DistantSignals.Step S(float length, bool main = false) => new DistantSignals.Step { Length = length, HasMainSignal = main };

        [Test]
        public void DistantSignalStandsOnTheHomeLaneWhenThereIsRoom()
        {
            var approach = new[] { S(800f) };
            DistantSignals.Place p = DistantSignals.Locate(approach, 797f, 500f);
            Assert.IsTrue(p.Found);
            Assert.AreEqual(0, p.Step);
            Assert.AreEqual(297f, p.Along, 1e-3f);
        }

        [Test]
        public void DistantSignalWalksBackPastShortLanes()
        {
            var approach = new[] { S(100f), S(200f), S(400f) };
            DistantSignals.Place p = DistantSignals.Locate(approach, 97f, 500f); // 97 + 200 leaves 203 into the third lane
            Assert.IsTrue(p.Found);
            Assert.AreEqual(2, p.Step);
            Assert.AreEqual(197f, p.Along, 1e-3f);
        }

        [Test]
        public void DistantSignalStopsWhereTheWayBackEnds()
        {
            var approach = new[] { S(100f), S(150f) };
            DistantSignals.Place p = DistantSignals.Locate(approach, 97f, 1000f);
            Assert.IsFalse(p.Found, "the approach is shorter than the braking distance");
            Assert.AreEqual(1, p.Step);
            Assert.AreEqual(0f, p.Along, 1e-3f, "at the start of the last lane");
        }

        [Test]
        public void DistantSignalKeepsClearOfAMainSignalAndSeesItsDistance()
        {
            var approach = new[] { S(300f), S(500f, main: true) };
            Assert.AreEqual(297f + 494f, DistantSignals.MetresToMainSignal(approach, 297f), 1e-3f);
            Assert.IsTrue(float.IsPositiveInfinity(DistantSignals.MetresToMainSignal(new[] { S(300f) }, 297f)));
            DistantSignals.Place p = DistantSignals.Locate(approach, 297f, 791f); // would land on the main signal's post
            Assert.AreEqual(1, p.Step);
            Assert.AreEqual(0f, p.Along, 1e-3f, "moved back clear of the post");
        }

        [Test]
        public void ClaimsAreLetGoOfTogether()
        {
            var claims = new RouteClaims();
            claims.Add(2, 7, 10);
            Assert.IsFalse(claims.CanClaim(4, 8, ConflictsOf));
            claims.Clear();
            Assert.IsTrue(claims.CanClaim(4, 8, ConflictsOf), "the train has passed");
            Assert.AreEqual(-1, claims.SetFrom(10));
        }

        [Test]
        public void MetroTrackHasNoLinesideBlockSignalsOnPlainRuns()
        {
            Assert.IsTrue(double.IsPositiveInfinity(TrackEnds.PlainRunBlock((byte)(RailKind.Metro + 1))), "moving blocks (#205)");
            Assert.AreEqual(2000.0, TrackEnds.PlainRunBlock((byte)(RailKind.Heavy + 1)), "a main line keeps its blocks");
            Assert.AreEqual(1500.0, TrackEnds.PlainRunBlock(0), "unknown kind: a main line's");
            Assert.IsFalse(TrackEnds.SignalDue(true, false, 100000, TrackEnds.PlainRunBlock((byte)(RailKind.Metro + 1))), "never due on plain metro track");
            Assert.IsTrue(TrackEnds.SignalDue(true, true, 0, TrackEnds.PlainRunBlock((byte)(RailKind.Metro + 1))), "after a junction where one is asked for");
        }
    }
}
