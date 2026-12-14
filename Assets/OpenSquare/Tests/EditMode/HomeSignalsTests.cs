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
            Assert.AreEqual(292f, HomeSignals.PositionOn(300f), 1e-3f, "clear of the toe");
            Assert.AreEqual(0f, HomeSignals.PositionOn(5f), 1e-3f);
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
