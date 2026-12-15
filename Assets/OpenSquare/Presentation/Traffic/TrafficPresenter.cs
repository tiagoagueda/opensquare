using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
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
        readonly Dictionary<AgentProfile, CatalogAsset[]> m_Models = new();
        int m_ModelsFor = -1;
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
            foreach (int id in sim.Active)
            {
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished || id == hidden)
                {
                    continue;
                }

                // Off screen: not posed or drawn (#554). A train's cars reach far behind its front, so trains are always drawn.
                if (cull && agent.Profile.Cars <= 1 && agent.Spawned && !OnScreen(agent.CurrentStep.Traversable))
                {
                    if (m_Odometers.TryGetValue(id, out (double travelled, float3 last) kept)) m_OdometersNext[id] = kept;
                    continue;
                }

                sim.GetDrawPose(agent, out float3 position, out float3 direction); // a queue's distances worked out once a frame (#554)
                // On the ground, follow it; up on a viaduct or down in a tunnel, the lane's own height.
                position = OnGround(position);
                if (agent.IsVehicle && sim.IsStoppedByIncident(agent)) direction = Wrecked(sim, agent, position, direction); // TrafficPresenter.Wrecks.cs (#580)
                var heading = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z).normalized + new Vector3(0f, 0f, 1e-4f));
                if (agent.IsVehicle)
                {
                    // A package model of the right kind; a box while none fits or it loads.
                    var pose = new ModelPose(Travelled(agent.Id, position), 0f, ModelMotion.Gait(agent.Speed));
                    // Pantographs (#919): each car's, kept by its run; a vehicle of no run has them where they should be.
                    TrainPantographs pans = null;
                    // Body tilt on curves (#932): each car's lean, kept by its run.
                    TrainTilt tilt = null;
                    if (m_PantographRuns.TryGetValue(agent.Id, out long pansKey) && Tilts(agent.Profile)) tilt = Tilt(pansKey, agent.Profile.Cars, sim.Tick);
                    if (m_PantographRuns.TryGetValue(agent.Id, out pansKey) && HasPantographs(agent.Profile))
                    {
                        float3 back = position - math.normalizesafe(direction) * agent.Profile.Length;
                        if (agent.Profile.Cars > 1)
                        {
                            sim.GetDrawPoseBehind(agent, agent.Profile.Length, out float3 b, out float3 _);
                            back = b;
                        }

                        pans = Pantographs(pansKey, agent.Profile.Cars, position, back, UnderWire(sim.Network, agent.CurrentStep.Traversable), sim.Tick);
                    }

                    // Cab mirrors (#941): out on the leading cab, kept by its run.
                    TrainMirrors mirrors = null;
                    if (agent.Profile.Cars > 1 && m_PantographRuns.TryGetValue(agent.Id, out long mirrorsKey))
                    {
                        sim.GetDrawPoseBehind(agent, agent.Profile.Length, out float3 mirrorsBack, out float3 _);
                        mirrors = Mirrors(mirrorsKey, agent.Profile.Cars, position, mirrorsBack, sim.Tick);
                    }

                    if (agent.Profile.Cars > 1)
                    {
                        TrafficAgent train = agent;
                        long pushKey = m_PushingRuns.TryGetValue(agent.Id, out long runKey) ? runKey : (1L << 40) + agent.Id;
                        // A freight train's wagons as full as the goods aboard (#939).
                        float[] loads = m_FreightRuns.TryGetValue(agent.Id, out var freight)
                            ? CarLoads(World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Buses, freight.line, freight.run, agent.Profile.Cars, false, sim.Tick)
                            : null;
                        if (DrawConsist(agent.Profile, pushKey, back =>
                        {
                            sim.GetDrawPoseBehind(train, back, out float3 p, out float3 dir);
                            return (OnGround(p), dir);
                        }, pose, pans, agent.Speed, tilt, mirrors, loads)) continue;
                    }

                    if (pans != null)
                    {
                        pans.Car(0, false, out float single, out float plusZ, out float minusZ);
                        pose = pose.WithPantographs(single, plusZ, minusZ);
                    }

                    // A vehicle alone: headlights at its front, tail lights at its back (#932: models with lamp parts).
                    pose = pose.WithLamps(LampEnd.Head, LampEnd.Tail);
                    if (DrawModel(agent.Profile, agent.Id, position, direction, pose, out Vector3 at, out float yaw))
                    {
                        // A cyclist on the bicycle: the rider is modelled in the bicycle's own coordinates.
                        // A motorcyclist sits on the motorcycle the same way (issue #926).
                        if (agent.Mode == TravelMode.Bike || (agent.Profile.Class & VehicleClasses.Motorcycle) != 0)
                        {
                            DrawPerson(m_Riders, agent.Id, at, yaw, pose);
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
                    if (DrawPerson(m_Walkers, agent.Id, position, AssetModels.YawOf(math.normalizesafe(direction.xz, new float2(0f, 1f))), pose)) continue;
                    m_People.Add(Matrix4x4.TRS((Vector3)position + Vector3.up * 0.9f, heading, new Vector3(0.5f, 1.8f, 0.5f)));
                }
            }

            (m_Odometers, m_OdometersNext) = (m_OdometersNext, m_Odometers);
            m_OdometersNext.Clear();
            DrawStanding(sim);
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
        /// the whole way), standing at <paramref name="at"/>. False while none
        /// is loaded: the caller draws the stand-in.
        /// </summary>
        bool DrawPerson(CatalogAsset[] people, int id, Vector3 at, float yaw, in ModelPose pose)
        {
            RefreshModels();
            if (people.Length == 0) return false;
            CatalogAsset person = people[(int)(math.hash(new int2(id, 0x9E0)) % (uint)people.Length)];
            return AssetModels.Draw(person.Key, at, yaw, pose);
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
            if (m_ModelsFor == AssetCatalog.Generation && m_ModelsSide == RoadSide) return;
            m_ModelsSide = RoadSide;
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

        /// <summary>
        /// Buses, trolleybuses and trams standing at a stop: out of traffic while
        /// they dwell, drawn where they pulled in, front at the stop, with their
        /// doors open from a moment after they stop until just before they leave.
        /// </summary>
        void DrawStanding(TrafficSim sim)
        {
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
                    // In its bay in a row of them, or queuing behind for one (#194).
                    float d = math.clamp(run.Distance - buses.StandBack(line, run), 0f, path.Length);
                    float3 front = OnGround(path.PointAt(d));
                    // A train waiting at a passing place short of its stop keeps its doors shut.
                    float doors = run.ShortLeg || run.WaitingForBay ? 0f : ModelMotion.DoorOpening(sim.Tick, run.ArrivedTick, run.ReadyTick, SimConstants.TicksPerSecond);
                    sbyte side = DoorSide(sim.Network, line, run, front, path.DirectionAt(d));
                    // Its own train: a mixed fleet's type (#190), or the timber train its yard made it up as (#939).
                    AgentProfile profile = line.ProfileFor(run);
                    // A freight train's wagons emptied and filled one by one while it is worked (#939).
                    float[] loads = CarLoads(buses, line, i, profile.Cars, true, sim.Tick);
                    // A hauled train's locomotive running round its coaches at a terminus (TrafficPresenter.RunRound.cs).
                    if (DrawRunningRound(line, run, path, d, side, doors, sim.Tick, loads)) continue;
                    var pose = new ModelPose(0, doors, doorSide: side);
                    TrainPantographs pans = HasPantographs(profile)
                        ? Pantographs(RunKey(line.Number, i), profile.Cars, front, path.PointAt(math.clamp(d - profile.Length, 0f, path.Length)), lanes[run.Lane].Wired, sim.Tick)
                        : null;
                    if (profile.Cars > 1)
                    {
                        TrainMirrors mirrors = Mirrors(RunKey(line.Number, i), profile.Cars, front,
                            path.PointAt(math.clamp(d - profile.Length, 0f, path.Length)), sim.Tick);
                        DrawConsist(profile, RunKey(line.Number, i), back =>
                        {
                            float b = math.clamp(d - back, 0f, path.Length);
                            return (OnGround(path.PointAt(b)), path.DirectionAt(b));
                        }, pose, pans, mirrors: mirrors, loads: loads);
                        continue;
                    }

                    if (pans != null)
                    {
                        pans.Car(0, false, out float single, out float plusZ, out float minusZ);
                        pose = pose.WithPantographs(single, plusZ, minusZ);
                    }

                    DrawModel(profile, line.Number * 1000 + i, front, path.DirectionAt(d), pose.WithLamps(LampEnd.Head, LampEnd.Tail), out _, out _);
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

            if (Has(profile.AssetKey) || (profile.MiddleAssetKey != null && Has(profile.MiddleAssetKey))) return true;
            // Or a car of its formation (#932: a tilting unit's pantographs are on two of its middle cars).
            string[] formation = FormationKeys(AssetCatalog.Current.Find(profile.AssetKey));
            if (formation == null) return false;
            foreach (string car in formation)
            {
                if (Has(car)) return true;
            }

            return false;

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

            if (!m_Tilting.TryGetValue(profile.AssetKey, out bool tilts))
            {
                tilts = Leans(profile.AssetKey) || (profile.MiddleAssetKey != null && Leans(profile.MiddleAssetKey));
                string[] formation = FormationKeys(AssetCatalog.Current.Find(profile.AssetKey));
                if (formation != null)
                {
                    foreach (string car in formation) tilts |= Leans(car);
                }

                m_Tilting[profile.AssetKey] = tilts;
            }

            return tilts;

            static bool Leans(string key) => AssetCatalog.Current.Find(key)?.Definition.Spec.TiltMaxDegrees > 0;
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

        /// <summary>
        /// Which side a vehicle standing at a stop opens its doors: a bus or tram
        /// towards its stop, beside the kerb or the track; a train towards its
        /// platform, on the outer side of a double track, away from the other
        /// track (both sides on a single track, platforms on either hand).
        /// </summary>
        sbyte DoorSide(TrafficNetwork network, Simulation.Transport.BusService.Line line, Simulation.Transport.BusService.Run run, float3 front, float3 direction)
        {
            if (line.Travel != TravelMode.Train)
            {
                float2 stop = line.Round[run.At].Position;
                return ModelMotion.SideOf(front.x, front.z, direction.x, direction.z, stop.x, stop.y);
            }

            if (m_PlatformSideFor != network)
            {
                m_PlatformSide.Clear();
                m_PlatformSideFor = network;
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

            sbyte side = ModelMotion.PlatformSide(front.x, front.z, direction.x, direction.z, found, ox, oz);
            m_PlatformSide[key] = side;
            return side;
        }

        /// <summary>How far below the ground a lane must run to be drawn at its own height (a tunnel or deep cutting), metres.</summary>
        public const float BelowGroundFrom = 3f;

        /// <summary>
        /// On the ground, or at the lane's own height up on a viaduct or down
        /// in a tunnel (a metro train in its tunnel and at an underground
        /// station is drawn there, seen in the underground view; #16).
        /// </summary>
        public static float3 OnGround(float3 p)
        {
            float ground = MapSession.GroundHeight(p.x, p.z);
            p.y = p.y - ground > RoadEngineering.ViaductFrom * 0.5f || ground - p.y > BelowGroundFrom ? p.y : ground;
            return p;
        }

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
            ForgetOldTrains();
            Simulation.Transport.BusService buses = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<Simulation.Transport.TransportSystem>()?.Buses;
            if (buses == null) return;
            foreach (Simulation.Transport.BusService.Line line in buses.Lines)
            {
                // Freight trains, whose wagons show their loads (#939, TrafficPresenter.Loads.cs).
                MapFreightRuns(line);
                // Runs whose vehicles have pantographs (#919) or tilt (#932): each keeps its cars' across frames, running or standing.
                if (HasPantographs(line.Profile) || Tilts(line.Profile) || (line.Profile != null && line.Profile.Cars > 1))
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
        /// <paramref name="loads"/>, by car (#939). False when the models are not loaded.
        /// </summary>
        bool DrawConsist(AgentProfile profile, long pushKey, System.Func<float, (float3 at, float3 dir)> behind, in ModelPose pose, TrainPantographs pans = null,
            float speed = 0f, TrainTilt tilt = null, TrainMirrors mirrors = null, float[] loads = null)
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
            if (s_ConsistModels.Length < profile.Cars)
            {
                s_ConsistModels = new CatalogAsset[profile.Cars];
                s_ConsistReversed = new bool[profile.Cars];
            }

            double modelled = 0;
            for (int k = 0; k < profile.Cars; k++)
            {
                int inUnit = k % unitCars;
                bool reversed = (profile.EndCars >= 2 && inUnit == unitCars - 1) || pushPullBack;
                bool end = locoBehind || pushPullBack ? inUnit == unitCars - 1 : inUnit == 0 || reversed;
                string key = middle;
                if (end) key = profile.AssetKey;
                else if (formation != null)
                {
                    // The formation's car at this place between the end cars; a unit with a cab each end has its back half turned round.
                    int between = inUnit - (locoBehind || pushPullBack || profile.EndCars < 1 ? 0 : 1);
                    if ((uint)between < (uint)formation.Length) key = formation[between];
                    if (Core.Transit.TransitVehicleCatalog.FormationCarTurned(inUnit, unitCars, profile.EndCars)) reversed = true;
                }

                if (AssetCatalog.Current.Find(key) is not CatalogAsset model) return false;
                s_ConsistModels[k] = model;
                s_ConsistReversed[k] = reversed;
                modelled += model.Definition.DepthMetres;
            }

            // The models' lengths, scaled to the train's (they are the same for a train made from its models' figures).
            float scale = modelled > 0.1 ? (float)(profile.Length / modelled) : 1f;
            float along = 0f;
            for (int k = 0; k < profile.Cars; k++)
            {
                CatalogAsset model = s_ConsistModels[k];
                bool reversed = s_ConsistReversed[k];
                float length = (float)model.Definition.DepthMetres * scale;
                // Each car drawn front at its own front; a turned-round car's front is the back of the train.
                (float3 at, float3 dir) = behind(reversed ? along + length : along);
                (float3 farAt, float3 farDir) = behind(reversed ? along : along + length);
                float3 travel = dir;
                if (reversed) dir = -dir;
                float3 f = math.normalizesafe(new float3(dir.x, 0f, dir.z), new float3(0f, 0f, 1f));
                float3 c = at - f * (float)(model.Definition.DepthMetres * 0.5);
                // A car of an articulated unit has both its ends on the track (#941): turned along the chord between
                // them, so where two cars meet over their shared bogie their ends meet on curves too. Others as before.
                if (model.Definition.Spec.Articulated && CarPlacement.Between(at.x, at.y, at.z, farAt.x, farAt.y, farAt.z, out float cx, out float cy, out float cz, out float chordX, out float chordZ))
                {
                    f = new float3(chordX, 0f, chordZ);
                    c = new float3(cx, cy, cz);
                    at.y = cy;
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
                AssetModels.Draw(model.Key, new Vector3(c.x, at.y, c.z), AssetModels.YawOf(f.xz), carPose);
                along += length;
            }

            return true;
        }

        /// <summary>The cars of the train being drawn (<see cref="DrawConsist"/>), reused from train to train.</summary>
        static CatalogAsset[] s_ConsistModels = System.Array.Empty<CatalogAsset>();
        static bool[] s_ConsistReversed = System.Array.Empty<bool>();

        /// <summary>
        /// Draws a vehicle as a package model of the right kind (<see cref="RoleFor"/>)
        /// at its real size, its front at the agent's front. The model is picked from the
        /// agent's id, so a car keeps its look for the whole trip. False when no model
        /// fits or it is still loading: the caller draws the stand-in box. Gives where the
        /// model's origin stands and its yaw, for a rider to sit on it.
        /// </summary>
        bool DrawModel(AgentProfile profile, int id, float3 front, float3 direction, in ModelPose pose, out Vector3 at, out float yaw)
        {
            RefreshModels();
            at = default;
            yaw = 0f;
            if (profile.AssetKey != null && AssetCatalog.Current.Find(profile.AssetKey) is CatalogAsset found)
            {
                // A line keeps its base vehicle; where traffic keeps left, its left-hand version is drawn.
                CatalogAsset exact = AssetCatalog.Current.ForSide(found, m_ModelsSide);
                float3 f = math.normalizesafe(new float3(direction.x, 0f, direction.z), new float3(0f, 0f, 1f));
                float3 c = front - f * (float)(exact.Definition.DepthMetres * 0.5);
                at = new Vector3(c.x, front.y, c.z);
                yaw = AssetModels.YawOf(f.xz);
                return AssetModels.Draw(exact.Key, at, yaw, pose);
            }

            if (!m_Models.TryGetValue(profile, out CatalogAsset[] models))
            {
                m_Models[profile] = models = ModelsFor(profile);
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
            float3 forward = math.normalizesafe(new float3(direction.x, 0f, direction.z), new float3(0f, 0f, 1f));
            float3 centre = front - forward * (float)(model.Definition.DepthMetres * 0.5);
            yaw = AssetModels.YawOf(forward.xz);
            at = new Vector3(centre.x, front.y, centre.z);
            return AssetModels.Draw(model.Key, at, yaw, pose);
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

        /// <summary>Vehicles of the agent's roles (on road, or rail for railway roles: <see cref="ModeOf"/>) that fit the lane space it takes (its length, with a little slack), in catalog order.</summary>
        public static CatalogAsset[] ModelsFor(AgentProfile profile)
        {
            float longest = profile.Length * 1.1f + 0.5f;
            var result = new List<CatalogAsset>();
            foreach (string role in RoleFor(profile))
            {
                foreach (CatalogAsset v in AssetCatalog.Current.VehiclesFor(role, ModeOf(role)))
                {
                    if (v.Definition.DepthMetres <= longest && AssetCatalog.FitsSide(v, RoadSide)) result.Add(v);
                }
            }

            return result.ToArray();
        }

        // The traffic signal model (core.europe-city/traffic-signal, Tools/assets/europe_city.py):
        // a post, its head facing +Z, lamps 0.1 m across at these heights, 0.37 m in front of the post.
        const float RedLamp = 3.25f, AmberLamp = 2.95f, GreenLamp = 2.65f, LampForward = 0.42f, LampSize = 0.2f;

        /// <summary>How far beyond the outermost lane's centre the post stands, on the kerb side.</summary>
        const float PostFromLane = SignalPosts.PostFromLane;

        /// <summary>Height of a mast arm over the road, and the thickness of its tube and head, metres (#1132).</summary>
        const float ArmHeight = 5.6f, ArmThickness = 0.18f;

        readonly List<Matrix4x4> m_Steel = new();
        readonly List<float> m_ApproachSides = new();
        readonly List<float> m_OpposingSides = new();

        readonly Dictionary<long, (float3 end, float2 heading, float side, bool go)> m_Approaches = new();
        readonly List<ApproachLane> m_ApproachLanes = new();
        readonly List<int> m_ApproachIds = new();
        CatalogAsset m_Signal;
        int m_SignalFor = -1;

        /// <summary>
        /// One traffic signal per approach to a signalled junction (the lanes that arrive side by side, one way, <see cref="SignalApproaches"/>, #1132): the
        /// package's model on the kerb side of the outermost lane, at the stop
        /// line, facing the drivers, with the lamp of its phase lit (green or
        /// amber if any lane of the road may go, else red). While no model is
        /// loaded, a coloured box stands in where the head would be.
        /// </summary>
        void DrawSignals(TrafficSim sim)
        {
            m_Green.Clear();
            m_Amber.Clear();
            m_Red.Clear();
            m_Steel.Clear();
            if (m_SignalFor != AssetCatalog.Generation)
            {
                m_Signal = AssetCatalog.Current.FindLoose("traffic-signal");
                m_SignalFor = AssetCatalog.Generation;
            }

            bool driveOnLeft = Core.Setup.GameSetup.Current.TrafficSides.Road == Core.Setup.TrafficSide.Left;
            TrafficNetwork network = sim.Network;
            foreach (Intersection node in network.Intersections)
            {
                if (node.Control != IntersectionControl.Signal)
                {
                    continue;
                }

                (int stage, SignalPhase phase, _) = sim.SignalState(node.Id); // the plan, or an emergency vehicle's pre-emption
                m_Approaches.Clear();
                // Each lane has a key of its own, so the road cannot say which lanes make one approach: their stop lines do.
                m_ApproachLanes.Clear();
                m_ApproachIds.Clear();
                foreach (int laneId in network.IncomingLanes(node.Id))
                {
                    Lane lane = network.Lanes[laneId];
                    // Parked cars stand beside the outermost lane: the post goes outside them (they take no part in the phase).
                    if (lane.IsWalkway)
                    {
                        continue;
                    }

                    float2 h = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                    m_ApproachLanes.Add(new ApproachLane(lane.Path.End.x, lane.Path.End.z, h.x, h.y));
                    m_ApproachIds.Add(laneId);
                }

                int[] approachOf = SignalApproaches.Group(m_ApproachLanes);
                for (int a = 0; a < approachOf.Length; a++)
                {
                    Lane lane = network.Lanes[m_ApproachIds[a]];
                    long approachKey = approachOf[a];

                    bool go = false;
                    foreach (int turn in lane.TurnsAtEnd)
                    {
                        go |= node.Signals.Allows(stage, turn, out _);
                    }

                    // The kerb side of travel: right where traffic keeps right.
                    float2 heading = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                    float2 kerb = driveOnLeft ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x);
                    float side = math.dot(lane.Path.End.xz, kerb);
                    // The post goes by the lane nearest the kerb; the road may go if any of its lanes may.
                    if (m_Approaches.TryGetValue(approachKey, out var approach))
                    {
                        go |= approach.go;
                        if (side <= approach.side)
                        {
                            m_Approaches[approachKey] = (approach.end, approach.heading, approach.side, go);
                            continue;
                        }
                    }

                    m_Approaches[approachKey] = (lane.Path.End, heading, side, go);
                }

                foreach (var entry in m_Approaches)
                {
                    (float3 end, float2 heading, float kerbSide, bool go) = entry.Value;
                    float2 kerb = driveOnLeft ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x);
                    float2 facing = -heading;   // towards the drivers
                    Quaternion turn = Quaternion.Euler(0f, AssetModels.YawOf(facing), 0f);
                    List<Matrix4x4> lit = phase == SignalPhase.Amber && go ? m_Amber : phase == SignalPhase.Green && go ? m_Green : m_Red;
                    float lampHeight = lit == m_Green ? GreenLamp : lit == m_Amber ? AmberLamp : RedLamp;

                    // Where the lanes of this approach and of the opposing carriageway lie across the road (#1132).
                    m_ApproachSides.Clear();
                    m_OpposingSides.Clear();
                    for (int a = 0; a < approachOf.Length; a++)
                    {
                        if (approachOf[a] == entry.Key) m_ApproachSides.Add(math.dot(new float2(m_ApproachLanes[a].X, m_ApproachLanes[a].Z), kerb));
                    }

                    foreach (Lane other in network.Lanes)
                    {
                        if (other.From != node.Id || other.IsWalkway)
                        {
                            continue;
                        }

                        float2 oh = math.normalizesafe(other.Path.StartHeading, new float2(0f, 1f));
                        float2 d = other.Path.Start.xz - end.xz;
                        if (math.dot(oh, heading) < -math.cos(math.radians(SignalApproaches.HeadingDegrees)) &&
                            math.abs(math.dot(d, heading)) <= SignalApproaches.AcrossMetres && math.abs(math.dot(d, kerb)) <= SignalApproaches.AcrossMetres)
                        {
                            m_OpposingSides.Add(math.dot(other.Path.Start.xz, kerb));
                        }
                    }

                    SignalPostPlan plan = SignalPosts.Plan(m_ApproachSides, m_OpposingSides);

                    void Post(float across)
                    {
                        float2 xz = end.xz + kerb * (across - kerbSide);
                        var post = new Vector3(xz.x, MapSession.GroundHeight(xz.x, xz.y), xz.y);
                        if (m_Signal != null && AssetModels.Draw(m_Signal.Key, post, AssetModels.YawOf(facing)))
                        {
                            lit.Add(Matrix4x4.TRS(post + turn * new Vector3(0f, lampHeight, LampForward), turn, Vector3.one * LampSize));
                        }
                        else
                        {
                            lit.Add(Matrix4x4.TRS(post + Vector3.up * (RedLamp + 0.2f), turn, Vector3.one * 0.6f));
                        }
                    }

                    Post(plan.KerbAcross);
                    if (plan.HasMedian)
                    {
                        Post(plan.MedianAcross);
                    }

                    if (plan.HasArm)
                    {
                        // A mast on the kerb post, an arm across the lanes, and a head with the lit lamp over each lane.
                        float2 mast = end.xz + kerb * (plan.ArmFrom - kerbSide);
                        float2 tip = end.xz + kerb * (plan.ArmTo - kerbSide);
                        float ground = MapSession.GroundHeight(mast.x, mast.y);
                        float length = math.max(math.distance(mast, tip), 0.1f);
                        float2 middle = (mast + tip) * 0.5f;
                        Quaternion along = Quaternion.Euler(0f, AssetModels.YawOf(kerb), 0f);
                        m_Steel.Add(Matrix4x4.TRS(new Vector3(mast.x, ground + ArmHeight * 0.5f, mast.y), Quaternion.identity, new Vector3(ArmThickness, ArmHeight, ArmThickness)));
                        m_Steel.Add(Matrix4x4.TRS(new Vector3(middle.x, ground + ArmHeight, middle.y), along, new Vector3(ArmThickness, ArmThickness, length)));
                        foreach (float laneAcross in m_ApproachSides)
                        {
                            float2 at = end.xz + kerb * (laneAcross - kerbSide);
                            var head = new Vector3(at.x, ground + ArmHeight - 0.5f, at.y);
                            m_Steel.Add(Matrix4x4.TRS(head, turn, new Vector3(0.35f, 0.9f, 0.3f)));
                            lit.Add(Matrix4x4.TRS(head + turn * new Vector3(0f, 0.15f, LampForward * 0.5f), turn, Vector3.one * LampSize));
                        }
                    }
                }
            }

            Draw(m_Steel, CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f)));
            Draw(m_Green, CityMaterials.Unlit(new Color(0.1f, 0.9f, 0.2f)));
            Draw(m_Amber, CityMaterials.Unlit(new Color(1f, 0.7f, 0.1f)));
            Draw(m_Red, CityMaterials.Unlit(new Color(0.95f, 0.1f, 0.1f)));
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
