using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Voltages (#823): trains take the power systems their packs list, track
    /// carries one, and a train runs on wire or third rail only at a system it
    /// takes. The deck upgrade's checks compare them.
    /// </summary>
    public class TractionVoltageTests
    {
        static byte Lane(RailKind k) => (byte)(k + 1);

        static TransitVehicleType Train(string id, EnergySource energy, params PowerSystem[] systems) =>
            new TransitVehicleType { Id = id, Mode = TransitMode.HeavyRail, Energy = energy, GaugeMm = 1435, PowerSystems = systems };

        [Test]
        public void AnElectricTrainRunsOnlyAtASystemItTakes()
        {
            TransitVehicleType ac = Train("test.ac", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz);
            TransitVehicleType multi = Train("test.multi", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz, PowerSystem.Dc3kV);
            byte heavy = Lane(RailKind.Heavy);

            Assert.That(TrainRoutes.CanRun(ac, 1435, heavy, 1435, true, false, false, PowerSystem.Ac25kV50Hz), Is.True);
            Assert.That(TrainRoutes.CanRun(ac, 1435, heavy, 1435, true, false, false, PowerSystem.Dc3kV), Is.False, "a 25 kV train under 3 kV DC");
            Assert.That(TrainRoutes.CanRun(multi, 1435, heavy, 1435, true, false, false, PowerSystem.Dc3kV), Is.True, "a dual-system train takes both");
            Assert.That(TrainRoutes.CanRun(ac, 1435, heavy, 1435, true, false, false), Is.True, "a wire of no known system takes any train of its supply");
            Assert.That(TrainRoutes.CanRun(ac, 1435, heavy, 1435, false, false, false, default), Is.False, "still no wire, no run");
            Assert.That(TrainRoutes.CanRun(ac, 1435, 0, 0, false, false, true), Is.False, "the gauge changer is for variable-gauge trains, as before");
        }

        [Test]
        public void ATrainCarryingItsOwnPowerRunsUnderAnySystem()
        {
            TransitVehicleType diesel = Train("test.diesel", EnergySource.Diesel);
            TransitVehicleType bimode = Train("test.bimode", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz);
            bimode.SecondEnergy = EnergySource.Diesel;
            byte heavy = Lane(RailKind.Heavy);
            Assert.That(TrainRoutes.CanRun(diesel, 1435, heavy, 1435, true, false, false, PowerSystem.Dc3kV), Is.True);
            Assert.That(TrainRoutes.CanRun(bimode, 1435, heavy, 1435, true, false, false, PowerSystem.Dc3kV), Is.True, "on its diesel under the other system");
            Assert.That(TrainRoutes.SystemsOf(diesel, RailRules.Default()), Is.Empty);
        }

        [Test]
        public void ATrainWhosePackDoesNotSayTakesTheRulesSystemsForItsElectrification()
        {
            RailRules rules = RailRules.Default();
            TransitVehicleType unsaid = Train("test.unsaid", EnergySource.OverheadWire);
            IReadOnlyList<PowerSystem> systems = TrainRoutes.SystemsOf(unsaid, rules);
            Assert.That(systems, Is.SupersetOf(rules.Kind(RailKind.Heavy).OverheadSystems));
            Assert.That(systems, Is.SupersetOf(rules.Kind(RailKind.Commuter).OverheadSystems), "commuter track too, which main-line trains run on");
            Assert.That(TrainRoutes.SystemFits(unsaid, rules.PowerOf(RailKind.Heavy, Electrification.Overhead), rules), Is.True);
            foreach (PowerSystem p in rules.Kind(RailKind.Heavy).OverheadSystems)
            {
                Assert.That(TrainRoutes.SystemFits(unsaid, p, rules), Is.True, p.ToString());
            }

            TransitVehicleType shoes = Train("test.shoes", EnergySource.ThirdRail);
            Assert.That(TrainRoutes.SystemsOf(shoes, rules), Is.EquivalentTo(rules.Kind(RailKind.Heavy).ThirdRailSystems.Union(rules.Kind(RailKind.Commuter).ThirdRailSystems)));
        }

        [Test]
        public void ADeckRewiredToAnotherSystemRefusesTrainsThatDoNotTakeIt()
        {
            RailRules rules = RailRules.Default();
            RailCrossSection ac = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, rules, 1435, 0, PowerSystem.Ac25kV50Hz);
            RailCrossSection dc = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, rules, 1435, 0, PowerSystem.Dc3kV);
            TransitVehicleType acOnly = Train("test.ac", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz);
            TransitVehicleType both = Train("test.both", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz, PowerSystem.Dc3kV);
            TransitVehicleType diesel = Train("test.diesel", EnergySource.Diesel);

            Assert.That(DeckChoices.TrainRefusal(new[] { acOnly }, dc, rules), Is.Not.Null, "a 25 kV train on the deck rewired to 3 kV DC");
            Assert.That(DeckChoices.TrainRefusal(new[] { both, diesel }, dc, rules), Is.Null);
            Assert.That(DeckChoices.LineRefusal(new[] { acOnly }, dc, rules), Does.Contain("line"));
            Assert.That(DeckChoices.LineRefusal(new[] { both }, dc, rules), Is.Null);

            // The approach stays at 25 kV: at the joint every vehicle in use must take both.
            var acAtStart = new[] { (true, 1435, 0, Electrification.Overhead, PowerSystem.Ac25kV50Hz) };
            var acAtEnd = new[] { (false, 1435, 0, Electrification.Overhead, PowerSystem.Ac25kV50Hz) };
            Assert.That(DeckChoices.JoinRefusal(acAtStart, dc, new[] { acOnly }, rules), Does.Contain("start").And.Contain("powered"));
            Assert.That(DeckChoices.JoinRefusal(acAtEnd, dc, new[] { acOnly }, rules), Does.Contain("end").And.Contain("powered"));
            Assert.That(DeckChoices.JoinRefusal(acAtStart, dc, new[] { both }, rules), Is.Null, "a dual-system train crosses the system change");
            Assert.That(DeckChoices.JoinRefusal(acAtStart, dc, new[] { diesel }, rules), Is.Null, "a diesel takes neither and needs neither");
            Assert.That(DeckChoices.JoinRefusal(acAtStart, dc, new[] { both, acOnly }, rules), Is.Not.Null, "every vehicle in use must");
            Assert.That(DeckChoices.JoinRefusal(acAtStart, dc, null, rules), Is.Null, "nothing in use");
            Assert.That(DeckChoices.JoinRefusal(acAtStart, ac, new[] { acOnly }, rules), Is.Null, "the same system");
        }

        [Test]
        public void TracksArePoweredAlikeBySupplyAndSystem()
        {
            Assert.That(DeckChoices.SamePower(Electrification.Overhead, PowerSystem.Ac25kV50Hz, Electrification.Overhead, PowerSystem.Ac25kV50Hz), Is.True);
            Assert.That(DeckChoices.SamePower(Electrification.Overhead, PowerSystem.Ac25kV50Hz, Electrification.Overhead, PowerSystem.Ac15kV16Hz7), Is.False);
            Assert.That(DeckChoices.SamePower(Electrification.Overhead, PowerSystem.Ac25kV50Hz, Electrification.ThirdRail, PowerSystem.Ac25kV50Hz), Is.False);
            Assert.That(DeckChoices.SamePower(Electrification.Overhead, default, Electrification.Overhead, PowerSystem.Dc3kV), Is.True, "a system not known is taken as alike");
            Assert.That(DeckChoices.SamePower(Electrification.None, default, Electrification.None, default), Is.True);
        }

        [Test]
        public void AChoicesPowerIsTheParsedSystemAndOldTextIsReadBack()
        {
            Assert.That(DeckChoice.TryParse("power=25kV 50Hz", out DeckChoice old), Is.True, "as saves before voltages wrote it");
            Assert.That(old.Power, Is.EqualTo(PowerSystem.Ac25kV50Hz));
            Assert.That(old.Format(), Is.EqualTo("power=25kV 50Hz AC"));
            Assert.That(DeckChoice.TryParse(old.Format(), out DeckChoice back) && back.Equals(old), Is.True);
            Assert.That(DeckChoice.TryParse("power=none", out _), Is.False);
        }

        [Test]
        public void TheShippedRollingStockListsItsSystemsInData()
        {
            string folder = PackagesFolder();
            var packages = new[] { "core.europe-vehicles", "core.vehicles-france", "core.vehicles-germany" }
                .Select(p => ModPackage.Open(Path.Combine(folder, p))).ToList();
            try
            {
                AssetCatalog catalog = AssetCatalog.Build(packages);
                TransitVehicleCatalog.Refresh(catalog);

                // Every electric rail vehicle of these packs says what it takes (a trainset's middle cars run inside its train).
                var middles = new HashSet<string>(catalog.Vehicles.Where(v => v.Definition.Spec.MiddleCar.Length > 0)
                    .Select(v => AssetDefinition.FullId(v.Package.Id, v.Definition.Spec.MiddleCar)));
                foreach (CatalogAsset a in catalog.Vehicles.Where(v => v.Definition.Mode == VehicleMode.Rail && !middles.Contains(v.FullId)))
                {
                    VehicleSpec s = a.Definition.Spec;
                    bool electric = s.Primary == EnergySource.OverheadWire || s.Primary == EnergySource.ThirdRail || s.Secondary == EnergySource.OverheadWire || s.Secondary == EnergySource.ThirdRail;
                    if (electric) Assert.That(s.PowerSystems, Is.Not.Empty, a.FullId);
                }

                // The base game's trains take their models' systems from the Europe pack.
                TransitVehicleType emu = TransitVehicleCatalog.Type("commuter.emu4");
                Assert.That(emu.PowerSystems, Is.EquivalentTo(catalog.Find("core.europe-vehicles/commuter-train-car").Definition.Spec.PowerSystems));
                Assert.That(emu.PowerSystems, Has.Member(PowerSystem.Ac15kV16Hz7).And.Member(PowerSystem.Dc1500V));
                Assert.That(TransitVehicleCatalog.Type("metro.4car").PowerSystems, Has.Member(PowerSystem.Dc750V));

                // A French TGV takes 25 kV and 1.5 kV DC, not Germany's 15 kV.
                TransitVehicleType tgv = TransitVehicleCatalog.Types.First(t => t.AssetId == "core.vehicles-france/fr-high-speed-end");
                Assert.That(TrainRoutes.CanRun(tgv, 1435, Lane(RailKind.HighSpeed), 1435, true, false, false, PowerSystem.Ac25kV50Hz), Is.True);
                Assert.That(TrainRoutes.CanRun(tgv, 1435, Lane(RailKind.Heavy), 1435, true, false, false, PowerSystem.Dc1500V), Is.True);
                Assert.That(TrainRoutes.CanRun(tgv, 1435, Lane(RailKind.Heavy), 1435, true, false, false, PowerSystem.Ac15kV16Hz7), Is.False);

                // A freight yard's locomotives fit the system of the track near it; a yard set by the player (system not known) takes any.
                AssetDefinition de = catalog.Find("core.vehicles-germany/de-freight-electric").Definition;
                Assert.That(FreightTrains.Fits(de, new YardTrack(1435, true, false, PowerSystem.Ac15kV16Hz7)), Is.True);
                Assert.That(FreightTrains.Fits(de, new YardTrack(1435, true, false, PowerSystem.Dc3kV)), Is.False, "a 15 kV and 25 kV locomotive under 3 kV DC");
                Assert.That(FreightTrains.Fits(de, new YardTrack(1435, true, false)), Is.True);
                Assert.That(new YardTrack(1435, false, false, PowerSystem.Dc3kV), Is.EqualTo(new YardTrack(1435, false, false)), "no wire, no system");
            }
            finally
            {
                TransitVehicleCatalog.Refresh(null);
                packages.ForEach(p => p.Dispose());
            }
        }

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.europe-vehicles"))) return candidate;
                }
            }

            Assert.Fail("core.europe-vehicles not found");
            return null;
        }

        [Test]
        public void ADecksCopyKeepsItsLaneControls()
        {
            var deck = new StructureDeck { Name = "road", Network = DeckNetwork.Road };
            deck.LaneControl.Alternating = true;
            deck.LaneControl.Centre = true;
            deck.LaneControl.WholeRoad = true;
            deck.LaneControl.CentreOtherWay = LaneControlSpec.AfternoonWindow;
            deck.LaneControl.WholeRoadBackward = LaneControlSpec.MorningWindow;
            deck.LaneControl.Reversible.Add((LaneDirection.Forward, 1, LaneControlSpec.FirstOtherWay));
            deck.LaneControl.Gear = (ReversibleGear)1;

            StructureDeck copy = deck.Copy();
            Assert.That(copy.LaneControl, Is.Not.SameAs(deck.LaneControl), "its own, not shared");
            Assert.That(copy.LaneControl.Alternating, Is.True);
            Assert.That(copy.LaneControl.Centre, Is.True);
            Assert.That(copy.LaneControl.WholeRoad, Is.True);
            Assert.That(copy.LaneControl.CentreOtherWay, Is.EqualTo(LaneControlSpec.AfternoonWindow));
            Assert.That(copy.LaneControl.WholeRoadBackward, Is.EqualTo(LaneControlSpec.MorningWindow));
            Assert.That(copy.LaneControl.Reversible, Is.EqualTo(deck.LaneControl.Reversible));
            Assert.That(copy.LaneControl.Gear, Is.EqualTo(deck.LaneControl.Gear));
            Assert.That(deck.With(new DeckChoice { Preset = "core.avenue" }).LaneControl.Alternating, Is.True, "a deck as chosen keeps them too");
        }
    }
}
