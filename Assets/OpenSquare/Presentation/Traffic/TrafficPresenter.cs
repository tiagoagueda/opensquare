using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// Draws the traffic: vehicles and pedestrians as instanced boxes, the lanes of
    /// a network that has no road meshes of its own (the demo grid), and the
    /// signal heads. Vehicle models turn their wheels by the distance each has
    /// travelled, and buses and trams standing at a stop are drawn there with
    /// their doors opening and closing over the dwell. Pedestrians are people
    /// models (props whose id starts with <c>walker-</c>) whose legs and arms
    /// swing as they walk, and cyclists ride on their bicycles (<c>rider-</c>);
    /// boxes stand in while none is loaded. Reads the simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter : MonoBehaviour
    {
        const int Batch = 1023;

        static readonly Color CarColor = new(0.85f, 0.25f, 0.2f);
        static readonly Color CarEventColor = new(0.85f, 0.55f, 0.2f);
        static readonly Color PedestrianColor = new(0.2f, 0.35f, 0.85f);
        static readonly Color LaneColor = new(0.25f, 0.25f, 0.27f);
        static readonly Color SidewalkColor = new(0.7f, 0.7f, 0.68f);

        readonly List<Matrix4x4> m_Cars = new();
        readonly List<Matrix4x4> m_EventCars = new();
        readonly List<Matrix4x4> m_People = new();
        readonly List<Matrix4x4> m_Green = new();
        readonly List<Matrix4x4> m_Amber = new();
        readonly List<Matrix4x4> m_Red = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[Batch];

        Mesh m_Cube;
        readonly Dictionary<(AgentProfile profile, int load), CatalogAsset[]> m_Models = new();
        int m_ModelsFor = -1;
        int m_ModelsRegions = -1; // ActiveRegions.Version the models were picked for (#962)
        CatalogAsset[] m_Electric;

        /// <summary>People models for pedestrians and cyclists, by id prefix, built for <see cref="m_ModelsFor"/>.</summary>
        CatalogAsset[] m_Walkers = System.Array.Empty<CatalogAsset>();
        CatalogAsset[] m_Riders = System.Array.Empty<CatalogAsset>();
        public const string WalkerPrefix = "walker-", RiderPrefix = "rider-";

        /// <summary>Distance each vehicle has travelled since it was first drawn, and where it was last frame: turns its wheels.</summary>
        Dictionary<int, (double travelled, float3 last)> m_Odometers = new();
        Dictionary<int, (double travelled, float3 last)> m_OdometersNext = new();

        /// <summary>
        /// Each run's pantographs with pantographs, by its run (<see cref="RunKey"/>, the same running and
        /// standing), each car by its place in the train, so a reversal folds one and raises the other (#919).
        /// </summary>
        readonly Dictionary<long, TrainPantographs> m_Trains = new();

        /// <summary>Each tilting run's cars' lean (#932), by its run, as <see cref="m_Trains"/>.</summary>
        readonly Dictionary<long, TrainTilt> m_Tilts = new();

        /// <summary>Each run's cab mirrors (#941), by its run, as <see cref="m_Trains"/>: out on the leading cab, eased.</summary>
        readonly Dictionary<long, TrainMirrors> m_Mirrors = new();

        /// <summary>Whether a train's models lean into curves (any declares <c>tilt_max_deg</c>), by its end model's key.</summary>
        readonly Dictionary<string, bool> m_Tilting = new();

        /// <summary>The cars a unit's formation names (#932), as catalog keys, by its end model's key; null for none.</summary>
        readonly Dictionary<string, string[]> m_Formations = new();
        int m_FormationsFor = -1;

        /// <summary>How high above the rail a tilting body turns, metres (estimate: about the height of its floor's underside, over the bogies).</summary>
        const float LeanPivotMetres = 1.5f;

        /// <summary>The run each running vehicle with pantographs, a tilting body or cars (their cab mirrors, #941) is, by its agent.</summary>
        readonly Dictionary<int, long> m_PantographRuns = new();

        /// <summary>Whether a model has pantographs (declared with the wire driver), by asset key.</summary>
        readonly Dictionary<string, bool> m_HasPantographs = new();
        AssetCatalog m_PantographsFor;

        /// <summary>Frames a train not drawn is kept for before it is forgotten.</summary>
        const int ForgetTrainFrames = 600;

        /// <summary>A jump longer than this between two frames is a vehicle put somewhere else (a rebuilt network), not driven.</summary>
        const float LongestStep = 40f;
        Simulation.Transport.ParkingTraffic m_Parking;
        TrafficNetwork m_MeshNetwork;
        Mesh m_LaneMesh;
        Mesh m_SidewalkMesh;


        Cameras.RtsCameraController m_Camera;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        /// <summary>The agent the camera looks out of (the Eyes view of an <see cref="ITrafficAgentTarget"/>), or -1: it is not drawn.</summary>
        int AgentSeenFromWithin()
        {
            if (m_Camera == null)
            {
                m_Camera = FindAnyObjectByType<Cameras.RtsCameraController>();
            }

            return m_Camera != null && m_Camera.View == Cameras.FollowView.Eyes && m_Camera.Target is ITrafficAgentTarget t ? t.TrafficAgent : -1;
        }

        void OnDestroy()
        {
            Destroy(m_LaneMesh);
            Destroy(m_SidewalkMesh);
        }

        void LateUpdate()
        {
            using var timing = Rendering.DrawTimings.Measure(Rendering.DrawTimings.Traffic);
            TrafficSystem system = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<TrafficSystem>();
            TrafficSim sim = system?.Sim;
            if (sim == null)
            {
                return;
            }

            m_Parking = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Parking;
            RefreshModels();
            m_RoadFreight = system.Freight;
            if (m_RoadFreight != null) m_RoadFreight.ShowsWork = s_ShowsWork;
            m_Tick = sim.Tick;

            // The player's roads draw themselves; only the demo grid needs its lanes drawn.
            if (system.DemoActive)
            {
                DrawNetwork(sim.Network);
            }

            m_Cars.Clear();
            m_EventCars.Clear();
            m_People.Clear();
            MapPushingRuns();
            int hidden = AgentSeenFromWithin();
            bool cull = BeginCulling(sim.Network);
            NoteCamera();
            foreach (int id in sim.Active)
            {
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished || id == hidden)
                {
                    continue;
                }

                // Off screen: not posed or drawn (#554). A train's cars reach far behind its front, so trains are always drawn, and so is a tram longer than the margin.
                if (cull && agent.Profile.Cars <= 1 && agent.Profile.Length <= CullMargin && agent.Spawned && !OnScreen(agent.CurrentStep.Traversable))
                {
                    if (m_Odometers.TryGetValue(id, out (double travelled, float3 last) kept)) m_OdometersNext[id] = kept;
                    continue;
                }

                // A pod in a closed vacuum tube or a tunnel is not seen (#1179, TrafficPresenter.Tubes.cs); it runs all the same.
                bool closedTube = false;
                bool tube = agent.IsVehicle && agent.Spawned && InTube(sim.Network, agent.CurrentStep.Traversable, out closedTube);
                if (closedTube)
                {
                    if (m_Odometers.TryGetValue(id, out (double travelled, float3 last) kept)) m_OdometersNext[id] = kept;
                    continue;
                }

                sim.GetDrawPose(agent, out float3 position, out float3 direction); // a queue's distances worked out once a frame (#554)
                // On the ground, follow it; up on a viaduct or down in a tunnel, the lane's own height: on the road's paving over that (#1746).
                position = OnLane(sim.Network, agent.CurrentStep.Traversable, position, agent.Mode);
                if (tube) position = Lifted(position);   // a pod rides in the middle of its tube (#1179)
                bool skewed = false;
                if (agent.IsVehicle && sim.IsStoppedByIncident(agent)) direction = Wrecked(sim, agent, position, direction, out skewed); // TrafficPresenter.Wrecks.cs (#580)
                var heading = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z).normalized + new Vector3(0f, 0f, 1e-4f));
                if (agent.IsVehicle)
                {
                    // A package model of the right kind; a box while none fits or it loads.
                    var pose = new ModelPose(Travelled(agent.Id, position), 0f, ModelMotion.Gait(agent.Speed));
                    pose = WithRoadLoad(pose, agent); // a lorry with a visible load, as full as it is (#943)
                    // The track under a train of several cars, whole (#1345): TrafficPresenter.TrainWays.cs.
                    System.Func<float, (float3 at, float3 dir)> behind = agent.Profile.Cars > 1 ? TrainBehind(sim, agent, position, tube) : null;
                    // Pantographs (#919): each car's, kept by its run; a vehicle of no run has them where they should be.
                    TrainPantographs pans = null;
                    // Body tilt on curves (#932): each car's lean, kept by its run.
                    TrainTilt tilt = null;
                    if (m_PantographRuns.TryGetValue(agent.Id, out long pansKey) && Tilts(agent.Profile)) tilt = Tilt(pansKey, agent.Profile.Cars, sim.Tick);
                    if (m_PantographRuns.TryGetValue(agent.Id, out pansKey) && HasPantographs(agent.Profile))
                    {
                        float3 back = position - math.normalizesafe(direction) * agent.Profile.Length;
                        if (behind != null) back = behind(agent.Profile.Length).at;

                        pans = Pantographs(pansKey, agent.Profile.Cars, position, back, UnderWire(sim.Network, agent.CurrentStep.Traversable), sim.Tick);
                    }

                    // Cab mirrors (#941): out on the leading cab, kept by its run.
                    TrainMirrors mirrors = null;
                    if (behind != null && m_PantographRuns.TryGetValue(agent.Id, out long mirrorsKey))
                    {
                        mirrors = Mirrors(mirrorsKey, agent.Profile.Cars, position, behind(agent.Profile.Length).at, sim.Tick);
                    }

                    if (behind != null)
                    {
                        long pushKey = m_PushingRuns.TryGetValue(agent.Id, out long runKey) ? runKey : (1L << 40) + agent.Id;
                        // A freight train's wagons as full as the goods aboard (#939).
                        float[] loads = m_FreightRuns.TryGetValue(agent.Id, out var freight)
                            ? CarLoads(World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Buses, freight.line, freight.run, agent.Profile.Cars, false, sim.Tick)
                            : null;
                        // A passenger train's vehicle carriers as full as it is (#1196).
                        float carrierShare = m_PassengerRuns.TryGetValue(agent.Id, out var passenger) ? PassengerShare(passenger.line, passenger.run) : float.NaN;
                        if (DrawConsist(agent.Profile, pushKey, behind, pose, pans, agent.Speed, tilt, mirrors, loads, carrierShare)) continue;
                    }

                    if (pans != null)
                    {
                        pans.Car(0, false, out float single, out float plusZ, out float minusZ);
                        pose = pose.WithPantographs(single, plusZ, minusZ);
                    }

                    // A vehicle alone: headlights at its front, tail lights at its back (#932: models with lamp parts).
                    pose = pose.WithLamps(LampEnd.Head, LampEnd.Tail);
                    m_LineSide = m_SideOfAgent.TryGetValue(agent.Id, out Core.Setup.TrafficSide own) ? own : (Core.Setup.TrafficSide?)null; // #1729
                    if (DrawModel(agent.Profile, agent.Id, new DrivenWay(sim, agent), TailKey(agent.Id), skewed, position, direction, pose, out Matrix4x4 world, LoadOf(agent)))
                    {
                        // A cyclist on the bicycle: the rider is modelled in the bicycle's own coordinates.
                        // A motorcyclist sits on the motorcycle the same way (issue #926).
                        if (agent.Mode == TravelMode.Bike || (agent.Profile.Class & VehicleClasses.Motorcycle) != 0)
                        {
                            DrawPerson(m_Riders, agent.Id, world, pose);
                        }
                        continue;
                    }

                    var size = new Vector3(1.8f, 1.5f, agent.Profile.Length);
                    Vector3 centre = (Vector3)position - heading * Vector3.forward * (agent.Profile.Length * 0.5f) + Vector3.up * 0.75f;
                    (agent.Ticked ? m_Cars : m_EventCars).Add(Matrix4x4.TRS(centre, heading, size));
                }
                else
                {
                    var pose = new ModelPose(Travelled(agent.Id, position), 0f, ModelMotion.Gait(agent.Speed));
                    if (DrawPerson(m_Walkers, agent.Id, Standing(position, math.normalizesafe(new float3(direction.x, 0f, direction.z), new float3(0f, 0f, 1f)), 0f), pose)) continue;
                    m_People.Add(Matrix4x4.TRS((Vector3)position + Vector3.up * 0.9f, heading, new Vector3(0.5f, 1.8f, 0.5f)));
                }
            }

            (m_Odometers, m_OdometersNext) = (m_OdometersNext, m_Odometers);
            m_OdometersNext.Clear();
            DrawStanding(sim);
            DrawBayLorries(sim);
            DrawHazardLights();

            Draw(m_Cars, CityMaterials.Lit(CarColor));
            Draw(m_EventCars, CityMaterials.Lit(CarEventColor));
            Draw(m_People, CityMaterials.Lit(PedestrianColor));
            DrawSignals(sim);
        }

        /// <summary>How far beyond a lane's own outline a vehicle on it may still show (its length, its shadow), metres.</summary>
        const float CullMargin = 30f;

        readonly Plane[] m_Frustum = new Plane[6];
        Bounds[] m_TraversableBounds;
        TrafficNetwork m_BoundsFor;

        /// <summary>Per traversable: the frame it was last tested in, and whether it was on screen then.</summary>
        int[] m_SeenFrame;
        bool[] m_Seen;

        /// <summary>
        /// Readies the camera's view for <see cref="OnScreen"/> (#554): every lane's and turn's outline,
        /// worked out once per network. False when there is no camera to cull by (everything is drawn).
        /// </summary>
        bool BeginCulling(TrafficNetwork network)
        {
            Camera camera = Camera.main;
            if (camera == null || network == null)
            {
                return false;
            }

            GeometryUtility.CalculateFrustumPlanes(camera, m_Frustum);
            if (m_BoundsFor != network)
            {
                int count = network.TraversableCount;
                m_TraversableBounds = new Bounds[count];
                m_SeenFrame = new int[count];
                m_Seen = new bool[count];
                for (int t = 0; t < count; t++)
                {
                    Polyline path = network.PathOf(t);
                    float3 min = path[0], max = path[0];
                    for (int i = 1; i < path.PointCount; i++)
                    {
                        min = math.min(min, path[i]);
                        max = math.max(max, path[i]);
                    }

                    var bounds = new Bounds();
                    bounds.SetMinMax((Vector3)(min - CullMargin), (Vector3)(max + CullMargin));
                    m_TraversableBounds[t] = bounds;
                    m_SeenFrame[t] = -1;
                }

                m_BoundsFor = network;
            }

            return true;
        }

        /// <summary>Whether anything on a lane or turn can be in the camera's view this frame (tested once a frame each).</summary>
        bool OnScreen(int traversable)
        {
            if (m_TraversableBounds == null || (uint)traversable >= (uint)m_TraversableBounds.Length)
            {
                return true;
            }

            int frame = Time.frameCount;
            if (m_SeenFrame[traversable] != frame)
            {
                m_SeenFrame[traversable] = frame;
                m_Seen[traversable] = GeometryUtility.TestPlanesAABB(m_Frustum, m_TraversableBounds[traversable]);
            }

            return m_Seen[traversable];
        }

        /// <summary>
        /// A person model picked from the agent's id (so they keep their look
        /// the whole way), standing at <paramref name="world"/>. False while none
        /// is loaded: the caller draws the stand-in.
        /// </summary>
        bool DrawPerson(CatalogAsset[] people, int id, in Matrix4x4 world, in ModelPose pose)
        {
            RefreshModels();
            if (people.Length == 0) return false;
            CatalogAsset person = people[(int)(math.hash(new int2(id, 0x9E0)) % (uint)people.Length)];
            return AssetModels.Draw(person.Key, world, pose);
        }

        /// <summary>
        /// The people models of the catalog, by id prefix in any package, so a
        /// mod adds people by naming them the same way. Wheelchair users and
        /// people with a pushchair are each a quarter as likely as other walkers.
        /// </summary>
        public static CatalogAsset[] PeopleFor(string prefix)
        {
            var result = new List<CatalogAsset>();
            foreach (CatalogAsset a in AssetCatalog.Current.Props)
            {
                string id = a.Definition.Id;
                if (!id.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                bool rare = id.Contains("wheelchair") || id.Contains("pushchair");
                for (int k = rare ? 1 : 4; k > 0; k--) result.Add(a);
            }

            return result.ToArray();
        }

        /// <summary>The road traffic side the models were picked for: buses board on the kerb side (<see cref="AssetCatalog.ForSide"/>).</summary>
        Core.Setup.TrafficSide m_ModelsSide;

        static Core.Setup.TrafficSide RoadSide => Core.Setup.GameSetup.Current?.TrafficSides.Road ?? Core.Setup.TrafficSide.Right;

        void RefreshModels()
        {
            if (m_ModelsFor == AssetCatalog.Generation && m_ModelsSide == RoadSide && m_ModelsRegions == Core.Regions.ActiveRegions.Version) return;
            m_ModelsSide = RoadSide;
            m_ModelsRegions = Core.Regions.ActiveRegions.Version;
            m_Models.Clear();
            m_Electric = null;
            m_Walkers = PeopleFor(WalkerPrefix);
            m_Riders = PeopleFor(RiderPrefix);
            m_ModelsFor = AssetCatalog.Generation;
        }

        /// <summary>How far a vehicle has gone, for its wheels: kept from frame to frame while it is drawn, starting at a different turn for each.</summary>
        double Travelled(int id, float3 position)
        {
            double travelled = (math.hash(new int2(id, 0x0D0)) % 1000u) * 0.01;
            if (m_Odometers.TryGetValue(id, out (double travelled, float3 last) odometer))
            {
                float step = math.distance(odometer.last, position);
                travelled = odometer.travelled + (step < LongestStep ? step : 0f);
            }

            m_OdometersNext[id] = (travelled, position);
            return travelled;
        }

        static readonly List<ScreenDoorOpening.Train> s_StandingTrains = new List<ScreenDoorOpening.Train>();

        /// <summary>The trains standing at a stop with their doors open or moving, as last drawn (#1679): the screen doors beside them open alike.</summary>
        internal static IReadOnlyList<ScreenDoorOpening.Train> StandingTrains => s_StandingTrains;

        /// <summary>
        /// Buses, trolleybuses and trams standing at a stop: out of traffic while
        /// they dwell, drawn where they pulled in, front at the stop, with their
        /// doors open from a moment after they stop until just before they leave.
        /// </summary>
        void DrawStanding(TrafficSim sim)
        {
            s_StandingTrains.Clear();
            Simulation.Transport.BusService buses = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Buses;
            if (buses == null) return;
            IReadOnlyList<Lane> lanes = sim.Network.Lanes;
            foreach (Simulation.Transport.BusService.Line line in buses.Lines)
            {
                for (int i = 0; i < line.Runs.Count; i++)
                {
                    Simulation.Transport.BusService.Run run = line.Runs[i];
                    if (run.Agent >= 0 || (run.At < 0 && !run.ShortLeg) || run.Lane < 0 || run.Lane >= lanes.Count || sim.Tick >= run.ReadyTick || line.IsAway(run)) continue;
                    Polyline path = lanes[run.Lane].Path;
                    // A pod is seen docked at a station (#1179), but not waiting short of one in a closed tube.
                    bool tube = lanes[run.Lane].InTube;
                    if (tube && run.ShortLeg && lanes[run.Lane].ClosedTube) continue;
                    // In its bay in a row of them, or queuing behind for one (#194).
                    float d = math.clamp(run.Distance - buses.StandBack(line, run), 0f, path.Length);
                    float3 front = OnLane(lanes[run.Lane], path.PointAt(d), line.Travel);
                    if (tube) front = Lifted(front);   // in the middle of its tube
                    // A train waiting at a passing place short of its stop keeps its doors shut.
                    float doors = run.ShortLeg || run.WaitingForBay ? 0f : ModelMotion.DoorOpening(sim.Tick, run.ArrivedTick, run.ReadyTick, SimConstants.TicksPerSecond);
                    // Its own train: a mixed fleet's type (#190), or the timber train its yard made it up as (#939).
                    AgentProfile profile = line.ProfileFor(run);
                    sbyte side = DoorSide(sim.Network, line, run, front, path.DirectionAt(d), profile.Length);
                    // The platform's screen doors open with the train's (#1679, StationPartsView).
                    if (doors > 0f && lanes[run.Lane].Kind == LaneKind.Rail)
                    {
                        float3 back = d >= profile.Length ? OnLane(lanes[run.Lane], path.PointAt(d - profile.Length), line.Travel) : front - path.DirectionAt(d) * profile.Length;
                        s_StandingTrains.Add(new ScreenDoorOpening.Train(front, back, doors, side));
                    }

                    // A freight train's wagons emptied and filled one by one while it is worked (#939).
                    float[] loads = CarLoads(buses, line, i, profile.Cars, true, sim.Tick);
                    // A passenger train's vehicles driven off and on its carriers through the stop (#1196); waiting short of it, they stay aboard.
                    float carrierShare = PassengerShare(line, i);
                    float carrierStop = run.ShortLeg || run.WaitingForBay ? float.NaN : Core.Transit.CarrierLoads.StopProgress(sim.Tick, run.ArrivedTick, run.ReadyTick);
                    // The track under a train of several cars, whole where its lane begins under it (#1345): TrafficPresenter.TrainWays.cs.
                    // A freight train on tracks of its own at a terminal, over all their pieces; a divided one's rakes each on its track (#1760).
                    System.Func<float, (float3 at, float3 dir)> behind = Standing(buses.StandingPose(line, run), tube)
                        ?? (profile.Cars > 1 ? TrainBehind(RunKey(line.Number, i), lanes[run.Lane], d, profile.Length, tube, line.Travel) : null);
                    // A hauled train's locomotive running round its coaches at a terminus (TrafficPresenter.RunRound.cs).
                    if (DrawRunningRound(line, run, behind, side, doors, sim.Tick, loads, carrierShare, carrierStop)) continue;
                    var pose = new ModelPose(0, doors, doorSide: side);
                    TrainPantographs pans = HasPantographs(profile)
                        ? Pantographs(RunKey(line.Number, i), profile.Cars, front, behind != null ? behind(profile.Length).at : path.PointAt(math.clamp(d - profile.Length, 0f, path.Length)),
                            lanes[run.Lane].Wired, sim.Tick)
                        : null;
                    if (behind != null)
                    {
                        TrainMirrors mirrors = Mirrors(RunKey(line.Number, i), profile.Cars, front, behind(profile.Length).at, sim.Tick);
                        DrawConsist(profile, RunKey(line.Number, i), behind, pose, pans, mirrors: mirrors, loads: loads, carrierShare: carrierShare, carrierStop: carrierStop,
                            divided: Simulation.Transport.BusService.Divided(run));
                        continue;
                    }

                    if (pans != null)
                    {
                        pans.Car(0, false, out float single, out float plusZ, out float minusZ);
                        pose = pose.WithPantographs(single, plusZ, minusZ);
                    }

                    m_LineSide = SideOfLine(line);
                    DrawModel(profile, line.Number * 1000 + i, new DrivenWay(sim, run.Lane, d, line.Travel), RunKey(line.Number, i), false, front, path.DirectionAt(d),
                        pose.WithLamps(LampEnd.Head, LampEnd.Tail), out _);
                }
            }
        }

        /// <summary>
        /// A run's pantographs (#919), made the first time it is seen, moved on to this
        /// tick: its front and back now tell a reversal, its lane whether it is under wires.
        /// </summary>
        TrainPantographs Pantographs(long key, int cars, float3 front, float3 back, bool underWire, ulong tick)
        {
            if (!m_Trains.TryGetValue(key, out TrainPantographs train))
            {
                train = new TrainPantographs();
                m_Trains[key] = train;
            }

            // Drawn once a frame: a run standing and running in the same frame moves on once.
            if (train.LastFrame != Time.frameCount)
            {
                train.Update(cars, front.x, front.z, back.x, back.z, underWire, tick, SimConstants.TicksPerSecond);
                train.LastFrame = Time.frameCount;
            }

            return train;
        }

        /// <summary>Whether a profile's train has pantographs: its end or its middle model, or a car of its formation, declares parts with the wire driver.</summary>
        bool HasPantographs(AgentProfile profile)
        {
            if (profile == null || profile.AssetKey == null) return false;
            if (m_PantographsFor != AssetCatalog.Current)
            {
                m_HasPantographs.Clear();
                m_Tilting.Clear();
                m_PantographsFor = AssetCatalog.Current;
            }

            if (UnitHas(profile.AssetKey, profile.MiddleAssetKey)) return true;
            // Units of different models coupled (#933): any unit's pantographs, not only the front one's.
            if (profile.FormationId != null)
            {
                foreach (Core.Transit.TransitVehicleType unit in Core.Transit.TransitVehicleCatalog.UnitsIn(Core.Transit.TransitVehicleCatalog.Type(profile.FormationId)))
                {
                    if (UnitHas(unit.AssetId, unit.MiddleAssetId)) return true;
                }
            }

            return false;

            bool UnitHas(string end, string middle)
            {
                if (end == null) return false;
                if (Has(end) || (middle != null && Has(middle))) return true;
                // Or a car of its formation (#932: a tilting unit's pantographs are on two of its middle cars).
                string[] formation = FormationKeys(AssetCatalog.Current.Find(end));
                if (formation == null) return false;
                foreach (string car in formation)
                {
                    if (Has(car)) return true;
                }

                return false;
            }

            bool Has(string key)
            {
                if (!m_HasPantographs.TryGetValue(key, out bool has))
                {
                    has = Declares(key);
                    m_HasPantographs[key] = has;
                }

                return has;
            }

            static bool Declares(string key)
            {
                AssetAnimation animation = AssetCatalog.Current.Find(key)?.Definition.Animation;
                if (animation == null) return false;
                foreach (AnimatedPart part in animation.Parts)
                {
                    if (part.Driver == AnimationDriver.Wire) return true;
                }

                return false;
            }
        }

        /// <summary>Forgets the trains not drawn for a while (gone, or their line removed).</summary>
        void ForgetOldTrains()
        {
            if (m_Trains.Count == 0 || Time.frameCount % 120 != 0) return;
            int before = Time.frameCount - ForgetTrainFrames;
            List<long> old = null;
            foreach (KeyValuePair<long, TrainPantographs> pair in m_Trains)
            {
                if (pair.Value.LastFrame < before) (old ??= new List<long>()).Add(pair.Key);
            }

            if (old != null)
            {
                foreach (long key in old) m_Trains.Remove(key);
            }

            old?.Clear();
            foreach (KeyValuePair<long, TrainTilt> pair in m_Tilts)
            {
                if (pair.Value.LastFrame < before) (old ??= new List<long>()).Add(pair.Key);
            }

            if (old != null)
            {
                foreach (long key in old) m_Tilts.Remove(key);
            }

            old?.Clear();
            foreach (KeyValuePair<long, TrainMirrors> pair in m_Mirrors)
            {
                if (pair.Value.LastFrame < before) (old ??= new List<long>()).Add(pair.Key);
            }

            if (old != null)
            {
                foreach (long key in old) m_Mirrors.Remove(key);
            }
        }

        /// <summary>A run's cab mirrors (#941), made the first time it is seen, moved on to this tick once a frame: its front and back tell a reversal.</summary>
        TrainMirrors Mirrors(long key, int cars, float3 front, float3 back, ulong tick)
        {
            if (!m_Mirrors.TryGetValue(key, out TrainMirrors train))
            {
                train = new TrainMirrors();
                m_Mirrors[key] = train;
            }

            if (train.LastFrame != Time.frameCount)
            {
                train.Update(cars, front.x, front.z, back.x, back.z, tick, SimConstants.TicksPerSecond);
                train.LastFrame = Time.frameCount;
            }

            return train;
        }

        /// <summary>A tilting run's leans (#932), made the first time it is seen, moved on to this tick once a frame.</summary>
        TrainTilt Tilt(long key, int cars, ulong tick)
        {
            if (!m_Tilts.TryGetValue(key, out TrainTilt train))
            {
                train = new TrainTilt();
                m_Tilts[key] = train;
            }

            if (train.LastFrame != Time.frameCount)
            {
                train.Begin(cars, tick, SimConstants.TicksPerSecond);
                train.LastFrame = Time.frameCount;
            }

            return train;
        }

        /// <summary>Whether a profile's train leans into curves (#932): its end model, its middle model or a car of its formation declares <c>tilt_max_deg</c>.</summary>
        bool Tilts(AgentProfile profile)
        {
            if (profile == null || profile.AssetKey == null) return false;
            if (m_PantographsFor != AssetCatalog.Current)
            {
                m_HasPantographs.Clear();
                m_Tilting.Clear();
                m_PantographsFor = AssetCatalog.Current;
            }

            string trainKey = profile.FormationId ?? profile.AssetKey;
            if (!m_Tilting.TryGetValue(trainKey, out bool tilts))
            {
                // Units of different models coupled (#933): the train leans only where every unit does; else its tilt is locked out.
                System.Collections.Generic.List<Core.Transit.TransitVehicleType> units = profile.FormationId == null ? null
                    : Core.Transit.TransitVehicleCatalog.UnitsIn(Core.Transit.TransitVehicleCatalog.Type(profile.FormationId));
                if (units != null && units.Count >= 2)
                {
                    var each = new System.Collections.Generic.List<bool>(units.Count);
                    foreach (Core.Transit.TransitVehicleType unit in units) each.Add(UnitLeans(unit.AssetId, unit.MiddleAssetId));
                    tilts = BodyTilt.TrainLeans(each);
                }
                else
                {
                    tilts = UnitLeans(profile.AssetKey, profile.MiddleAssetKey);
                }

                m_Tilting[trainKey] = tilts;
            }

            return tilts;

            bool UnitLeans(string end, string middle)
            {
                bool leans = Leans(end) || (middle != null && Leans(middle));
                string[] formation = FormationKeys(AssetCatalog.Current.Find(end));
                if (formation != null)
                {
                    foreach (string car in formation) leans |= Leans(car);
                }

                return leans;
            }

            static bool Leans(string key) => key != null && AssetCatalog.Current.Find(key)?.Definition.Spec.TiltMaxDegrees > 0;
        }

        /// <summary>The catalog keys of the cars a unit's formation names (#932, <c>formation</c>), front to back; null for none.</summary>
        string[] FormationKeys(CatalogAsset lead)
        {
            if (lead?.Package == null || lead.Definition.Spec.Formation.Length == 0) return null;
            if (m_FormationsFor != AssetCatalog.Generation)
            {
                m_Formations.Clear();
                m_FormationsFor = AssetCatalog.Generation;
            }

            if (!m_Formations.TryGetValue(lead.FullId, out string[] keys))
            {
                string[] ids = lead.Definition.Spec.Formation;
                keys = new string[ids.Length];
                for (int i = 0; i < ids.Length; i++) keys[i] = AssetDefinition.FullId(lead.Package.Id, ids[i]);
                m_Formations[lead.FullId] = keys;
            }

            return keys;
        }

        /// <summary>Whether the lane a vehicle is on, or the lane a turn it is on leads to, has overhead wires (#919: pantographs).</summary>
        static bool UnderWire(TrafficNetwork network, int traversable)
        {
            IReadOnlyList<Lane> lanes = network.Lanes;
            int lane = network.IsTurnTraversable(traversable)
                ? ((uint)(traversable - lanes.Count) < (uint)network.Turns.Count ? network.Turns[traversable - lanes.Count].ToLane : -1)
                : traversable;
            return (uint)lane < (uint)lanes.Count && lanes[lane].Wired;
        }

        /// <summary>Platform side of each railway lane where a train stands, worked out once per network (<see cref="DoorSide"/>).</summary>
        readonly Dictionary<int, sbyte> m_PlatformSide = new();
        TrafficNetwork m_PlatformSideFor;
        int m_PlatformSideLaid = -1;

        /// <summary>
        /// Which side a vehicle standing at a stop opens its doors: a bus or tram
        /// towards its stop, beside the kerb or the track; a train towards the
        /// platform really laid beside it (#1192: on one side, or both where
        /// there are platforms on both), and only where none is known the guess
        /// from the next track: the outer side of a double track, away from the
        /// other track (both sides on a single track).
        /// </summary>
        sbyte DoorSide(TrafficNetwork network, Simulation.Transport.BusService.Line line, Simulation.Transport.BusService.Run run, float3 front, float3 direction, float trainMetres)
        {
            if (line.Travel != TravelMode.Train)
            {
                float2 stop = line.Round[run.At].Position;
                return ModelMotion.SideOf(front.x, front.z, direction.x, direction.z, stop.x, stop.y);
            }

            // Worked out again when the network changes or the platforms are laid again.
            if (m_PlatformSideFor != network || m_PlatformSideLaid != OpenSquare.Presentation.Transport.TransportView.PlatformVersion)
            {
                m_PlatformSide.Clear();
                m_PlatformSideFor = network;
                m_PlatformSideLaid = OpenSquare.Presentation.Transport.TransportView.PlatformVersion;
            }

            int key = run.Lane * 4096 + (int)math.clamp(run.Distance / 10f, 0f, 4095f);
            if (m_PlatformSide.TryGetValue(key, out sbyte known)) return known;

            // The nearest other railway track beside the train, within a double track's spacing.
            const float Beside = 8f;
            bool found = false;
            float best = Beside, ox = 0f, oz = 0f;
            foreach (Lane other in network.Lanes)
            {
                if (other.Kind != LaneKind.Rail || other.Id == run.Lane || other.Length <= 0f) continue;
                for (float s = 0f; s <= other.Length; s += 4f)
                {
                    float3 p = other.Path.PointAt(s);
                    float dist = math.distance(p.xz, front.xz);
                    if (dist < best && math.abs(math.dot(math.normalizesafe(p.xz - front.xz), math.normalizesafe(direction.xz))) < 0.5f)
                    {
                        best = dist;
                        ox = p.x;
                        oz = p.z;
                        found = true;
                    }
                }
            }

            sbyte guess = ModelMotion.PlatformSide(front.x, front.z, direction.x, direction.z, found, ox, oz);
            sbyte side = ModelMotion.PlatformSideAt(front.x, front.z, direction.x, direction.z, trainMetres, OpenSquare.Presentation.Transport.TransportView.PlatformMiddles, guess);
            m_PlatformSide[key] = side;
            return side;
        }

        /// <summary>How far below the ground a lane must run to be drawn at its own height (a tunnel or deep cutting), metres.</summary>
        public const float BelowGroundFrom = 3f;

        /// <summary>How far above the ground a lane must run to be drawn at its own height: a deck cannot stand lower than it is deep, so every bridge, however low, is higher (#1765).</summary>
        public const float AboveGroundFrom = RoadEngineering.DeckDepth;

        /// <summary>
        /// On the ground, or at the lane's own height up on a viaduct or down
        /// in a tunnel (a metro train in its tunnel and at an underground
        /// station is drawn there, seen in the underground view; #16).
        /// </summary>
        public static float3 OnGround(float3 p) => OnGround(p, false);

        /// <summary>
        /// As <see cref="OnGround(float3)"/>, but always on the ground on a lane or turn that lies on it
        /// (<see cref="TrafficNetwork.OnSurface"/>, #1329): the curve of a long road over a hill runs metres off the road.
        /// Over water the lane's own height holds.
        /// </summary>
        public static float3 OnGround(float3 p, bool onSurface) => OnGround(p, onSurface, out _);

        /// <summary>As <see cref="OnGround(float3, bool)"/>, saying whether the point was laid on the ground (<paramref name="lies"/>) or kept its own height.</summary>
        static float3 OnGround(float3 p, bool onSurface, out bool lies)
        {
            float ground = MapSession.GroundHeight(p.x, p.z);
            bool off = p.y - ground > AboveGroundFrom || ground - p.y > BelowGroundFrom;
            // In a tunnel near its mouth the ground over it is still low (#1679): the road, not the ground, is what it runs on.
            off |= InBoreNearMouth(p);
            lies = !off || (onSurface && MapSession.HasMap && !MapSession.Current.IsWater(p.xz));
            if (lies) p.y = ground;
            // Over the road raised at a kerbside tram stop (#1561): on top of it, not in it.
            Core.Transit.RaisedRoads raised = Presentation.Roads.RoadMeshPresenter.Raised;
            if (raised.Count > 0) p.y += raised.RiseAt(p, onDeck: !lies);
            return p;
        }

        /// <summary>
        /// Where what moves on a lane or turn is drawn (#1746): on the ground or at the lane's own height
        /// (<see cref="OnGround(float3, bool)"/>), and over that on the surface it runs on, which the road mesh lays above
        /// the road's line (<see cref="TrafficNetwork.SurfaceOverLine(int, float3)"/>): wheels on the asphalt, feet on the
        /// pavement, down the dropped kerb and over the carriageway on a crossing. <paramref name="p"/> is a point of its
        /// path. Trams and trains (<paramref name="mode"/>) stay at the line, where their wires and platforms are measured from.
        /// </summary>
        public static float3 OnLane(TrafficNetwork network, int traversable, float3 p, TravelMode mode) =>
            OnPaving(p, network.OnSurface(traversable), RoadSurfaceLevels.RunsAtTheLine(mode) ? 0f : network.SurfaceOverLine(traversable, p));

        /// <summary>As <see cref="OnLane(TrafficNetwork, int, float3, TravelMode)"/>, for a point of a lane's own path.</summary>
        public static float3 OnLane(Lane lane, float3 p, TravelMode mode) =>
            OnPaving(p, lane.OnSurface, RoadSurfaceLevels.RunsAtTheLine(mode) ? 0f : lane.SurfaceOverLine);

        /// <summary>A point of a path on the paving <paramref name="over"/> metres above its road's line; none (0): as <see cref="OnGround(float3, bool)"/>.</summary>
        static float3 OnPaving(float3 p, bool onSurface, float over)
        {
            float3 at = OnGround(p, onSurface, out bool lies);
            if (!(over > 0f)) return at;
            // On a stop's raised kerb or platform (#1561): on top of it, not in it.
            Core.Transit.RaisedRoads raised = Presentation.Roads.RoadMeshPresenter.Raised;
            if (raised.Count > 0) over = math.max(over, RoadSurfaceLevels.Carriageway + raised.PavingAt(p, onDeck: !lies));
            at.y += over;
            return at;
        }

        static bool InBoreNearMouth(float3 p) => Core.Underground.TunnelBoreRegistry.NearMouth(p.x, p.z)
            && Core.Underground.TunnelBoreRegistry.TryLocate(new System.Numerics.Vector3(p.x, p.y + 0.5f, p.z), 0.5f, out _);

        /// <summary>How far back a pushing train looks for its slope, metres, so it knows which way it climbs at a short station on the level.</summary>
        const float PushTrendMetres = 80f;

        /// <summary>The trains (by run) whose pushing locomotive is behind its coaches now (#427, <see cref="DrawConsist"/>).</summary>
        readonly HashSet<long> m_LocoBehind = new();

        /// <summary>The run each running train of a line with a pushing locomotive is, by its agent: one key whether it runs or stands at a stop.</summary>
        readonly Dictionary<int, long> m_PushingRuns = new();

        static long RunKey(int line, int run) => ((long)line << 20) + run;

        void MapPushingRuns()
        {
            m_PushingRuns.Clear();
            m_PushPullBehind.Clear();
            m_PantographRuns.Clear();
            m_FreightRuns.Clear();
            m_PassengerRuns.Clear();
            m_SideOfAgent.Clear();
            m_AnyOwnSides = Simulation.Transport.TransportEditor.AnyOwnSides(World.DefaultGameObjectInjectionWorld.EntityManager); // #1729
            ForgetOldTrains();
            ForgetOldTails();
            ForgetOldTrainWays();
            Simulation.Transport.BusService buses = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Buses;
            if (buses == null) return;
            foreach (Simulation.Transport.BusService.Line line in buses.Lines)
            {
                MapSides(line); // #1729, TrafficPresenter.Sides.cs
                // Freight trains, whose wagons show their loads (#939), and passenger trains, whose vehicle carriers do (#1196; TrafficPresenter.Loads.cs).
                MapFreightRuns(line);
                // Runs whose vehicles have pantographs (#919), tilt (#932) or bend (#1330): each keeps its cars' across frames, running or standing.
                if (HasPantographs(line.Profile) || Tilts(line.Profile) || SectionsOf(line.Profile?.AssetKey) != null || (line.Profile != null && line.Profile.Cars > 1))
                {
                    for (int i = 0; i < line.Runs.Count; i++)
                    {
                        if (line.Runs[i].Agent >= 0) m_PantographRuns[line.Runs[i].Agent] = RunKey(line.Number, i);
                    }
                }

                if (line.Profile == null || line.Profile.EndCars != 1 || line.Profile.AssetKey == null ||
                    AssetCatalog.Current.Find(line.Profile.AssetKey) is not CatalogAsset lead) continue;
                if (lead.Definition.Spec.PushPull)
                {
                    MapPushPullRuns(line);
                    continue;
                }

                if (!lead.Definition.Spec.PushesUphill) continue;
                for (int i = 0; i < line.Runs.Count; i++)
                {
                    if (line.Runs[i].Agent >= 0) m_PushingRuns[line.Runs[i].Agent] = RunKey(line.Number, i);
                }
            }
        }

        /// <summary>
        /// A train: each car a model, one after another back along the way the
        /// front came (<paramref name="behind"/> gives the point and heading so
        /// far behind the front), each taking its share of the train's length by
        /// its model's. The end cars are the end model, the last one
        /// turned round when the train has a cab at each end; those between are
        /// the middle model, or each its own where the end model names a
        /// formation (#932), the back half of the unit turned round; a pushing
        /// rack locomotive is drawn at the downhill end (#427). A tilting car
        /// leans into the curve at <paramref name="speed"/> (#932, <see cref="BodyTilt"/>),
        /// eased by <paramref name="tilt"/>. A freight train's wagons show their
        /// <paramref name="loads"/>, by car (#939). With no loads given, a passenger train's vehicle
        /// carriers (#1196: cars whose models have load parts) show it <paramref name="carrierShare"/>
        /// full, or <paramref name="carrierStop"/> of the way through a stop (NaN running;
        /// <see cref="CarrierCarLoads"/>). False when the models are not loaded.
        /// </summary>
        bool DrawConsist(AgentProfile profile, long pushKey, System.Func<float, (float3 at, float3 dir)> behind, in ModelPose pose, TrainPantographs pans = null,
            float speed = 0f, TrainTilt tilt = null, TrainMirrors mirrors = null, float[] loads = null, float carrierShare = float.NaN, float carrierStop = float.NaN, bool divided = false)
        {
            if (profile.AssetKey == null || AssetCatalog.Current.Find(profile.AssetKey) is not CatalogAsset lead) return false;
            string middle = profile.MiddleAssetKey ?? profile.AssetKey;
            string[] formation = FormationKeys(lead);
            // A push-pull train's locomotive trails on the way back (TrafficPresenter.RunRound.cs): the whole train is turned round.
            bool pushPullBack = profile.EndCars == 1 && m_PushPullBehind.Contains(pushKey) && lead.Definition.Spec.PushPull;
            // Coupled units (#209): each unit has its own end cars, the back one turned round.
            int unitCars = Core.Transit.TransitVehicleCatalog.CarsPerUnit(profile.AssetKey, profile.Cars);
            // A rack locomotive that pushes (#427) stays at the downhill end: behind its coaches on the climb.
            bool locoBehind = false;
            if (profile.EndCars == 1 && lead.Definition.Spec.PushesUphill)
            {
                float front = behind(0f).at.y, back = behind(math.max(profile.Length, PushTrendMetres)).at.y;
                locoBehind = !Core.Transit.RackTrains.LocoAtFront(true, front, back, !m_LocoBehind.Contains(pushKey));
                if (locoBehind) m_LocoBehind.Add(pushKey);
                else m_LocoBehind.Remove(pushKey);
            }

            // Each car's model, whether it is drawn turned round, and the lengths of all of them, before any is drawn.
            EnsureConsistModels(profile.Cars);

            double modelled = 0;
            // Units of different models coupled (#933): each unit's cars are its own model's.
            System.Collections.Generic.List<Core.Transit.TransitVehicleType> mixed = profile.FormationId == null ? null
                : Core.Transit.TransitVehicleCatalog.UnitsIn(Core.Transit.TransitVehicleCatalog.Type(profile.FormationId));
            if (mixed != null && mixed.Count < 2) mixed = null;
            int unit = 0, unitStart = 0;
            for (int k = 0; k < profile.Cars; k++)
            {
                int inUnit = k % unitCars, uCars = unitCars;
                string uEnd = profile.AssetKey, uMiddle = middle;
                string[] uFormation = formation;
                if (mixed != null)
                {
                    while (unit < mixed.Count - 1 && k >= unitStart + System.Math.Max(1, mixed[unit].Cars)) unitStart += System.Math.Max(1, mixed[unit++].Cars);
                    uCars = System.Math.Max(1, mixed[unit].Cars);
                    inUnit = System.Math.Min(k - unitStart, uCars - 1);
                    uEnd = mixed[unit].AssetId;
                    uMiddle = mixed[unit].MiddleAssetId ?? uEnd;
                    uFormation = FormationKeys(AssetCatalog.Current.Find(uEnd));
                }

                bool reversed = (profile.EndCars >= 2 && inUnit == uCars - 1) || pushPullBack;
                bool end = locoBehind || pushPullBack ? inUnit == uCars - 1 : inUnit == 0 || reversed;
                string key = uMiddle;
                if (end) key = uEnd;
                else if (MixedCarKey(loads, k) is string wagon) key = wagon; // a mixed freight train's own (#1364)
                else if (uFormation != null)
                {
                    // The formation's car at this place between the end cars; a unit with a cab each end has its back half turned round.
                    int between = inUnit - (locoBehind || pushPullBack || profile.EndCars < 1 ? 0 : 1);
                    if ((uint)between < (uint)uFormation.Length) key = uFormation[between];
                    if (Core.Transit.TransitVehicleCatalog.FormationCarTurned(inUnit, uCars, profile.EndCars)) reversed = true;
                }

                if (AssetCatalog.Current.Find(key) is not CatalogAsset model) return false;
                s_ConsistModels[k] = model;
                s_ConsistReversed[k] = reversed;
                modelled += model.Definition.DepthMetres;
            }

            // A passenger train's vehicle carriers, now each car's model is known (#1196); a freight train keeps its wagons' loads (#939).
            loads ??= CarrierCarLoads(profile.Cars, carrierShare, carrierStop);

            // The models' lengths, scaled to the train's (they are the same for a train made from its models' figures).
            float scale = modelled > 0.1 ? (float)(profile.Length / modelled) : 1f;
            float along = 0f;
            for (int k = 0; k < profile.Cars; k++)
            {
                CatalogAsset model = s_ConsistModels[k];
                bool reversed = s_ConsistReversed[k];
                float length = (float)model.Definition.DepthMetres * scale;
                // Each car drawn front at its own front; a turned-round car's front is the back of the train.
                // Where a divided train is parted, both ends of a car are on the car's own track (#1760).
                System.Func<float, (float3 at, float3 dir)> under = divided ? Within(behind, along, along + length) : behind;
                (float3 at, float3 dir) = under(reversed ? along + length : along);
                (float3 farAt, float3 farDir) = under(reversed ? along : along + length);
                float3 travel = dir;
                if (reversed) dir = -dir;
                float3 f = math.normalizesafe(new float3(dir.x, 0f, dir.z), new float3(0f, 0f, 1f));
                float3 c = at - f * (float)(model.Definition.DepthMetres * 0.5);
                // A car of an articulated unit has both its ends on the track (#941): turned along the chord between
                // them, so where two cars meet over their shared bogie their ends meet on curves too. Others as before.
                bool byEnds = false;
                if (model.Definition.Spec.Articulated && CarPlacement.Between(at.x, at.y, at.z, farAt.x, farAt.y, farAt.z, out float cx, out float cy, out float cz, out float chordX, out float chordZ))
                {
                    f = new float3(chordX, 0f, chordZ);
                    c = new float3(cx, cy, cz);
                    byEnds = true;
                }
                // A turned-round car sees the platform on its other hand.
                ModelPose carPose = reversed ? pose.TurnedRound() : pose;
                // Each car's own pantographs, by its place in the train as first seen (#919).
                if (pans != null)
                {
                    pans.Car(k, reversed, out float single, out float plusZ, out float minusZ);
                    carPose = carPose.WithPantographs(single, plusZ, minusZ);
                }

                // A tilting car leans into the curve along it (#932): the way its far end points against its near end's, left of the way the train goes positive.
                double tiltMax = model.Definition.Spec.TiltMaxDegrees;
                if (tilt != null && tiltMax > 0)
                {
                    float3 other = farDir;
                    float3 frontDir = reversed ? other : travel, backDir = reversed ? travel : other;
                    float curvature = BodyTilt.Curvature(backDir.x, backDir.z, frontDir.x, frontDir.z, length);
                    float lean = tilt.Car(k, BodyTilt.TargetDegrees(curvature, speed, tiltMax));
                    carPose = carPose.WithLean(reversed ? -lean : lean, LeanPivotMetres);
                }

                // Headlights at the train's front, tail lights at its back; the ends between stay dark (#932).
                ModelMotion.CarLamps(k, profile.Cars, reversed, out LampEnd lampsPlusZ, out LampEnd lampsMinusZ);
                carPose = carPose.WithLamps(lampsPlusZ, lampsMinusZ);
                // Cab mirrors out on the leading cab (#941): eased by the run's, or where they should be for a train of no run.
                float mirrorsPlusZ = ModelMotion.MirrorTarget(lampsPlusZ), mirrorsMinusZ = ModelMotion.MirrorTarget(lampsMinusZ);
                mirrors?.Car(k, reversed, out mirrorsPlusZ, out mirrorsMinusZ);
                carPose = carPose.WithMirrors(mirrorsPlusZ, mirrorsMinusZ);
                carPose = WithCarLoad(carPose, loads, k);
                // On the slope of the track under it (#1331), and bent on it if it has body sections (#1330): TrafficPresenter.Sections.cs.
                DrawCar(model, under, along, length, reversed, byEnds, c, f, carPose);
                along += length;
            }

            return true;
        }

        /// <summary>The way under one car of a train, from its front to its back, a hair inside both.</summary>
        static System.Func<float, (float3 at, float3 dir)> Within(System.Func<float, (float3 at, float3 dir)> behind, float front, float back) =>
            b => behind(math.clamp(b, front + 0.02f, back - 0.02f));

        /// <summary>The cars of the train being drawn (<see cref="DrawConsist"/>), reused from train to train.</summary>
        static CatalogAsset[] s_ConsistModels = System.Array.Empty<CatalogAsset>();
        static bool[] s_ConsistReversed = System.Array.Empty<bool>();

        /// <summary>Makes <see cref="s_ConsistModels"/> and <see cref="s_ConsistReversed"/> long enough for a train of <paramref name="cars"/>.</summary>
        static void EnsureConsistModels(int cars)
        {
            if (s_ConsistModels.Length >= cars) return;
            s_ConsistModels = new CatalogAsset[cars];
            s_ConsistReversed = new bool[cars];
        }

        /// <summary>
        /// Draws a vehicle as a package model of the right kind (<see cref="RoleFor"/>)
        /// at its real size, its front at the agent's front. The model is picked from the
        /// agent's id, so a car keeps its look for the whole trip. False when no model
        /// fits or it is still loading: the caller draws the stand-in box. It stands on the
        /// slope and bends on the way it came (<see cref="DrawOnRoad"/>); gives where the
        /// model stands (<paramref name="world"/>), for a rider to sit on it. A delivery's
        /// model is one for its <paramref name="load"/> (<see cref="ModelsFor"/>).
        /// </summary>
        bool DrawModel(AgentProfile profile, int id, in DrivenWay way, long tailKey, bool rigid, float3 front, float3 direction, in ModelPose pose, out Matrix4x4 world, StockClass? load = null)
        {
            RefreshModels();
            world = Matrix4x4.identity;
            if (profile.AssetKey != null && AssetCatalog.Current.Find(profile.AssetKey) is CatalogAsset found)
            {
                // A line keeps its base vehicle; where traffic keeps left (on its own streets, #1729), its left-hand version is drawn.
                CatalogAsset exact = AssetCatalog.Current.ForSide(found, m_LineSide ?? m_ModelsSide);
                return DrawOnRoad(exact, way, tailKey, rigid, front, direction, pose, out world);
            }

            (AgentProfile, int) key = (profile, load.HasValue ? (int)load.Value : -1);
            if (!m_Models.TryGetValue(key, out CatalogAsset[] models))
            {
                m_Models[key] = models = ModelsFor(profile, load);
            }

            // Electric cars on their battery (see ParkingTraffic) are drawn as battery cars.
            if (profile == AgentProfile.Car && m_Parking != null && m_Parking.IsElectric(id))
            {
                m_Electric ??= System.Array.FindAll(models, m => m.Definition.Spec != null && m.Definition.Spec.Primary == EnergySource.Battery);
                if (m_Electric.Length > 0)
                {
                    models = m_Electric;
                }
            }

            if (models.Length == 0) return false;
            CatalogAsset model = models[(int)(math.hash(new int2(id, 0x5EED)) % (uint)models.Length)];
            return DrawOnRoad(model, way, tailKey, rigid, front, direction, pose, out world);
        }

        /// <summary>
        /// What a traffic agent is, as vehicle roles: buses, lorries and vans for freight,
        /// bicycles, private cars. Trams and trolleybuses carry their role (or their exact model) in the profile their line gives them,
        /// delivery vans theirs ("van"), and tank lorries their exact model.
        /// </summary>
        public static string[] RoleFor(AgentProfile profile) =>
            profile.Role != null ? new[] { profile.Role }
            : profile == AgentProfile.Bus ? new[] { "bus" }
            // Lorries by their class too: a copy of a profile (dangerous goods, issue #235; a loaded game's) is not the same object.
            : profile == AgentProfile.Truck || (profile.Class & VehicleClasses.Lorry) != 0 ? new[] { "lorry", "van" }
            : profile == AgentProfile.Bike ? new[] { "bicycle" }
            : new[] { "car" };

        /// <summary>What vehicles of a role move on: rail for trams, trains and the other railway roles, else road.</summary>
        public static VehicleMode ModeOf(string role) =>
            role == "tram" || role == "train" || role == "metro" || role == "locomotive" || role == "wagon" ? VehicleMode.Rail : VehicleMode.Road;

        /// <summary>
        /// Vehicles of the agent's roles (on road, or rail for railway roles: <see cref="ModeOf"/>) that fit the lane space it
        /// takes (its length, with a little slack), in catalog order: only the game's world regions', and their own first
        /// where they have any (#962, <see cref="Core.Regions.ActiveRegions"/>). A delivery with a known <paramref name="load"/>, and
        /// any lorry, only those for it (<see cref="LorryCargo.Keep"/>): no box of machine parts in a tank lorry.
        /// </summary>
        public static CatalogAsset[] ModelsFor(AgentProfile profile, StockClass? load = null)
        {
            float longest = profile.Length * 1.1f + 0.5f;
            var result = new List<CatalogAsset>();
            foreach (string role in RoleFor(profile))
            {
                foreach (CatalogAsset v in AssetCatalog.Current.VehiclesFor(role, ModeOf(role)))
                {
                    if (v.Definition.DepthMetres <= longest && AssetCatalog.FitsSide(v, RoadSide) && Core.Regions.ActiveRegions.Shows(v.Definition)) result.Add(v);
                }
            }

            bool lorry = profile.Role == null && (profile.Class & VehicleClasses.Lorry) != 0;
            if (lorry || (load.HasValue && profile.Role == "van")) LorryCargo.Keep(result, v => v.Definition, load ?? StockClass.General, profile.Length);
            Core.Regions.ActiveRegions.KeepOwnFirst(result, v => v.Definition);
            return result.ToArray();
        }

        void Draw(List<Matrix4x4> matrices, Material material)
        {
            var parameters = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }

        void DrawNetwork(TrafficNetwork network)
        {
            if (m_MeshNetwork != network)
            {
                Destroy(m_LaneMesh);
                Destroy(m_SidewalkMesh);
                m_LaneMesh = BuildStrips(network, false, 3.5f);
                m_SidewalkMesh = BuildStrips(network, true, 2.5f);
                m_MeshNetwork = network;
            }

            Graphics.RenderMesh(new RenderParams(CityMaterials.Lit(LaneColor)), m_LaneMesh, 0, Matrix4x4.identity);
            Graphics.RenderMesh(new RenderParams(CityMaterials.Lit(SidewalkColor)), m_SidewalkMesh, 0, Matrix4x4.identity);
        }

        static Mesh BuildStrips(TrafficNetwork network, bool walkways, float width)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            void Strip(Polyline path, float w)
            {
                int first = vertices.Count;
                for (int i = 0; i < path.PointCount; i++)
                {
                    float3 p = path[i];
                    float3 dir = math.normalizesafe(path[math.min(i + 1, path.PointCount - 1)] - path[math.max(i - 1, 0)]);
                    float3 side = new float3(dir.z, 0f, -dir.x) * (w * 0.5f);
                    float y = MapSession.GroundHeight(p.x, p.z) + (walkways ? 0.2f : 0.12f);
                    vertices.Add(new Vector3(p.x + side.x, y, p.z + side.z));
                    vertices.Add(new Vector3(p.x - side.x, y, p.z - side.z));
                    if (i > 0)
                    {
                        int a = first + (i - 1) * 2;
                        triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                    }
                }
            }

            foreach (Lane lane in network.Lanes)
            {
                if (lane.IsWalkway == walkways)
                {
                    Strip(lane.Path, width);
                }
            }

            foreach (Turn turn in network.Turns)
            {
                if (turn.IsWalking == walkways)
                {
                    Strip(turn.Path, walkways ? 2f : width);
                }
            }

            var mesh = new Mesh { name = walkways ? "Traffic sidewalks" : "Traffic lanes", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
