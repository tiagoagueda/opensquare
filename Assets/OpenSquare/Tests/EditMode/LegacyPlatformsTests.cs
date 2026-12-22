using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Old stations as drawn platforms (#1396, plan P10; A4, E4, X18): the sections an old station lays join into legacy
    /// platforms, the underground box has its two sides, an imported station's platform is its line's train length, and the
    /// convert action is hidden until a preset stands for the type. Plain .NET.
    /// </summary>
    public class LegacyPlatformsTests
    {
        static float Length(long id) => 1000f;

        [Test]
        public void SectionsOfAnUnbrokenStretchJoinIntoOnePlatformReachingHalfASectionBeyondThem()
        {
            var sections = new List<LegacySection>();
            for (int i = 0; i < 6; i++) sections.Add(new LegacySection(7, 300f + i * 20f, 1));
            List<LegacyRun> runs = LegacyPlatforms.Runs(sections, Length);
            Assert.That(runs.Count, Is.EqualTo(1));
            Assert.That(runs[0].From, Is.EqualTo(290f).Within(1e-3));
            Assert.That(runs[0].To, Is.EqualTo(410f).Within(1e-3));
            Assert.That(runs[0].Length, Is.EqualTo(120f).Within(1e-3), "six sections of 20 m: 100 m between the first and last middles plus a section");
        }

        [Test]
        public void ASectionWithNoTrackBesideItBreaksThePlatformInTwo()
        {
            var sections = new List<LegacySection>
            {
                new LegacySection(1, 100f, -1), new LegacySection(1, 120f, -1),
                new LegacySection(1, 180f, -1), new LegacySection(1, 200f, -1),
            };
            List<LegacyRun> runs = LegacyPlatforms.Runs(sections, Length);
            Assert.That(runs.Count, Is.EqualTo(2), "a gap of 60 m between the middles is three sections");
            Assert.That(runs[0].To, Is.EqualTo(130f).Within(1e-3));
            Assert.That(runs[1].From, Is.EqualTo(170f).Within(1e-3));
        }

        [Test]
        public void EachTrackAndSideHasItsOwnPlatformAndTheOrderDoesNotMatter()
        {
            var sections = new List<LegacySection>
            {
                new LegacySection(2, 50f, 1), new LegacySection(1, 50f, -1), new LegacySection(1, 50f, 1), new LegacySection(1, 30f, 1),
            };
            List<LegacyRun> runs = LegacyPlatforms.Runs(sections, Length);
            Assert.That(runs.Count, Is.EqualTo(3));
            Assert.That(runs[0].Track, Is.EqualTo(1));
            Assert.That(runs[0].Side, Is.EqualTo(-1));
            Assert.That(runs[1].Side, Is.EqualTo(1));
            Assert.That(runs[1].From, Is.EqualTo(20f).Within(1e-3), "sections at 30 and 50 on one side");
            Assert.That(runs[2].Track, Is.EqualTo(2));
        }

        [Test]
        public void APlatformIsKeptWithinItsTrack()
        {
            var sections = new List<LegacySection> { new LegacySection(1, 4f, 1), new LegacySection(1, 24f, 1), new LegacySection(1, 44f, 1) };
            List<LegacyRun> runs = LegacyPlatforms.Runs(sections, id => 50f);
            Assert.That(runs[0].From, Is.EqualTo(0f));
            Assert.That(runs[0].To, Is.EqualTo(50f));
        }

        [Test]
        public void ASectionLeftOverAtAnEdgeSmallerThanAHalfMetreIsDropped()
        {
            Assert.That(LegacyPlatforms.Runs(new[] { new LegacySection(1, 0f, 1) }, id => 10.2f).Count, Is.EqualTo(1));
            Assert.That(LegacyPlatforms.Runs(new[] { new LegacySection(1, 0f, 1) }, id => 0.2f), Is.Empty);
        }

        [Test]
        public void SectionMiddlesLieAlongTheFrontOfTheBuildingWhateverItsYaw()
        {
            double near = LegacyPlatforms.Near(10.0);
            Assert.That(near, Is.EqualTo(5.0 + TransportFacilityType.PlatformGap + TransportFacilityType.PlatformWidth / 2).Within(1e-9));
            // Yaw 0: the front faces +z, the sections run along +x.
            (double x, double z) = LegacyPlatforms.SectionMiddle(100.0, 50.0, 0.0, 10.0, 0, 2);
            Assert.That(x, Is.EqualTo(100.0 - 10.0).Within(1e-9));
            Assert.That(z, Is.EqualTo(50.0 + near).Within(1e-9));
            // A quarter turn: the front faces +x, the sections run along -z.
            (x, z) = LegacyPlatforms.SectionMiddle(100.0, 50.0, System.Math.PI / 2, 10.0, 0, 2);
            Assert.That(x, Is.EqualTo(100.0 + near).Within(1e-9));
            Assert.That(z, Is.EqualTo(50.0 + 10.0).Within(1e-9));
        }

        [Test]
        public void AnUndergroundStationHasTwoPlatformsOneEachSideCentredOnTheBox()
        {
            List<LegacyRun> runs = LegacyPlatforms.UndergroundRuns(5, 400f, 1000f, 120f);
            Assert.That(runs.Count, Is.EqualTo(2));
            Assert.That(runs[0].Side, Is.EqualTo(-1));
            Assert.That(runs[1].Side, Is.EqualTo(1));
            foreach (LegacyRun r in runs)
            {
                Assert.That(r.From, Is.EqualTo(340f).Within(1e-3));
                Assert.That(r.To, Is.EqualTo(460f).Within(1e-3));
            }

            Assert.That(LegacyPlatforms.UndergroundRuns(5, 30f, 1000f, 120f)[0].From, Is.EqualTo(0f), "the track's start cuts it short");
            Assert.That(LegacyPlatforms.UndergroundRuns(5, 1500f, 1000f, 120f), Is.Empty, "beyond the track's end there is none");
        }

        [Test]
        public void AnImportedStationsPlatformIsItsLinesTrainLengthNeverLongerThanItsType()
        {
            Assert.That(LegacyPlatforms.ImportedMetres(100f, 160f), Is.EqualTo(100f));
            Assert.That(LegacyPlatforms.ImportedMetres(200f, 160f), Is.EqualTo(160f));
            Assert.That(LegacyPlatforms.ImportedMetres(0f, 160f), Is.EqualTo(20f), "no known train: one section");
            LegacyRun run = LegacyPlatforms.Trimmed(new LegacyRun(1, 100f, 260f, 1), 100f);
            Assert.That(run.From, Is.EqualTo(130f).Within(1e-3));
            Assert.That(run.To, Is.EqualTo(230f).Within(1e-3));
            Assert.That(LegacyPlatforms.Trimmed(run, 150f).Length, Is.EqualTo(100f), "never lengthened");
        }

        [Test]
        public void ConvertToPresetIsHiddenUntilAPresetStandsForTheType()
        {
            Assert.That(LegacyConversions.Available("rail.station"), Is.False);
            Assert.That(LegacyConversions.PresetFor("rail.station"), Is.Null);
            try
            {
                LegacyConversions.Register("rail.station", "preset.ordinary");
                Assert.That(LegacyConversions.Available("rail.station"), Is.True);
                Assert.That(LegacyConversions.PresetFor("rail.station"), Is.EqualTo("preset.ordinary"));
            }
            finally
            {
                LegacyConversions.Register("rail.station", null);
            }

            Assert.That(LegacyConversions.Available("rail.station"), Is.False);
        }

        [Test]
        public void AnOldStairHeadIsAStreetEntranceBelowTheStreet()
        {
            (sbyte level, float length, float width) = LegacyPlatforms.EntranceShape();
            Assert.That(level, Is.LessThan(0));
            Assert.That(length, Is.GreaterThan(0f));
            Assert.That(width, Is.GreaterThan(0f));
        }
    }
}
