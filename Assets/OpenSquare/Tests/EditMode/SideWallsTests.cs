using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where a wall stands between two roads side by side at different heights, and the ground at it (<see cref="SideWalls"/>, #1205).</summary>
    public class SideWallsTests
    {
        /// <summary>A road along z, <paramref name="half"/> to each side of x, going from one level to the other over 100 m.</summary>
        static SideWalls.Road Road(float x, float half, float from, float to, float z = 0f)
        {
            const int n = 51;
            var road = new SideWalls.Road { Left = new float2[n], Right = new float2[n], Level = new float[n] };
            for (int k = 0; k < n; k++)
            {
                road.Left[k] = new float2(x - half, z + k * 2f);
                road.Right[k] = new float2(x + half, z + k * 2f);
                road.Level[k] = math.lerp(from, to, k / (n - 1f));
            }

            return road;
        }

        static List<SideWalls.Wall> Find(params SideWalls.Road[] roads) => SideWalls.Find(roads);

        [Test]
        public void AWallStandsAlongTheUpperRoadWhereThereIsNoRoomForASlope()
        {
            // The slip road goes 6 m down, its edge 1 m from the carriageway's.
            SideWalls.Wall wall = Find(Road(0f, 4f, 10f, 10f), Road(8f, 3f, 10f, 4f)).Single();
            Assert.That(wall.Road, Is.Zero, "the upper road's");
            Assert.That(wall.RoadLeft, Is.True);
            Assert.That(wall.Xs, Is.All.EqualTo(4f + SideWalls.Offset).Within(1e-3f), "straight along its edge");
            Assert.That(wall.Zs[0], Is.EqualTo(6f).Within(0.01f), "from where the step is 0.3 m");
            Assert.That(wall.Zs[wall.Count - 1], Is.EqualTo(100f).Within(0.01f));
            Assert.That(wall.Tops, Is.All.EqualTo(10f));
            Assert.That(wall.Feet[wall.Count - 1], Is.EqualTo(4f).Within(0.01f));
        }

        [Test]
        public void NoGroundStandsAboveEitherRoadAndTheStepIsBehindTheWall()
        {
            SideWalls.Wall wall = Find(Road(0f, 4f, 10f, 10f), Road(8f, 3f, 4f, 4f)).Single();
            float line = wall.Xs[0];
            Assert.That(wall.Height(line + 0.1f, 50f, 9f), Is.EqualTo(4f).Within(0.01f), "before the wall");
            Assert.That(wall.Height(5.5f, 50f, 9f), Is.EqualTo(4f).Within(0.01f), "under the lower road's edge");
            Assert.That(wall.Height(line - 0.7f, 50f, 9f), Is.LessThan(4.1f), "a cell of the detail behind it");
            Assert.That(wall.Height(line - 0.8f, 50f, 6f), Is.EqualTo(10f), "then the upper road's bed, dug away or not");
            Assert.That(wall.Height(-3f, 50f, 9f), Is.EqualTo(9f), "the rest stays as it is");
            Assert.That(wall.Height(8.5f, 50f, 9f), Is.EqualTo(9f), "nor the middle of the lower road");
            Assert.That(wall.Height(5f, 103f, 9f), Is.EqualTo(9f), "nor anything past its ends");
        }

        [Test]
        public void WithRoomForASlopeThereIsNoWallAndWithRoomForPartOfOneItStandsOnThat()
        {
            Assert.That(Find(Road(0f, 4f, 10f, 10f), Road(17f, 3f, 4f, 4f)), Is.Empty, "6 m down in 10 m");
            SideWalls.Wall wall = Find(Road(0f, 4f, 10f, 10f), Road(11.3f, 3f, 4f, 4f)).Single();
            Assert.That(wall.Feet, Is.All.EqualTo(6f).Within(0.01f), "the 3 m left beside the lower road's shoulder go 2 m up");
            Assert.That(wall.Height(6.8f, 50f, 9f), Is.EqualTo(4f + 0.5f / 1.5f).Within(0.01f));
        }

        [Test]
        public void TheWallStaysOffTheLowerRoadWhereTheTwoAreDrawnOverEachOther()
        {
            SideWalls.Wall wall = Find(Road(0f, 4f, 10f, 10f), Road(6.7f, 3f, 4f, 4f)).Single();
            Assert.That(wall.Xs, Is.All.EqualTo(3.7f - SideWalls.Offset).Within(1e-3f), "its face on the lower road's edge");
            Assert.That(Find(Road(0f, 4f, 10f, 10f), Road(5f, 3f, 4f, 4f)), Is.Empty, "3 m over each other: one passes over the other");
        }

        [Test]
        public void ARoadBetweenTheTwoIsTheNeighbour()
        {
            List<SideWalls.Wall> walls = Find(Road(0f, 4f, 10f, 10f), Road(13f, 3f, 4f, 4f), Road(7f, 2.5f, 10f, 10f));
            Assert.That(walls.Select(w => w.Road), Is.EqualTo(new[] { 2 }), "the middle one's only");
            walls = Find(Road(0f, 4f, 10f, 10f), Road(13f, 3f, 4f, 4f), Road(4f, 5.5f, 10f, 10f));
            Assert.That(walls.Select(w => w.Road), Is.EqualTo(new[] { 2 }), "as where it lies over the first one's edge");
        }

        [Test]
        public void CarriagewaysHalfAMetreApartKeepTheirReserveAndOnePieceGoesOnFromTheNext()
        {
            Assert.That(Find(Road(0f, 4f, 10f, 10f), Road(8f, 3f, 9.4f, 9.4f)), Is.Empty);
            List<SideWalls.Wall> walls = Find(Road(0f, 4f, 10f, 10f), Road(0f, 4f, 10f, 10f, 100f), Road(8f, 3f, 4f, 4f), Road(8f, 3f, 4f, 4f, 100f));
            Assert.That(walls.Select(w => w.Road), Is.EqualTo(new[] { 0, 1 }));
            Assert.That(walls[0].Zs.Last(), Is.EqualTo(100f).Within(0.01f), "up to the node");
            Assert.That(walls[1].Zs[0], Is.EqualTo(100f).Within(0.01f), "and on from it");
        }

        [Test]
        public void TheRoadIsLaidAtItsLevelFurtherInOutToItsEdge()
        {
            var shelf = new RoadShelf();
            shelf.Add(new[] { 4.3f, 4.3f, 4.3f }, new[] { 0f, 50f, 100f }, roadLeft: true);
            Assert.That(shelf.Under(new float2(4f, 30f)).x, Is.EqualTo(4.3f - RoadShelf.Inset).Within(1e-3f));
            Assert.That(shelf.Under(new float2(4.6f, 30f)).x, Is.EqualTo(4.3f - RoadShelf.Inset).Within(1e-3f), "where it reaches past the wall too");
            Assert.That(shelf.Under(new float2(2f, 30f)), Is.EqualTo(new float2(2f, 30f)));
            Assert.That(shelf.Under(new float2(4f, 103f)), Is.EqualTo(new float2(4f, 103f)), "past the wall's end");
        }
    }
}
