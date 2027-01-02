using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Sorting yards in a city (#1364): tracks make one, edits of the track keep it, its switch is a command with an undo, and the yards of old saves are off.</summary>
    public class SortingYardCityTests
    {
        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("sorting yards");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        // One line of track, 0 to 600 m: an arrival track to 200, ordinary track to 300, a departure track from there.
        void Line(float z = 0f)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            RoadNetworkEditor.NodeAt(Em, new float3(200f, 0f, z), 1f);
            RoadNetworkEditor.NodeAt(Em, new float3(300f, 0f, z), 1f);
        }

        Entity Segment(float x, float z = 0f) => RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, z), RoadSpec.SnapRadius, out _);

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        void Role(FreightTrackRole role, float x, float z = 0f) => Assert.That(Do(new SetTrackRoleCommand(new[] { new float3(x, 0f, z) }, role)).Reason, Is.Null);

        Entity Yard()
        {
            Line();
            Role(FreightTrackRole.Arrival, 100f);
            Assert.That(FreightQueries.All<FreightTerminal>(Em), Is.Empty, "arrival tracks alone sort nothing");
            Role(FreightTrackRole.Departure, 450f);
            return Only();
        }

        Entity Only()
        {
            List<Entity> all = FreightQueries.All<FreightTerminal>(Em);
            Assert.That(all.Count, Is.EqualTo(1));
            return all[0];
        }

        FreightTerminal T(Entity e) => Em.GetComponentData<FreightTerminal>(e);

        [Test]
        public void TracksOfASortingYardAreATerminalThatSorts()
        {
            Entity yard = Yard();
            Assert.That((T(yard).Yard, T(yard).Sorts, T(yard).GateX), Is.EqualTo(((byte)1, (byte)1, 100)));
            Assert.That(FreightQueries.TryModel(Em, yard, out TerminalModel model), Is.True);
            Assert.That(model.IsYard && model.CanSort, Is.True);
            Assert.That(model.Tracks.Count, Is.EqualTo(2));
            Assert.That(model.HasStop, Is.False, "no train of goods calls there");
            var posts = new List<PublicPost>();
            FreightTerminalStaff.AddPosts(Em, posts);
            Assert.That(posts.Count, Is.EqualTo(1), "it has staff");
            Assert.That(FreightQueries.YardUnder(Em, new float3(450f, 0f, 1f), 3f), Is.EqualTo(yard), "a click on its track finds it");
            Assert.That(FreightQueries.YardUnder(Em, new float3(250f, 0f, 1f), 3f), Is.EqualTo(Entity.Null), "not on the points");
        }

        [Test]
        public void AYardLastsAsLongAsOneOfItsTracks()
        {
            Entity yard = Yard();
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            FreightEditor.FollowYards(Em);
            Assert.That(Only(), Is.EqualTo(yard), "its track was cut");
            Assert.That(FreightQueries.TryModel(Em, yard, out TerminalModel cut), Is.True);
            Assert.That(cut.Figures(null, 20f, 20f).WagonsSortedPerDay, Is.EqualTo(100), "still two tracks");

            Role(FreightTrackRole.None, 30f);
            Role(FreightTrackRole.None, 130f);
            // The departure track is 170 m off: no track of this yard, and it sorts nothing alone.
            Assert.That(FreightQueries.All<FreightTerminal>(Em), Is.Empty);
            Role(FreightTrackRole.Arrival, 130f);
            Assert.That(T(Only()).Number, Is.EqualTo(2), "a new one");
        }

        [Test]
        public void TheSwitchIsACommandWithAnUndo()
        {
            Entity yard = Yard();
            int number = T(yard).Number;
            SetWagonSortingCommand off = Do(new SetWagonSortingCommand(number, false));
            Assert.That((off.Reason, off.UndoPoints.Length, T(yard).Sorts), Is.EqualTo(((string)null, 1, (byte)0)));
            Assert.That(FreightTerminalStaff.Collect(Em, null)[0].Jobs, Is.Zero, "nobody works at a yard that is off");
            Assert.That(Do(new SetWagonSortingCommand(number, false)).UndoPoints, Is.Empty, "nothing to change");

            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(off, GameCalendar.DefaultStartMs, 1, 0.0);
            Assert.That(entry?.Kind, Is.EqualTo(UndoKind.WagonSorting));
            var undo = (UndoBuildCommand)entry.Inverse;
            undo.Apply(Em, 1);
            Assert.That((undo.Undone, T(yard).Sorts), Is.EqualTo((1, (byte)1)));
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied)); // #2006
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Gone), "once only: no later press tries it again");
            Assert.That(Do(new SetWagonSortingCommand(99, true)).Reason, Is.Not.Null, "no such terminal");
        }

        [Test]
        public void AGoodsTerminalIsOffAndSortsOnlyWithTheTracksForIt()
        {
            Line();
            Assert.That(Do(new DrawLoadingPlaceCommand(new float3(450f, 0f, 0f), 50f, 200f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None)).Reason, Is.Null);
            Entity terminal = Only();
            Assert.That((T(terminal).Yard, T(terminal).Sorts), Is.EqualTo(((byte)0, (byte)0)));
            SetWagonSortingCommand on = Do(new SetWagonSortingCommand(T(terminal).Number, true));
            Assert.That((on.Reason, on.UndoPoints.Length, T(terminal).Sorts), Is.EqualTo((TerminalModel.NoSorting, 0, (byte)0)));
        }

        [Test]
        public void ALoadingPlaceInAYardJoinsIt()
        {
            Entity yard = Yard();
            RoadNetworkEditor.NodeAt(Em, new float3(400f, 0f, 0f), 1f);
            FreightEditor.PutRole(Em, Segment(500f), FreightTrackRole.None);
            FreightEditor.FollowYards(Em);
            Assert.That(Do(new DrawLoadingPlaceCommand(new float3(500f, 0f, 0f), 20f, 180f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None)).Reason, Is.Null);
            Assert.That(Only(), Is.EqualTo(yard));
            Assert.That(FreightQueries.TryModel(Em, yard, out TerminalModel model) && !model.IsYard && model.Sorts, Is.True, "a goods terminal that sorts");
            FreightEditor.Remove(Em, FreightQueries.All<LoadingPlace>(Em)[0]);
            Assert.That(Only(), Is.EqualTo(yard), "a yard again, not gone with its last part");
        }

        [Test]
        public void AYardIsSavedAndTheYardsOfAnOldSaveAreOff()
        {
            SaveSection[] sections = { new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new FreightTerminalSaveSection() };
            FreightTerminal before = T(Yard());
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty);
            FreightTerminal after = T(Only());
            Assert.That((after.Number, after.Sorts, after.Yard, after.GateX), Is.EqualTo((before.Number, before.Sorts, before.Yard, before.GateX)));
            Assert.That(after.YardTrack, Is.EqualTo(Segment(100f)));

            // As a save from before leaves it: roles, no terminal, and the note that its yards are old.
            Em.DestroyEntity(Only());
            FreightNumbers.Set(Em, 1, true);
            FreightEditor.FollowYards(Em);
            Assert.That((T(Only()).Yard, T(Only()).Sorts), Is.EqualTo(((byte)1, (byte)0)));
            Assert.That(FreightNumbers.OldYards(Em), Is.False, "asked once");
        }
    }
}
