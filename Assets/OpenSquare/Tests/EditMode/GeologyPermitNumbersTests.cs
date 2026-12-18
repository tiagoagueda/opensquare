using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.Tests
{
    /// <summary>The numbers shown beside the cursor while a permit is in hand (issue #899).</summary>
    public class GeologyPermitNumbersTests
    {
        [Test]
        public void NothingIsSaidWithoutAPreview()
        {
            Assert.That(GeologyTool.PermitNumbers(null), Is.Empty);
        }

        [Test]
        public void HomesAndAssemblySeatsAreCounted()
        {
            var v = new VotePreview { DecidedBy = Approver.Body, NeighbourHouseholds = 12, NeighbourHouseholdsAgainst = 7, SeatsFor = 3, SeatsAgainst = 6, SeatsTotal = 11 };
            string text = GeologyTool.PermitNumbers(v);
            Assert.That(text, Does.Contain("12"));
            Assert.That(text, Does.Contain("7"));
            Assert.That(text, Does.Contain("11"));
        }

        [Test]
        public void WithoutAnAssemblyOnlyTheHomesAreCounted()
        {
            var v = new VotePreview { DecidedBy = Approver.Mayor, NeighbourHouseholds = 4, NeighbourHouseholdsAgainst = 1 };
            Assert.That(GeologyTool.PermitNumbers(v), Does.Not.Contain("ssembly"));
        }
    }
}
