using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the street stop tool shows is what its command builds (#1401, <see cref="TransportEditor.AskStreetStop"/>): a
    /// click by the street's start, and the place's own checks. The moved stretch itself is tested in .NET
    /// (<c>StreetStopStretchTests</c>).
    /// </summary>
    public class StreetStopAskTests
    {
        /// <summary>On the right pavement of a street drawn towards +x (right of it is −z).</summary>
        const float RightPavement = 4.75f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("street stop ask");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f))), Is.GreaterThan(0), "the street was built");
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        /// <summary>A 12 m bus stop clicked <paramref name="along"/> metres from the street's start.</summary>
        StreetStopAsk Click(float along, out Entity segment)
        {
            segment = TransportEditor.StreetStopRoadAt(Em, new float3(along, 0f, 0f), false, out float at, out float _);
            Assert.That(segment, Is.Not.EqualTo(Entity.Null));
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = at - 6f, To = at + 6f, Across = RightPavement, Shelter = true };
            return TransportEditor.AskStreetStop(Em, segment, request, editor: true, mayMove: true);
        }

        /// <summary>As the tool sends it on release.</summary>
        static DrawStreetStopCommand CommandOf(in StreetStopAsk ask, float along) =>
            new DrawStreetStopCommand(new float3(along, 0f, 0f), ask.From, ask.To, RightPavement, StreetStopServes.Buses, true, true, false, ask.TakeParking);

        [Test]
        public void AClickByTheStreetsStartIsBuiltAtItsWholeLength()
        {
            StreetStopAsk ask = Click(3f, out Entity _);
            Assert.That(ask.Plan.Allowed, Is.True, ask.Plan.Reason);
            Assert.That(ask.From, Is.GreaterThanOrEqualTo(0f));
            Assert.That(ask.Plan.Length, Is.EqualTo(12f).Within(0.05f), "moved along the street, not cut");

            DrawStreetStopCommand command = CommandOf(ask, 3f);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            Assert.That(command.Reason, Is.Null);
            StreetStop stop = Em.GetComponentData<StreetStop>(command.Stop);
            Assert.That(stop.From, Is.EqualTo(ask.Plan.From).Within(1e-3f), "built where it was shown");
            Assert.That(stop.To, Is.EqualTo(ask.Plan.To).Within(1e-3f));
        }

        [Test]
        public void WhereStoppingIsForbiddenThePreviewRefusesAsTheCommandDoes()
        {
            StreetStopAsk free = Click(150f, out Entity segment);
            Assert.That(free.Plan.Allowed, Is.True, free.Plan.Reason);
            Em.AddComponentData(segment, new LandmarkDeck { Stopping = BusStoppingRule.Forbidden });
            StreetStopAsk ask = Click(150f, out Entity _);
            Assert.That(ask.Plan.Allowed, Is.False);

            DrawStreetStopCommand command = CommandOf(free, 150f);
            command.Apply(Em, 0);
            Assert.That(command.Stop, Is.EqualTo(Entity.Null));
            Assert.That(ask.Plan.Reason, Is.EqualTo(command.Reason));
        }
    }
}
