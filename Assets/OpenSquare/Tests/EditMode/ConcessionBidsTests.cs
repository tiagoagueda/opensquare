using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// M13 wave 2: a project concession's offers vary by bidder. Two or three concessionaires bid, each
    /// with its own term and margin, drawn the same on every machine from the game's seed; the contract
    /// keeps the terms of the bid the mayor took.
    /// </summary>
    public class ConcessionBidsTests
    {
        static readonly ConcessionTerms Terms = new ConcessionTerms { ProjectTermYears = 15, ProjectMarginBp = 4_000 };
        const long Built = 1_500_000_00;

        static IEnumerable<ulong> Seeds()
        {
            for (int x = -40; x < 40; x++) yield return ConcessionBids.Seed(7, "water.tower", x * 25, 300);
        }

        [Test]
        public void TheSameSiteGetsTheSameOffersOnEveryMachine()
        {
            ulong seed = ConcessionBids.Seed(7, "water.tower", 300, -120);
            Assert.That(ConcessionBids.Seed(7, "water.tower", 300, -120), Is.EqualTo(seed));
            Assert.That(ConcessionBids.Offers(Terms, seed), Is.EqualTo(ConcessionBids.Offers(Terms, seed)));
            Assert.That(ConcessionBids.Seed(8, "water.tower", 300, -120), Is.Not.EqualTo(seed), "another game");
            Assert.That(ConcessionBids.Seed(7, "water.pump", 300, -120), Is.Not.EqualTo(seed), "another facility");
            Assert.That(ConcessionBids.Seed(7, "water.tower", 301, -120), Is.Not.EqualTo(seed), "another site");
        }

        [Test]
        public void TwoOrThreeBiddersEachWithItsOwnDeal()
        {
            bool two = false, three = false;
            var termsSeen = new HashSet<int>();
            foreach (ulong seed in Seeds())
            {
                List<ConcessionBid> offers = ConcessionBids.Offers(Terms, seed);
                Assert.That(offers.Count, Is.InRange(2, 3));
                two |= offers.Count == 2;
                three |= offers.Count == 3;
                var bidders = new HashSet<int>();
                for (int i = 0; i < offers.Count; i++)
                {
                    ConcessionBid b = offers[i];
                    Assert.That(b.Bidder, Is.InRange(1, ConcessionBids.BidderCount));
                    Assert.That(bidders.Add(b.Bidder), Is.True, "never two offers from one bidder");
                    Assert.That(b.TermYears, Is.InRange(1, 99));
                    Assert.That(b.MarginBp, Is.GreaterThanOrEqualTo(0));
                    termsSeen.Add(b.TermYears);
                    if (i == 0) continue;
                    ConcessionBid before = offers[i - 1];
                    Assert.That(b.TermYears, Is.GreaterThan(before.TermYears), "shortest term first");
                    Assert.That(b.FeeCents(Built), Is.LessThan(before.FeeCents(Built)), "a longer deal is cheaper by the month");
                    Assert.That(b.TotalCents(Built), Is.GreaterThan(before.TotalCents(Built)), "and dearer in all");
                }

                Assert.That(offers.Exists(o => o.TermYears == Terms.ProjectTermYears), Is.True, "one bid on the ruleset's term");
            }

            Assert.That(two && three, Is.True, "sometimes two bid, sometimes three");
            Assert.That(termsSeen.Count, Is.GreaterThan(3), "the terms vary from site to site");
        }

        [Test]
        public void OnlyABidThatWasMadeIsOffered()
        {
            List<ConcessionBid> offers = ConcessionBids.Offers(Terms, ConcessionBids.Seed(7, "water.tower", 300, 300));
            ConcessionBid taken = offers[0];
            Assert.That(ConcessionBids.Offered(offers, taken), Is.True);
            Assert.That(ConcessionBids.Offered(offers, new ConcessionBid(taken.Bidder, taken.TermYears, taken.MarginBp - 50)), Is.False, "a better margin than offered");
            Assert.That(ConcessionBids.Offered(offers, new ConcessionBid(taken.Bidder, taken.TermYears + 1, taken.MarginBp)), Is.False);
            Assert.That(ConcessionBids.Offered(offers, default), Is.False);
            Assert.That(ConcessionBids.Cheapest(offers, Built).FeeCents(Built), Is.EqualTo(offers[offers.Count - 1].FeeCents(Built)), "the longest is the cheapest by the month");
        }

        [Test]
        public void AOneYearTermHasNoShorterDeal()
        {
            var terms = new ConcessionTerms { ProjectTermYears = 1, ProjectMarginBp = 1_000 };
            foreach (ulong seed in Seeds())
            {
                foreach (ConcessionBid b in ConcessionBids.Offers(terms, seed)) Assert.That(b.TermYears, Is.GreaterThanOrEqualTo(1));
            }
        }

        [Test]
        public void TheContractKeepsTheTermsOfTheBidTaken()
        {
            long signed = GameCalendar.ToMilliseconds(2026, 3, 10, 12);
            var bid = new ConcessionBid(4, 9, 2_500);
            ConcessionContract c = UtilityConcessions.SignProject(UtilityLayer.WaterDistribution, 77, Built, bid, Terms, signed);
            Assert.That(c.Bidder, Is.EqualTo(4));
            Assert.That(c.TermYears, Is.EqualTo(9));
            Assert.That(c.EndsMonth - c.SignedMonth, Is.EqualTo(9 * 12));
            Assert.That(c.FeeCents, Is.EqualTo(bid.FeeCents(Built)));
            Assert.That(c.CompensationBp, Is.EqualTo(Terms.CompensationBp), "the buy-back's compensation is the ruleset's");

            ConcessionContract plain = UtilityConcessions.SignProject(UtilityLayer.WaterDistribution, 77, Built, Terms, signed);
            Assert.That(plain.Bidder, Is.Zero, "the ruleset's own terms: none named");
            Assert.That(plain.TermYears, Is.EqualTo(15));
        }

        [Test]
        public void EveryBidderHasAName()
        {
            for (int b = 1; b <= ConcessionBids.BidderCount; b++) Assert.That(ConcessionBids.BidderName(b), Is.Not.Empty);
            Assert.That(ConcessionBids.BidderName(0), Is.EqualTo("A concessionaire"));
        }
    }
}
