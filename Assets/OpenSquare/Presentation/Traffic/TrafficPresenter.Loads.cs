using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The loads of freight trains' wagons (#939): each wagon drawn as full as the
    /// goods aboard make it (<see cref="WagonLoads"/>), its <c>load-*</c> layers
    /// shown from their share up; at a call, emptied and filled wagon by wagon over
    /// the time the yard takes, so the logs leave and grow layer by layer. A passenger
    /// train's vehicle carriers (#1196: the Channel Tunnel's shuttles, cars whose models
    /// have load parts) show the vehicles aboard by its occupancy, driven off and on at
    /// its stops (<see cref="CarrierLoads"/>). Reads the simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>The freight run each running freight train is, by its agent: its line and its place in the line's runs.</summary>
        readonly Dictionary<int, (BusService.Line line, int run)> m_FreightRuns = new();

        /// <summary>The run each running passenger train of more than one car is, by its agent, for its vehicle carriers' loads (#1196).</summary>
        readonly Dictionary<int, (BusService.Line line, int run)> m_PassengerRuns = new();

        /// <summary>Each car's load for the train being drawn, 0 to 1, or NaN for a car with none known (the locomotive); reused from train to train.</summary>
        static float[] s_CarLoads = System.Array.Empty<float>();

        /// <summary>Maps the running trains of a freight line to their run (<see cref="MapPushingRuns"/>), and those of a passenger line of trains, whose vehicle carriers show its occupancy (#1196).</summary>
        void MapFreightRuns(BusService.Line line)
        {
            Dictionary<int, (BusService.Line line, int run)> runs = line.Freight ? m_FreightRuns
                : line.Profile != null && line.Profile.Cars > 1 ? m_PassengerRuns
                : null;
            if (runs == null) return;
            for (int i = 0; i < line.Runs.Count; i++)
            {
                if (line.Runs[i].Agent >= 0) runs[line.Runs[i].Agent] = (line, i);
            }
        }

        /// <summary>
        /// How full a passenger train is (#1196), 0 to 1: its passengers out of its type's
        /// capacity (<see cref="CarrierLoads.Share"/>); NaN for a freight train, whose wagons
        /// show their goods instead (#939), or a run not found.
        /// </summary>
        static float PassengerShare(BusService.Line line, int index)
        {
            s_ShuttleFill = null;
            if (line == null || line.Freight || index < 0 || index >= line.Runs.Count) return float.NaN;
            BusService.Run run = line.Runs[index];
            // A car shuttle's carriers show the road vehicles really aboard, carrier by carrier (#1197).
            CarShuttleSystem shuttles = CarShuttleSystem.Of(Unity.Entities.World.DefaultGameObjectInjectionWorld);
            float[] fill = shuttles?.CarrierFill(line.Number, index, line.TypeOf(run), out s_ShuttleCarriers);
            if (fill != null && s_ShuttleCarriers > 0)
            {
                s_ShuttleFill = fill;
                return 1f;
            }

            return CarrierLoads.Share(run.Load.Passengers, line.TypeOf(run)?.Capacity ?? 0);
        }

        /// <summary>
        /// The car shuttle's carriers of the train whose share <see cref="PassengerShare"/> gave last
        /// (#1197): how full each is with the vehicles aboard, front to back of its formation, and how
        /// many; null for any other train. Read by <see cref="CarrierCarLoads"/> for that train.
        /// </summary>
        static float[] s_ShuttleFill;
        static int s_ShuttleCarriers;

        /// <summary>
        /// The loads of a passenger train's cars (#1196), drawn with <paramref name="cars"/> cars
        /// whose models are in <see cref="s_ConsistModels"/>, in <see cref="s_CarLoads"/>: the cars
        /// whose models have load parts are its vehicle carriers, counted from the car drawn first,
        /// at the train's leading end, and show the train <paramref name="share"/> full, carrier by
        /// carrier from the front, or <paramref name="stop"/> of the way through a stop
        /// (<see cref="CarrierLoads.AtStop"/>; NaN running). Every other car has no load (NaN).
        /// Null when the share is not known or no car is a carrier (or its model is not loaded yet),
        /// so an ordinary train is drawn as before.
        /// </summary>
        static float[] CarrierCarLoads(int cars, float share, float stop)
        {
            if (float.IsNaN(share) || cars < 1 || s_ConsistModels.Length < cars) return null;
            if (s_Carries.Length < cars) s_Carries = new bool[cars];
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            for (int k = 0; k < cars; k++) s_Carries[k] = s_ConsistModels[k] != null && AssetModels.HasLoadParts(s_ConsistModels[k].Key);
            if (s_ShuttleFill != null)
            {
                // A car shuttle (#1197): its carriers, counted from the car drawn first, as full as the vehicles on them; the simulation drives them off and on.
                int carrier = 0, carriers = 0;
                for (int k = 0; k < cars; k++)
                {
                    if (!s_Carries[k])
                    {
                        s_CarLoads[k] = float.NaN;
                        continue;
                    }

                    s_CarLoads[k] = carrier < s_ShuttleCarriers ? s_ShuttleFill[carrier] : 0f;
                    carrier++;
                    carriers++;
                }

                return carriers > 0 ? s_CarLoads : null;
            }

            return CarrierLoads.Fill(s_Carries, cars, share, stop, s_CarLoads) > 0 ? s_CarLoads : null;
        }

        /// <summary>Whether each car of the train being drawn is a vehicle carrier (#1196, <see cref="CarrierCarLoads"/>); reused from train to train.</summary>
        static bool[] s_Carries = System.Array.Empty<bool>();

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

        /// <summary>The freight carrier of this frame, whose delivery vehicles show their loads (#943); null before there is one.</summary>
        TrafficFreightCarrier m_RoadFreight;

        /// <summary>
        /// A delivery lorry's pose with its load (#943, #944): the share of its payload it carries
        /// (<see cref="LorryLoads.Share"/>), for the <c>load-*</c> layers of a model that has them (the timber lorries'
        /// logs); a model without load parts is drawn as ever. Only lorries are asked, so a car costs no lookup.
        /// </summary>
        ModelPose WithRoadLoad(in ModelPose pose, TrafficAgent agent)
        {
            if (m_RoadFreight == null || (agent.Profile.Class & VehicleClasses.Lorry) == 0) return pose;
            return m_RoadFreight.TryOnBoard(agent.Id, out TrafficFreightCarrier.OnBoard load)
                ? pose.WithLoad(LorryLoads.Share(load.Load.Vehicle, load.Load.MassKg))
                : pose;
        }

        /// <summary>A car's pose with its load (#939), when one is known for it.</summary>
        static ModelPose WithCarLoad(in ModelPose pose, float[] loads, int k) =>
            loads != null && k >= 0 && k < loads.Length && !float.IsNaN(loads[k]) ? pose.WithLoad(loads[k]) : pose;
    }
}
