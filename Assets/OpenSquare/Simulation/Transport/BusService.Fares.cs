using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>The line's fare check (#1549, <see cref="LineFares"/>); <see cref="LineFareCheck.Legacy"/> for a line of an older save.</summary>
            public LineFareCheck Fare;

            /// <summary>What each drawn station it calls at offers its check (by stop key, <see cref="BusLineInput.FareStops"/>); other stops are unknown (taken as fitted).</summary>
            public Dictionary<long, StopFareEquipment> FareStops;

            int m_EvasionBp = -1;

            /// <summary>How its riders are checked at place <paramref name="index"/> of its round, by the stop's own boarding there.</summary>
            public FareCheckAt FareAt(int index, bool stopOffBoard)
            {
                if (!Fare.IsSet || index < 0 || index >= Round.Count) return FareCheckAt.Legacy;
                StopFareEquipment stop = FareStops != null && FareStops.TryGetValue(Round[index].Key, out StopFareEquipment e) ? e : StopFareEquipment.Unknown;
                return FareChecks.At(Fare, stop, stopOffBoard);
            }

            /// <summary>The share of its riders who do not pay, basis points (#1512): the mean over its calls; 0 for a line of an older save.</summary>
            public int EvasionBp => m_EvasionBp;

            internal void SetEvasion(int bp) => m_EvasionBp = bp;
        }

        /// <summary>Gives a line built from <paramref name="input"/> its fare check (#1549).</summary>
        static void TakeFare(Line line, BusLineInput input)
        {
            line.Fare = input.Fare;
            line.FareStops = input.FareStops.Count > 0 ? new Dictionary<long, StopFareEquipment>(input.FareStops) : null;
        }

        /// <summary>
        /// A line's evasion from how each of its calls is checked (#1512, <see cref="FareChecks.LineEvasionBp"/>), with the
        /// stops' own boarding (a bus rapid transit station's gates); worked out once per build, when it first takes a fare.
        /// </summary>
        int EvasionOf(Line line)
        {
            if (line == null || !line.Fare.IsSet || line.Freight) return 0;
            if (line.EvasionBp >= 0) return line.EvasionBp;
            var calls = new List<FareCheckAt>(line.Round.Count);
            for (int i = 0; i < line.Round.Count; i++) calls.Add(line.FareAt(i, BerthsOf(line.Round[i].Key).Boarding.OffBoardFares));
            int bp = FareChecks.LineEvasionBp(calls);
            line.SetEvasion(bp);
            return bp;
        }

        /// <summary>A line's evasion now, basis points, for the lines panel; 0 for a line not running or of an older save.</summary>
        public int EvasionBpOf(int lineNumber) => EvasionOf(LineByNumber(lineNumber));

        /// <summary>Calls of a line where it checks at the stop but the station lacks the gates or validators it needs (#1549).</summary>
        public int UncheckedCallsOf(int lineNumber)
        {
            Line line = LineByNumber(lineNumber);
            if (line == null || !line.Fare.IsSet) return 0;
            int n = 0;
            for (int i = 0; i < line.Round.Count; i++)
            {
                if (line.FareAt(i, BerthsOf(line.Round[i].Key).Boarding.OffBoardFares) == FareCheckAt.Unchecked) n++;
            }

            return n;
        }
    }
}
