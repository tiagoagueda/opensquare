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

            /// <summary>The drawn street stops and whether each has validators (#1557, <see cref="BusLineInput.StreetValidators"/>).</summary>
            public Dictionary<long, bool> StreetValidators;

            int m_EvasionBp = -1;

            /// <summary>How its riders are checked at place <paramref name="index"/> of its round, by the stop's own boarding there.</summary>
            public FareCheckAt FareAt(int index, bool stopOffBoard)
            {
                if (!Fare.IsSet || index < 0 || index >= Round.Count) return FareCheckAt.Legacy;
                long key = Round[index].Key;
                StopFareEquipment stop = FareStops != null && FareStops.TryGetValue(key, out StopFareEquipment e) ? e
                    : StreetValidators != null && StreetValidators.TryGetValue(key, out bool validators) ? StopFareEquipment.AtStreetStop(Fare, validators)
                    : StopFareEquipment.Unknown;
                return FareChecks.At(Fare, stop, stopOffBoard);
            }

            /// <summary>The share of its riders who do not pay, basis points (#1512): the mean over its calls; 0 for a line of an older save.</summary>
            public int EvasionBp => m_EvasionBp;

            /// <summary>Seconds the timetable plans at each place of the round (#1556): part of <see cref="LegSeconds"/> when the line is built.</summary>
            internal readonly List<float> PlannedDwells = new List<float>();

            /// <summary>The planned stop, seconds, the mean over the round (<see cref="LineGeometry.FromLegs"/>); the type's own before the line is built.</summary>
            public float PlannedDwell
            {
                get
                {
                    if (PlannedDwells.Count == 0) return DwellModel.PlannedSeconds(Type);
                    float sum = 0f;
                    foreach (float s in PlannedDwells) sum += s;
                    return sum / PlannedDwells.Count;
                }
            }

            /// <summary>The planned stop, seconds, the mean over the termini where its vehicles rest (not the map edge): part of that rest (<see cref="ServicePlan.StopSeconds"/>, #1707).</summary>
            float PlannedTerminusStop
            {
                get
                {
                    float sum = 0f;
                    int rests = 0;
                    foreach (int t in Termini)
                    {
                        if (t == OutsideIndex || t >= PlannedDwells.Count) continue;
                        sum += PlannedDwells[t];
                        rests++;
                    }

                    return rests > 0 ? sum / rests : 0f;
                }
            }

            /// <summary>The types of its vehicles in service, one each (#1577); its own type when none runs.</summary>
            internal List<TransitVehicleType> VehicleTypes()
            {
                var types = new List<TransitVehicleType>(Runs.Count);
                foreach (Run run in Runs) types.Add(TypeOf(run));
                if (types.Count == 0) types.Add(Type);
                return types;
            }

            internal void SetEvasion(int bp) => m_EvasionBp = bp;
        }

        /// <summary>Gives a line built from <paramref name="input"/> its fare check (#1549).</summary>
        static void TakeFare(Line line, BusLineInput input)
        {
            line.Fare = input.Fare;
            line.FareStops = input.FareStops.Count > 0 ? new Dictionary<long, StopFareEquipment>(input.FareStops) : null;
            line.StreetValidators = input.StreetValidators;
        }

        /// <summary>
        /// The planned stops of a line just built follow its fare check (#1556), as its vehicles' stops do: past the driver
        /// longer, off board shorter. A line of an older save keeps the plan it had.
        /// </summary>
        void PlanDwellsByFare(Line line)
        {
            for (int i = 0; i < line.PlannedDwells.Count && i < line.LegSeconds.Count; i++)
            {
                FareCheckAt fare = line.FareAt(i, BerthsOf(line.Round[i].Key).Boarding.OffBoardFares);
                if (fare == FareCheckAt.Legacy) continue;
                float planned = DwellModel.PlannedSeconds(line.Type, PlannedBoarding(line, i).WithFareCheck(fare));
                line.LegSeconds[i] += planned - line.PlannedDwells[i];
                line.PlannedDwells[i] = planned;
            }
        }

        /// <summary>How the timetable plans boarding at a place: a drawn platform's height, screen doors and assistance (#1392, #1393), nothing at other stops.</summary>
        static StopBoarding PlannedBoarding(Line line, int index) => line.PlatformAt(index) is PlatformStop p
            ? new StopBoarding(false, false, p.HeightMm, p.ScreenDoorSeconds, p.AssistSecondsPerBoarding) : default;

        /// <summary>
        /// A leg's time carried over to the line built again (#1556): what its vehicles took, and the change of the planned stop
        /// (its fare check, its platform's boarding), so the timetable follows at once and not over the next rounds.
        /// </summary>
        static float CarriedLeg(Line before, Line line, int i)
        {
            float change = i < before.PlannedDwells.Count && i < line.PlannedDwells.Count ? line.PlannedDwells[i] - before.PlannedDwells[i] : 0f;
            return System.Math.Max(1f, before.LegSeconds[i] + change);
        }

        /// <summary>What a running line's validators on board cost a year, cents (#1549, #1577: each vehicle by its own doors); 0 off board, or not running.</summary>
        public long ValidatorYearlyCentsOf(int lineNumber)
        {
            Line line = LineByNumber(lineNumber);
            return line == null || line.Runs.Count == 0 ? 0 : FareChecks.FleetValidatorYearlyCents(line.Fare, line.VehicleTypes());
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
            int bp = FareChecks.LineEvasionBp(calls, line.VehicleTypes()); // each vehicle's own way of checking (#1577)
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
