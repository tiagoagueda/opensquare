using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Fare checks of monorail, ferry, cable car and funicular lines (#1554).</summary>
    public class MoverFareChecksTests
    {
        [Test]
        public void ANewLineTakesItsRegionsDefaultThatItsCrewCanDo()
        {
            var rules = new FareCheckRules();
            Assert.That(MoverFareChecks.Default(TransitMode.Ferry, true, false, rules), Is.EqualTo(LineFareCheck.Gates));
            Assert.That(MoverFareChecks.Default(TransitMode.Funicular, true, true, rules), Is.EqualTo(LineFareCheck.FrontDoor), "in the street there is no station for gates");
            rules.Set(TransitMode.Monorail, LineFareCheck.FrontDoor);
            Assert.That(MoverFareChecks.Default(TransitMode.Monorail, true, false, rules), Is.EqualTo(LineFareCheck.FrontDoor));
            Assert.That(MoverFareChecks.Default(TransitMode.Monorail, false, false, rules), Is.EqualTo(LineFareCheck.AllDoors), "driverless");
            Assert.That(MoverFareChecks.Refusal(LineFareCheck.FrontDoor, false), Is.EqualTo(MoverFareChecks.NoCrew));
            Assert.That(MoverFareChecks.Refusal(LineFareCheck.FrontDoor, true), Is.Null);
            Assert.That(MoverFareChecks.Refusal(LineFareCheck.Legacy, true), Is.Not.Null);
        }

        [Test]
        public void EvasionGoesByTheStationsOwnGatesWhereThePlayerPutAny()
        {
            var rules = new FareCheckRules();
            Assert.That(MoverFareChecks.EvasionBp(LineFareCheck.Legacy, null, rules), Is.Zero, "a line of an older save");
            Assert.That(MoverFareChecks.EvasionBp(LineFareCheck.Gates, null, rules), Is.EqualTo(rules.EvasionGatesBp), "stations come fitted");
            var bare = new StopFareEquipment(false, false);
            Assert.That(MoverFareChecks.EvasionBp(LineFareCheck.Gates, new[] { bare, bare }, rules), Is.EqualTo(rules.EvasionGatesBp));
            var open = new StopFareEquipment(true, false, gatesChecked: false);
            Assert.That(MoverFareChecks.EvasionBp(LineFareCheck.Gates, new[] { bare, open }, rules),
                Is.EqualTo(rules.EvasionGatesBp + StationStaffing.EvasionBonusBp / 2), "open gates at one of two");
            var validators = new StopFareEquipment(false, true);
            Assert.That(MoverFareChecks.EvasionBp(LineFareCheck.Gates, new[] { validators }, rules), Is.EqualTo(rules.EvasionUncheckedBp), "validators are not gates");
        }

        [Test]
        public void ValidatorsOnBoardCostByTheDoor()
        {
            long one = FareChecks.ValidatorYearlyCents(LineFareCheck.FrontDoor, 1, new PriceFactors(), StationPartCosts.Default());
            Assert.That(one, Is.GreaterThan(0));
            long Cost(LineFareCheck c, TransitMode mode, int vehicles, int cars) => MoverFareChecks.YearlyCents(c, mode, vehicles, cars, new PriceFactors(), StationPartCosts.Default());
            Assert.That(Cost(LineFareCheck.Gates, TransitMode.Ferry, 3, 1), Is.Zero);
            Assert.That(Cost(LineFareCheck.FrontDoor, TransitMode.Ferry, 3, 1), Is.EqualTo(3 * one));
            Assert.That(Cost(LineFareCheck.AllDoors, TransitMode.CableCar, 20, 1), Is.EqualTo(20 * one), "a cabin has one door");
            Assert.That(Cost(LineFareCheck.AllDoors, TransitMode.Monorail, 2, 4),
                Is.EqualTo(2 * FareChecks.ValidatorYearlyCents(LineFareCheck.AllDoors, 8, new PriceFactors(), StationPartCosts.Default())));
        }
    }
}
