using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Keys;

namespace OpenSquare.Tests
{
    /// <summary>The key map (issues #485, #486): one meaning per key, and the player's own keys on top.</summary>
    public class KeyMapTests
    {
        [Test]
        public void NoTwoActionsShareAKeyInTheSameContext()
        {
            var clashes = KeyMap.Clashes();
            Assert.That(clashes, Is.Empty, string.Join("; ", clashes.Select(c =>
                $"{c.Item1.Id} ({c.Item1.Context}) and {c.Item2.Id} ({c.Item2.Context}) both on {c.Item1.Default}")));
        }

        [Test]
        public void EveryActionHasAUniqueIdAKnownKeyAndAName()
        {
            Assert.That(KeyMap.All.Select(a => a.Id), Is.Unique);
            foreach (KeyAction action in KeyMap.All)
            {
                Assert.That(KeyChord.IsKnownKey(action.Default.Key), Is.True, action.Id);
                Assert.That(action.Name, Is.Not.Empty, action.Id);
                Assert.That(KeyContexts.Order, Does.Contain(action.Context), action.Id);
            }
        }

        [Test]
        public void EveryIdTheCodeAsksForIsInTheMap()
        {
            foreach (var field in typeof(KeyIds).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)))
            {
                Assert.That(KeyMap.Find((string)field.GetRawConstantValue()), Is.Not.Null, field.Name);
            }
        }

        [Test]
        public void ThePauseMenuHoldsBackEveryKeyThatChangesTheGame()
        {
            // #1995: Space, the speed keys, people, the lenses, undo, Enter and the tools wait behind the menu.
            foreach (string id in new[]
                     {
                         KeyIds.Pause, KeyIds.Faster, KeyIds.Slower, KeyIds.RunUntil, KeyIds.CalendarPace, KeyIds.People,
                         KeyIds.Lens1, KeyIds.Lens4, KeyIds.Undo, KeyIds.Confirm, KeyIds.SearchTools, KeyIds.PhotoMode,
                         KeyIds.RoadBulldoze, KeyIds.ToolZoning,
                     })
            {
                Assert.That(KeyMap.ActsUnderPauseMenu(id), Is.False, id);
            }

            // The menu's own key still closes it, and the game can still be saved, loaded and photographed.
            foreach (string id in new[] { KeyIds.Menu, KeyIds.QuickSave, KeyIds.QuickLoad, KeyIds.Screenshot })
            {
                Assert.That(KeyMap.ActsUnderPauseMenu(id), Is.True, id);
            }
        }

        [Test]
        public void EditorPricingIsNoKeyOfThePlayers()
        {
            // Issue #1809: F9 made everything free in any city; it is the developer's, behind a start switch.
            Assert.That(KeyMap.Find("terrain.scenarioEditor"), Is.Null);
            Assert.That(KeyMap.All.Where(a => a.Default.Key == "F9"), Is.Empty);
            Assert.That(KeyBindings.FromSettings(new[] { "terrain.scenarioEditor=Alt+F9" }).ToSettings(), Is.Empty, "a changed key of before is let go");
        }

        [Test]
        public void TheClashesTheIssueNamedAreGone()
        {
            Assert.That(KeyMap.Find(KeyIds.Lens3).Default, Is.Not.EqualTo(KeyMap.Find(KeyIds.DebugOverlay).Default), "F3");
            Assert.That(KeyMap.Find(KeyIds.RoadUpgrade).Default, Is.Not.EqualTo(KeyMap.Find(KeyIds.Underground).Default), "U");
            Assert.That(KeyMap.Find(KeyIds.DamType).Default, Is.Not.EqualTo(KeyMap.Find(KeyIds.ToolProps).Default), "T");
            Assert.That(KeyMap.Find(KeyIds.TurnLeft).Default.Key, Is.EqualTo("Q"));
            Assert.That(KeyMap.All.Where(a => a.Context != KeyContexts.Global && a.Default.Key is "Q" or "E" or "PageUp" or "PageDown"), Is.Empty,
                "the camera's keys are the camera's alone");
            Assert.That(KeyMap.Find(KeyIds.Category1).Default.ToString(), Is.EqualTo("Shift+Digit1"));
        }

        [Test]
        public void ChordsReadAndWriteBack()
        {
            Assert.That(KeyChord.TryParse("Ctrl+Shift+F3", out KeyChord chord), Is.True);
            Assert.That(chord, Is.EqualTo(new KeyChord("F3", ctrl: true, shift: true)));
            Assert.That(chord.ToString(), Is.EqualTo("Ctrl+Shift+F3"));
            Assert.That(new KeyChord("LeftBracket").Display(), Is.EqualTo("["));
            Assert.That(new KeyChord("Digit1", shift: true).Display(), Is.EqualTo("Shift+1"));
            Assert.That(KeyChord.TryParse("Ctrl+Ctrl+F", out _), Is.False);
            Assert.That(KeyChord.TryParse("Ctrl+Nonsense", out _), Is.False);
            Assert.That(KeyChord.TryParse("", out _), Is.False);
            foreach (KeyAction action in KeyMap.All)
            {
                Assert.That(KeyChord.TryParse(action.Default.ToString(), out KeyChord back) && back == action.Default, Is.True, action.Id);
            }
        }

        [Test]
        public void AChangedKeyIsKeptAndTheDefaultIsForgotten()
        {
            var bindings = new KeyBindings();
            Assert.That(bindings.ChordOf(KeyIds.Pause).Key, Is.EqualTo("Space"));
            Assert.That(bindings.Rebind(KeyIds.Pause, new KeyChord("P", alt: true)), Is.True);
            Assert.That(bindings.ChordOf(KeyIds.Pause), Is.EqualTo(new KeyChord("P", alt: true)));
            Assert.That(bindings.ToSettings(), Is.EqualTo(new[] { "game.pause=Alt+P" }));
            Assert.That(KeyBindings.FromSettings(bindings.ToSettings()).ChordOf(KeyIds.Pause), Is.EqualTo(new KeyChord("P", alt: true)));
            Assert.That(bindings.Rebind(KeyIds.Pause, KeyMap.Find(KeyIds.Pause).Default), Is.True);
            Assert.That(bindings.AnyChanged, Is.False, "back on its default key it is not kept");
            bindings.Rebind(KeyIds.Pause, new KeyChord("P", alt: true));
            bindings.Reset(KeyIds.Pause);
            Assert.That(bindings.ToSettings(), Is.Empty);
        }

        [Test]
        public void AFileWithNonsenseKeepsWhatItCan()
        {
            KeyBindings bindings = KeyBindings.FromSettings(new[]
            {
                "game.faster=Alt+Period", "gone.action=F1", "game.slower=NotAKey", "bad line", null, "", "camera.panUp=Y", "tool.rotate=R",
            });
            Assert.That(bindings.ToSettings(), Is.EqualTo(new[] { "game.faster=Alt+Period" }),
                "an action that is gone, a key that is not known, a key still on its default and one not yet rebindable are dropped");
            Assert.That(KeyBindings.Clean(null), Is.Empty);
        }

        [Test]
        public void ClashesAreFoundBeforeTheyAreSaved()
        {
            var bindings = new KeyBindings();
            Assert.That(bindings.ClashesOf(KeyIds.Pause), Is.Empty);
            Assert.That(bindings.ClashesWith(KeyIds.Faster, new KeyChord("Space")).Select(a => a.Id), Is.EqualTo(new[] { KeyIds.Pause }));
            bindings.Rebind(KeyIds.Faster, new KeyChord("Space"));
            Assert.That(bindings.ClashesOf(KeyIds.Pause).Select(a => a.Id), Is.EqualTo(new[] { KeyIds.Faster }));
            Assert.That(bindings.ClashCount(), Is.EqualTo(1));
            bindings.ResetAll();
            Assert.That(bindings.ClashCount(), Is.EqualTo(0));
            // Rotate lets Shift through, so a Shift+R beside it is the same key press.
            Assert.That(bindings.ClashesWith(KeyIds.RoadJunction, new KeyChord("R", shift: true)).Select(a => a.Id), Is.EqualTo(new[] { KeyIds.Rotate }));
        }

        [Test]
        public void ToolHelpIsAHeldKeyOfAnyToolInHandThatCanBeRebound()
        {
            KeyAction help = KeyMap.Find(KeyIds.ToolHelp);
            Assert.That(help, Is.Not.Null);
            Assert.That(help.Context, Is.EqualTo(KeyContexts.Tool));
            Assert.That(help.Wired, Is.True, "rebindable on the Keys page");
            Assert.That(help.Default.Alt, Is.False, "Alt keeps a line straight and is the monorail's");
            Assert.That(help.AnyShift, Is.True, "Shift snaps while the help is held");
            Assert.That(KeyMap.All.Where(a => a != help && KeyContexts.Overlap(a.Context, help.Context) && a.Default.Equals(help.Default)), Is.Empty);
        }

        [Test]
        public void ToolsMayShareALetterButNotWithTheEverywhereKeysOrTheirOwnTool()
        {
            Assert.That(KeyContexts.Overlap(KeyContexts.Road, KeyContexts.Dam), Is.False);
            Assert.That(KeyContexts.Overlap(KeyContexts.Road, KeyContexts.Global), Is.True);
            Assert.That(KeyContexts.Overlap(KeyContexts.Tool, KeyContexts.Road), Is.True);
            Assert.That(KeyContexts.Overlap(KeyContexts.Dock, KeyContexts.Parallel), Is.False, "Tab belongs to the parallel tool while it is in hand");
            Assert.That(KeyContexts.Overlap(KeyContexts.Dock, KeyContexts.Road), Is.True);
            Assert.That(KeyContexts.Overlap(KeyContexts.Photo, KeyContexts.Road), Is.False);
        }
    }
}
