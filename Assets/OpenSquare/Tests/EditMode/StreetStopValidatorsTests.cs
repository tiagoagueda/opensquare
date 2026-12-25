using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Ticket validators on drawn street stops (#1557): drawn with the stop, put on and taken off later, undone, saved, and what a line checking there makes of them.</summary>
    public class StreetStopValidatorsTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new StreetStopSaveSection(),
        };

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("street stop validators");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0), "the street was built");
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        Entity Draw(float from, float to, bool validators)
        {
            var command = new DrawStreetStopCommand(new float3((from + to) * 0.5f, 0f, 0f), from, to, 4.75f, StreetStopServes.Buses, true, true, false, false, validators);
            command.Apply(Em, 0);
            Assert.That(command.Reason, Is.Null);
            return command.Stop;
        }

        float3 At(Entity stop) => Em.GetComponentData<TransportFacility>(stop).Position;

        bool Has(Entity stop) => Em.GetComponentData<StreetStop>(stop).HasValidators;

        [Test]
        public void ValidatorsGoOnAndOffAndUndoTakesThemBack()
        {
            Entity stop = Draw(90f, 114f, validators: false);
            Assert.That(Has(stop), Is.False);
            var add = new SetStreetStopValidatorsCommand(At(stop), true, 2f, true);
            Assert.That(add.Validate(), Is.Null);
            add.Apply(Em, 0);
            Assert.That(add.Reason, Is.Null);
            Assert.That(Has(stop), Is.True);
            var places = new List<(float3 position, float yaw)>();
            TransportEditor.StreetStopValidatorPlaces(Em, stop, places);
            Assert.That(places.Count, Is.EqualTo(Em.GetComponentData<StreetStop>(stop).Berths), "one a berth");

            UndoBuildCommand undo = UndoBuildCommand.ForPlaces(UndoKind.StreetStopValidators, 0L, 0UL, add.UndoPoints);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Has(stop), Is.False);
            Assert.That(Em.HasComponent<StreetStop>(stop), Is.True, "the stop stays");

            add.Apply(Em, 2);
            var remove = new SetStreetStopValidatorsCommand(At(stop), false, 2f, true);
            remove.Apply(Em, 3);
            Assert.That(Has(stop), Is.False);
            Assert.That(remove.UndoPoints, Is.Empty);
            var nowhere = new SetStreetStopValidatorsCommand(new float3(250f, 0f, 0f), true, 2f, true);
            nowhere.Apply(Em, 4);
            Assert.That(nowhere.Reason, Is.Not.Null, "no drawn stop there");
        }

        [Test]
        public void ALineCheckingAtTheStopIsUncheckedWithoutThem()
        {
            Entity fitted = Draw(90f, 114f, validators: true), bare = Draw(200f, 224f, validators: false);
            Entity line = Em.CreateEntity(typeof(BusLine));
            DynamicBuffer<BusLineStop> stops = Em.AddBuffer<BusLineStop>(line);
            stops.Add(new BusLineStop { Stop = fitted });
            stops.Add(new BusLineStop { Stop = bare });
            LineFares.Set(Em, line, LineFareCheck.Validators);
            Assert.That(LineFares.AtStop(Em, line, fitted), Is.EqualTo(FareCheckAt.Validators));
            Assert.That(LineFares.AtStop(Em, line, bare), Is.EqualTo(FareCheckAt.Unchecked));
            List<(int index, Entity station)> found = LineFares.UncheckedStops(Em, line);
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0], Is.EqualTo((1, bare)), "the stop itself: it has no station");
            LineFares.Set(Em, line, LineFareCheck.FrontDoor);
            Assert.That(LineFares.UncheckedStops(Em, line), Is.Empty, "checked on board");
        }

        [Test]
        public void ValidatorsAreSaved()
        {
            Entity drawn = Draw(90f, 114f, validators: true), later = Draw(200f, 224f, validators: false);
            TransportEditor.SetStreetStopValidators(Em, later, true, 400_000L);
            ulong drawnId = PersistentIds.Of(Em, drawn), laterId = PersistentIds.Of(Em, later);
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            int found = 0;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                ulong id = PersistentIds.Of(Em, e);
                if (id == drawnId)
                {
                    found++;
                    Assert.That(Has(e), Is.True);
                    Assert.That(Em.HasComponent<StreetStopValidators>(e), Is.False, "drawn with the stop: undone with it");
                }
                else if (id == laterId)
                {
                    found++;
                    Assert.That(Has(e), Is.True);
                    Assert.That(Em.GetComponentData<StreetStopValidators>(e).PaidCents, Is.EqualTo(400_000L));
                }
            }

            Assert.That(found, Is.EqualTo(2));
        }
    }
}
