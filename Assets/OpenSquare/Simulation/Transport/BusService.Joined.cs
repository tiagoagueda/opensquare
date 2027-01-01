using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    // The trains of goods terminals that became one (#2123): they run on, on the lines of the one that stays.
    public sealed partial class BusService
    {
        // Terminals whose key is another now, in the order that happened; until the lines are built again.
        readonly List<(long from, long to)> m_Joined = new List<(long, long)>();

        /// <summary>The trains of a goods terminal are another's from the next <see cref="Rebuild"/> on, by their keys.</summary>
        internal void Hand(long from, long to)
        {
            if (from != to) m_Joined.Add((from, to));
        }

        /// <summary>Takes back the last <see cref="Hand"/> between the two while the lines have not been built again since (the game is paused); false when they have.</summary>
        internal bool Unhand(long from, long to)
        {
            int i = m_Joined.LastIndexOf((from, to));
            if (i < 0) return false;
            m_Joined.RemoveAt(i);
            return true;
        }

        // The old lines stop at the terminal that stayed.
        void FollowJoined(Dictionary<int, Line> old)
        {
            foreach ((long from, long to) in m_Joined)
            {
                foreach (Line line in old.Values)
                {
                    if (!line.Freight) continue;
                    for (int i = 0; i < line.Round.Count; i++)
                    {
                        Point p = line.Round[i];
                        if (p.Key != from) continue;
                        p.Key = to;
                        line.Round[i] = p;
                    }
                }
            }
        }

        /// <summary>
        /// Puts the trains of a line that went with its terminal behind those of the line that now runs in its place, as far as that
        /// has more trains than before, with the goods aboard. The rest of its trains go, and their goods wait again.
        /// </summary>
        void TakeJoinedTrains(Dictionary<int, Line> old, IReadOnlyList<BusLineInput> inputs, Line before, Line line, int trains)
        {
            if (m_Joined.Count == 0 || !line.Freight || line.FarIndex <= 0) return;
            var numbers = new List<int>(old.Keys);
            numbers.Sort();
            foreach (int number in numbers)
            {
                Line gone = old[number];
                if (before.Runs.Count >= trains) return;
                if (gone == before || !gone.Freight || gone.Service != line.Service || gone.Leg != line.Leg || gone.FarIndex != line.FarIndex || !SameRound(gone, line, IsDrawn(line))) continue;
                if (!Metres(gone.Round[gone.FarIndex].Position).Equals(Metres(line.Round[line.FarIndex].Position))) continue;
                bool runs = false;
                for (int i = 0; !runs && i < inputs.Count; i++) runs = inputs[i].Number == number;
                if (runs) continue;
                int taken = 0;
                for (; taken < gone.Runs.Count && before.Runs.Count < trains; taken++)
                {
                    Run run = gone.Runs[taken];
                    run.Type = gone.TypeOf(run);
                    FreightBook?.MoveTrain((number, taken), (line.Number, before.Runs.Count), gone.Round[gone.FarIndex].Key, line.Round[line.FarIndex].Key);
                    before.Runs.Add(run);
                }

                before.DeparturesSoFar += gone.DeparturesSoFar;
                before.CallsSoFar += gone.CallsSoFar;
                before.MetresSoFar += gone.MetresSoFar;
                gone.Runs.RemoveRange(0, taken);
            }
        }
    }
}
