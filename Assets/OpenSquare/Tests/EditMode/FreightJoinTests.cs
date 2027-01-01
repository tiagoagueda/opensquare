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
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A part drawn within reach of several goods terminals makes them one (#2123): a loading place and, too far from it, a lorry
    /// park are two terminals of which neither works, until a second park between them. Its undo takes them apart.
    /// </summary>
    public class FreightJoinTests
    {
        static readonly float3 OnTrack = new float3(375f, 0f, 0f);

        World m_World;
        bool m_Editor;

        // The side of the track the loading place is on.
        float m_Side;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight joins");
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

        // As the command queue applies one: every machine notes its undo.
        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            UndoLedger.Note(Em, command, Core.Politics.GovernanceActors.LocalPlayer);
            return command;
        }

        UndoBuildCommand Undo(ISimCommand command)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
            Core.SimClock clock = q.GetSingleton<Core.SimClock>();
            var undo = (UndoBuildCommand)BuildUndo.EntryOf(command, clock.CalendarMs, clock.Tick, 0.0).Inverse;
            undo.Apply(Em, clock.Tick);
            return undo;
        }

        void Track(float z)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
        }

        Entity Pad()
        {
            Track(0f);
            DrawLoadingPlaceCommand pad = Do(new DrawLoadingPlaceCommand(OnTrack, 300f, 450f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None));
            Assert.That(pad.Reason, Is.Null);
            m_Side = math.sign(pad.UndoPoints[0].z);
            return FreightQueries.All<LoadingPlace>(Em)[0];
        }

        static StorageRequest Ask(PlaceFreightStorageCommand c) =>
            new StorageRequest { Kind = c.Kind, Flags = c.Flags, Product = c.Product, Step = c.Step, Ground = FreightQueries.GroundOf(c.Centre, c.Size, c.Yaw) };

        PlaceFreightStorageCommand Park(float off, float x = 375f) =>
            new PlaceFreightStorageCommand(new float2(x, m_Side * off), new float2(20f, 20f), 0f, FreightStorageKind.LorryPark, 0, TankProduct.None, PlaceFlags.None);

        int NumberOf(Entity part) => Em.GetComponentData<FreightTerminal>(FreightQueries.TerminalOf(Em, part)).Number;

        List<int> Numbers() => FreightQueries.All<FreightTerminal>(Em).ConvertAll(e => Em.GetComponentData<FreightTerminal>(e).Number);

        static ulong Id(EntityManager em, Entity e) => PersistentIds.Of(em, e);

        [Test]
        public void APartBetweenTwoTerminalsMakesThemOne()
        {
            Entity pad = Pad();
            Do(Park(100f));
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2 }), "too far from each other");
            Entity first = FreightQueries.All<FreightStorage>(Em)[0];
            FreightEditor.Rename(Em, FreightQueries.TerminalOf(Em, pad), "North");

            PlaceFreightStorageCommand between = Park(60f);
            Assert.That(FreightQueries.CheckStorage(Em, Ask(between)).Joined, Is.EqualTo(new[] { 1, 2 }), "the cursor says so first");
            Do(between);
            Assert.That(between.Reason, Is.Null);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
            Assert.That(NumberOf(first), Is.EqualTo(1));
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(FreightQueries.TerminalOf(Em, pad));
            Assert.That(t.Name.ToString(), Is.EqualTo("North"));
            Assert.That(t.Connection, Is.EqualTo(YardConnection.GroundFrame));
        }

        [Test]
        public void UndoTakesThemApartWithWhatEachHad()
        {
            Entity pad = Pad();
            Do(Park(100f));
            Entity second = FreightQueries.TerminalOf(Em, FreightQueries.All<FreightStorage>(Em)[0]);
            ulong id = Id(Em, second);
            FreightEditor.Rename(Em, second, "South");
            FreightEditor.SetHours(Em, second, new OpeningHours(60, 120, 3));
            PlaceFreightStorageCommand between = Do(Park(60f));

            UndoBuildCommand undo = Undo(between);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2 }));
            Entity back = FreightQueries.TerminalOf(Em, FreightQueries.All<FreightStorage>(Em)[0]);
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(back);
            Assert.That((t.Number, t.Name.ToString(), (int)t.OpenMinute), Is.EqualTo((2, "South", 60)));
            Assert.That(Id(Em, back), Is.EqualTo(id), "goods and staff know it by this");
            Assert.That(t.Connection, Is.EqualTo(YardConnection.None));
            Assert.That(NumberOf(pad), Is.EqualTo(1));

            // Drawn again they are one again.
            Do(Park(60f));
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void AnotherPlayersUndoLeavesThemOne()
        {
            Pad();
            Do(Park(100f));
            PlaceFreightStorageCommand between = Do(Park(60f));
            UndoLedger.Clear(Em);
            Assert.That(Undo(between).Undone, Is.EqualTo(1));
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void WhatWasDrawnSinceStaysWithTheOldest()
        {
            Pad();
            Do(Park(100f));
            PlaceFreightStorageCommand between = Do(Park(60f));
            Do(Park(140f));
            Undo(between);
            List<Entity> parks = FreightQueries.All<FreightStorage>(Em);
            Assert.That(parks.Count, Is.EqualTo(2));
            Assert.That((NumberOf(parks[0]), NumberOf(parks[1])), Is.EqualTo((2, 1)));
        }

        [Test]
        public void ATerminalWithNothingLeftDoesNotComeBack()
        {
            Pad();
            Do(Park(100f));
            PlaceFreightStorageCommand between = Do(Park(60f));
            FreightEditor.Remove(Em, FreightQueries.All<FreightStorage>(Em)[0]);
            Undo(between);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void ThreeTerminalsBecomeOneAndThreeAgain()
        {
            m_Side = 1f;
            foreach (float2 at in new[] { new float2(245f, 100f), new float2(355f, 100f), new float2(300f, 155f) }) Assert.That(Do(Park(at.y, at.x)).Reason, Is.Null);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2, 3 }));
            PlaceFreightStorageCommand middle = Do(Park(100f, 300f));
            Assert.That(middle.Reason, Is.Null);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
            Undo(middle);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(FreightQueries.All<FreightStorage>(Em).ConvertAll(NumberOf), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        [Test]
        public void AnotherOrganisationsTerminalStaysApart()
        {
            Pad();
            Do(Park(100f));
            Entity second = FreightQueries.TerminalOf(Em, FreightQueries.All<FreightStorage>(Em)[0]);
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(second);
            t.Operator = "org.port";
            Em.SetComponentData(second, t);
            PlaceFreightStorageCommand between = Park(60f);
            Assert.That(FreightQueries.CheckStorage(Em, Ask(between)).Joined, Is.Empty);
            Do(between);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void AFirmsSidingStaysApart()
        {
            Pad();
            Do(Park(100f));
            Entity second = FreightQueries.TerminalOf(Em, FreightQueries.All<FreightStorage>(Em)[0]);
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(second);
            t.FirmBuilding = 77;
            Em.SetComponentData(second, t);
            Do(Park(60f));
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2 }));
        }

        void Change(Entity terminal, System.Func<FreightTerminal, FreightTerminal> change) => Em.SetComponentData(terminal, change(Em.GetComponentData<FreightTerminal>(terminal)));

        FreightTerminal Of(Entity part) => Em.GetComponentData<FreightTerminal>(FreightQueries.TerminalOf(Em, part));

        /// <summary>A goods terminal with the tracks for it sorts by its switch alone, without being found by a track of its own.</summary>
        [Test]
        public void ATerminalThatSortsTakesItsSwitchAlongAndBack()
        {
            Entity pad = Pad();
            Do(Park(100f));
            Entity south = FreightQueries.All<FreightStorage>(Em)[0];
            Change(FreightQueries.TerminalOf(Em, south), t => { t.Sorts = 1; return t; });
            PlaceFreightStorageCommand between = Do(Park(60f));
            Assert.That((Of(pad).Sorts, Of(pad).Yard), Is.EqualTo(((byte)1, (byte)0)));
            Undo(between);
            Assert.That((Of(pad).Sorts, Of(south).Sorts), Is.EqualTo(((byte)0, (byte)1)));

            // Both sort: one does for both, and each on its own again after.
            Change(FreightQueries.TerminalOf(Em, pad), t => { t.Sorts = 1; return t; });
            between = Do(Park(60f));
            Assert.That(Of(pad).Sorts, Is.EqualTo(1));
            Undo(between);
            Assert.That((Of(pad).Sorts, Of(south).Sorts), Is.EqualTo(((byte)1, (byte)1)));
        }

        /// <summary>Undone out of turn: a terminal that sorts too and was joined later keeps its sorting.</summary>
        [Test]
        public void AnUndoLeavesTheSortingOfATerminalJoinedLater()
        {
            Entity pad = Pad();
            Do(Park(100f));
            Do(Park(180f));
            List<Entity> parks = FreightQueries.All<FreightStorage>(Em);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2, 3 }));
            foreach (Entity park in parks) Change(FreightQueries.TerminalOf(Em, park), t => { t.Sorts = 1; return t; });
            PlaceFreightStorageCommand first = Do(Park(60f)), second = Do(Park(140f));
            Assert.That(Numbers(), Is.EqualTo(new[] { 1 }));
            Undo(first);
            Assert.That((Of(pad).Sorts, Of(parks[0]).Sorts), Is.EqualTo(((byte)1, (byte)1)), "the third's is still there");
            Undo(second);
            Assert.That(Of(parks[1]).Sorts, Is.EqualTo(1));
        }

        /// <summary>Undone by two players out of turn: what a place beside a track drawn since may need, or a third terminal has paid for, stays.</summary>
        [Test]
        public void AnUndoLeavesAConnectionThatIsStillNeeded([Values] bool drawnSince)
        {
            Entity pad = Pad();
            Do(Park(100f));
            Entity south = FreightQueries.All<FreightStorage>(Em)[0];
            Change(FreightQueries.TerminalOf(Em, south), t => { t.Connection = YardConnection.Signalled; return t; });
            PlaceFreightStorageCommand between = Do(Park(60f));
            Assert.That(Of(pad).Connection, Is.EqualTo(YardConnection.Signalled));
            Do(Park(140f));   // needs no points
            if (drawnSince) Assert.That(Do(new DrawLoadingPlaceCommand(OnTrack, 470f, 560f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None)).Reason, Is.Null);
            Undo(between);
            Assert.That(Of(pad).Connection, Is.EqualTo(drawnSince ? YardConnection.Signalled : YardConnection.GroundFrame));
            Assert.That(Of(south).Connection, Is.EqualTo(YardConnection.Signalled));
        }

        /// <summary>In a pause no tick builds the lines: the command does, and nothing is left for later that a save would not have.</summary>
        [Test]
        public void NothingWaitsForTheNextTick()
        {
            m_World.CreateSystemManaged<LaneNetworkSystem>();
            var traffic = m_World.CreateSystemManaged<Simulation.Traffic.TrafficSystem>();
            BusService trains = m_World.CreateSystemManaged<TransportSystem>().Buses;
            Pad();
            Do(Park(100f));
            PlaceFreightStorageCommand between = Do(Park(60f));
            Assert.That(trains.HandsOver, Is.False);
            Assert.That(traffic.FollowsRoads, Is.True, "the track was laid in the same pause");
            Simulation.Traffic.TrafficSim sim = traffic.Sim;
            Track(200f);
            Undo(between);
            Assert.That(trains.HandsOver, Is.False);
            Assert.That(traffic.FollowsRoads && traffic.Sim.Follows(sim), Is.True);
            Assert.That(Numbers(), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void WhatTheUndoNeedsIsKeptWithItsProof()
        {
            Pad();
            Do(Park(100f));
            PlaceFreightStorageCommand between = Do(Park(60f));
            List<UndoProof> proofs = UndoLedger.All(Em);
            TerminalJoinRecord kept = TerminalJoinRecord.Of(between.Joined);
            Assert.That(proofs.Exists(p => p.Kept == between.Joined.Length), Is.True, "kept with the proof, which is saved");
            Assert.That((kept.Stays.Number, kept.Went.Count, kept.Went[0].Terminal.Number, kept.Went[0].Parts.Count), Is.EqualTo((1, 1, 2, 1)));
        }
    }
}
