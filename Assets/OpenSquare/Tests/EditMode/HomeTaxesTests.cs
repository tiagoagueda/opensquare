using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>The property tax on homes (issue #1781): who bears it on a rented one, and that it reaches the budget.</summary>
    public class HomeTaxesTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static TaxRate Tax(HomeTaxPayer payer, int rateBp = 40) => new TaxRate
        {
            Id = "homes", Base = TaxBase.Property, Scope = PropertyScope.Homes, RateBp = rateBp, MaxRateBp = 200, MunicipalShareBp = 10_000, RentedHomePayer = payer,
        };

        /// <summary>240,000 a home at 0.4 % is 960 a year, 80 a month.</summary>
        const long Value = 240_000_00, Month = 80_00;

        [TestCase(HomeTaxPayer.Owner, 0, Month)]
        [TestCase(HomeTaxPayer.Shared, Month / 2, Month / 2)]
        [TestCase(HomeTaxPayer.Resident, Month, 0)]
        public void TheRulesShareTheTaxOfARentedHome(HomeTaxPayer payer, long tenant, long owner)
        {
            var rules = new FixedFiscalRules();
            TaxRate tax = Tax(payer);
            Assert.That(HomeTaxes.HouseholdDue(rules, tax, Value, false, 0), Is.EqualTo(tenant));
            Assert.That(HomeTaxes.OwnerDue(rules, tax, new LetHomes { Let = 3, HomeValueCents = Value }), Is.EqualTo(3 * owner));
            Assert.That(HomeTaxes.HouseholdDue(rules, tax, Value, true, 0), Is.EqualTo(Month), "who owns its home pays it all");
            Assert.That(HomeTaxes.OwnerDue(rules, tax, new LetHomes { Empty = 2, HomeValueCents = Value }), Is.EqualTo(2 * Month), "an empty home is its owner's to pay");
            Assert.That(HomeTaxes.HouseholdDue(rules, tax, 0, true, 0), Is.EqualTo(0), "a home that pays none");
        }

        sealed class Landlords : IHomeOwners
        {
            public long Paid;

            public void GetLetHomes(List<LetHomes> into)
            {
                into.Add(new LetHomes { Id = 7, Position = new MapPoint(0, 0), Let = 10, Empty = 2, HomeValueCents = Value });
            }

            public void Charge(int id, long cents)
            {
                Assert.That(id, Is.EqualTo(7));
                Paid += cents;
            }
        }

        static (long budget, long landlords) AMonth(HomeTaxPayer payer, int rateBp)
        {
            var rules = new FixedFiscalRules { TaxList = new List<TaxRate> { Tax(payer, rateBp) } };
            var owners = new Landlords();
            var services = new EconomyServices { Households = new NoHouseholds(), Sites = new VirtualSites(), HomeOwners = owners };
            var w = new EconomyWorld(new GoodsCatalog(), rules, services, 3, Start);
            for (int h = 1; h <= 24 * 32; h++) w.Step(Start + h * EconomyMath.MsPerHour);
            return (w.Budget.History.Last().Income.TryGetValue("tax:homes", out long cents) ? cents : 0, owners.Paid);
        }

        [Test]
        public void WhatOwnersPayReachesTheBudgetAndGrowsWithTheRate()
        {
            (long budget, long landlords) = AMonth(HomeTaxPayer.Owner, 40);
            Assert.That(landlords, Is.EqualTo(12 * Month));
            Assert.That(budget, Is.EqualTo(landlords));
            Assert.That(AMonth(HomeTaxPayer.Owner, 80).budget, Is.EqualTo(2 * budget));
            Assert.That(AMonth(HomeTaxPayer.Resident, 40).budget, Is.EqualTo(2 * Month), "only the empty homes are the owner's then");
        }

        /// <summary>One household in a home of its own.</summary>
        sealed class OneOwner : IHouseholdDirectory
        {
            public long TaxPaid;

            public int Population => 1;
            public void GetHouseholds(List<HouseholdView> into) => into.Add(new HouseholdView { Id = 1, HomeAssessedValueCents = Value, OwnsHome = true });
            public void GetJobSeekers(List<JobSeeker> into) { }
            public void Credit(int householdId, long cents, MoneyReason reason) { }
            public void TakeLeavers(List<JobLeaver> into) { }
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents) { }

            public bool TryDebit(int householdId, long cents, MoneyReason reason)
            {
                if (reason == MoneyReason.Tax) TaxPaid += cents;
                return true;
            }
        }

        /// <summary>Issues #1781 and #1786 together: the household, the landlord and the voter all go by the rate the month began with.</summary>
        [Test]
        public void ARateRaisedInAMonthCountsFromTheNext()
        {
            var household = new OneOwner();
            var landlords = new Landlords();
            var services = new EconomyServices { Households = household, Sites = new VirtualSites(), HomeOwners = landlords };
            var w = new EconomyWorld(new GoodsCatalog(), new FixedFiscalRules { TaxList = new List<TaxRate> { Tax(HomeTaxPayer.Owner) } }, services, 3, Start);
            int hour = 0;

            void PaidByTheNextMonthEnd(long ofHousehold, long ofLandlords, string why)
            {
                household.TaxPaid = 0;
                landlords.Paid = 0;
                int closed = w.Budget.History.Count;
                for (int i = 0; i < 24 * 32 && w.Budget.History.Count == closed; i++) w.Step(Start + ++hour * EconomyMath.MsPerHour);
                Assert.That(w.Budget.History.Count, Is.EqualTo(closed + 1));
                Assert.That(household.TaxPaid, Is.EqualTo(ofHousehold), why);
                Assert.That(landlords.Paid, Is.EqualTo(ofLandlords), why);
            }

            PaidByTheNextMonthEnd(Month, 12 * Month, "the first month");
            Assert.That(w.Budget.SetTaxRate("homes", 80), Is.Null);
            HouseholdView own = new HouseholdView { HomeAssessedValueCents = Value, OwnsHome = true };
            Assert.That(new LocalTaxBill(w.Budget).OnHome(own), Is.EqualTo(Month), "voters feel what they pay now");
            PaidByTheNextMonthEnd(Month, 12 * Month, "the month it was raised in");
            Assert.That(new LocalTaxBill(w.Budget).OnHome(own), Is.EqualTo(2 * Month));
            PaidByTheNextMonthEnd(2 * Month, 24 * Month, "the month after");
        }

        [Test]
        public void VotersCountWhatTheyPayOnTheirHome()
        {
            HouseholdView own = new HouseholdView { HomeAssessedValueCents = Value, OwnsHome = true };
            HouseholdView rents = new HouseholdView { HomeAssessedValueCents = Value };
            LocalTaxBill Bill(HomeTaxPayer payer) => new LocalTaxBill(new MunicipalBudget(new FixedFiscalRules { TaxList = new List<TaxRate> { Tax(payer) } }, Start));
            Assert.That(Bill(HomeTaxPayer.Owner).OnHome(own), Is.EqualTo(Month));
            Assert.That(Bill(HomeTaxPayer.Owner).OnHome(rents), Is.EqualTo(0));
            Assert.That(Bill(HomeTaxPayer.Shared).OnHome(rents), Is.EqualTo(Month / 2));
            Assert.That(new LocalTaxBill(null).OnHome(own), Is.EqualTo(0));
        }
    }
}
