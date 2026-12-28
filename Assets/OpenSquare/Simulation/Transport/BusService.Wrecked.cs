using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    // Stops and depots a disaster put out of use (#1816, docs/TRANSIT.md "Wrecked stops"). A line whose way is whole keeps
    // running: it passes its wrecked stops by, nobody boards or gets off there, and the journey planner knows no stop
    // there. At a wrecked terminus its vehicles turn round empty. A wrecked depot sends nothing out; what is on the road
    // goes on. All of it ends when the repair is done.
    public sealed partial class BusService
    {
        /// <summary>
        /// The keys of the stops, stations, yards and depots out of use, set by the transport system before each rebuild from
        /// the damage records (so a loaded game has them again without saving them here).
        /// </summary>
        public readonly HashSet<long> Wrecked = new HashSet<long>();

        /// <summary>Seconds a vehicle needs to turn round, or go on, at a wrecked place it had to drive to.</summary>
        const int WreckedPauseSeconds = 10;

        bool IsWrecked(Line line, int index) => Wrecked.Count > 0 && index >= 0 && index < line.Round.Count && Wrecked.Contains(line.Round[index].Key);

        bool DepotWrecked(Line line) => Wrecked.Count > 0 && Wrecked.Contains(line.Depot.Key);

        /// <summary>Whether a rider's ride starts at a wrecked stop.</summary>
        bool BoardsAtWreck(Line line, Rider rider) => Wrecked.Count > 0 && line != null && IsWrecked(line, rider.Leg.BoardAt);

        /// <summary>
        /// The place of the round a vehicle at <paramref name="at"/> goes to next: the one after, or past the wrecked stops
        /// there the next in use. Never past a terminus, where it turns and keeps its time, nor the way out of the map; and
        /// a freight train goes to its yard whatever its state.
        /// </summary>
        int NextInUse(Line line, int at)
        {
            int n = line.Round.Count, next = (at + 1) % n;
            if (Wrecked.Count == 0 || line.Freight || at < 0) return next;
            for (int k = 0; k < n - 2 && IsWrecked(line, next) && !line.IsTerminus(next) && next != line.OutsideIndex; k++) next = (next + 1) % n;
            return next == at ? (at + 1) % n : next;
        }

        /// <summary>
        /// A vehicle set off past wrecked stops, straight to <paramref name="next"/>: those aboard for the stops it passes are
        /// set down where it leaves from, and it counts as having left the last of them.
        /// </summary>
        void PassBy(Line line, Run run, int next, ulong tick)
        {
            int n = line.Round.Count;
            while ((run.At + 1) % n != next)
            {
                if (run.At < line.LegMetres.Count) run.PassedMetres += line.LegMetres[run.At];
                run.At = (run.At + 1) % n;
                SetDown(run, run.At, tick);
            }
        }

        /// <summary>The vehicles on their way past wrecked stops: line and vehicle by their places in the save, and the metres they pass.</summary>
        void WritePassed(System.IO.BinaryWriter b)
        {
            var passing = new List<(int line, int run, float metres)>();
            for (int l = 0; l < m_Lines.Count; l++)
            {
                for (int i = 0; i < m_Lines[l].Runs.Count; i++)
                {
                    if (m_Lines[l].Runs[i].PassedMetres > 0f) passing.Add((l, i, m_Lines[l].Runs[i].PassedMetres));
                }
            }

            b.Write(passing.Count);
            foreach ((int line, int run, float metres) in passing)
            {
                b.Write(line);
                b.Write(run);
                b.Write(metres);
            }
        }

        static void ReadPassed(System.IO.BinaryReader b, SavedRuns saved)
        {
            int count = b.ReadInt32();
            for (int k = 0; k < count; k++)
            {
                int line = b.ReadInt32(), run = b.ReadInt32();
                float metres = b.ReadSingle();
                if (line < 0 || line >= saved.Lines.Count || run < 0 || run >= saved.Lines[line].Runs.Count) throw new System.IO.InvalidDataException("The save is damaged (a vehicle past a wrecked stop that is not there).");
                saved.Lines[line].Runs[run].run.PassedMetres = metres;
            }
        }

        /// <summary>A vehicle at a wrecked place it could not pass by: nobody gets on, those for it leave, and it goes on.</summary>
        void CallAtWreck(Run run, int index, ulong tick)
        {
            SetDown(run, index, tick);
            run.ArrivedTick = tick;
            run.DwellSeconds = WreckedPauseSeconds;
            run.ReadyTick = tick + (ulong)WreckedPauseSeconds * (ulong)SimConstants.TicksPerSecond;
        }

        /// <summary>
        /// The places out of use changed (a disaster, a repair, a load) while the lines stay as they are: the journey planner
        /// learns it, and those waiting at the wrecked ones leave.
        /// </summary>
        public void KeepWrecked(IEnumerable<long> keys, ulong tick)
        {
            Wrecked.Clear();
            Wrecked.UnionWith(keys);
            if (m_Sim == null) return;
            BuildGraph();
            ClearWrecked(tick);
        }

        /// <summary>Those waiting at stops now wrecked leave: their journeys fail, and the next ones are planned without the stop.</summary>
        void ClearWrecked(ulong tick)
        {
            if (Wrecked.Count == 0) return;
            foreach (Line line in m_Lines)
            {
                for (int i = 0; i < line.Round.Count; i++)
                {
                    if (!IsWrecked(line, i)) continue;
                    var gone = new List<Rider>(Queues.Queue(line.Number, i));
                    if (gone.Count == 0) continue;
                    Queues.RemoveWhere(line.Number, i, _ => true);
                    Strand(gone, tick);
                }
            }
        }

        /// <summary>The lines that call at the stop, or (<paramref name="depot"/>) run from the depot, with this key: their numbers, in order; freight services left out.</summary>
        public List<int> LinesAt(long key, bool depot)
        {
            var numbers = new List<int>();
            foreach (Line line in m_Lines)
            {
                if (line.Freight) continue;
                bool calls = depot && line.Depot.Key == key;
                for (int i = 0; i < line.Round.Count && !calls && !depot; i++) calls = line.Round[i].Key == key;
                if (calls) numbers.Add(line.Number);
            }

            numbers.Sort();
            return numbers;
        }
    }
}
