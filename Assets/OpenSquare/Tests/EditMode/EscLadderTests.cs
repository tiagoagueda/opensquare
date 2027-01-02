using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Presentation.Tools;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The one Esc ladder (issue #465): one step back per press, in the rungs' order.</summary>
    public class EscLadderTests
    {
        [SetUp]
        public void Fresh() => EscLadder.Clear();

        [TearDown]
        public void Done() => EscLadder.Clear();

        [Test]
        public void APressStepsBackOnTheFirstRungThatHasSomething()
        {
            var said = new List<string>();
            bool toolInHand = true, panelOpen = true;
            object hud = new object(), tool = new object();
            EscLadder.Join(hud, EscRung.Pause, () => { said.Add("pause"); return true; });
            EscLadder.Join(hud, EscRung.Panel, () =>
            {
                if (!panelOpen) return false;
                panelOpen = false;
                said.Add("panel");
                return true;
            });
            EscLadder.Join(tool, EscRung.Tool, () =>
            {
                if (!toolInHand) return false;
                toolInHand = false;
                said.Add("tool");
                return true;
            });

            Assert.That(EscLadder.Press(), Is.True);
            Assert.That(EscLadder.LastTaken, Is.EqualTo(EscRung.Tool));
            EscLadder.Press();
            Assert.That(EscLadder.LastTaken, Is.EqualTo(EscRung.Panel));
            EscLadder.Press();
            Assert.That(EscLadder.LastTaken, Is.EqualTo(EscRung.Pause));
            Assert.That(said, Is.EqualTo(new[] { "tool", "panel", "pause" }), "the tool, then the panel, then the pause menu");
        }

        [Test]
        public void NothingToStepBackFromLeavesThePressUntaken()
        {
            EscLadder.Join(new object(), EscRung.Tool, () => false);
            Assert.That(EscLadder.Press(), Is.False);
            Assert.That(EscLadder.LastTaken, Is.Null);
        }

        [Test]
        public void WithALessonsCardUpEscGoesOnToThePauseMenu()
        {
            var book = new HudSlotBook();
            bool closed = false, paused = false;
            book.Open(HudSlot.Tutorial, "tutorial", () => closed = true);
            EscLadder.Join(book, EscRung.Panel, book.CloseNewest);
            EscLadder.Join(book, EscRung.Pause, () => paused = true);
            Assert.That(EscLadder.Press(), Is.True);
            Assert.That(EscLadder.LastTaken, Is.EqualTo(EscRung.Pause));
            Assert.That(paused, Is.True);
            Assert.That(closed, Is.False);
        }

        [Test]
        public void WithinARungTheNewestIsAskedFirst()
        {
            var said = new List<string>();
            object older = new object(), newer = new object();
            EscLadder.Join(older, EscRung.Tool, () => { said.Add("older"); return true; });
            EscLadder.Join(newer, EscRung.Tool, () => { said.Add("newer"); return true; });
            EscLadder.Press();
            Assert.That(said, Is.EqualTo(new[] { "newer" }));

            // Joining again makes it the newest.
            EscLadder.Join(older, EscRung.Tool, () => { said.Add("older again"); return true; });
            EscLadder.Press();
            Assert.That(said, Is.EqualTo(new[] { "newer", "older again" }));
            Assert.That(EscLadder.Count, Is.EqualTo(2), "one step per owner and rung");
        }

        [Test]
        public void ALeftStepIsNotAskedEvenWithinThePressThatTookItOff()
        {
            object first = new object(), second = new object();
            bool secondAsked = false;
            EscLadder.Join(second, EscRung.Panel, () => { secondAsked = true; return true; });
            EscLadder.Join(first, EscRung.Tool, () =>
            {
                EscLadder.Leave(second);   // putting the tool down closes its panel
                return false;
            });

            Assert.That(EscLadder.Press(), Is.False);
            Assert.That(secondAsked, Is.False);
            Assert.That(EscLadder.Count, Is.EqualTo(1));
        }

        [Test]
        public void LeaveTakesEveryRungOfItsOwner()
        {
            object hud = new object();
            EscLadder.Join(hud, EscRung.Tray, () => true);
            EscLadder.Join(hud, EscRung.Pause, () => true);
            EscLadder.Join(new object(), EscRung.Tool, () => false);
            EscLadder.Leave(hud, EscRung.Tray);
            Assert.That(EscLadder.Count, Is.EqualTo(2));
            EscLadder.Leave(hud);
            Assert.That(EscLadder.Count, Is.EqualTo(1));
            Assert.That(EscLadder.Press(), Is.False);
        }

        [Test]
        public void TheRungsGoFromModalsToThePauseMenu()
        {
            Assert.That(EscRung.Modal, Is.LessThan(EscRung.Playback));
            Assert.That(EscRung.Playback, Is.LessThan(EscRung.Follow));
            Assert.That(EscRung.Follow, Is.LessThan(EscRung.Tool));
            Assert.That(EscRung.Tool, Is.LessThan(EscRung.Hand));
            Assert.That(EscRung.Hand, Is.LessThan(EscRung.Tray));
            Assert.That(EscRung.Tray, Is.LessThan(EscRung.Panel));
            Assert.That(EscRung.Panel, Is.LessThan(EscRung.Pause));
        }
    }
}
