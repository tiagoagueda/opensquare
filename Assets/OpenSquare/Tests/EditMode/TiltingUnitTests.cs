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
    /// The tilting intercity unit (#932, core.vehicles-portugal/pt-tilting-emu, after
    /// the CP 4000 series): body tilt on curves (<see cref="BodyTilt"/>), coupler
    /// types (<see cref="Couplers"/>), headlights and tail lights by direction
    /// (<see cref="ModelMotion.CarLamps"/>), its six cars of four models named by
    /// its formation, one pantograph on each of cars 3 and 4 raised for one way of
    /// running, its doors, and the route rules that keep it to Iberian gauge at
    /// 25 kV 50 Hz.
    /// </summary>
    public class TiltingUnitTests
    {
        const string Pack = "core.vehicles-portugal";

        // ---------------------------------------------------------------- body tilt

        [Test]
        public void CurvatureIsTheTurnAlongTheCarLeftPositive()
        {
            Assert.That(BodyTilt.Curvature(0f, 1f, 0f, 1f, 25f), Is.EqualTo(0f), "straight");
            // Turning from +Z towards -X is a left turn: 0.025 rad over 25 m is a 1000 m radius.
            float a = 0.025f;
            float left = BodyTilt.Curvature(0f, 1f, -(float)Math.Sin(a), (float)Math.Cos(a), 25f);
            Assert.That(left, Is.EqualTo(0.001f).Within(1e-5f));
            float right = BodyTilt.Curvature(0f, 1f, (float)Math.Sin(a), (float)Math.Cos(a), 25f);
            Assert.That(right, Is.EqualTo(-0.001f).Within(1e-5f));
            Assert.That(BodyTilt.Curvature(0f, 1f, 1f, 0f, 0f), Is.EqualTo(0f), "no length, no curve");
        }

        [Test]
        public void ABodyLeansIntoTheCurveByTheSpeedUpToItsMost()
        {
            const float R1000 = 0.001f;
            float kmh160 = 160f / 3.6f;
            // 160 km/h on a 1000 m curve: 1.98 m/s² sideways, 11.4° would cancel it, about two thirds of that.
            float lean = BodyTilt.TargetDegrees(R1000, kmh160, 8.0);
            Assert.That(lean, Is.EqualTo(BodyTilt.CompensatedShare * 11.38f).Within(0.1f));
            Assert.That(BodyTilt.TargetDegrees(-R1000, kmh160, 8.0), Is.EqualTo(-lean).Within(1e-5f), "the other way on a right-hand curve");
            Assert.That(BodyTilt.TargetDegrees(1f / 500f, 200f / 3.6f, 8.0), Is.EqualTo(8f), "never past its most");
            Assert.That(BodyTilt.TargetDegrees(R1000, kmh160, 0.0), Is.Zero, "a train that does not tilt");
            Assert.That(BodyTilt.TargetDegrees(0f, kmh160, 8.0), Is.Zero, "upright on the straight");
            Assert.That(BodyTilt.TargetDegrees(1f / 300f, 40f / 3.6f, 8.0), Is.Zero, "upright at low speed");
            float half = BodyTilt.TargetDegrees(1f / 300f, (BodyTilt.StartKmh + BodyTilt.FullKmh) / 2f / 3.6f, 8.0);
            Assert.That(half, Is.GreaterThan(0f).And.LessThan(BodyTilt.TargetDegrees(1f / 300f, BodyTilt.FullKmh / 3.6f, 8.0)), "eased in between");
        }

        [Test]
        public void ALeanMovesAtItsRateAndTrainsKeepEachCars()
        {
            Assert.That(BodyTilt.Step(0f, 8f, 0.5f), Is.EqualTo(BodyTilt.DegreesPerSecond * 0.5f).Within(1e-5f));
            Assert.That(BodyTilt.Step(7.5f, 8f, 1f), Is.EqualTo(8f));
            Assert.That(BodyTilt.Step(2f, -2f, 0.25f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(BodyTilt.Step(3f, 0f, -1f), Is.EqualTo(3f), "no time, no move");

            var train = new TrainTilt();
            train.Begin(6, 100, 30);
            Assert.That(train.Car(0, 6f), Is.EqualTo(6f), "a train first seen starts where it should be");
            Assert.That(train.Car(5, -2f), Is.EqualTo(-2f));
            train.Begin(6, 115, 30); // half a second later
            Assert.That(train.Car(0, 0f), Is.EqualTo(6f - BodyTilt.DegreesPerSecond * 0.5f).Within(1e-4f));
            Assert.That(train.Car(5, -2f), Is.EqualTo(-2f));
            train.Begin(12, 130, 30); // another length: starts again
            Assert.That(train.Cars, Is.EqualTo(12));
            Assert.That(train.Car(11, 3f), Is.EqualTo(3f));
        }

        // ---------------------------------------------------------------- couplers

        [Test]
        public void UnitsCoupleWhenTheirCouplersMatchOrTheyAreTheSameModel()
        {
            Assert.That(Couplers.CanCouple("p/a", "pendolino", "p/b", "Pendolino"), Is.True, "the same type, case aside");
            Assert.That(Couplers.CanCouple("p/a", "pendolino", "p/b", "scharfenberg-10"), Is.False);
            Assert.That(Couplers.CanCouple("p/a", "", "p/a", ""), Is.True, "no coupler named: only with its own model");
            Assert.That(Couplers.CanCouple("p/a", "", "p/b", ""), Is.False);
            Assert.That(Couplers.CanCouple("p/a", "pendolino", "p/b", null), Is.False, "one names none");
            Assert.That(Couplers.CanCouple("p/a", " pendolino ", "p/a", "pendolino"), Is.True);
            Assert.That(Couplers.CanCouple(null, "", null, ""), Is.False);
            var a = new VehicleSpec { Coupler = "scharfenberg-10" };
            var b = new VehicleSpec { Coupler = "scharfenberg-10" };
            Assert.That(Couplers.CanCouple("x/a", a, "y/b", b), Is.True);
        }

        // ---------------------------------------------------------------- lamps and parts

        [Test]
        public void HeadlightsLeadAndTailLightsTrailAndCoupledNosesStayDark()
        {
            // Six cars, the last drawn turned round: the first car's +Z end leads, the last car's +Z end is the back.
            ModelMotion.CarLamps(0, 6, false, out LampEnd p, out LampEnd m);
            Assert.That((p, m), Is.EqualTo((LampEnd.Head, LampEnd.Off)));
            ModelMotion.CarLamps(5, 6, true, out p, out m);
            Assert.That((p, m), Is.EqualTo((LampEnd.Tail, LampEnd.Off)));
            for (int k = 1; k < 5; k++)
            {
                ModelMotion.CarLamps(k, 6, k >= 3, out p, out m);
                Assert.That((p, m), Is.EqualTo((LampEnd.Off, LampEnd.Off)), $"car {k + 1}");
            }

            // Two units coupled (#933): the noses where they meet stay dark.
            ModelMotion.CarLamps(5, 12, true, out p, out m);
            Assert.That((p, m), Is.EqualTo((LampEnd.Off, LampEnd.Off)));
            ModelMotion.CarLamps(6, 12, false, out p, out m);
            Assert.That((p, m), Is.EqualTo((LampEnd.Off, LampEnd.Off)));
            ModelMotion.CarLamps(11, 12, true, out p, out m);
            Assert.That(p, Is.EqualTo(LampEnd.Tail));

            // One vehicle alone: both.
            ModelMotion.CarLamps(0, 1, false, out p, out m);
            Assert.That((p, m), Is.EqualTo((LampEnd.Head, LampEnd.Tail)));

            Assert.That(ModelMotion.LampLit(PartMotion.HeadlightPlusZ, LampEnd.Head, LampEnd.Off), Is.True);
            Assert.That(ModelMotion.LampLit(PartMotion.TaillightPlusZ, LampEnd.Head, LampEnd.Off), Is.False);
            Assert.That(ModelMotion.LampLit(PartMotion.TaillightPlusZ, LampEnd.Tail, LampEnd.Off), Is.True);
            Assert.That(ModelMotion.LampLit(PartMotion.HeadlightMinusZ, LampEnd.Head, LampEnd.Tail), Is.False);
            Assert.That(ModelMotion.LampLit(PartMotion.TaillightMinusZ, LampEnd.Head, LampEnd.Tail), Is.True);
            Assert.That(ModelMotion.LampLit(PartMotion.Wheel, LampEnd.Off, LampEnd.Off), Is.True, "anything else is drawn");
        }

        [Test]
        public void ATrainsLampsShineDayAndNightAStreetLampsOnlyAfterDusk()
        {
            Assert.That(ModelMotion.LitDayAndNight("light_head"), Is.True);
            Assert.That(ModelMotion.LitDayAndNight("light_tail"), Is.True);
            Assert.That(ModelMotion.LitDayAndNight("light_headlamp_led"), Is.True);
            Assert.That(ModelMotion.LitDayAndNight("light_warm"), Is.False, "a street lamp");
            Assert.That(ModelMotion.LitDayAndNight(null), Is.False);
            Assert.That(ModelMotion.LampGlow(0f, true), Is.EqualTo(1f), "lit by day");
            Assert.That(ModelMotion.LampGlow(1f, true), Is.EqualTo(3f), "brighter at night");
            Assert.That(ModelMotion.LampGlow(0f, false), Is.Zero, "a street lamp is dark by day");
            Assert.That(ModelMotion.LampGlow(1f, false), Is.EqualTo(3f));
            Assert.That(ModelMotion.LampGlow(2f, true), Is.EqualTo(3f));
        }

        [Test]
        public void NodeNamesForLampsBogiesAndWhatLeansWithTheBody()
        {
            Assert.That(ModelMotion.FromNodeName("headlight+z"), Is.EqualTo(PartMotion.HeadlightPlusZ));
            Assert.That(ModelMotion.FromNodeName("headlight-z.001"), Is.EqualTo(PartMotion.HeadlightMinusZ));
            Assert.That(ModelMotion.FromNodeName("taillight+z"), Is.EqualTo(PartMotion.TaillightPlusZ));
            Assert.That(ModelMotion.FromNodeName("taillight-z"), Is.EqualTo(PartMotion.TaillightMinusZ));
            Assert.That(ModelMotion.FromNodeName("bogie"), Is.EqualTo(PartMotion.Bogie));
            Assert.That(ModelMotion.FromNodeName("bogie_front"), Is.EqualTo(PartMotion.Bogie));
            Assert.That(ModelMotion.IsLamp(PartMotion.TaillightMinusZ), Is.True);
            Assert.That(ModelMotion.IsLamp(PartMotion.Bogie), Is.False);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.None), Is.True);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.DoorPlusZ), Is.True);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.HeadlightPlusZ), Is.True);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.Wheel), Is.False);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.Bogie), Is.False);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.PantographPlusZ), Is.False, "the pantograph stays under the wire");
            Assert.That(ModelMotion.LeansWithBody(PartMotion.PantographHead), Is.False);
        }

        [Test]
        public void TheBackHalfOfAFormationIsTurnedRound()
        {
            bool[] six = Enumerable.Range(0, 6).Select(k => TransitVehicleCatalog.FormationCarTurned(k, 6, 2)).ToArray();
            Assert.That(six, Is.EqualTo(new[] { false, false, false, true, true, true }));
            bool[] five = Enumerable.Range(0, 5).Select(k => TransitVehicleCatalog.FormationCarTurned(k, 5, 2)).ToArray();
            Assert.That(five, Is.EqualTo(new[] { false, false, false, true, true }), "the middle car of an odd unit faces forwards");
            Assert.That(TransitVehicleCatalog.FormationCarTurned(4, 6, 1), Is.False, "a locomotive's coaches all face one way");
        }

        // ---------------------------------------------------------------- the unit itself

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

            Assert.Fail($"{Pack} not found; run python3 Tools/assets/country_vehicles.py");
            return null;
        }

        static Dictionary<string, (AssetDefinition asset, GltfInfo model)> Unit()
        {
            using ModPackage package = ModPackage.Open(PackFolder());
            var errors = new List<string>();
            List<AssetDefinition> assets = AssetDefinition.ReadAll(package, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return assets.Where(a => a.Id.StartsWith("pt-tilting-emu", StringComparison.Ordinal))
                .ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> unit)
        {
            AssetDefinition end = unit["pt-tilting-emu"].asset;
            List<AssetDefinition> formation = end.Spec.Formation.Select(id => unit[id].asset).ToList();
            AssetDefinition middle = unit[end.Spec.MiddleCar].asset;
            return TransitVehicleCatalog.FromTrain("pt-tilting-emu", end.Name, TransitMode.HeavyRail, AssetDefinition.FullId(Pack, end.Id), end,
                AssetDefinition.FullId(Pack, middle.Id), middle, formation);
        }

        [Test]
        public void SixCarsOfFourModelsAddUpToTheRealSet()
        {
            var unit = Unit();
            AssetDefinition end = unit["pt-tilting-emu"].asset;
            Assert.That(unit.Keys, Is.EquivalentTo(new[] { "pt-tilting-emu", "pt-tilting-emu-car", "pt-tilting-emu-bar", "pt-tilting-emu-pan" }));
            Assert.That(end.Spec.TrainCars, Is.EqualTo(6));
            Assert.That(end.Spec.Formation, Is.EqualTo(new[] { "pt-tilting-emu-car", "pt-tilting-emu-bar", "pt-tilting-emu-pan", "pt-tilting-emu-car" }));
            Assert.That(end.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm));
            Assert.That(end.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz }));
            Assert.That(end.Spec.Coupler, Is.Not.Empty, "ready to run coupled (#933)");
            Assert.That(end.Spec.MaxUnits, Is.GreaterThanOrEqualTo(2));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                Assert.That(a.Spec.TiltMaxDegrees, Is.EqualTo(8.0), $"{a.Id}: every car leans up to 8°");
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm), a.Id);
                Assert.That(a.WidthMetres, Is.EqualTo(2.92).Within(0.005), a.Id);
                Assert.That(AssetChecks.Run(a, unit[a.Id].model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }

            Assert.That(end.DepthMetres, Is.EqualTo(27.65).Within(0.01));
            Assert.That(unit["pt-tilting-emu-car"].asset.DepthMetres, Is.EqualTo(25.9).Within(0.01));

            // The whole set: CP's 301 seats and two wheelchair places, 158.9 m, 298.3 t, 4000 kW, 220 km/h.
            TransitVehicleType t = Train(unit);
            Assert.That(t.Cars, Is.EqualTo(6));
            Assert.That(t.Seats, Is.EqualTo(301));
            Assert.That(t.Spec.WheelchairSpaces, Is.EqualTo(2));
            Assert.That(t.LengthMetres, Is.EqualTo(158.9f).Within(0.05f));
            Assert.That(t.Spec.EmptyMassTonnes, Is.EqualTo(298.3).Within(0.01));
            Assert.That(t.Spec.PowerKw, Is.EqualTo(4000));
            Assert.That(t.MaxSpeedKmh, Is.EqualTo(220f));
            Assert.That(t.Spec.Doors, Is.EqualTo(9), "a door at each end of cars 2, 4 and 5, one at the inner end of the others");
        }

        [Test]
        public void ThePantographsAreOnCarsThreeAndFourAndOnlyTheTrailingOneRises()
        {
            var unit = Unit();
            string[] Pans(string id) => unit[id].model.NodeNames.Where(n => ModelMotion.IsPantograph(ModelMotion.FromNodeName(n))).ToArray();
            Assert.That(Pans("pt-tilting-emu"), Is.Empty);
            Assert.That(Pans("pt-tilting-emu-car"), Is.Empty);
            Assert.That(Pans("pt-tilting-emu-bar"), Is.EqualTo(new[] { "pantograph+z" }), "car 3: at its end towards car 2");
            Assert.That(Pans("pt-tilting-emu-pan"), Is.EqualTo(new[] { "pantograph+z" }), "car 4, drawn turned round: at its end towards car 5");
            Assert.That(unit["pt-tilting-emu-bar"].asset.Animation.Parts.Select(p => p.ToString()), Is.EqualTo(new[] { "pantograph+z:wire" }));

            // Cars 3 and 4 are the formation's second and third, car 4 in the turned-round back half.
            Assert.That(TransitVehicleCatalog.FormationCarTurned(2, 6, 2), Is.False);
            Assert.That(TransitVehicleCatalog.FormationCarTurned(3, 6, 2), Is.True);
            var train = new TrainPantographs();
            train.Update(6, 0f, 0f, 0f, -159f, true, 1, 30); // under wires, going towards +Z, car 1 leading
            train.Car(2, false, out _, out float car3, out _);
            train.Car(3, true, out _, out float car4, out _);
            Assert.That((car3, car4), Is.EqualTo((0f, 1f)), "going forwards car 4's trails, so it is up and car 3's down");
            // The same train going back: car 6 leads, drawn first and turned round no longer; car 3 trails.
            train.Update(6, 0f, -159f, 0f, 0f, true, 2, 30);
            Assert.That(train.Reversed, Is.True);
            train.Car(3, false, out _, out float car3Back, out _); // car 3 is the 4th from the new front
            train.Car(2, true, out _, out float car4Back, out _);
            Assert.That(car3Back, Is.GreaterThan(0f).And.LessThan(1f), "car 3's rising");
            Assert.That(car4Back, Is.GreaterThan(0f).And.LessThan(1f), "car 4's folding");
        }

        [Test]
        public void DoorsBogiesAndLampsAreParts()
        {
            var unit = Unit();
            int Count(string id, Func<PartMotion, bool> which) => unit[id].model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
            bool Door(PartMotion m) => m == PartMotion.DoorPlusZ || m == PartMotion.DoorMinusZ;
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                // One leaf a door, each door on both sides.
                Assert.That(Count(a.Id, Door), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: plug doors on both sides");
                Assert.That(Count(a.Id, m => m == PartMotion.Bogie), Is.EqualTo(2), $"{a.Id}: two bogies stay on the track as it leans");
                Assert.That(Count(a.Id, m => m == PartMotion.Wheel), Is.EqualTo(8), a.Id);
            }

            Assert.That(Count("pt-tilting-emu", m => m == PartMotion.HeadlightPlusZ), Is.EqualTo(2), "two headlights low on the nose");
            Assert.That(Count("pt-tilting-emu", m => m == PartMotion.TaillightPlusZ), Is.EqualTo(2), "a tail light beside each");
            Assert.That(Count("pt-tilting-emu-car", ModelMotion.IsLamp), Is.Zero);
        }

        [Test]
        public void TheSetRunsOnlyOnIberianGaugeAt25kV()
        {
            TransitVehicleType t = Train(Unit());
            byte heavy = (byte)(RailKind.Heavy + 1);
            const int Iberian = RailRules.IberianGaugeMm, Standard = RailRules.StandardGaugeMm;
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "Iberian gauge, 25 kV 50 Hz");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, (byte)(RailKind.Commuter + 1), Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True);
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Standard, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "standard gauge");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false, PowerSystem.Dc1500V), Is.False, "1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false, PowerSystem.Dc3kV), Is.False, "3 kV DC");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, false, false, false), Is.False, "no wires");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, false, true, false, PowerSystem.Dc750V), Is.False, "third rail");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, (byte)(RailKind.HighSpeed + 1), Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "an intercity train keeps off high-speed lines");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, 0, 0, false, false, true), Is.False, "no gauge changer takes it");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false), Is.True, "a wire of no known system, as before");
        }

        [Test]
        public void PowerSystemsMustMatchTheWire()
        {
            var ac = new[] { PowerSystem.Ac25kV50Hz };
            Assert.That(TrainRoutes.SystemFits(ac, PowerSystem.Ac25kV50Hz), Is.True);
            Assert.That(TrainRoutes.SystemFits(ac, PowerSystem.Ac15kV16Hz7), Is.False);
            Assert.That(TrainRoutes.SystemFits(new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Dc3kV }, PowerSystem.Dc3kV), Is.True, "multi-system");
            Assert.That(TrainRoutes.SystemFits(Array.Empty<PowerSystem>(), PowerSystem.Dc1500V), Is.True, "a train that names none");
            Assert.That(TrainRoutes.SystemFits(ac, default), Is.True, "track whose system is not known");
            Assert.That(TrainRoutes.SystemFits(null, PowerSystem.Dc1500V), Is.True);
        }

        [Test]
        public void EveryElectricRailVehicleInEveryPackNamesItsPowerSystems()
        {
            string packages = Path.GetDirectoryName(PackFolder());
            var missing = new List<string>();
            int electric = 0;
            foreach (string folder in Directory.GetDirectories(packages).OrderBy(d => d, StringComparer.Ordinal))
            {
                if (!File.Exists(Path.Combine(folder, "manifest.toml"))) continue;
                using ModPackage package = ModPackage.Open(folder);
                var errors = new List<string>();
                foreach (AssetDefinition a in AssetDefinition.ReadAll(package, errors))
                {
                    if (a.Type != BuildingType.Vehicle || a.Mode != VehicleMode.Rail || !AssetChecks.TakesWireOrRail(a.Spec)) continue;
                    electric++;
                    if (a.Spec.PowerSystems.Length == 0) missing.Add($"{Path.GetFileName(folder)}/{a.Id}");
                }
            }

            Assert.That(electric, Is.GreaterThanOrEqualTo(90), "the packs' electric trains, trams and metros");
            Assert.That(missing, Is.Empty, "power_systems = [...]: every system it runs on");

            var tram = new AssetDefinition
            {
                Id = "t", Name = "Tram", Type = BuildingType.Vehicle, Mode = VehicleMode.Rail, MaxSpeedKmh = 70, Passengers = 200,
                WidthMetres = 2.65, DepthMetres = 30, HeightMetres = 3.6, Role = "tram",
            };
            tram.Spec = VehicleSpec.Defaults("tram", VehicleMode.Rail, 200, 0, 30);
            tram.Spec.Primary = EnergySource.OverheadWire;
            tram.Spec.PowerSystems = Array.Empty<PowerSystem>();
            Assert.That(AssetChecks.Run(tram, null).Any(c => c.Code == "vehicle-performance" && c.Message.Contains("power systems")), Is.True);
            tram.Spec.PowerSystems = new[] { PowerSystem.Dc750V };
            Assert.That(AssetChecks.Run(tram, null).Any(c => c.Message.Contains("power systems")), Is.False);
            tram.Spec.Primary = EnergySource.Diesel;
            tram.Spec.PowerSystems = Array.Empty<PowerSystem>();
            Assert.That(AssetChecks.Run(tram, null).Any(c => c.Message.Contains("power systems")), Is.False, "a diesel railcar needs none");
        }

        [Test]
        public void A600VoltTramRunsOn600VoltLightRailOnly()
        {
            RailKindRules light = RailRules.Default().Kind(RailKind.LightRail);
            Assert.That(light.OverheadSystems, Does.Contain(PowerSystem.Dc600V), "older tram networks' wire");
            Assert.That(light.OverheadSystem, Is.EqualTo(PowerSystem.Dc750V), "750 V stays the first choice");
            Assert.That(PowerSystem.TryParse("600V DC", out PowerSystem parsed) && parsed.Equals(PowerSystem.Dc600V), Is.True);

            VehicleSpec spec = VehicleSpec.Defaults("tram", VehicleMode.Rail, 200, 0, 30);
            spec.Primary = EnergySource.OverheadWire;
            spec.GaugeMm = RailRules.StandardGaugeMm;
            spec.PowerSystems = new[] { PowerSystem.Dc600V };
            TransitVehicleType tram = TransitVehicleCatalog.FromSpec("tram-600", "Tram", TransitMode.LightRail, "x/tram-600", spec);
            byte lightRail = (byte)(RailKind.LightRail + 1);
            const int Standard = RailRules.StandardGaugeMm;
            Assert.That(TrainRoutes.CanRun(tram, tram.GaugeMm, lightRail, Standard, true, false, false, PowerSystem.Dc600V), Is.True, "600 V light rail");
            Assert.That(TrainRoutes.CanRun(tram, tram.GaugeMm, lightRail, Standard, true, false, false, PowerSystem.Dc750V), Is.False, "750 V only");
            Assert.That(TrainRoutes.CanRun(tram, tram.GaugeMm, lightRail, Standard, true, false, false, PowerSystem.Dc1500V), Is.False);
        }

        [Test]
        public void FormationCouplerAndTiltRoundTripAndAreChecked()
        {
            var train = new AssetDefinition
            {
                Id = "t", Name = "Train", Type = BuildingType.Vehicle, Mode = VehicleMode.Rail, MaxSpeedKmh = 220, Passengers = 40,
                WidthMetres = 2.9, DepthMetres = 27, HeightMetres = 4, Role = "train",
            };
            train.Spec = VehicleSpec.Defaults("train", VehicleMode.Rail, 40, 0, 27);
            train.Spec.GaugeMm = 1668;
            train.Spec.PowerSystems = new[] { PowerSystem.Ac25kV50Hz };
            train.Spec.TrainCars = 5;
            train.Spec.Formation = new[] { "t-a", "t-b", "t-a" };
            train.Spec.Coupler = "pendolino";
            train.Spec.TiltMaxDegrees = 8;
            AssetDefinition back = AssetDefinition.Parse(train.ToToml());
            Assert.That(back.Spec.Formation, Is.EqualTo(train.Spec.Formation));
            Assert.That(back.Spec.Coupler, Is.EqualTo("pendolino"));
            Assert.That(back.Spec.TiltMaxDegrees, Is.EqualTo(8.0));
            Assert.That(AssetChecks.Run(back, null).Where(c => c.Code == "vehicle-performance"), Is.Empty);

            back.Spec.Formation = new[] { "t-a" };
            Assert.That(AssetChecks.Run(back, null).Any(c => c.Code == "vehicle-performance"), Is.True, "a formation names each car between the ends");
            back.Spec.Formation = Array.Empty<string>();
            back.Spec.TiltMaxDegrees = 40;
            Assert.That(AssetChecks.Run(back, null).Any(c => c.Code == "vehicle-performance"), Is.True, "no train leans 40°");

            const string head = "id = \"x\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\n[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 100\npassengers = 10\n";
            Assert.Throws<ModException>(() => AssetDefinition.Parse(head + "formation = \"x-car\"\n"));
            Assert.Throws<ModException>(() => AssetDefinition.Parse(head + "formation = [\"\"]\n"));
            var bus = new AssetDefinition { Id = "b", Name = "Bus", Type = BuildingType.Vehicle, Mode = VehicleMode.Road, MaxSpeedKmh = 80, Passengers = 90, WidthMetres = 2.55, DepthMetres = 12, HeightMetres = 3.1 };
            bus.Spec = VehicleSpec.Defaults("bus", VehicleMode.Road, 90, 0, 12);
            bus.Spec.GaugeMm = OpenSquare.Core.Rail.TrackGauges.Unset;
            bus.Spec.TiltMaxDegrees = 5;
            Assert.That(AssetChecks.Run(bus, null).Any(c => c.Code == "vehicle-performance"), Is.True, "only rail vehicles tilt");
        }
    }
}
