using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Street lamps lit, dark or automatic on built roads (issue #1146): a new road takes its kind's
    /// default, an automatic road is dark across open country and lit where three roads meet, the
    /// player sets a piece's lamps and undoes it, the choice is saved (core.junctions version 12), and a
    /// city from before takes the new defaults in one go.
    /// </summary>
    public class StreetLampChoiceTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("street lamp choices");
            LampRules.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            LampRules.Current = null;
        }

        Entity Build(string preset, float3 a, float3 b)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), RoadPresets.Get(preset), TerraformContext.ScenarioEditor, out _);
            return RoadNetworkEditor.FindSegment(Em, (a + b) * 0.5f, RoadSpec.SnapRadius, out _);
        }

        CrossSection At(float3 p) => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, p, RoadSpec.SnapRadius, out _));

        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection() };

        [Test]
        public void ANewRuralRoadIsAutomaticAndDarkAcrossOpenCountry()
        {
            var middle = new float3(300f, 0f, -200f);
            Entity road = Build(RoadPresets.RuralRoad, new float3(0f, 0f, -200f), new float3(600f, 0f, -200f));
            Assert.That(At(middle).Lamps, Is.EqualTo(LampChoice.Auto), "its kind's default");
            Assert.That(At(middle).LampsAuto, Is.True);
            Assert.That(StreetLighting.LitSpans(Em, road), Is.Empty, "no town, no junction: no lamps");
            Assert.That(StreetLighting.LitShare(Em, road), Is.EqualTo(0f));
            StreetLightMap map = StreetLighting.Map(Em);
            Assert.That(map, Is.Not.Null, "a dark road makes the night dark");
            Assert.That(map.Darkness(middle.x, middle.z), Is.EqualTo(1f));

            Entity street = Build(RoadPresets.LocalStreet, new float3(0f, 0f, -900f), new float3(300f, 0f, -900f));
            Assert.That(At(new float3(150f, 0f, -900f)).Lamps, Is.EqualTo(LampChoice.Lit), "a street in town: lit the whole way");
            Assert.That(StreetLighting.LitSpans(Em, street), Is.Null, "lit as built");
        }

        [Test]
        public void AnAutomaticRoadIsLitWhereThreeRoadsMeet()
        {
            Entity west = Build(RoadPresets.RuralRoad, new float3(0f, 0f, -600f), new float3(300f, 0f, -600f));
            Assert.That(StreetLighting.LitSpans(Em, west), Is.Empty, "a road alone");
            Build(RoadPresets.RuralRoad, new float3(300f, 0f, -600f), new float3(600f, 0f, -600f));
            Build(RoadPresets.RuralRoad, new float3(300f, 0f, -600f), new float3(300f, 0f, -300f));
            west = RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, -600f), RoadSpec.SnapRadius, out _);
            RoadSegment road = Em.GetComponentData<RoadSegment>(west);
            bool junctionAtEnd = math.distance(road.Curve.Position(1f).xz, new float2(300f, -600f)) < 1f;
            IReadOnlyList<LampCoverage.LitSpan> spans = StreetLighting.LitSpans(Em, west);
            Assert.That(spans, Is.Not.Empty, "lit near the junction");
            Assert.That(LampCoverage.Covers(spans, junctionAtEnd ? 0.95f : 0.05f), Is.True, "lit beside the junction");
            Assert.That(LampCoverage.Covers(spans, junctionAtEnd ? 0.1f : 0.9f), Is.False, "dark away from it");
        }

        [Test]
        public void APiecesLampsAreSetAndUndone()
        {
            var middle = new float3(150f, 0f, -1300f);
            Build(RoadPresets.LocalStreet, new float3(0f, 0f, -1300f), new float3(300f, 0f, -1300f));
            var auto = new SetLampChoiceCommand(new[] { middle }, LampChoice.Auto, TerraformContext.ScenarioEditor);
            Assert.That(auto.Validate(), Is.Null);
            auto.Apply(Em, 0);
            Assert.That(auto.Reason, Is.Null);
            Assert.That(auto.Changed, Is.EqualTo(1));
            Assert.That(At(middle).Lamps, Is.EqualTo(LampChoice.Auto));

            var again = new SetLampChoiceCommand(new[] { middle }, LampChoice.Auto, TerraformContext.ScenarioEditor);
            again.Apply(Em, 0);
            Assert.That(again.Changed, Is.EqualTo(0));
            Assert.That(again.Reason, Is.Not.Null, "it has that already");

            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(auto, 0, 0, 0.0);
            Assert.That(entry, Is.Not.Null, "a lamp change is undone like any edit of a piece");
            var undo = (UndoNetworkEditCommand)entry.Inverse;
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(At(middle).Lamps, Is.EqualTo(LampChoice.Lit), "undone: lit the whole way again");

            var nowhere = new SetLampChoiceCommand(new[] { new float3(2000f, 0f, 2000f) }, LampChoice.Dark, TerraformContext.ScenarioEditor);
            nowhere.Apply(Em, 0);
            Assert.That(nowhere.Reason, Is.Not.Null, "no road there");
        }

        [Test]
        public void AHostileChoiceIsRefused()
        {
            var bad = new SetLampChoiceCommand(new[] { float3.zero }, (LampChoice)77, TerraformContext.ScenarioEditor);
            Assert.That(bad.Validate(), Is.Not.Null);
            Build(RoadPresets.LocalStreet, new float3(-150f, 0f, 0f), new float3(150f, 0f, 0f));
            bad.Apply(Em, 0);
            Assert.That(At(float3.zero).Lamps, Is.EqualTo(LampChoice.Lit), "nothing changes");
        }

        [Test]
        public void AutomaticLampsAreSavedAndAnOlderCityTakesTheNewDefaults()
        {
            var middle = new float3(300f, 0f, -1700f);
            Entity road = Build(RoadPresets.RuralRoad, new float3(0f, 0f, -1700f), new float3(600f, 0f, -1700f));
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(chunks.Find(c => c.Id == "core.junctions").Version, Is.EqualTo(13));
            WorldSaver.Restore(Em, chunks, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(middle).Lamps, Is.EqualTo(LampChoice.Auto), "saved");

            // A city from before automatic lamps: the rural road lit the whole way.
            road = RoadNetworkEditor.FindSegment(Em, middle, RoadSpec.SnapRadius, out _);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, At(middle).WithLamps(LampChoice.Lit), TerraformContext.ScenarioEditor, out _), Is.True);
            Build(RoadPresets.LocalStreet, new float3(0f, 0f, -2100f), new float3(300f, 0f, -2100f));
            Assert.That(ApplyLampDefaultsCommand.Differing(Em), Is.EqualTo(1), "only the rural road differs from its kind's default");

            uint before = RoadNetworkEditor.GetVersion(Em);
            var defaults = new ApplyLampDefaultsCommand(TerraformContext.ScenarioEditor);
            defaults.Apply(Em, 0);
            Assert.That(defaults.Changed, Is.EqualTo(1));
            Assert.That(At(middle).Lamps, Is.EqualTo(LampChoice.Auto));
            Assert.That(At(new float3(150f, 0f, -2100f)).Lamps, Is.EqualTo(LampChoice.Lit), "a street keeps its lamps");
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.Not.EqualTo(before), "the views and the street lighting follow");

            var twice = new ApplyLampDefaultsCommand(TerraformContext.ScenarioEditor);
            twice.Apply(Em, 0);
            Assert.That(twice.Changed, Is.EqualTo(0));
            Assert.That(twice.Reason, Is.Not.Null);
        }

        [Test]
        public void ARulesetThatLightsItsRuralRoadsGivesNewOnesLamps()
        {
            LampRules.Current = LampRules.From(c => c == RoadClass.Rural ? LampChoice.Lit : (LampChoice?)null);
            Assert.That(RoadPresets.Get(RoadPresets.RuralRoad).Lamps, Is.EqualTo(LampChoice.Lit));
            Assert.That(RoadPresets.Get(RoadPresets.Motorway).Lamps, Is.EqualTo(LampChoice.Auto), "a kind the ruleset does not name keeps the default");
            Assert.That(RoadPresets.Get(RoadPresets.LocalStreet).Lamps, Is.EqualTo(LampChoice.Lit));
            Assert.That(RoadPresets.Get(RoadPresets.RuralRoad).WithLamps(LampChoice.Dark).Unlit, Is.True);
        }
    }
}
