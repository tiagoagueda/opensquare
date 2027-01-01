using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The shipped scenarios' starting towns, their length on the card and
    /// the bridge lock (#652), Unity-free.
    /// </summary>
    public class ScenarioTownsTests
    {
        [Test]
        public void SixTownsWithDistinctIdsSeedsAndLayoutsThatParse()
        {
            Assert.That(ScenarioTowns.All.Count, Is.EqualTo(6));
            var ids = new HashSet<string>();
            var seeds = new HashSet<uint>();
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                Assert.That(ids.Add(plan.Id), Is.True, plan.Id);
                Assert.That(seeds.Add(plan.Seed), Is.True, plan.Id);
                ProceduralSettings s = ProceduralSettings.Default(plan.Seed);
                Assert.That(MapLayoutSpec.TryParse(plan.LayoutParts, 0, ref s, out string error), Is.True, plan.Id + ": " + error);
                Assert.That(plan.Residents, Is.GreaterThan(0), plan.Id);
                Assert.That(plan.Columns * plan.Rows, Is.GreaterThan(0), plan.Id);
                Assert.That(plan.RulesetId, Does.Contain("/"), plan.Id);
                Assert.That(plan.MapPath, Is.EqualTo("maps/" + plan.Id));
                Assert.That(plan.CityPath, Is.EqualTo("cities/" + plan.Id + ".ossave"));
                Assert.That(plan.PicturePath, Is.EqualTo("pictures/" + plan.Id + ".png"));
                Assert.That(ScenarioTowns.Find(plan.Id), Is.SameAs(plan));
            }

            Assert.That(ScenarioTowns.Find("nowhere"), Is.Null);
        }

        [Test]
        public void TheSavedTownLeavesOutTheBuildersFolderAndKeepsTheRest()
        {
            byte[] chunk = Chunk("Congested town", @"C:\somewhere\maps\congested-town", "{\"a\":1}", 0x1234_5678_9abc_def0UL, new byte[] { 1, 2, 3 });
            byte[] cleaned = ScenarioTowns.WithoutFolder(chunk);
            Assert.That(cleaned, Is.EqualTo(Chunk("Congested town", null, "{\"a\":1}", 0x1234_5678_9abc_def0UL, new byte[] { 1, 2, 3 })));
            Assert.That(ScenarioTowns.WithoutFolder(cleaned), Is.EqualTo(cleaned), "a chunk without a folder stays as it is");

            byte[] noMap = { 0 };
            Assert.That(ScenarioTowns.WithoutFolder(noMap), Is.EqualTo(noMap));
        }

        static byte[] Chunk(string name, string folder, string description, ulong fingerprint, byte[] rest)
        {
            using var output = new MemoryStream();
            using (var w = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(true);
                w.Write(name);
                w.Write(folder != null);
                if (folder != null) w.Write(folder);
                w.Write(description);
                w.Write(fingerprint);
                w.Write(rest);
            }

            return output.ToArray();
        }

        [Test]
        public void TheCardsLengthComesFromThePaceAndTheLatestDeadline()
        {
            long start = GameCalendar.ToMilliseconds(2026, 1, 1);
            long end = GameCalendar.ToMilliseconds(2030, 1, 1);
            double? hours = ScenarioLength.HoursAtCardSpeed(start, end, CalendarPace.QuarterPerHour);
            Assert.That(hours, Is.EqualTo(1461.0 / (90 * 4)).Within(1e-9));
            Assert.That(ScenarioLength.Rounded(hours), Is.EqualTo(4.0));
            Assert.That(ScenarioLength.HoursAtCardSpeed(start, null, CalendarPace.QuarterPerHour), Is.Null);
            Assert.That(ScenarioLength.HoursAtCardSpeed(null, end, CalendarPace.QuarterPerHour), Is.Null);
            Assert.That(ScenarioLength.HoursAtCardSpeed(end, start, CalendarPace.QuarterPerHour), Is.Null);
            Assert.That(ScenarioLength.HoursAtCardSpeed(start, end, null), Is.EqualTo(ScenarioLength.HoursAtCardSpeed(start, end, CalendarPace.MonthPerHour)));
        }

        [Test]
        public void ShortScenariosRoundToHalfAnHourAtLeast()
        {
            Assert.That(ScenarioLength.Rounded(0.1), Is.EqualTo(0.5));
            Assert.That(ScenarioLength.Rounded(0.8), Is.EqualTo(1.0));
            Assert.That(ScenarioLength.Rounded(2.6), Is.EqualTo(3.0));
            Assert.That(ScenarioLength.Rounded(0), Is.Null);
            Assert.That(ScenarioLength.Rounded(null), Is.Null);
        }

        [Test]
        public void EveryTownZonesRoomForMoreThanItsPlan()
        {
            // The builder stops putting buildings up at the plan, so the zoned town must hold more than that.
            // The measured towns of 16 December 2026, every plot built, against the estimate: it stays below them.
            Assert.That(ScenarioTowns.BlockResidents("core.rules/default", TownBlock.Dense) * 1.1 * 26, Is.LessThan(3467), "Mill town's dense blocks");
            Assert.That(ScenarioTowns.BlockResidents("core.rules-france/france", TownBlock.Dense) * 27 +
                        ScenarioTowns.BlockResidents("core.rules-france/france", TownBlock.Houses) * 7, Is.LessThan(1950), "After the flood");
            Assert.That(ScenarioTowns.BlockResidents("core.rules-portugal/portugal", TownBlock.Dense) * 11 +
                        ScenarioTowns.BlockResidents("core.rules-portugal/portugal", TownBlock.Houses) * 3, Is.LessThan(555), "The island");
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                double capacity = ScenarioTowns.Capacity(plan);
                Assert.That(capacity, Is.GreaterThanOrEqualTo(plan.Residents * 1.1), $"{plan.Id}: {capacity:0} residents of room for {plan.Residents}");
                Assert.That(ScenarioTowns.FillTarget(plan), Is.GreaterThan(plan.Residents).And.LessThan(plan.Residents * 1.15), plan.Id);
            }
        }

        [Test]
        public void TheFloodsValleyTownHasDenseHomesAgain()
        {
            // The first build zoned no dense block: the inner ring went to services and the centre, the rest to houses (716 residents of 4 000).
            ScenarioTownPlan flood = ScenarioTowns.Find("after-the-flood");
            Assert.That(ScenarioTowns.Count(flood, TownBlock.Dense), Is.GreaterThan(ScenarioTowns.Count(flood, TownBlock.Houses)));
            var old = new ScenarioTownPlan { Id = "old", RulesetId = flood.RulesetId, Columns = 6, Rows = 5, BlockSize = 100f, DenseShare = 0.4 };
            Assert.That(ScenarioTowns.Count(old, TownBlock.Dense), Is.EqualTo(9), "DenseShare is now a share of the home blocks");
            Assert.That(ScenarioTowns.Capacity(old), Is.LessThan(4000 * 0.85), "the old plan could never hold 4 000");
            Assert.That(ScenarioTowns.Capacity(flood), Is.GreaterThan(4000 * 1.1));
        }

        [Test]
        public void BlocksGiveEachServiceOneAndDenseHomesTheMiddle()
        {
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                TownBlock[,] main = ScenarioTowns.Blocks(plan, true);
                Assert.That(main.GetLength(0), Is.EqualTo(plan.Columns), plan.Id);
                Assert.That(main.GetLength(1), Is.EqualTo(plan.Rows), plan.Id);
                Assert.That(ScenarioTowns.Count(plan, TownBlock.Service), Is.EqualTo(plan.ServiceCount), plan.Id + ": one block a service, none spare");
                Assert.That(ScenarioTowns.Count(plan, TownBlock.Centre), Is.EqualTo(plan.SecondColumns > 0 && plan.Twist != TownTwist.ClosedWorks ? 2 : 1), plan.Id);
                Assert.That(main[plan.Columns / 2, plan.Rows / 2], Is.EqualTo(TownBlock.Centre), plan.Id);
                Assert.That(ScenarioTowns.Count(plan, TownBlock.Works), Is.EqualTo(plan.Twist == TownTwist.ClosedWorks ? plan.SecondColumns * plan.SecondRows : 0), plan.Id);

                // No houses block is nearer the middle than a dense one.
                double Ring(int c, int r) => System.Math.Max(System.Math.Abs(c - plan.Columns / 2) / System.Math.Max(1.0, plan.Columns / 2.0),
                    System.Math.Abs(r - plan.Rows / 2) / System.Math.Max(1.0, plan.Rows / 2.0));
                double farthestDense = -1, nearestHouses = double.MaxValue;
                for (int c = 0; c < plan.Columns; c++)
                {
                    for (int r = 0; r < plan.Rows; r++)
                    {
                        if (main[c, r] == TownBlock.Dense) farthestDense = System.Math.Max(farthestDense, Ring(c, r));
                        if (main[c, r] == TownBlock.Houses) nearestHouses = System.Math.Min(nearestHouses, Ring(c, r));
                    }
                }

                Assert.That(farthestDense, Is.LessThanOrEqualTo(nearestHouses), plan.Id);
            }

            ScenarioTownPlan rail = ScenarioTowns.Find("rail-town");
            Assert.That(ScenarioTowns.Count(rail, TownBlock.Dense), Is.Zero, "the rail town is a hamlet of houses");
            Assert.That(ScenarioTowns.Blocks(rail, false).Length, Is.Zero, "and has one grid");
        }

        [Test]
        public void TheBuilderPutsUpBuildingsInBatchesThatCloseOnThePlan()
        {
            Assert.That(ScenarioTowns.NextBatch(6240, 0, 0, 500), Is.EqualTo(ScenarioTowns.FirstBatch), "the first batch, before anyone is counted");
            Assert.That(ScenarioTowns.NextBatch(6240, 0, 0, 10), Is.EqualTo(10), "never more than are left");
            // 24 plots held 1 200: 100 plots would reach 6 240; three quarters of that.
            Assert.That(ScenarioTowns.NextBatch(6240, 1200, 24, 400), Is.EqualTo(76));
            Assert.That(ScenarioTowns.NextBatch(6240, 6000, 120, 400), Is.EqualTo(ScenarioTowns.MinBatch), "a few more near the end");
            Assert.That(ScenarioTowns.NextBatch(6240, 100, 24, 400), Is.EqualTo(ScenarioTowns.MaxBatch), "houses: as many as are allowed at once");
            Assert.That(ScenarioTowns.NextBatch(6240, 6240, 130, 400), Is.Zero, "the plan is reached");
            Assert.That(ScenarioTowns.NextBatch(6240, 3000, 300, 0), Is.Zero, "no plot is left");

            Assert.That(ScenarioTowns.OffPlan(5100, 6000), Is.False);
            Assert.That(ScenarioTowns.OffPlan(5099, 6000), Is.True);
            Assert.That(ScenarioTowns.OffPlan(6900, 6000), Is.False);
            Assert.That(ScenarioTowns.OffPlan(6901, 6000), Is.True);
            Assert.That(ScenarioTowns.OffPlan(2015, 6000), Is.True, "the first congested town");
        }

        [Test]
        public void ATownThatTakesTooLongOrWhoseCalendarStopsFails()
        {
            var watch = new ScenarioTownWatch(100.0, limitMinutes: 10, stallSeconds: 60);
            Assert.That(watch.OverTime(100.0 + 599), Is.False);
            Assert.That(watch.OverTime(100.0 + 601), Is.True);
            Assert.That(watch.Minutes(100.0 + 300), Is.EqualTo(5.0));

            // The calendar moves, then stops: a minute of running time without it moving is a stall.
            Assert.That(watch.Stalled(200, 1000, paused: false), Is.False);
            Assert.That(watch.Stalled(230, 2000, paused: false), Is.False);
            Assert.That(watch.Stalled(280, 2000, paused: false), Is.False);
            Assert.That(watch.Stalled(291, 2000, paused: false), Is.True, "after-the-flood sat on one day for three hours");

            // Paused time does not count; a new run starts the count again.
            watch.Restart();
            Assert.That(watch.Stalled(300, 2000, paused: false), Is.False);
            Assert.That(watch.Stalled(500, 2000, paused: true), Is.False);
            Assert.That(watch.Stalled(550, 2000, paused: false), Is.False);
            Assert.That(watch.Stalled(561, 2000, paused: false), Is.True);

            Assert.That(ScenarioTownWatch.LimitMinutes("45"), Is.EqualTo(45));
            Assert.That(ScenarioTownWatch.LimitMinutes("2.5"), Is.EqualTo(2.5));
            Assert.That(ScenarioTownWatch.LimitMinutes(null), Is.EqualTo(ScenarioTownWatch.DefaultLimitMinutes));
            Assert.That(ScenarioTownWatch.LimitMinutes("0"), Is.EqualTo(ScenarioTownWatch.DefaultLimitMinutes));
            Assert.That(ScenarioTownWatch.LimitMinutes("soon"), Is.EqualTo(ScenarioTownWatch.DefaultLimitMinutes));
        }

        [Test]
        public void FlatOutFramesRunTicksForTheirWholeTime()
        {
            try
            {
                FrameTickBudget.FlatOutSeconds = 0.5;
                Assert.That(FrameTickBudget.MayRunAnother(0, 2.0), Is.True, "at least one tick a frame");
                Assert.That(FrameTickBudget.MayRunAnother(500, 0.4), Is.True, "far past the game's own budget");
                Assert.That(FrameTickBudget.MayRunAnother(1, 0.5), Is.False);
            }
            finally
            {
                FrameTickBudget.FlatOutSeconds = 0;
            }

            Assert.That(FrameTickBudget.FlatOut, Is.False);
            Assert.That(FrameTickBudget.MayRunAnother(FrameTickBudget.GuaranteedTicks, FrameTickBudget.Seconds * 2), Is.False, "the game's own pace again");
        }

        [Test]
        public void TheTownsAreBuiltAtTheScenariosPace()
        {
            Assert.That(ScenarioTowns.Pace, Is.EqualTo(CalendarPace.QuarterPerHour));
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                long build = GameCalendar.ToMilliseconds(plan.BuildYear, plan.BuildMonth, 1, 6);
                long save = GameCalendar.ToMilliseconds(plan.SaveYear, plan.SaveMonth, 1, 6);
                Assert.That(save - build, Is.GreaterThanOrEqualTo(plan.TwistDaysBefore * GameCalendar.MsPerDay), plan.Id + ": the twist comes after the town is built");
                Assert.That(save - build, Is.LessThanOrEqualTo(31 * GameCalendar.MsPerDay), plan.Id + ": a month to settle, no more");
            }
        }

        [Test]
        public void TheFloodedTownBeginsAfterItsElection()
        {
            // France's towns vote in March 2026, on the 8th at the earliest and the 31st at the latest (#1793).
            ScenarioTownPlan flood = ScenarioTowns.Find("after-the-flood");
            Assert.That(GameCalendar.ToMilliseconds(flood.BuildYear, flood.BuildMonth, 1), Is.GreaterThan(GameCalendar.ToMilliseconds(2026, 3, 31)),
                "the builder's own game must not hold it either: it could lose the player the town");
        }

        [Test]
        public void TheRiverVillageHasNoPoliceStation()
        {
            // Its scenario opens the police at 2 500 residents.
            ScenarioTownPlan river = ScenarioTowns.Find("river-town");
            Assert.That(river.Police, Is.False);
            Assert.That(ScenarioTowns.Count(river, TownBlock.Service), Is.EqualTo(2), "a school and a clinic");
        }

        [Test]
        public void ALineIsOverWaterIfAnyPointOfItIs()
        {
            // A strait 10 m wide between x = 50 and x = 60, a line from x = 0 to x = 100.
            bool Strait(double x, double z) => x >= 50 && x <= 60;
            Assert.That(BridgeLock.CrossesWater(t => (100 * t, 0), 100, Strait), Is.True);
            Assert.That(BridgeLock.CrossesWater(t => (40 * t, 0), 40, Strait), Is.False);
            Assert.That(BridgeLock.CrossesWater(t => (60 + 40 * t, 0), 40, Strait), Is.True, "the start is tested");
            Assert.That(BridgeLock.CrossesWater(t => (55, 0), 0, Strait), Is.True, "a line of no length at its start");
            Assert.That(BridgeLock.CrossesWater(null, 100, Strait), Is.False);
            Assert.That(BridgeLock.CrossesWater(t => (100 * t, 0), 100, null), Is.False);
        }

        // A river along z = -560 and a grid of 10 by 9 blocks of 110 m centred on the origin: its south edge is at -495.
        static bool RiverSouth(float x, float z) => z < -560f;

        [Test]
        public void AGridDryWhereItIsStaysPut()
        {
            var grid = new StreetGrid(0f, 0f, 0f, 10, 9, 110f);
            Assert.That(ScenarioTowns.ClearOfWater(new[] { grid }, (x, z) => false, 70f, 1500f), Is.EqualTo(((float, float)?)(0f, 0f)));
        }

        [Test]
        public void AGridThatReachesIntoTheRiverMovesAwayUntilItsMarginIsDry()
        {
            var grid = new StreetGrid(0f, 0f, 0f, 10, 9, 110f);
            var works = new StreetGrid(800f, 0f, 0f, 3, 2, 150f);
            (float dx, float dz)? shift = ScenarioTowns.ClearOfWater(new[] { grid, works }, RiverSouth, 70f, 1500f);
            Assert.That(shift.HasValue, Is.True);
            Assert.That(shift.Value.dz, Is.GreaterThan(0f), "away from the river, to the north");
            Assert.That(System.Math.Abs(shift.Value.dx), Is.LessThan(1f), "straight away from a straight river");
            Assert.That(-495f + shift.Value.dz - 70f, Is.GreaterThanOrEqualTo(-560f - ScenarioTowns.ClearStep), "the margin is dry, within a step");
            Assert.That(shift.Value.dz, Is.LessThan(70f + 70f + ScenarioTowns.ClearStep * 2), "it moves no further than it must");
        }

        [Test]
        public void AGridWithNoDryPlaceWithinReachIsLeftWhereItIs()
        {
            var grid = new StreetGrid(0f, 0f, 0f, 10, 9, 110f);
            Assert.That(ScenarioTowns.ClearOfWater(new[] { grid }, RiverSouth, 70f, 10f), Is.Null, "the first step goes too far");
            Assert.That(ScenarioTowns.ClearOfWater(new[] { grid }, (x, z) => true, 70f, 1500f), Is.Null, "water everywhere");
        }
    }
}
