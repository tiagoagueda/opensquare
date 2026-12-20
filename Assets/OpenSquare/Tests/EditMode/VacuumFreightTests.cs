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
    /// Container trains in a vacuum tube (#1228): the future pack's power capsule
    /// at each end of its flat wagons runs in the tube and nowhere else, ordinary
    /// freight never in a tube, a yard on a tube offers only the tube's stock and
    /// sends its container train by default, and the train reverses at a terminus
    /// with no run-round.
    /// </summary>
    public class VacuumFreightTests
    {
        const string Capsule = "core.vehicles-future/fu-vacuum-freight-capsule";
        const string Flat = "core.vehicles-future/fu-vacuum-flat-wagon";
        const string DeElectric = "core.vehicles-germany/de-freight-electric";
        const string DeHopper = "core.vehicles-germany/de-hopper-wagon";

        static readonly YardTrack Tube = new YardTrack(RailRules.StandardGaugeMm, false, false, default, RailKind.VacuumTube);
        static readonly YardTrack StandardWired = new YardTrack(RailRules.StandardGaugeMm, true, false);

        static byte Lane(RailKind kind) => (byte)(kind + 1);

        readonly List<ModPackage> m_Packages = new List<ModPackage>();
        AssetCatalog m_Catalog;

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.vehicles-future")))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail("core.vehicles-future not found; run python3 Tools/assets/country_vehicles.py");
            return null;
        }

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = RailRules.Default();
            FreightTrains.Clear();
            foreach (string id in new[] { "core.vehicles-future", "core.vehicles-germany" })
            {
                m_Packages.Add(ModPackage.Open(Path.Combine(PackagesFolder(), id)));
            }

            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(m_Packages, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TearDown]
        public void TearDown()
        {
            FreightTrains.Clear();
            RailRules.Current = null;
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
        }

        static List<string> Ids(IEnumerable<CatalogAsset> assets) => assets.Select(a => a.FullId).ToList();

        TransitVehicleType TubeTrain() => FreightTrains.Make(m_Catalog.Find(Capsule), m_Catalog.Find(Flat));

        [Test]
        public void TheTubesContainerTrainRunsInTheTubeAndOrdinaryFreightNever()
        {
            TransitVehicleType tube = TubeTrain();
            Assert.That(TrainRoutes.KindOf(tube), Is.EqualTo(RailKind.VacuumTube));
            Assert.That(TrainRoutes.KindOf(RailFreight.Train), Is.EqualTo(RailKind.Heavy));
            Assert.That(TrainRoutes.KindOf(tube.Mode), Is.EqualTo(RailKind.Heavy), "the freight system's track stays the main line");

            int gauge = TrainRoutes.GaugeOf(tube, RailRules.Current);
            Assert.That(TrainRoutes.CanRun(tube, gauge, Lane(RailKind.VacuumTube), RailRules.StandardGaugeMm, false, false, false), Is.True, "the tube drives it");
            foreach (RailKind other in new[] { RailKind.Heavy, RailKind.Commuter, RailKind.HighSpeed, RailKind.Maglev, RailKind.Metro, RailKind.Rack })
            {
                Assert.That(TrainRoutes.CanRun(tube, gauge, Lane(other), RailRules.StandardGaugeMm, true, false, false), Is.False, $"never on {other}");
            }

            Assert.That(TrainRoutes.CanRun(RailFreight.Train, RailRules.StandardGaugeMm, Lane(RailKind.VacuumTube), RailRules.StandardGaugeMm, true, false, false), Is.False,
                "ordinary freight never in a tube");
            TransitVehicleType hopper = FreightTrains.Make(m_Catalog.Find(DeElectric), m_Catalog.Find(DeHopper));
            Assert.That(TrainRoutes.CanRun(hopper, RailRules.StandardGaugeMm, Lane(RailKind.VacuumTube), RailRules.StandardGaugeMm, true, false, false), Is.False);
            Assert.That(TrainRoutes.CanRun(hopper, RailRules.StandardGaugeMm, Lane(RailKind.Heavy), RailRules.StandardGaugeMm, true, false, false), Is.True);

            // The maglev and the tube's passenger pods keep their own rules.
            Assert.That(TrainRoutes.KindRunsOn(RailKind.Heavy, RailKind.VacuumTube), Is.False);
            Assert.That(TrainRoutes.KindRunsOn(RailKind.VacuumTube, RailKind.Heavy), Is.False);
            Assert.That(TrainRoutes.KindRunsOn(RailKind.Maglev, RailKind.VacuumTube), Is.False);
            Assert.That(TrainRoutes.OwnFreightTrack(RailKind.Maglev), Is.False);
        }

        [Test]
        public void ItIsACapsuleAtEachEndOfEightFlatsAndReversesWithNoRunRound()
        {
            AssetDefinition capsule = m_Catalog.Find(Capsule).Definition, flat = m_Catalog.Find(Flat).Definition;
            Assert.That(FreightTrains.IsLocomotive(capsule) && FreightTrains.IsWagon(flat), Is.True);
            Assert.That(FreightTrains.TwoEnded(capsule), Is.True);
            Assert.That(FreightTrains.TwoEnded(m_Catalog.Find(DeElectric).Definition), Is.False, "a locomotive with its wagons behind");
            Assert.That(FreightTrains.WagonsBehind(capsule), Is.EqualTo(8));

            TransitVehicleType train = TubeTrain();
            Assert.That(train.Cars, Is.EqualTo(10));
            Assert.That(train.EndCars, Is.EqualTo(2), "a capsule at each end");
            Assert.That(train.AssetId, Is.EqualTo(Capsule));
            Assert.That(train.MiddleAssetId, Is.EqualTo(Flat));
            Assert.That(train.LengthMetres, Is.EqualTo(capsule.DepthMetres * 2 + flat.DepthMetres * 8).Within(0.01));
            Assert.That(train.CargoKg, Is.EqualTo((long)System.Math.Round(flat.CargoTonnes * 1000) * 8));
            Assert.That(FreightTrains.CargoKindOf(train), Is.EqualTo("container"));
            Assert.That(train.MaxSpeedKmh, Is.EqualTo(600f), "its own 600 km/h, alone in its tube: not held to the main line's freight speed");

            Assert.That(RunRound.Needs(train), Is.False);
            Assert.That(RunRound.AtTerminus(train, false), Is.EqualTo(0));
            Assert.That(RunRound.OverRound(train, 2, 2), Is.EqualTo(0));
        }

        [Test]
        public void AYardOnATubeOffersOnlyTheTubesStockAndSendsItsContainerTrain()
        {
            Assert.That(Tube.OwnTrains, Is.True);
            Assert.That(StandardWired.OwnTrains, Is.False);
            Assert.That(new YardTrack(RailRules.StandardGaugeMm, true, false, default, RailKind.Commuter).Kind, Is.EqualTo(RailKind.Heavy),
                "commuter track is the main line's for freight");
            Assert.That(Tube, Is.Not.EqualTo(new YardTrack(RailRules.StandardGaugeMm, false, false)));

            Assert.That(Ids(FreightTrains.Locomotives(m_Catalog, Tube)), Is.EqualTo(new[] { Capsule }));
            Assert.That(Ids(FreightTrains.Wagons(m_Catalog, Tube)), Is.EqualTo(new[] { Flat }));
            Assert.That(Ids(FreightTrains.Locomotives(m_Catalog, StandardWired)), Has.No.Member(Capsule).And.Member(DeElectric));
            Assert.That(Ids(FreightTrains.Wagons(m_Catalog, StandardWired)), Has.No.Member(Flat).And.Member(DeHopper));
            Assert.That(Ids(FreightTrains.Wagons(m_Catalog, RailRules.StandardGaugeMm)), Has.No.Member(Flat));
            Assert.That(FreightTrains.WagonFor(m_Catalog, Tube, "timber"), Is.Null, "the tube carries containers only");
            Assert.That(FreightTrains.TimberTrain(m_Catalog, Tube, null, null), Is.Null);

            Assert.That(FreightTrains.Refusal(m_Catalog, Capsule, Flat, Tube), Is.Null);
            Assert.That(FreightTrains.Refusal(m_Catalog, Capsule, Flat, StandardWired), Is.Not.Null);
            Assert.That(FreightTrains.Refusal(m_Catalog, DeElectric, DeHopper, Tube), Is.Not.Null);
            Assert.That(FreightTrains.Refusal(m_Catalog, Capsule, DeHopper, Tube), Is.Not.Null, "no ordinary wagon in the tube");
            Assert.That(FreightTrains.Refusal(m_Catalog, DeElectric, Flat, StandardWired), Is.Not.Null, "no tube flat on the main line");
            Assert.That(FreightTrains.StillFits(m_Catalog, Capsule, Flat, Tube), Is.True);
            Assert.That(FreightTrains.StillFits(m_Catalog, Capsule, Flat, StandardWired), Is.False);

            TransitVehicleType sent = FreightTrains.DefaultTrain(m_Catalog, Tube);
            Assert.That(sent, Is.SameAs(TubeTrain()), "the capsule and its own flats");
            Assert.That(TransitVehicleCatalog.Type(sent.Id), Is.SameAs(sent));
            Assert.That(FreightTrains.DefaultTrain(m_Catalog, StandardWired), Is.Null, "the main line's yards send the container train");
            long before = new System.DateTime(2030, 1, 1, 0, 0, 0, System.DateTimeKind.Utc).Subtract(new System.DateTime(1970, 1, 1, 0, 0, 0, System.DateTimeKind.Utc)).Ticks / 10_000;
            Assert.That(FreightTrains.DefaultTrain(m_Catalog, Tube, before), Is.Null, "not on sale before 2045");
        }

        [Test]
        public void NothingInTheTubesRulesTurnsAFreightTrainAwayFromAStation()
        {
            var noAirlocks = new TransportFacilityType { Id = "probe-station", Kind = TransportFacilityKind.RailStation, Airlocks = 0, PlatformMetres = 160f };
            var airlocks = new TransportFacilityType { Id = "probe-tube-station", Kind = TransportFacilityKind.RailStation, Airlocks = 4, PlatformMetres = 160f };
            Assert.That(RailStations.CallsAt(airlocks, TransitMode.Freight), Is.True);
            Assert.That(RailStations.CallsAt(noAirlocks, TransitMode.Freight), Is.True, "freight trains are loaded at yards and stations alike");
            Assert.That(RailStations.CallsAt(noAirlocks, TransitMode.VacuumTube), Is.False, "the passenger pods still need airlocks");
            Assert.That(RailStations.Fits(airlocks, TubeTrain()), Is.True, "137 m of capsules and flats fit a 160 m platform");
        }
    }
}
