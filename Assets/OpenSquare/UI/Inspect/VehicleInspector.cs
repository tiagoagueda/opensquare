using System;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Cameras;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a vehicle (issue #90): a car, an electric car, a bicycle, a
    /// delivery van or lorry, a bus, trolleybus, tram or train. Picked from
    /// the traffic as drawn (moving vehicles, and a line's vehicles standing
    /// at a stop), it shows the kind and model, the speed against the limit
    /// where it is (or why it stands), how far it still goes; for a line's
    /// vehicle its line, next stop, terminus and load; for an electric car or
    /// a trolleybus its battery; for a delivery what it carries and to whom.
    /// A button has the camera follow it, and <see cref="VehicleRouteView"/>
    /// draws the way it still has to go while the panel is open.
    /// Reads the simulation only.
    /// </summary>
    public sealed class VehicleInspector : IInspector
    {
        public static readonly VehicleInspector Instance = new VehicleInspector();

        /// <summary>Metres added each side of a vehicle when picking, so a thin one is not hard to click.</summary>
        const float PickSlack = 0.6f;

        /// <summary>Where a vehicle is now and what it is, from the traffic and the lines.</summary>
        internal struct Spot
        {
            public TrafficSim Sim;

            /// <summary>The traffic agent driving it, or null while a line's vehicle stands at a stop or in the depot.</summary>
            public TrafficAgent Agent;

            /// <summary>A line's vehicle: its line and run.</summary>
            public BusService.Line Line;
            public BusService.Run Run;

            public AgentProfile Profile;
            public TravelMode Mode;
            public bool Standing;
            public bool InDepot;

            /// <summary>Its front, on the ground or the deck, and the way it faces (unit, level).</summary>
            public float3 Front;
            public float3 Forward;

            /// <summary>The middle of its first car (the whole vehicle unless a train).</summary>
            public float3 Centre => Front - Forward * (FirstCar * 0.5f);

            public float FirstCar => Profile == null ? 4.5f : Profile.Length / math.max(1, Profile.Cars);
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            TrafficSim sim = TrafficSystem.Of(em.World);
            if (sim == null)
            {
                return false;
            }

            BusService buses = TransportSystem.Of(em.World)?.Buses;
            bool found = false;
            foreach (int id in sim.Active)
            {
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished || !agent.IsVehicle)
                {
                    continue;
                }

                (float3, float3) Running(float back)
                {
                    sim.GetPoseBehind(agent, back, out float3 p, out float3 dir, out int traversable);
                    return (OnGround(p, sim.Network.OnSurface(traversable)), dir);
                }

                // A train just setting off is longer than its way so far: its cars stand straight behind the start of it (#1345).
                float begins = agent.Profile.Cars > 1 ? sim.WayBehind(agent, agent.Profile.Length) : float.PositiveInfinity;
                float t = Hit(ray, agent.Profile, agent.Mode, back => Core.Assets.TrainWay.Straight(Running, begins, back));

                if (!InspectMaths.InFrontOfGround(t, groundDistance) || t >= distance)
                {
                    continue;
                }

                distance = t;
                // A line's vehicle is kept by its run: at each stop it leaves the traffic.
                target = buses != null && buses.TryRunOf(id, out BusService.Line line, out int run)
                    ? new InspectTarget(Entity.Null, VehicleFacts.RunTarget(line.Number, run))
                    : new InspectTarget(Entity.Null, id);
                found = true;
            }

            // Buses, trams and trains standing at a stop, where the traffic presenter draws them.
            if (buses != null)
            {
                foreach (BusService.Line line in buses.Lines)
                {
                    for (int i = 0; i < line.Runs.Count; i++)
                    {
                        BusService.Run run = line.Runs[i];
                        if (run.Agent >= 0 || (run.At < 0 && !run.ShortLeg) || run.Lane < 0 || run.Lane >= sim.Network.Lanes.Count || sim.Tick >= run.ReadyTick || line.IsAway(run))
                        {
                            continue;
                        }

                        Polyline path = sim.Network.Lanes[run.Lane].Path;
                        bool onSurface = sim.Network.Lanes[run.Lane].OnSurface;
                        float front = math.clamp(run.Distance, 0f, path.Length);
                        Func<float, (float3 at, float3 dir, bool onSurface)> stand = buses.StandingPose(line, run); // on its own tracks at a terminal (#1760)
                        (float3, float3) Standing(float back)
                        {
                            if (stand != null)
                            {
                                (float3 at, float3 dir, bool ground) = stand(back);
                                return (OnGround(at, ground), dir);
                            }

                            float b = math.clamp(front - back, 0f, path.Length);
                            return (OnGround(path.PointAt(b), onSurface), path.DirectionAt(b));
                        }

                        float t = Hit(ray, line.Profile, line.Travel, back => stand != null ? Standing(back) : Core.Assets.TrainWay.Straight(Standing, front, back));

                        if (!InspectMaths.InFrontOfGround(t, groundDistance) || t >= distance)
                        {
                            continue;
                        }

                        distance = t;
                        target = new InspectTarget(Entity.Null, VehicleFacts.RunTarget(line.Number, i));
                        found = true;
                    }
                }
            }

            return found;
        }

        /// <summary>Where a ray first meets a vehicle (each car of a train), or <see cref="InspectMaths.Miss"/>.</summary>
        static float Hit(Ray ray, AgentProfile profile, TravelMode mode, Func<float, (float3 at, float3 dir)> behind)
        {
            (float width, float height) = SizeOf(profile, mode);
            int cars = math.max(1, profile.Cars);
            float car = profile.Length / cars;
            Vector3 o = ray.origin, d = ray.direction;
            float best = InspectMaths.Miss;
            for (int k = 0; k < cars; k++)
            {
                (float3 at, float3 dir) = behind(k * car);
                float2 f = math.normalizesafe(dir.xz, new float2(0f, 1f));
                float2 c = at.xz - f * (car * 0.5f);
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, c.x, c.y, f.x, f.y, width * 0.5f + PickSlack, car * 0.5f, at.y, at.y + height);
                if (t != InspectMaths.Miss && (best == InspectMaths.Miss || t < best))
                {
                    best = t;
                }
            }

            return best;
        }

        /// <summary>Rough width and height of a vehicle, metres, for picking and the camera.</summary>
        internal static (float width, float height) SizeOf(AgentProfile profile, TravelMode mode) => mode switch
        {
            TravelMode.Bike => (0.8f, 1.8f),
            TravelMode.Train => (3f, 4.2f),
            TravelMode.Tram => (2.65f, 3.6f),
            TravelMode.Bus => (2.55f, 3.3f),
            _ => profile == null ? (1.85f, 1.6f)
                : profile.Length >= AgentProfile.HeavyFromLength ? (2.55f, 3.8f)
                : profile.Length >= 5.5f ? (2.1f, 2.6f)
                : (1.85f, 1.6f),
        };

        /// <summary>On the ground, or at the lane's own height up on a viaduct or down in a tunnel (#1679: the camera follows it in), as the traffic presenter draws it.</summary>
        internal static float3 OnGround(float3 p) => TrafficPresenter.OnGround(p);

        /// <summary>As <see cref="OnGround(float3)"/>, always on the ground on a lane or turn that lies on it (#1329, as the traffic presenter draws it).</summary>
        internal static float3 OnGround(float3 p, bool onSurface) =>
            onSurface ? TrafficPresenter.OnGround(p, true) : OnGround(p);

        public bool Exists(EntityManager em, in InspectTarget target) => Locate(em.World, target.Id, out _);

        /// <summary>Finds a vehicle by its target id: a traffic agent still on its trip, or a line's run still running.</summary>
        internal static bool Locate(World world, long id, out Spot spot)
        {
            spot = default;
            TrafficSim sim = TrafficSystem.Of(world);
            spot.Sim = sim;
            if (VehicleFacts.IsRun(id))
            {
                (int number, int index) = VehicleFacts.RunOf(id);
                BusService.Line line = TransportSystem.Of(world)?.Buses?.LineByNumber(number);
                if (line == null || index < 0 || index >= line.Runs.Count)
                {
                    return false;
                }

                BusService.Run run = line.Runs[index];
                spot.Line = line;
                spot.Run = run;
                spot.Profile = line.Profile;
                spot.Mode = line.Travel;
                if (sim != null && run.Agent >= 0 && run.Agent < sim.Agents.Count && !sim.Agents[run.Agent].Finished)
                {
                    spot.Agent = sim.Agents[run.Agent];
                    spot.Profile = spot.Agent.Profile;
                    Pose(sim, spot.Agent, ref spot);
                }
                else if (sim != null && run.Lane >= 0 && run.Lane < sim.Network.Lanes.Count)
                {
                    Polyline path = sim.Network.Lanes[run.Lane].Path;
                    float d = math.clamp(run.Distance, 0f, path.Length);
                    spot.Standing = true;
                    spot.Front = OnGround(path.PointAt(d), sim.Network.Lanes[run.Lane].OnSurface);
                    spot.Forward = Level(path.DirectionAt(d));
                }
                else
                {
                    spot.InDepot = true;
                }

                return true;
            }

            if (sim == null || id < 0 || id >= sim.Agents.Count)
            {
                return false;
            }

            TrafficAgent agent = sim.Agents[(int)id];
            if (agent.Finished || !agent.IsVehicle || agent.Route == null)
            {
                return false;
            }

            spot.Agent = agent;
            spot.Profile = agent.Profile;
            spot.Mode = agent.Mode;
            Pose(sim, agent, ref spot);
            return true;
        }

        static void Pose(TrafficSim sim, TrafficAgent agent, ref Spot spot)
        {
            sim.GetPose(agent, out float3 p, out float3 dir);
            spot.Front = OnGround(p, sim.Network.OnSurface(agent.CurrentStep.Traversable));
            spot.Forward = Level(dir);
        }

        internal static float3 Level(float3 dir)
        {
            float2 f = math.normalizesafe(dir.xz, new float2(0f, 1f));
            return new float3(f.x, 0f, f.y);
        }

        /// <summary>What a located vehicle is.</summary>
        internal static VehicleKind KindOf(World world, in Spot spot)
        {
            if (spot.Line != null)
            {
                return VehicleFacts.OfTransit(spot.Line.Mode);
            }

            TrafficAgent agent = spot.Agent;
            switch (agent.Mode)
            {
                case TravelMode.Bike: return VehicleKind.Bicycle;
                case TravelMode.Train: return VehicleKind.Train;
                case TravelMode.Tram: return VehicleKind.Tram;
                case TravelMode.Bus: return VehicleKind.Bus;
            }

            TrafficFreightCarrier freight = world.GetExistingSystemManaged<TrafficSystem>()?.Freight;
            if (freight != null && freight.TryOnBoard(agent.Id, out TrafficFreightCarrier.OnBoard load))
            {
                return VehicleFacts.OfDelivery(load.Load.Vehicle);
            }

            if ((agent.Profile.ClassFor(agent.Mode) & VehicleClasses.Motorcycle) != 0)
            {
                return VehicleKind.Motorcycle; // issue #935
            }

            ParkingTraffic parking = TransportSystem.Of(world)?.Parking;
            if (parking != null && parking.TryCarTrip(agent.Id, out ParkingTraffic.CarTripView trip) && trip.Car != null)
            {
                return VehicleKind.ElectricCar;
            }

            return (agent.Profile.ClassFor(agent.Mode) & VehicleClasses.Lorry) != 0 ? VehicleKind.Lorry : VehicleKind.Car;
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            World world = em.World;
            if (!Locate(world, target.Id, out Spot spot))
            {
                return;
            }

            VehicleRouteView.Ensure();
            VehicleKind kind = KindOf(world, spot);
            string model = ModelName(world, spot, kind);
            view.Title(IconOf(kind), Translations.T(VehicleFacts.Name(kind)), model);

            OnTheWay(spot, view);
            ServiceCallRows(em, spot, view);
            if (spot.Line != null)
            {
                Transit(world, spot, view);
            }
            else if (kind == VehicleKind.Van || kind == VehicleKind.Lorry || kind == VehicleKind.ArticulatedLorry
                || kind == VehicleKind.Motorcycle && world.GetExistingSystemManaged<TrafficSystem>()?.Freight?.TryOnBoard(spot.Agent.Id, out _) == true)
            {
                Freight(world, spot, view);
            }
            else if (kind == VehicleKind.Car || kind == VehicleKind.ElectricCar || kind == VehicleKind.Motorcycle)
            {
                Car(world, spot, view);
            }

            FollowRow(target, kind, spot, view);
        }

        /// <summary>Speed against the limit (or why it stands), how far it still goes, and how long it has been on its way.</summary>
        static void OnTheWay(in Spot spot, InspectView view)
        {
            view.Section(IconKind.Traffic, Translations.T("On its way"));
            if (spot.InDepot)
            {
                view.Row(IconKind.BusDepot, Translations.T("In the depot"));
                return;
            }

            if (spot.Standing)
            {
                BusService.Run run = spot.Run;
                if (run.ShortLeg)
                {
                    view.Row(IconKind.Wait, Translations.T("Waiting at a passing place for the single track ahead"), null, FactTone.Warning);
                }
                else if (run.At >= 0 && run.At < spot.Line.Round.Count)
                {
                    int stop = StopNumber(spot.Line, run.At);
                    // TRANSLATORS: A row in a panel in the vehicle inspector, beside the bus stop icon. {0} is the stop
                    view.Row(IconKind.BusStop, stop > 0 ? Translations.T("At stop {0}", stop) : Translations.T("At a stop"),
                        Translations.T("Passengers get off and on while it stands"));
                }

                return;
            }

            TrafficSim sim = spot.Sim;
            TrafficAgent agent = spot.Agent;
            RouteStep step = agent.CurrentStep;
            float limit = sim.Network.SpeedLimitOf(step.Traversable, agent.Mode, agent.Profile.IsHeavy(agent.Mode));
            float speed = agent.Spawned ? agent.CurrentSpeed : 0f;
            string waiting = speed < VehicleFacts.Standing ? VehicleFacts.Waiting((int)agent.Waiting) : null;
            if (!agent.Spawned)
            {
                view.Row(IconKind.Wait, Translations.T("About to set off"));
            }
            else if (waiting != null)
            {
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the wait icon. {0} is the kmh
                view.Row(IconKind.Wait, Translations.T(waiting), Translations.T("Limit here: {0}", Kmh(limit)), FactTone.Warning);
            }
            else if (spot.Run != null && spot.Run.WaitingSince != BusService.NotWaiting && speed < VehicleFacts.Standing)
            {
                view.Row(IconKind.Wait, Translations.T("Held at a signal: the track ahead is taken"), null, FactTone.Warning);
            }
            else if (speed < VehicleFacts.Standing)
            {
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the wait icon. {0} is the kmh
                view.Row(IconKind.Wait, Translations.T("Standing in a queue"), Translations.T("Limit here: {0}", Kmh(limit)), FactTone.Warning);
            }
            else
            {
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the pace icon. {0} is the kmh; {1} is the kmh
                view.Row(IconKind.Pace, Translations.T("{0}, limit {1}", Kmh(speed), Kmh(limit)),
                    Translations.T("Its speed now, and the limit where it is for a vehicle like it"), VehicleFacts.SpeedTone(speed, limit));
            }

            float left = RemainingMetres(sim, agent);
            double seconds = sim.Tick > agent.SpawnTick ? (sim.Tick - agent.SpawnTick) / (double)SimConstants.TicksPerSecond : 0.0;
            // TRANSLATORS: A row in a panel in the vehicle inspector, beside the ruler icon. {0} is a length
            view.Row(IconKind.Ruler, Translations.T("{0} still to go", DisplayUnits.Length(left)),
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the ruler icon. {0} is a number
                Translations.T("On its way for {0} min", DisplayUnits.Number(seconds / 60.0, "0")));
        }

        static string Kmh(float metresPerSecond) => DisplayUnits.Speed(metresPerSecond * 3.6);

        /// <summary>Metres from where it is to the end of its route.</summary>
        internal static float RemainingMetres(TrafficSim sim, TrafficAgent agent)
        {
            Route route = agent.Route;
            if (route == null || route.Steps.Count == 0)
            {
                return 0f;
            }

            float d = sim.CurrentDistance(agent);
            if (agent.OnLastStep)
            {
                return math.max(0f, route.EndOffset - d);
            }

            float left = sim.Network.LengthOf(agent.CurrentStep.Traversable) - d;
            for (int i = agent.Step + 1; i < route.Steps.Count - 1; i++)
            {
                left += sim.Network.LengthOf(route.Steps[i].Traversable);
            }

            return math.max(0f, left + route.EndOffset);
        }

        /// <summary>
        /// A service vehicle out on a call (issue #744): what it is doing, where the call is and why it was made,
        /// whether it has blue lights, and the building it came from. Nothing for any other vehicle.
        /// </summary>
        static void ServiceCallRows(EntityManager em, in Spot spot, InspectView view)
        {
            if (spot.Agent == null || spot.Line != null)
            {
                return;
            }

            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(em.World);
            ServiceVehicle vehicle = dispatcher?.VehicleOfAgent(spot.Agent.Id);
            if (vehicle == null)
            {
                return;
            }

            ServiceCallPanel.Rows(em, dispatcher, vehicle, view);
        }

        // A freight train standing on the running line for a ground frame (#1363).
        static void HeldAtPoints(BusService.Run run, InspectView view)
        {
            if (run.HeldUntil == 0) return;
            // TRANSLATORS: A row in the vehicle inspector, for a freight train standing at a goods terminal whose track switches are worked by hand
            view.Row(IconKind.Clock, Translations.T("Waiting for the points to be set by hand"),
                // TRANSLATORS: A row in the vehicle inspector, below "Waiting for the points to be set by hand". The line is the railway line outside the terminal
                Translations.T("No other train can use the line here meanwhile"));
        }

        /// <summary>A line's vehicle: the line, the next stop and the terminus it heads for, the load, a trolleybus's battery.</summary>
        static void Transit(World world, in Spot spot, InspectView view)
        {
            BusService.Line line = spot.Line;
            BusService.Run run = spot.Run;
            if (BusService.IsRollingRoad(line))
            {
                RollingRoadCard.Train(world, line, run, view);
                HeldAtPoints(run, view);
                return;
            }

            if (line.Freight)
            {
                // A freight train (#207): the goods it carries, not a line's passengers.
                long kg = TransportSystem.Of(world)?.Buses?.FreightAboardKg(line, run) ?? 0;
                TransitVehicleType train = line.TypeOf(run);
                // At a fast pace the train drawn stands for several, each with its share of the goods (#1694).
                int real = Core.Freight.TerminalVisits.Needed(kg, FreightTrains.CargoKg(train), run.RealTrains);
                // TRANSLATORS: A text in the vehicle inspector, beside the freight icon. Short text: keep the translation short too
                view.Section(IconKind.Freight, Translations.T("Freight train"));
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the box icon. {0} is a mass; {1} is a mass
                view.Row(IconKind.Box, Translations.T("{0} of goods on board, room for {1}", DisplayUnits.Mass(kg / 1000.0), DisplayUnits.Mass(FreightTrains.CargoKg(train) * (long)real / 1000.0)),
                    line.Leg == Core.Freight.WagonloadLeg.Trip
                        // TRANSLATORS: On mouse-over of a freight train's load. {0} is its number of wagons. A sorting yard is where wagons are taken out of trains and put into others.
                        ? Translations.T("{0} wagons behind its locomotive; it runs between a freight terminal and a sorting yard", System.Math.Max(0, train.Cars - train.EndCars))
                    : line.Leg == Core.Freight.WagonloadLeg.Through
                        // TRANSLATORS: On mouse-over of a freight train's load. {0} is its number of wagons. A sorting yard is where wagons are taken out of trains and put into others.
                        ? Translations.T("{0} wagons behind its locomotive; it runs between a sorting yard and the railway out of the map", System.Math.Max(0, train.Cars - train.EndCars))
                    : train == null || RailFreight.Find(train.Id) != null
                        // TRANSLATORS: A row in a panel in the vehicle inspector, beside the box icon. {0} is the wagons
                        ? Translations.T("{0} container wagons; it runs between its yard in town and the railway out of the map", train == null ? RailFreight.Wagons : train.Cars - train.EndCars)
                        // TRANSLATORS: A row in a panel in the vehicle inspector, beside the box icon. {0} is the max
                        : Translations.T("{0} wagons behind its locomotive; it runs between its yard in town and the railway out of the map", System.Math.Max(0, train.Cars - train.EndCars)));
                DangerousLoadCard.Train(world, line, run, view);
                if (real > 1)
                {
                    // TRANSLATORS: A row in the vehicle inspector, for a freight train: at a fast game pace one train is drawn for many. {0} is how many real ones it is drawn for, with their goods together.
                    view.Row(IconKind.Freight, Translations.N(real, "Drawn for {0} train", "Drawn for {0} trains", DisplayUnits.Number(real)),
                        // TRANSLATORS: On mouse-over of how many real freight trains the one drawn stands for. The goods come in kinds (such as "Bulk goods"), each in wagons of its own.
                        line.Wagonload != null ? null : Translations.T("The calendar runs faster than the trains; each kind of goods has trains of its own"));
                }

                if (train?.WagonGroups != null)
                {
                    // Single wagons (#1364): a row for each kind of goods.
                    foreach (Core.Freight.WagonGroup g in train.WagonGroups)
                    {
                        view.Row(IconKind.Freight, Translations.T(Core.Freight.StockClasses.Name(g.Stock)),
                            // TRANSLATORS: On mouse-over of a kind of goods (such as "Bulk goods") a freight train carries. {0} is how many of its wagons are for them.
                            Translations.N(g.Wagons, "{0} wagon", "{0} wagons", g.Wagons));
                    }
                }
                else if (run.Stock != Core.Freight.StockClass.None)
                {
                    // Made up at a drawn terminal for one kind of goods (#1363).
                    view.Row(IconKind.Freight, Translations.T(Core.Freight.StockClasses.Name(run.Stock)),
                        // TRANSLATORS: A row in the vehicle inspector, for a freight train, below the kind of goods it carries (such as "Bulk goods")
                        Translations.T("Its wagons take only these goods; it is made up afresh at each end for what waits"));
                }

                HeldAtPoints(run, view);
                return;
            }

            string label = string.IsNullOrEmpty(line.Def?.Label) ? line.Number.ToString(Translations.Culture) : line.Def.Label;
            // TRANSLATORS: A text in the vehicle inspector, beside the bus line icon. {0} is the of
            view.Section(IconKind.BusLine, Translations.T("Line {0}", LineLabels.Of(label, TransitLineNames.Get(world.EntityManager, NamedLineKind.Transit, line.Number))));
            if (line.Operator != null)
            {
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the briefcase icon. {0} is the t
                view.Row(IconKind.Briefcase, Translations.T("Run by: {0}", Translations.T(line.Operator.Name)));
            }

            int count = line.Round.Count;
            if (!spot.InDepot && count > 0)
            {
                // Moving: the place after the one it left; standing: the place after this one.
                int next = VehicleFacts.NextPlace(run.At, count);
                int towards = VehicleFacts.Towards(next, count, line.Termini);
                int nextStop = StopNumber(line, next);
                if (run.FromDepot && spot.Agent != null)
                {
                    // TRANSLATORS: A row in a panel in the vehicle inspector, beside the bus depot icon. {0} is the next stop
                    view.Row(IconKind.BusDepot, Translations.T("Out of the depot to stop {0}, empty", nextStop));
                }
                else if (nextStop > 0)
                {
                    // TRANSLATORS: A row in a panel in the vehicle inspector, beside the bus stop icon. {0} is the next stop
                    view.Row(IconKind.BusStop, Translations.T("Next: stop {0}", nextStop),
                        // TRANSLATORS: A row in a panel in the vehicle inspector, beside the bus stop icon. {0} is the stop number
                        towards >= 0 ? Translations.T("Towards stop {0}", StopNumber(line, towards)) : null);
                }
            }

            TransitVehicleType type = line.Type;
            int passengers = run.Load.Passengers;
            int seats = type?.Seats ?? 0;
            int capacity = type?.Capacity ?? 0;
            // TRANSLATORS: "{0} on board, room for {1}": A row in a panel in the vehicle inspector, beside the residents icon. {0} is the passengers; {1} is the capacity | "{0} passenger on board": A row in a panel in the vehicle inspector, beside the residents icon. {0} is the count
            view.Row(IconKind.Residents, capacity > 0 ? Translations.T("{0} on board, room for {1}", passengers, capacity) : Translations.N(passengers, "{0} passenger on board", "{0} passengers on board"),
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the residents icon. {0} is the seats
                Translations.T("{0} seats; the rest stand", seats), VehicleFacts.LoadTone(passengers, seats, capacity));

            if (run.Battery.HasBattery)
            {
                int permille = (int)((long)run.Battery.ChargeMetres * 1000 / run.Battery.RangeMetres);
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the battery icon. {0} is a percentage; {1} is a length
                view.Row(IconKind.Battery, Translations.T("Battery {0}, {1} off the wires", DisplayUnits.Permille(permille), DisplayUnits.Length(run.Battery.ChargeMetres)),
                    Translations.T("It charges under the overhead wires and runs on the battery where there are none"), VehicleFacts.BatteryTone(permille));
            }

            if (!line.Powered)
            {
                view.Row(IconKind.Electric, Translations.T("No power on the line"), null, FactTone.Bad);
            }
        }

        static int StopNumber(BusService.Line line, int place) =>
            place < 0 || place >= line.Round.Count ? 0 : VehicleFacts.StopNumber(line.Round[place].Key, line.Def?.Outbound, line.Def?.Return);

        /// <summary>A delivery: the goods and their weight, and who they are for.</summary>
        static void Freight(World world, in Spot spot, InspectView view)
        {
            TrafficFreightCarrier freight = world.GetExistingSystemManaged<TrafficSystem>()?.Freight;
            if (freight == null || !freight.TryOnBoard(spot.Agent.Id, out TrafficFreightCarrier.OnBoard load))
            {
                DangerousLoadCard.Riding(world, spot.Agent.Id, view);
                return;
            }

            // TRANSLATORS: A text in the vehicle inspector, beside the freight icon. Short text: keep the translation short too
            view.Section(IconKind.Freight, Translations.T("Delivery"));
            EconomyWorld economy = EconomySession.Current;
            string goods = Translations.T(VehicleFacts.Cargo(load.Cargo));
            GoodDef good = freight.GoodAboard(spot.Agent.Id);
            if (good == null && economy != null && economy.TryGetShipment(load.Shipment, out Shipment shipment)
                && economy.Catalog?.Goods != null && shipment.Good >= 0 && shipment.Good < economy.Catalog.Goods.Count)
            {
                good = economy.Catalog.Goods[shipment.Good];
            }

            if (good != null) goods = Translations.T(good.Name);

            long real = load.Load.StandsFor;
            // TRANSLATORS: A row in a panel in the vehicle inspector, beside the box icon. {0} is the t; {1} is a mass
            string takes = Translations.T("{0}, up to {1}", Translations.T(VehicleFacts.Cargo(load.Cargo)), DisplayUnits.Mass(Deliveries.PayloadKg(load.Load.Vehicle) * real / 1000.0));
            // At a fast pace one lorry at a freight yard is drawn for several (#1694).
            // TRANSLATORS: On mouse-over of a lorry's load: at a fast game pace one lorry is drawn for many. {0} is how many real ones it is drawn for, with their loads together.
            if (real > 1) takes += "\n" + Translations.N(real, "Drawn for {0} vehicle", "Drawn for {0} vehicles", DisplayUnits.Number(real));
            // TRANSLATORS: A row in a panel in the vehicle inspector, beside the box icon. {0} is the goods; {1} is a mass
            view.Row(IconKind.Box, Translations.T("{0}: {1}", goods, DisplayUnits.Mass(load.Load.MassKg / 1000.0)), takes);
            DangerousLoadCard.Delivery(good, load.Load.MassKg, view);

            Firm firm = null;
            if (economy != null && load.ToFirm >= 0)
            {
                foreach (Firm f in economy.Firms)
                {
                    if (f.Id == load.ToFirm)
                    {
                        firm = f;
                        break;
                    }
                }
            }

            if (firm != null)
            {
                // TRANSLATORS: "For: {0}": A row in a panel in the vehicle inspector, beside the briefcase icon. {0} is the null | "a firm": A row in a panel in the vehicle inspector, beside the briefcase icon. Short text: keep the translation short too
                view.Row(IconKind.Briefcase, Translations.T("For: {0}", firm.Industry != null ? Translations.T(firm.Industry.Name) : Translations.T("a firm")));
            }
            else if (load.LinkId >= 0)
            {
                view.Row(IconKind.Export, Translations.T("Leaving the map: for a buyer outside the city"));
            }
        }

        /// <summary>A car: its parking where it goes, and an electric car's battery.</summary>
        static void Car(World world, in Spot spot, InspectView view)
        {
            ParkingTraffic parking = TransportSystem.Of(world)?.Parking;
            if (parking == null || !parking.TryCarTrip(spot.Agent.Id, out ParkingTraffic.CarTripView trip))
            {
                return;
            }

            // TRANSLATORS: A text in the vehicle inspector, beside the surface parking icon. Short text: keep the translation short too
            view.Section(IconKind.SurfaceParking, Translations.T("Trip"));
            if (trip.ChargingStop)
            {
                view.Row(IconKind.Battery, Translations.T("Stopping to charge on the way"), null, FactTone.Warning);
            }

            view.Row(IconKind.SurfaceParking, trip.HasBay ? Translations.T("A parking space waits where it goes") : Translations.T("No parking space found where it goes"),
                trip.HasBay ? null : Translations.T("It will park in the street or circle for a space"), trip.HasBay ? FactTone.Normal : FactTone.Warning);

            if (trip.Car != null)
            {
                int permille = trip.Car.Permille;
                // TRANSLATORS: A row in a panel in the vehicle inspector, beside the battery icon. {0} is a percentage; {1} is a length
                view.Row(IconKind.Battery, Translations.T("Battery {0}, {1} range", DisplayUnits.Permille(permille), DisplayUnits.Length(trip.Car.RangeMetres)),
                    Translations.T("Charge when it set off on this trip"), VehicleFacts.BatteryTone(permille));
                if (trip.Strands)
                {
                    view.Row(IconKind.Warning, Translations.T("Will run flat before it arrives"), null, FactTone.Bad);
                }
            }
        }

        /// <summary>The camera: follow it or stop following it, and go to it, in the card's action row (issue #458); the traffic lens explains it.</summary>
        static void FollowRow(InspectTarget target, VehicleKind kind, in Spot spot, InspectView view)
        {
            view.Lens("traffic");
            RtsCameraController camera = UnityEngine.Object.FindAnyObjectByType<RtsCameraController>();
            if (camera == null || spot.InDepot)
            {
                return;
            }

            bool following = camera.Target is VehicleCameraTarget followed && followed.Id == target.Id;
            view.Follow(new VehicleCameraTarget(target.Id, VehicleFacts.Name(kind)), following);
            view.GoTo(spot.Front);
        }

        /// <summary>The model it is drawn as: a line's vehicle type, else the package model the traffic presenter picks for it.</summary>
        static string ModelName(World world, in Spot spot, VehicleKind kind)
        {
            if (spot.Line?.Type != null)
            {
                return Translations.T(spot.Line.Type.Name);
            }

            AgentProfile profile = spot.Profile;
            if (profile == null || spot.Agent == null)
            {
                return null;
            }

            CatalogAsset model = profile.AssetKey != null ? AssetCatalog.Current.Find(profile.AssetKey) : null;
            if (model == null)
            {
                CatalogAsset[] models = TrafficPresenter.ModelsFor(profile, world.GetExistingSystemManaged<TrafficSystem>()?.Freight?.StockOf(spot.Agent.Id));
                if (kind == VehicleKind.ElectricCar)
                {
                    CatalogAsset[] electric = Array.FindAll(models, m => m.Definition.Spec != null && m.Definition.Spec.Primary == EnergySource.Battery);
                    if (electric.Length > 0) models = electric;
                }

                // As the traffic presenter picks it, so the panel names the model on screen.
                if (models.Length > 0) model = models[(int)(math.hash(new int2(spot.Agent.Id, 0x5EED)) % (uint)models.Length)];
            }

            return model != null && !string.IsNullOrEmpty(model.Definition.Name) ? Translations.T(model.Definition.Name) : null;
        }

        static IconKind IconOf(VehicleKind kind) => kind switch
        {
            VehicleKind.Bicycle => IconKind.Person,
            VehicleKind.Van or VehicleKind.Lorry or VehicleKind.ArticulatedLorry => IconKind.Freight,
            VehicleKind.Bus => IconKind.BusLine,
            VehicleKind.Trolleybus => IconKind.Electric,
            VehicleKind.Coach => IconKind.Coach,
            VehicleKind.Tram => IconKind.Tram,
            VehicleKind.Train => IconKind.Train,
            VehicleKind.ElectricCar => IconKind.Battery,
            _ => IconKind.Traffic,
        };
    }

    /// <summary>
    /// A vehicle the camera follows, found again every frame by its inspect
    /// target id (a traffic agent, or a line's run, which keeps its identity
    /// from stop to stop). Gone when its trip ends or it is back in the depot.
    /// </summary>
    public sealed class VehicleCameraTarget : ICameraTarget, ITrafficAgentTarget
    {
        public readonly long Id;
        readonly string m_Name;
        int m_Frame = -1;
        bool m_Valid;
        float3 m_Position;
        float3 m_Forward = new float3(0f, 0f, 1f);
        float m_Height = 1.6f;
        float m_Eyes = 1.2f;
        int m_Agent = -1;

        public VehicleCameraTarget(long id, string englishName)
        {
            Id = id;
            m_Name = englishName;
        }

        public string Name => m_Name;
        public CameraTargetKind Kind => CameraTargetKind.Vehicle;

        public bool IsValid
        {
            get
            {
                Refresh();
                return m_Valid;
            }
        }

        public float3 Position
        {
            get
            {
                Refresh();
                return m_Position;
            }
        }

        public float3 Forward
        {
            get
            {
                Refresh();
                return m_Forward;
            }
        }

        public float Height
        {
            get
            {
                Refresh();
                return m_Height;
            }
        }

        /// <summary>The traffic agent driving it now, or -1 while it stands at a stop (hidden in the Eyes view).</summary>
        public int TrafficAgent
        {
            get
            {
                Refresh();
                return m_Valid && m_Agent >= 0 ? m_Agent : -1;
            }
        }

        public float EyeHeight
        {
            get
            {
                Refresh();
                return m_Eyes;
            }
        }

        void Refresh()
        {
            if (m_Frame == Time.frameCount)
            {
                return;
            }

            m_Frame = Time.frameCount;
            World world = World.DefaultGameObjectInjectionWorld;
            VehicleInspector.Spot s = default;
            m_Valid = world != null && world.IsCreated && VehicleInspector.Locate(world, Id, out s) && !s.InDepot;
            if (!m_Valid)
            {
                return;
            }

            m_Agent = s.Agent != null ? s.Agent.Id : -1;
            m_Position = s.Centre;
            m_Forward = s.Forward;
            (_, float height) = VehicleInspector.SizeOf(s.Profile, s.Mode);
            m_Height = height;
            m_Eyes = s.Mode == TravelMode.Bike ? 1.6f : s.Mode == TravelMode.Car && height < 2f ? 1.2f : 2.3f;
        }
    }
}
