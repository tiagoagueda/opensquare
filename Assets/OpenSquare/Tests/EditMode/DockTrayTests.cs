using NUnit.Framework;
using OpenSquare.Core.Dock;

namespace OpenSquare.Tests
{
    /// <summary>The build dock's tray (issues #460, #462): the tiles' order, what was used last, and the options card's rows.</summary>
    public class DockTrayTests
    {
        [Test]
        public void FavouritesComeFirstThenWhatWasUsedLastThenTheRest()
        {
            string[] ids = { "a", "b", "c", "d", "e", "f", "g" };
            var order = DockTray.Order(ids, new[] { "f", "x", "c" }, new[] { "c", "g", "a", "b", "d", "e" });
            Assert.That(order, Is.EqualTo(new[] { "f", "c", "g", "a", "b", "d", "e" }), "pinned in pin order; then four used last; others as given");
            Assert.That(DockTray.Order(ids, null, null), Is.EqualTo(ids));
            Assert.That(DockTray.Order(null, null, null), Is.Empty);
        }

        [Test]
        public void UsingAToolPutsItFirstOnce()
        {
            string[] recent = null;
            Assert.That(DockTray.Used(ref recent, "road.straight"), Is.True);
            Assert.That(DockTray.Used(ref recent, "road.straight"), Is.False, "already first: nothing to save");
            Assert.That(DockTray.Used(ref recent, "zoning.zone.residential"), Is.True);
            Assert.That(DockTray.Used(ref recent, "road.straight"), Is.True);
            Assert.That(recent, Is.EqualTo(new[] { "road.straight", "zoning.zone.residential" }));
            for (int i = 0; i < 40; i++) DockTray.Used(ref recent, "t" + i);
            Assert.That(recent.Length, Is.EqualTo(DockTray.MaxRecent));
            Assert.That(recent[0], Is.EqualTo("t39"));
            Assert.That(DockTray.Clean(new[] { "a", "", null, "a", "b" }), Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public void RowsThatPickWhatToBuildAreTiles()
        {
            Assert.That(DockTray.IsTileRow("presets"), Is.True);
            Assert.That(DockTray.IsTileRow("assets"), Is.True);
            Assert.That(DockTray.IsTileRow("category.health"), Is.True);
            Assert.That(DockTray.IsTileRow("brush"), Is.False);
            Assert.That(DockTray.IsTileRow("vertical"), Is.False);
            Assert.That(DockTray.IsTileRow(null), Is.False);
        }

        [Test]
        public void TheCardDrawsEachRowAsItsKind()
        {
            var click = new DockOptionShape(true, false, false);
            var lit = new DockOptionShape(true, true, false);
            var value = new DockOptionShape(false, false, true);
            Assert.That(DockTray.KindOf(new[] { click, value, click }), Is.EqualTo(DockOptionKind.Stepper), "smaller, brush size, larger");
            Assert.That(DockTray.KindOf(new[] { lit, lit, lit }), Is.EqualTo(DockOptionKind.Choice));
            Assert.That(DockTray.KindOf(new[] { lit }), Is.EqualTo(DockOptionKind.Toggle));
            Assert.That(DockTray.KindOf(new[] { click }), Is.EqualTo(DockOptionKind.Action));
            Assert.That(DockTray.KindOf(new[] { click, click }), Is.EqualTo(DockOptionKind.Action));
            Assert.That(DockTray.KindOf(new[] { value }), Is.EqualTo(DockOptionKind.Readout));
            Assert.That(DockTray.KindOf(new[] { value, value }), Is.EqualTo(DockOptionKind.Readout));
            Assert.That(DockTray.SharedLabel(new[] { "Jobs in view: shops", "Jobs in view: air cargo" }), Is.EqualTo("Jobs in view"), "named once");
            Assert.That(DockTray.SharedLabel(new[] { "Jobs in view: shops", "Brush size" }), Is.Null);
            Assert.That(DockTray.SharedLabel(new[] { "Brush size" }), Is.Null);
        }

        [Test]
        public void ManagersAreOnTheirRailNotInTheDock()
        {
            Assert.That(DockDefaults.IsManager("economy.budget"), Is.True);
            Assert.That(DockDefaults.IsManager("transport.lines.panel"), Is.True);
            Assert.That(DockDefaults.IsManager("road.straight"), Is.False);
            Assert.That(DockDefaults.IsManager(null), Is.False);
        }

        [Test]
        public void ANameGivesItsLabelAndKey()
        {
            Assert.That(DockTray.SplitKey("Smaller brush ([)"), Is.EqualTo(("Smaller brush", "[")));
            Assert.That(DockTray.SplitKey("Turn 15° (R; Shift+R turns 1°)"), Is.EqualTo(("Turn 15°", "R")));
            Assert.That(DockTray.SplitKey("Find a tool (Ctrl+F)"), Is.EqualTo(("Find a tool", "Ctrl+F")));
            Assert.That(DockTray.SplitKey("Brush size"), Is.EqualTo(("Brush size", (string)null)));
            Assert.That(DockTray.SplitKey("Grid (10 m)"), Is.EqualTo(("Grid (10 m)", (string)null)), "a bracket with no key stays");
            Assert.That(DockTray.SplitKey("Lane editor: add, remove and change single lanes"), Is.EqualTo(("Lane editor", (string)null)));
            Assert.That(DockTray.SplitKey(null), Is.EqualTo((string.Empty, (string)null)));
        }
    }
}
