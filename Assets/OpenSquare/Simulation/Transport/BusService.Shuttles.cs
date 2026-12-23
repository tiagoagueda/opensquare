using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car shuttles and the lines (#1197, docs/TRANSIT.md "Car shuttles"): a car-shuttle line takes
    /// no people on foot (they ride in their vehicles), and a coach line whose way from one stop to
    /// the next is quicker by a car shuttle (or has no road at all) drives its coaches onto the
    /// trains: the coach drives to the terminal's road gate (a short leg, <see cref="Run.ShortLeg"/>),
    /// checks in and waits with its riders aboard while the shuttle carries it, and when it has
    /// driven off at the other end goes on from that terminal's gate to its stop.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>A coach's way by car shuttle: 1 driving to the terminal, 2 checked in (queueing or aboard).</summary>
        public struct CoachShuttleLeg
        {
            public byte Phase;
            public int Shuttle;
            public byte End;
            public float2 Gate;
        }

        /// <summary>The car shuttles, for coach lines (set by <see cref="CarShuttleSystem"/>); null: none.</summary>
        public CarShuttleSystem CoachShuttles { get; set; }

        /// <summary>
        /// Whether two places are joined by a car shuttle that takes coaches (set by <see cref="CarShuttleSystem"/>), so a
        /// coach line with no road between two of its stops is not cut there (<see cref="Reachable"/>); null: none.
        /// </summary>
        public static Func<float2, float2, bool> CoachBridge { get; set; }

        // Coaches on their way by shuttle, by line number and place in the line's runs (saved by CarShuttleSaveSection).
        readonly SortedDictionary<(int line, int run), CoachShuttleLeg> m_CoachLegs = new SortedDictionary<(int, int), CoachShuttleLeg>();
        LaneLocator m_ShuttleLocator;
        TrafficSim m_ShuttleLocatorOf;

        /// <summary>Coaches on their way by shuttle (for saves).</summary>
        internal IReadOnlyDictionary<(int line, int run), CoachShuttleLeg> CoachLegs => m_CoachLegs;

        internal void RestoreCoachLegs(List<((int line, int run) coach, CoachShuttleLeg leg)> legs)
        {
            m_CoachLegs.Clear();
            foreach (((int line, int run) coach, CoachShuttleLeg leg) in legs)
            {
                m_CoachLegs[coach] = leg;
                // Checked in: it waits for the shuttle to carry it (the save's run stands at the gate).
                Run run = RunOf(coach.line, coach.run);
                if (run != null && leg.Phase == 2) run.ReadyTick = ulong.MaxValue;
            }
        }

        // Shuttle trains that left a terminal since the last take: the line, the end (0 or 1) and the headway then (#1414).
        readonly List<(int line, int end, int headway)> m_ShuttleDepartures = new List<(int, int, int)>();

        void NoteShuttleDeparture(Line line, int at)
        {
            if (CarriesVehicles(line)) m_ShuttleDepartures.Add((line.Number, line.Termini.IndexOf(at), line.HeadwayNow));
        }

        /// <summary>The shuttle trains that left a terminal since the last take (issue #1414); taken every tick by <see cref="CarShuttleSystem"/>.</summary>
        internal void TakeShuttleDepartures(List<(int line, int end, int headway)> into)
        {
            into?.AddRange(m_ShuttleDepartures);
            m_ShuttleDepartures.Clear();
        }

        Run RunOf(int lineNumber, int index)
        {
            Line line = LineByNumber(lineNumber);
            return line != null && index >= 0 && index < line.Runs.Count ? line.Runs[index] : null;
        }

        // Which train types carry road vehicles, by type id and catalogue generation.
        readonly Dictionary<string, bool> m_CarriesVehicles = new Dictionary<string, bool>();
        int m_CarriesGeneration = -1;

        /// <summary>Whether a line is a car shuttle: its trains have vehicle carriers (#1197). It takes no people on foot.</summary>
        public bool CarriesVehicles(Line line)
        {
            if (line?.Type?.Id == null || line.Travel != Core.Traffic.TravelMode.Train || line.Freight) return false;
            if (AssetCatalog.Generation != m_CarriesGeneration)
            {
                m_CarriesVehicles.Clear();
                m_CarriesGeneration = AssetCatalog.Generation;
            }

            if (!m_CarriesVehicles.TryGetValue(line.Type.Id, out bool carries))
            {
                carries = ShuttleTrain.Of(AssetCatalog.Current, line.Type) != null;
                m_CarriesVehicles[line.Type.Id] = carries;
            }

            return carries;
        }

        /// <summary>
        /// A coach leaving a stop for the next (#1197): when a car shuttle beats the road there, it
        /// sets off for the shuttle terminal's road gate instead (a short leg, as far as the gate) and
        /// true is returned, the run's bookkeeping done; false leaves the leg to the road.
        /// </summary>
        bool CoachToShuttle(Line line, Run run, int fromLane, float fromDistance, Point to, ulong tick)
        {
            if (line.Mode != TransitMode.Coach || CoachShuttles == null || run.At < 0 || fromLane < 0 || CoachShuttles.Shuttles.Lines.Count == 0) return false;
            Point from = line.Round[run.At];
            if (CoachLinks.IsEdgeKey(from.Key) || CoachLinks.IsEdgeKey(to.Key)) return false;
            (int line, int end, float2 gate)? route = CoachShuttles.CoachRoute(from.Position, to.Position, false, tick);
            if (route == null) return false;
            (int shuttle, int end, float2 gate) = route.Value;
            if (m_ShuttleLocatorOf != m_Sim || m_ShuttleLocator == null)
            {
                m_ShuttleLocator = new LaneLocator(m_Sim.Network);
                m_ShuttleLocatorOf = m_Sim;
            }

            Point at = Locate(m_ShuttleLocator, line, 0, gate, DepotReach);
            if (!at.Reachable) return false;
            int agent = AddLeg(line, run, fromLane, fromDistance, at, tick, out run.NextLane, out run.NextDistance);
            if (agent < 0) return false;
            int index = line.Runs.IndexOf(run);
            m_CoachLegs[(line.Number, index)] = new CoachShuttleLeg { Phase = 1, Shuttle = shuttle, End = (byte)end, Gate = gate };
            run.ShortLeg = true;
            run.Agent = agent;
            run.InSiding = false;
            m_ByAgent[agent] = (line, run);
            run.CameBy = -1;
            LeaveBay(run, tick);
            run.LegStart = tick;
            Stats.Legs++;
            return true;
        }

        /// <summary>
        /// A coach's leg ended at a shuttle terminal's gate (#1197): it checks in and waits for the
        /// shuttle, or, with no room after all, goes on by road. True when the arrival was such a leg.
        /// </summary>
        bool CoachAtGate(Line line, Run run, ulong tick)
        {
            if (line.Mode != TransitMode.Coach || m_CoachLegs.Count == 0) return false;
            int index = line.Runs.IndexOf(run);
            if (!m_CoachLegs.TryGetValue((line.Number, index), out CoachShuttleLeg leg) || leg.Phase != 1) return false;
            run.Lane = run.NextLane;
            run.Distance = run.NextDistance;
            run.ShortLeg = true;
            if (CoachShuttles != null && CoachShuttles.BookCoach(leg.Shuttle, leg.End, line.Number, index, tick))
            {
                leg.Phase = 2;
                m_CoachLegs[(line.Number, index)] = leg;
                run.ReadyTick = ulong.MaxValue;
            }
            else
            {
                m_CoachLegs.Remove((line.Number, index));
                run.ReadyTick = tick;
            }

            return true;
        }

        /// <summary>A coach's leg was lost on the way (#1197): it is no longer on its way by shuttle.</summary>
        void ForgetCoachLeg(Line line, Run run)
        {
            if (m_CoachLegs.Count == 0) return;
            int index = line.Runs.IndexOf(run);
            if (m_CoachLegs.Remove((line.Number, index))) CoachShuttles?.ForgetCoach(line.Number, index);
        }

        /// <summary>
        /// A coach drove off its shuttle at the other end (#1197), at that terminal's road gate
        /// (<paramref name="gate"/>; null when it was left behind where it checked in): it goes on
        /// from there to its next stop.
        /// </summary>
        public void CoachOffShuttle(int lineNumber, int index, float2? gate, ulong tick)
        {
            m_CoachLegs.Remove((lineNumber, index));
            Line line = LineByNumber(lineNumber);
            Run run = RunOf(lineNumber, index);
            if (line == null || run == null || run.Agent >= 0) return;
            if (gate is float2 g && m_Sim != null)
            {
                if (m_ShuttleLocatorOf != m_Sim || m_ShuttleLocator == null)
                {
                    m_ShuttleLocator = new LaneLocator(m_Sim.Network);
                    m_ShuttleLocatorOf = m_Sim;
                }

                Point at = Locate(m_ShuttleLocator, line, 0, g, DepotReach);
                if (at.Reachable)
                {
                    run.Lane = at.Lane;
                    run.Distance = at.Distance;
                }
            }

            run.ShortLeg = run.Lane >= 0;
            run.ReadyTick = tick;
        }
    }
}
