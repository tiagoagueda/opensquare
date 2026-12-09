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
    /// The four-axle intercity locomotives of one family (#940): Portugal's
    /// pt-intercity-loco (after the CP 5600 series) and Spain's two versions of
    /// the 252 series, es-intercity-loco (Iberian gauge, 3 kV DC and 25 kV) and
    /// es-intercity-loco-standard (standard gauge, for the high-speed lines).
    /// Their figures, gauges and power systems, their pantographs and lamps by
    /// end, their coupler, the coaches each hauls, and the route rules that keep
    /// each to its own track.
    /// </summary>
    public class IntercityLocomotiveTests
    {
        const string Portugal = "core.vehicles-portugal", Spain = "core.vehicles-spain";
        const string Cp = "pt-intercity-loco", Es = "es-intercity-loco", EsStandard = "es-intercity-loco-standard";

        static string PackFolder(string pack)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", pack);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{pack} not found; run python3 Tools/assets/country_vehicles.py");
            return null;
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> Read(string pack, params string[] ids)
        {
            using ModPackage package = ModPackage.Open(PackFolder(pack));
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets.Where(a => ids.Contains(a.Id))
                .ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> All() =>
            Read(Portugal, Cp, "pt-intercity-coach")
                .Concat(Read(Spain, Es, EsStandard, "es-intercity-coach", "es-intercity-coach-standard"))
                .ToDictionary(p => p.Key, p => p.Value);

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> all, string pack, string id)
        {
            AssetDefinition loco = all[id].asset;
            AssetDefinition coach = all[loco.Spec.MiddleCar].asset;
            TransitMode? mode = TransitVehicleCatalog.ModeOf(loco);
            Assert.That(mode, Is.Not.Null, id);
            return TransitVehicleCatalog.FromTrain(id, loco.Name, mode.Value, AssetDefinition.FullId(pack, id), loco,
                AssetDefinition.FullId(pack, coach.Id), coach);
        }

        [Test]
        public void TheLocomotivesHaveTheirSeriesFigures()
        {
            var all = All();
            Assert.That(all.Keys, Is.EquivalentTo(new[] { Cp, "pt-intercity-coach", Es, EsStandard, "es-intercity-coach", "es-intercity-coach-standard" }));

            // The 5600: 25 kV only, Iberian gauge, 87 t, 20.45 m over the buffers, 220 km/h in Portugal.
            AssetDefinition cp = all[Cp].asset;
            Assert.That(cp.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm));
            Assert.That(cp.Spec.SecondGaugeMm, Is.Zero);
            Assert.That(cp.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz }));
            Assert.That(cp.MaxSpeedKmh, Is.EqualTo(220.0));
            Assert.That(cp.Spec.EmptyMassTonnes, Is.EqualTo(87.0));
            Assert.That(cp.DepthMetres, Is.EqualTo(20.45).Within(0.01));
            Assert.That(cp.Available.Value.Year, Is.EqualTo(1993));

            // The 252: both versions dual-system, 90 t, 20.38 m over the buffers.
            AssetDefinition es = all[Es].asset, std = all[EsStandard].asset;
            Assert.That(std.Available.Value.Year, Is.EqualTo(1991), "the first, standard-gauge units");
            Assert.That(es.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm));
            Assert.That(std.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
            Assert.That(es.Spec.PowerSystems, Is.EquivalentTo(new[] { PowerSystem.Dc3kV, PowerSystem.Ac25kV50Hz }));
            Assert.That(std.Spec.PowerSystems, Is.EquivalentTo(new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Dc3kV }));
            Assert.That(es.Spec.LineKind, Is.EqualTo("intercity"));
            Assert.That(std.Spec.LineKind, Is.EqualTo("high_speed"), "built for the standard-gauge high-speed line");
            Assert.That(cp.Spec.LineKind, Is.EqualTo("intercity"));

            foreach (AssetDefinition a in new[] { cp, es, std })
            {
                Assert.That(a.Role, Is.EqualTo("locomotive"), a.Id);
                Assert.That(a.Spec.Axles, Is.EqualTo(4), $"{a.Id}: Bo'Bo'");
                Assert.That(a.Spec.PowerKw, Is.EqualTo(5600.0), a.Id);
                Assert.That(a.Spec.Primary, Is.EqualTo(EnergySource.OverheadWire), a.Id);
                Assert.That(a.WidthMetres, Is.EqualTo(3.0).Within(0.005), a.Id);
                Assert.That(a.Spec.GrossMassTonnes / a.Spec.Axles, Is.LessThanOrEqualTo(25.0), $"{a.Id}: within Europe's axle limit (#919)");
                Assert.That(a.Spec.Coupler, Is.EqualTo("uic-screw"), $"{a.Id}: buffers and a screw coupling");
                Assert.That(a.Spec.EndCars, Is.EqualTo(1), $"{a.Id}: one locomotive, then its coaches");
                Assert.That(AssetChecks.Run(a, all[a.Id].model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }

            foreach (string id in new[] { Es, EsStandard })
            {
                Assert.That(all[id].asset.MaxSpeedKmh, Is.EqualTo(220.0), $"{id}: approved for 220 km/h");
                Assert.That(all[id].asset.Spec.EmptyMassTonnes, Is.EqualTo(90.0), $"{id}: dual-system");
                Assert.That(all[id].asset.DepthMetres, Is.EqualTo(20.38).Within(0.01), id);
            }
        }

        [Test]
        public void EachHaulsCoachesOfItsOwnGauge()
        {
            var all = All();
            Assert.That(all[Cp].asset.Spec.MiddleCar, Is.EqualTo("pt-intercity-coach"));
            Assert.That(all[Es].asset.Spec.MiddleCar, Is.EqualTo("es-intercity-coach"));
            Assert.That(all[EsStandard].asset.Spec.MiddleCar, Is.EqualTo("es-intercity-coach-standard"));
            foreach (string id in new[] { Cp, Es, EsStandard })
            {
                AssetDefinition loco = all[id].asset, coach = all[loco.Spec.MiddleCar].asset;
                Assert.That(coach.Spec.GaugeMm, Is.EqualTo(loco.Spec.GaugeMm), $"{coach.Id}: on its locomotive's gauge");
                Assert.That(coach.Passengers, Is.GreaterThan(0), coach.Id);
                Assert.That(AssetChecks.Run(coach, all[coach.Id].model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, coach.Id);
            }

            TransitVehicleType cp = Train(all, Portugal, Cp);
            Assert.That(cp.Cars, Is.EqualTo(6), "the locomotive and five coaches");
            Assert.That(cp.EndCars, Is.EqualTo(1));
            Assert.That(cp.Mode, Is.EqualTo(TransitMode.HeavyRail));
            Assert.That(cp.Capacity, Is.EqualTo(5 * all["pt-intercity-coach"].asset.Passengers));
            Assert.That(cp.MaxSpeedKmh, Is.EqualTo(200f), "as fast as its coaches");
            Assert.That(cp.Spec.PowerKw, Is.EqualTo(5600.0));

            TransitVehicleType es = Train(all, Spain, Es);
            Assert.That(es.Cars, Is.EqualTo(8));
            Assert.That(es.Mode, Is.EqualTo(TransitMode.HeavyRail));
            TransitVehicleType std = Train(all, Spain, EsStandard);
            Assert.That(std.Cars, Is.EqualTo(8));
            Assert.That(std.Mode, Is.EqualTo(TransitMode.HighSpeedRail));
            Assert.That(std.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
        }

        [Test]
        public void TwoPantographsAndLampsAtBothEnds()
        {
            var all = All();
            foreach (string id in new[] { Cp, Es, EsStandard })
            {
                GltfInfo model = all[id].model;
                int Count(Func<PartMotion, bool> which) => model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
                string[] pans = model.NodeNames.Where(n => ModelMotion.IsPantograph(ModelMotion.FromNodeName(n))).ToArray();
                Assert.That(pans, Is.EquivalentTo(new[] { "pantograph+z", "pantograph-z" }), $"{id}: one at each end");
                Assert.That(all[id].asset.Animation.Parts.Select(p => p.ToString()), Is.EquivalentTo(new[] { "pantograph-z:wire", "pantograph+z:wire" }), id);
                // At each end: the twin headlight on the roof edge and the headlight of each low lamp cluster; a red tail light in each cluster.
                Assert.That(Count(m => m == PartMotion.HeadlightPlusZ), Is.EqualTo(4), id);
                Assert.That(Count(m => m == PartMotion.HeadlightMinusZ), Is.EqualTo(4), id);
                Assert.That(Count(m => m == PartMotion.TaillightPlusZ), Is.EqualTo(2), id);
                Assert.That(Count(m => m == PartMotion.TaillightMinusZ), Is.EqualTo(2), id);
                Assert.That(Count(m => m == PartMotion.Wheel), Is.EqualTo(8), $"{id}: two two-axle bogies");
                Assert.That(all[all[id].asset.Spec.MiddleCar].model.NodeNames.Count(n => ModelMotion.IsLamp(ModelMotion.FromNodeName(n))), Is.Zero,
                    "the coaches carry no lamps");
            }
        }

        [Test]
        public void TheTrailingPantographRisesAndTheLampsFollowTheWay()
        {
            // The locomotive heads its six-car train, drawn first and not turned round.
            Assert.That(TransitVehicleCatalog.FormationCarTurned(0, 6, 1), Is.False);
            var train = new TrainPantographs();
            train.Update(6, 0f, 0f, 0f, -150f, true, 1, 30); // under wires, going towards +Z
            train.Car(0, false, out _, out float front, out float back);
            Assert.That((front, back), Is.EqualTo((0f, 1f)), "the pantograph at the -Z end, trailing, is up; the leading one folded");
            ModelMotion.CarLamps(0, 6, false, out LampEnd plus, out LampEnd minus);
            Assert.That((plus, minus), Is.EqualTo((LampEnd.Head, LampEnd.Off)), "headlights ahead, nothing towards the coaches");

            // The same train going back: the locomotive is now the last car, drawn turned round.
            train.Update(6, 0f, -150f, 0f, 0f, true, 2, 30);
            Assert.That(train.Reversed, Is.True);
            train.Car(5, true, out _, out float plusZ, out float minusZ);
            Assert.That(plusZ, Is.GreaterThan(0f).And.LessThan(1f), "the +Z one, trailing now, rising");
            Assert.That(minusZ, Is.GreaterThan(0f).And.LessThan(1f), "the -Z one folding");
            train.Update(6, 0f, -150f, 0f, 0f, true, 2 + 30 * 10, 30); // ten seconds on
            train.Car(5, true, out _, out plusZ, out minusZ);
            Assert.That((plusZ, minusZ), Is.EqualTo((1f, 0f)));
            ModelMotion.CarLamps(5, 6, true, out plus, out minus);
            Assert.That((plus, minus), Is.EqualTo((LampEnd.Tail, LampEnd.Off)), "red tail lights at the back of the train");

            // Away from wires both fold.
            train.Update(6, 0f, -150f, 0f, 0f, false, 2 + 30 * 20, 30);
            train.Car(5, true, out _, out plusZ, out minusZ);
            Assert.That((plusZ, minusZ), Is.EqualTo((0f, 0f)));
        }

        [Test]
        public void TwoTrainsWithScrewCouplingsMayRunCoupled()
        {
            var all = All();
            VehicleSpec cp = all[Cp].asset.Spec, es = all[Es].asset.Spec;
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Portugal, Cp), cp, AssetDefinition.FullId(Spain, Es), es), Is.True);
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Portugal, Cp), cp, "x/unit", new VehicleSpec { Coupler = "scharfenberg-10" }), Is.False);
            Assert.That(cp.MaxUnits, Is.EqualTo(2), "two locomotives in multiple");
        }

        [Test]
        public void TheRouteRulesKeepEachVersionToItsTrack()
        {
            var all = All();
            byte heavy = (byte)(RailKind.Heavy + 1), highSpeed = (byte)(RailKind.HighSpeed + 1);
            const int Iberian = RailRules.IberianGaugeMm, Standard = RailRules.StandardGaugeMm;
            PowerSystem ac = PowerSystem.Ac25kV50Hz, dc3 = PowerSystem.Dc3kV, dc15 = PowerSystem.Dc1500V;

            // The 5600: Iberian gauge at 25 kV only.
            TransitVehicleType cp = Train(all, Portugal, Cp);
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, heavy, Iberian, true, false, false, ac), Is.True);
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, heavy, Iberian, true, false, false, dc3), Is.False, "no 3 kV DC");
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, heavy, Iberian, true, false, false, dc15), Is.False, "no 1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, heavy, Standard, true, false, false, ac), Is.False, "standard gauge");
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, heavy, Iberian, false, false, false), Is.False, "no wires");
            Assert.That(TrainRoutes.CanRun(cp, cp.GaugeMm, highSpeed, Iberian, true, false, false, ac), Is.False, "an intercity train keeps off high-speed lines");

            // The Iberian-gauge 252: either of Spain's systems on Iberian gauge.
            TransitVehicleType es = Train(all, Spain, Es);
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, heavy, Iberian, true, false, false, dc3), Is.True, "3 kV DC");
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, heavy, Iberian, true, false, false, ac), Is.True, "25 kV");
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, heavy, Iberian, true, false, false, dc15), Is.False, "1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, heavy, Standard, true, false, false, ac), Is.False, "standard gauge");
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, highSpeed, Standard, true, false, false, ac), Is.False, "the high-speed line");
            Assert.That(TrainRoutes.CanRun(es, es.GaugeMm, 0, 0, false, false, true), Is.False, "no gauge changer takes it");

            // The standard-gauge 252: the high-speed line and standard-gauge main lines, at 25 kV or 3 kV DC.
            TransitVehicleType std = Train(all, Spain, EsStandard);
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, highSpeed, Standard, true, false, false, ac), Is.True, "the high-speed line");
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, heavy, Standard, true, false, false, dc3), Is.True, "a standard-gauge main line at 3 kV DC");
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, heavy, Standard, true, false, false, dc15), Is.False, "1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, heavy, Iberian, true, false, false, ac), Is.False, "Iberian gauge");
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, highSpeed, Iberian, true, false, false, ac), Is.False);
            Assert.That(TrainRoutes.CanRun(std, std.GaugeMm, 0, 0, false, false, true), Is.False, "no gauge changer takes it");
        }
    }
}
