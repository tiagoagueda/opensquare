using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The couplers the shipped rail vehicles declare (#1571, Tools/assets/vehicle_couplers.py): names of the known
    /// types only, and different models running as one train only where that was meant.
    /// </summary>
    public class ShippedCouplersTests
    {
        /// <summary>The coupler types, as TYPES in Tools/assets/vehicle_couplers.py and docs/ASSETS.md list them.</summary>
        static readonly string[] CouplerTypes =
        {
            "uic-screw", "unilink", "sa-3", "aar-knuckle", "aar-tightlock", "buckeye", "scharfenberg", "scharfenberg-10",
            "scharfenberg-330", "dellner", "dellner-10", "schwab", "bsi", "shibata", "tomlinson", "wabco-n",
            "abc", "centre-buffer", "pendolino",
        };

        /// <summary>Every pair of different shipped models that couples: add one only with a source for the real units running together.</summary>
        static readonly string[] MixedPairs =
        {
            "core.vehicles-china/cn-cr400af-end + core.vehicles-china/cn-cr400bf-end",
            "core.vehicles-france/fr-rer-ng-6 + core.vehicles-france/fr-rer-ng-7",
            "core.vehicles-portugal/pt-articulated-emu + core.vehicles-portugal/pt-double-deck-emu",
            "core.vehicles-portugal/pt-intercity-loco + core.vehicles-spain/es-intercity-loco",
        };

        List<ModPackage> m_Packages;
        AssetCatalog m_Catalog;

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.vehicles-portugal"))) return candidate;
                }
            }

            Assert.Fail("core.vehicles-* not found");
            return null;
        }

        [OneTimeSetUp]
        public void OpenTheShippedVehicles()
        {
            m_Packages = Directory.GetDirectories(PackagesFolder())
                .Where(f => Path.GetFileName(f) == "core.europe-vehicles" || Path.GetFileName(f) == "core.freight-parts" || Path.GetFileName(f).StartsWith("core.vehicles-", StringComparison.Ordinal) ||
                            Path.GetFileName(f).StartsWith("core.region-", StringComparison.Ordinal))
                .OrderBy(f => f, StringComparer.Ordinal).Select(f => ModPackage.Open(f)).ToList();
            m_Catalog = AssetCatalog.Build(m_Packages);
        }

        [OneTimeTearDown]
        public void CloseThem()
        {
            foreach (ModPackage p in m_Packages ?? new List<ModPackage>()) p.Dispose();
        }

        [SetUp]
        public void SetUp() => TransitVehicleCatalog.Refresh(m_Catalog);

        [TearDown]
        public void TearDown() => TransitVehicleCatalog.Refresh(null);

        /// <summary>The trains a line can run from the packages, one unit each.</summary>
        static List<TransitVehicleType> Trains() =>
            TransitVehicleCatalog.Types.Where(t => TrainRoutes.KindOf(t.Mode) != null && t.UnitId == null && t.UnitIds == null && t.Id.IndexOf('@') < 0).ToList();

        [Test]
        public void EveryCouplerNamedIsAKnownTypeOrAFamilyOfOne()
        {
            int named = 0;
            foreach (CatalogAsset a in m_Catalog.Vehicles)
            {
                string coupler = a.Definition.Spec.Coupler;
                if (coupler.Length == 0) continue;
                named++;
                Assert.That(a.Definition.Mode, Is.EqualTo(VehicleMode.Rail), a.FullId);
                Assert.That(CouplerTypes.Any(t => coupler == t || coupler.StartsWith(t + "-", StringComparison.Ordinal)), Is.True, $"{a.FullId}: {coupler}");
            }

            Assert.That(named, Is.GreaterThan(300), "the packs' trains, locomotives and wagons");
        }

        [Test]
        public void TheWagonsOfEveryGaugeHaveTheCouplerThereNow()
        {
            List<CatalogAsset> wagons = m_Catalog.Vehicles.Where(a => a.Package?.Id == "core.freight-parts" && a.Definition.Mode == VehicleMode.Rail).ToList();
            Assert.That(wagons, Is.Not.Empty);
            foreach (CatalogAsset a in wagons)
            {
                string gauge = a.Definition.Id.Substring(a.Definition.Id.LastIndexOf('-') + 1);
                Assert.That(a.Definition.Spec.Coupler, Is.EqualTo(gauge == "1520" ? "sa-3" : gauge is "1676" or "1600" or "1000" or "1067" ? "aar-knuckle" : "uic-screw"), a.FullId);
            }
        }

        [Test]
        public void OnlyTheModelsMeantToCoupleDoSo()
        {
            var pairs = new SortedSet<string>(StringComparer.Ordinal);
            foreach (TransitVehicleType t in Trains())
            {
                foreach (TransitVehicleType other in TransitVehicleCatalog.CouplesWith(t))
                {
                    Assert.That(other.GaugeMm, Is.EqualTo(t.GaugeMm), $"{t.AssetId} + {other.AssetId}");
                    Assert.That(other.Mode, Is.EqualTo(t.Mode), $"{t.AssetId} + {other.AssetId}");
                    pairs.Add(string.CompareOrdinal(t.AssetId, other.AssetId) < 0 ? $"{t.AssetId} + {other.AssetId}" : $"{other.AssetId} + {t.AssetId}");
                }
            }

            Assert.That(pairs, Is.EqualTo(MixedPairs));
        }

        [Test]
        public void ACarInsideAUnitDeclaresNoCoupler()
        {
            foreach (CatalogAsset a in m_Catalog.Vehicles)
            {
                VehicleSpec s = a.Definition.Spec;
                if (a.Definition.Role == "locomotive" || a.Package == null) continue; // a locomotive's wagons and coaches are cars of their own
                foreach (string car in s.Formation.Append(s.MiddleCar).Where(c => c.Length > 0 && c != a.Definition.Id).Distinct())
                {
                    CatalogAsset inside = m_Catalog.Find(AssetDefinition.FullId(a.Package.Id, car));
                    Assert.That(inside, Is.Not.Null, $"{a.FullId}: {car}");
                    Assert.That(inside.Definition.Spec.Coupler, Is.Empty, inside.FullId);
                }
            }
        }

        [Test]
        public void NoCoachIsOfferedAsATrainWithoutALocomotive()
        {
            // #1574: a coach (no traction of its own) runs inside a train that names it, never as one.
            string[] alone = TransitVehicleCatalog.Types.Where(t => m_Catalog.Find(t.AssetId) != null && TransitModes.GuidewayOf(t.Mode) == Guideway.Rail && t.Energy == EnergySource.None)
                .Select(t => t.AssetId).ToArray();
            Assert.That(alone, Is.Empty);
        }

        [Test]
        public void TheMiddleEastSleeperRunsBehindTheRegionsLocomotive()
        {
            TransitVehicleType train = Trains().Single(t => t.AssetId == "core.region-middle-east/me-intercity-loco");
            Assert.That(train.Cars, Is.EqualTo(10), "the locomotive, six day coaches and three sleepers");
            Assert.That(train.Seats, Is.EqualTo(6 * 72 + 3 * 20));
            Assert.That(TransitVehicleCatalog.Type("me-sleeper-coach"), Is.SameAs(train), "a line saved with the coach alone runs the whole train");
            Assert.That(TransitVehicleCatalog.Type("me-sleeper-coach*3"), Is.SameAs(train), "and so does one saved with several coupled");
        }

        [Test]
        public void TheFourCarIntercityUnitRunsTwoCoupled()
        {
            TransitVehicleType one = Trains().Single(t => t.AssetId == "core.vehicles-china/cn-crh6a-a-end");
            Assert.That(TransitVehicleCatalog.MaxUnits(one), Is.EqualTo(2));
            Assert.That(TransitVehicleCatalog.WithUnits(one, 2).Cars, Is.EqualTo(8));
        }
    }
}
