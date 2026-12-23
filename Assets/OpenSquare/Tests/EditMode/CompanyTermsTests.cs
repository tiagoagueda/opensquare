using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>What a played company agreed and decided (issue #1412): a line's contract and how far from it the company may run, its rules for worn vehicles, its standing bids, and saving them.</summary>
    public class CompanyTermsTests
    {
        const int Third = TransitOperator.DefaultServiceMarginBp;

        static LineTerms Terms(Timetable t, int buses = 6) => new LineTerms { OperatorId = "concession", Timetable = t, Buses = buses };

        [Test]
        public void AHeadwayMovesWithinTheMarginOnly()
        {
            Assert.That(LineTerms.Range(1_200, Third), Is.EqualTo((800, 1_600)), "20 minutes: from 13:20 to 26:40");
            Assert.That(LineTerms.Range(1_200, 0), Is.EqualTo((1_200, 1_200)), "no margin: the contract's");
            Assert.That(LineTerms.Range(0, Third), Is.EqualTo((0, 0)), "no service in the contract, none to add");
            Assert.That(LineTerms.Range(60, Third).shortest, Is.EqualTo(60), "never under a minute");

            LineTerms terms = Terms(Timetable.Every(1_200));
            Assert.That(terms.Allows(Timetable.Every(1_200), 0), Is.True);
            Assert.That(terms.Allows(Timetable.Every(800), Third), Is.True);
            Assert.That(terms.Allows(Timetable.Every(799), Third), Is.False);
            Assert.That(terms.Allows(Timetable.Every(1_600), Third), Is.True);
            Assert.That(terms.Allows(Timetable.Every(1_601), Third), Is.False);
        }

        [Test]
        public void TheHoursAreTheTowns()
        {
            LineTerms terms = Terms(Timetable.Every(1_200)); // 6:00 to midnight, every day
            Timetable late = Timetable.Every(1_200);
            late.SetPeriods(ServiceDay.Weekday, new[] { new ServicePeriod(7 * 60, 24 * 60, 1_200) });
            Assert.That(terms.Allows(late, Third), Is.False, "it starts an hour later");

            Timetable early = Timetable.Every(1_200);
            early.SetPeriods(ServiceDay.Sunday, new[] { new ServicePeriod(5 * 60, 24 * 60, 1_200) });
            Assert.That(terms.Allows(early, Third), Is.False, "nor may it add hours the town did not ask for");

            Timetable split = Timetable.Every(1_200);
            split.SetPeriods(ServiceDay.Weekday, new[] { new ServicePeriod(6 * 60, 10 * 60, 900), new ServicePeriod(10 * 60, 24 * 60, 1_500) });
            Assert.That(terms.Allows(split, Third), Is.True, "how the day is split is its own");

            split.SetPeriods(ServiceDay.Saturday, new ServicePeriod[0]);
            Assert.That(terms.Allows(split, Third), Is.False, "no Saturday service");
        }

        [Test]
        public void VehiclesComeOffWithinTheMargin()
        {
            Assert.That(LineTerms.FewestBuses(6, Third), Is.EqualTo(4));
            Assert.That(LineTerms.FewestBuses(1, Third), Is.EqualTo(1));
            Assert.That(LineTerms.FewestBuses(5, 0), Is.EqualTo(5));
            Assert.That(LineTerms.FewestBuses(5, 10_000), Is.EqualTo(1), "a line keeps one");
        }

        [Test]
        public void TermsHoldForTheOperatorTheyWereAgreedWith()
        {
            var terms = new CompanyTerms();
            Timetable agreed = Timetable.Every(1_200);
            terms.SetLine(4, "concession", agreed, 6);
            agreed.SetAllDays(new[] { new ServicePeriod(0, 60, 600) });
            Assert.That(terms.Line(4, "concession").Timetable.SameAs(Timetable.Every(1_200)), Is.True, "a copy");
            Assert.That(terms.Line(4, "other"), Is.Null);
            Assert.That(terms.Line(5, "concession"), Is.Null);
            int revision = terms.Revision;
            terms.ForgetLine(5);
            Assert.That(terms.Revision, Is.EqualTo(revision), "nothing forgotten");
            terms.ForgetLine(4);
            Assert.That(terms.Line(4, "concession"), Is.Null);
            Assert.That(terms.Revision, Is.GreaterThan(revision));
        }

        [Test]
        public void EachOperatorHasItsOwnRenewals()
        {
            var terms = new CompanyTerms();
            terms.SetRenewal("b", "bus.city", "bus.articulated");
            terms.SetRenewal("a", "bus.city", "bus.city");
            Assert.That(terms.RenewingOperators.ToArray(), Is.EqualTo(new[] { "a", "b" }), "in order, whatever order they were set in");
            Assert.That(terms.RenewalsOf("b")["bus.city"], Is.EqualTo("bus.articulated"));
            Assert.That(terms.RenewalsOf("c"), Is.Empty);
            Assert.That(terms.RenewalsOf(null), Is.Empty);
            terms.SetRenewal("a", "bus.city", null);
            Assert.That(terms.RenewingOperators.ToArray(), Is.EqualTo(new[] { "b" }));
        }

        [Test]
        public void ABidStandsUntilWithdrawn()
        {
            var terms = new CompanyTerms();
            Assert.That(terms.BidOn("water_sources"), Is.Null);
            terms.SetBid("water_sources", new ProjectBidTerms { TermYears = 12, MarginBp = 3_000 });
            Assert.That(terms.BidOn("water_sources").Value.TermYears, Is.EqualTo(12));
            terms.SetBid("water_sources", new ProjectBidTerms { TermYears = 0, MarginBp = 3_000 });
            Assert.That(terms.BidOn("water_sources").Value.TermYears, Is.EqualTo(12), "no such term: the old bid stands");
            terms.SetBid("water_sources", null);
            Assert.That(terms.BidOn("water_sources"), Is.Null);
        }

        static byte[] Saved(CompanyTerms terms)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true)) terms.Write(w);
            return stream.ToArray();
        }

        static CompanyTerms Loaded(byte[] bytes) => CompanyTerms.Read(new BinaryReader(new MemoryStream(bytes)));

        [Test]
        public void TheySurviveSavingAndRefuseWhatNoGameWrites()
        {
            var terms = new CompanyTerms();
            terms.SetLine(4, "concession", Timetable.Preset(TimetablePreset.Suburban), 6);
            terms.SetRenewal("concession", "bus.city", "bus.articulated");
            terms.SetBid("water_sources", new ProjectBidTerms { TermYears = 12, MarginBp = 3_000 });
            byte[] bytes = Saved(terms);
            CompanyTerms read = Loaded(bytes);
            LineTerms line = read.Line(4, "concession");
            Assert.That(line.Buses, Is.EqualTo(6));
            Assert.That(line.Timetable.SameAs(Timetable.Preset(TimetablePreset.Suburban)), Is.True);
            Assert.That(read.RenewalsOf("concession")["bus.city"], Is.EqualTo("bus.articulated"));
            Assert.That(read.BidOn("water_sources").Value.MarginBp, Is.EqualTo(3_000));
            Assert.That(Saved(read), Is.EqualTo(bytes), "the same bytes again");

            byte[] newer = (byte[])bytes.Clone();
            newer[0] = CompanyTerms.Layout + 1;
            Assert.Throws<InvalidDataException>(() => Loaded(newer));
            byte[] many = { CompanyTerms.Layout, 0xFF, 0xFF, 0xFF, 0x7F };
            Assert.Throws<InvalidDataException>(() => Loaded(many), "a count no game has");
        }
    }
}
