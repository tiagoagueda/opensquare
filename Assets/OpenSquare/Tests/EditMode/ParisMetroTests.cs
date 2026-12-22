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
    /// The Paris metro's rolling stock of every era (#1189, core.vehicles-france/fr-paris-*):
    /// the wooden trains of 1900, Sprague-Thomson, Nord-Sud, MA 51, the rubber-tyred MP 51 to MP 14
    /// and the steel-wheeled MF 67 to MF 19. Each train is an end car and the cars its formation
    /// names, adding up to the real train's length; all are standard gauge and take the network's
    /// 600 V (until 1969) or 750 V DC (since) by the years they ran; the MP types are rubber-tyred and
    /// keep to track equipped for it; doors are leaves on both sides that open on the platform's.
    /// </summary>
    public class ParisMetroTests
    {
        const string Pack = "core.vehicles-france";
        const string Prefix = "fr-paris-";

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

            Assert.Fail($"{Pack} not found; run python3 Tools/assets/country_vehicles.py --country france");
            return null;
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> Stock()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets.Where(a => a.Id.StartsWith(Prefix, StringComparison.Ordinal))
                .ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> stock, string endId)
        {
            AssetDefinition end = stock[endId].asset;
            List<AssetDefinition> formation = end.Spec.Formation.Select(id => stock[id].asset).ToList();
            if (formation.Count == 0)
            {
                return TransitVehicleCatalog.FromAsset(endId, end.Name, TransitMode.Metro, AssetDefinition.FullId(Pack, end.Id), end);
            }

            return TransitVehicleCatalog.FromTrain(endId, end.Name, TransitMode.Metro, AssetDefinition.FullId(Pack, end.Id), end, null, null, formation);
        }

        /// <summary>Each train: cars, length (metres) and how far from it the model may be, with the sources' figures.</summary>
        static readonly (string id, int cars, double metres, double within)[] Trains =
        {
            ("fr-paris-1900", 4, 33.65, 0.05),            // a motor car and three trailers, of 8.15 m to 8.5 m
            ("fr-paris-sprague", 5, 71.0, 0.05),          // 13.6 m and 14.2 m cars
            ("fr-paris-nord-sud", 5, 68.0, 0.05),         // five 13.6 m cars
            ("fr-paris-ma51", 3, 36.62, 0.05),            // element 36.62 m
            ("fr-paris-mp51", 1, 15.40, 0.01),            // 15.40 m
            ("fr-paris-mp55", 4, 58.97, 0.05),            // 2 x 15.095 m + 2 x 14.39 m
            ("fr-paris-mp59", 6, 90.39, 0.05),            // 90.390 m
            ("fr-paris-mf67", 5, 73.45, 0.05),            // 2 x 15.145 m + 3 x 14.390 m of bodies, as the sources give; their 75.400 m is overall length (#1195)
            ("fr-paris-mf67-zebulon", 5, 73.45, 0.05),
            ("fr-paris-mp73", 5, 73.45, 0.05),
            ("fr-paris-mf77", 5, 77.44, 0.05),            // 77.44 m (infobox)
            ("fr-paris-mf88", 3, 46.44, 0.1),             // 46.44 m
            ("fr-paris-mp89cc", 6, 90.28, 0.05),          // 90.28 m
            ("fr-paris-mp89cc-5", 5, 75.36, 0.4),         // about 75 m
            ("fr-paris-mp89ca", 6, 90.28, 0.05),
            ("fr-paris-mp05", 6, 90.28, 0.05),
            ("fr-paris-mf01", 5, 75.8, 0.05),             // 75.80 m (technical data)
            ("fr-paris-mp14-ca8", 8, 120.32, 0.4),        // 120 m
            ("fr-paris-mp14-ca6", 6, 90.24, 0.3),         // 90 m
            ("fr-paris-mp14-cc5", 5, 75.2, 0.3),          // 75 m
            ("fr-paris-mf19-5", 5, 76.0, 0.05),           // 76 m
            ("fr-paris-mf19-4", 4, 60.8, 0.05),           // about 62 m
            ("fr-paris-mf19-long", 5, 77.4, 0.05),        // 77.4 m
        };

        static bool RubberTyredType(string id) => id.StartsWith("fr-paris-mp", StringComparison.Ordinal);

        [Test]
        public void EveryCarIsAStandardGaugeMetroCarThatPassesItsChecks()
        {
            var stock = Stock();
            Assert.That(stock.Count, Is.EqualTo(52), "23 trains and the cars between their ends");
            foreach ((AssetDefinition a, GltfInfo model) in stock.Values)
            {
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), a.Id);
                Assert.That(a.Spec.LineKind, Is.EqualTo("metro"), a.Id);
                Assert.That(a.WidthMetres, Is.InRange(2.39, 2.48), $"{a.Id}: the Paris metro's narrow loading gauge");
                Assert.That(a.Available, Is.Not.Null, a.Id);
                Assert.That(AssetChecks.Run(a, model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }
        }

        [Test]
        public void EachTrainHasItsCarsAndItsRealLength()
        {
            var stock = Stock();
            Assert.That(stock.Values.Count(v => v.asset.Spec.TrainCars > 0), Is.EqualTo(Trains.Length), "every train is listed here");
            foreach ((string id, int cars, double metres, double within) in Trains)
            {
                TransitVehicleType t = Train(stock, id);
                Assert.That(t.Cars, Is.EqualTo(cars), id);
                Assert.That(t.LengthMetres, Is.EqualTo(metres).Within(within), id);
                Assert.That(t.RubberTyred, Is.EqualTo(RubberTyredType(id)), id);
                foreach (string car in stock[id].asset.Spec.Formation)
                {
                    Assert.That(stock[car].asset.Spec.RunningGear, Is.EqualTo(stock[id].asset.Spec.RunningGear), $"{id}: {car} runs on the same gear");
                }
            }

            Assert.That(stock["fr-paris-1900"].asset.Spec.EndCars, Is.EqualTo(1), "a motor car leading its trailers round the terminus loops");
            Assert.That(stock["fr-paris-ma51"].asset.Spec.Articulated, Is.True, "three bodies on four bogies");
        }

        [Test]
        public void TheMpTypesAreRubberTyredAndTheRestSteelWheeled()
        {
            int Wheels((AssetDefinition asset, GltfInfo model) v) => v.model.NodeNames.Count(n => ModelMotion.FromNodeName(n) == PartMotion.Wheel);
            foreach (var v in Stock().Values)
            {
                RunningGear expected = RubberTyredType(v.asset.Id) ? RunningGear.RubberTyred : RunningGear.Steel;
                Assert.That(v.asset.Spec.RunningGear, Is.EqualTo(expected), v.asset.Id);
                if (expected == RunningGear.RubberTyred)
                {
                    Assert.That(Wheels(v), Is.EqualTo(16), $"{v.asset.Id}: a tyre and a steel safety wheel at each of eight wheel places");
                }
                else
                {
                    Assert.That(Wheels(v), Is.InRange(4, 8), v.asset.Id);
                }
            }
        }

        [Test]
        public void EachCarTakesTheVoltageOfTheYearsItRan()
        {
            foreach ((AssetDefinition a, GltfInfo _) in Stock().Values)
            {
                bool before = a.Available.Value.Year < 1969, after = a.Discontinued == null || a.Discontinued.Value.Year > 1969;
                var expected = new List<PowerSystem>();
                if (before) expected.Add(PowerSystem.Dc600V);
                if (after) expected.Add(PowerSystem.Dc750V);
                Assert.That(a.Spec.PowerSystems, Is.EqualTo(expected), $"{a.Id}: 600 V until 1969, 750 V since");
            }

            var stock = Stock();
            Assert.That(stock["fr-paris-1900"].asset.Discontinued.Value.Year, Is.EqualTo(1931));
            Assert.That(stock["fr-paris-mp51"].asset.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Dc600V }), "the 1952 prototype, out of service by 1956");
            Assert.That(stock["fr-paris-mf77"].asset.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Dc750V }));
            Assert.That(stock["fr-paris-nord-sud"].asset.Spec.Primary, Is.EqualTo(EnergySource.OverheadWire), "Nord-Sud: a wire through a pantograph and a third rail");
        }

        [Test]
        public void DoorsAreLeavesOnBothSidesAndLampsOnlyAtTheCabs()
        {
            int Count((AssetDefinition asset, GltfInfo model) v, Func<PartMotion, bool> which) =>
                v.model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
            foreach (var v in Stock().Values)
            {
                string id = v.asset.Id;
                Assert.That(Count(v, m => m == PartMotion.DoorPlusZ), Is.EqualTo(2 * v.asset.Spec.Doors), $"{id}: a door+z leaf of each doorway, both sides");
                Assert.That(Count(v, m => m == PartMotion.DoorMinusZ), Is.EqualTo(2 * v.asset.Spec.Doors), $"{id}: a door-z leaf of each doorway, both sides");
                bool cab = v.asset.Spec.TrainCars > 0;
                Assert.That(Count(v, m => m == PartMotion.HeadlightPlusZ), cab ? Is.InRange(2, 3) : Is.Zero, $"{id}: headlights at the cab");
                Assert.That(Count(v, m => m == PartMotion.TaillightPlusZ), Is.EqualTo(cab ? 2 : 0), $"{id}: tail lights at the cab");
                Assert.That(Count(v, m => m == PartMotion.HeadlightMinusZ || m == PartMotion.TaillightMinusZ), Is.Zero, $"{id}: none at the inner end");
            }
        }

        [Test]
        public void RubberTyredTrainsKeepToRubberTyredTrackAndEachTrainToItsVoltage()
        {
            var stock = Stock();
            byte metro = (byte)(RailKind.Metro + 1);
            const int Standard = RailRules.StandardGaugeMm;
            TransitVehicleType mp89 = Train(stock, "fr-paris-mp89cc"), mf77 = Train(stock, "fr-paris-mf77"),
                sprague = Train(stock, "fr-paris-sprague"), first = Train(stock, "fr-paris-1900");

            Assert.That(TrainRoutes.CanRun(mp89, mp89.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc750V), Is.False, "no pistes, no guide bars");
            Assert.That(TrainRoutes.CanRun(mp89, mp89.GaugeMm, metro, Standard, false, false, false, PowerSystem.Dc750V, rubberTyredTrack: true), Is.True, "its guide bars carry the current");
            Assert.That(TrainRoutes.CanRun(mf77, mf77.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc750V), Is.True, "steel wheels on plain track");
            Assert.That(TrainRoutes.CanRun(mf77, mf77.GaugeMm, metro, Standard, false, false, false, PowerSystem.Dc750V, rubberTyredTrack: true), Is.True, "and between the pistes");
            Assert.That(TrainRoutes.CanRun(mf77, mf77.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc600V), Is.False, "built after 1969: no 600 V");
            Assert.That(TrainRoutes.CanRun(sprague, sprague.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc600V), Is.True, "Sprague-Thomson on 600 V");
            Assert.That(TrainRoutes.CanRun(sprague, sprague.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc750V), Is.True, "and on 750 V");
            Assert.That(TrainRoutes.CanRun(first, first.GaugeMm, metro, Standard, false, true, false, PowerSystem.Dc750V), Is.False, "gone before 1969");
            Assert.That(TrainRoutes.CanRun(mf77, mf77.GaugeMm, (byte)(RailKind.Heavy + 1), Standard, false, true, false, PowerSystem.Dc750V), Is.False, "no main lines");
        }
    }
}
