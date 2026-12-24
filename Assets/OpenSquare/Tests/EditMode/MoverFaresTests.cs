using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>Fare checks of ferry, cable car and funicular lines in the game (#1554): the command, the fares collected and the save.</summary>
    public class MoverFaresTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("mover fares");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        Entity Line<T>(T data) where T : unmanaged, IComponentData
        {
            Entity e = Em.CreateEntity(typeof(T));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, data);
            return e;
        }

        Entity Ferry(int number = 1)
        {
            Entity e = Line(new FerryLine { Number = number });
            Em.AddBuffer<FerryRoutePoint>(e);
            return e;
        }

        [Test]
        public void ALineTakesTheChecksItsCrewCanDo()
        {
            Entity ferry = Ferry(), cable = Line(new CableCarLine { Number = 1 });
            var onBoard = new SetMoverFareCheckCommand(NamedLineKind.Ferry, 1, LineFareCheck.FrontDoor);
            Assert.That(onBoard.Validate(), Is.Null);
            onBoard.Apply(Em, 0);
            Assert.That(onBoard.Reason, Is.Null);
            Assert.That(LineFares.Get(Em, ferry), Is.EqualTo(LineFareCheck.FrontDoor));

            var cabins = new SetMoverFareCheckCommand(NamedLineKind.CableCar, 1, LineFareCheck.FrontDoor);
            cabins.Apply(Em, 0);
            Assert.That(cabins.Reason, Is.EqualTo(MoverFareChecks.NoCrew));
            Assert.That(LineFares.Get(Em, cable).IsSet, Is.False, "as it was");
            var gone = new SetMoverFareCheckCommand(NamedLineKind.Funicular, 9, LineFareCheck.Gates);
            gone.Apply(Em, 0);
            Assert.That(gone.Reason, Is.Not.Null);
            Assert.That(new SetMoverFareCheckCommand(NamedLineKind.Transit, 1, LineFareCheck.Gates).Validate(), Is.Not.Null, "bus and rail lines have their own command");
        }

        [Test]
        public void EvasionComesOffTheFaresALineCollects()
        {
            FunicularType type = Funiculars.Types[0];
            Entity line = Line(new Funicular { Number = 1, Type = new FixedString64Bytes(type.Id), LengthM = 200f, RiseM = 40f, Top = new Unity.Mathematics.float3(196f, 40f, 0f) });
            FunicularLines.Touch();
            FunicularSystem system = m_World.GetOrCreateSystemManaged<FunicularSystem>();
            Assert.That(system.Graph, Is.Not.Null);
            int id = PeopleMovers.LineId(PeopleMoverKind.Funicular, 1);
            Assert.That(system.Runs(id), Is.True);
            system.ChargeFare(id, 10_000L);
            Assert.That(Em.GetComponentData<Funicular>(line).FaresToday, Is.EqualTo(10_000L), "a line of an older save: everybody pays");

            LineFares.Set(Em, line, LineFareCheck.AllDoors);
            system.ChargeFare(id, 10_000L);
            Assert.That(Em.GetComponentData<Funicular>(line).FaresToday,
                Is.EqualTo(10_000L + FareChecks.Collected(10_000L, PlatformRules.Current.Fares.EvasionAllDoorsBp)));
            Assert.That(MoverFares.YearlyCents(Em, line, TransitMode.Funicular, 2), Is.GreaterThan(0L), "a validator at each door");
        }

        /// <summary>A monorail's evasion is kept with its running line: it follows the check, and a load builds it again though no version moved.</summary>
        [Test]
        public void AMonorailsEvasionOutlastsALoad()
        {
            Entity line = Line(new MonorailLine { Number = 1, Trains = 1, NoDepot = true });
            DynamicBuffer<MonorailBeamPoint> beam = Em.AddBuffer<MonorailBeamPoint>(line);
            for (int i = 0; i <= 20; i++) beam.Add(new MonorailBeamPoint { Position = new Unity.Mathematics.float3(i * 30f, 8f, 0f), Station = i % 20 == 0, Pier = true });
            MonorailSystem system = m_World.GetOrCreateSystemManaged<MonorailSystem>();
            Assert.That(MoverFares.SetLineFare(Em, NamedLineKind.Monorail, 1, LineFareCheck.AllDoors), Is.Null);
            Assert.That(system.Graph.Lines.Count, Is.EqualTo(1), "the line runs");
            Assert.That(system.EvasionBpOf(1), Is.EqualTo(PlatformRules.Current.Fares.EvasionAllDoorsBp));
            system.Invalidate();
            Assert.That(system.Graph.Lines.Count, Is.EqualTo(1));
            Assert.That(system.EvasionBpOf(1), Is.EqualTo(PlatformRules.Current.Fares.EvasionAllDoorsBp), "as before the load");
        }

        [Test]
        public void TheChecksAreSavedApartFromBusLines()
        {
            Entity ferry = Ferry(), bus = Line(new BusLine { Number = 1 });
            LineFares.Set(Em, ferry, LineFareCheck.Validators);
            LineFares.Set(Em, bus, LineFareCheck.FrontDoor);
            Ferry(2);
            SaveSection[] sections = { new FerrySaveSection(), new MoverFareSaveSection() };
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            Assert.That(LineFares.Get(Em, FerryEditor.FindLine(Em, 1)), Is.EqualTo(LineFareCheck.Validators));
            Assert.That(LineFares.Get(Em, FerryEditor.FindLine(Em, 2)).IsSet, Is.False, "one without a check stays without");
        }
    }
}
