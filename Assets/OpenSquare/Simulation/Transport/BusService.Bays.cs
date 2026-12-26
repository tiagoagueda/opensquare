using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Stops with several bays, and bays off the carriageway (#194; see
    /// docs/TRANSIT.md, "Stops and bays"). A bus pulls in at a stop only when
    /// one of its bays is free (<see cref="StopBerths"/>); otherwise it waits
    /// behind, doors shut, and the first to come is let in first when a bus
    /// leaves. Kerbside bays are per side of the street (by the lane the bus
    /// stands on); off-street ones, in a lay-by or an interchange, are shared by
    /// buses from either way, and a bus leaving them waits for a gap to pull
    /// out. Buses and trolleybuses, and trams at a drawn stop's berths: elsewhere
    /// trams keep to their track, and trains to their blocks. Stops the game gave
    /// no bays for take any number. A vehicle out of service at its terminus, or of
    /// a suspended line, leaves its bay to the others while it stands there, and
    /// sets off again without one.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>Off-street bays are shared by both ways: the side a bus stands on there.</summary>
        const long BothSides = long.MaxValue;

        readonly Dictionary<long, StopBerths> m_Berths = new Dictionary<long, StopBerths>();
        readonly List<(ulong since, int line, int run)> m_WaitingOrder = new List<(ulong, int, int)>();
        readonly List<int> m_TakenBays = new List<int>();

        /// <summary>The bays of every stop, by key (the stops' persistent ids). Set before <see cref="Rebuild"/>; stops left out take any number of buses.</summary>
        public void SetBerths(IEnumerable<KeyValuePair<long, StopBerths>> berths)
        {
            m_Berths.Clear();
            m_HasRows = false;
            if (berths == null)
            {
                return;
            }

            foreach (KeyValuePair<long, StopBerths> b in berths)
            {
                m_Berths[b.Key] = b.Value;
                m_HasRows |= b.Value.OneRow;
            }
        }

        /// <summary>The bays of the stop with this key.</summary>
        public StopBerths BerthsOf(long key) => m_Berths.TryGetValue(key, out StopBerths b) ? b : StopBerths.Unlimited;

        /// <summary>
        /// Whether a line's vehicles use the bays of the stop with this key: buses and trolleybuses (and coaches) at every
        /// stop, trams at a drawn street stop's berths (#1401, C8, <see cref="StopBerths.ForTrams"/>), not trains.
        /// </summary>
        bool UsesBays(Line line, long key) => line.Travel == TravelMode.Bus || (line.Travel == TravelMode.Tram && BerthsOf(key).ForTrams);

        /// <summary>Buses standing in a bay at a stop now (both sides of the street), and buses waiting for one.</summary>
        public (int standing, int waiting) AtStop(long key)
        {
            int standing = 0, waiting = 0;
            foreach (Line l in m_Lines)
            {
                foreach (Run r in l.Runs)
                {
                    if (r.WaitingForBay && r.At >= 0 && r.At < l.Round.Count && l.Round[r.At].Key == key) waiting++;
                    else if (r.Bay >= 0 && r.BayStop == key) standing++;
                }
            }

            return (standing, waiting);
        }

        /// <summary>
        /// Metres back from where a standing bus is drawn: its bay in the row,
        /// or its place in the queue behind them (display only). In one row (#1611) a vehicle in its
        /// berth stands where it stopped: 0, but for one of an older game, known by the stop's front.
        /// </summary>
        public float StandBack(Line line, Run run)
        {
            if (run.At < 0 || run.At >= line.Round.Count || !UsesBays(line, line.Round[run.At].Key))
            {
                return 0f;
            }

            StopBerths b = BerthsOf(line.Round[run.At].Key);
            if (!b.Limited)
            {
                return 0f;
            }

            if (!run.WaitingForBay && b.OneRow && !(math.abs(run.Distance - FrontAt(line, run.At, run.Lane)) < 1f))
            {
                return 0f;
            }

            if (!run.WaitingForBay)
            {
                return run.Bay >= 0 ? b.BackOf(run.Bay, 0, line.Profile.Length) : 0f;
            }

            // Its place in the queue: buses waiting at the same stop and side that came before it.
            int ahead = 0;
            long key = line.Round[run.At].Key, side = SideOf(b, run.Lane);
            foreach (Line l in m_Lines)
            {
                for (int i = 0; i < l.Runs.Count; i++)
                {
                    Run r = l.Runs[i];
                    if (r == run || !r.WaitingForBay || r.At < 0 || r.At >= l.Round.Count || l.Round[r.At].Key != key || SideOf(b, r.Lane) != side) continue;
                    if (StopBerths.CompareWaiting((r.BaySince, l.Number, i), (run.BaySince, line.Number, line.Runs.IndexOf(run))) < 0) ahead++;
                }
            }

            return b.BackOf(-1, ahead, line.Profile.Length);
        }

        /// <summary>Trams and buses at one stop share its row whatever lane they came by (#1568).</summary>
        long SideOf(StopBerths b, int lane) => b.OffStreet || b.OneRow ? BothSides : LaneKeyOf(lane);

        /// <summary>
        /// Whether a vehicle ready to go waits for one standing ahead of it in one row of berths (#1568), or that has left its
        /// berth but finds no gap to pull out into: it cannot pass it. Not for ever: one laying over longer than
        /// <see cref="CapeWaitSeconds"/> after its doors shut is no longer waited for, as by the cars.
        /// </summary>
        bool WaitsBehind(Line line, Run run, ulong tick)
        {
            if (run.Bay < 0 || !BerthsOf(run.BayStop).OneRow || !InRow(line, run, run.BayStop, tick, out int lane, out float front)) return false;
            foreach (Line l in m_Lines)
            {
                foreach (Run r in l.Runs)
                {
                    if (r == run || tick >= WaitedForUntil(r) || !InRow(l, r, run.BayStop, tick, out int on, out float at)) continue;
                    if (OnLane(lane, on, at) > front + 0.1f) return true;
                }
            }

            return false;
        }

        /// <summary>A bus reaches a place of its round: into a free bay and serve it, or wait for one.</summary>
        void Arrive(Line line, Run run, int index, ulong tick, int hour)
        {
            if (TakeBay(line, run, index, tick))
            {
                Call(line, run, index, tick, hour);
                return;
            }

            // Every bay taken: it waits behind, doors shut, until AdmitWaiting lets it in.
            float front = BerthsOf(line.Round[index].Key).OneRow ? FrontAt(line, index, run.Lane) : float.NaN;
            if (!float.IsNaN(front)) run.Distance = front; // its place in the queue is counted from there
            run.WaitingForBay = true;
            run.BaySince = tick;
            run.ArrivedTick = tick;
            run.DwellSeconds = 0f;
            run.ReadyTick = ulong.MaxValue;
            Stats.BayWaits++;
        }

        /// <summary>Serves the stop from the bay it has, and from an off-street bay waits for a gap to pull out after.</summary>
        void Call(Line line, Run run, int index, ulong tick, int hour)
        {
            Serve(line, run, index, tick, hour);
            if (run.Bay >= 0 && BerthsOf(run.BayStop).OffStreet)
            {
                run.ReadyTick += (ulong)math.ceil(StopBerths.PullOutSeconds * SimConstants.TicksPerSecond);
                run.DwellSeconds += StopBerths.PullOutSeconds;
            }

            run.RestedTick = run.ReadyTick;
        }

        /// <summary>A free bay for the bus at a place of its round; true when it has one (or the stop takes any number).</summary>
        bool TakeBay(Line line, Run run, int index, ulong tick)
        {
            run.Bay = -1;
            if (index < 0 || index >= line.Round.Count || !UsesBays(line, line.Round[index].Key))
            {
                return true;
            }

            long key = line.Round[index].Key;
            StopBerths b = BerthsOf(key);
            if (!b.Limited)
            {
                return true;
            }

            long side = SideOf(b, run.Lane);
            int bay;
            if (b.OneRow && run.Lane >= 0)
            {
                // Behind the last one standing there, where there is room for it (#1611): BusService.Row.cs.
                float place = run.Distance;
                if (!RowBerth(line, run, index, run.Lane, tick, ref place, out bay, out _)) return false;
                run.Distance = place;
            }
            else
            {
                m_TakenBays.Clear();
                foreach (Line l in m_Lines)
                {
                    foreach (Run r in l.Runs)
                    {
                        if (r != run && r.Bay >= 0 && r.BayStop == key && (b.OneRow || r.BaySide == side)) m_TakenBays.Add(r.Bay);
                    }
                }

                bay = b.NextBay(m_TakenBays);
                if (bay < 0)
                {
                    return false;
                }
            }

            run.Bay = bay;
            run.BayStop = key;
            run.BaySide = side;
            return true;
        }

        /// <summary>A bus sets off: its bay is free for the next. The time it stood in the traffic lane (a kerbside bay) is counted.</summary>
        void LeaveBay(Run run, ulong tick)
        {
            if (run.Bay < 0)
            {
                return;
            }

            if (!BerthsOf(run.BayStop).OffStreet && tick > run.ArrivedTick)
            {
                Stats.StreetSeconds += (tick - run.ArrivedTick) / (double)SimConstants.TicksPerSecond;
            }

            run.Bay = -1;
        }

        /// <summary>
        /// Whether a vehicle of a suspended line stands in a bay with its rest over, only waiting for its departure: it
        /// leaves the bay to other lines now, not at the time its headway gave.
        /// </summary>
        static bool RestsSuspended(Line line, Run run, ulong tick) => line.Suspended && run.Bay >= 0 && run.RestedTick <= tick;

        /// <summary>Lets buses waiting for a bay in as bays come free, first come first served, and serves their stop.</summary>
        void AdmitWaiting(ulong tick, int hour)
        {
            m_WaitingOrder.Clear();
            for (int l = 0; l < m_Lines.Count; l++)
            {
                Line line = m_Lines[l];
                for (int i = 0; i < line.Runs.Count; i++)
                {
                    if (line.Runs[i].WaitingForBay) m_WaitingOrder.Add((line.Runs[i].BaySince, l, i));
                }
            }

            if (m_WaitingOrder.Count == 0)
            {
                return;
            }

            // By who came first, then line number and place in the line (the list holds line indices: sort by number).
            m_WaitingOrder.Sort((a, b) => StopBerths.CompareWaiting((a.since, m_Lines[a.line].Number, a.run), (b.since, m_Lines[b.line].Number, b.run)));
            foreach ((ulong since, int l, int i) in m_WaitingOrder)
            {
                Line line = m_Lines[l];
                Run run = line.Runs[i];
                if (run.At < 0 || run.At >= line.Round.Count)
                {
                    run.WaitingForBay = false;
                    run.ReadyTick = tick;
                    continue;
                }

                if (!TakeBay(line, run, run.At, tick))
                {
                    continue;
                }

                run.WaitingForBay = false;
                float waited = (tick - since) / (float)SimConstants.TicksPerSecond;
                Stats.BayWaitSeconds += waited;
                Stats.StreetSeconds += waited;
                Call(line, run, run.At, tick, hour);

                // The wait counts in the time from this stop to the next, as the dwell does.
                run.DwellSeconds += waited;
            }
        }

        /// <summary>Writes each vehicle's bay and wait, and the totals, for a save (after the single-track working, so older saves still read).</summary>
        void WriteBays(System.IO.BinaryWriter b)
        {
            b.Write(Stats.BayWaits);
            b.Write(Stats.BayWaitSeconds);
            b.Write(Stats.StreetSeconds);
            foreach (Line line in m_Lines)
            {
                foreach (Run run in line.Runs)
                {
                    b.Write(run.Bay);
                    b.Write(run.BayStop);
                    b.Write(run.BaySide);
                    b.Write(run.WaitingForBay);
                    b.Write(run.BaySince);
                }
            }
        }

        /// <summary>Reads what <see cref="WriteBays"/> wrote into the saved vehicles, in the same order.</summary>
        void ReadBays(System.IO.BinaryReader b, IEnumerable<Run> runs)
        {
            Stats.BayWaits = b.ReadInt32();
            Stats.BayWaitSeconds = b.ReadDouble();
            Stats.StreetSeconds = b.ReadDouble();
            foreach (Run run in runs)
            {
                run.Bay = b.ReadInt32();
                run.BayStop = b.ReadInt64();
                run.BaySide = b.ReadInt64();
                run.WaitingForBay = b.ReadBoolean();
                run.BaySince = b.ReadUInt64();
            }
        }
    }
}
