using NUnit.Framework;
using OpenSquare.Core.Undo;

namespace OpenSquare.Tests
{
    /// <summary>A player's undo stack (issue #484): newest first, for a minute of real time, capped.</summary>
    public class UndoHistoryTests
    {
        const double Minute = UndoHistory<string>.WindowSeconds;

        static UndoEntry<string> Entry(string name, double builtAt, UndoKind kind = UndoKind.Road) =>
            new UndoEntry<string>(kind, 1, builtAt, 100, name);

        [Test]
        public void TheWindowIsAMinute()
        {
            Assert.That(Minute, Is.EqualTo(60));
        }

        [Test]
        public void TheNewestComesBackFirst()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            Assert.That(history.Peek(3).Inverse, Is.EqualTo("b"));
            Assert.That(history.Take(3).Inverse, Is.EqualTo("b"));
            Assert.That(history.Take(3).Inverse, Is.EqualTo("a"));
            Assert.That(history.Take(3), Is.Null);
        }

        [Test]
        public void AfterAMinuteABuildStays()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("old", 0));
            history.Push(Entry("new", 30));
            Assert.That(history.Count(59.9), Is.EqualTo(2));
            Assert.That(history.Expire(60), Is.EqualTo(1), "a minute on, the first is permanent");
            Assert.That(history.Peek(60).Inverse, Is.EqualTo("new"));
            Assert.That(history.Peek(90), Is.Null, "both permanent");
        }

        [Test]
        public void TheTimeLeftCountsDown()
        {
            UndoEntry<string> e = Entry("a", 10);
            Assert.That(e.SecondsLeft(10), Is.EqualTo(60));
            Assert.That(e.SecondsLeft(28.5), Is.EqualTo(42));
            Assert.That(e.SecondsLeft(70), Is.EqualTo(0));
        }

        [Test]
        public void TheOldestGoesPastTheCapacity()
        {
            var history = new UndoHistory<string>(3);
            for (int i = 0; i < 5; i++) history.Push(Entry(i.ToString(), i));
            Assert.That(history.Count(10), Is.EqualTo(3));
            Assert.That(history.Take(10).Inverse, Is.EqualTo("4"));
            Assert.That(history.Take(10).Inverse, Is.EqualTo("3"));
            Assert.That(history.Take(10).Inverse, Is.EqualTo("2"));
        }

        [Test]
        public void AClockGoingBackEmptiesIt()
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 50));
            Assert.That(history.Peek(40), Is.Null);
            Assert.That(history.Count(55), Is.EqualTo(0), "and it stays empty");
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
            Assert.That(UndoText.What(UndoKind.Move, 1), Is.EqualTo("the move"));
        }
    }
}
