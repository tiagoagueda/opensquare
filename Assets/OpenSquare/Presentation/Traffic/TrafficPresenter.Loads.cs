using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The loads of freight trains' wagons (#939): each wagon drawn as full as the
    /// goods aboard make it (<see cref="WagonLoads"/>), its <c>load-*</c> layers
    /// shown from their share up; at a call, emptied and filled wagon by wagon over
    /// the time the yard takes, so the logs leave and grow layer by layer. Reads the
    /// simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>The freight run each running freight train is, by its agent: its line and its place in the line's runs.</summary>
        readonly Dictionary<int, (BusService.Line line, int run)> m_FreightRuns = new();

        /// <summary>Each car's load for the train being drawn, 0 to 1, or NaN for a car with none known (the locomotive); reused from train to train.</summary>
        static float[] s_CarLoads = System.Array.Empty<float>();

        /// <summary>Maps the running trains of a freight line to their run (<see cref="MapPushingRuns"/>).</summary>
        void MapFreightRuns(BusService.Line line)
        {
            if (!line.Freight) return;
            for (int i = 0; i < line.Runs.Count; i++)
            {
                if (line.Runs[i].Agent >= 0) m_FreightRuns[line.Runs[i].Agent] = (line, i);
            }
        }

        /// <summary>
        /// The loads of the cars of a freight line's run <paramref name="index"/>, drawn with
        /// <paramref name="cars"/> cars, in <see cref="s_CarLoads"/>; null when the line carries
        /// no goods. <paramref name="standing"/>: it stands at a stop, where it is worked.
        /// </summary>
        static float[] CarLoads(BusService buses, BusService.Line line, int index, int cars, bool standing, ulong tick)
        {
            if (buses?.FreightBook == null || line == null || !line.Freight || index < 0 || index >= line.Runs.Count || cars < 2) return null;
            BusService.Run run = line.Runs[index];
            long wagonKg = FreightTrains.WagonKg(line.TypeOf(run));
            long aboard = buses.FreightAboardKg(line, run);
            // Going out from the yard, the first wagon is behind the locomotive; coming back (and standing at the yard as it came in), the last.
            bool homeward = line.OutsideIndex > 0 && (run.At >= line.OutsideIndex || (standing && run.At == 0));
            FreightCall call = run.FreightCall;
            bool atCall = standing && call.IsSet && call.ArrivedTick == run.ArrivedTick;
            double seconds = tick > run.ArrivedTick ? (tick - run.ArrivedTick) / (double)SimConstants.TicksPerSecond : 0.0;
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            for (int k = 0; k < cars; k++)
            {
                int wagon = WagonLoads.WagonOf(k, cars, homeward);
                s_CarLoads[k] = wagon < 0 ? float.NaN : atCall ? WagonLoads.AtCall(call, wagon, seconds) : WagonLoads.Filled(aboard, wagonKg, wagon);
            }

            return s_CarLoads;
        }

        /// <summary>A car's pose with its load (#939), when one is known for it.</summary>
        static ModelPose WithCarLoad(in ModelPose pose, float[] loads, int k) =>
            loads != null && k >= 0 && k < loads.Length && !float.IsNaN(loads[k]) ? pose.WithLoad(loads[k]) : pose;
    }
}
