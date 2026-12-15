using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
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
        public void FiveTownsWithDistinctIdsSeedsAndLayoutsThatParse()
        {
            Assert.That(ScenarioTowns.All.Count, Is.EqualTo(5));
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
    }
}
