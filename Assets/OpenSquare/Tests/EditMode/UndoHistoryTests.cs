using NUnit.Framework;
using OpenSquare.Core.Undo;

namespace OpenSquare.Tests
{
    /// <summary>A player's undo stack (issue #484): newest first, inside the window, capped, emptied when time goes back.</summary>
    public class UndoHistoryTests
    {
        const long Day = 24L * 3600 * 1000;

        static UndoEntry<string> Entry(string name, long builtMs, UndoKind kind = UndoKind.Road) =>
            new UndoEntry<string>(kind, 1, builtMs, 100, name);

        [Test]
        public void TheNewestComesBackFirst()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1000));
            history.Push(Entry("b", 2000));
            Assert.That(history.Peek(3000, Day).Inverse, Is.EqualTo("b"));
            Assert.That(history.Take(3000, Day).Inverse, Is.EqualTo("b"));
            Assert.That(history.Take(3000, Day).Inverse, Is.EqualTo("a"));
            Assert.That(history.Take(3000, Day), Is.Null);
        }

        [Test]
        public void WhatIsPastTheWindowFallsOff()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("old", 0));
            history.Push(Entry("new", Day / 2));
            Assert.That(history.Count(Day - 1, Day), Is.EqualTo(2));
            Assert.That(history.Count(Day, Day), Is.EqualTo(1), "a day on, the first is too late");
            Assert.That(history.Peek(Day, Day).Inverse, Is.EqualTo("new"));
            Assert.That(history.Peek(Day + Day / 2, Day), Is.Null, "both too late");
        }

        [Test]
        public void ANoWindowRuleUndoesNothing()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1000));
            Assert.That(history.Peek(1000, 0), Is.Null);
        }

        [Test]
        public void TheOldestGoesPastTheCapacity()
        {
            var history = new UndoHistory<string>(3);
            for (int i = 0; i < 5; i++) history.Push(Entry(i.ToString(), i));
            Assert.That(history.Count(10, Day), Is.EqualTo(3));
            Assert.That(history.Take(10, Day).Inverse, Is.EqualTo("4"));
            Assert.That(history.Take(10, Day).Inverse, Is.EqualTo("3"));
            Assert.That(history.Take(10, Day).Inverse, Is.EqualTo("2"));
        }

        [Test]
        public void TimeGoingBackEmptiesIt()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 5000));
            Assert.That(history.Peek(4000, Day), Is.Null, "an earlier save was loaded");
            Assert.That(history.Count(6000, Day), Is.EqualTo(0), "and it stays empty");
        }

        [Test]
        public void EveryKindHasWordsAndAPictogram()
        {
            foreach (UndoKind kind in System.Enum.GetValues(typeof(UndoKind)))
            {
                Assert.That(UndoText.What(kind, 2), Is.Not.Empty, kind.ToString());
                Assert.That(UndoText.Icon(kind), Is.Not.Empty, kind.ToString());
            }

            Assert.That(UndoText.What(UndoKind.Props, 3), Is.EqualTo("3 props"));
            Assert.That(UndoText.What(UndoKind.Props, 1), Is.EqualTo("1 prop"));
        }
    }
}
