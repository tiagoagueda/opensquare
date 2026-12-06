using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Editing network pieces from their cards (issue #435): a drawn line
    /// changed to another type where it lies, a railway electrified or its
    /// power taken off, each through its command.
    /// </summary>
    public class NetworkPieceEditTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("network piece edits");
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        Entity Line(string type, float3 a, float3 b)
        {
            var build = new BuildUtilityLineCommand(type, a, b, editor: true);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.Not.EqualTo(Entity.Null), build.Reason);
            return build.Built;
        }

        string TypeOf(Entity line) => Em.GetComponentData<UtilityLine>(line).Type.ToString();

        [Test]
        public void AWaterMainBecomesABiggerOneWhereItLies()
        {
            var a = new float3(0f, 0f, 0f);
            var b = new float3(200f, 0f, 0f);
            Entity main = Line("water.pipe_150", a, b);
            Assert.That(UtilityLineChange.Options(Em, main).ConvertAll(t => t.Id), Does.Contain("water.pipe_300").And.Not.Contain("water.pipe_150"));

            var change = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, 0f), "water.pipe_300", editor: true);
            change.Apply(Em, 0);
            Assert.That(change.Reason, Is.Null);
            Assert.That(change.Changed, Is.True);
            Assert.That(TypeOf(main), Is.EqualTo("water.pipe_300"));
            Assert.That(UtilityLineChange.Ends(Em, main, out float3 from, out float3 to), Is.True);
            Assert.That(math.distance(from, a) + math.distance(to, b), Is.LessThan(0.01f), "the line keeps its ends");
        }

        [Test]
        public void ALineDoesNotBecomeAnotherUtilityOrAnotherVoltage()
        {
            Entity main = Line("water.pipe_150", new float3(0f, 0f, 300f), new float3(200f, 0f, 300f));
            var power = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, 300f), "power.mv_overhead", editor: true);
            power.Apply(Em, 0);
            Assert.That(power.Changed, Is.False);
            Assert.That(power.Reason, Is.Not.Null);
            Assert.That(TypeOf(main), Is.EqualTo("water.pipe_150"));

            var nothing = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, 900f), "water.pipe_300", editor: true);
            nothing.Apply(Em, 0);
            Assert.That(nothing.Changed, Is.False);
            Assert.That(nothing.Reason, Is.Not.Null, "no line there");

            Assert.That(LineTypeChanges.May(UtilityCatalog.Line("power.vhv_150_overhead"), UtilityCatalog.Line("power.vhv_220_overhead")), Is.False, "another voltage needs transformers");
            Assert.That(LineTypeChanges.May(UtilityCatalog.Line("power.vhv_150_overhead"), UtilityCatalog.Line("power.vhv_150_cable")), Is.False, "overhead stays overhead");
        }

        [Test]
        public void ARailwayTakesThePowersItsKindIsOffered()
        {
            CrossSection electric = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current), GameSetup.Current.TrafficSides);
            Assert.That(TrackElectrification.Options(electric, RailRules.Current), Does.Contain(Electrification.None).And.Not.Contain(Electrification.Overhead));
            Assert.That(TrackElectrification.Options(RoadPresets.Get(RoadPresets.LocalStreet), RailRules.Current), Is.Empty, "a road has no power to change");

            electric.NoiseWalls = NoiseWallSides.Left;
            CrossSection diesel = TrackElectrification.Section(electric, Electrification.None, RailRules.Current, GameSetup.Current.TrafficSides);
            Assert.That(diesel, Is.Not.Null);
            Assert.That(diesel.Overhead, Is.EqualTo(OverheadWires.None));
            Assert.That(RailSections.RailOf(diesel).Electrification, Is.EqualTo(Electrification.None));
            Assert.That(RailSections.RailOf(diesel).Kind, Is.EqualTo(RailKind.Commuter));
            Assert.That(diesel.NoiseWalls, Is.EqualTo(NoiseWallSides.Left), "what the player gave it stays");
            Assert.That(TrackElectrification.Section(electric, Electrification.Overhead, RailRules.Current, GameSetup.Current.TrafficSides), Is.Null, "it has that already");
        }

        [Test]
        public void TheCommandElectrifiesTheStretchOfRailway()
        {
            CrossSection diesel = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.None, RailRules.Current), GameSetup.Current.TrafficSides);
            Assert.That(diesel, Is.Not.Null);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f)), diesel, TerraformContext.ScenarioEditor, out _),
                Is.GreaterThan(0));

            var electrify = new SetTrackElectrificationCommand(new float3(200f, 0f, 0f), Electrification.Overhead, TerraformContext.ScenarioEditor);
            electrify.Apply(Em, 0);
            Assert.That(electrify.Reason, Is.Null);
            Assert.That(electrify.Applied, Is.True);
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(200f, 0f, 0f), RoadSpec.SnapRadius, out _);
            CrossSection now = SegmentCrossSection.Read(Em, segment);
            Assert.That(now.Overhead, Is.EqualTo(OverheadWires.RailCatenary));

            var again = new SetTrackElectrificationCommand(new float3(200f, 0f, 0f), Electrification.Overhead, TerraformContext.ScenarioEditor);
            again.Apply(Em, 0);
            Assert.That(again.Applied, Is.False);
            Assert.That(again.Reason, Is.Not.Null, "it has overhead wires already");
        }
    }
}
