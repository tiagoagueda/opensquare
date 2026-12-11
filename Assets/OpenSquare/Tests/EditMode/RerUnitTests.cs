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
    /// The dual-voltage double-deck RER unit (#997, core.vehicles-france/fr-rer-ng-*,
    /// after the RER NG, SNCF Z 58000 and Z 58500) in its two lengths: six cars and
    /// seven, each a single-deck end car at either end and double-deck motor cars
    /// and trailers between them named by the end car's formation, adding up to the
    /// real trains' lengths and places; a pantograph at each end car's inner end of
    /// which only the leading car's rises; doors, lamps and cab mirrors as parts; two
    /// units coupled; and the route rules that keep it to standard gauge under
    /// 25 kV 50 Hz or 1.5 kV DC.
    /// </summary>
    public class RerUnitTests
    {
        const string Pack = "core.vehicles-france";
        const string Prefix = "fr-rer-ng";
        const string Six = "fr-rer-ng-6";
        const string Seven = "fr-rer-ng-7";
        const string Motor = "fr-rer-ng-motor";
        const string Trailer = "fr-rer-ng-trailer";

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
            return assets.Where(a => a.Id.StartsWith(Prefix + "-", StringComparison.Ordinal))
                .ToDictionary(a => a.Id, a => (a, GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{a.Id}/{a.Model}"))));
        }

        static TransitVehicleType Train(Dictionary<string, (AssetDefinition asset, GltfInfo model)> unit, string endId)
        {
            AssetDefinition end = unit[endId].asset;
            List<AssetDefinition> formation = end.Spec.Formation.Select(id => unit[id].asset).ToList();
            AssetDefinition middle = unit[end.Spec.MiddleCar].asset;
            return TransitVehicleCatalog.FromTrain(endId, end.Name, TransitMode.CommuterRail, AssetDefinition.FullId(Pack, end.Id), end,
                AssetDefinition.FullId(Pack, middle.Id), middle, formation);
        }

        [Test]
        public void FourModelsMakeBothLengths()
        {
            var unit = Unit();
            Assert.That(unit.Keys, Is.EquivalentTo(new[] { Six, Seven, Motor, Trailer }));
            Assert.That(unit[Six].asset.Spec.Formation, Is.EqualTo(new[] { Motor, Trailer, Trailer, Motor }), "end, motor, two trailers, motor, end");
            Assert.That(unit[Seven].asset.Spec.Formation, Is.EqualTo(new[] { Motor, Trailer, Trailer, Trailer, Motor }), "a third trailer");
            foreach (string end in new[] { Six, Seven })
            {
                VehicleSpec s = unit[end].asset.Spec;
                Assert.That(s.TrainCars, Is.EqualTo(s.Formation.Length + 2), end);
                Assert.That(s.MiddleCar, Is.EqualTo(Trailer), end);
                Assert.That(s.Coupler, Is.EqualTo("scharfenberg-10"), end);
                Assert.That(s.MaxUnits, Is.EqualTo(2), $"{end}: two units run coupled at most (Tiago, 11 December 2026)");
                Assert.That(s.PowerKw, Is.EqualTo(5000), $"{end}: 5000 kW on 25 kV");
            }

            Assert.That(unit[Six].asset.Available.Value.Year, Is.EqualTo(2023), "RER E, November 2023");
            Assert.That(unit[Seven].asset.Available.Value.Year, Is.EqualTo(2024), "RER D, December 2024");
            foreach ((AssetDefinition a, GltfInfo model) in unit.Values)
            {
                Assert.That(a.Spec.GaugeMm, Is.EqualTo(RailRules.StandardGaugeMm), a.Id);
                Assert.That(a.Spec.PowerSystems, Is.EqualTo(new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Dc1500V }), $"{a.Id}: dual voltage");
                Assert.That(a.Spec.LineKind, Is.EqualTo("commuter"), a.Id);
                Assert.That(a.WidthMetres, Is.EqualTo(2.996).Within(0.005), a.Id);
                Assert.That(a.Spec.Doors, Is.EqualTo(2), $"{a.Id}: two doors a side");
                Assert.That(a.Spec.StepFree, Is.True, $"{a.Id}: level boarding");
                Assert.That(AssetChecks.Run(a, model).Where(r => r.Severity != CheckSeverity.Info), Is.Empty, a.Id);
            }

            Assert.That(unit[Six].asset.DepthMetres, Is.EqualTo(20.0).Within(0.01), "a 20 m end car");
            Assert.That(unit[Motor].asset.DepthMetres, Is.EqualTo(18.0).Within(0.01));
            Assert.That(unit[Trailer].asset.DepthMetres, Is.EqualTo(18.0).Within(0.01));
            Assert.That(unit[Trailer].asset.HeightMetres, Is.EqualTo(4.32).Within(0.01), "a double-deck body");
            Assert.That(unit[Trailer].asset.Spec.PowerKw, Is.EqualTo(0), "a trailer");
        }

        [Test]
        public void TheSixCarTrainIs112MetresAndTheSevenCar130()
        {
            var unit = Unit();
            TransitVehicleType six = Train(unit, Six), seven = Train(unit, Seven);
            Assert.That(six.Cars, Is.EqualTo(6));
            Assert.That(six.LengthMetres, Is.EqualTo(112f).Within(0.05f));
            Assert.That(six.Seats + six.Spec.Standing, Is.EqualTo(1564), "1563 places, rounded to the pairs of cars");
            Assert.That(six.Seats, Is.EqualTo(502), "Alstom's 501 seats");
            Assert.That(six.Spec.EmptyMassTonnes, Is.EqualTo(300).Within(0.01));
            Assert.That(six.Spec.AccelerationMs2, Is.EqualTo(1.18).Within(1e-6));
            Assert.That(six.Spec.WheelchairSpaces, Is.EqualTo(4), "two by each cab's door");
            Assert.That(six.Spec.Doors, Is.EqualTo(12));
            Assert.That(six.MaxSpeedKmh, Is.EqualTo(140f));

            Assert.That(seven.Cars, Is.EqualTo(7));
            Assert.That(seven.LengthMetres, Is.EqualTo(130f).Within(0.05f));
            Assert.That(seven.Seats + seven.Spec.Standing, Is.EqualTo(1862), "1861 places, rounded");
            Assert.That(seven.Spec.EmptyMassTonnes, Is.EqualTo(344).Within(0.01));
            Assert.That(seven.Spec.AccelerationMs2, Is.EqualTo(1.04).Within(1e-6), "the longer train is slower away");
            Assert.That(seven.Spec.Doors, Is.EqualTo(14));
        }

        [Test]
        public void EachEndCarHasAPantographAtItsInnerEndAndOnlyTheLeadingCarsRises()
        {
            var unit = Unit();
            string[] Pans(string id) => unit[id].model.NodeNames.Where(n => ModelMotion.IsPantograph(ModelMotion.FromNodeName(n))).ToArray();
            foreach (string end in new[] { Six, Seven })
            {
                Assert.That(Pans(end), Is.EqualTo(new[] { "pantograph-z" }), $"{end}: at the inner end, away from the cab");
                Assert.That(unit[end].asset.Animation.Parts.Select(p => p.ToString()), Is.EqualTo(new[] { "pantograph-z:wire" }));
            }

            Assert.That(Pans(Motor), Is.Empty);
            Assert.That(Pans(Trailer), Is.Empty);

            // The back half is drawn turned round: cars 4 to 6 of six, 5 to 7 of seven (the middle trailer is not).
            Assert.That(Enumerable.Range(0, 6).Select(k => TransitVehicleCatalog.FormationCarTurned(k, 6, 2)),
                Is.EqualTo(new[] { false, false, false, true, true, true }));
            Assert.That(Enumerable.Range(0, 7).Select(k => TransitVehicleCatalog.FormationCarTurned(k, 7, 2)),
                Is.EqualTo(new[] { false, false, false, false, true, true, true }));

            var train = new TrainPantographs();
            train.Update(7, 0f, 0f, 0f, -130f, true, 1, 30); // under wires, going towards +Z, car 1 leading
            train.Car(0, false, out _, out _, out float car1);
            train.Car(6, true, out _, out _, out float car7);
            Assert.That((car1, car7), Is.EqualTo((1f, 0f)), "car 1's pantograph trails it; car 7's leads");

            // Going back: car 7 leads, so its pantograph rises and car 1's folds; away from wires both fold.
            train.Update(7, 0f, -130f, 0f, 0f, true, 2 + 30 * 10, 30);
            train.Car(0, false, out _, out _, out float car7Back);
            train.Car(6, true, out _, out _, out float car1Back);
            Assert.That((car7Back, car1Back), Is.EqualTo((1f, 0f)));
            train.Update(7, 0f, -130f, 0f, 0f, false, 2 + 30 * 20, 30);
            train.Car(0, false, out _, out _, out car7Back);
            Assert.That(car7Back, Is.EqualTo(0f));
        }

        [Test]
        public void DoorsLampsAndMirrorsAreParts()
        {
            var unit = Unit();
            int Count(string id, Func<PartMotion, bool> which) => unit[id].model.NodeNames.Count(n => which(ModelMotion.FromNodeName(n)));
            foreach ((AssetDefinition a, GltfInfo _) in unit.Values)
            {
                // Double-leaf sliding doors on both sides: two leaves each sliding apart.
                Assert.That(Count(a.Id, m => m == PartMotion.DoorPlusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door+z leaves");
                Assert.That(Count(a.Id, m => m == PartMotion.DoorMinusZ), Is.EqualTo(2 * a.Spec.Doors), $"{a.Id}: door-z leaves");
                Assert.That(Count(a.Id, m => m == PartMotion.Wheel), Is.EqualTo(8), $"{a.Id}: two bogies of its own");
            }

            foreach (string end in new[] { Six, Seven })
            {
                Assert.That(Count(end, m => m == PartMotion.HeadlightPlusZ), Is.EqualTo(2), "a headlight each side under the mask");
                Assert.That(Count(end, m => m == PartMotion.TaillightPlusZ), Is.EqualTo(2), "a red tail light beside each");
                Assert.That(Count(end, m => m == PartMotion.HeadlightMinusZ || m == PartMotion.TaillightMinusZ), Is.Zero, "none at the inner end");
                Assert.That(unit[end].model.NodeNames.Count(n => n == "mirror+z"), Is.EqualTo(2), "a cab mirror each side");
            }

            foreach (string car in new[] { Motor, Trailer })
            {
                Assert.That(Count(car, ModelMotion.IsLamp), Is.Zero, car);
                Assert.That(unit[car].model.NodeNames.Count(n => n.StartsWith("mirror", StringComparison.Ordinal)), Is.Zero, car);
            }
        }

        [Test]
        public void TwoUnitsCoupledShowLampsOnlyAtTheirOuterNosesAndRaiseOnePantographEach()
        {
            var unit = Unit();
            TransitVehicleType one = Train(unit, Six);
            TransitVehicleType two = TransitVehicleCatalog.Coupled(one, 2, Six + ".x2", "Double-deck RER unit, two coupled");
            Assert.That(two.Cars, Is.EqualTo(12));
            Assert.That(two.Units, Is.EqualTo(2));
            Assert.That(two.LengthMetres, Is.EqualTo(224f).Within(0.1f));
            Assert.That(two.Seats + two.Spec.Standing, Is.EqualTo(2 * 1564));
            Assert.That(Couplers.CanCouple(AssetDefinition.FullId(Pack, Six), unit[Six].asset.Spec, AssetDefinition.FullId(Pack, Seven), unit[Seven].asset.Spec),
                Is.True, "the two lengths share their coupler");

            bool Turned(int k) => TransitVehicleCatalog.FormationCarTurned(k % 6, 6, 2);
            var lit = new List<string>();
            for (int k = 0; k < 12; k++)
            {
                ModelMotion.CarLamps(k, 12, Turned(k), out LampEnd plusZ, out LampEnd _);
                if (plusZ != LampEnd.Off) lit.Add($"car {k + 1} {plusZ}");
            }

            Assert.That(lit, Is.EqualTo(new[] { "car 1 Head", "car 12 Tail" }), "the noses of cars 6 and 7, where the units meet, stay dark");

            var train = new TrainPantographs();
            train.Update(12, 0f, 0f, 0f, -224f, true, 1, 30);
            var up = new List<int>();
            foreach (int k in new[] { 0, 5, 6, 11 })
            {
                train.Car(k, Turned(k), out _, out _, out float minusZ);
                if (minusZ > 0.5f) up.Add(k + 1);
            }

            Assert.That(up, Is.EqualTo(new[] { 1, 7 }), "each unit's leading end car");
        }

        [Test]
        public void TheUnitRunsOnStandardGaugeUnderEitherVoltage()
        {
            TransitVehicleType t = Train(Unit(), Seven);
            byte heavy = (byte)(RailKind.Heavy + 1), commuter = (byte)(RailKind.Commuter + 1);
            const int Standard = RailRules.StandardGaugeMm, Iberian = RailRules.IberianGaugeMm;
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Ac25kV50Hz), Is.True, "25 kV 50 Hz");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Dc1500V), Is.True, "1.5 kV DC");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, heavy, Standard, true, false, false, PowerSystem.Dc1500V), Is.True, "main lines too");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Ac15kV16Hz7), Is.False, "15 kV 16.7 Hz");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, true, false, false, PowerSystem.Dc3kV), Is.False, "3 kV DC");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Iberian, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "Iberian gauge");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, commuter, Standard, false, false, false), Is.False, "no wires");
            Assert.That(TrainRoutes.CanRun(t, t.GaugeMm, (byte)(RailKind.HighSpeed + 1), Standard, true, false, false, PowerSystem.Ac25kV50Hz), Is.False, "no high-speed lines");
        }
    }
}
