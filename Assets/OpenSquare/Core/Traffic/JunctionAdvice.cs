using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Control = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Core.Traffic
{
    /// <summary>The change to a junction that is suggested (issue #728).</summary>
    public enum JunctionChange : byte
    {
        None,

        /// <summary>Two roads made the main road, the others giving way.</summary>
        PriorityRoad,

        /// <summary>Traffic lights that sense the traffic.</summary>
        TrafficLights,

        /// <summary>The lights there timed afresh each cycle from the traffic.</summary>
        AdaptiveLights,

        /// <summary>A road with two or more lanes in: the inner one painted for the turn across the traffic only.</summary>
        TurnArrows,

        /// <summary>A road with one lane in rebuilt with a turning lane down its middle.</summary>
        TurnLane,

        /// <summary>The junction rebuilt as a roundabout.</summary>
        Roundabout,
    }

    /// <summary>What the advice has to say about a junction.</summary>
    public enum JunctionAdviceState : byte
    {
        /// <summary>Nothing: no junction the advice is for (a roundabout, a toll, a motorway fork, a railway).</summary>
        None,

        /// <summary>Too few vehicles counted yet.</summary>
        Watching,

        /// <summary>No change would help by enough to be worth it.</summary>
        Fine,

        /// <summary><see cref="JunctionAdvice.Change"/> would help most.</summary>
        Suggested,
    }

    /// <summary>What the advice reads of a junction: its roads, what drives through, and who goes first now.</summary>
    public sealed class JunctionAdviceInput
    {
        public sealed class Approach
        {
            /// <summary>The way the road leaves the junction, radians from +X towards +Z (anticlockwise seen from above).</summary>
            public double Angle;

            /// <summary>The side traffic keeps to on the road, where it is not the junction's (#1729).</summary>
            public TrafficSide? Side;

            /// <summary>Lanes for cars coming in, a turn pocket not counted; 0 for a road one way out.</summary>
            public int LanesIn;

            /// <summary>It has a pocket or a lane of its own for the turn across the oncoming traffic.</summary>
            public bool AcrossLane;

            /// <summary><see cref="AcrossLane"/> is one of <see cref="LanesIn"/> (painted), not a pocket beside them.</summary>
            public bool AcrossLanePainted;

            /// <summary>Its inner lane could be painted for that turn; the road could be rebuilt with a turning lane.</summary>
            public bool CanPaint, CanWiden;

            /// <summary>It has priority now; it must stop now.</summary>
            public bool Major, Stop;

            /// <summary>Under fixed-time lights: its green in a cycle, seconds.</summary>
            public double GreenSeconds;
        }

        public readonly List<Approach> Approaches = new List<Approach>();

        /// <summary>Vehicles an hour from each road to each other, [from, to].</summary>
        public double[,] Flow;

        public Control Control;
        public SignalMode Mode;

        /// <summary>Under fixed-time lights: the cycle, seconds.</summary>
        public double CycleSeconds;

        /// <summary>The side traffic keeps to, but on roads with their own (<see cref="Approach.Side"/>); the way round a ring built here.</summary>
        public TrafficSide Side = TrafficSide.Right;

        /// <summary>Vehicles the flows were counted from.</summary>
        public int Vehicles;

        /// <summary>The mean wait measured, seconds; negative when not known (the estimate stands in).</summary>
        public double MeasuredWait = -1;

        /// <summary>Whether a ring of a design fits here; null for never. Asked only when a roundabout would be worth it.</summary>
        public Func<RoundaboutSize, bool> RoundaboutFits;
    }

    /// <summary>
    /// Which change to a junction would shorten its waits most (issue #728), worked out from the
    /// traffic measured with the usual engineering models: gap acceptance for give-way and stop
    /// (HCM), an all-way stop's headways, Webster's cycle and delay for lights, and the entry
    /// capacity of a roundabout (HCM 2010). Each candidate's mean wait is estimated, and what
    /// is shown is the measured wait scaled by how the estimates compare, so an error the models
    /// make both ways cancels. An estimate: people crossing, trams and queues from the next
    /// junction are left out, and the wait measured after the change says what it did.
    /// Plain .NET, read by the junction card only; the simulation never depends on it.
    /// </summary>
    public sealed class JunctionAdvice
    {
        /// <summary>Fewer vehicles counted than this give no advice.</summary>
        public const int MinVehicles = 50;

        /// <summary>A change is worth suggesting when it saves at least this many seconds a vehicle, and this share of the wait.</summary>
        public const double MinGainSeconds = 3, MinGainShare = 0.15;

        /// <summary>No wait is estimated longer than this: beyond it the junction is simply blocked.</summary>
        public const double MaxWait = 300;

        /// <summary>What a change must save beyond one that only moves signs, seconds: works cost money, and taking lights away takes the safe crossing on foot with them.</summary>
        const double PaintHandicap = 0.5, WidenHandicap = 2, RoundaboutHandicap = 3, LightsAwayHandicap = 3;

        /// <summary>One lane at saturation, vehicles an hour (<see cref="SignalControl.SaturationTicksPerVehicle"/>).</summary>
        const double Saturation = 1800;

        /// <summary>Of those who could keep out of an unpainted inner lane where others wait to turn, the share that ends up in it all the same.</summary>
        const double StuckShare = 0.5;

        /// <summary>Lost to amber and all-red at each stage, seconds; the shortest green.</summary>
        const double LostPerStage = 5, ShortestGreen = 7;

        public JunctionAdviceState State { get; private set; }
        public JunctionChange Change { get; private set; }

        /// <summary>The road a turn lane is for; and the two roads that would be the main road (indices of <see cref="JunctionAdviceInput.Approaches"/>; -1 for none).</summary>
        public int Road { get; private set; } = -1;
        public int MainA { get; private set; } = -1;
        public int MainB { get; private set; } = -1;

        public RoundaboutSize Roundabout { get; private set; }

        /// <summary>The mean wait now and, estimated, after the change, seconds.</summary>
        public double WaitNow { get; private set; }
        public double WaitAfter { get; private set; }

        /// <summary>The suggestion for a junction.</summary>
        public static JunctionAdvice For(JunctionAdviceInput input)
        {
            var advice = new JunctionAdvice();
            if (input?.Flow == null || input.Approaches.Count < 3 || input.Control == Control.None || input.Control == Control.Roundabout ||
                input.Control == Control.TollBarrier || input.Control == Control.TollGantry)
            {
                return advice;
            }

            int into = 0;
            foreach (JunctionAdviceInput.Approach a in input.Approaches) into += a.LanesIn > 0 ? 1 : 0;
            if (into < 2) return advice; // one road splitting: nobody waits for anybody
            if (input.Vehicles < MinVehicles)
            {
                advice.State = JunctionAdviceState.Watching;
                return advice;
            }

            double now = EstimateNow(input);
            double best = double.MaxValue, bestWait = now;
            void Offer(double wait, double handicap, Action take)
            {
                if (wait + handicap >= best - 1e-9 || !WorthIt(now, wait + handicap)) return;
                best = wait + handicap;
                bestWait = wait;
                take();
            }

            void Take(JunctionChange change, int road = -1, int a = -1, int b = -1, RoundaboutSize ring = default)
            {
                advice.Change = change;
                advice.Road = road;
                advice.MainA = a;
                advice.MainB = b;
                advice.Roundabout = ring;
            }

            int n = input.Approaches.Count;

            // Signs only: a main road, unless some road is too wide to cross without lights.
            bool wide = false;
            foreach (JunctionAdviceInput.Approach a in input.Approaches) wide |= a.LanesIn > 2;
            for (int a = 0; a < n && !wide; a++)
            {
                for (int b = a + 1; b < n; b++)
                {
                    if (input.Approaches[a].LanesIn + input.Approaches[b].LanesIn == 0 || IsMainPair(input, a, b)) continue;
                    int first = a, second = b;
                    Offer(Priority(input, i => i == first || i == second, _ => false), input.Control == Control.Signal ? LightsAwayHandicap : 0, () => Take(JunctionChange.PriorityRoad, a: first, b: second));
                }
            }

            // Lights, or the ones there timed by the traffic.
            if (input.Control != Control.Signal)
            {
                Offer(Signals(input, SignalMode.Actuated), 0, () => Take(JunctionChange.TrafficLights));
            }
            else if (input.Mode == SignalMode.FixedTime)
            {
                Offer(Signals(input, SignalMode.Adaptive), 0, () => Take(JunctionChange.AdaptiveLights));
            }

            // A lane for the turn across the oncoming traffic, on one road, everything else as it is.
            for (int i = 0; i < n; i++)
            {
                JunctionAdviceInput.Approach a = input.Approaches[i];
                if (a.AcrossLane || (!a.CanPaint && !a.CanWiden) || AcrossFlow(input, i) <= 0) continue;
                int road = i;
                (bool lane, bool painted) = (a.AcrossLane, a.AcrossLanePainted);
                a.AcrossLane = true;
                a.AcrossLanePainted = a.CanPaint;
                double wait = EstimateNow(input);
                (a.AcrossLane, a.AcrossLanePainted) = (lane, painted);
                Offer(wait, a.CanPaint ? PaintHandicap : WidenHandicap, () => Take(a.CanPaint ? JunctionChange.TurnArrows : JunctionChange.TurnLane, road));
            }

            // A ring, the smallest that does it: asked last, as finding whether one fits takes longest.
            if (input.RoundaboutFits != null)
            {
                foreach (RoundaboutSize[] sizes in s_Rings)
                {
                    double wait = Ring(input, RoundaboutDesign.Spec(sizes[0]).RingLanes);
                    if (wait + RoundaboutHandicap >= best || !WorthIt(now, wait + RoundaboutHandicap)) continue;
                    if (advice.Change == JunctionChange.Roundabout && bestWait - wait < MinGainSeconds) continue; // the smaller one does nearly as well
                    foreach (RoundaboutSize size in sizes)
                    {
                        if (!input.RoundaboutFits(size)) continue;
                        Offer(wait, RoundaboutHandicap, () => Take(JunctionChange.Roundabout, ring: size));
                        break;
                    }
                }
            }

            advice.WaitNow = input.MeasuredWait >= 0 ? input.MeasuredWait : now;
            advice.WaitAfter = now > 1e-6 ? advice.WaitNow * Math.Min(1, bestWait / now) : advice.WaitNow;
            if (advice.Change == JunctionChange.None || !WorthIt(advice.WaitNow, advice.WaitAfter))
            {
                Take(JunctionChange.None);
                advice.WaitAfter = advice.WaitNow;
                advice.State = JunctionAdviceState.Fine;
                return advice;
            }

            advice.State = JunctionAdviceState.Suggested;
            return advice;
        }

        static readonly RoundaboutSize[][] s_Rings =
        {
            new[] { RoundaboutSize.Compact, RoundaboutSize.SingleLane },
            new[] { RoundaboutSize.Turbo, RoundaboutSize.TwoLane },
        };

        static bool WorthIt(double before, double after) => before - after >= Math.Max(MinGainSeconds, before * MinGainShare);

        static bool IsMainPair(JunctionAdviceInput input, int a, int b)
        {
            if (input.Control != Control.Priority) return false;
            for (int i = 0; i < input.Approaches.Count; i++)
            {
                if (input.Approaches[i].Major != (i == a || i == b)) return false;
            }

            return true;
        }

        // ---------------------------------------------------------------- the models

        /// <summary>The mean wait estimated with the junction as it is, seconds a vehicle.</summary>
        public static double EstimateNow(JunctionAdviceInput input) => input.Control switch
        {
            Control.Priority => Priority(input, i => input.Approaches[i].Major, i => input.Approaches[i].Stop),
            Control.Signal => Signals(input, input.Mode, input.Mode == SignalMode.FixedTime && input.CycleSeconds > 0),
            Control.AllWayStop => TakingTurns(input, 3.9),
            _ => TakingTurns(input, 2.4), // no signs: as a stop on every road, without the stop
        };

        /// <summary>Give-way and stop signs: each movement takes the gaps in the traffic that goes before it (HCM's critical gaps and follow-up times).</summary>
        static double Priority(JunctionAdviceInput input, Func<int, bool> major, Func<int, bool> stop)
        {
            int n = input.Approaches.Count;

            // 1: the main road straight on and off it; 2: across it; 3: the others in; 4: the others across.
            int Level(int from, int to) => (major(from) ? 1 : 3) + (Turning(input, from, to) == Way.Across ? 1 : 0);
            return Mean(input, i =>
            {
                double across = 0, acrossUse = 0, rest = 0, restUse = 0;
                int levels = 0;
                for (int j = 0; j < n; j++)
                {
                    double flow = input.Flow[i, j];
                    if (flow <= 0 || j == i) continue;
                    int level = Level(i, j);
                    levels = Math.Max(levels, level);
                    double capacity = Saturation;
                    if (level > 1)
                    {
                        double before = 0;
                        for (int k = 0; k < n; k++)
                        {
                            for (int l = 0; l < n; l++)
                            {
                                if (k != l && input.Flow[k, l] > 0 && Level(k, l) < level && Crosses(input, i, j, k, l)) before += input.Flow[k, l];
                            }
                        }

                        Way way = Turning(input, i, j);
                        (double gap, double follow) = level == 2 ? (4.1, 2.2) : way == Way.Near ? (6.2, 3.3) : way == Way.Straight ? (6.5, 4.0) : (7.1, 3.5);
                        capacity = Gaps(before, gap, follow);
                    }

                    if (Turning(input, i, j) == Way.Across)
                    {
                        across += flow;
                        acrossUse += flow / capacity;
                    }
                    else
                    {
                        rest += flow;
                        restUse += flow / capacity;
                    }
                }

                // Someone on the main road with a free way waits for nobody, only behind one who turns across.
                double extra = stop(i) ? 2 : 0;
                double free = levels <= 2 ? 3600 / Saturation : 0;
                return Lanes(input.Approaches[i], across, acrossUse, rest, restUse, (flow, use, lanes, turning) =>
                    Math.Max(0, Queue(flow, lanes * flow / use) - (turning ? 0 : free)) + extra);
            });
        }

        /// <summary>
        /// Everyone in turn, as at a stop on every road: the more of the other roads have someone waiting, the longer
        /// between two vehicles from one (after HCM's saturation headways, <paramref name="alone"/> seconds with nobody else there).
        /// </summary>
        static double TakingTurns(JunctionAdviceInput input, double alone)
        {
            int n = input.Approaches.Count;
            var flow = new double[n];
            var busy = new double[n];
            var headway = new double[n];
            for (int i = 0; i < n; i++)
            {
                flow[i] = FlowIn(input, i);
                headway[i] = alone;
            }

            for (int round = 0; round < 20; round++)
            {
                for (int i = 0; i < n; i++) busy[i] = Math.Min(1, flow[i] * headway[i] / 3600 / Side(i));
                for (int i = 0; i < n; i++)
                {
                    headway[i] = alone;
                    for (int k = 0; k < n; k++)
                    {
                        if (k != i) headway[i] += busy[k] * (Opposite(input, i, k) ? 0.8 : 2.0);
                    }
                }
            }

            return Mean(input, i => Queue(flow[i], 3600 * Side(i) / headway[i]));

            // A second lane in helps little: its drivers wait for the same turn, and look out for more others.
            double Side(int i) => 1 + 0.3 * (Math.Max(1, input.Approaches[i].LanesIn) - 1);
        }

        /// <summary>
        /// Lights: opposite roads go together, their turns across filtering through the oncoming traffic. With
        /// <paramref name="asTimed"/> the greens are the junction's own; else Webster's cycle and splits.
        /// </summary>
        static double Signals(JunctionAdviceInput input, SignalMode mode, bool asTimed = false)
        {
            int n = input.Approaches.Count;
            var stage = new int[n];
            for (int i = 0; i < n; i++) stage[i] = -1;
            int stages = 0;
            for (int i = 0; i < n; i++)
            {
                if (stage[i] >= 0 || input.Approaches[i].LanesIn == 0) continue;
                stage[i] = stages;
                for (int k = i + 1; k < n; k++)
                {
                    if (stage[k] >= 0 || input.Approaches[k].LanesIn == 0 || !Opposite(input, i, k)) continue;
                    stage[k] = stages;
                    break;
                }

                stages++;
            }

            if (stages == 0) return 0;
            double cycle = asTimed ? input.CycleSeconds : stages * 30.0;
            var green = new double[n];
            for (int i = 0; i < n; i++) green[i] = asTimed ? Math.Max(1, input.Approaches[i].GreenSeconds) : 25;

            // What each road's lanes can let through depends on the greens, and they on that: a few rounds settle it.
            for (int round = 0; round < 6 && !asTimed; round++)
            {
                var ratio = new double[stages];
                for (int i = 0; i < n; i++)
                {
                    if (stage[i] >= 0) ratio[stage[i]] = Math.Max(ratio[stage[i]], Demand(i));
                }

                double sum = 0;
                foreach (double r in ratio) sum += r;
                double lost = stages * LostPerStage;
                double wanted = Math.Clamp((1.5 * lost + 5) / (1 - Math.Min(0.9, sum)), stages * (LostPerStage + ShortestGreen), 120);
                var share = new double[stages];
                cycle = lost;
                for (int s = 0; s < stages; s++)
                {
                    share[s] = Math.Max(ShortestGreen, sum > 0 ? (wanted - lost) * ratio[s] / sum : (wanted - lost) / stages);
                    cycle += share[s];
                }

                for (int i = 0; i < n; i++)
                {
                    if (stage[i] >= 0) green[i] = share[stage[i]];
                }
            }

            double random = mode == SignalMode.FixedTime ? 0.5 : mode == SignalMode.Adaptive ? 0.3 : 0.2;
            return Mean(input, i =>
            {
                (double across, double acrossUse, double rest, double restUse) = Use(i);
                return Lanes(input.Approaches[i], across, acrossUse, rest, restUse, (flow, use, lanes, _) =>
                {
                    double g = Math.Min(1, green[i] / cycle), capacity = lanes * flow / use * g, x = flow / capacity;
                    double even = 0.5 * cycle * (1 - g) * (1 - g) / (1 - Math.Min(1, x) * g);
                    return even + 225 * (x - 1 + Math.Sqrt((x - 1) * (x - 1) + 8 * random * x / (capacity * 0.25)));
                });
            });

            // The greatest share of saturation any of a road's lanes needs.
            double Demand(int i)
            {
                (double across, double acrossUse, double rest, double restUse) = Use(i);
                double most = 0;
                Lanes(input.Approaches[i], across, acrossUse, rest, restUse, (flow, use, lanes, _) =>
                {
                    most = Math.Max(most, use / lanes);
                    return 0;
                });
                return most;
            }

            // Vehicles an hour across and otherwise, and the green lane-hours they need.
            (double across, double acrossUse, double rest, double restUse) Use(int i)
            {
                double across = 0, acrossUse = 0, rest = 0, restUse = 0;
                for (int j = 0; j < n; j++)
                {
                    double flow = input.Flow[i, j];
                    if (flow <= 0 || j == i) continue;
                    if (Turning(input, i, j) != Way.Across)
                    {
                        rest += flow;
                        restUse += flow / Saturation;
                        continue;
                    }

                    double oncoming = 0;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == i || stage[k] != stage[i]) continue;
                        for (int l = 0; l < n; l++)
                        {
                            if (l != k && input.Flow[k, l] > 0 && Turning(input, k, l) != Way.Across && Crosses(input, i, j, k, l)) oncoming += input.Flow[k, l];
                        }
                    }

                    // Oncoming traffic is squeezed into its green; one or two get round as it ends.
                    double through = Math.Min(Saturation, Gaps(oncoming * cycle / green[i], 4.5, 2.5) + 1.5 * 3600 / green[i]);
                    across += flow;
                    acrossUse += flow / through;
                }

                return (across, acrossUse, rest, restUse);
            }
        }

        /// <summary>A ring: each entry takes the gaps in the traffic going round past it (HCM 2010's entry capacity).</summary>
        static double Ring(JunctionAdviceInput input, int ringLanes)
        {
            int n = input.Approaches.Count;
            return Mean(input, i =>
            {
                double round = 0;
                for (int k = 0; k < n; k++)
                {
                    for (int l = 0; l < n; l++)
                    {
                        if (k == l || k == i || l == i) continue;
                        bool past = input.Side == TrafficSide.Right
                            ? Between(input.Approaches[k].Angle, input.Approaches[i].Angle, input.Approaches[l].Angle)
                            : Between(input.Approaches[l].Angle, input.Approaches[i].Angle, input.Approaches[k].Angle);
                        if (past) round += input.Flow[k, l];
                    }
                }

                int lanes = Math.Clamp(input.Approaches[i].LanesIn, 1, ringLanes);
                return Queue(FlowIn(input, i), 1130 * lanes * Math.Exp(-(ringLanes > 1 ? 0.0007 : 0.001) * round));
            });
        }

        // ---------------------------------------------------------------- parts

        /// <summary>The mean wait over every vehicle, given each road's; no road's past <see cref="MaxWait"/>.</summary>
        static double Mean(JunctionAdviceInput input, Func<int, double> wait)
        {
            double sum = 0, all = 0;
            for (int i = 0; i < input.Approaches.Count; i++)
            {
                double flow = FlowIn(input, i);
                if (flow <= 0) continue;
                all += flow;
                sum += flow * Math.Clamp(wait(i), 0, MaxWait);
            }

            return all > 0 ? sum / all : 0;
        }

        /// <summary>
        /// A road's mean wait from those of its lanes: with a lane of its own for the turn across, those who turn wait there
        /// and the rest beside them; without one, everyone behind everyone, or on a road of several lanes the inner one holds
        /// those who turn and some of the rest stuck behind them (<see cref="StuckShare"/>). <paramref name="wait"/> takes the vehicles an hour, the lane-hours
        /// they use, the lanes, and whether they turn across.
        /// </summary>
        static double Lanes(JunctionAdviceInput.Approach a, double across, double acrossUse, double rest, double restUse, Func<double, double, int, bool, double> wait)
        {
            if (across + rest <= 0) return 0;
            int lanes = Math.Max(1, a.LanesIn);
            if (!a.AcrossLane && lanes > 1 && across > 0 && rest > 0)
            {
                double evenly = (acrossUse + restUse) / lanes - acrossUse;
                double stuck = Math.Max(evenly, StuckShare * restUse / lanes) / restUse, inner = across + rest * stuck, outer = rest - rest * stuck;
                return (inner * Math.Min(MaxWait, wait(inner, acrossUse + restUse * stuck, 1, false)) +
                        outer * Math.Min(MaxWait, wait(outer, restUse - restUse * stuck, lanes - 1, false))) / (across + rest);
            }

            if (!a.AcrossLane || across <= 0 || rest <= 0)
            {
                bool alone = rest <= 0;
                return wait(across + rest, acrossUse + restUse, alone && a.AcrossLane ? 1 : lanes, alone);
            }

            int others = a.AcrossLanePainted ? Math.Max(1, lanes - 1) : lanes;
            return (across * Math.Min(MaxWait, wait(across, acrossUse, 1, true)) + rest * Math.Min(MaxWait, wait(rest, restUse, others, false))) / (across + rest);
        }

        /// <summary>Vehicles an hour that find a gap of <paramref name="gap"/> seconds in <paramref name="flow"/>, each next one <paramref name="follow"/> behind (HCM).</summary>
        static double Gaps(double flow, double gap, double follow) =>
            flow < 1 ? Math.Min(Saturation, 3600 / follow) : Math.Max(1, flow * Math.Exp(-flow * gap / 3600) / (1 - Math.Exp(-flow * follow / 3600)));

        /// <summary>The mean wait at a line that lets <paramref name="capacity"/> an hour through, its turn included, over a quarter of an hour (HCM's control delay).</summary>
        static double Queue(double flow, double capacity)
        {
            double x = flow / capacity;
            return Math.Min(MaxWait, 3600 / capacity + 225 * (x - 1 + Math.Sqrt((x - 1) * (x - 1) + 3600 / capacity * x / 112.5)));
        }

        static double FlowIn(JunctionAdviceInput input, int i)
        {
            double sum = 0;
            for (int j = 0; j < input.Approaches.Count; j++)
            {
                if (j != i) sum += input.Flow[i, j];
            }

            return sum;
        }

        static double AcrossFlow(JunctionAdviceInput input, int i)
        {
            double sum = 0, rest = 0;
            for (int j = 0; j < input.Approaches.Count; j++)
            {
                if (j == i) continue;
                if (Turning(input, i, j) == Way.Across) sum += input.Flow[i, j];
                else rest += input.Flow[i, j];
            }

            return rest > 0 ? sum : 0; // with nobody going another way there is nobody to take out of the queue
        }

        /// <summary>Which way a driver goes from one road to another: straight, off on the near side, or across the oncoming traffic.</summary>
        public enum Way : byte
        {
            Straight,
            Near,
            Across,
        }

        public static Way Turning(JunctionAdviceInput input, int from, int to)
        {
            double left = Wrap(input.Approaches[to].Angle - input.Approaches[from].Angle - Math.PI); // to the left, seen by the driver
            if (left > Math.PI) left -= 2 * Math.PI;
            if (Math.Abs(left) < Math.PI / 4) return Way.Straight;
            return left > 0 == (SideOf(input, from) == TrafficSide.Right) ? Way.Across : Way.Near;
        }

        /// <summary>The side traffic keeps to on one of the roads (#1729).</summary>
        static TrafficSide SideOf(JunctionAdviceInput input, int road) => input.Approaches[road].Side ?? input.Side;

        static bool Opposite(JunctionAdviceInput input, int a, int b) => Turning(input, a, b) == Way.Straight;

        /// <summary>Whether two ways through the junction cross or run into one road: roads come in on the side traffic keeps to, and go out beside it.</summary>
        static bool Crosses(JunctionAdviceInput input, int from, int to, int otherFrom, int otherTo)
        {
            if (from == otherFrom) return false;
            if (to == otherTo) return true;
            const double beside = 0.02;
            double In(int road) => input.Approaches[road].Angle + (SideOf(input, road) == TrafficSide.Right ? beside : -beside);
            double Out(int road) => input.Approaches[road].Angle - (SideOf(input, road) == TrafficSide.Right ? beside : -beside);
            double a = In(from), b = Out(to);
            return Between(a, In(otherFrom), b) != Between(a, Out(otherTo), b);
        }

        /// <summary>Whether going anticlockwise from <paramref name="a"/> one meets <paramref name="x"/> before <paramref name="b"/>.</summary>
        static bool Between(double a, double x, double b) => Wrap(x - a) < Wrap(b - a);

        static double Wrap(double angle)
        {
            double a = angle % (2 * Math.PI);
            return a < 0 ? a + 2 * Math.PI : a;
        }

        // ---------------------------------------------------------------- words and pictures

        /// <summary>The change's pictogram (Lucide).</summary>
        public static string Icon(JunctionChange change) => change switch
        {
            JunctionChange.PriorityRoad => "diamond",
            JunctionChange.TrafficLights => "ellipsis-vertical",
            JunctionChange.AdaptiveLights => "refresh-ccw-dot",
            JunctionChange.TurnArrows => "arrow-up-right",
            JunctionChange.TurnLane => "arrow-left-right",
            JunctionChange.Roundabout => "circle-dot",
            _ => "circle-check",
        };

        /// <summary>What the change does, English (marked for translation): its tooltip.</summary>
        public static string Describe(JunctionChange change) => change switch
        {
            JunctionChange.PriorityRoad => Translations.Mark("Make the busiest way through the priority road; the other roads give way"),
            JunctionChange.TrafficLights => Translations.Mark("Put up traffic lights that sense the traffic"),
            JunctionChange.AdaptiveLights => Translations.Mark("Let the traffic lights time themselves by the traffic"),
            JunctionChange.TurnArrows => Translations.Mark("Paint the inner lane for those turning across the oncoming traffic"),
            JunctionChange.TurnLane => Translations.Mark("Rebuild the road with a lane in the middle for those turning across the oncoming traffic"),
            JunctionChange.Roundabout => Translations.Mark("Rebuild the junction as a roundabout"),
            _ => Translations.Mark("No change here would shorten the waits much"),
        };
    }
}
