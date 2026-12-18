using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Units coupled on a line (#933): a train whose model allows more than one
    /// unit runs as two or more coupled (<see cref="TransitVehicleCatalog.WithUnits"/>),
    /// under an id the line saves and <see cref="TransitVehicleCatalog.Type"/>
    /// resolves, with places, price and running costs for every unit, and only
    /// where every platform is as long as the whole train.
    /// </summary>
    public class CoupledUnitsTests
    {
        const string Pack = "core.vehicles-portugal";
        const string Unit = "pt-double-deck-emu";

        static string PackFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", Pack);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{Pack} not found");
            return null;
        }

        [TearDown]
        public void TearDown() => TransitVehicleCatalog.Refresh(null);

        [Test]
        public void TheBaseHighSpeedPairIsTheHighSpeedTrainsSecondUnit()
        {
            TransitVehicleType one = TransitVehicleCatalog.Type("highspeed.8car");
            TransitVehicleType two = TransitVehicleCatalog.Type("highspeed.8car.x2");
            Assert.That(two.UnitId, Is.EqualTo("highspeed.8car"));
            Assert.That(TransitVehicleCatalog.MaxUnits(one), Is.EqualTo(2));
            Assert.That(TransitVehicleCatalog.WithUnits(one, 2), Is.SameAs(two), "the saved id lines already run");
            Assert.That(TransitVehicleCatalog.WithUnits(two, 1), Is.SameAs(one));
            Assert.That(TransitVehicleCatalog.UnitOf(two), Is.SameAs(one));
            Assert.That(TransitVehicleCatalog.UnitsOf(two), Is.EqualTo(2));
            Assert.That(TransitVehicleCatalog.UnitsOf(one), Is.EqualTo(1));
            Assert.That(TransitVehicleCatalog.WithUnits(one, 3), Is.Null, "two at most");
            Assert.That(TransitVehicleCatalog.WithUnits(one, 0), Is.Null);
        }

        [Test]
        public void BusesAndTrainsThatNeverCoupleRunAlone()
        {
            TransitVehicleType bus = TransitVehicleCatalog.Type("bus.city");
            Assert.That(TransitVehicleCatalog.MaxUnits(bus), Is.EqualTo(1));
            Assert.That(TransitVehicleCatalog.WithUnits(bus, 2), Is.Null);
            Assert.That(TransitVehicleCatalog.WithUnits(bus, 1), Is.SameAs(bus));
            TransitVehicleType metro = TransitVehicleCatalog.Type("metro.4car");
            Assert.That(TransitVehicleCatalog.MaxUnits(metro), Is.EqualTo(1), "its model says nothing of coupling");
            Assert.That(TransitVehicleCatalog.Type("metro.4car*2"), Is.Null);
        }

        [Test]
        public void APackUnitRunsTwoCoupledUnderAnIdTheLineSaves()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            AssetCatalog catalog = AssetCatalog.Build(new[] { package });
            TransitVehicleCatalog.Refresh(catalog);
            TransitVehicleType one = TransitVehicleCatalog.Type(Unit);
            Assert.That(one, Is.Not.Null);
            Assert.That(one.Spec.MaxUnits, Is.EqualTo(2));
            Assert.That(TransitVehicleCatalog.MaxUnits(one), Is.EqualTo(2));
            Assert.That(TransitVehicleCatalog.Types.Any(t => t.Id.Contains(TransitVehicleCatalog.UnitsMark)), Is.False, "coupled trains are made when asked for, not listed");

            TransitVehicleType two = TransitVehicleCatalog.WithUnits(one, 2);
            Assert.That(two.Id, Is.EqualTo(Unit + "*2"));
            Assert.That(System.Text.Encoding.UTF8.GetByteCount(two.Id), Is.LessThanOrEqualTo(TransitVehicleCatalog.MaxIdBytes));
            Assert.That(TransitVehicleCatalog.Type(two.Id), Is.SameAs(two), "a saved line finds its train again");
            Assert.That(TransitVehicleCatalog.Type(Unit + "*3"), Is.Null, "more than the model allows");
            Assert.That(TransitVehicleCatalog.Type(Unit + "*02"), Is.Null, "one spelling only");
            Assert.That(TransitVehicleCatalog.Type(Unit + "*-2"), Is.Null);
            Assert.That(TransitVehicleCatalog.Type(Unit + "*1"), Is.Null);

            // Places, mass, price and running costs for both; one crew drives them.
            Assert.That(two.Units, Is.EqualTo(2));
            Assert.That(two.Cars, Is.EqualTo(2 * one.Cars));
            Assert.That(two.Seats, Is.EqualTo(2 * one.Seats));
            Assert.That(two.Capacity, Is.EqualTo(2 * one.Capacity));
            Assert.That(two.LengthMetres, Is.EqualTo(2 * one.LengthMetres).Within(1e-3f));
            Assert.That(two.PurchaseCents, Is.EqualTo(2 * one.PurchaseCents).Within(2));
            Assert.That(two.CostPerKmCents, Is.GreaterThan(one.CostPerKmCents));
            Assert.That(two.CostPerHourCents, Is.EqualTo(one.CostPerHourCents));
            Assert.That(two.Spec.GrossMassTonnes, Is.EqualTo(2 * one.Spec.GrossMassTonnes).Within(1e-6));
            Assert.That(two.MaxSpeedKmh, Is.EqualTo(one.MaxSpeedKmh));
            Assert.That(two.GaugeMm, Is.EqualTo(one.GaugeMm));
            Assert.That(two.Name, Is.EqualTo(one.Name), "the unit's name: the panel shows how many");
            Assert.That(TransitVehicleCatalog.UnitOf(two), Is.SameAs(one));
            Assert.That(TransitVehicleCatalog.UnitsOf(two), Is.EqualTo(2));

            // Drawn as two units of four cars, each with its end cars.
            Assert.That(TransitVehicleCatalog.CarsPerUnit(two.AssetId, two.Cars), Is.EqualTo(one.Cars));

            // A new catalog makes them again.
            TransitVehicleCatalog.Refresh(null);
            Assert.That(TransitVehicleCatalog.Type(Unit + "*2"), Is.Null, "the pack is gone");
        }

        [Test]
        public void EveryPlatformMustTakeTheCoupledTrain()
        {
            TransportFacilityType plain = TransportCatalog.Type("rail.station");
            TransportFacilityType main = TransportCatalog.Type("rail.station.main");
            TransportFacilityType hs = TransportCatalog.Type(RailStations.HighSpeedStation);
            TransitVehicleType one = TransitVehicleCatalog.Type("highspeed.8car");
            TransitVehicleType two = TransitVehicleCatalog.WithUnits(one, 2);
            var stations = new List<TransportFacilityType> { hs, main, hs };
            Assert.That(RailStations.FirstTooShort(stations, one), Is.EqualTo(-1), "200 m fits 240 m");
            Assert.That(RailStations.FirstTooShort(stations, two), Is.EqualTo(1), "400 m does not: the second stop");
            Assert.That(RailStations.FirstTooShort(new List<TransportFacilityType> { plain, hs }, one), Is.EqualTo(0));
            Assert.That(RailStations.FirstTooShort(new List<TransportFacilityType> { hs, hs }, two), Is.EqualTo(-1));
            Assert.That(RailStations.FirstTooShort(null, two), Is.EqualTo(-1));
        }
    }
}
