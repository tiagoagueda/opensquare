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
    /// The articulated commuter unit (#941, core.vehicles-portugal/pt-articulated-emu,
    /// after the CP 3400 series of Porto's suburban lines): four cars of three models
    /// adding up to the real unit's figures, sharing their bogies (each car half of
    /// the bogie under each joint, five bogies in all), one pantograph on car 2 that
    /// stays up under wires either way, doors, lamps and cab mirrors as parts, the
    /// mirrors out only on the leading cab (<see cref="ModelMotion.MirrorDegrees"/>),
    /// two units coupled, the cars placed on the chord between their ends
    /// (<see cref="CarPlacement"/>), and the route rules that keep it to Iberian
    /// gauge at 25 kV 50 Hz.
    /// </summary>
    public class ArticulatedUnitTests
    {
        const string Pack = "core.vehicles-portugal";
        const string End = "pt-articulated-emu";
        const string PanCar = "pt-articulated-emu-pan";
        const string MidCar = "pt-articulated-emu-car";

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
            return assets.Where(a => a.Id.StartsWith(End, StringComparison.Ordinal))
                .ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> unit)
        {
            AssetDefinition end = unit[End].asset;
            List<AssetDefinition> formation = end.Spec.Formation.Select(id => unit[id].asset).ToList();
            AssetDefinition middle = unit[end.Spec.MiddleCar].asset;
            return TransitVehicleCatalog.FromTrain(End, end.Name, TransitMode.CommuterRail, AssetDefinition.FullId(Pack, end.Id), end,
                AssetDefinition.FullId(Pack, middle.Id), middle, formation);
        }

        /// <summary>Cars 3 and 4 of each unit, its back half, are drawn turned round.</summary>
        static bool Turned(int k) => TransitVehicleCatalog.FormationCarTurned(k % 4, 4, 2);

        /// <summary>Car k's model, front to back in units of four: driving car, pantograph car, middle car, driving car.</summary>
        static string ModelOf(int k) => (k % 4) switch { 1 => PanCar, 2 => MidCar, _ => End };

        // ---------------------------------------------------------------- the unit's figures

        [Test]
        public void FourCarsOfThreeModelsAddUpToTheRealUnit()
        {
            var unit = Unit();
            AssetDefinition end = unit[End].asset;
            Assert.That(unit.Keys, Is.EquivalentTo(new[] { End, PanCar, MidCar }));
            Assert.That(end.Spec.TrainCars, Is.EqualTo(4));
            Assert.That(end.Spec.Formation, Is.EqualTo(new[] { PanCar, MidCar }));
            Assert.That(end.Spec.MiddleCar, Is.EqualTo(MidCar));
            Assert.That(end.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm));
            Assert.That(end.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz }));
            Assert.That(end.Spec.LineKind, Is.EqualTo("commuter"), "Porto's commuter lines");
            Assert.That(end.Spec.Coupler, Is.EqualTo("scharfenberg-10"), "as the CP 3500 series', so the two may couple");
            Assert.That(end.Spec.MaxUnits, Is.EqualTo(3), "up to three units coupled (CP); the line says how many");
            Assert.That(end.Available.Value.Year, Is.EqualTo(2002));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm), a.Id);
                Assert.That(a.Spec.LineKind, Is.EqualTo("commuter"), a.Id);
                Assert.That(a.WidthMetres, Is.EqualTo(3.122).Within(0.005), a.Id);
                Assert.That(a.Spec.Doors, Is.EqualTo(2), $"{a.Id}: two doors a side");
                Assert.That(a.Spec.StepFree, Is.True, $"{a.Id}: Porto's platforms were raised for it");
                Assert.That(a.Spec.Articulated, Is.True, $"{a.Id}: a car of an articulated unit");
                Assert.That(AssetChecks.Run(a, unit[a.Id].model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }

            Assert.That(end.DepthMetres, Is.EqualTo(18.34).Within(0.01));
            Assert.That(unit[PanCar].asset.DepthMetres, Is.EqualTo(15.06).Within(0.01));
            Assert.That(unit[MidCar].asset.DepthMetres, Is.EqualTo(15.06).Within(0.01));
            Assert.That(unit[PanCar].asset.Spec.PowerKw, Is.EqualTo(0), "the unit's power is on its driving car's figures");

            // The whole unit: 66.8 m, 116 t, 1400 kW, 1 m/s², 140 km/h, 180 seats and 435 standing (CP's 615 places),
            // four places for reduced mobility, two doors a side on every car.
            TransitVehicleType t = Train(unit);
            Assert.That(t.Cars, Is.EqualTo(4));
            Assert.That(t.Seats, Is.EqualTo(180));
            Assert.That(t.Spec.Standing, Is.EqualTo(435));
            Assert.That(t.Spec.WheelchairSpaces, Is.EqualTo(4));
            Assert.That(t.LengthMetres, Is.EqualTo(66.8f).Within(0.05f));
            Assert.That(t.Spec.EmptyMassTonnes, Is.EqualTo(116.0).Within(0.01));
            Assert.That(t.Spec.PowerKw, Is.EqualTo(1400));
            Assert.That(t.Spec.AccelerationMs2, Is.EqualTo(1.0).Within(1e-6));
            Assert.That(t.MaxSpeedKmh, Is.EqualTo(140f));
            Assert.That(t.Spec.Doors, Is.EqualTo(8));
        }

        [Test]
        public void TheCarsShareTheirBogiesFiveInAll()
        {
            var unit = Unit();
            int Wheels(string id) => unit[id].model.NodeNames.Count(n => ModelMotion.FromNodeName(n) == PartMotion.Wheel);
            // A driving car: the whole bogie under its cab and half the shared one under its inner end.
            Assert.That(Wheels(End), Is.EqualTo(6));
            Assert.That(unit[End].asset.Spec.Axles, Is.EqualTo(3));
            // A middle car: half of the shared bogie under each end.
            foreach (string id in new[] { PanCar, MidCar })
            {
                Assert.That(Wheels(id), Is.EqualTo(4), id);
                Assert.That(unit[id].asset.Spec.Axles, Is.EqualTo(2), id);
            }

            // Ten axles under the unit, two on each of its five bogies (2'(Bo)'(Bo)'(Bo)'2').
            int axles = Enumerable.Range(0, 4).Sum(k => unit[ModelOf(k)].asset.Spec.Axles);
            int wheels = Enumerable.Range(0, 4).Sum(k => Wheels(ModelOf(k)));
            Assert.That(axles, Is.EqualTo(10));
            Assert.That(wheels, Is.EqualTo(2 * axles));
            Assert.That(unit[End].asset.Spec.GrossMassTonnes / unit[End].asset.Spec.Axles, Is.LessThan(AssetChecks.MaxRailAxleTonnesFor("PT")));
        }

        // ---------------------------------------------------------------- the pantograph

        [Test]
        public void OnePantographOnCarTwoStaysUpUnderWiresEitherWay()
        {
            var unit = Unit();
            string[] Pans(string id) => unit[id].model.NodeNames.Where(n => ModelMotion.IsPantograph(ModelMotion.FromNodeName(n))).ToArray();
            Assert.That(Pans(End), Is.Empty);
            Assert.That(Pans(PanCar), Is.EqualTo(new[] { "pantograph" }), "one, so not named for an end");
            Assert.That(Pans(MidCar), Is.Empty);
            Assert.That(unit[PanCar].asset.Animation.Parts.Select(p => p.ToString()), Is.EqualTo(new[] { "pantograph:wire" }));
            Assert.That(Turned(1), Is.False, "car 2 faces forwards");
            Assert.That(ModelMotion.PantographRaised(PartMotion.Pantograph, true, false), Is.True);
            Assert.That(ModelMotion.PantographRaised(PartMotion.Pantograph, true, true), Is.True, "going backwards too");
            Assert.That(ModelMotion.PantographRaised(PartMotion.Pantograph, false, false), Is.False);

            var train = new TrainPantographs();
            train.Update(4, 0f, 0f, 0f, -67f, true, 1, 30); // under wires, going towards +Z
            train.Car(1, false, out float single, out _, out _);
            Assert.That(single, Is.EqualTo(1f));
            // The same unit going back: car 2 is the third from the new front, and its pantograph stays up.
            train.Update(4, 0f, -67f, 0f, 0f, true, 2, 30);
            Assert.That(train.Reversed, Is.True);
            train.Car(2, true, out single, out _, out _);
            Assert.That(single, Is.EqualTo(1f), "a single pantograph does not swap by direction");
            // Away from wires it folds.
            train.Update(4, 0f, -67f, 0f, 0f, false, 2 + 30 * 10, 30);
            train.Car(2, true, out single, out _, out _);
            Assert.That(single, Is.EqualTo(0f));
        }

        // ---------------------------------------------------------------- doors, lamps and mirrors

        [Test]
        public void DoorsLampsAndMirrorsAreParts()
        {
            var unit = Unit();
            int Count(string id, Func<PartMotion, bool> which) => unit[id].model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                // Double-leaf sliding doors: two leaves each, each door on both sides.
                Assert.That(Count(a.Id, m => m == PartMotion.DoorPlusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door+z leaves");
                Assert.That(Count(a.Id, m => m == PartMotion.DoorMinusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door-z leaves");
            }

            Assert.That(Count(End, m => m == PartMotion.HeadlightPlusZ), Is.EqualTo(2), "a headlight in each lamp cluster");
            Assert.That(Count(End, m => m == PartMotion.TaillightPlusZ), Is.EqualTo(2), "a red tail light inboard of each");
            Assert.That(Count(End, m => m == PartMotion.HeadlightMinusZ || m == PartMotion.TaillightMinusZ), Is.Zero, "no lamps at the inner end");
            Assert.That(Count(End, m => m == PartMotion.MirrorPlusZ), Is.EqualTo(2), "a mirror each side of the cab");
            Assert.That(Count(End, m => m == PartMotion.MirrorMinusZ), Is.Zero);
            foreach (string id in new[] { PanCar, MidCar })
            {
                Assert.That(Count(id, ModelMotion.IsLamp), Is.Zero, id);
                Assert.That(Count(id, ModelMotion.IsMirror), Is.Zero, id);
            }
        }

        [Test]
        public void MirrorNodeNames()
        {
            Assert.That(ModelMotion.FromNodeName("mirror+z"), Is.EqualTo(PartMotion.MirrorPlusZ));
            Assert.That(ModelMotion.FromNodeName("Mirror-z.001"), Is.EqualTo(PartMotion.MirrorMinusZ));
            Assert.That(ModelMotion.FromNodeName("mirror"), Is.EqualTo(PartMotion.None), "a mirror names its end");
            Assert.That(ModelMotion.IsMirror(PartMotion.MirrorPlusZ), Is.True);
            Assert.That(ModelMotion.IsMirror(PartMotion.HeadlightPlusZ), Is.False);
            Assert.That(ModelMotion.IsLamp(PartMotion.MirrorPlusZ), Is.False, "a mirror is drawn whether or not its end leads");
            Assert.That(ModelMotion.LampLit(PartMotion.MirrorMinusZ, LampEnd.Off, LampEnd.Off), Is.True);
            Assert.That(ModelMotion.LeansWithBody(PartMotion.MirrorPlusZ), Is.True);
        }

        [Test]
        public void AMirrorSwingsOutOnTheLeadingCabOnly()
        {
            const float Out = ModelMotion.MirrorSwingDegrees;
            // Where they should be: out at the end that leads (headlights), folded at the back and where cars meet.
            Assert.That(ModelMotion.MirrorTarget(LampEnd.Head), Is.EqualTo(1f));
            Assert.That(ModelMotion.MirrorTarget(LampEnd.Tail), Is.EqualTo(0f));
            Assert.That(ModelMotion.MirrorTarget(LampEnd.Off), Is.EqualTo(0f));
            // The +Z end's out: its mirrors swing out, each away from the body on its own side.
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, 1.5f, 1f, 0f), Is.EqualTo(-Out));
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, -1.5f, 1f, 0f), Is.EqualTo(Out));
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorMinusZ, 1.5f, 1f, 0f), Is.Zero, "the other end's stay folded");
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, 1.5f, 0f, 0f), Is.Zero);
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorMinusZ, 1.5f, 0f, 1f), Is.EqualTo(Out));
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorMinusZ, -1.5f, 0f, 1f), Is.EqualTo(-Out));
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.HeadlightPlusZ, 1.5f, 1f, 1f), Is.Zero, "not a mirror");
            // Half out is half the swing, eased at both ends.
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, 1.5f, 0.5f, 0f), Is.EqualTo(-Out / 2f).Within(1e-4f));
            Assert.That(Math.Abs(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, 1.5f, 0.1f, 0f)), Is.LessThan(Out * 0.1f), "slow to start");

            // Swung out, a mirror points away from the body: Unity turns (x, z) by a about Y to
            // (x cos a + z sin a, -x sin a + z cos a). Folded, a +Z end's points to -Z, a -Z end's to +Z.
            float OutX(PartMotion m, float side)
            {
                double a = ModelMotion.MirrorDegrees(m, side, 1f, 1f) * Math.PI / 180.0;
                double z = m == PartMotion.MirrorPlusZ ? -1.0 : 1.0;
                return (float)(z * Math.Sin(a));
            }

            Assert.That(OutX(PartMotion.MirrorPlusZ, 1.5f), Is.GreaterThan(0.9f), "right side: out to +X");
            Assert.That(OutX(PartMotion.MirrorPlusZ, -1.5f), Is.LessThan(-0.9f), "left side: out to -X");
            Assert.That(OutX(PartMotion.MirrorMinusZ, 1.5f), Is.GreaterThan(0.9f));
            Assert.That(OutX(PartMotion.MirrorMinusZ, -1.5f), Is.LessThan(-0.9f));
        }

        [Test]
        public void MirrorsEaseOutAndFoldOverTwoSecondsWhenATrainReverses()
        {
            Assert.That(ModelMotion.MirrorStep(0f, 1f, 0.5f), Is.EqualTo(0.5f / ModelMotion.MirrorSeconds).Within(1e-6f));
            Assert.That(ModelMotion.MirrorStep(0.9f, 1f, 1f), Is.EqualTo(1f), "never past out");
            Assert.That(ModelMotion.MirrorStep(0.2f, 0f, 1f), Is.EqualTo(0f), "never past folded");
            Assert.That(ModelMotion.MirrorStep(0.5f, 0f, -1f), Is.EqualTo(0.5f), "no time, no move");

            // A unit of four first seen going towards +Z: car 1's front cab has its mirrors out, the rest folded.
            var train = new TrainMirrors();
            train.Update(4, 0f, 0f, 0f, -67f, 1, 30);
            train.Car(0, Turned(0), out float car1, out float car1Back);
            train.Car(3, Turned(3), out float car4, out float car4Back);
            Assert.That((car1, car1Back, car4, car4Back), Is.EqualTo((1f, 0f, 0f, 0f)), "car 4 is drawn turned round: its +Z cab trails");

            // It reverses: car 4 leads, drawn first and no longer turned round. A second on, both are halfway.
            train.Update(4, 0f, -67f, 0f, 0f, 1 + 30, 30);
            Assert.That(train.Reversed, Is.True);
            train.Car(0, false, out float newFront, out _);
            train.Car(3, true, out float oldFront, out _);
            Assert.That(newFront, Is.EqualTo(0.5f).Within(1e-5f), "car 4's swinging out");
            Assert.That(oldFront, Is.EqualTo(0.5f).Within(1e-5f), "car 1's folding");
            Assert.That(ModelMotion.MirrorDegrees(PartMotion.MirrorPlusZ, 1.5f, newFront, 0f), Is.EqualTo(-ModelMotion.MirrorSwingDegrees / 2f).Within(1e-3f));
            // Another second: done.
            train.Update(4, 0f, -67f, 0f, 0f, 1 + 60, 30);
            train.Car(0, false, out newFront, out _);
            train.Car(3, true, out oldFront, out _);
            Assert.That((newFront, oldFront), Is.EqualTo((1f, 0f)));
            // Another number of cars (two units coupled): starts again where they should be.
            train.Update(8, 0f, 0f, 0f, -134f, 100, 30);
            Assert.That(train.Cars, Is.EqualTo(8));
            train.Car(0, false, out car1, out _);
            train.Car(4, false, out float car5, out _);
            Assert.That((car1, car5), Is.EqualTo((1f, 0f)), "the second unit's front cab keeps them folded");
        }

        [Test]
        public void TwoUnitsCoupledOpenMirrorsAndShowLampsOnlyAtTheTrainsEnds()
        {
            var unit = Unit();
            TransitVehicleType one = Train(unit);
            TransitVehicleType two = TransitVehicleCatalog.Coupled(one, 2, End + ".x2", "Articulated commuter unit, two coupled");
            Assert.That(two.Cars, Is.EqualTo(8));
            Assert.That(two.Units, Is.EqualTo(2));
            Assert.That(two.Seats, Is.EqualTo(360));
            Assert.That(two.LengthMetres, Is.EqualTo(133.6f).Within(0.1f));
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Pack, End), unit[End].asset.Spec, AssetDefinition.FullId(Pack, End), unit[End].asset.Spec), Is.True);
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Pack, End), unit[End].asset.Spec.Coupler, AssetDefinition.FullId(Pack, "pt-double-deck-emu"), "scharfenberg-10"),
                Is.True, "with the CP 3500 double-deck unit (#936)");
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Pack, End), unit[End].asset.Spec.Coupler, AssetDefinition.FullId(Pack, "pt-tilting-emu"), "pendolino"), Is.False);
            TransitVehicleType three = TransitVehicleCatalog.Coupled(one, 3, End + ".x3", "Articulated commuter unit, three coupled");
            Assert.That(three.Cars, Is.EqualTo(12));
            Assert.That(three.Seats, Is.EqualTo(540));
            Assert.That(three.LengthMetres, Is.EqualTo(200.4f).Within(0.1f));

            // Front to back: which cabs show lamps and have their mirrors out. Only driving cars have cabs.
            var lit = new List<string>();
            var mirrorsOut = new List<int>();
            for (int k = 0; k < 8; k++)
            {
                ModelMotion.CarLamps(k, 8, Turned(k), out LampEnd plusZ, out LampEnd _);
                if (ModelOf(k) != End) continue;
                if (plusZ != LampEnd.Off) lit.Add($"car {k + 1} {plusZ}");
                if (ModelMotion.MirrorTarget(plusZ) > 0f) mirrorsOut.Add(k + 1);
            }

            Assert.That(lit, Is.EqualTo(new[] { "car 1 Head", "car 8 Tail" }), "the noses of cars 4 and 5, where the units meet, stay dark");
            Assert.That(mirrorsOut, Is.EqualTo(new[] { 1 }), "only the train's leading cab: not the second unit's front cab (car 5)");

            // The train reverses: what was car 8 is drawn first, so its mirrors swing out and car 1's fold.
            ModelMotion.CarLamps(0, 8, Turned(0), out LampEnd newFront, out LampEnd _);
            ModelMotion.CarLamps(7, 8, Turned(7), out LampEnd oldFront, out LampEnd _);
            Assert.That(ModelMotion.MirrorTarget(newFront), Is.EqualTo(1f));
            Assert.That(ModelMotion.MirrorTarget(oldFront), Is.EqualTo(0f));

            // Under wires each unit's pantograph, on its car 2, is up: cars 2 and 6.
            var train = new TrainPantographs();
            train.Update(8, 0f, 0f, 0f, -134f, true, 1, 30);
            var up = new List<int>();
            for (int k = 0; k < 8; k++)
            {
                if (ModelOf(k) != PanCar) continue;
                train.Car(k, Turned(k), out float single, out _, out _);
                if (single > 0.5f) up.Add(k + 1);
            }

            Assert.That(up, Is.EqualTo(new[] { 2, 6 }));
        }

        // ---------------------------------------------------------------- cars on curves

        [Test]
        public void ACarStandsOnTheChordBetweenItsEnds()
        {
            // Straight: halfway between the ends, facing from the back to the front.
            Assert.That(CarPlacement.Between(0f, 1f, 20f, 0f, 3f, 5f, out float cx, out float cy, out float cz, out float dx, out float dz), Is.True);
            Assert.That((cx, cy, cz), Is.EqualTo((0f, 2f, 12.5f)));
            Assert.That((dx, dz), Is.EqualTo((0f, 1f)));

            // On a 300 m curve, cars of 18.34, 15.06, 15.06 and 18.34 m: each car's ends on the track, so each car's
            // back end, as drawn, is where the next car's front end is drawn: the joint over the shared bogie.
            const double R = 300.0;
            double[] lengths = { 18.34, 15.06, 15.06, 18.34 };
            (float x, float z) OnCurve(double s) => ((float)(R - R * Math.Cos(s / R)), (float)(R * Math.Sin(s / R)));
            double along = 0;
            (float x, float z)? previousBack = null;
            foreach (double length in lengths)
            {
                (float fx, float fz) = OnCurve(-along);
                (float bx, float bz) = OnCurve(-(along + length));
                Assert.That(CarPlacement.Between(fx, 0f, fz, bx, 0f, bz, out cx, out _, out cz, out dx, out dz), Is.True);
                float half = (float)Math.Sqrt((fx - bx) * (fx - bx) + (fz - bz) * (fz - bz)) / 2f;
                Assert.That(Math.Sqrt(dx * dx + dz * dz), Is.EqualTo(1.0).Within(1e-5));
                Assert.That(cx + dx * half, Is.EqualTo(fx).Within(1e-3f), "its front end on the track");
                Assert.That(cz + dz * half, Is.EqualTo(fz).Within(1e-3f));
                (float x, float z) back = (cx - dx * half, cz - dz * half);
                Assert.That(back.x, Is.EqualTo(bx).Within(1e-3f), "its back end on the track");
                Assert.That(back.z, Is.EqualTo(bz).Within(1e-3f));
                if (previousBack.HasValue)
                {
                    Assert.That(fx, Is.EqualTo(previousBack.Value.x).Within(1e-3f), "it meets the car in front");
                    Assert.That(fz, Is.EqualTo(previousBack.Value.z).Within(1e-3f));
                }

                previousBack = back;
                along += length;
            }

            // Ends on top of each other give no direction.
            Assert.That(CarPlacement.Between(4f, 0f, 4f, 4f, 1f, 4.01f, out cx, out _, out cz, out dx, out dz), Is.False);
            Assert.That((cx, cz, dx, dz), Is.EqualTo((4f, 4f, 0f, 0f)));
        }

        [Test]
        public void OnlyArticulatedCarsAreSetOnTheChordOthersByTheTrackAtTheirFront()
        {
            // In the pack, only the articulated unit's cars say so; the tilting unit's cars ride on bogies of their own.
            using (ModPackage package = ModPackage.Open(PackFolder()))
            {
                var errors = new List<string>();
                string[] articulated = AssetDefinition.ReadAll(package, errors).Where(a => a.Spec.Articulated).Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                Assert.That(articulated, Is.EqualTo(new[] { End, MidCar, PanCar }));
            }

            // A car of 15.06 m whose front is on a 300 m curve. Set by the way the track points at its front (any car
            // not articulated, as before), its back end leaves the track, so the next car's front would not meet it;
            // set on the chord, it stays on the track.
            const double R = 300.0, L = 15.06;
            (float x, float z) OnCurve(double s) => ((float)(R - R * Math.Cos(s / R)), (float)(R * Math.Sin(s / R)));
            (float fx, float fz) = OnCurve(0);
            (float bx, float bz) = OnCurve(-L);
            float tangentBackX = fx - 0f * (float)L, tangentBackZ = fz - 1f * (float)L; // facing +Z at its front
            double offTrack = Math.Sqrt((tangentBackX - bx) * (tangentBackX - bx) + (tangentBackZ - bz) * (tangentBackZ - bz));
            Assert.That(offTrack, Is.GreaterThan(0.3), "the old way: the back end some 38 cm off the track");
            Assert.That(CarPlacement.Between(fx, 0f, fz, bx, 0f, bz, out float cx, out _, out float cz, out float dx, out float dz), Is.True);
            float half = (float)Math.Sqrt((fx - bx) * (fx - bx) + (fz - bz) * (fz - bz)) / 2f;
            Assert.That(cx - dx * half, Is.EqualTo(bx).Within(1e-3f), "on the chord: the back end on the track");
            Assert.That(cz - dz * half, Is.EqualTo(bz).Within(1e-3f));
        }

        [Test]
        public void TheArticulatedKeyRoundTripsAndIsForRailOnly()
        {
            var car = new AssetDefinition
            {
                Id = "a", Name = "Car", Type = BuildingType.Vehicle, Mode = VehicleMode.Rail, MaxSpeedKmh = 140, Passengers = 140,
                WidthMetres = 3.1, DepthMetres = 15, HeightMetres = 4, Role = "train",
            };
            car.Spec = VehicleSpec.Defaults("train", VehicleMode.Rail, 140, 0, 15);
            car.Spec.GaugeMm = 1668;
            car.Spec.PowerSystems = new[] { PowerSystem.Ac25kV50Hz };
            car.Spec.Articulated = true;
            AssetDefinition back = AssetDefinition.Parse(car.ToToml());
            Assert.That(back.Spec.Articulated, Is.True);
            Assert.That(AssetChecks.Run(back, null).Where(c => c.Code == "vehicle-performance"), Is.Empty);
            car.Spec.Articulated = false;
            Assert.That(AssetDefinition.Parse(car.ToToml()).Spec.Articulated, Is.False, "not written when false");

            const string head = "id = \"x\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\n[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 100\npassengers = 10\n";
            Assert.That(AssetDefinition.Parse(head + "articulated = true\n").Spec.Articulated, Is.True);
            Assert.Throws<ModException>(() => AssetDefinition.Parse(head + "articulated = \"yes\"\n"));

            var bus = new AssetDefinition { Id = "b", Name = "Bus", Type = BuildingType.Vehicle, Mode = VehicleMode.Road, MaxSpeedKmh = 80, Passengers = 90, WidthMetres = 2.55, DepthMetres = 12, HeightMetres = 3.1 };
            bus.Spec = VehicleSpec.Defaults("bus", VehicleMode.Road, 90, 0, 12);
            bus.Spec.GaugeMm = OpenSquare.Core.Rail.TrackGauges.Unset;
            bus.Spec.Articulated = true;
            Assert.That(AssetChecks.Run(bus, null).Any(c => c.Code == "vehicle-performance"), Is.True, "only rail cars say they are articulated");
        }

        // ---------------------------------------------------------------- where it runs

        [Test]
        public void TheUnitRunsOnlyOnIberianGaugeAt25kV()
        {
            TransitVehicleType t = Train(Unit());
            byte heavy = (byte)(RailKind.Heavy + 1), commuter = (byte)(RailKind.Commuter + 1);
            const int Iberian = RailRules.IberianGaugeMm, Standard = RailRules.StandardGaugeMm;
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "Iberian gauge, 25 kV 50 Hz");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "main lines too, as to Coimbra");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "standard gauge");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Dc1500V), Is.False, "1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Dc3kV), Is.False, "3 kV DC, as in Spain");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, false, false, false), Is.False, "no wires");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, false, true, false, PowerSystem.Dc750V), Is.False, "third rail");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, (byte)(RailKind.HighSpeed + 1), Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "no high-speed lines");
        }
    }
}
