using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trains brake ahead of a restriction (#1002), run on the traffic: down to it
    /// where it starts, slowing before, whether moved tick by tick or by events;
    /// and keep to it until their last car has left it.
    /// </summary>
    public class TrainBrakingRunTests
    {
        const float Kmh = 1f / 3.6f;

        /// <summary>Where the restriction starts and ends along x, metres.</summary>
        const float From = 200f, To = 700f;

        /// <summary>A straight double-track railway from x = -1800 to +1800, its stretch from 200 to 700 restricted to <paramref name="kmh"/> (0: none).</summary>
        static TrafficNetwork Railway(int kmh)
        {
            CrossSection rail = RailSections.FromRail(RailPresets.Get(RailPresets.Default));
            var input = new NetworkInput();
            float3[] at = { new float3(-1800, 0, 0), new float3(From, 0, 0), new float3(To, 0, 0), new float3(1800, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]),
                    Section = i == 1 ? TrackRestrictions.With(rail, kmh) : rail,
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>The rail lane heading +x on the track at z of sign <paramref name="side"/> that starts near <paramref name="x"/>.</summary>
        static int Track(TrafficNetwork network, float x, float side)
        {
            for (int i = 0; i < network.Lanes.Count; i++)
            {
                Lane lane = network.Lanes[i];
                if (lane.Kind != LaneKind.Rail) continue;
                float3 a = lane.Path.PointAt(0f), b = lane.Path.PointAt(lane.Length);
                if (b.x > a.x && math.abs(a.x - x) < 30f && math.sign(a.z) == side) return i;
            }

            return -1;
        }

        /// <summary>
        /// One train from the west end to the east: its speed as it reaches the
        /// restriction, 50 m before it, the most before, and the tick it got there.
        /// </summary>
        static (float atStart, float before, float most, ulong reached) Run(int kmh, DetailMode detail)
        {
            TrafficNetwork network = Railway(kmh);
            var sim = new TrafficSim(network);
            sim.SetDetail(detail, default);
            int start = Track(network, -1800f, 1f), end = Track(network, To, 1f);
            if (start < 0) (start, end) = (Track(network, -1800f, -1f), Track(network, To, -1f));
            Assert.That(start, Is.GreaterThanOrEqualTo(0));
            Assert.That(end, Is.GreaterThanOrEqualTo(0));
            AgentProfile train = AgentProfile.Train.Clone();
            int id = sim.AddTrip(TravelMode.Train, start, 5f, end, 600f, 0, train);
            Assert.That(id, Is.GreaterThanOrEqualTo(0), "a route along the railway");

            float atStart = float.NaN, before = float.NaN, most = 0f;
            ulong reached = 0;
            for (ulong tick = 1; tick < 400 * (ulong)SimConstants.TicksPerSecond && float.IsNaN(atStart); tick++)
            {
                sim.Step(tick);
                TrafficAgent agent = sim.Agents[id];
                if (!agent.Spawned || agent.Finished) continue;
                int trav = agent.CurrentStep.Traversable;
                float x = network.PathOf(trav).PointAt(sim.CurrentDistance(agent)).x;
                float speed = agent.Ticked ? agent.Speed : agent.CurrentSpeed;
                if (x < From - 600f) most = math.max(most, speed);
                if (float.IsNaN(before) && x >= From - 50f) before = speed;
                if (x >= From + 5f && !network.IsTurnTraversable(trav))
                {
                    atStart = speed;
                    reached = tick;
                }
            }

            Assert.That(atStart, Is.Not.NaN, "the train reached the restriction");
            return (atStart, before, most, reached);
        }

        [Test]
        public void ATrainFollowedTickByTickIsDownToTheRestrictionWhereItStarts()
        {
            (float atStart, float before, float most, ulong _) = Run(60, DetailMode.Everything);
            Assert.That(most, Is.GreaterThan(100f * Kmh), "running fast before it brakes (120 km/h track)");
            Assert.That(atStart, Is.LessThanOrEqualTo(60f * Kmh + 0.3f), "down to 60 km/h where the restriction starts");
            float allowed = RailBraking.ApproachSpeed(60f * Kmh, 50f, AgentProfile.Train.Decel);
            Assert.That(before, Is.LessThanOrEqualTo(allowed + 0.3f), "already braking 50 m before, not slowing only once there");

            (float freeAtStart, float freeBefore, float _, ulong _) = Run(0, DetailMode.Everything);
            Assert.That(freeBefore, Is.GreaterThan(allowed + 1.5f), "with no restriction it runs on");
            Assert.That(freeAtStart, Is.GreaterThan(70f * Kmh));
        }

        [Test]
        public void ATrainMovedByEventsKeepsTheBrakingInItsRunningTime()
        {
            (float atStart, float _, float _, ulong braked) = Run(60, DetailMode.Nothing);
            (float _, float _, float _, ulong free) = Run(0, DetailMode.Nothing);
            Assert.That(atStart, Is.LessThanOrEqualTo(60f * Kmh + 0.3f));
            // About 4.6 s lost braking from 120 to 60 km/h at 0.9 m/s² (RailBrakingTests): it reaches the restriction later.
            Assert.That((braked - free) / (float)SimConstants.TicksPerSecond, Is.GreaterThan(3f));
        }

        /// <summary>
        /// One 100 m train through the restriction: the most it runs while its front is past the restriction's
        /// end but its last car is still on it, and the most once its last car is well clear.
        /// </summary>
        static (float tailOn, float clear) Leave(int kmh, DetailMode detail)
        {
            TrafficNetwork network = Railway(kmh);
            var sim = new TrafficSim(network);
            sim.SetDetail(detail, default);
            int start = Track(network, -1800f, 1f), end = Track(network, To, 1f);
            if (start < 0) (start, end) = (Track(network, -1800f, -1f), Track(network, To, -1f));
            AgentProfile train = AgentProfile.Train.Clone();
            int id = sim.AddTrip(TravelMode.Train, start, 5f, end, 1000f, 0, train);
            Assert.That(id, Is.GreaterThanOrEqualTo(0), "a route along the railway");

            float tailOn = 0f, clear = 0f;
            for (ulong tick = 1; tick < 600 * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished) break;
                if (!agent.Spawned) continue;
                int trav = agent.CurrentStep.Traversable;
                float x = network.PathOf(trav).PointAt(sim.CurrentDistance(agent)).x;
                float speed = agent.Ticked ? agent.Speed : agent.CurrentSpeed;
                if (x > To + 10f && x < To + train.Length - 10f) tailOn = math.max(tailOn, speed);
                if (x > To + train.Length + 400f) clear = math.max(clear, speed);
            }

            return (tailOn, clear);
        }

        [Test]
        public void ATrainKeepsToTheRestrictionUntilItsLastCarHasLeftIt()
        {
            (float tailOn, float clear) = Leave(60, DetailMode.Everything);
            Assert.That(tailOn, Is.GreaterThan(0f), "the train was seen leaving the restriction");
            Assert.That(tailOn, Is.LessThanOrEqualTo(60f * Kmh + 0.3f), "no faster than 60 km/h while its last car is on the restriction");
            Assert.That(clear, Is.GreaterThan(70f * Kmh), "speeding up once its last car is clear");
        }

        [Test]
        public void ATrainMovedByEventsRunsItsTailOutAtTheRestriction()
        {
            (float tailOn, float _) = Leave(60, DetailMode.Nothing);
            (float free, float _) = Leave(0, DetailMode.Nothing);
            Assert.That(tailOn, Is.GreaterThan(0f), "the train was seen leaving the restriction");
            // The lane after the restriction is run at one speed: slower than with no restriction, its first 100 m at 60 km/h counted in.
            Assert.That(tailOn, Is.LessThan(free - 0.5f));
        }

        [Test]
        public void BrakingAheadIsTheSameEveryRun()
        {
            (float a, float b, float c, ulong d) = Run(60, DetailMode.Everything);
            (float a2, float b2, float c2, ulong d2) = Run(60, DetailMode.Everything);
            Assert.That(a2, Is.EqualTo(a));
            Assert.That(b2, Is.EqualTo(b));
            Assert.That(c2, Is.EqualTo(c));
            Assert.That(d2, Is.EqualTo(d));
        }
    }
}
