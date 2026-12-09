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
    /// The double-deck commuter unit (#936, core.vehicles-portugal/pt-double-deck-emu,
    /// after the CP 3500 series): four cars of two models (a driving car at each end,
    /// two intermediate trailers named by its formation) adding up to the real unit's
    /// figures, a pantograph at each driving car's inner end of which only the leading
    /// car's rises, doors and lamps as parts, two units coupled nose to nose with the
    /// noses where they meet dark, and the route rules that keep it to Iberian gauge
    /// at 25 kV 50 Hz.
    /// </summary>
    public class DoubleDeckUnitTests
    {
        const string Pack = "core.vehicles-portugal";
        const string End = "pt-double-deck-emu";
        const string Trailer = "pt-double-deck-emu-car";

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

        [Test]
        public void FourDoubleDeckCarsAddUpToTheRealUnit()
        {
            var unit = Unit();
            AssetDefinition end = unit[End].asset;
            Assert.That(unit.Keys, Is.EquivalentTo(new[] { End, Trailer }));
            Assert.That(end.Spec.TrainCars, Is.EqualTo(4));
            Assert.That(end.Spec.Formation, Is.EqualTo(new[] { Trailer, Trailer }));
            Assert.That(end.Spec.MiddleCar, Is.EqualTo(Trailer));
            Assert.That(end.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm));
            Assert.That(end.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz }));
            Assert.That(end.Spec.LineKind, Is.EqualTo("commuter"));
            Assert.That(end.Spec.Coupler, Is.EqualTo("scharfenberg-10"), "automatic Scharfenberg type 10 couplers");
            Assert.That(end.Spec.MaxUnits, Is.EqualTo(2), "two units run coupled at most");
            Assert.That(end.Available.Value.Year, Is.EqualTo(1999));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.IberianGaugeMm), a.Id);
                Assert.That(a.WidthMetres, Is.EqualTo(2.92).Within(0.005), a.Id);
                Assert.That(a.Spec.Doors, Is.EqualTo(2), $"{a.Id}: two doors a side");
                Assert.That(AssetChecks.Run(a, unit[a.Id].model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }

            Assert.That(end.DepthMetres, Is.EqualTo(26.9).Within(0.01));
            Assert.That(unit[Trailer].asset.DepthMetres, Is.EqualTo(26.4).Within(0.01));
            Assert.That(unit[Trailer].asset.HeightMetres, Is.EqualTo(4.3).Within(0.01), "a double-deck body");
            Assert.That(unit[Trailer].asset.Spec.PowerKw, Is.EqualTo(0), "a trailer");

            // The whole unit: 106.6 m, 225.2 t, 3475 kW, 140 km/h, 480 seats and 680 standing (CP's 1156 places), a wheelchair place at each end.
            TransitVehicleType t = Train(unit);
            Assert.That(t.Cars, Is.EqualTo(4));
            Assert.That(t.Seats, Is.EqualTo(480));
            Assert.That(t.Spec.Standing, Is.EqualTo(680));
            Assert.That(t.Spec.WheelchairSpaces, Is.EqualTo(2));
            Assert.That(t.LengthMetres, Is.EqualTo(106.6f).Within(0.05f));
            Assert.That(t.Spec.EmptyMassTonnes, Is.EqualTo(225.2).Within(0.01));
            Assert.That(t.Spec.PowerKw, Is.EqualTo(3475));
            Assert.That(t.Spec.AccelerationMs2, Is.EqualTo(0.9).Within(1e-6));
            Assert.That(t.MaxSpeedKmh, Is.EqualTo(140f));
            Assert.That(t.Spec.Doors, Is.EqualTo(8));
        }

        [Test]
        public void EachDrivingCarHasAPantographAtItsInnerEndAndOnlyTheLeadingCarsRises()
        {
            var unit = Unit();
            string[] Pans(string id) => unit[id].model.NodeNames.Where(n => ModelMotion.IsPantograph(ModelMotion.FromNodeName(n))).ToArray();
            Assert.That(Pans(End), Is.EqualTo(new[] { "pantograph-z" }), "at the driving car's inner end, away from its cab");
            Assert.That(Pans(Trailer), Is.Empty);
            Assert.That(unit[End].asset.Animation.Parts.Select(p => p.ToString()), Is.EqualTo(new[] { "pantograph-z:wire" }));

            // The back driving car is drawn turned round, its pantograph at its end towards car 3.
            Assert.That(TransitVehicleCatalog.FormationCarTurned(0, 4, 2), Is.False);
            Assert.That(TransitVehicleCatalog.FormationCarTurned(1, 4, 2), Is.False);
            Assert.That(TransitVehicleCatalog.FormationCarTurned(2, 4, 2), Is.True);
            Assert.That(TransitVehicleCatalog.FormationCarTurned(3, 4, 2), Is.True);

            var train = new TrainPantographs();
            train.Update(4, 0f, 0f, 0f, -107f, true, 1, 30); // under wires, going towards +Z, car 1 leading
            train.Car(0, false, out _, out _, out float car1);
            train.Car(3, true, out _, out _, out float car4);
            Assert.That((car1, car4), Is.EqualTo((1f, 0f)), "car 1's pantograph is at its trailing end, car 4's at its leading end");

            // The same unit going back: car 4 leads, so its pantograph rises and car 1's folds.
            train.Update(4, 0f, -107f, 0f, 0f, true, 2, 30);
            Assert.That(train.Reversed, Is.True);
            train.Car(0, false, out _, out _, out float car4Back);
            train.Car(3, true, out _, out _, out float car1Back);
            Assert.That(car4Back, Is.GreaterThan(0f).And.LessThan(1f), "car 4's rising");
            Assert.That(car1Back, Is.GreaterThan(0f).And.LessThan(1f), "car 1's folding");
            train.Update(4, 0f, -107f, 0f, 0f, true, 2 + 30 * 10, 30);
            train.Car(0, false, out _, out _, out car4Back);
            train.Car(3, true, out _, out _, out car1Back);
            Assert.That((car4Back, car1Back), Is.EqualTo((1f, 0f)));

            // Away from wires both fold.
            train.Update(4, 0f, -107f, 0f, 0f, false, 2 + 30 * 20, 30);
            train.Car(0, false, out _, out _, out car4Back);
            Assert.That(car4Back, Is.EqualTo(0f));
        }

        [Test]
        public void DoorsAndLampsAreParts()
        {
            var unit = Unit();
            int Count(string id, Func<PartMotion, bool> which) => unit[id].model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                // Double-leaf doors: two leaves sliding apart, each door on both sides.
                Assert.That(Count(a.Id, m => m == PartMotion.DoorPlusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door+z leaves");
                Assert.That(Count(a.Id, m => m == PartMotion.DoorMinusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door-z leaves");
                Assert.That(Count(a.Id, m => m == PartMotion.Wheel), Is.EqualTo(8), $"{a.Id}: two bogies");
            }

            Assert.That(Count(End, m => m == PartMotion.HeadlightPlusZ), Is.EqualTo(2), "a headlight in each cluster low on the nose");
            Assert.That(Count(End, m => m == PartMotion.TaillightPlusZ), Is.EqualTo(2), "a red tail light beside each");
            Assert.That(Count(End, m => m == PartMotion.HeadlightMinusZ || m == PartMotion.TaillightMinusZ), Is.Zero, "no lamps at the inner end");
            Assert.That(Count(Trailer, ModelMotion.IsLamp), Is.Zero);
        }

        [Test]
        public void TwoUnitsCoupledShowLampsOnlyAtTheirOuterNosesAndRaiseOnePantographEach()
        {
            var unit = Unit();
            TransitVehicleType one = Train(unit);
            TransitVehicleType two = TransitVehicleCatalog.Coupled(one, 2, End + ".x2", "Double-deck commuter unit, two coupled");
            Assert.That(two.Cars, Is.EqualTo(8));
            Assert.That(two.Units, Is.EqualTo(2));
            Assert.That(two.Seats, Is.EqualTo(960));
            Assert.That(two.LengthMetres, Is.EqualTo(213.2f).Within(0.1f));
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Pack, End), unit[End].asset.Spec, AssetDefinition.FullId(Pack, End), unit[End].asset.Spec), Is.True);
            Assert.That(Couplers.CanCouple("p/a", "scharfenberg-10", "p/b", "pendolino"), Is.False, "not with the tilting unit");

            // Each unit's back half is turned round: cars 3, 4, 7 and 8.
            bool Turned(int k) => TransitVehicleCatalog.FormationCarTurned(k % 4, 4, 2);
            var lit = new List<string>();
            for (int k = 0; k < 8; k++)
            {
                ModelMotion.CarLamps(k, 8, Turned(k), out LampEnd plusZ, out LampEnd _);
                if (plusZ != LampEnd.Off) lit.Add($"car {k + 1} {plusZ}");
            }

            Assert.That(lit, Is.EqualTo(new[] { "car 1 Head", "car 8 Tail" }), "the noses of cars 4 and 5, where the units meet, stay dark");

            // Under wires each unit's leading driving car raises its pantograph: cars 1 and 5.
            var train = new TrainPantographs();
            train.Update(8, 0f, 0f, 0f, -214f, true, 1, 30);
            var up = new List<int>();
            foreach (int k in new[] { 0, 3, 4, 7 })
            {
                train.Car(k, Turned(k), out _, out _, out float minusZ);
                if (minusZ > 0.5f) up.Add(k + 1);
            }

            Assert.That(up, Is.EqualTo(new[] { 1, 5 }));
        }

        [Test]
        public void TheUnitRunsOnlyOnIberianGaugeAt25kV()
        {
            TransitVehicleType t = Train(Unit());
            byte heavy = (byte)(RailKind.Heavy + 1), commuter = (byte)(RailKind.Commuter + 1);
            const int Iberian = RailRules.IberianGaugeMm, Standard = RailRules.StandardGaugeMm;
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "Iberian gauge, 25 kV 50 Hz");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "main lines too");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "standard gauge");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Dc1500V), Is.False, "1.5 kV DC, as on the coastal line");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, false, false, false), Is.False, "no wires");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, (byte)(RailKind.HighSpeed + 1), Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "no high-speed lines");
        }
    }
}
