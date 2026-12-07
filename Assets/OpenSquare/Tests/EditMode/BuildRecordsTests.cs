using NUnit.Framework;
using OpenSquare.Core.Undo;

namespace OpenSquare.Tests
{
    /// <summary>The build records of utilities and transport facilities (issue #902): what undo may take back and what it gives.</summary>
    public class BuildRecordsTests
    {
        [Test]
        public void OnlyTheBuildOfThatMillisecondCanBeUndone()
        {
            Assert.That(BuildRecords.Undoable(1_000, 1_000), Is.True);
            Assert.That(BuildRecords.Undoable(1_000, 1_001), Is.False, "built at another time");
            Assert.That(BuildRecords.Undoable(BuildRecords.Unknown, BuildRecords.Unknown), Is.False, "an old save's: not known");
        }

        [Test]
        public void UndoGivesBackWhatWasPaid()
        {
            Assert.That(BuildRecords.Refund(12_000, false), Is.EqualTo(12_000));
            Assert.That(BuildRecords.Refund(12_000, true), Is.EqualTo(0), "the scenario editor pays nothing back");
            Assert.That(BuildRecords.Refund(0, false), Is.EqualTo(0), "built free");
            Assert.That(BuildRecords.Refund(BuildRecords.Unknown, false), Is.EqualTo(0), "not known");
        }

        [Test]
        public void ALineIsKnownByItsEndsEitherWayRound()
        {
            Assert.That(BuildRecords.SameEnds(0, 0, 40, 0, 0, 0, 40, 0), Is.True);
            Assert.That(BuildRecords.SameEnds(0, 0, 40, 0, 40.2f, 0, 0, 0.2f), Is.True, "reversed, within reach");
            Assert.That(BuildRecords.SameEnds(0, 0, 40, 0, 0, 0, 41, 0), Is.False, "another end");
            Assert.That(BuildRecords.Near(5, 5, 5.3f, 5.3f), Is.True);
            Assert.That(BuildRecords.Near(5, 5, 5.5f, 5.5f), Is.False);
        }
    }
}
