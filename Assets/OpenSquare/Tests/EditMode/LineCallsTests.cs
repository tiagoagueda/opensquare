using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lines at drawn platforms (#1392, plan P6): the platform picked for a call (A1: free, fits, on the route, kept; the
    /// player's pin wins), the refusals (the train too long, another kind's limits A6, the terminus parking grade A7,
    /// airlocks A17, screen doors laid out for other doors P2), the longest train a line can take and where it is set,
    /// the track beside a platform and where a train's front stops. Plain .NET.
    /// </summary>
    public class LineCallsTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static CallPlatform P(long id, float length, int others = 0, bool onRoute = true, PlatformKind kind = PlatformKind.Commuter) =>
            new CallPlatform { Id = id, Kind = kind, Length = length, OnRoute = onRoute, OtherLines = others };

        static CallNeeds Needs(float train, PlatformKind kind = PlatformKind.Commuter, bool terminus = false) =>
            new CallNeeds { Kind = kind, TrainMetres = train, Terminus = terminus };

        [Test]
        public void PicksAFreePlatformThatFitsOnTheRoute()
        {
            var platforms = new List<CallPlatform> { P(1, 100f, others: 1), P(2, 80f, onRoute: false), P(3, 60f), P(4, 120f) };
            int i = LineCalls.Choose(platforms, Needs(90f), 0, 0, out CallVerdict? why, Rules);
            Assert.AreEqual(3, i, "the free one that fits on the route: 4 (3 is too short, 2 off the route, 1 busy)");
            Assert.IsNull(why);
        }

        [Test]
        public void OfFreePlatformsTheShortestThatFitsThenTheLowestId()
        {
            var platforms = new List<CallPlatform> { P(5, 200f), P(7, 120f), P(6, 120f) };
            Assert.AreEqual(2, LineCalls.Choose(platforms, Needs(100f), 0, 0, out _, Rules), "120 m before 200 m; of equals, id 6");
        }

        [Test]
        public void KeepsTheChosenPlatformWhileItTakesTheTrain()
        {
            var platforms = new List<CallPlatform> { P(1, 100f), P(2, 200f, others: 3) };
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(90f), kept: 2, pinned: 0, out _, Rules), "kept, although busier");
            Assert.AreEqual(0, LineCalls.Choose(platforms, Needs(90f), kept: 9, pinned: 0, out _, Rules), "a kept platform gone: chosen again");
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(150f), kept: 1, pinned: 0, out _, Rules), "the kept one too short now: another");
        }

        [Test]
        public void ThePlayersPinWinsAndSaysWhyItRefuses()
        {
            var platforms = new List<CallPlatform> { P(1, 200f), P(2, 50f) };
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(90f), 0, pinned: 2, out CallVerdict? why, Rules));
            Assert.IsTrue(why.HasValue);
            Assert.AreEqual(LineCallCheck.Length, why.Value.Check);
        }

        [Test]
        public void NoPlatformTakesItTheLongestOnTheRouteSaysWhy()
        {
            var platforms = new List<CallPlatform> { P(1, 300f, onRoute: false), P(2, 60f), P(3, 80f) };
            Assert.AreEqual(-1, LineCalls.Choose(platforms, Needs(100f), 0, 0, out CallVerdict? why, Rules));
            Assert.AreEqual(LineCallCheck.Length, why.Value.Check);
            Assert.AreEqual(80f, why.Value.Judgement.Bound, 1e-3f, "the 80 m platform's refusal");
        }

        static CallPlatform Against(CallPlatform p)
        {
            p.AgainstWay = true;
            return p;
        }

        /// <summary>#1764: which way a platform's track runs decides which is picked, never whether the line opens.</summary>
        [Test]
        public void APlatformAgainstTheWayIsTakenOnlyWhereNoOtherTakesTheLine()
        {
            CallPlatform against = Against(P(1, 100f)), busy = P(2, 200f, others: 3), shorter = P(3, 60f);
            Assert.IsNull(LineCalls.Refusal(against, Needs(90f), Rules), "it takes the line");
            var platforms = new List<CallPlatform> { against, busy, shorter };
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(90f), 0, 0, out CallVerdict? why, Rules), "the one the line's way first, though busier and longer");
            Assert.IsNull(why);

            platforms.RemoveAt(1);
            Assert.AreEqual(0, LineCalls.Choose(platforms, Needs(90f), 0, 0, out why, Rules), "the other is too short: the one against the way");
            Assert.IsNull(why);
            Assert.AreEqual(100f, LineCalls.LongestAt(platforms, Needs(90f), rules: Rules).metres, 1e-3f, "and it counts for the longest train");

            platforms[0] = P(1, 100f, onRoute: false);
            Assert.AreEqual(-1, LineCalls.Choose(platforms, Needs(90f), 0, 0, out why, Rules), "without a track beside it nothing stands there");
            Assert.IsTrue(why.HasValue);
        }

        [Test]
        public void APlatformAgainstTheWayIsKeptOnlyUntilABetterOneIsThere()
        {
            var platforms = new List<CallPlatform> { Against(P(1, 100f)), Against(P(2, 120f)) };
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(90f), kept: 2, pinned: 0, out _, Rules), "kept, of two alike");
            platforms.Add(P(3, 150f, others: 2));
            Assert.AreEqual(2, LineCalls.Choose(platforms, Needs(90f), kept: 2, pinned: 0, out _, Rules), "one the line's way was drawn since");
            Assert.AreEqual(1, LineCalls.Choose(platforms, Needs(90f), kept: 3, pinned: 2, out CallVerdict? why, Rules), "the player's pin wins");
            Assert.IsNull(why);
        }

        [Test]
        public void ATrainWithinTheToleranceFits()
        {
            Assert.IsTrue(LineCalls.Takes(P(1, 100f), Needs(100f + RailStations.ToleranceMetres * 0.5f), Rules));
            Assert.IsFalse(LineCalls.Takes(P(1, 100f), Needs(101f), Rules));
        }

        [Test]
        public void ALineOfAnotherKindIsRefusedWherethePlatformBreaksItsLimits()
        {
            CallPlatform p = P(1, 200f, kind: PlatformKind.Heavy);
            p.AsLineKind = new Judgement(LimitVerdict.Refuse, PlatformPlan.TooTight, 150f, 300f);
            CallVerdict? why = LineCalls.Refusal(p, Needs(100f, PlatformKind.HighSpeed), Rules);
            Assert.AreEqual(LineCallCheck.Kind, why.Value.Check);
            Assert.IsNull(LineCalls.Refusal(p, Needs(100f, PlatformKind.Heavy), Rules), "its own kind: its own limits, judged when drawn");
        }

        [Test]
        public void ALineEndingAtASteepPlatformIsRefusedPassingItIsNot()
        {
            CallPlatform p = P(1, 200f);
            p.Grade = 0.02f; // 20 ‰, past every rail kind's parking grade
            Assert.AreEqual(LineCallCheck.ParkingGrade, LineCalls.Refusal(p, Needs(100f, terminus: true), Rules).Value.Check);
            Assert.IsNull(LineCalls.Refusal(p, Needs(100f), Rules), "calling there on the way is fine");
            p.Grade = 0.001f;
            Assert.IsNull(LineCalls.Refusal(p, Needs(100f, terminus: true), Rules));
        }

        [Test]
        public void AnExemptPlatformWarnsInsteadOfRefusing()
        {
            CallPlatform p = P(1, 80f);
            p.Exempt = true;
            p.Grade = 0.02f;
            List<CallVerdict> verdicts = LineCalls.Judge(p, Needs(100f, terminus: true), Rules);
            Assert.AreEqual(2, verdicts.Count);
            Assert.IsTrue(verdicts.TrueForAll(v => v.Judgement.IsWarning));
        }

        [Test]
        public void AVacuumTubeLineNeedsAirlocks()
        {
            CallPlatform p = P(1, 300f, kind: PlatformKind.VacuumTube);
            CallNeeds needs = Needs(200f, PlatformKind.VacuumTube);
            needs.NeedsAirlocks = true;
            Assert.AreEqual(LineCallCheck.Airlocks, LineCalls.Refusal(p, needs, Rules).Value.Check);
            p.Airlocks = true;
            Assert.IsNull(LineCalls.Refusal(p, needs, Rules));
        }

        [Test]
        public void ScreenDoorsTakeTheFirstLinesDoorsAndRefuseOthers()
        {
            var fourDoors = new TransitVehicleType { LengthMetres = 80f, Cars = 4, Doors = 16 };
            var threeDoors = new TransitVehicleType { LengthMetres = 80f, Cars = 4, Doors = 12 };
            var longer = new TransitVehicleType { LengthMetres = 100f, Cars = 4, Doors = 16 };
            DoorLayout first = DoorLayout.Of(fourDoors);
            Assert.AreEqual(200, first.CarDecimetres);
            Assert.AreEqual(4, first.DoorsPerCar);

            CallPlatform p = P(1, 120f);
            p.ScreenDoors = true;
            CallNeeds needs = Needs(80f);
            needs.Doors = new[] { DoorLayout.Of(threeDoors) };
            Assert.IsNull(LineCalls.Refusal(p, needs, Rules), "no line yet: the first sets the layout");
            p.Doors = first;
            Assert.AreEqual(LineCallCheck.ScreenDoors, LineCalls.Refusal(p, needs, Rules).Value.Check);
            needs.Doors = new[] { DoorLayout.Of(longer) };
            Assert.AreEqual(LineCallCheck.ScreenDoors, LineCalls.Refusal(p, needs, Rules).Value.Check, "25 m cars against 20 m");
            needs.Doors = new[] { first };
            Assert.IsNull(LineCalls.Refusal(p, needs, Rules));
        }

        [Test]
        public void TheLinesAndThePartsJudgeScreenDoorsByOneRule()
        {
            // One DoorLayout for both lanes (#1390, #1392): the parts' check and the line's give the same answer.
            var wide = new TransitVehicleType { LengthMetres = 80f, Cars = 4, Doors = 16, Spec = new VehicleSpec { DoorWidthMm = 1300 } };
            var wider = new TransitVehicleType { LengthMetres = 80f, Cars = 4, Doors = 16, Spec = new VehicleSpec { DoorWidthMm = 1300 + StationPartChecks.ScreenDoorOpeningMarginMm + 200 } };
            DoorLayout first = DoorLayout.Of(wide);
            Assert.AreEqual(1300, first.DoorWidthMm);
            Assert.That(first.IsSet, Is.True);
            Assert.That(DoorLayout.None.IsNone, Is.True);

            CallPlatform p = P(1, 120f);
            p.ScreenDoors = true;
            p.Doors = first;
            CallNeeds needs = Needs(80f);
            needs.Doors = new[] { DoorLayout.Of(wider) };
            Assert.AreEqual(LineCallCheck.ScreenDoors, LineCalls.Refusal(p, needs, Rules).Value.Check, "doors wider than the openings");
            Assert.That(StationPartChecks.JudgeScreenDoors(first, DoorLayout.Of(wider)).IsRefused, Is.True);
            needs.Doors = new[] { DoorLayout.Of(wide) };
            Assert.IsNull(LineCalls.Refusal(p, needs, Rules));
            Assert.That(StationPartChecks.JudgeScreenDoors(first, DoorLayout.Of(wide)).IsOk, Is.True);
        }

        [Test]
        public void TheLongestTrainAndThePlatformThatSetsIt()
        {
            var a = new List<CallPlatform> { P(1, 160f), P(2, 220f) };
            var b = new List<CallPlatform> { P(3, 400f), P(4, 180f, onRoute: false) };
            var c = new List<CallPlatform> { P(5, 120f), P(6, 300f) };
            CallNeeds needs = Needs(100f);
            var calls = new List<(float, long)>
            {
                LineCalls.LongestAt(a, needs, rules: Rules),
                LineCalls.LongestAt(b, needs, rules: Rules),
                LineCalls.LongestAt(c, needs, pinned: 5, rules: Rules),
                (240f, 0L), // a station without drawn platforms: its type's
            };
            LineTrainLimit limit = LineCalls.TrainLimit(calls);
            Assert.AreEqual(120f, limit.Metres, 1e-3f, "the pinned 120 m platform at the third call");
            Assert.AreEqual(2, limit.Call);
            Assert.AreEqual(5L, limit.Platform);
            Assert.IsTrue(limit.Takes(120f));
            Assert.IsFalse(limit.Takes(121f));
            Assert.IsFalse(LineCalls.TrainLimit(new List<(float, long)>()).IsLimited);
        }

        [Test]
        public void TerminiAreTheFirstCallAndTheLastOfALineThereAndBack()
        {
            Assert.IsTrue(LineCalls.IsTerminus(0, 4, LineShape.Loop));
            Assert.IsFalse(LineCalls.IsTerminus(3, 4, LineShape.Loop));
            Assert.IsTrue(LineCalls.IsTerminus(3, 4, LineShape.TwoWay));
            Assert.IsFalse(LineCalls.IsTerminus(1, 4, LineShape.TwoWay));
        }

        [Test]
        public void TheTrackBesideAPlatformIsTheOuterTrackOnItsSide()
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Commuter, 2, Electrification.None, RailRules.Current, 1435));
            Assert.IsTrue(LineCalls.TrackBeside(section, +1, out float right, out LaneDirection rightWay));
            Assert.IsTrue(LineCalls.TrackBeside(section, -1, out float left, out LaneDirection leftWay));
            Assert.Greater(right, 0f);
            Assert.Less(left, 0f);
            Assert.AreEqual(PlatformGeometry.EdgeOffset(section, +1) - PlatformGeometry.TrackToEdge, right, 1e-3f, "the platform edge is 1.7 m from this track's centre");
            Assert.AreNotEqual(rightWay, leftWay, "double track: one way on each");
            Assert.IsFalse(LineCalls.TrackBeside(null, 1, out _, out _));
        }

        [Test]
        public void TrainsRunOnlyTheWayTheirTrackDoes()
        {
            Assert.IsTrue(LineCalls.Runs(LaneDirection.Both, false));
            Assert.IsTrue(LineCalls.Runs(LaneDirection.Forward, true));
            Assert.IsFalse(LineCalls.Runs(LaneDirection.Forward, false));
            Assert.IsTrue(LineCalls.Runs(LaneDirection.Backward, false));
        }

        [Test]
        public void ATrainStopsCentredOnThePlatformNeverPastItsLane()
        {
            Assert.AreEqual(150f, LineCalls.FrontAt(100f, 100f, 400f), 1e-3f);
            Assert.AreEqual(120f, LineCalls.FrontAt(100f, 100f, 120f), 1e-3f);
        }

        [Test]
        public void APlatformLinesStopAtIsNotRemovedAndTheReasonNamesThem()
        {
            Assert.IsNull(LineCalls.RemovalRefusal(new int[0]));
            Assert.IsNull(LineCalls.RemovalRefusal(null));
            Assert.AreEqual("Line 3 stops here: re-route or pin it elsewhere first.", LineCalls.RemovalRefusal(new[] { 3 }));
            Assert.AreEqual("Lines 3 and 7 stop here: re-route or pin them elsewhere first.", LineCalls.RemovalRefusal(new[] { 7, 3, 7 }));
            Assert.AreEqual("3, 5 and 7", LineCalls.NumberList(new[] { 3, 5, 7 }));
            Assert.AreEqual("", LineCalls.NumberList(new int[0]));
        }
    }
}
