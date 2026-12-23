using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A private telecom operator's customers and money (issue #1412): who
    /// subscribes at a price and a speed, what they pay and cost, its prices in
    /// a save, and a build taken back in its books.
    /// </summary>
    public class TelecomOperatorsTests
    {
        const string Id = "private";
        static readonly TelecomOperatorRules Rules = new TelecomOperatorRules();

        [Test]
        public void TheOwnerKeyIsKnownToGovernanceFiles()
        {
            Assert.That(Owners.TelecomOperator(Id), Is.EqualTo("telecom_operator:private"));
            Assert.That(Owners.IsWellFormed("telecom_operator:private"), Is.True);
            Assert.That(Owners.IsWellFormed("telecom_operator:*"), Is.True);
        }

        [Test]
        public void TakeUpFallsAsThePriceRises()
        {
            Assert.That(TelecomSubscribers.TakeUpBp(6_000, 3_000, 3_000, 8_000), Is.EqualTo(6_000), "the customary price");
            Assert.That(TelecomSubscribers.TakeUpBp(6_000, 6_000, 3_000, 8_000), Is.EqualTo(1_200), "twice it: four fifths lost");
            Assert.That(TelecomSubscribers.TakeUpBp(6_000, 1_500, 3_000, 8_000), Is.EqualTo(8_400), "half of it");
            Assert.That(TelecomSubscribers.TakeUpBp(6_000, 9_000, 3_000, 8_000), Is.Zero, "nobody at three times it");
            Assert.That(TelecomSubscribers.TakeUpBp(9_000, 0, 1_200, 8_000), Is.EqualTo(10_000), "never more than everybody");
        }

        [Test]
        public void ASlowCellKeepsOnlySomeOfItsSubscribers()
        {
            // A tenth of the 100 Mbit/s expected at home satisfies a phone.
            Assert.That(TelecomSubscribers.QualityBp(10_000, 100_000, Rules), Is.EqualTo(10_000));
            Assert.That(TelecomSubscribers.QualityBp(50_000, 100_000, Rules), Is.EqualTo(10_000));
            Assert.That(TelecomSubscribers.QualityBp(5_000, 100_000, Rules), Is.EqualTo(7_000));
            Assert.That(TelecomSubscribers.QualityBp(0, 100_000, Rules), Is.EqualTo(4_000));
        }

        [Test]
        public void AMonthAddsUpWhatSubscribersPayAndCost()
        {
            var block = new TelecomCustomer
            {
                FibreOperator = Id, Premises = 10, MobileOperator = Id, PhonesMilli = TelecomSubscribers.PhonesMilli(10, 1000, Rules), QualityBp = 10_000,
            };
            Assert.That(block.PhonesMilli, Is.EqualTo(20_000), "two phones a home");

            var month = new TelecomOperatorMonth();
            month.Add(block, Id, Rules.CustomaryPrices, Rules);
            Assert.That(month.FibreMilli, Is.EqualTo(6_000));
            Assert.That(month.MobileMilli, Is.EqualTo(18_000));
            Assert.That(month.BillingCents, Is.EqualTo(6 * 3_000 + 18 * 1_200));
            Assert.That(month.ServiceCents(Rules), Is.EqualTo(6 * 700 + 18 * 400));
            Assert.That(TelecomSubscribers.BillCents(block, new TelecomOperators(), Rules), Is.EqualTo(month.BillingCents), "the building pays what the operator books");

            var other = new TelecomOperatorMonth();
            other.Add(block, "another", Rules.CustomaryPrices, Rules);
            Assert.That(other.BillingCents, Is.Zero);
        }

        [Test]
        public void NobodyIsBilledWhereNoPrivateOperatorServes()
        {
            Assert.That(TelecomSubscribers.BillCents(new TelecomCustomer { Premises = 20, PhonesMilli = 40_000 }, new TelecomOperators(), Rules), Is.Zero);
            Assert.That(new UtilityBill { WaterCents = 100 }.TotalCents, Is.EqualTo(100));
        }

        [Test]
        public void ABillsTelecomPartIsNeverTheCitys()
        {
            var bill = new UtilityBill { WaterCents = 100, TelecomCents = 900, CityLines = byte.MaxValue };
            Assert.That(bill.TotalCents, Is.EqualTo(1_000));
            Assert.That(bill.CityCents, Is.EqualTo(100));
        }

        [Test]
        public void PricesStayWithinTheRulesAndSurviveASave()
        {
            var operators = new TelecomOperators();
            Assert.That(operators.PricesOf(Id, Rules).FibreCents, Is.EqualTo(3_000), "the customary price until it sets one");
            Assert.That(TelecomOperators.Allowed(new TelecomPrices(9_000, 3_600), Rules), Is.True);
            Assert.That(TelecomOperators.Allowed(new TelecomPrices(9_001, 0), Rules), Is.False);
            Assert.That(TelecomOperators.Allowed(new TelecomPrices(0, -1), Rules), Is.False);

            operators.SetPrices(Id, new TelecomPrices(2_500, 900));
            using var stream = new MemoryStream();
            operators.Write(new BinaryWriter(stream));
            stream.Position = 0;
            TelecomOperators read = TelecomOperators.Read(new BinaryReader(stream));
            Assert.That(read.PricesOf(Id, Rules).FibreCents, Is.EqualTo(2_500));
            Assert.That(read.PricesOf(Id, Rules).MobileCents, Is.EqualTo(900));

            read.Forget(Id);
            Assert.That(read.PricesOf(Id, Rules).MobileCents, Is.EqualTo(1_200));
        }

        [Test]
        public void ABadSaveIsRefused()
        {
            using var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(1);
            w.Write(Id);
            w.Write(-5L);
            w.Write(0L);
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => TelecomOperators.Read(new BinaryReader(stream)));
        }

        [Test]
        public void AnUndoneBuildGivesTheCompanyItsMoneyBack()
        {
            var accounts = new CompanyAccounts();
            accounts.Book("telecom", 1_000, 10, CompanyMoney.Works, 600);
            accounts.Refund("telecom", 10, CompanyMoney.Works, 600);
            Assert.That(accounts.Of("telecom").CashCents, Is.EqualTo(1_000));
            Assert.That(accounts.Of("telecom").Of(10)[CompanyMoney.Works], Is.Zero);

            accounts.Book("telecom", 1_000, 10, CompanyMoney.Works, 600);
            accounts.Refund("telecom", 11, CompanyMoney.Works, 600);
            Assert.That(accounts.Of("telecom").CashCents, Is.EqualTo(1_000), "across a month's end too");
            Assert.That(accounts.Of("telecom").Of(11)[CompanyMoney.Sales], Is.EqualTo(600));
        }
    }
}
