using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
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

        [Test]
        public void UnitsOfDifferentModelsCoupleWhereTheirCouplersMatch()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            AssetCatalog catalog = AssetCatalog.Build(new[] { package });
            TransitVehicleCatalog.Refresh(catalog);
            TransitVehicleType deck = TransitVehicleCatalog.Type(Unit);
            TransitVehicleType articulated = TransitVehicleCatalog.Type("pt-articulated-emu");
            TransitVehicleType tilting = TransitVehicleCatalog.Type("pt-tilting-emu");
            Assert.That(deck, Is.Not.Null);
            Assert.That(articulated, Is.Not.Null);
            Assert.That(tilting, Is.Not.Null);
            Assert.That(deck.Spec.Coupler, Is.EqualTo(articulated.Spec.Coupler), "both Scharfenberg type 10");

            Assert.That(TransitVehicleCatalog.CouplesWith(deck), Has.Member(articulated));
            Assert.That(TransitVehicleCatalog.CouplesWith(deck), Has.No.Member(tilting), "a Pendolino coupler does not take a Scharfenberg");
            Assert.That(TransitVehicleCatalog.CouplesWith(deck), Has.No.Member(deck), "its own model is the plus button's");

            TransitVehicleType pair = TransitVehicleCatalog.Formation(new List<TransitVehicleType> { deck, articulated });
            Assert.That(pair, Is.Not.Null);
            Assert.That(pair.Id[0], Is.EqualTo(TransitVehicleCatalog.MixMark));
            Assert.That(System.Text.Encoding.UTF8.GetByteCount(pair.Id), Is.LessThanOrEqualTo(TransitVehicleCatalog.MaxIdBytes), "fits a line's save");
            Assert.That(pair.UnitIds, Is.EqualTo(new[] { deck.Id, articulated.Id }), "front to back");
            Assert.That(TransitVehicleCatalog.Type(pair.Id), Is.SameAs(pair));
            Assert.That(TransitVehicleCatalog.UnitsIn(pair), Is.EqualTo(new[] { deck, articulated }));
            Assert.That(TransitVehicleCatalog.UnitsOf(pair), Is.EqualTo(2));

            // Places, mass, power and price of both; the slower's top speed; the front unit's name.
            Assert.That(pair.Seats, Is.EqualTo(deck.Seats + articulated.Seats));
            Assert.That(pair.Capacity, Is.EqualTo(deck.Capacity + articulated.Capacity));
            Assert.That(pair.Cars, Is.EqualTo(deck.Cars + articulated.Cars));
            Assert.That(pair.LengthMetres, Is.EqualTo(deck.LengthMetres + articulated.LengthMetres).Within(1e-3f));
            Assert.That(pair.Spec.GrossMassTonnes, Is.EqualTo(deck.Spec.GrossMassTonnes + articulated.Spec.GrossMassTonnes).Within(1e-6));
            Assert.That(pair.Spec.PowerKw, Is.EqualTo(deck.Spec.PowerKw + articulated.Spec.PowerKw).Within(1e-6));
            Assert.That(pair.PurchaseCents, Is.EqualTo(deck.PurchaseCents + articulated.PurchaseCents).Within(2));
            Assert.That(pair.MaxSpeedKmh, Is.EqualTo(System.Math.Min(deck.MaxSpeedKmh, articulated.MaxSpeedKmh)));
            Assert.That(pair.Name, Is.EqualTo(deck.Name));
            Assert.That(pair.AssetId, Is.EqualTo(deck.AssetId), "drawn from the front unit, each unit as its own");
            Assert.That(TransitVehicleCatalog.CarsPerUnit(pair.AssetId, pair.Cars), Is.Not.EqualTo(0));

            // The other way round is another train; more units than the double-deck unit runs in is refused; so is a Pendolino.
            TransitVehicleType reversed = TransitVehicleCatalog.Formation(new List<TransitVehicleType> { articulated, deck });
            Assert.That(reversed.Id, Is.Not.EqualTo(pair.Id));
            Assert.That(TransitVehicleCatalog.Formation(new List<TransitVehicleType> { deck, articulated, articulated }), Is.Null, "the double-deck unit runs two at most");
            Assert.That(TransitVehicleCatalog.MixRefusal(new List<TransitVehicleType> { deck, articulated, articulated }), Is.Not.Null);
            Assert.That(TransitVehicleCatalog.Formation(new List<TransitVehicleType> { deck, tilting }), Is.Null);
            Assert.That(TransitVehicleCatalog.MixRefusal(new List<TransitVehicleType> { deck, tilting }), Is.Not.Null);
            Assert.That(TransitVehicleCatalog.Formation(new List<TransitVehicleType> { deck, deck }), Is.SameAs(TransitVehicleCatalog.WithUnits(deck, 2)), "one model: as before");

            // A saved line finds its train again in a new catalog; an id no formation has is none, every time.
            string saved = pair.Id;
            TransitVehicleCatalog.Refresh(AssetCatalog.Build(new[] { package }));
            TransitVehicleType again = TransitVehicleCatalog.Type(saved);
            Assert.That(again, Is.Not.Null);
            Assert.That(again.UnitIds, Is.EqualTo(pair.UnitIds));
            Assert.That(again.Seats, Is.EqualTo(pair.Seats));
            Assert.That(TransitVehicleCatalog.Type("+00000000"), Is.Null);
            Assert.That(TransitVehicleCatalog.Type("+00000000"), Is.Null);
            Assert.That(TransitVehicleCatalog.Type("+"), Is.Null);
        }

        static readonly PowerSystem Ac25 = Named("25kV 50Hz"), Dc3 = Named("3kV DC"), Dc15 = Named("1.5kV DC");

        static PowerSystem Named(string text) => PowerSystem.TryParse(text, out PowerSystem system) ? system : throw new System.ArgumentException(text);

        /// <summary>The Portuguese pair that couples, its units given power systems of the test's own.</summary>
        static (TransitVehicleType front, TransitVehicleType behind) Pair(ModPackage package, PowerSystem[] front, PowerSystem[] behind)
        {
            TransitVehicleCatalog.Refresh(AssetCatalog.Build(new[] { package }));
            TransitVehicleType a = TransitVehicleCatalog.Type(Unit), b = TransitVehicleCatalog.Type("pt-articulated-emu");
            a.Spec.PowerSystems = front;
            b.Spec.PowerSystems = behind;
            return (a, b);
        }

        [Test]
        public void AMixedTrainRunsOnlyOnThePowerSystemsAllItsUnitsShare()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            (TransitVehicleType both, TransitVehicleType ac) = Pair(package, new[] { Dc3, Ac25 }, new[] { Ac25 });
            TransitVehicleType train = TransitVehicleCatalog.Formation(new List<TransitVehicleType> { both, ac });
            Assert.That(train.PowerSystems, Is.EqualTo(new[] { Ac25 }), "not the front unit's 3 kV");
            Assert.That(TrainRoutes.PowerFits(train, true, false, Ac25, false), Is.True);
            Assert.That(TrainRoutes.PowerFits(train, true, false, Dc3, false), Is.False, "the unit behind has no power there");
            Assert.That(TrainRoutes.PowerFits(both, true, false, Dc3, false), Is.True, "alone it still runs there");
            Assert.That(both.PowerSystems.Length, Is.EqualTo(2), "the unit itself is unchanged");

            (TransitVehicleType any, TransitVehicleType named) = Pair(package, new PowerSystem[0], new[] { Dc3 });
            Assert.That(TransitVehicleCatalog.Formation(new List<TransitVehicleType> { any, named }).PowerSystems, Is.EqualTo(new[] { Dc3 }), "a unit that names none runs on any");
        }

        [Test]
        public void UnitsWithNoPowerSystemInCommonDoNotCoupleButASavedTrainOfThemStillLoads()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            (TransitVehicleType a, TransitVehicleType b) = Pair(package, new[] { Ac25 }, new[] { Ac25 });
            string saved = TransitVehicleCatalog.Formation(new List<TransitVehicleType> { a, b }).Id;

            (a, b) = Pair(package, new[] { Ac25 }, new[] { Dc3, Dc15 });
            var units = new List<TransitVehicleType> { a, b };
            Assert.That(TransitVehicleCatalog.MixRefusal(units), Is.EqualTo(TransitVehicleCatalog.NoSharedPower));
            Assert.That(TransitVehicleCatalog.Formation(units), Is.Null);
            Assert.That(TransitVehicleCatalog.CouplesWith(a), Has.No.Member(b));
            Assert.That(TransitVehicleCatalog.CouplesWith(a, otherPowerToo: true), Has.Member(b), "the panel shows it greyed, with the reason");

            TransitVehicleType old = TransitVehicleCatalog.Type(saved);
            Assert.That(old, Is.Not.Null, "a line saved with it keeps its train");
            Assert.That(old.UnitIds, Is.EqualTo(new[] { a.Id, b.Id }));
            Assert.That(old.PowerSystems, Is.EqualTo(new[] { Ac25 }), "on the front unit's system, as before");
            Assert.That(TransitVehicleCatalog.Formation(units), Is.Null, "still no new one");
        }
    }
}
