using System.Linq;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The lens palette's groups and swatches (issue #478).</summary>
    public class LensTaxonomyTests
    {
        [Test]
        public void EveryTableEntryHasAKnownGroupAndASwatch()
        {
            var groups = LensTaxonomy.Groups.Select(g => g.id).ToList();
            Assert.That(groups, Is.Unique);
            foreach (string id in LensTaxonomy.Ids)
            {
                Assert.That(groups, Does.Contain(LensTaxonomy.GroupOf(id)), id);
                Assert.That(LensTaxonomy.GroupOf(id), Is.Not.EqualTo(LensTaxonomy.Other), id);
                uint[] swatch = LensTaxonomy.SwatchOf(id);
                Assert.That(swatch.Length, Is.InRange(2, 4), id);
                Assert.That(swatch.All(c => c <= 0xFFFFFF), id);
            }
        }

        [Test]
        public void EveryMapModeWithAHelpLineIsInAGroup()
        {
            // "demand" and "transit-lines" are legends of panels, not map modes of their own.
            foreach (string lens in LensHelp.Lenses.Where(l => l != "demand" && l != "transit-lines"))
            {
                Assert.That(LensTaxonomy.GroupOf(lens), Is.Not.EqualTo(LensTaxonomy.Other), lens);
            }
        }

        [Test]
        public void ANameNoTableKnowsFallsBackToOtherAndPlain()
        {
            Assert.That(LensTaxonomy.GroupOf("no-such-lens"), Is.EqualTo(LensTaxonomy.Other));
            Assert.That(LensTaxonomy.GroupOf(null), Is.EqualTo(LensTaxonomy.Other));
            Assert.That(LensTaxonomy.SwatchOf("no-such-lens"), Is.SameAs(LensTaxonomy.PlainSwatch));
        }

        [Test]
        public void GroupedFollowsTheGroupOrderAndKeepsRegistrationOrder()
        {
            string[] ids = { "noise", "traffic", "power", "mystery", "water", "pollution", "x-plugin" };
            var grouped = LensTaxonomy.Grouped(ids, id => id == "x-plugin" ? "plugins" : LensTaxonomy.GroupOf(id));
            Assert.That(grouped.Select(g => g.group), Is.EqualTo(new[] { "transport", "environment", "utilities", "plugins", LensTaxonomy.Other }));
            Assert.That(grouped[1].items, Is.EqualTo(new[] { "noise", "pollution" }));
            Assert.That(grouped[2].items, Is.EqualTo(new[] { "power", "water" }));
            Assert.That(LensTaxonomy.NameOf("plugins"), Is.EqualTo("plugins"));
            Assert.That(LensTaxonomy.NameOf("transport"), Is.EqualTo("Transport"));
        }
    }
}
