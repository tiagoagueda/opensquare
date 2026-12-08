using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Reversible lanes and roads taken in turns (issue #926) through the command, the editor, the lane network's input, the save and a split.</summary>
    public class LaneControlEcsTests
    {
        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Lane Control Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 3, 1, 8)));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        void Road(float3 a, float3 b) =>
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _);

        Entity SegmentAt(float3 p) => RoadNetworkEditor.FindSegment(Em, p, 5f, out _);

        /// <summary>The first strip of the segment a lane for general traffic runs forward in.</summary>
        int ForwardLane(Entity segment)
        {
            var strips = LaneControlEditor.Strips(SegmentCrossSection.Read(Em, segment));
            for (int i = 0; i < strips.Count; i++)
            {
                if (strips[i].Type == LaneType.Driving && strips[i].Direction == LaneDirection.Forward) return i;
            }

            return -1;
        }

        [Test]
        public void ARoadWithNoControlsLeavesTheLaneNetworkAsItWas()
        {
            Road(new float3(-100, 0, 0), new float3(100, 0, 0));
            Assert.That(LaneControlEditor.Stamp(Em), Is.EqualTo(0UL), "no controls: the lane network's stamp is unchanged");
            Entity segment = SegmentAt(float3.zero);
            CrossSection section = SegmentCrossSection.Read(Em, segment);
            Assert.That(LaneControlEditor.WithAppliedDirections(Em, segment, section), Is.SameAs(section));
        }

        [Test]
        public void AReversibleLaneIsSetSavedAndKeptThroughASplit()
        {
            Road(new float3(-100, 0, 0), new float3(100, 0, 0));
            Entity segment = SegmentAt(float3.zero);
            int strip = ForwardLane(segment);
            Assert.That(strip, Is.GreaterThanOrEqualTo(0));

            var command = new SetLaneControlCommand(float3.zero, LaneControlKind.Reversible, strip, ReversibleGear.Barrier, 6 * 60, 10 * 60);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            Assert.That(command.Applied, Is.True, command.Refusal);
            Assert.That(LaneControlEditor.TryReversible(Em, segment, strip, out LaneControlEntry entry), Is.True);
            Assert.That(entry.Applied, Is.EqualTo(LaneDirection.Forward), "it starts running its drawn way");
            Assert.That(entry.Gear, Is.EqualTo(ReversibleGear.Barrier));
            Assert.That(LaneControlEditor.Stamp(Em), Is.Not.EqualTo(0UL));

            // Running the other way: the lane network is built with the lane turned round.
            entry.Applied = LaneDirection.Backward;
            LaneControlEditor.Write(Em, segment, new List<LaneControlEntry> { entry });
            CrossSection drawn = SegmentCrossSection.Read(Em, segment);
            CrossSection built = LaneControlEditor.WithAppliedDirections(Em, segment, drawn);
            Assert.That(built, Is.Not.SameAs(drawn));
            Assert.That(built.Lanes[strip].Direction, Is.EqualTo(LaneDirection.Backward));
            Assert.That(drawn.Lanes[strip].Direction, Is.EqualTo(LaneDirection.Forward), "the road as drawn is unchanged");

            // Saved and read back.
            var sections = new SaveSection[] { new RoadSaveSection(), new LaneControlSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            using (var other = new World("Lane Control Load World"))
            {
                var warnings = new List<string>();
                WorldSaver.Restore(other.EntityManager, chunks, sections, warnings);
                Assert.That(warnings, Is.Empty);
                List<Entity> loaded = LaneControlEditor.Segments(other.EntityManager);
                Assert.That(loaded, Has.Count.EqualTo(1));
                Assert.That(LaneControlEditor.TryReversible(other.EntityManager, loaded[0], strip, out LaneControlEntry back), Is.True);
                Assert.That(back.Applied, Is.EqualTo(LaneDirection.Backward), "keeps the way it runs now");
                Assert.That(back.Window, Is.EqualTo(new LaneWindow(6 * 60, 10 * 60)));
                Assert.That(back.Gear, Is.EqualTo(ReversibleGear.Barrier));
            }

            // A road across it splits it: both pieces keep the lane.
            Road(new float3(0, 0, -50), new float3(0, 0, 50));
            Entity west = SegmentAt(new float3(-50, 0, 0)), east = SegmentAt(new float3(50, 0, 0));
            Assert.That(west, Is.Not.EqualTo(east));
            Assert.That(LaneControlEditor.TryReversible(Em, west, strip, out _), Is.True);
            Assert.That(LaneControlEditor.TryReversible(Em, east, strip, out _), Is.True);

            // Taken away again, on both pieces at once.
            var clear = new SetLaneControlCommand(new float3(-50, 0, 0), LaneControlKind.None, -1, also: new[] { new float3(50, 0, 0) });
            clear.Apply(Em, 0);
            Assert.That(clear.Applied, Is.True);
            Assert.That(LaneControlEditor.Segments(Em), Is.Empty);
            Assert.That(LaneControlEditor.Stamp(Em), Is.EqualTo(0UL));
        }

        [Test]
        public void ARoadIsTakenInTurnsAndBadRequestsAreRefused()
        {
            Road(new float3(-100, 0, 0), new float3(100, 0, 0));
            Entity segment = SegmentAt(float3.zero);
            var turns = new SetLaneControlCommand(float3.zero, LaneControlKind.Alternating, -1);
            turns.Apply(Em, 0);
            Assert.That(turns.Applied, Is.True, turns.Refusal);
            Assert.That(LaneControlEditor.IsAlternating(Em, segment), Is.True);

            // A sidewalk cannot be reversible.
            var strips = LaneControlEditor.Strips(SegmentCrossSection.Read(Em, segment));
            int notALane = strips.FindIndex(st => !LaneControlRules.CanReverse(st.Type, st.Direction));
            Assert.That(notALane, Is.GreaterThanOrEqualTo(0));
            var sidewalk = new SetLaneControlCommand(float3.zero, LaneControlKind.Reversible, notALane, ReversibleGear.Signals, 6 * 60, 10 * 60);
            sidewalk.Apply(Em, 0);
            Assert.That(sidewalk.Applied, Is.False);
            Assert.That(sidewalk.Refusal, Is.Not.Null);
            Assert.That(LaneControlEditor.IsAlternating(Em, segment), Is.True, "a refused change leaves the road as it was");

            // No road there.
            var nowhere = new SetLaneControlCommand(new float3(1500, 0, 1500), LaneControlKind.Alternating, -1);
            nowhere.Apply(Em, 0);
            Assert.That(nowhere.Applied, Is.False);

            // Malformed: refused before it runs.
            Assert.That(new SetLaneControlCommand(float3.zero, LaneControlKind.Reversible, 1, ReversibleGear.Signals, 360, 360).Validate(), Is.Not.Null);
            Assert.That(new SetLaneControlCommand(float3.zero, (LaneControlKind)9, 1).Validate(), Is.Not.Null);
            Assert.That(new SetLaneControlCommand(new float3(float.NaN, 0, 0), LaneControlKind.Alternating, -1).Validate(), Is.Not.Null);
        }
    }
}
