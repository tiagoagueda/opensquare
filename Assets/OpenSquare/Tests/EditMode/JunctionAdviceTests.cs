using System;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using Control = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>What the junction card suggests from the traffic (issue #728). Plain .NET.</summary>
    public sealed class JunctionAdviceTests
    {
        /// <summary>A crossroads: roads to the east, north, west and south (0 to 3), one lane in each.</summary>
        static JunctionAdviceInput Crossroads(Control control, int lanes = 1, TrafficSide side = TrafficSide.Right, int arms = 4)
        {
            var input = new JunctionAdviceInput { Control = control, Side = side, Vehicles = 1000, Flow = new double[arms, arms] };
            for (int i = 0; i < arms; i++)
            {
                input.Approaches.Add(new JunctionAdviceInput.Approach { Angle = i * Math.PI / 2, LanesIn = lanes, Major = i % 2 == 0, GreenSeconds = 25 });
            }

            return input;
        }

        static void Opposed(JunctionAdviceInput input, int a, int b, double flow) => input.Flow[a, b] = input.Flow[b, a] = flow;

        [Test]
        public void TurnsAreNamedByTheSideTrafficKeepsTo()
        {
            JunctionAdviceInput right = Crossroads(Control.Priority), left = Crossroads(Control.Priority, side: TrafficSide.Left);

            // In from the south (3): straight on is north, left is west, right is east.
            Assert.That(JunctionAdvice.Turning(right, 3, 1), Is.EqualTo(JunctionAdvice.Way.Straight));
            Assert.That(JunctionAdvice.Turning(right, 3, 2), Is.EqualTo(JunctionAdvice.Way.Across));
            Assert.That(JunctionAdvice.Turning(right, 3, 0), Is.EqualTo(JunctionAdvice.Way.Near));
            Assert.That(JunctionAdvice.Turning(left, 3, 2), Is.EqualTo(JunctionAdvice.Way.Near));
            Assert.That(JunctionAdvice.Turning(left, 3, 0), Is.EqualTo(JunctionAdvice.Way.Across));
        }

        [Test]
        public void TooFewVehiclesAreWatched()
        {
            JunctionAdviceInput input = Crossroads(Control.AllWayStop);
            Opposed(input, 0, 2, 700);
            input.Vehicles = JunctionAdvice.MinVehicles - 1;
            Assert.That(JunctionAdvice.For(input).State, Is.EqualTo(JunctionAdviceState.Watching));
        }

        [Test]
        public void AQuietJunctionIsLeftAlone()
        {
            JunctionAdviceInput input = Crossroads(Control.Priority);
            Opposed(input, 0, 2, 60);
            Opposed(input, 1, 3, 30);
            input.RoundaboutFits = _ => true;
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.State, Is.EqualTo(JunctionAdviceState.Fine));
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.None));
            Assert.That(advice.WaitAfter, Is.EqualTo(advice.WaitNow));
        }

        [Test]
        public void NoAdviceWhereNothingIsToBeDecided()
        {
            foreach (Control control in new[] { Control.None, Control.Roundabout, Control.TollBarrier, Control.TollGantry })
            {
                JunctionAdviceInput input = Crossroads(control);
                Opposed(input, 0, 2, 900);
                Assert.That(JunctionAdvice.For(input).State, Is.EqualTo(JunctionAdviceState.None), control.ToString());
            }

            JunctionAdviceInput fork = Crossroads(Control.Priority, arms: 3);
            fork.Approaches[1].LanesIn = fork.Approaches[2].LanesIn = 0;
            fork.Flow[0, 1] = 900;
            Assert.That(JunctionAdvice.For(fork).State, Is.EqualTo(JunctionAdviceState.None), "one road splitting");
            Assert.That(JunctionAdvice.For(null).State, Is.EqualTo(JunctionAdviceState.None));
        }

        [Test]
        public void TheBusyRoadIsMadeTheMainRoad()
        {
            // The north-south road has priority, but nearly everyone comes along the other.
            JunctionAdviceInput input = Crossroads(Control.Priority);
            for (int i = 0; i < 4; i++) input.Approaches[i].Major = i % 2 == 1;
            Opposed(input, 0, 2, 450);
            Opposed(input, 1, 3, 90);
            input.MeasuredWait = 25;
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.PriorityRoad));
            Assert.That((advice.MainA, advice.MainB), Is.EqualTo((0, 2)));
            Assert.That(advice.WaitNow, Is.EqualTo(25));
            Assert.That(advice.WaitAfter, Is.LessThan(20));
        }

        [Test]
        public void TwoBusyRoadsOfSeveralLanesGetLights()
        {
            JunctionAdviceInput input = Crossroads(Control.Priority, lanes: 2);
            Opposed(input, 0, 2, 900);
            Opposed(input, 1, 3, 700);
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.State, Is.EqualTo(JunctionAdviceState.Suggested));
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.TrafficLights));
            Assert.That(advice.WaitAfter, Is.LessThan(advice.WaitNow * 0.6));
        }

        [Test]
        public void ARoundaboutIsSuggestedOnlyWhereOneFits()
        {
            // Four roads alike: no main road among them, and lights would keep three of them waiting.
            JunctionAdviceInput input = Crossroads(Control.AllWayStop);
            for (int i = 0; i < 4; i++)
            {
                input.Flow[i, (i + 1) % 4] = input.Flow[i, (i + 3) % 4] = 80;
                input.Flow[i, (i + 2) % 4] = 240;
            }

            JunctionAdvice without = JunctionAdvice.For(input);
            Assert.That(without.Change, Is.Not.EqualTo(JunctionChange.Roundabout));
            input.RoundaboutFits = size => size == RoundaboutSize.SingleLane;
            JunctionAdvice with = JunctionAdvice.For(input);
            Assert.That(with.Change, Is.EqualTo(JunctionChange.Roundabout));
            Assert.That(with.Roundabout, Is.EqualTo(RoundaboutSize.SingleLane), "the compact one does not fit");
            input.RoundaboutFits = _ => true;
            Assert.That(JunctionAdvice.For(input).Roundabout, Is.EqualTo(RoundaboutSize.Compact), "the smallest that does it");
        }

        [Test]
        public void ThoseTurningAcrossGetTheirLane()
        {
            // Adaptive lights already; the east road's one queue is held up by those who turn across.
            JunctionAdviceInput input = Crossroads(Control.Signal);
            input.Mode = SignalMode.Adaptive;
            Opposed(input, 0, 2, 750);
            Opposed(input, 1, 3, 150);
            input.Flow[0, 3] = 200;
            Assert.That(JunctionAdvice.Turning(input, 0, 3), Is.EqualTo(JunctionAdvice.Way.Across));
            foreach (JunctionAdviceInput.Approach a in input.Approaches) a.CanWiden = true;
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.TurnLane));
            Assert.That(advice.Road, Is.EqualTo(0));
            Assert.That(input.Approaches[0].AcrossLane, Is.False, "the input is left as it was");
        }

        [Test]
        public void OnARoadOfTwoLanesTheInnerOneIsPainted()
        {
            JunctionAdviceInput input = Crossroads(Control.Signal, lanes: 2);
            input.Mode = SignalMode.Adaptive;
            input.Flow[0, 2] = 800;
            input.Flow[0, 3] = 320;
            input.Flow[2, 0] = 1000;
            Opposed(input, 1, 3, 300);
            foreach (JunctionAdviceInput.Approach a in input.Approaches) a.CanPaint = true;
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.TurnArrows));
            Assert.That(advice.Road, Is.EqualTo(0));
        }

        [Test]
        public void LightsAreNotTakenAwayForASmallGain()
        {
            JunctionAdviceInput input = Crossroads(Control.Signal);
            input.Mode = SignalMode.Actuated;
            Opposed(input, 0, 2, 300);
            Opposed(input, 1, 3, 80);
            Assert.That(JunctionAdvice.For(input).State, Is.EqualTo(JunctionAdviceState.Fine));
        }

        [Test]
        public void LightsTimedBadlyAreTimedByTheTraffic()
        {
            JunctionAdviceInput input = Crossroads(Control.Signal);
            input.CycleSeconds = 60;
            Opposed(input, 0, 2, 850);
            Opposed(input, 1, 3, 100);
            JunctionAdvice advice = JunctionAdvice.For(input);
            Assert.That(advice.Change, Is.EqualTo(JunctionChange.AdaptiveLights));
            Assert.That(advice.WaitAfter, Is.LessThan(advice.WaitNow));
        }

        [Test]
        public void MoreTrafficNeverWaitsLess()
        {
            foreach (Control control in new[] { Control.Uncontrolled, Control.Priority, Control.AllWayStop, Control.Signal })
            {
                double before = -1;
                for (int flow = 50; flow <= 1500; flow += 50)
                {
                    JunctionAdviceInput input = Crossroads(control);
                    input.Mode = SignalMode.Actuated;
                    for (int i = 0; i < 4; i++)
                    {
                        input.Flow[i, (i + 2) % 4] = flow * 0.7;
                        input.Flow[i, (i + 1) % 4] = flow * 0.15;
                        input.Flow[i, (i + 3) % 4] = flow * 0.15;
                    }

                    double wait = JunctionAdvice.EstimateNow(input);
                    Assert.That(wait, Is.InRange(0, JunctionAdvice.MaxWait), $"{control} at {flow}");
                    Assert.That(wait, Is.GreaterThanOrEqualTo(before - 0.5), $"{control} at {flow}");
                    before = wait;
                }
            }
        }

        [Test]
        public void DrivingOnTheLeftIsTheMirrorImage()
        {
            foreach (Control control in new[] { Control.Priority, Control.AllWayStop, Control.Signal })
            {
                JunctionAdviceInput right = Crossroads(control), left = Crossroads(control, side: TrafficSide.Left);
                right.Mode = left.Mode = SignalMode.Actuated;
                right.RoundaboutFits = left.RoundaboutFits = _ => true;
                int Mirror(int i) => (4 - i) % 4;
                double[,] flow = { { 0, 90, 400, 130 }, { 60, 0, 40, 210 }, { 380, 70, 0, 50 }, { 80, 190, 30, 0 } };
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++)
                    {
                        right.Flow[i, j] = flow[i, j];
                        left.Flow[Mirror(i), Mirror(j)] = flow[i, j];
                    }
                }

                Assert.That(JunctionAdvice.EstimateNow(left), Is.EqualTo(JunctionAdvice.EstimateNow(right)).Within(1e-6), control.ToString());
                JunctionAdvice a = JunctionAdvice.For(right), b = JunctionAdvice.For(left);
                Assert.That(b.Change, Is.EqualTo(a.Change), control.ToString());
                Assert.That(b.WaitAfter, Is.EqualTo(a.WaitAfter).Within(1e-6), control.ToString());
            }
        }

        [Test]
        public void EveryChangeHasItsPictureAndItsWords()
        {
            foreach (JunctionChange change in Enum.GetValues(typeof(JunctionChange)))
            {
                Assert.That(JunctionAdvice.Icon(change), Is.Not.Empty);
                Assert.That(JunctionAdvice.Describe(change), Is.Not.Empty);
            }
        }

        // ---------------------------------------------------------------- the counts

        [Test]
        public void TurnsAreCounted()
        {
            var counts = new TurnCounts(3);
            counts.Record(1);
            counts.Record(1);
            counts.Record(-1);
            counts.Record(7);
            Assert.That((counts.At(0), counts.At(1), counts.At(7)), Is.EqualTo((0, 2, 0)));
        }

        [Test]
        public void TheBusiestStretchIsMeasuredInMovementTime()
        {
            // Hours of 100 s: three of them make the 300 s window.
            int[][] vehicles = { new[] { 0, 1, 1, 10, 20, 30, 1, 1 }, new[] { 0, 0, 0, 0, 5, 1, 0, 0 } };
            var perHour = new double[2];
            Assert.That(JunctionFlows.Busiest(vehicles, 100, perHour), Is.True);
            Assert.That(perHour[0], Is.EqualTo(60 * 12).Within(1e-9));
            Assert.That(perHour[1], Is.EqualTo(6 * 12).Within(1e-9));
        }

        [Test]
        public void AJunctionJustOpenedIsMeasuredOverWhatThereIs()
        {
            int[][] vehicles = { new[] { 0, 0, 0, 4 } };
            var perHour = new double[1];
            Assert.That(JunctionFlows.Busiest(vehicles, 5, perHour), Is.True);
            Assert.That(perHour[0], Is.EqualTo(4 * 720).Within(1e-9));
            Assert.That(JunctionFlows.Busiest(new[] { new int[4] }, 5, perHour), Is.False, "nobody yet");
        }
    }
}
