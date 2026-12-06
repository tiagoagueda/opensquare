using NUnit.Framework;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>Drawing up an agreement in the Politics manager (issue #488): where the terms start and how the − and + buttons move them.</summary>
    public class AgreementDraftTests
    {
        const int City = 30_000;

        static AgreementPartner Town(byte number, int population = 20_000) =>
            new AgreementPartner { Number = number, Name = "Town " + number, Population = population };

        static AgreementPartner Region => new AgreementPartner { Number = AgreementBook.Region, Population = 200_000 };

        [Test]
        public void TheRegionOnlyCoFundsAndANeighbourOffersTheRest()
        {
            Assert.That(AgreementDraft.KindsWith(AgreementBook.Region), Is.EqualTo(new[] { AgreementKind.RegionalFunding }));
            Assert.That(AgreementDraft.KindsWith(3), Does.Not.Contain(AgreementKind.RegionalFunding));
            Assert.That(AgreementDraft.KindsWith(3), Does.Contain(AgreementKind.CostSharing));
            Assert.IsTrue(AgreementDraft.HasSide(AgreementKind.WasteDisposal));
            Assert.IsFalse(AgreementDraft.HasSide(AgreementKind.SharedTransit));
        }

        [Test]
        public void ADraftStartsAtThePartnersOwnFirstWordAndIsSigned()
        {
            var book = new AgreementBook(7);
            foreach (AgreementKind kind in AgreementDraft.KindsWith(3))
            {
                AgreementTerms t = AgreementDraft.Start(book, Town(3), kind, AgreementSide.CityProvides, City, 10);
                Assert.AreEqual(3, t.Partner);
                Assert.AreEqual(AgreementDraft.StartMonths, t.Months);
                Assert.AreEqual(book.Opening(t, Town(3), City), Agreements.Figure(t), kind.ToString());
                Assert.IsNull(book.Check(t, Town(3), 10), kind.ToString());
                Assert.IsTrue(book.WouldSign(t, Town(3), City, 10), "the opening is within the partner's limit: " + kind);
            }

            AgreementTerms funding = AgreementDraft.Start(book, Region, AgreementKind.RegionalFunding, AgreementSide.PartnerProvides, City, 10);
            Assert.AreEqual(AgreementSide.CityProvides, funding.Side, "only the city builds what the region co-funds");
            Assert.AreEqual(Agreements.Tags[0], funding.Tag);
            Assert.AreEqual(book.MaxQuantity(AgreementKind.RegionalFunding, AgreementSide.CityProvides, Region, City, 10), funding.Quantity);
            Assert.IsNull(book.Check(funding, Region, 10));
        }

        [Test]
        public void TheFigureMovesByAPercentOfAShareOrFivePercentOfAPrice()
        {
            var share = new AgreementTerms { Kind = AgreementKind.SharedTransit, SharePermille = 200, Months = 24 };
            Assert.AreEqual(210, AgreementDraft.MoveFigure(share, 1).SharePermille);
            Assert.AreEqual(AgreementDraft.ShareStepPermille, AgreementDraft.MoveFigure(share, -100).SharePermille, "never below one step");
            Assert.AreEqual(1000, AgreementDraft.MoveFigure(share, 1000).SharePermille, "a share is at most 100 %");

            var price = new AgreementTerms { Kind = AgreementKind.EmergencyCover, PriceCents = 300_000, Months = 24 };
            Assert.AreEqual(15_000, AgreementDraft.FigureStep(price));
            Assert.AreEqual(315_000, AgreementDraft.MoveFigure(price, 1).PriceCents);
            var cheap = new AgreementTerms { Kind = AgreementKind.WasteDisposal, PriceCents = 500, Quantity = 10, Months = 24 };
            Assert.AreEqual(100, AgreementDraft.FigureStep(cheap), "at least a whole money unit");
        }

        [Test]
        public void TheTermAndTheQuantityStayWithinTheirBounds()
        {
            var t = new AgreementTerms { Kind = AgreementKind.WasteDisposal, PriceCents = 6_000, Quantity = 50, Months = 24 };
            Assert.AreEqual(30, AgreementDraft.MoveMonths(t, 1).Months);
            Assert.AreEqual(Agreements.MinMonths, AgreementDraft.MoveMonths(t, -100).Months);
            Assert.AreEqual(Agreements.MaxMonths, AgreementDraft.MoveMonths(t, 100).Months);

            Assert.AreEqual(60, AgreementDraft.MoveQuantity(t, 1, 100).Quantity);
            Assert.AreEqual(100, AgreementDraft.MoveQuantity(t, 20, 100).Quantity, "not above what the partner signs for");
            Assert.AreEqual(10, AgreementDraft.MoveQuantity(t, -20, 100).Quantity, "never below one step");

            var transit = new AgreementTerms { Kind = AgreementKind.SharedTransit, SharePermille = 200, Months = 24 };
            Assert.AreEqual(0, AgreementDraft.MoveQuantity(transit, 1, 100).Quantity, "transit has no quantity");
        }
    }
}
