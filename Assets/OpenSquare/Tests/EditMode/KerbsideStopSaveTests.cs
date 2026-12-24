using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Kerbside stops in the game (#1403): the street stop command with step-free boarding on a local street (a 2.5 m
    /// pavement beyond a 3.5 m lane each side), its raised kerb and <see cref="KerbsideStop"/> kept through a save
    /// (block <c>street-stops.kerbside</c>). The plan itself is tested in .NET (<c>StreetStopKerbsideTests</c>).
    /// </summary>
    public class KerbsideStopSaveTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new StreetStopSaveSection(),
        };

        /// <summary>On the right pavement of a street drawn towards +x (right of it is −z).</summary>
        const float RightPavement = 4.75f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("kerbside stops");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0), "the street was built");
        }

        [TearDown]
        public void TearDown()
        {
            PlatformRules.Current = null;
            m_World.Dispose();
        }

        DrawStreetStopCommand Draw(float from, float to, bool stepFree)
        {
            var command = new DrawStreetStopCommand(new float3((from + to) * 0.5f, 0f, 0f), from, to, RightPavement, StreetStopServes.Buses, true, true, stepFree, false);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            return command;
        }

        [Test]
        public void ARaisedKerbNeedsAClearFootwayAndIsSaved()
        {
            // 2.5 m of pavement: no room for a 1.5 m ramp and a 1.5 m footway, and no parking lane to take.
            Assert.That(Draw(90f, 114f, stepFree: true).Reason, Is.EqualTo(StreetStopPlan.NoRoomForRamps));

            PlatformRules rules = PlatformRules.Default();
            rules.StreetStops.ClearFootway = 1f;
            PlatformRules.Current = rules;
            DrawStreetStopCommand drawn = Draw(90f, 114f, stepFree: true);
            Assert.That(drawn.Reason, Is.Null);
            StreetStop stop = Em.GetComponentData<StreetStop>(drawn.Stop);
            Assert.That(stop.StepFree, Is.True);
            Assert.That(stop.HeightMm, Is.EqualTo((ushort)180));
            Assert.That(Em.HasComponent<KerbsideStop>(drawn.Stop), Is.True);
            KerbsideStop kerb = Em.GetComponentData<KerbsideStop>(drawn.Stop);
            Assert.That(kerb.RampMetres, Is.GreaterThan(2f));
            Assert.That(kerb.HoldSignal, Is.False, "a bus stop has no stop signal");
            Assert.That(kerb.ParkingStrip, Is.EqualTo((short)-1));
            Assert.That(TransportEditor.StreetBoardingOf(Em, drawn.Stop, TransportCatalog.Type("bus.shelter"))?.StepFree, Is.True);

            DrawStreetStopCommand plain = Draw(200f, 224f, stepFree: false);
            Assert.That(plain.Reason, Is.Null);
            Assert.That(Em.HasComponent<KerbsideStop>(plain.Stop), Is.False, "a plain kerb has nothing more");
            Assert.That(Em.GetComponentData<StreetStop>(plain.Stop).StepFree, Is.False);

            ulong id = PersistentIds.Of(Em, drawn.Stop);
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            Entity back = Entity.Null;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                if (PersistentIds.Of(Em, e) == id) back = e;
            }

            Assert.That(TransportEditor.IsDrawnStreetStop(Em, back), Is.True);
            Assert.That(Em.GetComponentData<StreetStop>(back).HeightMm, Is.EqualTo((ushort)180));
            Assert.That(Em.GetComponentData<StreetStop>(back).StepFree, Is.True);
            Assert.That(Em.HasComponent<KerbsideStop>(back), Is.True, "the block came back");
            Assert.That(Em.GetComponentData<KerbsideStop>(back).RampMetres, Is.EqualTo(kerb.RampMetres));
        }
    }
}
