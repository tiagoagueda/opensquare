using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The taxes of homes on a neighbour's land, handed over to it at month end (issues #576, #1781 and #1786): exactly
    /// what was collected, also when a rate, a fee or a district's change was set in the middle of the month.
    /// </summary>
    public class NeighbourHandOverTests
    {
        const byte North = 2;
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        /// <summary>240,000 a home at 0.4 % is 960 a year, 80 a month.</summary>
        const long Value = 240_000_00, Month = 80_00;

        static FixedFiscalRules Rules() => new FixedFiscalRules
        {
            TaxList = new List<TaxRate> { new TaxRate { Id = "homes", Base = TaxBase.Property, Scope = PropertyScope.Homes, RateBp = 40, MaxRateBp = 200, MunicipalShareBp = 10_000 } },
        };

        static readonly HouseholdView Own = new HouseholdView { Id = 1, Home = new MapPoint(500, 0), HomeAssessedValueCents = Value, OwnsHome = true };

        /// <summary>One household in a home of its own, in district 1 on the neighbour's land.</summary>
        sealed class OneOwner : IHouseholdDirectory
        {
            public int Population => 1;
            public void GetHouseholds(List<HouseholdView> into) => into.Add(Own);
            public void GetJobSeekers(List<JobSeeker> into) { }
            public void Credit(int householdId, long cents, MoneyReason reason) { }
            public bool TryDebit(int householdId, long cents, MoneyReason reason) => true;
            public void TakeLeavers(List<JobLeaver> into) { }
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents) { }
        }

        /// <summary>A building of the neighbour's land in district 1, and one of the town's.</summary>
        sealed class Landlords : IHomeOwners
        {
            public readonly Dictionary<int, long> Paid = new Dictionary<int, long> { [7] = 0, [8] = 0 };

            public void GetLetHomes(List<LetHomes> into)
            {
                into.Add(new LetHomes { Id = 7, Position = new MapPoint(600, 0), Let = 10, Empty = 2, HomeValueCents = Value });
                into.Add(new LetHomes { Id = 8, Position = new MapPoint(-600, 0), Let = 1, HomeValueCents = Value });
            }

            public void Charge(int id, long cents) => Paid[id] += cents;
        }

        /// <summary>District 1 east of the origin, with a change to the property tax set by hand.</summary>
        sealed class Districts : ITaxZones
        {
            public int Percent;

            public byte DistrictAt(MapPoint where) => where.X > 0 ? (byte)1 : (byte)0;
            public int PropertyRateBp(in TaxRate tax, MapPoint where) => DistrictAt(where) == 1 ? tax.RateBp * (100 + Percent) / 100 : tax.RateBp;

            public void GetPropertyTaxChanges(SortedDictionary<byte, int> into)
            {
                if (Percent != 0) into[1] = Percent;
            }
        }

        static byte TerritoryAt(MapPoint at) => at.X > 0 ? North : (byte)1;

        sealed class Town
        {
            public readonly Landlords Owners = new Landlords();
            public readonly Districts Zones = new Districts();
            public readonly EconomyWorld World;
            int m_Hour;

            public Town()
            {
                var services = new EconomyServices { Households = new OneOwner(), Sites = new VirtualSites(), HomeOwners = Owners, TaxZones = Zones };
                World = new EconomyWorld(new GoodsCatalog(), Rules(), services, 3, Start);
            }

            public void Hours(int hours)
            {
                for (int i = 0; i < hours; i++) World.Step(Start + ++m_Hour * EconomyMath.MsPerHour);
            }

            public void ToMonthEnd()
            {
                int closed = World.Budget.History.Count;
                while (World.Budget.History.Count == closed) Hours(1);
            }

            public long Income(string line) => World.Budget.History.Last().Income.TryGetValue(line, out long cents) ? cents : 0;
        }

        [Test]
        public void WhatIsHandedOverIsWhatTheClosedMonthCollected()
        {
            var town = new Town();
            town.ToMonthEnd();
            town.Hours(24 * 10);
            Assert.That(town.World.Budget.SetTaxRate("homes", 80), Is.Null);
            Assert.That(town.World.Budget.SetFee("waste", 30_00), Is.Null);
            town.Zones.Percent = 50;

            foreach (long times in new long[] { 1, 3 }) // the month they were set in, and the next: twice the rate and half as much again
            {
                town.ToMonthEnd();
                var bill = new LocalTaxBill(town.World.Budget, town.Zones, closedMonth: true);
                Assert.That(bill.For(new VoterMember[0]), Is.EqualTo(town.Income("fee:waste")), "the fee");
                Assert.That(town.Income("fee:waste"), Is.EqualTo(times == 1 ? 8_00 : 30_00));
                Assert.That(bill.OnHome(Own), Is.EqualTo(times * Month));
                Assert.That(town.World.ChargedLetHomes.Count, Is.EqualTo(2));
                Assert.That(bill.OnHome(Own) + town.World.ChargedLetHomes.Sum(let => bill.OnLetHomes(let)), Is.EqualTo(town.Income("tax:homes")), "the tax on homes");
            }
        }

        [Test]
        public void LandlordsPayTheNeighbourTheirHomesStandIn()
        {
            var town = new Town();
            town.ToMonthEnd();
            Assert.That(town.World.Budget.SetTaxRate("homes", 80), Is.Null);
            var north = new MunicipalBudget(Rules(), Start);
            Assert.That(north.SetTaxRate("homes", 20), Is.Null);
            town.ToMonthEnd();
            long before = town.Owners.Paid[7], other = town.Owners.Paid[8];

            var home = new LocalTaxBill(town.World.Budget, town.Zones, closedMonth: true);
            var bills = new Dictionary<byte, LocalTaxBill> { [North] = new LocalTaxBill(north) };
            var paid = new SortedDictionary<byte, long>();
            var owed = new SortedDictionary<byte, long>();
            NeighbourLandlords.Settle(town.World.ChargedLetHomes, town.Owners, home, bills, TerritoryAt, paid, owed);

            Assert.That(paid.Keys, Is.EqualTo(new[] { North }));
            Assert.That(paid[North], Is.EqualTo(12 * Month), "what the town took, at the closed month's rate");
            Assert.That(owed[North], Is.EqualTo(6 * Month), "at the neighbour's own rate");
            Assert.That(town.Owners.Paid[7] - before, Is.EqualTo(owed[North] - paid[North]), "the owner has the difference: no money made or lost");
            Assert.That(town.Owners.Paid[8], Is.EqualTo(other), "a building in the town is the town's");
        }

        /// <summary>Issue #1786: putting the policy in force for the last hour of a month is worth nothing, also after a load.</summary>
        [Test]
        public void ADistrictsChangeCountsFromTheNextMonth()
        {
            var town = new Town();
            MunicipalBudget budget = town.World.Budget;
            TaxRate Tax() => budget.MonthlyTaxesOn(TaxBase.Property).Single();
            town.Zones.Percent = 25;
            Assert.That(budget.ChargedPropertyRateBp(Tax(), Own.Home, town.Zones), Is.EqualTo(50), "a new town's first counts at once");
            town.ToMonthEnd();
            town.Zones.Percent = 50;
            Assert.That(budget.ChargedPropertyRateBp(Tax(), Own.Home, town.Zones), Is.EqualTo(50));
            Assert.That(budget.ChargedPropertyRateBp(Tax(), new MapPoint(-10, 0), town.Zones), Is.EqualTo(40), "outside the district, the town's rate");
            Assert.That(new LocalTaxBill(budget, town.Zones).OnHome(Own), Is.EqualTo(Month * 5 / 4), "voters feel what they pay");

            using var bytes = new MemoryStream();
            budget.WriteStanding(new BinaryWriter(bytes));
            bytes.Position = 0;
            var read = new MunicipalBudget(Rules(), Start);
            read.ReadStanding(new BinaryReader(bytes));
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length));
            Assert.That(read.ChargedPropertyRateBp(Tax(), Own.Home, town.Zones), Is.EqualTo(50), "as saved");

            town.ToMonthEnd();
            Assert.That(town.Income("tax:homes"), Is.EqualTo(13 * Month * 5 / 4 + Month));
            Assert.That(budget.ChargedPropertyRateBp(Tax(), Own.Home, town.Zones), Is.EqualTo(60));
        }
    }
}
