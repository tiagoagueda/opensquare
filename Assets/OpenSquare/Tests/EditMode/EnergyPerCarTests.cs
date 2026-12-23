using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Vehicle energy (#1373): third-rail lines load the grid like wires, energy is per car in every file (a train adds its cars
    /// up), one regional price for electricity and two for diesel, and the vehicle values the research found wrong.
    /// </summary>
    public class EnergyPerCarTests
    {
        [TearDown]
        public void RestoreRules()
        {
            RoadCostRules.Current = null;
            TransitVehicleCatalog.Refresh(null);
        }

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.vehicles-portugal")))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail("core.vehicles-* not found");
            return null;
        }

        [Test]
        public void ThirdRailLinesLoadTheGridLikeWires()
        {
            TransitVehicleType metro = TransitVehicleCatalog.Type("metro.4car");
            Assert.That(metro.UsesThirdRail, Is.True);
            Assert.That(metro.UsesWire, Is.False, "no wire vehicle: nothing stops it when its depot has no feed");
            Assert.That(metro.DrawsFromGrid, Is.True);
            // 11 kWh a km (the 4-car train) at 18 km/h is 198 kW; two out draw twice that.
            Assert.That(Traction.LineWatts(metro, 1), Is.EqualTo(11_000L * Traction.ServiceSpeedKmh));
            Assert.That(Traction.LineWatts(metro, 2), Is.EqualTo(2 * 11_000L * Traction.ServiceSpeedKmh));
            Assert.That(Traction.LineWatts(metro, 0), Is.EqualTo(0));
            Assert.That(Traction.LineWatts(TransitVehicleCatalog.Type("tram.lowfloor"), 4), Is.EqualTo(252_000), "wires as before");
            Assert.That(Traction.LineWatts(TransitVehicleCatalog.Type("bus.city"), 5), Is.EqualTo(0), "diesel draws nothing");
            Assert.That(TransitVehicleCatalog.Type("highspeed.8car").DrawsFromGrid, Is.True);
        }

        [Test]
        public void ThirdRailLinesStandWithoutAFeedInNewGamesAndOnlyWarnInOldOnes()
        {
            TransitVehicleType metro = TransitVehicleCatalog.Type("metro.4car");
            Assert.That(Traction.StandsWithoutFeed(metro, true), Is.True, "a new game: like a tram");
            Assert.That(Traction.StandsWithoutFeed(metro, false), Is.False, "a game saved before #1373: it keeps running");
            foreach (bool newGame in new[] { true, false })
            {
                Assert.That(Traction.StandsWithoutFeed(TransitVehicleCatalog.Type("tram.lowfloor"), newGame), Is.True, "wires always");
                Assert.That(Traction.StandsWithoutFeed(TransitVehicleCatalog.Type("bus.city"), newGame), Is.False);
                Assert.That(Traction.StandsWithoutFeed(null, newGame), Is.False);
            }
        }

        [Test]
        public void ElectricityHasOnePriceFromTheRuleset()
        {
            Assert.That(EnergyPrices.ElectricityCentsPerKwh, Is.EqualTo(14));
            foreach (EnergySource e in new[] { EnergySource.Battery, EnergySource.OverheadWire, EnergySource.ThirdRail })
            {
                Assert.That(EnergyPrices.CentsPerUnit(e), Is.EqualTo(14), e.ToString());
            }

            Assert.That((Funiculars.EnergyCentsPerKwh, Monorails.EnergyCentsPerKwh), Is.EqualTo((14L, 14L)));

            RoadCostRules dear = RoadCostRules.Default().Clone();
            dear.TractionElectricityCentsPerKwh = 30;
            RoadCostRules.Current = dear;
            Assert.That(EnergyPrices.CentsPerUnit(EnergySource.ThirdRail), Is.EqualTo(30));
            Assert.That((Funiculars.EnergyCentsPerKwh, Monorails.EnergyCentsPerKwh), Is.EqualTo((30L, 30L)));
            // A vehicle made before the ruleset was read is charged its prices all the same.
            TransitVehicleType midi = TransitVehicleCatalog.Type("bus.midi");
            Assert.That(midi.EnergyCentsPerKm, Is.EqualTo((long)Math.Round(0.65 * 30)));
            Assert.That(midi.CostPerKmCents, Is.EqualTo(midi.MaintenanceCentsPerKm + midi.EnergyCentsPerKm));
        }

        [Test]
        public void RailDieselIsCheaperThanRoadDiesel()
        {
            Assert.That(EnergyPrices.CentsPerUnit(EnergySource.Diesel, true), Is.EqualTo(110));
            Assert.That(EnergyPrices.CentsPerUnit(EnergySource.Diesel, false), Is.EqualTo(140));
            Assert.That(EnergyPrices.CentsPerUnit(EnergySource.Diesel), Is.EqualTo(140), "road unless said otherwise");
            Assert.That(TransitVehicleCatalog.Type("regional.dmu2").EnergyCentsPerKm, Is.EqualTo(110), "1 l a km on rails");
            Assert.That(TransitVehicleCatalog.Type("bus.city").EnergyCentsPerKm, Is.EqualTo((long)Math.Round(0.42 * 140)));
        }

        [Test]
        public void TheValuesTheResearchFoundWrongAreFixed()
        {
            Assert.That(TransitVehicleCatalog.Type("intercity.loco").Spec.PrimaryPerKm, Is.EqualTo(15));
            Assert.That(TransitVehicleCatalog.Type("regional.dmu2").Spec.PrimaryPerKm, Is.EqualTo(1.0));
            Assert.That(TransitVehicleCatalog.Type("bus.articulated").Spec.PrimaryPerKm, Is.EqualTo(0.55));
            Assert.That(TransitVehicleCatalog.Type("bus.midi").Spec.PrimaryPerKm, Is.EqualTo(0.65));
        }

        static IEnumerable<string> Countries => new[] { "portugal", "france", "united-kingdom", "united-states", "channel-tunnel", "future" };

        /// <summary>The base game's table and the country packs, as lines have them.</summary>
        static Dictionary<string, TransitVehicleType> WithPacks(out List<ModPackage> packages) => WithPacks(out packages, out AssetCatalog _);

        static Dictionary<string, TransitVehicleType> WithPacks(out List<ModPackage> packages, out AssetCatalog catalog)
        {
            packages = Countries.Select(c => ModPackage.Open(Path.Combine(PackagesFolder(), "core.vehicles-" + c))).ToList();
            catalog = AssetCatalog.Build(packages);
            TransitVehicleCatalog.Refresh(catalog);
            return TransitVehicleCatalog.Types.Where(t => t.AssetId.StartsWith("core.vehicles-", StringComparison.Ordinal)).ToDictionary(t => t.AssetId.Substring(t.AssetId.IndexOf('/') + 1));
        }

        [Test]
        public void ATrainAddsItsCarsEnergyUpAsItAddsTheirPrices()
        {
            Dictionary<string, TransitVehicleType> types = WithPacks(out List<ModPackage> packages, out AssetCatalog catalog);
            try
            {
                // The same totals the trains had when the end car carried the train's: now each car carries its share.
                Assert.That(types["pt-articulated-emu"].Spec.PrimaryPerKm, Is.EqualTo(9.0).Within(0.02), "four cars of its formation");
                Assert.That(types["pt-tilting-emu"].Spec.PrimaryPerKm, Is.EqualTo(21.6).Within(0.02));
                Assert.That(types["fr-rer-ng-6"].Spec.PrimaryPerKm, Is.EqualTo(19.0).Within(0.02), "a motor, trailers and motor");
                Assert.That(types["fr-rer-ng-7"].Spec.PrimaryPerKm, Is.EqualTo(21.5).Within(0.02), "its trailer is the six-car train's too");
                // A locomotive draws its own and its hauled wagons none; the freight train is the locomotive's energy.
                TransitVehicleType road = FreightTrains.Make(catalog.Find("core.vehicles-united-states/us-road-diesel"), catalog.Find("core.vehicles-united-states/us-well-car"));
                Assert.That(road.Spec.PrimaryPerKm, Is.EqualTo(15.0).Within(0.02), "a six-axle road diesel, litres a km, whatever its 60 wagons");
                // A capsule at each end of a vacuum-tube freight train draws 20 kWh a km: 40 for the two.
                TransitVehicleType tube = FreightTrains.Make(catalog.Find("core.vehicles-future/fu-vacuum-freight-capsule"), catalog.Find("core.vehicles-future/fu-vacuum-flat-wagon"));
                Assert.That(tube.Spec.PrimaryPerKm, Is.EqualTo(40.0).Within(0.02));
                // Emissions are per car too, and add up the same way.
                Assert.That(types["uk-regional-dmu"].Spec.PrimaryPerKm, Is.EqualTo(1.0).Within(0.01), "two cars at half a litre");
                Assert.That(types["uk-regional-dmu"].Spec.Co2GramsPerKm, Is.EqualTo(2650).Within(2));
            }
            finally
            {
                TransitVehicleCatalog.Refresh(null);
                packages.ForEach(p => p.Dispose());
            }
        }

        [Test]
        public void RubberTyredMetrosDrawMoreACarThanSteelWheeledOnes()
        {
            Dictionary<string, TransitVehicleType> types = WithPacks(out List<ModPackage> packages);
            try
            {
                double Car(string id) => types[id].Spec.PrimaryPerKm / types[id].Cars;
                Assert.That(Car("fr-paris-mp14-ca8"), Is.GreaterThan(Car("fr-paris-mf77") * 1.15), "real rubber-tyred trains draw 15 to 20 % more a car");
                Assert.That(Car("fr-paris-mp14-ca8"), Is.GreaterThan(Car("fr-paris-mf01")));
            }
            finally
            {
                TransitVehicleCatalog.Refresh(null);
                packages.ForEach(p => p.Dispose());
            }
        }
    }
}
