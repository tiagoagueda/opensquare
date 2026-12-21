using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The trains, locomotives and wagons of the Channel Tunnel (#1196, core.vehicles-channel-tunnel):
    /// Eurotunnel's passenger shuttles for cars and coaches and its lorry shuttles of every
    /// generation, each a Class 9 at both ends; Eurostar's Class 373 and Class 374; the Class 92
    /// and the wagons of the through freight trains; the diesel shunters and works wagons of
    /// the service trains. The shuttles' wagons carry their vehicles as load parts, and open
    /// as they load and unload: fire barriers and hoods hinged across the wagon (hinge-x),
    /// bridging plates and side flaps hinged along it on the platform's side (hinge-z), jacks
    /// that lower (door-y), sliding loader doors and coach doors (door±z).
    /// </summary>
    public class ChannelTunnelTests
    {
        const string Pack = "core.vehicles-channel-tunnel";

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

            Assert.Fail($"{Pack} not found; run python3 Tools/assets/country_vehicles.py --country channel-tunnel");
            return null;
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> Stock()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets.ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> stock, string endId, TransitMode mode)
        {
            AssetDefinition end = stock[endId].asset;
            List<AssetDefinition> formation = end.Spec.Formation.Select(id => stock[id].asset).ToList();
            return TransitVehicleCatalog.FromTrain(endId, end.Name, mode, AssetDefinition.FullId(Pack, end.Id), end, null, null, formation);
        }

        static int Count((AssetDefinition asset, GltfInfo model) v, PartMotion motion) =>
            v.model.NodeNames.Count(n => ModelMotion.FromNodeName(n) == motion);

        /// <summary>Each train: cars, length (metres) and how far from the sources' figure the model may be.</summary>
        static readonly (string id, TransitMode mode, int cars, double metres, double within)[] Trains =
        {
            ("ct-pax-shuttle", TransitMode.HeavyRail, 30, 775.0, 0.5),           // 775 m (776 m and "800 m" elsewhere)
            ("ct-hgv-shuttle-breda", TransitMode.HeavyRail, 34, 701.7, 0.5),     // 2 x 14 carriers; 650 m to 730 m in the sources
            ("ct-hgv-shuttle-arbel", TransitMode.HeavyRail, 36, 741.7, 0.5),     // 2 x 15 carriers
            ("ct-hgv-shuttle-arbel-open", TransitMode.HeavyRail, 36, 741.7, 0.5),
            ("ct-hgv-shuttle-wbn", TransitMode.HeavyRail, 38, 800.0, 16.0),      // 32 carriers, "800 m"
            ("ct-class373", TransitMode.HighSpeedRail, 20, 393.72, 0.5),         // 393.72 m
            ("ct-class373-e300", TransitMode.HighSpeedRail, 20, 393.72, 0.5),
            ("ct-class373-nol", TransitMode.HighSpeedRail, 16, 312.36, 7.0),     // 312.36 m given; 14 trailers of the full set's cars come to 318.7 m
            ("ct-class374", TransitMode.HighSpeedRail, 16, 400.0, 3.0),          // 400 m, or 398.92 m
        };

        [Test]
        public void EveryVehicleIsStandardGaugeAndPassesItsChecks()
        {
            var stock = Stock();
            Assert.That(stock.Count, Is.EqualTo(40), "9 trains, their cars and wagons, 4 locomotives and 5 freight and works wagons");
            foreach ((AssetDefinition a, GltfInfo model) in stock.Values)
            {
                Assert.That(a.Id, Does.StartWith("ct-"));
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), a.Id);
                Assert.That(a.Available, Is.Not.Null, a.Id);
                Assert.That(AssetChecks.Run(a, model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }
        }

        [Test]
        public void EachTrainHasItsCarsAndItsRealLength()
        {
            var stock = Stock();
            Assert.That(stock.Values.Count(v => v.asset.Spec.TrainCars > 0 && v.asset.Spec.Formation.Length > 0), Is.EqualTo(Trains.Length), "every train is listed here");
            foreach ((string id, TransitMode mode, int cars, double metres, double within) in Trains)
            {
                TransitVehicleType t = Train(stock, id, mode);
                Assert.That(t.Cars, Is.EqualTo(cars), id);
                Assert.That(t.LengthMetres, Is.EqualTo(metres).Within(within), id);
                Assert.That(stock[id].asset.Spec.EndCars, Is.EqualTo(2), $"{id}: a cab at each end");
            }
        }

        [Test]
        public void ShuttleWagonsAreWiderAndTallerThanAnyOtherStock()
        {
            foreach ((AssetDefinition a, GltfInfo _) in Stock().Values)
            {
                bool wagon = a.Id.StartsWith("ct-pax-", StringComparison.Ordinal) && a.Id != "ct-pax-shuttle"
                    || a.Id.StartsWith("ct-hgv-carrier", StringComparison.Ordinal) || a.Id.StartsWith("ct-hgv-loader", StringComparison.Ordinal);
                if (wagon)
                {
                    Assert.That(a.WidthMetres, Is.InRange(3.8, 4.1), $"{a.Id}: the tunnel's own loading gauge, about 4 m wide");
                }
                else
                {
                    Assert.That(a.WidthMetres, Is.LessThan(3.2), $"{a.Id}: within the gauges of the lines either side");
                }
            }
        }

        [Test]
        public void EachVehicleTakesTheCurrentOfTheLinesItRuns()
        {
            var stock = Stock();
            PowerSystem[] Systems(string id) => stock[id].asset.Spec.PowerSystems;
            foreach ((AssetDefinition a, GltfInfo _) in stock.Values.Where(v => v.asset.Id.StartsWith("ct-pax", StringComparison.Ordinal) || v.asset.Id.StartsWith("ct-hgv", StringComparison.Ordinal)))
            {
                Assert.That(a.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz }), $"{a.Id}: shuttles keep to the tunnel and its terminals' 25 kV");
            }

            Assert.That(Systems("ct-class373"), Has.Member(PowerSystem.Dc750V), "third-rail shoes for the line into Waterloo, until 2007");
            Assert.That(Systems("ct-class373").Length, Is.EqualTo(4), "and 25 kV, 3 kV and 1.5 kV");
            Assert.That(Systems("ct-class373-e300"), Has.No.Member(PowerSystem.Dc750V), "the shoes gone");
            Assert.That(Systems("ct-class374"), Has.No.Member(PowerSystem.Dc750V));
            Assert.That(Systems("ct-class374"), Has.Member(PowerSystem.Dc1500V));
            Assert.That(Systems("ct-class92"), Is.EquivalentTo(new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Dc750V }), "wire and third rail");
            Assert.That(stock["ct-class0001"].asset.Spec.Primary, Is.EqualTo(EnergySource.Diesel), "the diesels rescue a train when the current is off");
            Assert.That(stock["ct-class0031"].asset.Spec.Primary, Is.EqualTo(EnergySource.Diesel));
            Assert.That(stock["ct-class373-coach"].asset.Spec.Primary, Is.EqualTo(EnergySource.OverheadWire), "a trailer: draws its share of the train's energy for lights, doors and air (#1373, per car)");
        }

        [Test]
        public void CoachDoorsAreLeavesOnBothSidesAndLampsOnlyAtTheCabs()
        {
            foreach (var v in Stock().Values)
            {
                string id = v.asset.Id;
                bool coach = id.StartsWith("ct-class373", StringComparison.Ordinal) && id.Contains("coach") || id == "ct-hgv-club-car"
                    || id.StartsWith("ct-class374", StringComparison.Ordinal);
                if (coach)
                {
                    Assert.That(Count(v, PartMotion.DoorPlusZ), Is.EqualTo(2 * v.asset.Spec.Doors), $"{id}: a door+z leaf of each doorway, both sides");
                    Assert.That(Count(v, PartMotion.DoorMinusZ), Is.EqualTo(2 * v.asset.Spec.Doors), $"{id}: a door-z leaf of each doorway, both sides");
                }

                bool cab = v.asset.Spec.TrainCars > 0 && v.asset.Spec.Formation.Length > 0;
                Assert.That(Count(v, PartMotion.HeadlightPlusZ), Is.EqualTo(cab ? 2 : 0), $"{id}: headlights at the cab");
                Assert.That(Count(v, PartMotion.TaillightPlusZ), Is.EqualTo(cab ? 2 : 0), $"{id}: tail lights at the cab");
            }
        }

        [Test]
        public void ShuttleWagonsOpenAsTheyLoad()
        {
            var stock = Stock();
            foreach (string id in new[] { "ct-pax-sd-carrier", "ct-pax-dd-carrier" })
            {
                var v = stock[id];
                Assert.That(v.model.NodeNames.Where(n => ModelMotion.FromNodeName(n) == PartMotion.HingeX).Select(ModelMotion.HingeDegrees),
                    Is.EquivalentTo(Enumerable.Repeat(90f, Count(v, PartMotion.HingeX) / 2).Concat(Enumerable.Repeat(-90f, Count(v, PartMotion.HingeX) / 2))),
                    $"{id}: a fire barrier at each end of each deck, folding up out of the way");
                Assert.That(Count(v, PartMotion.HingeX), Is.EqualTo(id.Contains("-dd-") ? 4 : 2), id);
            }

            Assert.That(stock["ct-pax-sd-loader"].model.NodeNames.Select(ModelMotion.HingeDegrees), Does.Contain(-70f), "the hood over its outer end lifts for coaches");
            foreach (string id in new[] { "ct-pax-sd-loader", "ct-pax-dd-loader" })
            {
                var v = stock[id];
                Assert.That(Count(v, PartMotion.HingeZ), Is.EqualTo(4), $"{id}: a bridging plate behind each door leaf, both sides");
                Assert.That(Count(v, PartMotion.DoorPlusZ) + Count(v, PartMotion.DoorMinusZ), Is.EqualTo(4), $"{id}: sliding doors, both sides");
            }

            foreach (string id in new[] { "ct-hgv-loader", "ct-hgv-loader-wbn", "ct-hgv-loader-wbn-middle" })
            {
                var v = stock[id];
                Assert.That(Count(v, PartMotion.HingeZ), Is.EqualTo(2), $"{id}: a side flap each side that lowers to the platform");
                Assert.That(Count(v, PartMotion.DoorMinusY), Is.EqualTo(4), $"{id}: four jacks that prop it while lorries cross");
            }
        }

        [Test]
        public void CarriersShowTheirVehiclesFromTheFrontAndOnlyCarriersDo()
        {
            var stock = Stock();
            List<float> Shares(string id) => stock[id].model.NodeNames.Where(n => ModelMotion.FromNodeName(n) == PartMotion.Load)
                .Select(ModelMotion.LoadShare).OrderBy(s => s).ToList();

            Assert.That(Shares("ct-pax-dd-carrier").Count, Is.EqualTo(8), "four cars on each deck");
            Assert.That(Shares("ct-pax-sd-carrier"), Is.EqualTo(new[] { 0.33f, 0.67f, 1f }).Within(0.001f), "a car, a coach, a car");
            Assert.That(Shares("ct-pax-dd-carrier").Last(), Is.EqualTo(1f).Within(0.001f));

            // Freight wagons show their load in stages (#944): the car carrier a car for each of
            // its eight places, the container wagons a container for each slot.
            Assert.That(Shares("ct-car-carrier").Count, Is.EqualTo(8), "a new car for each place on its decks");
            Assert.That(Shares("ct-megafret").Count, Is.EqualTo(2), "a container for each slot");
            Assert.That(Shares("ct-multifret").Count, Is.EqualTo(1), "a container for its slot");
            string[] freightLoads = { "ct-car-carrier", "ct-megafret", "ct-multifret" };
            foreach (var v in stock.Values)
            {
                string id = v.asset.Id;
                if (id.StartsWith("ct-hgv-carrier", StringComparison.Ordinal))
                {
                    Assert.That(Shares(id).Count, Is.EqualTo(1), $"{id}: one lorry");
                }
                else if (freightLoads.Contains(id))
                {
                    Assert.That(Shares(id).Last(), Is.LessThanOrEqualTo(1f), $"{id}: all shown when full");
                }
                else if (!id.StartsWith("ct-pax-", StringComparison.Ordinal) || !id.Contains("carrier"))
                {
                    Assert.That(Count(v, PartMotion.Load), Is.Zero, $"{id}: carries no vehicles");
                }
            }

            Assert.That(stock["ct-pax-dd-carrier"].asset.Spec.Seats, Is.EqualTo(20), "about 2.5 people in each of its eight cars");
            Assert.That(stock["ct-pax-sd-carrier"].asset.Spec.Seats, Is.EqualTo(55), "a coach's people and two cars'");
            Assert.That(stock["ct-hgv-club-car"].asset.Spec.Seats, Is.EqualTo(52), "the lorries' drivers ride in the club car");
        }

        [Test]
        public void CarriersHaveAPlaceForEachVehicleTheyShowAndMakeCarShuttles()
        {
            var stock = Stock();
            foreach (var v in stock.Values.Where(v => v.asset.Id.StartsWith("ct-pax-", StringComparison.Ordinal) || v.asset.Id.StartsWith("ct-hgv-", StringComparison.Ordinal)))
            {
                Assert.That(v.asset.Spec.CarriesVehicles.Length, Is.EqualTo(Count(v, PartMotion.Load)),
                    $"{v.asset.Id}: a place in carries_vehicles for each vehicle its load parts show (#1197)");
            }

            Assert.That(stock["ct-pax-sd-carrier"].asset.Spec.CarriesVehicles, Is.EqualTo(new[] { "car", "coach", "car" }));
            ShuttleTrain Of(string id) => ShuttleTrain.Of(stock[id].asset.Spec.Formation.Select(c => stock[c].asset.Spec));
            ShuttleTrain pax = Of("ct-pax-shuttle");
            Assert.That(pax.Carriers, Is.EqualTo(24));
            Assert.That(pax.PlacesFor(ShuttleVehicle.Car), Is.EqualTo(12 * 3 + 12 * 8));
            Assert.That(pax.PlacesFor(ShuttleVehicle.Coach), Is.EqualTo(12), "a coach on each single-deck carrier");
            Assert.That(pax.PlacesFor(ShuttleVehicle.Lorry), Is.Zero);
            Assert.That(Of("ct-hgv-shuttle-breda").PlacesFor(ShuttleVehicle.Lorry), Is.EqualTo(28));
            Assert.That(Of("ct-hgv-shuttle-wbn").PlacesFor(ShuttleVehicle.Lorry), Is.EqualTo(32));
            Assert.That(Of("ct-hgv-shuttle-wbn").PlacesFor(ShuttleVehicle.Car), Is.Zero, "cars and lorries on separate shuttles");
        }

        [Test]
        public void BackHalfCarriersAreTurnedRound()
        {
            var stock = Stock();
            foreach (string shuttle in new[] { "ct-hgv-shuttle-breda", "ct-hgv-shuttle-arbel", "ct-hgv-shuttle-arbel-open", "ct-hgv-shuttle-wbn" })
            {
                string[] f = stock[shuttle].asset.Spec.Formation;
                int cars = f.Length + 2;
                for (int i = 0; i < f.Length; i++)
                {
                    if (!f[i].StartsWith("ct-hgv-carrier", StringComparison.Ordinal)) continue;
                    bool backHalf = i + 1 >= (cars + 1) / 2;
                    Assert.That(f[i].EndsWith("-b", StringComparison.Ordinal), Is.EqualTo(backHalf),
                        $"{shuttle}, car {i + 1}: the game turns the back half's cars round, so those are built facing back, their lorries still facing forward");
                }
            }
        }
    }
}
