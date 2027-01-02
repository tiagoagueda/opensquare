using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a freighter pays an airport (issue #1421, docs/AVIATION.md "Money"): its landing and its
    /// handling by the tonnes it can carry, and nothing for passengers. It was billed as an airliner of its length.
    /// </summary>
    public class FreighterChargesTests
    {
        [SetUp, TearDown]
        public void Reset() => AerodromeRules.Set(null, null);

        static Aircraft Plane(Airport a, int seats, double tonnes) => new Aircraft
        {
            AirfieldId = a.Number, Type = new AircraftType { Seats = seats, CargoTonnes = tonnes, Length = 63.8, Wingspan = 60.3 },
        };

        static (AirportBook book, Airport a, MunicipalBudget budget) City(AirportOwnership ownership = AirportOwnership.City)
        {
            Airport a = AirportCargoTests.Field();
            a.Plan.Ownership = ownership;
            var book = new AirportBook();
            book.Add(a);
            return (book, a, new MunicipalBudget(new FixedFiscalRules(), GameCalendar.DefaultStartMs));
        }

        static long Income(MunicipalBudget budget, string line) => budget.Current.Income.TryGetValue(line, out long cents) ? cents : 0;

        [Test]
        public void AFreighterPaysByTheTonneAndNothingForPassengers()
        {
            (AirportBook book, Airport a, MunicipalBudget budget) = City();
            Aircraft plane = Plane(a, 0, 100);
            Assert.That(plane.Type.Design.Freighter, Is.True);
            AirportCharges.Book(book, budget, plane, AirportCharges.OneFlight);
            Assert.That(Income(budget, AirportCharges.LandingLine), Is.EqualTo(100 * 25 * 100L), "€25 a tonne");
            Assert.That(budget.Current.Income.ContainsKey(AirportCharges.PassengerLine), Is.False);
            Assert.That(Income(budget, AirportCharges.RetailLine) + Income(budget, AirportCharges.ParkingLine), Is.EqualTo(0));
            Assert.That(Income(budget, AirportHandling.FeeLine), Is.EqualTo(100 * 20 * 100L), "€20 a tonne to the airport company");
        }

        [Test]
        public void AConcessionPassesOnItsShareOfTheTonnesToo()
        {
            (AirportBook book, Airport a, MunicipalBudget budget) = City(AirportOwnership.Concession);
            AirportCharges.Book(book, budget, Plane(a, 0, 100), AirportCharges.OneFlight);
            AerodromeRules r = AerodromeRules.Current;
            Assert.That(Income(budget, AirportCharges.ConcessionLine), Is.EqualTo((250_000L + 200_000L) * r.ConcessionFeeBp / 10_000).Within(1));
            Assert.That(Income(budget, AirportCharges.LandingLine), Is.EqualTo(0));
        }

        [Test]
        public void ThePriceIsTheRulesAndThePlanesPayload()
        {
            (AirportBook _, Airport a, MunicipalBudget _) = City();
            Aircraft small = Plane(a, 0, 22);
            Assert.That(AirportCharges.FreighterLandingCents(small.Type.Design), Is.EqualTo(55_000));
            var dear = new AerodromeRules();
            dear.Cargo.FreighterLandingEurT = 40;
            dear.Cargo.FreighterHandlingEurT = 10;
            Assert.That((AirportCharges.FreighterLandingCents(small.Type.Design, dear), AirportHandling.FreighterFeeCents(small.Type.Design, dear)), Is.EqualTo((88_000L, 22_000L)));
        }

        [Test]
        public void AnAirlinerPaysAsBefore()
        {
            (AirportBook book, Airport a, MunicipalBudget budget) = City();
            Aircraft plane = Plane(a, 300, 0);
            int seats = Airports.AircraftOfLength(plane.Type.Length).Seats;
            (long landing, long passengers) = Airports.LandingCharges(a.Type, seats);
            AirportCharges.Book(book, budget, plane, AirportCharges.OneFlight);
            Assert.That((Income(budget, AirportCharges.LandingLine), Income(budget, AirportCharges.PassengerLine)), Is.EqualTo((landing, passengers)));
            Assert.That(Income(budget, AirportHandling.FeeLine), Is.EqualTo(AirportHandling.FeeCents(300, true, AerodromeRules.Current)));
        }
    }
}
