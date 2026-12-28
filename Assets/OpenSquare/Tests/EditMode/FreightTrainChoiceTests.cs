using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The train a freight yard sends out (#919, <see cref="FreightTrains"/>):
    /// the stock offered for a yard's track, the train made of a locomotive and
    /// its wagons, and why a choice is refused.
    /// </summary>
    public class FreightTrainChoiceTests
    {
        static readonly YardTrack StandardDiesel = new YardTrack(RailRules.StandardGaugeMm, false, false);
        static readonly YardTrack StandardWired = new YardTrack(RailRules.StandardGaugeMm, true, false);
        static readonly YardTrack IberianWired = new YardTrack(RailRules.IberianGaugeMm, true, false);

        const string DeDiesel = "core.vehicles-germany/de-freight-diesel";
        const string DeElectric = "core.vehicles-germany/de-freight-electric";
        const string DeShunter = "core.vehicles-germany/de-shunter";
        const string DeHopper = "core.vehicles-germany/de-hopper-wagon";
        const string DeTank = "core.vehicles-germany/de-tank-wagon";
        const string PtElectric = "core.vehicles-portugal/pt-freight-electric";
        const string PtTank = "core.vehicles-portugal/pt-tank-wagon";
        const string DeLogs = "core.vehicles-germany/de-log-wagon";
        const string PtLogs = "core.vehicles-portugal/pt-log-wagon";

        readonly List<ModPackage> m_Packages = new List<ModPackage>();
        AssetCatalog m_Catalog;

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.vehicles-germany")))
                    {
                        return candidate;
                    }
                }
            }

            Assert.Fail("core.vehicles-* not found; run python3 Tools/assets/country_vehicles.py");
            return null;
        }

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            foreach (string id in new[] { "core.vehicles-germany", "core.vehicles-portugal" })
            {
                m_Packages.Add(ModPackage.Open(Path.Combine(PackagesFolder(), id)));
            }

            var errors = new List<string>();
            m_Catalog = AssetCatalog.Build(m_Packages, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void ASavedTrainIsMadeUpAgainAsItWas()
        {
            TransitVehicleType own = FreightTrains.Make(m_Catalog.Find(DeDiesel), m_Catalog.Find(DeTank), 7);
            FreightRunRecord a = FreightRunRecord.Of(3, 1, TerminalServiceKind.Goods, own, StockClass.Oil, 900);
            Assert.That((a.Locomotive, a.Wagon, a.Wagons), Is.EqualTo((DeDiesel, DeTank, 7)));
            var stream = new MemoryStream();
            FreightRunRecord.Write(new BinaryWriter(stream), new[] { a });
            stream.Position = 0;
            FreightTrains.Clear(); // a fresh process knows no made-up train
            TransitVehicleType back = FreightRunRecord.Read(new BinaryReader(stream))[0].OwnTrain(m_Catalog);
            Assert.That(back.Id, Is.EqualTo(own.Id));
            Assert.That(back.LengthMetres, Is.EqualTo(own.LengthMetres));
            Assert.That(back.CargoKg, Is.EqualTo(own.CargoKg));

            a.Wagon = "someone.trains/ghost";
            Assert.That(a.OwnTrain(m_Catalog), Is.Null, "stock no longer loaded: the service's own train");
            a.Wagon = DeElectric;
            Assert.That(a.OwnTrain(m_Catalog), Is.Null, "a locomotive is no wagon");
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

        [Test]
        public void TheYardsGaugeAndPowerDecideTheStockOffered()
        {
            List<string> unwired = Ids(FreightTrains.Locomotives(m_Catalog, StandardDiesel));
            Assert.That(unwired, Does.Contain(DeDiesel).And.Contain(DeShunter));
            Assert.That(unwired, Has.No.Member(DeElectric), "no wires, no electric locomotive");
            Assert.That(unwired.Any(id => id.StartsWith("core.vehicles-portugal/")), Is.False, "Iberian-gauge stock is not offered on standard gauge");
            Assert.That(unwired, Is.Ordered.Using((IComparer<string>)System.StringComparer.Ordinal), "by full id, the same on every machine");

            List<string> wired = Ids(FreightTrains.Locomotives(m_Catalog, StandardWired));
            Assert.That(wired, Does.Contain(DeElectric).And.Contain(DeDiesel), "a diesel runs under wires too");

            List<string> iberian = Ids(FreightTrains.Locomotives(m_Catalog, IberianWired));
            Assert.That(iberian, Does.Contain(PtElectric));
            Assert.That(iberian.Any(id => id.StartsWith("core.vehicles-germany/")), Is.False);

            List<string> wagons = Ids(FreightTrains.Wagons(m_Catalog, RailRules.StandardGaugeMm));
            Assert.That(wagons, Does.Contain(DeHopper).And.Contain(DeTank));
            Assert.That(wagons, Has.No.Member(PtTank));
            Assert.That(wagons, Has.No.Member(DeDiesel), "locomotives are not wagons");
            Assert.That(Ids(FreightTrains.Wagons(m_Catalog, RailRules.IberianGaugeMm)), Does.Contain(PtTank).And.No.Member(DeTank));
        }

        [Test]
        public void ATrainIsItsLocomotiveAndItsUsualNumberOfWagons()
        {
            CatalogAsset loco = m_Catalog.Find(DeDiesel), hopper = m_Catalog.Find(DeHopper);
            TransitVehicleType train = FreightTrains.Make(loco, hopper);
            int wagons = loco.Definition.Spec.TrainCars - 1;
            Assert.That(wagons, Is.GreaterThan(1));
            Assert.That(train.Mode, Is.EqualTo(TransitMode.Freight));
            Assert.That(train.Cars, Is.EqualTo(wagons + 1));
            Assert.That(train.EndCars, Is.EqualTo(1));
            Assert.That(train.AssetId, Is.EqualTo(DeDiesel));
            Assert.That(train.MiddleAssetId, Is.EqualTo(DeHopper));
            Assert.That(train.CargoKg, Is.EqualTo((long)System.Math.Round(hopper.Definition.CargoTonnes * 1000) * wagons));
            Assert.That(train.LengthMetres, Is.EqualTo(loco.Definition.DepthMetres + hopper.Definition.DepthMetres * wagons).Within(0.01));
            Assert.That(train.Capacity, Is.EqualTo(0), "no passengers");
            Assert.That(train.MaxSpeedKmh, Is.LessThanOrEqualTo(RailFreight.MaxSpeedKmh));

            // Its id is the pair's, short enough for a line's save, and the catalog finds it.
            Assert.That(train.Id, Is.EqualTo(FreightTrains.TypeIdOf(DeDiesel, DeHopper)));
            Assert.That(train.Id, Does.StartWith(FreightTrains.IdPrefix));
            Assert.That(System.Text.Encoding.UTF8.GetByteCount(train.Id), Is.LessThanOrEqualTo(TransitVehicleCatalog.MaxIdBytes));
            Assert.That(FreightTrains.TypeIdOf(DeDiesel, DeTank), Is.Not.EqualTo(train.Id));
            Assert.That(TransitVehicleCatalog.Type(train.Id), Is.SameAs(train));
            Assert.That(FreightTrains.Make(loco, hopper), Is.SameAs(train), "made once");

            // A shunter has no usual train: it hauls as many wagons as the container train.
            Assert.That(FreightTrains.Make(m_Catalog.Find(DeShunter), hopper).Cars, Is.EqualTo(RailFreight.Wagons + 1));

            // The default stays the container train, with its 960 t.
            Assert.That(FreightTrains.TypeIdOf(string.Empty, string.Empty), Is.EqualTo(RailFreight.TypeId));
            Assert.That(FreightTrains.CargoKg(RailFreight.Train), Is.EqualTo(RailFreight.TrainKg));
            Assert.That(FreightTrains.CargoKg(train), Is.EqualTo(train.CargoKg));
        }

        [Test]
        public void AChoiceThatDoesNotFitTheYardIsRefused()
        {
            Assert.That(FreightTrains.Refusal(m_Catalog, string.Empty, string.Empty, StandardDiesel), Is.Null, "the container train");
            Assert.That(FreightTrains.Refusal(m_Catalog, DeDiesel, DeHopper, StandardDiesel), Is.Null);
            Assert.That(FreightTrains.Refusal(m_Catalog, DeElectric, DeHopper, StandardWired), Is.Null);
            Assert.That(FreightTrains.Refusal(m_Catalog, DeDiesel, string.Empty, StandardDiesel), Is.Not.Null, "both or neither");
            Assert.That(FreightTrains.Refusal(m_Catalog, DeElectric, DeHopper, StandardDiesel), Is.Not.Null, "no wires");
            Assert.That(FreightTrains.Refusal(m_Catalog, PtElectric, PtTank, StandardWired), Is.Not.Null, "Iberian gauge");
            Assert.That(FreightTrains.Refusal(m_Catalog, DeDiesel, PtTank, StandardDiesel), Is.Not.Null, "wagons of another gauge");
            Assert.That(FreightTrains.Refusal(m_Catalog, DeHopper, DeDiesel, StandardDiesel), Is.Not.Null, "the wrong way round");
            Assert.That(FreightTrains.Refusal(m_Catalog, "someone.trains/ghost", DeHopper, StandardDiesel), Is.Not.Null, "not loaded");
            Assert.That(FreightTrains.Refusal(m_Catalog, new string('x', FreightTrains.MaxIdBytes + 1), DeHopper, StandardDiesel), Is.Not.Null);
        }

        [Test]
        public void EachCargoIsWorkedItsOwnWayByItsPayload()
        {
            RailRules rules = RailRules.Default();
            const int Sidings = RailFreight.SecondsPerWagon, Shed = 90;

            // The container train at the sidings: two boxes at 180 s a move; three times that at a goods shed.
            Assert.That(FreightTrains.SecondsPerWagon(RailFreight.Train, Sidings, rules), Is.EqualTo(360));
            Assert.That(FreightTrains.SecondsPerWagon(RailFreight.Train, Shed, rules), Is.EqualTo(1080));
            Assert.That(RailFreight.HandlingSeconds(RailFreight.TrainKg, 30, RailFreight.KgPerWagon), Is.EqualTo(RailFreight.HandlingSeconds(RailFreight.TrainKg)));
            Assert.That(RailFreight.HandlingSeconds(0, 30, RailFreight.KgPerWagon), Is.EqualTo(0));
            Assert.That(RailFreight.HandlingSeconds(1, 45, 70_000), Is.EqualTo(RailFreight.ShuntMinutes * 60 + 45), "a part-filled wagon takes a whole one's time");

            // The same 60 t, at the real rates: by the box, through a hopper at 500 t an hour, by pump, by forklift.
            int Wagon(string kind, long kg) => RailFreight.SecondsPerWagonOf(rules.HandlingOf(kind), kg, Sidings);
            Assert.That(Wagon("container", 60_000), Is.EqualTo(360));
            Assert.That(Wagon("bulk", 60_000), Is.EqualTo(432));
            Assert.That(Wagon("liquid", 60_000), Is.EqualTo(900 + 3258), "about 70 minutes");
            Assert.That(Wagon("general", 60_000), Is.EqualTo(300 + 6900), "two hours");
            Assert.That(Wagon("vehicles", 20_000), Is.GreaterThan(Wagon("container", 20_000)), "cars driven on, each chained down");
            Assert.That(Wagon("bulk", 90_000), Is.GreaterThan(Wagon("bulk", 60_000)), "a heavier load takes longer");
            Assert.That(rules.HandlingOf("livestock"), Is.SameAs(rules.HandlingOf(RailRules.FallbackCargoKind)), "other kinds go as general goods");
            // Logs by grapple (#939): 10 minutes a wagon and 30 s a tonne, a 63 t stanchion wagon in about 40 minutes.
            Assert.That(rules.HandlingOf("timber").Kind, Is.EqualTo("timber"));
            Assert.That(Wagon("timber", 63_000), Is.EqualTo(600 + 1890));
            Assert.That(Wagon("timber", 60_000), Is.GreaterThan(Wagon("bulk", 60_000)), "slower than tipping through a hopper");
            Assert.That(Wagon("timber", 60_000), Is.LessThan(Wagon("general", 60_000)), "quicker than pallet by pallet");
            Assert.That(RailRules.Default().Clone().HandlingOf("bulk").MillisecondsPerTonne, Is.EqualTo(rules.HandlingOf("bulk").MillisecondsPerTonne));

            // A chosen train is worked by its wagons' kind and payload.
            TransitVehicleType hoppers = FreightTrains.Make(m_Catalog.Find(DeDiesel), m_Catalog.Find(DeHopper));
            TransitVehicleType tanks = FreightTrains.Make(m_Catalog.Find(DeDiesel), m_Catalog.Find(DeTank));
            AssetDefinition hopper = m_Catalog.Find(DeHopper).Definition;
            Assert.That(hoppers.CargoKind, Is.EqualTo(hopper.Spec.CargoKind));
            Assert.That(hoppers.WagonKg, Is.EqualTo((long)System.Math.Round(hopper.CargoTonnes * 1000)));
            Assert.That(FreightTrains.WagonKg(hoppers), Is.EqualTo(hoppers.WagonKg));
            Assert.That(FreightTrains.SecondsPerWagon(hoppers, Sidings, rules), Is.EqualTo(Wagon(hopper.Spec.CargoKind, hoppers.WagonKg)));
            Assert.That(FreightTrains.SecondsPerWagon(tanks, Sidings, rules), Is.EqualTo(Wagon("liquid", tanks.WagonKg)));
        }

        /// <summary>
        /// Logs and lumber are timber (#939): the yard takes the stanchion wagon on its
        /// gauge for them, and a train of them is worked as timber.
        /// </summary>
        [Test]
        public void AYardTakesTheStanchionWagonForTimber()
        {
            Assert.That(FreightTrains.CargoKindOf(Core.Economy.CargoClass.Timber), Is.EqualTo("timber"));
            Assert.That(FreightTrains.CargoKindOf(Core.Economy.CargoClass.Bulk), Is.EqualTo("bulk"));
            Assert.That(FreightTrains.CargoKindOf(Core.Economy.CargoClass.Refrigerated), Is.EqualTo("chilled"));
            Assert.That(FreightTrains.CargoKindOf(Core.Economy.CargoClass.Livestock), Is.EqualTo("livestock"));
            Assert.That(FreightTrains.CargoKindOf(Core.Economy.CargoClass.None), Is.Empty);
            Assert.That(VehicleSpec.CargoKinds, Has.Member("timber"));

            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.StandardGaugeMm, "timber")?.FullId, Is.EqualTo(DeLogs));
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.IberianGaugeMm, "timber")?.FullId, Is.EqualTo(PtLogs), "on the yard's gauge");
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.StandardGaugeMm, FreightTrains.CargoKindOf(Core.Economy.CargoClass.Timber))?.FullId, Is.EqualTo(DeLogs));
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.StandardGaugeMm, "liquid")?.FullId, Is.EqualTo(DeTank));
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.CapeGaugeMm, "timber"), Is.Null, "none on that gauge");
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.StandardGaugeMm, "livestock"), Is.Null, "no wagon of that kind");
            Assert.That(FreightTrains.WagonFor(m_Catalog, RailRules.StandardGaugeMm, string.Empty), Is.Null);

            TransitVehicleType logs = FreightTrains.Make(m_Catalog.Find(DeDiesel), m_Catalog.Find(DeLogs));
            Assert.That(FreightTrains.CargoKindOf(logs), Is.EqualTo("timber"));
            Assert.That(logs.WagonKg, Is.EqualTo(63_000));
            RailRules rules = RailRules.Default();
            Assert.That(FreightTrains.SecondsPerWagon(logs, RailFreight.SecondsPerWagon, rules),
                Is.EqualTo(RailFreight.SecondsPerWagonOf(rules.HandlingOf("timber"), 63_000, RailFreight.SecondsPerWagon)));
        }

        static Consignment Goods(Core.Economy.CargoClass cargo, long kg, int line = 1, long board = 10) =>
            new Consignment { Cargo = cargo, MassKg = kg, Line = line, BoardKey = board, AlightKey = 99, ToFirm = -1 };

        /// <summary>
        /// A yard sends its timber train when timber is the largest share by mass of
        /// the goods waiting there for the service (#939); otherwise, on a tie, or
        /// with nothing waiting, the player's train.
        /// </summary>
        [Test]
        public void AYardSendsTimberWhenTimberIsMostOfWhatWaits()
        {
            var waiting = new List<Consignment>
            {
                Goods(Core.Economy.CargoClass.Timber, 30_000),
                Goods(Core.Economy.CargoClass.General, 20_000),
                Goods(Core.Economy.CargoClass.Bulk, 25_000),
                Goods(Core.Economy.CargoClass.Bulk, 90_000, line: 2),
                Goods(Core.Economy.CargoClass.Bulk, 90_000, board: 11),
            };
            Assert.That(FreightTrains.MostWaiting(waiting, 1, 10), Is.EqualTo(Core.Economy.CargoClass.Timber), "the largest share, not half");
            Assert.That(FreightTrains.SendsTimber(waiting, 1, 10), Is.True);
            Assert.That(FreightTrains.SendsTimber(waiting, 2, 10), Is.False, "another service's goods");
            Assert.That(FreightTrains.SendsTimber(waiting, 1, 11), Is.False, "goods waiting at the other end");

            waiting.Add(Goods(Core.Economy.CargoClass.Bulk, 10_000));
            Assert.That(FreightTrains.MostWaiting(waiting, 1, 10), Is.EqualTo(Core.Economy.CargoClass.Bulk), "35 t of bulk outweighs 30 t of timber");
            Assert.That(FreightTrains.SendsTimber(waiting, 1, 10), Is.False);

            waiting.Add(Goods(Core.Economy.CargoClass.Timber, 5_000));
            Assert.That(FreightTrains.MostWaiting(waiting, 1, 10), Is.Null, "a tie");
            Assert.That(FreightTrains.SendsTimber(waiting, 1, 10), Is.False, "a tie keeps the player's train");

            Assert.That(FreightTrains.MostWaiting(new List<Consignment>(), 1, 10), Is.Null);
            Assert.That(FreightTrains.SendsTimber(null, 1, 10), Is.False);
        }

        /// <summary>
        /// The timber train a yard sends (#939): the stanchion wagon on its gauge behind
        /// the player's locomotive when it fits the track, else one from the wagon's
        /// own package; none when the player's wagons are the stanchion wagons
        /// already, or when no stanchion wagon runs on the gauge.
        /// </summary>
        [Test]
        public void AYardsTimberTrainIsTheStanchionWagonOnItsGauge()
        {
            TransitVehicleType chosen = FreightTrains.TimberTrain(m_Catalog, StandardWired, DeElectric, DeHopper);
            Assert.That(chosen, Is.Not.Null);
            Assert.That(chosen.AssetId, Is.EqualTo(DeElectric), "the player's locomotive");
            Assert.That(chosen.MiddleAssetId, Is.EqualTo(DeLogs));
            Assert.That(FreightTrains.CargoKindOf(chosen), Is.EqualTo("timber"));

            TransitVehicleType fallback = FreightTrains.TimberTrain(m_Catalog, StandardDiesel, DeElectric, DeHopper);
            Assert.That(fallback, Is.Not.Null);
            Assert.That(fallback.AssetId, Is.Not.EqualTo(DeElectric), "an electric locomotive does not fit unwired track");
            Assert.That(Ids(FreightTrains.Locomotives(m_Catalog, StandardDiesel)), Has.Member(fallback.AssetId));
            Assert.That(fallback.AssetId, Does.StartWith("core.vehicles-germany/"), "from the wagon's own package");

            TransitVehicleType none = FreightTrains.TimberTrain(m_Catalog, StandardDiesel, null, null);
            Assert.That(none, Is.Not.Null, "a yard sending the container train has a timber train too");
            Assert.That(none.MiddleAssetId, Is.EqualTo(DeLogs));

            TransitVehicleType iberian = FreightTrains.TimberTrain(m_Catalog, IberianWired, PtElectric, PtTank);
            Assert.That(iberian?.MiddleAssetId, Is.EqualTo(PtLogs), "on the yard's gauge");
            Assert.That(iberian.AssetId, Is.EqualTo(PtElectric));

            Assert.That(FreightTrains.TimberTrain(m_Catalog, StandardWired, DeElectric, DeLogs), Is.Null, "the player's train carries logs already");
            Assert.That(FreightTrains.TimberTrain(m_Catalog, new YardTrack(RailRules.CapeGaugeMm, true, false), null, null), Is.Null, "no stanchion wagon on that gauge");
        }

        /// <summary>A metre-gauge yard in the Alps sends the metre-gauge stanchion wagon behind the metre-gauge locomotive (#939).</summary>
        [Test]
        public void AMetreGaugeYardSendsTheMetreGaugeStanchionWagon()
        {
            using ModPackage swiss = ModPackage.Open(Path.Combine(PackagesFolder(), "core.vehicles-switzerland"));
            var errors = new List<string>();
            AssetCatalog catalog = AssetCatalog.Build(new[] { swiss }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            var metre = new YardTrack(RailRules.MetreGaugeMm, true, false);
            TransitVehicleType logs = FreightTrains.TimberTrain(catalog, metre, null, null);
            Assert.That(logs, Is.Not.Null);
            Assert.That(logs.MiddleAssetId, Is.EqualTo("core.vehicles-switzerland/ch-metre-log-wagon"));
            Assert.That(logs.AssetId, Is.EqualTo("core.vehicles-switzerland/ch-metre-freight"));
            Assert.That(FreightTrains.TimberTrain(catalog, new YardTrack(RailRules.MetreGaugeMm, false, false), null, null), Is.Null, "no diesel for unwired metre-gauge track");
            Assert.That(FreightTrains.TimberTrain(catalog, StandardWired, null, null)?.MiddleAssetId, Is.EqualTo("core.vehicles-switzerland/ch-log-wagon"));
        }

        [Test]
        public void AYardsTrackIsSetFromTheRulesGauges()
        {
            List<int> gauges = FreightTrains.YardGauges(RailRules.Default());
            Assert.That(gauges[0], Is.EqualTo(RailRules.Default().Kind(RailKind.Heavy).GaugeMm), "the main lines' first");
            Assert.That(gauges, Does.Contain(RailRules.StandardGaugeMm));
            Assert.That(gauges, Is.Unique);
            Assert.That(gauges, Has.All.InRange(YardTrack.MinGaugeMm, YardTrack.MaxGaugeMm));

            // Set to unwired track, an electric train no longer fits and is cleared; a diesel one stays, and so does stock not loaded.
            Assert.That(FreightTrains.StillFits(m_Catalog, DeElectric, DeHopper, StandardWired), Is.True);
            Assert.That(FreightTrains.StillFits(m_Catalog, DeElectric, DeHopper, StandardDiesel), Is.False);
            Assert.That(FreightTrains.StillFits(m_Catalog, DeDiesel, DeHopper, StandardDiesel), Is.True);
            Assert.That(FreightTrains.StillFits(m_Catalog, DeDiesel, DeHopper, IberianWired), Is.False, "another gauge");
            Assert.That(FreightTrains.StillFits(m_Catalog, "someone.trains/ghost", DeHopper, IberianWired), Is.True);
        }

        [Test]
        public void AYardWithNoTrackTakesUnwiredMainLineTrack()
        {
            YardTrack none = YardTrack.Unwired(RailRules.Default());
            Assert.That(none.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
            Assert.That(none.Wired || none.ThirdRail, Is.False);
            Assert.That(none, Is.EqualTo(StandardDiesel));
        }
    }
}
