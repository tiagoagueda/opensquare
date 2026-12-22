using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Views build again only for ground changes that meet them (issue #1028): the change log of
    /// recent revisions and the footprint of where a view read the ground.
    /// </summary>
    public class GroundWatchTests
    {
        static TerrainChanges Log(int revisions)
        {
            var log = new TerrainChanges();
            for (uint r = 1; r <= revisions; r++) log.Record(r, new ChangedArea(r * 100f, 0f, r * 100f + 10f, 10f));
            return log;
        }

        [Test]
        public void ChangesSinceARevisionAreTheOnesAfterIt()
        {
            TerrainChanges log = Log(5);
            var areas = new List<ChangedArea>();
            Assert.That(log.Since(3, 5, areas), Is.True);
            Assert.That(areas.Count, Is.EqualTo(2));
            Assert.That(TerrainChanges.AnyMeets(areas, 500f, 0f, 505f, 5f), Is.True, "revision 5's area");
            Assert.That(TerrainChanges.AnyMeets(areas, 300f, 0f, 305f, 5f), Is.False, "revision 3 is already seen");
        }

        [Test]
        public void NothingNewIsKnownAndEmpty()
        {
            var areas = new List<ChangedArea>();
            Assert.That(Log(5).Since(5, 5, areas), Is.True);
            Assert.That(areas, Is.Empty);
        }

        [Test]
        public void AViewTooFarBehindCannotKnow()
        {
            TerrainChanges log = Log(TerrainChanges.Capacity + 10);
            var areas = new List<ChangedArea>();
            Assert.That(log.Since(5, TerrainChanges.Capacity + 10, areas), Is.False);
            Assert.That(log.Since(10, TerrainChanges.Capacity + 10, areas), Is.True);
        }

        [Test]
        public void ARevisionNotRecordedCannotBeKnown()
        {
            var areas = new List<ChangedArea>();
            Assert.That(Log(5).Since(3, 6, areas), Is.False, "a revision newer than the log");
            var gappy = new TerrainChanges();
            gappy.Record(1, new ChangedArea(0f, 0f, 1f, 1f));
            gappy.Record(3, new ChangedArea(0f, 0f, 1f, 1f));
            Assert.That(gappy.Since(1, 3, areas), Is.False, "revision 2 went unrecorded");
        }

        [Test]
        public void AreasMeetAtTheirEdges()
        {
            var a = new ChangedArea(10f, 10f, 0f, 0f);
            Assert.That(a.MinX, Is.EqualTo(0f));
            Assert.That(a.Meets(10f, 10f, 20f, 20f), Is.True);
            Assert.That(a.Meets(10.1f, 0f, 20f, 20f), Is.False);
        }

        [Test]
        public void AFootprintMeetsOnlyChangesOnItsCells()
        {
            var footprint = new GroundFootprint();
            footprint.Note(5f, 5f);
            footprint.Note(1000f, 1000f);
            var near = new List<ChangedArea> { new ChangedArea(0f, 0f, 10f, 10f) };
            var far = new List<ChangedArea> { new ChangedArea(400f, 400f, 450f, 450f) };
            Assert.That(footprint.Meets(near), Is.True);
            Assert.That(footprint.Meets(far), Is.False);
            Assert.That(footprint.CellCount, Is.EqualTo(2));
            // A change over the whole map is tested by the footprint's own cells.
            var whole = new List<ChangedArea> { new ChangedArea(-1e5f, -1e5f, 1e5f, 1e5f) };
            Assert.That(footprint.Meets(whole), Is.True);
        }

        [Test]
        public void AFootprintCoversALineAndItsWidth()
        {
            var footprint = new GroundFootprint();
            footprint.AddLine(0f, 0f, 1000f, 0f, 5f);
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(500f, 2f, 501f, 3f) }), Is.True);
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(500f, 200f, 501f, 203f) }), Is.False);
            Assert.That(footprint.Everywhere, Is.False);
        }

        [Test]
        public void AHugeBoxMeetsEverything()
        {
            var footprint = new GroundFootprint();
            footprint.AddBox(0f, 0f, 1e6f, 1e6f);
            Assert.That(footprint.Everywhere, Is.True);
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(-5f, -5f, -4f, -4f) }), Is.True);
            footprint.Reset();
            Assert.That(footprint.Everywhere, Is.False);
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(-5f, -5f, -4f, -4f) }), Is.False);
        }

        [Test]
        public void AWatchBuildsAgainOnlyWhenTheGroundMovedUnderIt()
        {
            var map = new object();
            var log = new TerrainChanges();
            var watch = new GroundWatch();
            Assert.That(watch.Moved(map, 0, log), Is.True, "never built");
            watch.Building(map, 0);
            watch.Footprint.Note(5f, 5f);
            Assert.That(watch.Moved(map, 0, log), Is.False, "the same ground");

            // A pad graded far away: taken as seen, no build.
            log.Record(1, new ChangedArea(900f, 900f, 950f, 950f));
            Assert.That(watch.Moved(map, 1, log), Is.False);
            Assert.That(watch.Revision, Is.EqualTo(1u));

            // A road graded over what it read: build again, and keep saying so until it does.
            log.Record(2, new ChangedArea(0f, 0f, 20f, 20f));
            Assert.That(watch.Moved(map, 2, log), Is.True);
            Assert.That(watch.Moved(map, 2, log), Is.True);
            watch.Building(map, 2);
            Assert.That(watch.Moved(map, 2, log), Is.False);

            // Another map, or a log that does not reach back: build again.
            Assert.That(watch.Moved(new object(), 2, log), Is.True);
            Assert.That(watch.Moved(map, 3, log), Is.True, "revision 3 was never recorded");
            Assert.That(watch.Moved(map, 3, null), Is.True);
            watch.Forget();
            Assert.That(watch.Moved(map, 2, log), Is.True);
        }
    }
}
