using NUnit.Framework;
using OpenSquare.Core.Undo;

namespace OpenSquare.Tests
{
    /// <summary>The undo kinds of what an area bulldoze takes besides props and trees (M13 wave 2).</summary>
    public class AreaClearUndoKindsTests
    {
        [Test]
        public void TheStopWallAndCanalUndoKindsAreFourteenToSixteenWithTheirWordsAndPictograms()
        {
            Assert.That((int)UndoKind.AreaClearStops, Is.EqualTo(14));
            Assert.That((int)UndoKind.AreaClearWalls, Is.EqualTo(15));
            Assert.That((int)UndoKind.AreaClearCanals, Is.EqualTo(16));
            Assert.That(UndoText.What(UndoKind.AreaClearStops, 1), Is.EqualTo("1 cleared stop or station"));
            Assert.That(UndoText.What(UndoKind.AreaClearStops, 3), Is.EqualTo("3 cleared stops and stations"));
            Assert.That(UndoText.What(UndoKind.AreaClearWalls, 2), Is.EqualTo("2 cleared walls"));
            Assert.That(UndoText.What(UndoKind.AreaClearCanals, 1), Is.EqualTo("1 cleared canal"));
            Assert.That(UndoText.Icon(UndoKind.AreaClearStops), Is.EqualTo("bus"));
            Assert.That(UndoText.Icon(UndoKind.AreaClearWalls), Is.EqualTo("brick-wall"));
            Assert.That(UndoText.Icon(UndoKind.AreaClearCanals), Is.EqualTo("waves"));
        }

        [Test]
        public void ThePartsOfFreightTerminalsAreKindThirtySix()
        {
            Assert.That((int)UndoKind.AreaClearFreight, Is.EqualTo(36));
            Assert.That(UndoText.What(UndoKind.AreaClearFreight, 1), Is.EqualTo("1 cleared part of a freight terminal"));
            Assert.That(UndoText.What(UndoKind.AreaClearFreight, 5), Is.EqualTo("5 cleared parts of freight terminals"));
            Assert.That(UndoText.Icon(UndoKind.AreaClearFreight), Is.EqualTo("warehouse"));
        }
    }
}
