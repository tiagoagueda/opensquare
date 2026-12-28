using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Trains of single wagons (#1364, docs/TRANSIT.md "Single wagons and sorting yards"): the trips between a terminal and a sorting yard,
    /// whose round is those two and leaves the map nowhere, and the yard's own trains to the railway ends. They are
    /// freight lines as the others are, with trains made up of the wagons that wait (<see cref="WagonloadVisits"/>); at the yard
    /// they stand on its arrival and departure tracks, with tracks of their own at both ends of a trip (BusService.Stands.cs).
    /// </summary>
    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>Which part of a wagonload's way it runs; Direct for every other line.</summary>
            public WagonloadLeg Leg;

            /// <summary>What its trains are made up from, and how long they are at most, metres; null for a line of any other kind.</summary>
            public WagonloadTrains Wagonload;
            public float TrainMetres;

            /// <summary>The place in its round where a freight line's trains turn back to the first: the map's edge, or of a trip the sorting yard; 0 for none.</summary>
            public int FarIndex => OutsideIndex > 0 ? OutsideIndex : Leg == WagonloadLeg.Trip && Round.Count == 2 ? 1 : 0;
        }

        readonly SortedDictionary<long, SortingYard> m_SortingYards = new SortedDictionary<long, SortingYard>();
        readonly Dictionary<long, WagonloadTrains> m_WagonloadTrains = new Dictionary<long, WagonloadTrains>();

        /// <summary>The sorting yards that are switched on and the trains of each, by key, set before the lines are built (TransportSystem); null for none.</summary>
        public void SetSortingYards(IReadOnlyList<(SortingYard yard, WagonloadTrains trains)> yards)
        {
            m_SortingYards.Clear();
            m_WagonloadTrains.Clear();
            for (int i = 0; yards != null && i < yards.Count; i++)
            {
                if (!yards[i].yard.Sorts) continue;
                m_SortingYards[yards[i].yard.Key] = yards[i].yard;
                m_WagonloadTrains[yards[i].yard.Key] = yards[i].trains;
            }
        }

        /// <summary>The sorting yard at a key as its lines know it, if it is switched on and works.</summary>
        public bool TrySortingYard(long key, out SortingYard yard) => m_SortingYards.TryGetValue(key, out yard);

        /// <summary>What the wagons at a sorting yard are, by its key; null for none.</summary>
        public WagonloadTrains TrainsOfYard(long key) => m_WagonloadTrains.TryGetValue(key, out WagonloadTrains trains) ? trains : null;

        /// <summary>Whether a train is on a piece of track or has it set for it.</summary>
        public bool TrainOnTrack(long segment)
        {
            for (int i = 0; i < MostTracksAbreast; i++)
            {
                if (BlockHeld((long)(LaneNetworkBuilder.LaneKey((ulong)segment, i) & ~TrafficNetworkAdapter.ReverseKeyBit))) return true;
            }

            return false;
        }

        /// <summary>What the book asks of the trains and yards (<see cref="WagonloadTerms"/>), as they are when it asks.</summary>
        WagonloadTerms TermsOfYards() => new WagonloadTerms
        {
            WagonKg = (yard, stock) => m_WagonloadTrains.TryGetValue(yard, out WagonloadTrains trains) && trains != null ? trains.WagonKg(stock) : RailFreight.KgPerWagon,
            DirectTrainKg = (terminal, stock) => m_TerminalTrains.TryGetValue(terminal, out TerminalTrains trains) ? FreightTrains.CargoKg(trains.Train(stock)) : RailFreight.TrainKg,
            Staffing = yard => DutyOf != null && m_Yards.TryGetValue(yard, out FreightYard at) && at.Work != null ? DutyOf(at.Work).Staffing : 1f,
            Pace = () => FreightPace,
        };

        /// <summary>A train of single wagons calls at one end of its line: <see cref="WagonloadVisits.Call"/>. The seconds it stands.</summary>
        int ServeWagonload(Line line, Run run, int index, ulong tick)
        {
            // Goods are worked at a trip's terminal alone.
            TerminalModel work = line.Leg == WagonloadLeg.Trip && index == 0 && m_Yards.TryGetValue(line.Round[0].Key, out FreightYard at) ? at.Work : null;
            int closed = 0;
            if (work != null && DutyOf != null)
            {
                TerminalDuty duty = DutyOf(work);
                work.Staffing = duty.Staffing;
                closed = ClosedSeconds(line, run, duty);
            }

            WagonloadVisit visit = WagonloadVisits.Call(FreightBook, line.Wagonload, work, line.Number, line.Runs.IndexOf(run), line.Round[index].Key, tick,
                line.TypeOf(run), run.Stock, line.TrainMetres, run.RealTrains, FreightPace, closed);
            run.RealTrains = visit.RealTrains;
            run.Type = OwnType(line, visit.Train);
            run.Stock = visit.Stock;
            run.TrainLength = line.ProfileFor(run)?.Length ?? run.TrainLength;
            bool mixed = visit.Train.WagonGroups != null;
            run.GroupCalls = mixed ? visit.Calls : null;
            run.FreightCall = mixed ? default : visit.Calls[0];
            return visit.Seconds;
        }

        /// <summary>A train of single wagons takes the goods made ready since, in the wagons it has free; at its terminal only while that is open.</summary>
        void LoadLateWagons(Line line, Run run, ulong tick)
        {
            if (line.Leg == WagonloadLeg.Trip && run.At == 0 && DutyOf != null && m_Yards.TryGetValue(line.Round[0].Key, out FreightYard at) && at.Work != null && DutyOf(at.Work).ClosedSeconds > 0) return;
            WagonloadVisits.LoadLate(FreightBook, line.Wagonload, line.Number, line.Runs.IndexOf(run), line.Round[run.At].Key, tick, line.TypeOf(run), run.Stock, run.RealTrains);
        }
    }
}
