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

        /// <summary>A press whose undo is sent and applies at once; what was undone, null when there is nothing.</summary>
        static string Undone(UndoHistory<string> history, double now)
        {
            history.Ask(now);
            UndoEntry<string> sent = history.Start();
            history.Answer(sent, UndoAnswer.Applied);
            return sent?.Inverse;
        }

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
            Assert.That(Undone(history, 3), Is.EqualTo("b"));
            Assert.That(Undone(history, 3), Is.EqualTo("a"));
            Assert.That(Undone(history, 3), Is.Null);
        }

        [Test]
        public void ARefusedUndoStaysTheNextStepWithTheTimeItHadLeft() // #2006
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            Assert.That(history.Ask(10).Inverse, Is.EqualTo("b"));
            UndoEntry<string> b = history.Start();
            history.Answer(b, UndoAnswer.Refused);
            Assert.That(history.UnderWay, Is.Null);
            Assert.That(history.Peek(20), Is.SameAs(b), "not the step before it");
            Assert.That(b.SecondsLeft(20), Is.EqualTo(42), "its minute runs from when it was built");

            // A second press tries the same one; refused still, and then what was in its way is gone.
            history.Ask(20);
            Assert.That(history.Start(), Is.SameAs(b));
            history.Answer(b, UndoAnswer.Refused);
            Assert.That(Undone(history, 30), Is.EqualTo("b"));
            Assert.That(history.Peek(30).Inverse, Is.EqualTo("a"));

            // Refused to the end of its minute, it drops off as any.
            history.Ask(40);
            history.Answer(history.Start(), UndoAnswer.Refused);
            Assert.That(history.Peek(61), Is.Null);
        }

        [Test]
        public void AQuickSecondPressWaitsForTheFirstUndo() // #2006
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            history.Push(Entry("c", 3));
            history.Ask(4);
            UndoEntry<string> c = history.Start();
            Assert.That(history.Peek(4).Inverse, Is.EqualTo("b"), "what a further press asks for");
            Assert.That(history.Count(4), Is.EqualTo(2));
            Assert.That(history.Ask(4).Inverse, Is.EqualTo("b"));
            Assert.That(history.Start(), Is.Null, "one at a time");
            history.Answer(c, UndoAnswer.Applied);
            UndoEntry<string> b = history.Start();
            Assert.That(b.Inverse, Is.EqualTo("b"));

            // Refused, what was asked for after it is not undone in its stead.
            history.Ask(5);
            history.Answer(b, UndoAnswer.Refused);
            Assert.That(history.Start(), Is.Null);
            Assert.That(history.Peek(5), Is.SameAs(b));
            Assert.That(history.Count(5), Is.EqualTo(2));
        }

        [Test]
        public void AnUndoThatNeverCanGoesAndTakesNoOlderOneWithIt() // #2006
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            history.Ask(3);
            UndoEntry<string> b = history.Start();
            history.Ask(3);
            history.Answer(b, UndoAnswer.Gone);
            Assert.That(history.Start(), Is.Null, "the press for the one before it was made with this one undone");
            Assert.That(history.Peek(3).Inverse, Is.EqualTo("a"));
            Assert.That(history.Count(3), Is.EqualTo(1));
        }

        [Test]
        public void AnUndoPressedInTimeOutlastsItsMinute() // #2006
        {
            // The game is paused: the command waits in the queue, and the minute goes by.
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            history.Ask(50);
            UndoEntry<string> b = history.Start();
            Assert.That(history.Expire(100), Is.EqualTo(1), "the other one");
            Assert.That(history.UnderWay, Is.SameAs(b));
            Assert.That(history.Find(e => e == "b"), Is.SameAs(b));
            history.Answer(b, UndoAnswer.Refused);
            Assert.That(history.Peek(100), Is.Null, "no time left for another try");
        }

        [Test]
        public void ALateAnswerIsStillHeard() // #2006
        {
            // Taken for lost, so it can be pressed for again; then it comes back after all.
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            history.Ask(3);
            history.Answer(history.Start(), UndoAnswer.Refused);
            UndoEntry<string> late = history.Find(e => e == "b");
            Assert.That(late, Is.Not.Null);
            history.Answer(late, UndoAnswer.Applied);
            Assert.That(history.Peek(4).Inverse, Is.EqualTo("a"));
            Assert.That(history.Find(e => e == "b"), Is.Null);
        }

        [Test]
        public void ClearingForgetsWhatIsUnderWay() // #2006
        {
            var history = new UndoHistory<string>();
            history.Push(Entry("a", 1));
            history.Push(Entry("b", 2));
            history.Ask(3);
            history.Start();
            history.Ask(3);
            history.Clear();
            Assert.That(history.UnderWay, Is.Null);
            Assert.That(history.Start(), Is.Null);
            Assert.That(history.Peek(3), Is.Null);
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
            Assert.That(Undone(history, 10), Is.EqualTo("4"));
            Assert.That(Undone(history, 10), Is.EqualTo("3"));
            Assert.That(Undone(history, 10), Is.EqualTo("2"));
        }

        [Test]
        public void TheCapacityNeverTakesOneUnderWay() // #2006
        {
            var history = new UndoHistory<string>(2);
            history.Push(Entry("a", 1));
            history.Ask(2);
            UndoEntry<string> a = history.Start();
            history.Push(Entry("b", 3));
            history.Push(Entry("c", 4));
            Assert.That(history.Find(e => e == "a"), Is.SameAs(a));
            Assert.That(history.Find(e => e == "b"), Is.Null);
            Assert.That(history.Peek(5).Inverse, Is.EqualTo("c"));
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
