using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Reversible lanes and roads taken in turns (issue #926): schedules, clearing before a lane
    /// changes way, platoons let through in turn and the wait routes count, which lane a
    /// declaration names, OpenStreetMap's tags and a landmark deck's keys. Unity-free.
    /// </summary>
    public class LaneControlTests
    {
        static readonly LaneWindow Morning = new LaneWindow(6 * 60, 10 * 60);

        // Two lanes each way, drawn left to right: backward, backward, forward, forward.
        static readonly List<(LaneType, LaneDirection)> FourLanes = new List<(LaneType, LaneDirection)>
        {
            (LaneType.Sidewalk, LaneDirection.Both),
            (LaneType.Driving, LaneDirection.Backward),
            (LaneType.Driving, LaneDirection.Backward),
            (LaneType.Driving, LaneDirection.Forward),
            (LaneType.Driving, LaneDirection.Forward),
            (LaneType.Sidewalk, LaneDirection.Both),
        };

        // ------------------------------------------------------------ windows

        [Test]
        public void WindowsContainTheirHoursAndWrapPastMidnight()
        {
            Assert.That(Morning.Contains(6 * 60), Is.True);
            Assert.That(Morning.Contains(10 * 60), Is.False, "the end is not in it");
            Assert.That(Morning.Contains(5 * 60 + 59), Is.False);
            var night = new LaneWindow(22 * 60, 2 * 60);
            Assert.That(night.Contains(23 * 60), Is.True);
            Assert.That(night.Contains(60), Is.True);
            Assert.That(night.Contains(12 * 60), Is.False);
            Assert.That(Morning.Complement.Contains(12 * 60), Is.True);
            Assert.That(default(LaneWindow).Contains(0), Is.False, "an empty window holds nothing");
        }

        [Test]
        public void WindowsReadAndWriteTheirText()
        {
            Assert.That(LaneWindow.TryParse("06:00-10:00", out LaneWindow w), Is.True);
            Assert.That(w, Is.EqualTo(Morning));
            Assert.That(w.ToString(), Is.EqualTo("06:00-10:00"));
            Assert.That(LaneWindow.TryParse("12:00-24:00", out LaneWindow toMidnight), Is.True);
            Assert.That(toMidnight.To, Is.EqualTo(0));
            Assert.That(LaneWindow.TryParse("6-10", out _), Is.False);
            Assert.That(LaneWindow.TryParse("25:00-10:00", out _), Is.False);
            Assert.That(LaneWindow.TryParse("06:60-10:00", out _), Is.False);
        }

        // ------------------------------------------------------------ reversible lanes

        [Test]
        public void AReversibleLaneServesTheOtherWayInItsHours()
        {
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, Morning, 7 * 60), Is.EqualTo(LaneDirection.Backward));
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, Morning, 12 * 60), Is.EqualTo(LaneDirection.Forward));
        }

        [Test]
        public void ALaneClosesAndClearsBeforeItChangesWay()
        {
            const long t0 = 1000;
            // 06:00: the lane should now run backward; vehicles are still on it.
            var s = LaneControlRules.Step(LaneDirection.Forward, Morning, 6 * 60, LaneDirection.Forward, -1, t0, laneEmpty: false);
            Assert.That(s.Barred, Is.True, "closed to both ways while it clears");
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Forward), "still the old way");
            Assert.That(s.ClearingSince, Is.EqualTo(t0));
            Assert.That(s.Switched, Is.False);

            // Empty, but not closed long enough.
            s = LaneControlRules.Step(LaneDirection.Forward, Morning, 6 * 60, s.Applied, s.ClearingSince, t0 + LaneControlRules.MinClearSeconds - 1, laneEmpty: true);
            Assert.That(s.Barred, Is.True);
            Assert.That(s.Switched, Is.False, "waits its minimum closed time");

            // Closed long enough, still not empty.
            s = LaneControlRules.Step(LaneDirection.Forward, Morning, 6 * 60, s.Applied, s.ClearingSince, t0 + 120, laneEmpty: false);
            Assert.That(s.Switched, Is.False, "never changes way with anyone on it");
            Assert.That(s.ClearingSince, Is.EqualTo(t0), "keeps when it began to clear");

            // Empty and closed long enough: it changes way.
            s = LaneControlRules.Step(LaneDirection.Forward, Morning, 6 * 60, s.Applied, s.ClearingSince, t0 + 121, laneEmpty: true);
            Assert.That(s.Switched, Is.True);
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Backward));
            Assert.That(s.ClearingSince, Is.EqualTo(-1));

            // Running the way it should: open, nothing to do.
            s = LaneControlRules.Step(LaneDirection.Forward, Morning, 7 * 60, s.Applied, s.ClearingSince, t0 + 200, laneEmpty: false);
            Assert.That(s.Barred, Is.False);
            Assert.That(s.Switched, Is.False);
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Backward));
        }

        [Test]
        public void ALaneSwitchesBackAfterItsHours()
        {
            var s = LaneControlRules.Step(LaneDirection.Forward, Morning, 10 * 60, LaneDirection.Backward, -1, 5000, laneEmpty: true);
            Assert.That(s.Barred, Is.True, "clears first, even empty");
            s = LaneControlRules.Step(LaneDirection.Forward, Morning, 10 * 60, s.Applied, s.ClearingSince, 5000 + LaneControlRules.MinClearSeconds, laneEmpty: true);
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Forward));
        }

        [Test]
        public void OnlyGeneralLanesCanBeReversible()
        {
            Assert.That(LaneControlRules.CanReverse(LaneType.Driving, LaneDirection.Forward), Is.True);
            Assert.That(LaneControlRules.CanReverse(LaneType.Bus, LaneDirection.Forward), Is.False);
            Assert.That(LaneControlRules.CanReverse(LaneType.Driving, LaneDirection.Both), Is.False);
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 0, Morning), Is.EqualTo(LaneControlProblem.NotAGeneralLane));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 3, default), Is.EqualTo(LaneControlProblem.NoHours));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 3, Morning), Is.EqualTo(LaneControlProblem.None));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 99, Morning), Is.EqualTo(LaneControlProblem.NotAGeneralLane));
        }

        [Test]
        public void LanesAreCountedFromTheMiddle()
        {
            Assert.That(LaneControlRules.NthFromMiddle(FourLanes, LaneDirection.Forward, 1), Is.EqualTo(3));
            Assert.That(LaneControlRules.NthFromMiddle(FourLanes, LaneDirection.Forward, 2), Is.EqualTo(4));
            Assert.That(LaneControlRules.NthFromMiddle(FourLanes, LaneDirection.Backward, 1), Is.EqualTo(2));
            Assert.That(LaneControlRules.NthFromMiddle(FourLanes, LaneDirection.Backward, 3), Is.EqualTo(-1));

            // Driving on the other side: the same lanes by name.
            var mirrored = new List<(LaneType, LaneDirection)>(FourLanes);
            mirrored.Reverse();
            Assert.That(LaneControlRules.NthFromMiddle(mirrored, LaneDirection.Forward, 1), Is.EqualTo(2), "the forward lane next to the backward ones");
        }

        [Test]
        public void TheBarrierStandsWhereTheTwoWaysMeet()
        {
            var types = new List<LaneType>();
            foreach ((LaneType t, LaneDirection _) in FourLanes) types.Add(t);
            LaneDirection[] drawn = LaneControlRules.AppliedDirections(FourLanes, null);
            Assert.That(LaneControlRules.BarrierBoundaries(types, drawn), Is.EqualTo(new[] { 2 }));

            // The first forward lane runs backward: the barrier moves one lane across.
            LaneDirection[] morning = LaneControlRules.AppliedDirections(FourLanes, new[] { (3, LaneDirection.Backward) });
            Assert.That(morning[3], Is.EqualTo(LaneDirection.Backward));
            Assert.That(LaneControlRules.BarrierBoundaries(types, morning), Is.EqualTo(new[] { 3 }));

            // A sidewalk is never turned round.
            LaneDirection[] ignored = LaneControlRules.AppliedDirections(FourLanes, new[] { (0, LaneDirection.Forward) });
            Assert.That(ignored[0], Is.EqualTo(LaneDirection.Both));
        }

        // ------------------------------------------------------------ roads taken in turns

        [Test]
        public void AlternatingSignalsNeverLetBothWaysIn()
        {
            int clearance = LaneControlRules.ClearanceSeconds(300f, 50f / 3.6f);
            int cycle = LaneControlRules.CycleSeconds(LaneControlRules.GreenSeconds, clearance);
            int along = 0, against = 0;
            for (long second = 0; second < 3L * cycle; second++)
            {
                AlternatingPhase p = LaneControlRules.PhaseAt(second, 17, LaneControlRules.GreenSeconds, clearance);
                bool a = LaneControlRules.Releases(p, true, true);
                bool b = LaneControlRules.Releases(p, false, true);
                Assert.That(a && b, Is.False, $"both ways green at {second}");
                if (a) along++;
                if (b) against++;
            }

            Assert.That(along, Is.EqualTo(3 * LaneControlRules.GreenSeconds));
            Assert.That(against, Is.EqualTo(along), "each way gets the same green");
        }

        [Test]
        public void AGreenWaitsForTheOtherWayToClear()
        {
            Assert.That(LaneControlRules.Releases(AlternatingPhase.Along, true, otherWayClear: false), Is.False);
            Assert.That(LaneControlRules.Releases(AlternatingPhase.Along, true, otherWayClear: true), Is.True);
            Assert.That(LaneControlRules.Releases(AlternatingPhase.ClearingAlong, true, true), Is.False, "all red while it clears");
            Assert.That(LaneControlRules.Releases(AlternatingPhase.ClearingAgainst, false, true), Is.False);
        }

        [Test]
        public void TheClearanceGrowsWithTheRoad()
        {
            int shortRoad = LaneControlRules.ClearanceSeconds(20f, 50f / 3.6f);
            int longRoad = LaneControlRules.ClearanceSeconds(400f, 50f / 3.6f);
            Assert.That(shortRoad, Is.GreaterThanOrEqualTo(LaneControlRules.MinClearanceSeconds));
            Assert.That(longRoad, Is.GreaterThan(shortRoad));
            Assert.That(LaneControlRules.ClearanceSeconds(1e6f, 1f), Is.EqualTo(LaneControlRules.MaxClearanceSeconds));
        }

        [Test]
        public void RoutesCountTheMeanWaitAtTheSignals()
        {
            int clearance = 10;
            int cycle = LaneControlRules.CycleSeconds(LaneControlRules.GreenSeconds, clearance);
            // Arriving at each second of the cycle, the wait until the next green.
            double sum = 0;
            for (int t = 0; t < cycle; t++)
            {
                int wait = 0;
                while (LaneControlRules.PhaseAt(t + wait, 0, LaneControlRules.GreenSeconds, clearance) != AlternatingPhase.Along) wait++;
                sum += wait;
            }

            float expected = LaneControlRules.ExpectedWaitSeconds(LaneControlRules.GreenSeconds, clearance);
            Assert.That(expected, Is.EqualTo(sum / cycle).Within(1.0), "R²/2C is the mean wait");
            Assert.That(expected, Is.GreaterThan(0f));
            Assert.That(LaneControlRules.ExpectedWaitSeconds(LaneControlRules.GreenSeconds, 60), Is.GreaterThan(expected), "a longer road waits longer");
        }

        [Test]
        public void ARoadTakenInTurnsNeedsTrafficBothWays()
        {
            Assert.That(LaneControlRules.CanAlternate(FourLanes), Is.True);
            var oneWay = new List<(LaneType, LaneDirection)> { (LaneType.Driving, LaneDirection.Forward), (LaneType.Driving, LaneDirection.Forward) };
            Assert.That(LaneControlRules.CanAlternate(oneWay), Is.False);
            Assert.That(LaneControlRules.Problem(oneWay, LaneControlKind.Alternating, -1, default), Is.EqualTo(LaneControlProblem.NotBothWays));
        }

        [Test]
        public void NeighbouringRoadsAreStaggered()
        {
            Assert.That(LaneControlRules.OffsetOf(12345, 100), Is.EqualTo(45));
            Assert.That(LaneControlRules.OffsetOf(12345, 0), Is.EqualTo(0));
        }

        // ------------------------------------------------------------ declarations

        [Test]
        public void ReversibleLanesReadAndWriteTheirText()
        {
            Assert.That(LaneControlSpec.TryParseReversible("backward 1 15:00-19:00", out var lane, out _), Is.True);
            Assert.That(lane.Way, Is.EqualTo(LaneDirection.Backward));
            Assert.That(lane.Nth, Is.EqualTo(1));
            Assert.That(lane.OtherWay, Is.EqualTo(new LaneWindow(15 * 60, 19 * 60)));
            Assert.That(LaneControlSpec.FormatReversible(lane), Is.EqualTo("backward 1 15:00-19:00"));
            Assert.That(LaneControlSpec.TryParseReversible("left 1 06:00-10:00", out _, out string why), Is.False);
            Assert.That(why, Does.Contain("forward or backward"));
            Assert.That(LaneControlSpec.TryParseReversible("forward 0 06:00-10:00", out _, out _), Is.False);
            Assert.That(LaneControlSpec.TryParseReversible("forward 1 06:00-06:00", out _, out _), Is.False);
            Assert.That(LaneControlSpec.TryParseGear("barrier", out ReversibleGear gear), Is.True);
            Assert.That(gear, Is.EqualTo(ReversibleGear.Barrier));
            Assert.That(LaneControlSpec.TryParseGear("cones", out _), Is.False);
        }

        [Test]
        public void ADeclarationResolvesToTheRoadsStrips()
        {
            var spec = new LaneControlSpec();
            spec.Reversible.Add((LaneDirection.Forward, 1, Morning));
            spec.Reversible.Add((LaneDirection.Backward, 1, new LaneWindow(15 * 60, 19 * 60)));
            spec.Reversible.Add((LaneDirection.Forward, 5, Morning)); // no such lane
            var found = spec.Resolve(FourLanes);
            Assert.That(found.Count, Is.EqualTo(2));
            Assert.That(found[0], Is.EqualTo((2, new LaneWindow(15 * 60, 19 * 60))));
            Assert.That(found[1], Is.EqualTo((3, Morning)));
        }

        [Test]
        public void AWholeReversibleRoadRunsOneWayThenTheOther()
        {
            var spec = new LaneControlSpec { WholeRoad = true };
            var found = spec.Resolve(FourLanes);
            Assert.That(found.Count, Is.EqualTo(4));
            Assert.That(found.Find(f => f.Strip == 3).OtherWay, Is.EqualTo(LaneControlSpec.AfternoonWindow));
            Assert.That(found.Find(f => f.Strip == 1).OtherWay, Is.EqualTo(LaneControlSpec.MorningWindow));
        }

        // ------------------------------------------------------------ OpenStreetMap

        static Dictionary<string, string> Tags(params string[] kv)
        {
            var tags = new Dictionary<string, string>();
            for (int i = 0; i + 1 < kv.Length; i += 2) tags[kv[i]] = kv[i + 1];
            return tags;
        }

        [Test]
        public void OsmAlternatingIsARoadTakenInTurns()
        {
            LaneControlSpec spec = LaneControlTags.Read(Tags("highway", "unclassified", "oneway", "alternating"));
            Assert.That(spec, Is.Not.Null);
            Assert.That(spec.Alternating, Is.True);
        }

        [Test]
        public void OsmReversibleIsAWholeReversibleRoad()
        {
            Assert.That(LaneControlTags.Read(Tags("highway", "primary", "oneway", "reversible")).WholeRoad, Is.True);
            Assert.That(LaneControlTags.Read(Tags("highway", "primary", "reversible", "yes")).WholeRoad, Is.True);
        }

        [Test]
        public void OsmBothWaysLaneIsReversibleUnlessItTurns()
        {
            LaneControlSpec centre = LaneControlTags.Read(Tags("highway", "primary", "lanes", "5", "lanes:both_ways", "1",
                "lanes:forward:conditional", "3 @ (Mo-Fr 06:00-10:00)"));
            Assert.That(centre.Centre, Is.True);
            Assert.That(centre.CentreOtherWay, Is.EqualTo(new LaneWindow(10 * 60, 6 * 60)), "backward outside the forward hours");

            LaneControlSpec backward = LaneControlTags.Read(Tags("highway", "primary", "lanes:both_ways", "1",
                "lanes:backward:conditional", "3 @ (Mo-Fr 16:00-19:00)"));
            Assert.That(backward.CentreOtherWay, Is.EqualTo(new LaneWindow(16 * 60, 19 * 60)));

            Assert.That(LaneControlTags.Read(Tags("highway", "primary", "lanes:both_ways", "1", "turn:lanes:both_ways", "left")), Is.Null,
                "a shared turning lane stays one");
            Assert.That(LaneControlTags.Read(Tags("highway", "primary", "lanes", "2")), Is.Null);
            Assert.That(LaneControlTags.Read(Tags("highway", "primary", "oneway", "yes")), Is.Null);
        }

        [Test]
        public void OsmCentreLaneIsFoundOnTheImportedRoad()
        {
            var strips = new List<(LaneType, LaneDirection)>
            {
                (LaneType.Driving, LaneDirection.Backward),
                (LaneType.SharedLeftTurn, LaneDirection.Both),
                (LaneType.Driving, LaneDirection.Forward),
            };
            var spec = new LaneControlSpec { Centre = true, CentreOtherWay = new LaneWindow(12 * 60, 0) };
            Assert.That(LaneControlSpec.CentreStrip(strips), Is.EqualTo(1));
            Assert.That(spec.Resolve(strips), Has.Member((1, new LaneWindow(12 * 60, 0))));
        }

        [Test]
        public void ConditionalHoursAreFound()
        {
            Assert.That(LaneControlTags.WindowIn("3 @ (Mo-Fr 07:00-09:30)"), Is.EqualTo(new LaneWindow(7 * 60, 9 * 60 + 30)));
            Assert.That(LaneControlTags.WindowIn("2"), Is.Null);
            Assert.That(LaneControlTags.WindowIn(null), Is.Null);
        }

        // ------------------------------------------------------------ landmark decks

        static Dictionary<string, object> Deck(params (string key, object value)[] extra)
        {
            var t = new Dictionary<string, object>
            {
                ["network"] = "road",
                ["preset"] = "core.motorway",
                ["lanes"] = new List<object> { 2L, 2L },
                ["line"] = new List<object> { new List<object> { 0.0, 10.0, 0.0 }, new List<object> { 0.0, 10.0, 200.0 } },
            };
            foreach ((string key, object value) in extra) t[key] = value;
            return new Dictionary<string, object> { ["deck-middle"] = t };
        }

        [Test]
        public void ADeckDeclaresItsReversibleLanes()
        {
            List<StructureDeck> decks = StructureDeck.ReadAll("test", Deck(
                ("reversible", new List<object> { "forward 1 06:00-10:00", "backward 1 15:00-19:00" }),
                ("reversible_by", "barrier")));
            LaneControlSpec spec = decks[0].LaneControl;
            Assert.That(spec.Reversible.Count, Is.EqualTo(2));
            Assert.That(spec.Gear, Is.EqualTo(ReversibleGear.Barrier));
            Assert.That(spec.Alternating, Is.False);
        }

        [Test]
        public void ADeckCanBeTakenInTurns()
        {
            List<StructureDeck> decks = StructureDeck.ReadAll("test", Deck(("alternating", true)));
            Assert.That(decks[0].LaneControl.Alternating, Is.True);
        }

        [Test]
        public void ADecksLaneControlsAreChecked()
        {
            Assert.Throws<Core.Modding.ModException>(() => StructureDeck.ReadAll("test", Deck(("reversible", new List<object> { "up 1 06:00-10:00" }))));
            Assert.Throws<Core.Modding.ModException>(() => StructureDeck.ReadAll("test", Deck(("reversible_by", "cones"))));
            Assert.Throws<Core.Modding.ModException>(() => StructureDeck.ReadAll("test", Deck(("alternating", "yes"))));
            var rail = Deck(("alternating", true));
            var t = (Dictionary<string, object>)rail["deck-middle"];
            t["network"] = "rail";
            t.Remove("preset");
            t.Remove("lanes");
            var e = Assert.Throws<Core.Modding.ModException>(() => StructureDeck.ReadAll("test", rail));
            Assert.That(e.Message, Does.Contain("for road decks"));
        }
    

        // ------------------------------------------------------------ the player's hours and greens

        [Test]
        public void ALaneWithHoursEachWayIsClosedBetweenThem()
        {
            var drawnWay = new LaneWindow(15 * 60, 19 * 60);
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, drawnWay, Morning, 7 * 60), Is.EqualTo(LaneDirection.Backward));
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, drawnWay, Morning, 16 * 60), Is.EqualTo(LaneDirection.Forward));
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, drawnWay, Morning, 12 * 60), Is.EqualTo(LaneDirection.Both), "closed between");
            Assert.That(LaneControlRules.Serving(LaneDirection.Forward, Morning.Complement, Morning, 12 * 60), Is.EqualTo(LaneDirection.Forward),
                "the rest of the day: as with one window");
        }

        [Test]
        public void AClosedLaneOpensTheOtherWayAtOnceWhenItsHoursCome()
        {
            var drawnWay = new LaneWindow(15 * 60, 19 * 60);
            // 10:00: the morning hours end; the lane closes, keeping its way.
            var s = LaneControlRules.Step(LaneDirection.Forward, drawnWay, Morning, 10 * 60, LaneDirection.Backward, -1, 1000, laneEmpty: false);
            Assert.That(s.Barred, Is.True);
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Backward));
            Assert.That(s.ClearingSince, Is.EqualTo(1000));
            s = LaneControlRules.Step(LaneDirection.Forward, drawnWay, Morning, 12 * 60, s.Applied, s.ClearingSince, 8000, laneEmpty: true);
            Assert.That(s.Barred, Is.True, "still closed at noon");
            Assert.That(s.ClearingSince, Is.EqualTo(1000), "closed since 10:00");

            // 15:00: its drawn way's hours; empty and long closed, so it turns at once.
            s = LaneControlRules.Step(LaneDirection.Forward, drawnWay, Morning, 15 * 60, s.Applied, s.ClearingSince, 18000, laneEmpty: true);
            Assert.That(s.Switched, Is.True);
            Assert.That(s.Applied, Is.EqualTo(LaneDirection.Forward));
        }

        [Test]
        public void HoursEachWayMustNotOverlap()
        {
            Assert.That(LaneControlRules.Overlap(Morning, new LaneWindow(9 * 60, 12 * 60)), Is.True);
            Assert.That(LaneControlRules.Overlap(Morning, new LaneWindow(10 * 60, 12 * 60)), Is.False, "end to end is apart");
            Assert.That(LaneControlRules.Overlap(Morning, new LaneWindow(22 * 60, 7 * 60)), Is.True, "past midnight");
            Assert.That(LaneControlRules.Overlap(Morning, Morning.Complement), Is.False);
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 3, Morning, new LaneWindow(8 * 60, 12 * 60), 40, 40),
                Is.EqualTo(LaneControlProblem.HoursOverlap));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 3, Morning, default, 40, 40), Is.EqualTo(LaneControlProblem.NoHours));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Reversible, 3, Morning, new LaneWindow(15 * 60, 19 * 60), 40, 40),
                Is.EqualTo(LaneControlProblem.None));
        }

        [Test]
        public void GreensAreThePlayersWithinBounds()
        {
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Alternating, -1, default, default, 5, 40), Is.EqualTo(LaneControlProblem.BadGreen));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Alternating, -1, default, default, 60, 500), Is.EqualTo(LaneControlProblem.BadGreen));
            Assert.That(LaneControlRules.Problem(FourLanes, LaneControlKind.Alternating, -1, default, default, 60, 20), Is.EqualTo(LaneControlProblem.None));
            Assert.That(LaneControlRules.GreenOrDefault(0), Is.EqualTo(LaneControlRules.GreenSeconds));
            Assert.That(LaneControlRules.GreenOrDefault(3), Is.EqualTo(LaneControlRules.MinGreenSeconds));
            Assert.That(LaneControlRules.GreenOrDefault(9999), Is.EqualTo(LaneControlRules.MaxGreenSeconds));
        }

        [Test]
        public void EachWayGetsItsOwnGreenAndNeverBothAtOnce()
        {
            const int along = 60, against = 20, clearance = 12;
            int cycle = LaneControlRules.CycleSeconds(along, against, clearance);
            Assert.That(cycle, Is.EqualTo(along + against + 2 * clearance));
            int a = 0, b = 0;
            for (long second = 0; second < 2L * cycle; second++)
            {
                AlternatingPhase p = LaneControlRules.PhaseAt(second, 7, along, against, clearance);
                bool goAlong = LaneControlRules.Releases(p, true, true), goAgainst = LaneControlRules.Releases(p, false, true);
                Assert.That(goAlong && goAgainst, Is.False);
                if (goAlong) a++;
                if (goAgainst) b++;
            }

            Assert.That(a, Is.EqualTo(2 * along));
            Assert.That(b, Is.EqualTo(2 * against));
        }

        [Test]
        public void TheLongerGreenWaitsLess()
        {
            const int along = 60, against = 20, clearance = 10;
            int cycle = LaneControlRules.CycleSeconds(along, against, clearance);
            double sum = 0;
            for (int t = 0; t < cycle; t++)
            {
                int wait = 0;
                while (LaneControlRules.PhaseAt(t + wait, 0, along, against, clearance) != AlternatingPhase.Against) wait++;
                sum += wait;
            }

            float againstWait = LaneControlRules.ExpectedWaitSeconds(against, along, clearance);
            Assert.That(againstWait, Is.EqualTo(sum / cycle).Within(1.0), "R²/2C for the way with the short green");
            Assert.That(LaneControlRules.ExpectedWaitSeconds(along, against, clearance), Is.LessThan(againstWait));
        }

        [Test]
        public void OsmReversibleRoadTakesItsTaggedHours()
        {
            LaneControlSpec tagged = LaneControlTags.Read(Tags("highway", "primary", "oneway", "reversible", "oneway:conditional", "-1 @ (Mo-Fr 13:00-21:00)"));
            Assert.That(tagged.WholeRoadBackward, Is.EqualTo(new LaneWindow(13 * 60, 21 * 60)));
            var found = tagged.Resolve(FourLanes);
            Assert.That(found.Find(f => f.Strip == 3).OtherWay, Is.EqualTo(new LaneWindow(13 * 60, 21 * 60)));
            Assert.That(found.Find(f => f.Strip == 1).OtherWay, Is.EqualTo(new LaneWindow(21 * 60, 13 * 60)));

            LaneControlSpec forward = LaneControlTags.Read(Tags("highway", "primary", "oneway", "reversible", "oneway:conditional", "yes @ (06:00-12:00)"));
            Assert.That(forward.WholeRoadBackward, Is.EqualTo(new LaneWindow(12 * 60, 6 * 60)));

            LaneControlSpec untagged = LaneControlTags.Read(Tags("highway", "primary", "oneway", "reversible"));
            Assert.That(untagged.WholeRoadBackward, Is.Null, "no hours tagged: the default, for the player to change");
            Assert.That(untagged.Resolve(FourLanes).Find(f => f.Strip == 3).OtherWay, Is.EqualTo(LaneControlSpec.AfternoonWindow));
        }
    }
}
