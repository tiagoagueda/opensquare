using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The walls of a building's pad come down with the building (issue #1810).</summary>
    public class PadWallTests
    {
        const ulong First = 0x1122334455667788UL, Second = 77;

        static WaterWall Pad(Waterworks works, ulong building, float z)
        {
            float[] xs = { 0f, 2f, 4f, 6f }, zs = { z, z, z, z };
            WallPlan plan = Waterworks.PlanStepWalls(xs, zs, new[] { 1f, 1f, 1f, 1f }, new[] { 3f, 3f, 3f, 3f }, true, null, cutsOnly: true).Single();
            WaterWall wall = works.BuildWall(plan, null, 0, false, true);
            wall.BuildingId = building;
            return wall;
        }

        static byte[] Save(Waterworks works)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            works.Write(w);
            w.Flush();
            return stream.ToArray();
        }

        static Waterworks Load(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            var works = new Waterworks();
            works.Read(r, null);
            return works;
        }

        [Test]
        public void AWallGoesWithItsBuildingAndNoOther()
        {
            var works = new Waterworks();
            Pad(works, First, 0f);
            Pad(works, First, 10f);
            WaterWall other = Pad(works, Second, 20f);
            Assert.That(works.RemoveBuildingWalls(0), Is.EqualTo(0), "no building is no wall's");
            Assert.That(works.RemoveBuildingWalls(First), Is.EqualTo(2));
            Assert.That(works.Walls.Select(w => w.Id), Is.EqualTo(new[] { other.Id }));
        }

        [Test]
        public void TheBuildingIsSavedAndAnOlderSaveFindsItOrLosesTheWall()
        {
            var works = new Waterworks();
            Pad(works, First, 0f);
            byte[] data = Save(works);
            Assert.That(Load(data).Walls.Single().BuildingId, Is.EqualTo(First));

            // Format 10 had no building: the eight bytes after the road.
            byte[] id = BitConverter.GetBytes(First);
            int at = Enumerable.Range(0, data.Length - 8).Single(k => data.Skip(k).Take(8).SequenceEqual(id));
            byte[] old = data.Take(at).Concat(data.Skip(at + 8)).ToArray();
            old[0] = 10;

            Waterworks kept = Load(old);
            Assert.That(kept.Walls.Single().BuildingId, Is.EqualTo(0UL));
            Assert.That(kept.KeepBuildingWalls(b => b == Second, (a, b) => a.z == 0f && b.x == 6f ? Second : 0), Is.EqualTo(0), "its plot's building still stands");
            Assert.That(kept.Walls.Single().BuildingId, Is.EqualTo(Second));

            Waterworks orphan = Load(old);
            Assert.That(orphan.KeepBuildingWalls(b => true, (a, b) => 0), Is.EqualTo(1), "nobody's: gone");
            Assert.That(orphan.Walls, Is.Empty);
        }

        [Test]
        public void AnOlderWallIsLookedUpWithThePadItHoldsOnTheRight()
        {
            // Two plots share an edge: the wall there is the one's whose pad lies on its low side.
            foreach (bool outerLeft in new[] { true, false })
            {
                var works = new Waterworks();
                WallPlan plan = Waterworks.PlanStepWalls(new[] { 0f, 2f, 4f, 6f }, new[] { 0f, 0f, 0f, 0f }, new[] { 1f, 1f, 1f, 1f }, new[] { 3f, 3f, 3f, 3f }, outerLeft, null, cutsOnly: true).Single();
                WaterWall wall = works.BuildWall(plan, null, 0, false, true);
                works.KeepBuildingWalls(b => true, (a, b) => a.x < b.x ? First : Second);

                // Along +x the left is +z: the ground outside is there, so the pad is on the right as the wall runs.
                Assert.That(wall.BuildingId, Is.EqualTo(outerLeft ? First : Second));
            }
        }

        [Test]
        public void TheCitysOwnWallsAndARoadsAreLeftAlone()
        {
            var works = new Waterworks();
            Pad(works, First, 0f).Private = false;
            Assert.That(works.KeepBuildingWalls(b => false, (a, b) => 0), Is.EqualTo(0));
            Assert.That(works.RemoveBuildingWalls(First), Is.EqualTo(0));
        }
    }
}
