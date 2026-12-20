using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Rubber-tyred metro (issue #1189), as on Paris lines 1, 4, 6, 11 and 14: the
    /// vehicle's running_gear, track equipped for rubber tyres, and the rule that
    /// rubber-tyred trains keep to it while steel-wheeled trains run on both.
    /// </summary>
    public class RubberTyredMetroTests
    {
        const int Standard = RailRules.StandardGaugeMm;

        const string Car = "id = \"mp\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.45\ndepth_m = 15.0\nheight_m = 3.5\n" +
                           "[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 80\npassengers = 150\nrole = \"metro\"\n";

        static byte Metro => (byte)(RailKind.Metro + 1);

        [TearDown]
        public void TearDown()
        {
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        static TransitVehicleType Train(string runningGear)
        {
            string toml = runningGear == null ? Car : Car + "running_gear = \"" + runningGear + "\"\n";
            return TransitVehicleCatalog.FromAsset("test.mp", "MP", TransitMode.Metro, "test/mp", AssetDefinition.Parse(toml));
        }

        [Test]
        public void RunningGearIsSteelUnlessTheFileSaysRubberTyred()
        {
            Assert.That(AssetDefinition.Parse(Car).Spec.RunningGear, Is.EqualTo(RunningGear.Steel));
            AssetDefinition rubber = AssetDefinition.Parse(Car + "running_gear = \"rubber_tyred\"\n");
            Assert.That(rubber.Spec.RunningGear, Is.EqualTo(RunningGear.RubberTyred));
            Assert.That(AssetDefinition.Parse(rubber.ToToml()).Spec.RunningGear, Is.EqualTo(RunningGear.RubberTyred), "round trip");
            Assert.That(AssetDefinition.Parse(Car).ToToml(), Does.Not.Contain("running_gear"), "steel, the default, is not written");
            Assert.That(AssetDefinition.Parse(Car + "running_gear = \"steel\"\n").Spec.RunningGear, Is.EqualTo(RunningGear.Steel));
        }

        [Test]
        public void TheEditorsRunningGearChoiceIsWrittenAndReadBack()
        {
            // The asset editor's steel / rubber-tyre choice sets Spec.RunningGear (#1194).
            AssetDefinition a = AssetDefinition.Parse(Car);
            a.Spec.RunningGear = RunningGear.RubberTyred;
            string toml = a.ToToml();
            Assert.That(toml, Does.Contain("running_gear = \"rubber_tyred\""));
            Assert.That(AssetDefinition.Parse(toml).Spec.RunningGear, Is.EqualTo(RunningGear.RubberTyred));
            a.Spec.RunningGear = RunningGear.Steel;
            Assert.That(a.ToToml(), Does.Not.Contain("running_gear"), "steel is left out");
        }

        [Test]
        public void AnUnknownRunningGearIsRefused()
        {
            ModException e = Assert.Throws<ModException>(() => AssetDefinition.Parse(Car + "running_gear = \"maglev\"\n"));
            Assert.That(e.Message, Does.Contain("running_gear").And.Contain("rubber_tyred"));
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Car + "running_gear = \"rubber\"\n"));
        }

        [Test]
        public void TheTransitTypeKnowsItsRunningGear()
        {
            Assert.That(Train("rubber_tyred").RubberTyred, Is.True);
            Assert.That(Train(null).RubberTyred, Is.False);
            Assert.That(TransitVehicleCatalog.Type("metro.4car").RubberTyred, Is.False, "the base game's metro has steel wheels");
            TransitVehicleType coupled = TransitVehicleCatalog.Coupled(Train("rubber_tyred"), 2, "test.mp2", "MP x2");
            Assert.That(coupled.RubberTyred, Is.True, "coupled units keep it");
        }

        [Test]
        public void ARubberTyredTrainRunsOnlyOnTrackEquippedForIt()
        {
            TransitVehicleType rubber = Train("rubber_tyred"), steel = Train(null);
            Assert.That(TrainRoutes.CanRun(rubber, Standard, Metro, Standard, false, true, false), Is.False, "plain metro track");
            Assert.That(TrainRoutes.CanRun(rubber, Standard, Metro, Standard, false, true, false, default, rubberTyredTrack: true), Is.True, "rubber-tyred track");
            Assert.That(TrainRoutes.CanRun(steel, Standard, Metro, Standard, false, true, false, default, rubberTyredTrack: true), Is.True, "steel wheels on rubber-tyred track");
            Assert.That(TrainRoutes.CanRun(steel, Standard, Metro, Standard, false, true, false), Is.True, "steel wheels on plain track");
            Assert.That(TrainRoutes.CanRun(rubber, Standard, 0, Standard, false, false, gaugeChanger: true, default, rubberTyredTrack: true), Is.False, "no pistes through a gauge changer");
        }

        [Test]
        public void TheGuideBarsCountAsAThirdRailButGaugeAndPowerSystemStillCount()
        {
            TransitVehicleType rubber = Train("rubber_tyred");
            Assert.That(TrainRoutes.CanRun(rubber, Standard, Metro, Standard, false, false, false, default, rubberTyredTrack: true), Is.True, "the guide bars carry the current");
            Assert.That(TrainRoutes.CanRun(rubber, Standard, Metro, RailRules.IberianGaugeMm, false, true, false, default, true), Is.False, "another gauge");
            Assert.That(TrainRoutes.CanRun(rubber, Standard, (byte)(RailKind.Heavy + 1), Standard, false, true, false, default, true), Is.False, "not metro track");
        }

        [Test]
        public void ThirdRailMetroComesInARubberTyredVersion()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            RailCrossSection plain = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules);
            RailCrossSection rubber = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules, rubberTyred: true);
            Assert.That(plain.RubberTyred, Is.False);
            Assert.That(rubber.RubberTyred, Is.True);
            Assert.That(rubber.Id, Is.EqualTo(plain.Id + "-rubber"));
            Assert.That(rubber.HasReturnRail, Is.False);
            Assert.That(RailPresets.Get(rubber.Id)?.RubberTyred, Is.True, "a preset, so a segment keeps it through its id");
            Assert.That(RailPresets.Get(rubber.Id).Clone().RubberTyred, Is.True);
            Assert.That(RailPresets.Ids, Does.Contain("core.rail.metro-double-third-rail-750v-dc-standard-rubber"));

            // Only third-rail metro in one gauge: elsewhere the flag is dropped.
            Assert.That(RailPresets.Compose(RailKind.Metro, 2, Electrification.Overhead, rules, rubberTyred: true).RubberTyred, Is.False);
            Assert.That(RailPresets.Compose(RailKind.Commuter, 2, Electrification.ThirdRail, rules, rubberTyred: true).RubberTyred, Is.False);
            Assert.That(RailPresets.Ids.Any(id => id.EndsWith("-rubber") && !id.StartsWith("core.rail.metro-")), Is.False);
            foreach (string id in RailPresets.Ids.Where(i => i.EndsWith("-rubber")))
            {
                Assert.That(System.Text.Encoding.UTF8.GetByteCount(id), Is.LessThanOrEqualTo(RailPresets.MaxIdBytes), id);
            }
        }

        [Test]
        public void TheRailToolsWordsAndRowsPickIt()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            var choice = new RailPresetChoice();
            Assert.That(choice.Apply(new[] { "metro", "double", "third", "rubber" }, rules), Is.Null);
            RailCrossSection rubber = choice.Section(rules);
            Assert.That(rubber.RubberTyred, Is.True);
            Assert.That(choice.Apply(new[] { "steel" }, rules), Is.Null);
            Assert.That(choice.Section(rules).RubberTyred, Is.False);

            RailCrossSection plain = choice.Section(rules);
            Assert.That(RailPicker.With(plain, rules, rubberTyred: true), Is.EqualTo(rubber.Id));
            Assert.That(RailPicker.With(rubber, rules, tracks: 4), Does.EndWith("-rubber"), "another axis keeps it");
            Assert.That(RailPicker.With(rubber, rules, electrification: Electrification.Overhead), Does.Not.EndWith("-rubber"), "overhead wire: plain track");
            RailCrossSection commuter = RailPresets.Compose(RailKind.Commuter, 2, Electrification.ThirdRail, rules);
            Assert.That(RailPicker.With(commuter, rules, rubberTyred: true), Is.Null, "not offered");
        }

        [Test]
        public void TheImportLaysRubberTiresYesAsRubberTyredThirdRail()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            var tags = new Dictionary<string, string> { ["railway"] = "subway", ["rubber_tires"] = "yes" };
            RailCrossSection paris = OsmRail.Section(tags, rules);
            Assert.That(paris.RubberTyred, Is.True);
            Assert.That(paris.Electrification, Is.EqualTo(Electrification.ThirdRail));
            Assert.That(RailPresets.Get(paris.Id), Is.Not.Null);
            Assert.That(OsmRail.Section(new Dictionary<string, string> { ["railway"] = "subway", ["electrified"] = "rail" }, rules).RubberTyred, Is.False);
            Assert.That(OsmRail.Section(new Dictionary<string, string> { ["railway"] = "rail", ["rubber_tires"] = "yes" }, rules).RubberTyred, Is.False, "metro only");
        }

        [Test]
        public void ThePistesLieOutsideTheRailsAndTheGuideBarsOutsideThem()
        {
            float railHeadOuter = Standard / 2000f + ThirdRailLayout.RailHeadHalfWidth;
            Assert.That(ThirdRailLayout.PisteInnerEdge, Is.GreaterThan(railHeadOuter));
            Assert.That(ThirdRailLayout.PisteOffset * 2f, Is.EqualTo(1.98f).Within(0.01f));
            Assert.That(ThirdRailLayout.GuideBarOffset - ThirdRailLayout.GuideBarWidth * 0.5f,
                Is.GreaterThan(ThirdRailLayout.PisteOffset + ThirdRailLayout.PisteWidth * 0.5f));
        }
    }
}
