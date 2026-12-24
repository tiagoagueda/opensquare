using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Editing network pieces from their cards (issue #435): a drawn line
    /// changed to another type or voltage where it lies, a railway electrified
    /// or its power taken off, noise walls and lines under a road, on a piece
    /// or its whole run, each through its command, and each undone; a road's
    /// street lamps turned off and on, saved, paid for and felt in the dark.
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
            Assert.That(TrackElectrification.Options(electric, RailRules.Current), Has.Member(Electrification.None).And.No.Member(Electrification.Overhead));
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

        /// <summary>
        /// The undo the game keeps for a command that applied (built at tick 0), applied at tick 1,
        /// with the proof every machine notes as the edit applies (issue #1070).
        /// </summary>
        UndoNetworkEditCommand Undo(ISimCommand command)
        {
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, 0, 0, 0.0);
            Assert.That(entry, Is.Not.Null, "an edit is undone");
            var undo = (UndoNetworkEditCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Reason, Is.Null);
            return undo;
        }

        Entity PointAt(Entity line, bool b) => b ? Em.GetComponentData<UtilityLine>(line).B : Em.GetComponentData<UtilityLine>(line).A;

        [Test]
        public void ARunOfCableTakesAnotherVoltageAndComesBack()
        {
            // Two low-voltage cables end to end, then two more branching where the second ends: the run is the first two.
            Entity first = Line("power.lv_cable", new float3(0f, 0f, 0f), new float3(100f, 0f, 0f));
            Entity second = Line("power.lv_cable", new float3(100f, 0f, 0f), new float3(200f, 0f, 0f));
            Entity branch = Line("power.lv_cable", new float3(200f, 0f, 0f), new float3(300f, 0f, 0f));
            Line("power.lv_cable", new float3(200f, 0f, 0f), new float3(200f, 0f, 100f));
            List<Entity> run = UtilityLineChange.RunOf(Em, first);
            Assert.That(run, Is.EqualTo(new[] { first, second }));
            Assert.That(UtilityLineChange.VoltageOptions(Em, first).ConvertAll(t => t.Rating), Has.Member((ushort)150).And.No.Member((ushort)4));
            Entity shared = PointAt(branch, false);
            Assert.That(PointAt(second, true), Is.EqualTo(shared), "the cables meet at one joint");

            var change = new ChangeUtilityLinesCommand(new[] { UtilityLineChange.Middle(Em, first), UtilityLineChange.Middle(Em, second) }, "power.mv_cable", editor: true);
            change.Apply(Em, 0);
            Assert.That(change.Reason, Is.Null);
            Assert.That(change.Changed, Is.EqualTo(2));
            Assert.That(TypeOf(first), Is.EqualTo("power.mv_cable"));
            Assert.That(TypeOf(second), Is.EqualTo("power.mv_cable"));
            Assert.That(PointAt(first, true), Is.EqualTo(PointAt(second, false)), "the run keeps the joint between its own cables");
            Assert.That(Em.GetComponentData<UtilityPoint>(PointAt(first, true)).Rating, Is.EqualTo((ushort)150));
            Assert.That(PointAt(second, true), Is.Not.EqualTo(shared), "it comes loose from the cables left at 400 V");
            Assert.That(Em.GetComponentData<UtilityPoint>(shared).Rating, Is.EqualTo((ushort)4));

            Undo(change);
            Assert.That(TypeOf(first), Is.EqualTo("power.lv_cable"));
            Assert.That(TypeOf(second), Is.EqualTo("power.lv_cable"));
            Assert.That(PointAt(second, true), Is.EqualTo(shared), "undone, it joins them again");
            Assert.That(Em.GetComponentData<UtilityPoint>(PointAt(first, true)).Rating, Is.EqualTo((ushort)4));
        }

        [Test]
        public void ATypeChangeIsUndone()
        {
            Entity main = Line("water.pipe_150", new float3(0f, 0f, 500f), new float3(200f, 0f, 500f));
            var change = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, 500f), "water.pipe_300", editor: true);
            change.Apply(Em, 0);
            Assert.That(change.Changed, Is.True);
            UndoNetworkEditCommand undo = Undo(change);
            Assert.That(undo.Undone, Is.EqualTo(1));
            Assert.That(TypeOf(main), Is.EqualTo("water.pipe_150"));
        }

        [Test]
        public void AWholeRunOfRailwayIsElectrifiedAndTheUndoTakesThePowerOff()
        {
            CrossSection diesel = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.None, RailRules.Current), GameSetup.Current.TrafficSides);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 1000f), new float3(400f, 0f, 1000f)), diesel, TerraformContext.ScenarioEditor, out _);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(400f, 0f, 1000f), new float3(800f, 0f, 1000f)), diesel, TerraformContext.ScenarioEditor, out _);
            Entity west = RoadNetworkEditor.FindSegment(Em, new float3(200f, 0f, 1000f), RoadSpec.SnapRadius, out _);
            Entity east = RoadNetworkEditor.FindSegment(Em, new float3(600f, 0f, 1000f), RoadSpec.SnapRadius, out _);
            Assert.That(SegmentRuns.RunOf(Em, west), Is.EquivalentTo(new[] { west, east }), "the railway's run is both stretches");

            var electrify = new SetTrackElectrificationCommand(new float3(200f, 0f, 1000f), Electrification.Overhead, TerraformContext.ScenarioEditor,
                new[] { new float3(600f, 0f, 1000f) });
            electrify.Apply(Em, 0);
            Assert.That(electrify.Reason, Is.Null);
            Assert.That(electrify.Edits.Count, Is.EqualTo(2));
            foreach (float x in new[] { 200f, 600f })
            {
                Entity s = RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, 1000f), RoadSpec.SnapRadius, out _);
                Assert.That(SegmentCrossSection.Read(Em, s).Overhead, Is.EqualTo(OverheadWires.RailCatenary));
            }

            UndoNetworkEditCommand undo = Undo(electrify);
            Assert.That(undo.Undone, Is.EqualTo(2));
            foreach (float x in new[] { 200f, 600f })
            {
                Entity s = RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, 1000f), RoadSpec.SnapRadius, out _);
                Assert.That(SegmentCrossSection.Read(Em, s).Overhead, Is.EqualTo(OverheadWires.None));
            }
        }

        [Test]
        public void NoiseWallsAndADuctAreAddedToAStreetAndUndone()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 1500f), new float3(300f, 0f, 1500f)), RoadPresets.Get(RoadPresets.LocalStreet),
                TerraformContext.ScenarioEditor, out _);
            var at = new float3(150f, 0f, 1500f);
            CrossSection Now() => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _));
            bool hadFibre = RoadSupplements.Has(Now(), RoadSupplement.Fibre);

            var walls = new SetPieceFeatureCommand(new[] { at }, RoadSupplement.NoiseWalls, true, TerraformContext.ScenarioEditor);
            walls.Apply(Em, 0);
            Assert.That(walls.Reason, Is.Null);
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.NoiseWalls), Is.True);

            var again = new SetPieceFeatureCommand(new[] { at }, RoadSupplement.NoiseWalls, true, TerraformContext.ScenarioEditor);
            again.Apply(Em, 0);
            Assert.That(again.Changed, Is.EqualTo(0));
            Assert.That(again.Reason, Is.Not.Null, "it has them already");

            var duct = new SetPieceFeatureCommand(new[] { at }, RoadSupplement.Fibre, !hadFibre, TerraformContext.ScenarioEditor);
            duct.Apply(Em, 0);
            Assert.That(duct.Reason, Is.Null);
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.Fibre), Is.EqualTo(!hadFibre));

            Undo(duct);
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.Fibre), Is.EqualTo(hadFibre));
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.NoiseWalls), Is.True, "the walls are another edit");
            Undo(walls);
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.NoiseWalls), Is.False);
        }

        [Test]
        public void AnEditChangedAgainSinceIsNotUndone()
        {
            Entity main = Line("water.pipe_150", new float3(0f, 0f, 2000f), new float3(200f, 0f, 2000f));
            var bigger = new ChangeUtilityLinesCommand(new[] { new float3(100f, 0f, 2000f) }, "water.pipe_300", editor: true);
            bigger.Apply(Em, 0);
            UndoNetworkEditCommand undo = (UndoNetworkEditCommand)BuildUndo.EntryOf(bigger, 0, 0, 0.0).Inverse;
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            new ChangeUtilityLinesCommand(new[] { new float3(100f, 0f, 2000f) }, "water.pipe_150", editor: true).Apply(Em, 0);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(0));
            Assert.That(undo.Reason, Is.Not.Null);
            Assert.That(TypeOf(main), Is.EqualTo("water.pipe_150"));

            var single = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, 2000f), "water.pipe_300", editor: true);
            single.Apply(Em, 0);
            var late = (UndoNetworkEditCommand)BuildUndo.EntryOf(single, 0, 0, 0.0).Inverse;
            late.Apply(Em, UndoBuildCommand.MaxTicks + 1);
            Assert.That(late.Undone, Is.EqualTo(0), "too late");
            Assert.That(TypeOf(main), Is.EqualTo("water.pipe_300"));
        }

        Entity Street(float z)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), RoadPresets.Get(RoadPresets.LocalStreet),
                TerraformContext.ScenarioEditor, out _);
            return RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        [Test]
        public void ANewRoadIsLitAndItsLampsAreTurnedOffAndBack()
        {
            var at = new float3(150f, 0f, -500f);
            Street(at.z);
            CrossSection Now() => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _));
            Assert.That(Now().Lit, Is.True, "new roads are lit");
            Assert.That(RoadSupplements.Has(Now(), RoadSupplement.StreetLights), Is.True);
            Assert.That(StreetLighting.Map(Em), Is.Null, "nothing is dark while every road is lit");

            var off = new SetPieceFeatureCommand(new[] { at }, RoadSupplement.StreetLights, false, TerraformContext.ScenarioEditor);
            off.Apply(Em, 0);
            Assert.That(off.Reason, Is.Null);
            Assert.That(off.Changed, Is.EqualTo(1));
            Assert.That(Now().Unlit, Is.True);
            Assert.That(Now().Lit, Is.False);
            StreetLightMap dark = StreetLighting.Map(Em);
            Assert.That(dark, Is.Not.Null);
            Assert.That(dark.Darkness(at.x, at.z), Is.EqualTo(1f));
            Assert.That(StreetLighting.Darkness(Em)(at.x, at.z), Is.EqualTo(1f), "crime reads the same darkness");

            Undo(off);
            Assert.That(Now().Lit, Is.True, "undone: lit again");
            Assert.That(StreetLighting.Map(Em), Is.Null);
        }

        [Test]
        public void TheLampsOfAWholeRunAreTurnedOffAtOnce()
        {
            Street(-900f);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(300f, 0f, -900f), new float3(600f, 0f, -900f)), RoadPresets.Get(RoadPresets.LocalStreet),
                TerraformContext.ScenarioEditor, out _);
            Entity first = RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, -900f), RoadSpec.SnapRadius, out _);
            List<Entity> run = SegmentRuns.RunOf(Em, first);
            Assert.That(run.Count, Is.EqualTo(2));

            var middles = new List<float3>();
            foreach (Entity piece in run) middles.Add(Em.GetComponentData<RoadSegment>(piece).Curve.Position(0.5f));
            var off = new SetPieceFeatureCommand(middles.ToArray(), RoadSupplement.StreetLights, false, TerraformContext.ScenarioEditor);
            off.Apply(Em, 0);
            Assert.That(off.Changed, Is.EqualTo(2));
            foreach (float x in new[] { 150f, 450f })
            {
                Entity s = RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, -900f), RoadSpec.SnapRadius, out _);
                Assert.That(SegmentCrossSection.Read(Em, s).Lit, Is.False);
            }
        }

        [Test]
        public void ALitRoadCostsItsLampsEveryYear()
        {
            Entity segment = Street(-1300f);
            CrossSection lit = SegmentCrossSection.Read(Em, segment);
            float metres = Em.GetComponentData<RoadSegment>(segment).Length;
            long lamps = RoadCosts.UpkeepPerYear(lit, metres)[RoadCostItem.Lighting];
            // Lamps over the street's own low-voltage cable are a load on the grid: the upkeep counts only their care.
            bool onGrid = RoadSupplements.Has(lit, RoadSupplement.LowVoltage);
            Assert.That(lamps, Is.EqualTo(RoadCostRules.Current.LightingPerYearCents(metres, onGrid)));
            Assert.That(RoadCostRules.Current.LightingPerYearCents(metres, onGrid: true), Is.LessThan(RoadCostRules.Current.LightingPerYearCents(metres)));
            Assert.That(lamps, Is.GreaterThan(0));
            CrossSection unlit = lit.WithStreetLights(false);
            Assert.That(RoadCosts.UpkeepPerYear(unlit, metres)[RoadCostItem.Lighting], Is.EqualTo(0));
            Assert.That(RoadCosts.UpkeepPerYear(lit, metres).Total - RoadCosts.UpkeepPerYear(unlit, metres).Total, Is.EqualTo(lamps));
            Assert.That(RoadCosts.Upgrade(lit, unlit, metres).Total, Is.EqualTo(0), "turning lamps off or on is not road work to pay for");
        }

        [Test]
        public void LampsTurnedOffAreSavedAndOlderSavesLoadLit()
        {
            Entity segment = Street(-1700f);
            CrossSection off = SegmentCrossSection.Read(Em, segment).WithStreetLights(false);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, off, TerraformContext.ScenarioEditor, out _), Is.True);

            var sections = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, warnings);
            SaveChunk junctions = chunks.Find(c => c.Id == "core.junctions");
            Assert.That(junctions.Version, Is.EqualTo(16));

            WorldSaver.Restore(Em, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            CrossSection Loaded() => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, -1700f), RoadSpec.SnapRadius, out _));
            Assert.That(Loaded().Unlit, Is.True, "saved");

            // The same save written before version 8: the road's last five bytes, its lamps, (version 9) its one kerb layout and
            // (version 11) its centre line and return rail and (version 13) its link flag, were not there.
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in chunks)
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                var data = new byte[c.Data.Length - 9]; // and (version 15, #1177) the conductor rail's side and contact, and (version 16, #935) the motorcycle bays
                System.Array.Copy(c.Data, data, data.Length);
                older.Add(new SaveChunk(c.Id, 7, data));
            }

            WorldSaver.Restore(Em, older, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(Loaded().Unlit, Is.False, "an older save has every road lit");
        }
    }
}
