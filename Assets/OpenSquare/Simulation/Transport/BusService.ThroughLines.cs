using OpenSquare.Core;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Lines with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>): the first place of the round is a map
    /// edge too. <see cref="Line.OutsideIndex"/> stays the far one; what is asked of "the edge" asks <see cref="Line.IsEdge"/>.
    /// A train is always at one place: on the track, or away beyond one of the ends, where it holds none. It comes in again
    /// at the headway, and waits there while the track it needs is another's, as a train beyond the far end does (#211).
    /// </summary>
    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>On a line with both ends beyond the map: how far the town beyond the near end is, km, and the seconds and metres of a trip there and back; 0 for every other line.</summary>
            public int NearKm, NearSeconds;
            public float NearMetres;

            /// <summary>Whether both its ends are beyond the map: it has no depot and no terminal on it.</summary>
            public bool IsThrough => NearKm > 0;

            /// <summary>Whether a place of the round is at the map edge.</summary>
            public bool IsEdge(int index) => index >= 0 && (index == OutsideIndex || (index == 0 && IsThrough));

            /// <summary>Seconds and metres a trip beyond the edge at a place takes; 0 on the map.</summary>
            public int SecondsBeyond(int index) => !IsEdge(index) ? 0 : index == OutsideIndex ? OutsideSeconds : NearSeconds;
            public float MetresBeyond(int index) => !IsEdge(index) ? 0f : index == OutsideIndex ? OutsideMetres : NearMetres;

            internal void HasNearEnd(int km)
            {
                NearKm = OutsideLinks.ClampKm(Type.Mode, km);
                NearSeconds = OutsideLinks.OutsideSeconds(Type.Mode, km);
                NearMetres = OutsideLinks.OutsideMetres(Type.Mode, km);
            }
        }

        /// <summary>
        /// A train of a line through the map with no place on it (new, or lost on its way) waits beyond one of the ends,
        /// loaded and ready to come in: it leaves there in its turn in the timetable.
        /// </summary>
        void ComeInFromBeyond(Line line, Run run, ulong tick, int hour)
        {
            run.At = ThroughLines.StartsAt(line.Runs.IndexOf(run), line.OutsideIndex);
            run.ShortLeg = run.InSiding = run.FromDepot = false;
            run.HeldUntil = 0;
            run.Lane = run.NextLane = -1;
            run.Tail.Clear();
            run.Onward.Clear();
            Release(run);
            run.Battery.Recharge();
            if (line.Freight) ServeFreight(line, run, run.At, tick);
            else ServePassengers(line, run, run.At, tick, hour);
            run.DwellSeconds = line.SecondsBeyond(run.At); // what its first leg is reckoned with, as every later one from there
        }

        /// <summary>The passengers who get on at a place of a line through the map for or from beyond it (<see cref="ThroughLines.Boarding"/>), put on the stop as <see cref="QueueOutsideRiders"/> does.</summary>
        bool QueueThroughRiders(Line line, int index, ulong tick, int hour)
        {
            bool any = false;
            ulong serial = tick * 1024UL;
            foreach ((int alightAt, int count) in ThroughLines.Boarding(line.Type.Mode, line.Type.Capacity, hour, line.Round.Count, line.OutsideIndex, index))
            {
                Queues.Enqueue(OutsideLinks.MakeRider(line.Number, index, alightAt, count, serial++), tick);
                any = true;
            }

            return any;
        }

        /// <summary>What a passenger to or from beyond the map pays on such a line.</summary>
        static long ThroughFareCents(Line line, Rider rider) =>
            ThroughLines.FareCents(line.Type.Mode, rider.Leg.BoardAt, rider.Leg.AlightAt, line.OutsideIndex, line.NearKm, line.OutsideKm);

        /// <summary>A leg of a goods train through the map: whoever owns a company's tunnel on its way is paid the track access (<see cref="TrackAccessOf"/>). Its railway beyond the map pays, whose money the game does not follow.</summary>
        void ChargeThroughFreight(Line line, Run run, int index, ulong tick)
        {
            double km = OutsideLinks.LegMetres(line.LegMetres[index], line.IsEdge(index), line.MetresBeyond(index)) / 1000.0 * TimeScale;
            NoteCompanyLeg(null, null, 0, 0, TrackAccessOf(line, line.TypeOf(run), index, km, tick));
        }
    }
}
