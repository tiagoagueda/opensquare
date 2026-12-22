using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Proposals keep their amounts and rates as values, written in the
    /// reader's language only when shown (#1018): the <c>politics</c> section
    /// is the same, byte for byte, whatever language the player has on. Plain
    /// C#; runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class PoliticsCultureTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public long MoneyCents => 0;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 700;
            public int TaxRateBp(string taxId) => 1_000;
        }

        static PoliticsServices Services() => new PoliticsServices { Voters = new StubVoters { Count = () => 40, Seed = 5 }, City = new City() };

        [TearDown]
        public void BackToEnglish() => Translations.Use(Translations.English, null);

        static PoliticsWorld Town(out Proposal loan)
        {
            var w = new PoliticsWorld(new SimpleRules(), Services(), 5, Start);
            w.StepDay(Start);
            int me = w.PlayerPartyId;
            loan = w.Submit(PlayerRequests.Loan(me, 1_234_567_00, 10, null));
            w.Submit(PlayerRequests.Fee(me, "waste", "Waste collection", 1_000, 1_250, null));
            w.Submit(PlayerRequests.BudgetShares(me, null, new[] { 2_550, 2_500, 2_450, 2_500 }, null));
            w.Submit(PlayerRequests.TransitFares(me, 150, 175, 4_000, null));
            w.Submit(new ProposalRequest
            {
                Kind = Decisions.TaxRate, Title = "Raise {0} to {1} %", SponsorParty = me,
                TitleArgs = new object[] { "Property tax", LocalText.Hundredths(1_250) },
            });
            return w;
        }

        static byte[] Save(PoliticsWorld w)
        {
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m)) w.Write(o);
            return m.ToArray();
        }

        static byte[] SavedIn(string language)
        {
            Translations.Use(language, new Dictionary<string, string>());
            return Save(Town(out _));
        }

        [Test]
        public void ThePoliticsSectionIsTheSameInEveryLanguage()
        {
            byte[] english = SavedIn(Translations.English);
            byte[] portuguese = SavedIn("pt-PT");
            Assert.That(portuguese, Is.EqualTo(english));
        }

        [Test]
        public void AmountsAndRatesAreWrittenInTheReadersLanguage()
        {
            Translations.Use(Translations.English, null);
            Assert.That(LocalText.Percent(1_250).ToString(), Is.EqualTo("12.5 %"));
            Assert.That(LocalText.Hundredths(1_250).ToString(), Is.EqualTo("12.5"));
            string englishMoney = LocalText.Money(1_234_567_00).ToString();
            Assert.That(englishMoney, Does.Contain("1,234,567"));

            Translations.Use("pt-PT", new Dictionary<string, string>());
            Assert.That(LocalText.Percent(1_250).ToString(), Is.EqualTo("12,5 %"));
            Assert.That(LocalText.Hundredths(1_250).ToString(), Is.EqualTo("12,5"));
            Assert.That(LocalText.Money(1_234_567_00).ToString(), Is.Not.EqualTo(englishMoney));
        }

        [Test]
        public void AProposalSavedWithFormattedTextKeepsItsText()
        {
            // A save from before #1018: the amount is already text in the language of the day.
            var w = new PoliticsWorld(new SimpleRules(), Services(), 5, Start);
            w.StepDay(Start);
            Proposal old = w.Submit(new ProposalRequest
            {
                Kind = Decisions.Loan, Title = "Take out a {1}-year loan of {0}", SponsorParty = w.PlayerPartyId,
                TitleArgs = new object[] { "12 000 €", 10 },
            });
            string before = old.Title.ToString();

            PoliticsWorld loaded;
            using (var r = new BinaryReader(new MemoryStream(Save(w)))) loaded = PoliticsWorld.Read(r, new SimpleRules(), Services());
            Assert.That(loaded.Proposal(old.Id).Title.ToString(), Is.EqualTo(before));
            Assert.That(before, Does.Contain("12 000 €"));
        }

        [Test]
        public void AValueComesBackFromASaveAsAValue()
        {
            PoliticsWorld w = Town(out Proposal loan);
            PoliticsWorld loaded;
            using (var r = new BinaryReader(new MemoryStream(Save(w)))) loaded = PoliticsWorld.Read(r, new SimpleRules(), Services());
            Assert.That(loaded.Proposal(loan.Id).Title.Args[0], Is.InstanceOf<LocalText>());
            Assert.That(Save(loaded), Is.EqualTo(Save(w)));
        }
    }
}
