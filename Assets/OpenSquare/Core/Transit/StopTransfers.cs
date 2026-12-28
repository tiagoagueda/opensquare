using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>A line calling at a stop (or a stop beside it), with its headway now, seconds (0: not running).</summary>
    public struct StopLine
    {
        public int Line;
        public int HeadwaySeconds;
    }

    /// <summary>A stop near the one asked about: where it is, the walk to its platforms from underground, and the lines calling there.</summary>
    public struct NearbyStop
    {
        public float X, Z;

        /// <summary>Seconds up or down between its platforms and the street, 0 above ground.</summary>
        public float InsideSeconds;

        /// <summary>A drawn station's walk graph, for its ticket gates (<see cref="StationWalk.GateSecondsInto"/>, #1613); null for any other stop.</summary>
        public StationWalk Walk;

        /// <summary>It is in the same multimodal hub as the stop asked about (<see cref="TransitHubs"/>): the change passes no gate.</summary>
        public bool SameHub;

        public List<StopLine> Lines;
    }

    /// <summary>One way to change at a stop (<see cref="StopTransfers"/>).</summary>
    public struct TransferOption
    {
        public int Line;

        /// <summary>0 when the line calls at the very stop, else the walk to the nearest stop it calls at, seconds.</summary>
        public float WalkSeconds;

        /// <summary>Walk to that stop, metres (straight line); 0 on the same stop.</summary>
        public float WalkMetres;

        /// <summary>The part of <see cref="WalkSeconds"/> spent on stairs, escalators and gates from and to the platforms, seconds (issues #722, #1613); 0 between two stops on the street.</summary>
        public float StairSeconds;

        /// <summary>The wait for it once there: half its headway, seconds; -1 while it does not run.</summary>
        public float WaitSeconds;

        /// <summary>Walk and wait, seconds; -1 while the line does not run.</summary>
        public float TotalSeconds => WaitSeconds < 0 ? -1f : WalkSeconds + WaitSeconds;
    }

    /// <summary>
    /// What a stop's card shows about changing (issue #722): the wait for each line
    /// that calls there (half its headway, as the journey planner expects) and, for
    /// the lines at stops within a change walk, how far and how long it takes to
    /// walk to them and then wait. The same distances and walking pace the journey
    /// planner uses, and the same seconds at ticket gates as the riders' routes
    /// (<see cref="StationWalk.GateSecondsInto"/>), so the card and the passengers agree.
    /// </summary>
    public static class StopTransfers
    {
        /// <summary>A line's expected wait for a rider arriving at random, seconds: half its headway; -1 while it does not run.</summary>
        public static float ExpectedWaitSeconds(int headwaySeconds) => headwaySeconds <= 0 ? -1f : headwaySeconds / 2f;

        /// <summary>
        /// The ways to change from a stop at (<paramref name="x"/>, <paramref name="z"/>) calling the
        /// <paramref name="here"/> lines: the lines calling there first (no walk), then every other
        /// line at a <paramref name="near"/> stop within <see cref="JourneyPlanner.TransferWalkMetres"/>, by the
        /// nearest stop that has it. Quickest first (lines that do not run last), ties by line number.
        /// </summary>
        public static List<TransferOption> Options(float x, float z, IReadOnlyList<StopLine> here, IReadOnlyList<NearbyStop> near, float insideSeconds = 0f)
        {
            var best = new Dictionary<int, TransferOption>();
            if (here != null)
            {
                foreach (StopLine l in here)
                {
                    best[l.Line] = new TransferOption { Line = l.Line, WaitSeconds = ExpectedWaitSeconds(l.HeadwaySeconds) };
                }
            }

            if (near != null)
            {
                foreach (NearbyStop s in near)
                {
                    if (s.Lines == null)
                    {
                        continue;
                    }

                    float dx = s.X - x, dz = s.Z - z;
                    float metres = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (metres > JourneyPlanner.TransferWalkMetres)
                    {
                        continue;
                    }

                    float inside = insideSeconds + s.InsideSeconds + StationWalk.GateSecondsInto(s.Walk, s.SameHub);
                    float walk = JourneyPlanner.WalkSeconds(metres) + inside;
                    foreach (StopLine l in s.Lines)
                    {
                        var option = new TransferOption { Line = l.Line, WalkSeconds = walk, WalkMetres = metres, StairSeconds = inside, WaitSeconds = ExpectedWaitSeconds(l.HeadwaySeconds) };
                        if (!best.TryGetValue(l.Line, out TransferOption known) || (known.WalkSeconds > 0f && walk < known.WalkSeconds))
                        {
                            best[l.Line] = option;
                        }
                    }
                }
            }

            var list = new List<TransferOption>(best.Values);
            list.Sort(Compare);
            return list;
        }

        /// <summary>Quickest first; lines that do not run after those that do; then by line number.</summary>
        public static int Compare(TransferOption a, TransferOption b)
        {
            bool ar = a.WaitSeconds >= 0, br = b.WaitSeconds >= 0;
            if (ar != br)
            {
                return ar ? -1 : 1;
            }

            int c = a.TotalSeconds.CompareTo(b.TotalSeconds);
            return c != 0 ? c : a.Line.CompareTo(b.Line);
        }
    }
}
