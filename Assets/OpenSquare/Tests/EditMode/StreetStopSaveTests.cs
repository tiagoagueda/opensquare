using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn street stops in the game (#1401, #1404): the street stop tool's command on a local street (6 m from its centre
    /// line to its edge: a 2.5 m pavement beyond a 3.5 m lane each side), an old stop drawn again, and the save section.
    /// The plan itself is tested in .NET (<c>StreetStopPlanTests</c>).
    /// </summary>
    public class StreetStopSaveTests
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
            m_World = new World("street stops");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        void Street() =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0), "the street was built");

        DrawStreetStopCommand Draw(float from, float to)
        {
            var command = new DrawStreetStopCommand(new float3((from + to) * 0.5f, 0f, 0f), from, to, RightPavement, StreetStopServes.Buses, shelter: true, editor: true);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            return command;
        }

        Entity StopOf(ulong id)
        {
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(Em))
            {
                if (PersistentIds.Of(Em, e) == id) return e;
            }

            return Entity.Null;
        }

        [Test]
        public void ADrawnStopIsSavedAndAnOldOneStaysOld()
        {
            Street();
            DrawStreetStopCommand drawn = Draw(90f, 114f);
            Assert.That(drawn.Reason, Is.Null);
            Assert.That(drawn.Stop, Is.Not.EqualTo(Entity.Null));
            Assert.That(drawn.Redrawn, Is.False);
            StreetStop stop = Em.GetComponentData<StreetStop>(drawn.Stop);
            Assert.That(stop.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(stop.Side, Is.EqualTo(1), "the right kerb");
            Assert.That(stop.Berths, Is.GreaterThanOrEqualTo(1));
            Assert.That(Draw(100f, 120f).Reason, Is.EqualTo(StreetStopPlan.Overlaps), "another drawn stop stands there");

            // An old stop on the right kerb, drawn again: the same stop, moved.
            Entity old = TransportEditor.Place(Em, TransportCatalog.Type("bus.stop"), new float3(200f, 0f, -8f), 0f, 0, true, out string reason, out _);
            Assert.That(old, Is.Not.EqualTo(Entity.Null), reason);
            Entity untouched = TransportEditor.Place(Em, TransportCatalog.Type("bus.stop"), new float3(260f, 0f, 8f), 0f, 0, true, out reason, out _);
            Assert.That(untouched, Is.Not.EqualTo(Entity.Null), reason);
            DrawStreetStopCommand redraw = Draw(190f, 215f);
            Assert.That(redraw.Reason, Is.Null);
            Assert.That(redraw.Redrawn, Is.True);
            Assert.That(redraw.Stop, Is.EqualTo(old));

            TransportFacilityType type = TransportCatalog.Type("bus.stop");
            Assert.That(TransportEditor.StreetBoardingOf(Em, untouched, type)?.StepFree, Is.False, "an old street stop is not step-free (C11)");
            Assert.That(TransportEditor.StreetBoardingOf(Em, untouched, type)?.Drawn, Is.False);

            ulong drawnId = PersistentIds.Of(Em, drawn.Stop), oldId = PersistentIds.Of(Em, old), untouchedId = PersistentIds.Of(Em, untouched);
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));

            Entity a = StopOf(drawnId), b = StopOf(oldId), c = StopOf(untouchedId);
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, a), Is.True, "the drawn stop and its road came back");
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, b), Is.True, "and the one drawn again");
            Assert.That(Em.HasComponent<StreetStop>(c), Is.False, "the old one stays old");
            StreetStop after = Em.GetComponentData<StreetStop>(a);
            Assert.That(after.From, Is.EqualTo(stop.From));
            Assert.That(after.To, Is.EqualTo(stop.To));
            Assert.That(after.Berths, Is.EqualTo(stop.Berths));
            Assert.That(after.Layout, Is.EqualTo(stop.Layout));
            Assert.That(after.Flags, Is.EqualTo(StreetStopFlags.Shelter));
            Assert.That(after.DrawnMs, Is.EqualTo(stop.DrawnMs));
        }

        [Test]
        public void ASplitRoadKeepsTheDrawingAndARemovedOneDropsIt()
        {
            Street();
            DrawStreetStopCommand drawn = Draw(200f, 224f);
            Assert.That(drawn.Reason, Is.Null);
            // A side street at x = 100 splits the street there.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(100f, 0f, 0f), new float3(100f, 0f, 150f))), Is.GreaterThan(0));
            StreetStop moved = Em.GetComponentData<StreetStop>(drawn.Stop);
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, drawn.Stop), Is.True, "on the piece it stands on");
            Assert.That(moved.From, Is.EqualTo(100f).Within(1f), "100 m along the piece from x = 100");

            Assert.That(RoadNetworkEditor.Bulldoze(Em, moved.Segment), Is.True);
            Assert.That(Em.Exists(drawn.Stop), Is.True, "the stop stays");
            Assert.That(Em.HasComponent<StreetStop>(drawn.Stop), Is.False, "an old street stop again");
        }

        [Test]
        public void ARoundaboutOnTheStreetKeepsTheDrawnStopsOutsideItsRing()
        {
            // #1608: one stop on each side of the ring, and one where it is built.
            Street();
            DrawStreetStopCommand west = Draw(60f, 84f), east = Draw(200f, 224f), under = Draw(138f, 162f);
            foreach (DrawStreetStopCommand drawn in new[] { west, east, under }) Assert.That(drawn.Reason, Is.Null);
            float3 westPole = Em.GetComponentData<TransportFacility>(west.Stop).Position, eastPole = Em.GetComponentData<TransportFacility>(east.Stop).Position;
            StreetStop before = Em.GetComponentData<StreetStop>(east.Stop);

            Assert.That(RoadNetworkEditor.BuildRoundabout(Em, new float3(150f, 0f, 0f), RoundaboutSize.Compact, TerraformContext.ScenarioEditor, out RoundaboutPlan plan, out _),
                Is.True, plan.Issue.ToString());
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, west.Stop), Is.True, "on the piece west of the ring");
            Assert.That(TransportEditor.IsDrawnStreetStop(Em, east.Stop), Is.True, "and on the piece east of it");
            StreetStop a = Em.GetComponentData<StreetStop>(west.Stop), b = Em.GetComponentData<StreetStop>(east.Stop);
            Assert.That(b.Segment, Is.Not.EqualTo(a.Segment));
            Assert.That(a.From, Is.EqualTo(60f).Within(0.2f));
            Assert.That(b.From, Is.EqualTo(50f - plan.Spec.CentreRadius).Within(0.2f), "measured from the ring");
            Assert.That(b.Length, Is.EqualTo(before.Length).Within(0.2f));
            Assert.That((b.Side, b.Runs, b.Strip, b.Berths), Is.EqualTo((before.Side, before.Runs, before.Strip, before.Berths)));
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(west.Stop).Position, westPole), Is.LessThan(0.1f), "where it stood");
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(east.Stop).Position, eastPole), Is.LessThan(0.1f));
            Assert.That(Em.Exists(under.Stop), Is.True, "the stop the ring reaches stays");
            Assert.That(Em.HasComponent<StreetStop>(under.Stop), Is.False, "as an old street stop");
        }
    }
}
