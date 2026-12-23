using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>The audit's drive pass (#1240), without Unity: pair sampling, stuck detection, removal reasons, drive.tsv and the summary lines.</summary>
    public class DriveAuditTests
    {
        static readonly int[] Lanes = { 4, 8, 15, 16, 23, 42 };

        // ---------- pairs ----------

        [Test]
        public void SamplingGivesTheAskedPairsWithDifferentEnds()
        {
            List<DrivePair> pairs = DrivePairs.Sample(Lanes, Lanes, 50, 7u, 9000);
            Assert.That(pairs.Count, Is.EqualTo(50));
            Assert.That(pairs.All(p => p.Origin != p.Destination), Is.True);
            Assert.That(pairs.All(p => Lanes.Contains(p.Origin) && Lanes.Contains(p.Destination)), Is.True);
            Assert.That(pairs.All(p => p.DepartTicks >= 0 && p.DepartTicks < 9000), Is.True);
        }

        [Test]
        public void TheSameSeedGivesTheSamePairsAndAnotherSeedOthers()
        {
            string Key(List<DrivePair> l) => string.Join(",", l.Select(p => p.Origin + ">" + p.Destination + "@" + p.DepartTicks));
            Assert.That(Key(DrivePairs.Sample(Lanes, Lanes, 30, 99u, 900)), Is.EqualTo(Key(DrivePairs.Sample(Lanes, Lanes, 30, 99u, 900))));
            Assert.That(Key(DrivePairs.Sample(Lanes, Lanes, 30, 99u, 900)), Is.Not.EqualTo(Key(DrivePairs.Sample(Lanes, Lanes, 30, 100u, 900))));
        }

        [Test]
        public void NoPairsFromTooFewLanes()
        {
            Assert.That(DrivePairs.Sample(new[] { 5 }, new[] { 5 }, 10, 1u, 100), Is.Empty);
            Assert.That(DrivePairs.Sample(new int[0], Lanes, 10, 1u, 100), Is.Empty);
            Assert.That(DrivePairs.Sample(Lanes, Lanes, 0, 1u, 100), Is.Empty);
        }

        // ---------- pairs from the sampled routes ----------

        static List<DriveRouteSample> Samples()
        {
            var cut = new RouteBreak { Rank = 3 };
            var list = new List<DriveRouteSample>();
            for (int i = 0; i < 20; i++) list.Add(new DriveRouteSample { FromLane = i, ToLane = 100 + i, Found = i % 2 == 0, OsmJoins = true });
            list[1].Break = cut;
            list.Add(new DriveRouteSample { FromLane = 500, ToLane = 501, OsmJoins = false });
            return list;
        }

        [Test]
        public void PairsComeFromTheSampledRoutesThatOsmJoins()
        {
            List<DrivePair> pairs = DrivePairs.FromRoutes(Samples(), 10, 5u, 9000);
            Assert.That(pairs.Count, Is.EqualTo(10));
            Assert.That(pairs.All(p => p.Origin < 20 && p.Destination == p.Origin + 100), Is.True, "only routes OSM joins, with their own lanes");
            Assert.That(pairs.Select(p => p.Origin).Distinct().Count(), Is.EqualTo(10), "no route twice before all are used");
            Assert.That(pairs.All(p => p.DepartTicks >= 0 && p.DepartTicks < 9000), Is.True);
        }

        [Test]
        public void AskingForMoreThanTheSamplesGoesRoundAgain()
        {
            Assert.That(DrivePairs.FromRoutes(Samples(), 45, 5u, 100).Count, Is.EqualTo(45));
        }

        [Test]
        public void TheRoutePairsAreTheSameForTheSameSeedAndKeepTheirBreak()
        {
            string Key(List<DrivePair> l) => string.Join(",", l.Select(p => p.Origin + ">" + p.Destination + "@" + p.DepartTicks + "#" + p.BreakRank));
            Assert.That(Key(DrivePairs.FromRoutes(Samples(), 30, 8u, 900)), Is.EqualTo(Key(DrivePairs.FromRoutes(Samples(), 30, 8u, 900))));
            Assert.That(Key(DrivePairs.FromRoutes(Samples(), 30, 8u, 900)), Is.Not.EqualTo(Key(DrivePairs.FromRoutes(Samples(), 30, 9u, 900))));
            DrivePair broken = DrivePairs.FromRoutes(Samples(), 20, 8u, 900).Single(p => p.Origin == 1);
            Assert.That(broken.BreakRank, Is.EqualTo(3));
            Assert.That(DrivePairs.FromRoutes(Samples(), 20, 8u, 900).Where(p => p.Origin != 1).All(p => p.BreakRank == 0), Is.True);
        }

        [Test]
        public void NoRoutePairsWhenNoSampleIsJoinedByOsm()
        {
            var none = new List<DriveRouteSample> { new DriveRouteSample { FromLane = 1, ToLane = 2, OsmJoins = false } };
            Assert.That(DrivePairs.FromRoutes(none, 5, 1u, 100), Is.Empty);
            Assert.That(DrivePairs.FromRoutes(null, 5, 1u, 100), Is.Empty);
            Assert.That(DrivePairs.FromRoutes(Samples(), 0, 1u, 100), Is.Empty);
        }

        // ---------- stuck ----------

        [Test]
        public void ACarNotMovingForTheThresholdIsStuck()
        {
            var watch = new DriveStuckWatch(120);
            watch.Update(1, 3, 40.0, 0);
            watch.Update(1, 3, 40.2, 60);
            Assert.That(watch.IsStuck(1, 60), Is.False);
            watch.Update(1, 3, 40.3, 130);
            Assert.That(watch.IsStuck(1, 130), Is.True);
            Assert.That(watch.StillFor(1), Is.EqualTo(130).Within(1e-9));
        }

        [Test]
        public void MovingOrChangingStepResetsTheStandstill()
        {
            var watch = new DriveStuckWatch(120);
            watch.Update(1, 3, 40.0, 0);
            watch.Update(1, 3, 40.0, 100);
            watch.Update(1, 3, 45.0, 110); // moved
            Assert.That(watch.IsStuck(1, 200), Is.False);
            Assert.That(watch.StillSince(1, 200), Is.EqualTo(90).Within(1e-9));
            Assert.That(watch.StillFor(1), Is.EqualTo(100).Within(1e-9), "the longest standstill is kept");
            watch.Update(1, 4, 45.0, 300); // a new step is movement
            Assert.That(watch.IsStuck(1, 300), Is.False);
        }

        // ---------- reasons ----------

        [Test]
        public void ReasonsFollowTheCountersRises()
        {
            List<string> r = DriveReasons.Assign(4, 1, 2, 0, 0);
            Assert.That(r, Is.EqualTo(new[] { DriveReasons.Stuck, DriveReasons.Gridlock, DriveReasons.Gridlock, DriveReasons.Unknown }));
            Assert.That(DriveReasons.Assign(1, 3, 3, 3, 3), Has.Count.EqualTo(1), "never more reasons than cars");
            Assert.That(DriveReasons.Assign(0, 1, 0, 0, 0), Is.Empty);
        }

        // ---------- writing ----------

        static DriveCar Arrived(int index, double seconds, double free) => new DriveCar
        {
            Index = index, RouteFound = true, Outcome = DriveOutcome.Arrived, Seconds = seconds, FreeFlowSeconds = free, RouteMetres = 1500,
        };

        [Test]
        public void TheTsvHasOneRowACarWithTheHeadersColumns()
        {
            int columns = DriveTsv.Header.Split('\t').Length;
            var removed = new DriveCar { Index = 2, RouteFound = true, Outcome = DriveOutcome.Removed, Reason = DriveReasons.Gridlock, FreeFlowSeconds = 90, RouteMetres = 2000 };
            var none = new DriveCar { Index = 3, Outcome = DriveOutcome.NoRoute };
            foreach (DriveCar car in new[] { Arrived(1, 120, 100), removed, none })
            {
                Assert.That(DriveTsv.Line(car).Split('\t').Length, Is.EqualTo(columns));
            }

            string[] cells = DriveTsv.Line(Arrived(1, 120, 100)).Split('\t');
            Assert.That(cells[8], Is.EqualTo("arrived"));
            Assert.That(cells[13], Is.EqualTo("1.20"));
            Assert.That(DriveTsv.Line(removed).Split('\t')[9], Is.EqualTo(DriveReasons.Gridlock));
            Assert.That(DriveTsv.Line(none).Split('\t')[7], Is.EqualTo("none"));
            Assert.That(DriveTsv.Line(none).Split('\t')[16], Is.EqualTo("-"));
            Assert.That(DriveTsv.Line(new DriveCar { Index = 4, Outcome = DriveOutcome.NoRoute, BreakRank = 12 }).Split('\t')[16], Is.EqualTo("12"));
        }

        [Test]
        public void ACarLeftOnTheRoadSaysWhereItIs()
        {
            string[] names = DriveTsv.Header.Split('\t');
            var stuck = new DriveCar
            {
                Index = 5, RouteFound = true, Outcome = DriveOutcome.Stuck, OnRoad = true, OnTurn = true,
                LastX = 1442.25f, LastY = 40f, LastZ = -157.4f, LastLane = 31, LastSegment = 383,
            };
            string[] cells = DriveTsv.Line(stuck).Split('\t');
            Assert.That(cells[System.Array.IndexOf(names, "last_z")], Is.EqualTo("-157.4"));
            Assert.That(cells[System.Array.IndexOf(names, "last_on")], Is.EqualTo("turn"));
            Assert.That(cells[System.Array.IndexOf(names, "last_lane")], Is.EqualTo("31"));
            Assert.That(cells[System.Array.IndexOf(names, "last_segment")], Is.EqualTo("383"));
            cells = DriveTsv.Line(Arrived(1, 120, 100)).Split('\t');
            Assert.That(cells[System.Array.IndexOf(names, "last_segment")], Is.EqualTo("-"));
        }

        [Test]
        public void ThePercentileIsBetweenNeighbours()
        {
            var sorted = new List<double> { 1, 2, 3, 4, 5 };
            Assert.That(DriveSummary.Percentile(sorted, 0.5), Is.EqualTo(3));
            Assert.That(DriveSummary.Percentile(sorted, 0.95), Is.EqualTo(4.8).Within(1e-9));
            Assert.That(DriveSummary.Percentile(new List<double>(), 0.5), Is.EqualTo(0));
        }

        [Test]
        public void TheSummaryCountsArrivalsStuckRemovedAndDelays()
        {
            var cars = new List<DriveCar>
            {
                Arrived(1, 100, 100), Arrived(2, 150, 100), Arrived(3, 300, 100),
                new DriveCar { Index = 4, RouteFound = true, Outcome = DriveOutcome.Stuck },
                new DriveCar { Index = 5, RouteFound = true, Outcome = DriveOutcome.Removed, Reason = DriveReasons.Gridlock },
                new DriveCar { Index = 6, Outcome = DriveOutcome.NoRoute },
            };
            string text = string.Join("\n", DriveSummary.Lines(cars, 1800, 120));
            Assert.That(text, Does.Contain("6 cars"));
            Assert.That(text, Does.Contain("arrivals: 50.0 % (3 of 6)"));
            Assert.That(text, Does.Contain("of the cars with a route: 60.0 % (3 of 5)"));
            Assert.That(text, Does.Contain("stuck: 1"));
            Assert.That(text, Does.Contain("removed: 1 (gridlock-removal 1)"));
            Assert.That(text, Does.Contain("no route: 1"));
            Assert.That(text, Does.Contain("median 1.50"));
            Assert.That(text, Does.Contain("95th percentile 2.85"));
        }

        [Test]
        public void TheSummaryOfNoArrivalsSaysSo()
        {
            string text = string.Join("\n", DriveSummary.Lines(new List<DriveCar>(), 60, 120));
            Assert.That(text, Does.Contain("arrivals: 0.0 % (0 of 0)"));
            Assert.That(text, Does.Contain("none arrived"));
        }

        // ---------- the pace: looks, the end, the log ----------

        [Test]
        public void TheCarsAreLookedAtEveryFewTicksUntilTheGameTimeHasRun()
        {
            var pace = new DrivePace(limitTicks: 100, lookTicks: 15, realMinutes: 120, reportMinutes: 5);
            Assert.That(pace.Next(5, 0.1), Is.EqualTo(DriveStep.Wait));
            Assert.That(pace.Next(15, 0.2), Is.EqualTo(DriveStep.Look));
            Assert.That(pace.Next(29, 0.3), Is.EqualTo(DriveStep.Wait), "14 ticks after the last look");
            Assert.That(pace.Next(30, 0.4), Is.EqualTo(DriveStep.Look));
            Assert.That(pace.Next(100, 0.5), Is.EqualTo(DriveStep.End));
            Assert.That(pace.OutOfRealTime, Is.False, "the game time asked has run");
        }

        /// <summary>
        /// The simulation stalled on a 78 km map (the PC was swapping) and no tick ran: the real-time limit, asked only
        /// once enough ticks had run, never ended the pass (#1238).
        /// </summary>
        [Test]
        public void ARealTimeLimitEndsAPassWhoseTicksStandStill()
        {
            var pace = new DrivePace(limitTicks: 108000, lookTicks: 15, realMinutes: 120, reportMinutes: 5);
            Assert.That(pace.Next(40, 1.0), Is.EqualTo(DriveStep.Look));
            for (double real = 2.0; real <= 120.0; real += 1.0)
            {
                Assert.That(pace.Next(40, real), Is.EqualTo(DriveStep.Wait), "no tick since the last look, " + real + " min");
            }

            Assert.That(pace.OutOfRealTime, Is.False);
            Assert.That(pace.Next(40, 120.5), Is.EqualTo(DriveStep.End), "the same tick, past the real time allowed");
            Assert.That(pace.OutOfRealTime, Is.True);
        }

        [Test]
        public void TheGameTimeRunIsNotAStopForRealTime()
        {
            var pace = new DrivePace(limitTicks: 100, lookTicks: 15, realMinutes: 120, reportMinutes: 5);
            Assert.That(pace.Next(100, 121.0), Is.EqualTo(DriveStep.End));
            Assert.That(pace.OutOfRealTime, Is.False, "it ran to the game time asked");
        }

        [Test]
        public void ALineIsDueInTheLogEveryFewMinutesOfRealTimeTicksOrNone()
        {
            var pace = new DrivePace(limitTicks: 108000, lookTicks: 15, realMinutes: 120, reportMinutes: 5);
            var due = new List<double>();
            for (double real = 0.0; real <= 16.0; real += 0.5)
            {
                if (pace.ReportDue(real)) due.Add(real);
            }

            Assert.That(due, Is.EqualTo(new[] { 5.0, 10.0, 15.0 }));
        }
    }
}
