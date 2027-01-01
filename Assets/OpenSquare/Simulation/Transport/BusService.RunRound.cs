using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Running round at a terminus (issue #427, #592; decision 8 of M13, <see cref="RunRound"/>):
    /// which termini of a line have a run-round track, the seconds a hauled train adds to its
    /// rest there, and the line's warning where there is none.
    /// </summary>
    public sealed partial class BusService
    {
        public sealed partial class Line
        {
            /// <summary>Places of the round (termini) with no run-round track: only single track beside the platform, so a hauled train waits for a shunting engine there. Known whatever the line runs: the cards of other vehicles need it, and a hauled train among its multiple units (#1707).</summary>
            public readonly List<int> TerminiWithoutLoop = new List<int>();

            /// <summary>Whether its vehicles reverse at the termini (a two-way line); a loop line's go on round.</summary>
            public bool Reverses => Def != null && Def.Shape == LineShape.TwoWay;

            /// <summary>Whether a run's train runs round its coaches at this place of the round: a terminus in town (beyond the map edge the town there has its own loop, in the trip's time) of a two-way line, on a loop there.</summary>
            public bool RunsRoundAt(int index, Run run) =>
                RunRoundSecondsAt(index, run) > 0 && !TerminiWithoutLoop.Contains(index);

            /// <summary>Seconds a run's train adds to its rest at this place of the round to get its locomotive round (<see cref="RunRound.AtTerminus"/>); 0 elsewhere and for trains that just reverse.</summary>
            public int RunRoundSecondsAt(int index, Run run)
            {
                if (!Reverses || index == OutsideIndex || Termini == null || !Termini.Contains(index)) return 0;
                return RunRound.AtTerminus(TypeOf(run), !TerminiWithoutLoop.Contains(index));
            }

            /// <summary>Seconds over one round the line's trains spend running round, for the vehicles its headway needs (<see cref="Plan"/>).</summary>
            public int RunRoundSecondsOverRound
            {
                get
                {
                    if (!Reverses || Termini == null) return 0;
                    int seconds = 0;
                    foreach (int t in Termini) seconds += RunRoundSecondsAt(t, null);
                    return seconds;
                }
            }

            /// <summary>The termini with no run-round track, as the line panel names them ("stop 1"); null when the line's trains need none or every terminus has one.</summary>
            public string RunRoundWarning()
            {
                if (TerminiWithoutLoop.Count == 0 || !Reverses || !RunRound.Needs(Type)) return null;
                var names = new List<string>();
                List<long> round = Def.RoundStops();
                foreach (int t in TerminiWithoutLoop)
                {
                    int stop = t < round.Count ? Def.Outbound.IndexOf(round[t]) : -1;
                    // TRANSLATORS: A text in the line. {0} is a value
                    names.Add(Translations.T("stop {0}", (stop >= 0 ? stop : t) + 1));
                }

                // TRANSLATORS: A text in the line. {0} is a list of names, joined with commas
                return Translations.T("No run-round loop at {0}", string.Join(", ", names));
            }

            /// <summary>The warning's explanation, for its tooltip.</summary>
            public static string RunRoundWarningTip() =>
                // TRANSLATORS: A text in the line. {0} is the t
                Translations.T("Its locomotive cannot get round its coaches there, so each train waits {0} longer for a shunting engine. Lay a second track beside the platform, or run push-pull trains or multiple units.",
                    // TRANSLATORS: A text in the line. {0} is a number
                    Translations.T("{0} min", DisplayUnits.Number((RunRound.NoLoopSeconds - RunRound.Seconds) / 60.0, "0")));
        }

        /// <summary>Finds again which termini of a line have no run-round track, on the network the lines were built on (<see cref="Line.TerminiWithoutLoop"/>).</summary>
        void FindRunRoundLoops(Line line)
        {
            line.TerminiWithoutLoop.Clear();
            if (m_Sim == null || !line.Reverses || line.Travel != TravelMode.Train || line.Termini == null) return;
            IReadOnlyList<Lane> lanes = m_Sim.Network.Lanes;
            var blocks = new List<long>();
            foreach (int t in line.Termini)
            {
                if (t == line.OutsideIndex || t < 0 || t >= line.Round.Count) continue;
                Point stop = line.Round[t];
                blocks.Clear();
                if (stop.Candidates != null)
                {
                    foreach ((int lane, float along) in stop.Candidates)
                    {
                        if (lane >= 0 && lane < lanes.Count) blocks.Add(BlockOf(lanes[lane]));
                    }
                }
                else if (stop.Lane >= 0 && stop.Lane < lanes.Count)
                {
                    blocks.Add(BlockOf(lanes[stop.Lane]));
                }

                if (!RunRound.HasLoop(blocks, m_Sections)) line.TerminiWithoutLoop.Add(t);
            }
        }
    }
}
