using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Undo;

namespace OpenSquare.Tests
{
    /// <summary>The rectangle of an area bulldoze when turned, its new filters and its undo kind (issue #828), Unity-free.</summary>
    public class AreaBulldozeRotationTests
    {
        [Test]
        public void AnAngleOfNothingIsTheRectangleAlongTheAxes()
        {
            AreaSelection plain = AreaSelection.Drag(10, 10, -20, 50);
            AreaSelection turned = AreaSelection.Drag(10, 10, -20, 50, 0f);
            Assert.That(turned.Width, Is.EqualTo(plain.Width));
            Assert.That(turned.Depth, Is.EqualTo(plain.Depth));
            Assert.That(turned.Contains(0, 30), Is.True);
            Assert.That(turned.Contains(11, 30), Is.False);
            Assert.That(AreaSelection.Drag(10, 10, -20, 50, 360f).Contains(11, 30), Is.False, "a whole turn is none");
        }

        [Test]
        public void ARectangleTurnedFortyFiveDegreesIsADiamondInItsBox()
        {
            // From the origin to (20, 0): a square 14.1 m a side with its corners at (0, 0), (10, +-10) and (20, 0).
            AreaSelection area = AreaSelection.Drag(0, 0, 20, 0, 45f);
            Assert.That(area.Width, Is.EqualTo(14.142f).Within(0.01f));
            Assert.That(area.Depth, Is.EqualTo(14.142f).Within(0.01f));
            Assert.That(area.MinX, Is.EqualTo(0f).Within(0.01f));
            Assert.That(area.MaxX, Is.EqualTo(20f).Within(0.01f));
            Assert.That(area.MinZ, Is.EqualTo(-10f).Within(0.01f));
            Assert.That(area.MaxZ, Is.EqualTo(10f).Within(0.01f));
            Assert.That(area.Contains(10, 0), Is.True);
            Assert.That(area.Contains(15, 4), Is.True);
            Assert.That(area.Contains(2, 5), Is.False, "inside the box, outside the turned rectangle");
            Assert.That(area.Contains(18, -9), Is.False);
        }

        [Test]
        public void TheCornersGoRoundTheTurnedRectangle()
        {
            var xs = new float[4];
            var zs = new float[4];
            AreaSelection.Drag(0, 0, 20, 0, 45f).Corners(xs, zs);
            float sumX = xs[0] + xs[1] + xs[2] + xs[3], sumZ = zs[0] + zs[1] + zs[2] + zs[3];
            Assert.That(sumX / 4f, Is.EqualTo(10f).Within(0.01f), "the centre");
            Assert.That(sumZ / 4f, Is.EqualTo(0f).Within(0.01f));
            for (int k = 0; k < 4; k++)
            {
                int next = (k + 1) % 4;
                float side = (float)System.Math.Sqrt((xs[next] - xs[k]) * (xs[next] - xs[k]) + (zs[next] - zs[k]) * (zs[next] - zs[k]));
                Assert.That(side, Is.EqualTo(14.142f).Within(0.01f), "each side");
            }

            AreaSelection.Drag(-5, -6, 7, 8).Corners(xs, zs);
            Assert.That(xs, Is.EqualTo(new[] { -5f, 7f, 7f, -5f }));
            Assert.That(zs, Is.EqualTo(new[] { -6f, -6f, 8f, 8f }));
        }

        [Test]
        public void ATurnedSideIsStillBoundedAndAFarDragStaysInReach()
        {
            AreaSelection far = AreaSelection.Drag(0, 0, 50_000, 0, 30f);
            Assert.That(far.Width, Is.LessThanOrEqualTo(2f * AreaSelection.MaxSide + 1f));
            Assert.That(far.Width, Is.EqualTo(AreaSelection.MaxSide).Within(0.5f), "cos 30 of a long drag, clamped");
            Assert.That(far.Depth, Is.EqualTo(AreaSelection.MaxSide).Within(0.5f));
        }

        [Test]
        public void StopsStationsWallsAndCanalsAreFiltersOfTheirOwnAndOnByDefaultInAll()
        {
            Assert.That(DemolitionFilter.Transport & DemolitionFilter.All, Is.EqualTo(DemolitionFilter.Transport));
            Assert.That(DemolitionFilter.Waterworks & DemolitionFilter.All, Is.EqualTo(DemolitionFilter.Waterworks));
            Assert.That((int)DemolitionFilter.Transport & ((int)DemolitionFilter.Roads | (int)DemolitionFilter.Buildings | (int)DemolitionFilter.Props
                | (int)DemolitionFilter.Trees | (int)DemolitionFilter.Underground | (int)DemolitionFilter.Utilities | (int)DemolitionFilter.Waterworks), Is.EqualTo(0));
        }

        [Test]
        public void TheAreaClearUndoKindIsThirteenWithItsWordsAndPictogram()
        {
            Assert.That((int)UndoKind.AreaClear, Is.EqualTo(13));
            Assert.That(UndoText.What(UndoKind.AreaClear, 1), Is.EqualTo("1 cleared prop or tree"));
            Assert.That(UndoText.What(UndoKind.AreaClear, 12), Is.EqualTo("12 cleared props and trees"));
            Assert.That(UndoText.Icon(UndoKind.AreaClear), Is.EqualTo("square-dashed"));
        }
    }
}
