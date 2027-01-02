using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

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

        /// <summary>How far open each car's doors and hatches are for the freight train being drawn (#944, <see cref="WagonLoads.Working"/>), valid while <see cref="s_DoorsValid"/>; reused from train to train.</summary>
        static float[] s_CarDoors = System.Array.Empty<float>();

        /// <summary>Whether <see cref="s_CarDoors"/> belongs to the loads <see cref="s_CarLoads"/> now holds (a freight train's, not a passenger train's carriers').</summary>
        static bool s_DoorsValid;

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
            s_DoorsValid = s_CarKeysValid = false;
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
            s_DoorsValid = s_CarKeysValid = false;
            if (buses?.FreightBook == null || line == null || !line.Freight || index < 0 || index >= line.Runs.Count || cars < 2) return null;
            BusService.Run run = line.Runs[index];
            if (line.IsThrough) return ThroughLoads(cars);
            if (BusService.IsRollingRoad(line)) return LorryLoadsOf(line, run, index, cars, standing);
            long wagonKg = FreightTrains.WagonKg(line.TypeOf(run));
            long aboard = buses.FreightDrawnKg(line, run);
            // Going out from the yard, the first wagon is behind the locomotive; coming back (and standing at the yard as it came in), the last.
            bool homeward = line.FarIndex > 0 && (run.At >= line.FarIndex || (standing && run.At == 0));
            if (line.TypeOf(run)?.WagonGroups is Core.Freight.WagonGroup[] groups) return MixedLoads(buses, line, run, groups, cars, homeward, standing, tick);
            FreightCall call = run.FreightCall;
            bool atCall = standing && call.IsSet && call.ArrivedTick == run.ArrivedTick;
            double seconds = tick > run.ArrivedTick ? (tick - run.ArrivedTick) / (double)SimConstants.TicksPerSecond : 0.0;
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            if (s_CarDoors.Length < cars) s_CarDoors = new float[cars];
            for (int k = 0; k < cars; k++)
            {
                int wagon = WagonLoads.WagonOf(k, cars, homeward);
                s_CarLoads[k] = wagon < 0 ? float.NaN : atCall ? WagonLoads.AtCall(call, wagon, seconds) : WagonLoads.Filled(aboard, wagonKg, wagon);
                s_CarDoors[k] = atCall && wagon >= 0 ? WagonLoads.Working(call, wagon, seconds) : 0f; // doors and hatches open while it is worked (#944)
            }

            s_DoorsValid = true;
            return s_CarLoads;
        }

        /// <summary>The wagons of a goods train through the map (#1414), full both ways: its goods are not the town's, so nobody counts them.</summary>
        static float[] ThroughLoads(int cars)
        {
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            for (int k = 0; k < cars; k++) s_CarLoads[k] = WagonLoads.WagonOf(k, cars, homeward: false) < 0 ? float.NaN : 1f;
            return s_CarLoads;
        }

        /// <summary>The model of each wagon of the mixed freight train being drawn (#1364), valid while <see cref="s_CarKeysValid"/>; reused from train to train.</summary>
        static string[] s_CarKeys = System.Array.Empty<string>();
        static bool s_CarKeysValid;

        /// <summary>The same as <see cref="CarLoads"/> for a mixed train (#1364): each class's goods in its own wagons, and which wagon each car is.</summary>
        static float[] MixedLoads(BusService buses, BusService.Line line, BusService.Run run, Core.Freight.WagonGroup[] groups, int cars, bool homeward, bool standing, ulong tick)
        {
            FreightCall[] calls = run.GroupCalls;
            bool atCall = standing && calls != null && calls.Length == groups.Length && calls[0].ArrivedTick == run.ArrivedTick;
            double seconds = tick > run.ArrivedTick ? (tick - run.ArrivedTick) / (double)SimConstants.TicksPerSecond : 0.0;
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            if (s_CarDoors.Length < cars) s_CarDoors = new float[cars];
            if (s_CarKeys.Length < cars) s_CarKeys = new string[cars];
            for (int k = 0; k < cars; k++)
            {
                int wagon = WagonLoads.WagonOf(k, cars, homeward), group = Core.Freight.WagonGroups.Of(groups, wagon, out int place);
                s_CarKeys[k] = group < 0 ? null : groups[group].Wagon;
                s_CarLoads[k] = group < 0 ? float.NaN
                    : atCall ? WagonLoads.AtCall(calls[group], place, seconds)
                    : WagonLoads.Filled(buses.FreightDrawnKg(line, run, groups[group]), groups[group].WagonKg, place);
                s_CarDoors[k] = atCall && group >= 0 ? WagonLoads.Working(calls[group], place, seconds) : 0f;
            }

            s_DoorsValid = s_CarKeysValid = true;
            return s_CarLoads;
        }

        /// <summary>The model of a car of the mixed freight train these loads are of (#1364); null for every other train.</summary>
        static string MixedCarKey(float[] loads, int k) =>
            s_CarKeysValid && loads != null && ReferenceEquals(loads, s_CarLoads) && k < s_CarKeys.Length ? s_CarKeys[k] : null;

        /// <summary>A rolling road's wagons (#1363): each with the lorry really on it, which drives off and on by the simulation; null when nothing is known of its train.</summary>
        static float[] LorryLoadsOf(BusService.Line line, BusService.Run run, int index, int cars, bool standing)
        {
            CarShuttleSystem shuttles = CarShuttleSystem.Of(Unity.Entities.World.DefaultGameObjectInjectionWorld);
            int carriers = 0;
            float[] fill = shuttles?.CarrierFill(line.Number, index, line.TypeOf(run), out carriers);
            if (fill == null) return null;
            // At its ramp the locomotive has run round already (#2069), so each lorry stays where it stood.
            bool homeward = line.OutsideIndex > 0 && (run.At >= line.OutsideIndex || (standing && run.At == 0 && !BusService.TurnedAtRamp(run)));
            if (s_CarLoads.Length < cars) s_CarLoads = new float[cars];
            for (int k = 0; k < cars; k++)
            {
                int wagon = WagonLoads.WagonOf(k, cars, homeward);
                s_CarLoads[k] = wagon < 0 ? float.NaN : wagon < carriers ? fill[wagon] : 0f;
            }

            return s_CarLoads;
        }

        /// <summary>The freight carrier of this frame, whose delivery vehicles show their loads (#943); null before there is one.</summary>
        TrafficFreightCarrier m_RoadFreight;

        /// <summary>Tells it which lorries have something to show while they are worked, so only those take a place beside the road (#1365).</summary>
        static readonly System.Func<string, bool> s_ShowsWork = AssetModels.ShowsWork;

        /// <summary>What a delivery lorry or van without a model of its own carries, for the choice of one (<see cref="ModelsFor"/>); null for all other traffic, which costs no lookup.</summary>
        StockClass? LoadOf(TrafficAgent agent) =>
            agent.Profile.AssetKey == null && ((agent.Profile.Class & VehicleClasses.Lorry) != 0 || agent.Profile.Role == "van") ? m_RoadFreight?.StockOf(agent.Id) : null;

        /// <summary>
        /// A delivery lorry's pose with its load (#943, #944): the share of its payload it carries
        /// (<see cref="LorryLoads.Share"/>), for the <c>load-*</c> layers of a model that has them (the timber lorries'
        /// logs, the livestock lorries' animals, #1365); a model without load parts is drawn as ever. Only lorries are asked, so a car costs no lookup.
        /// </summary>
        ModelPose WithRoadLoad(in ModelPose pose, TrafficAgent agent)
        {
            if (m_RoadFreight == null || (agent.Profile.Class & VehicleClasses.Lorry) == 0) return pose;
            if (!m_RoadFreight.TryOnBoard(agent.Id, out TrafficFreightCarrier.OnBoard load)) return pose;
            float share = LorryLoads.Share(load.Load.Vehicle, load.Load.MassKg);
            // Standing in its lane to unload at the kerb: its crane lifts the logs off, a layer at a time (#943), or its ramp is down and the animals leave pen by pen (#1365).
            if (m_RoadFreight.TryUnloading(agent.Id, m_Tick, out float progress))
                return pose.WithLoad(share * LorryLoads.Handled(progress, true)).WithDoors(LorryLoads.CraneWork(progress));
            return pose.WithLoad(share);
        }

        /// <summary>The movement-clock tick of the traffic being drawn, for the loads that depend on it (#943).</summary>
        ulong m_Tick;

        /// <summary>Delivery vehicles standing at their bays this frame, reused (#943).</summary>
        readonly List<TrafficFreightCarrier.Loading> m_Loading = new();

        /// <summary>Delivery vehicles being unloaded at a firm's own bay this frame, reused (#1358).</summary>
        readonly List<TrafficFreightCarrier.Unloading> m_Unloading = new();

        /// <summary>
        /// The lorries at firms' own bays that show their work (<see cref="LorryLoads.ShowsWork"/>: timber lorries, livestock lorries),
        /// which are not on the road: those being loaded (#943) stand beside it where
        /// their route starts, the crane working and the logs rising layer by layer, or the ramp down and the animals aboard pen by pen (#1365), until they set off; those being unloaded
        /// (#1358) stand beside it at the buyer, the load going the same way, until they are empty. Reads the simulation only.
        /// </summary>
        void DrawBayLorries(TrafficSim sim)
        {
            if (m_RoadFreight == null) return;
            m_Loading.Clear();
            m_RoadFreight.LoadingLorries(sim.Tick, m_Loading);
            foreach (TrafficFreightCarrier.Loading lorry in m_Loading)
            {
                if (lorry.Agent < 0 || lorry.Agent >= sim.Agents.Count) continue;
                TrafficAgent agent = sim.Agents[lorry.Agent];
                if (agent.Spawned || agent.Finished || agent.Route == null) continue;
                DrawBesideRoad(sim, lorry.Asset, agent.Route.Steps[0].Traversable, agent.Route.StartOffset + LorryLoads.SlotAlong(lorry.Slot), lorry.At, lorry.Share, lorry.Progress, false);
            }

            m_Unloading.Clear();
            m_RoadFreight.UnloadingLorries(sim.Tick, m_Unloading);
            foreach (TrafficFreightCarrier.Unloading lorry in m_Unloading)
            {
                // Until the carrier has followed a road edit its lanes are the old network's.
                if (lorry.Lane < 0 || lorry.Lane >= sim.Network.Lanes.Count) continue;
                DrawBesideRoad(sim, lorry.Asset, sim.Network.LaneTraversable(lorry.Lane), lorry.Along, lorry.At, lorry.Share, lorry.Progress, true);
            }
        }

        /// <summary>
        /// Draws a lorry being loaded or unloaded beside a lane, its front <paramref name="along"/> metres along it, on the
        /// side of the firm at <paramref name="firm"/> and clear of the lane: <paramref name="share"/> of a full load, as far on or
        /// off as <paramref name="progress"/> says, and its crane, ramp or doors at work. One whose model turned out, once loaded, to have nothing to show is left out.
        /// </summary>
        static void DrawBesideRoad(TrafficSim sim, string asset, int traversable, float along, MapPoint firm, float share, float progress, bool unloading)
        {
            if (AssetCatalog.Current.Find(asset) is not CatalogAsset found || !AssetModels.ShowsWork(asset)) return;
            Polyline path = sim.Network.PathOf(traversable);
            float at = math.clamp(along, 0f, path.Length);
            float3 heading = math.normalizesafe(path.DirectionAt(at), new float3(0f, 0f, 1f));
            float3 side = new float3(heading.z, 0f, -heading.x);
            float3 point = path.PointAt(at);
            if ((firm.X - point.x) * side.x + (firm.Z - point.z) * side.z < 0f) side = -side;
            float3 place = OnGround(point + side * BayOffsetMetres, sim.Network.OnSurface(traversable));
            place.y += Transport.TerminalGroundView.LiftAt(place.xz, heading.xz * BayHalfLengthMetres);   // on the paving before a goods terminal's gate, not in it (#2068)
            ModelPose pose = new ModelPose(0, 0f).WithLoad(share * LorryLoads.Handled(progress, unloading)).WithDoors(LorryLoads.CraneWork(progress));
            AssetModels.Draw(found.Key, Standing(place, new float3(heading.x, 0f, heading.z), 0f), pose);
        }

        /// <summary>How far beside the lane a lorry loading or unloading at a bay stands, metres (#943).</summary>
        const float BayOffsetMetres = 3.4f;

        /// <summary>About half a lorry, metres: where its wheels are looked for.</summary>
        const float BayHalfLengthMetres = 6f;

        /// <summary>A car's pose with its load (#939), when one is known for it.</summary>
        static ModelPose WithCarLoad(in ModelPose pose, float[] loads, int k)
        {
            ModelPose loaded = loads != null && k >= 0 && k < loads.Length && !float.IsNaN(loads[k]) ? pose.WithLoad(loads[k]) : pose;
            // A freight wagon being worked has its doors and hatches open (#944).
            return s_DoorsValid && ReferenceEquals(loads, s_CarLoads) && k >= 0 && k < s_CarDoors.Length && s_CarDoors[k] > 0f ? loaded.WithDoors(s_CarDoors[k]) : loaded;
        }
    }
}
