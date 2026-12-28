using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Channel Tunnel scenario's starting city (#1414): the plan in
    /// <see cref="TunnelTownsPlan"/>, laid on a real map from the player's maps
    /// folder with the steps the generated towns use and, before them, the
    /// railways, the tunnel, the motorways, the terminals and the shuttle
    /// lines. Whatever the game refuses is logged with its reason; the run
    /// goes on to the end of the building work, to show every refusal at once,
    /// and fails there, before the hours of filling the towns.
    /// Every command is the rules' own, not the player's: motorways and main lines are the state's, and one of the
    /// towns is another municipality, so the player's would be dropped before they ran.
    /// </summary>
    public sealed partial class ScenarioTownBuilder
    {
        public const string MapFlag = "-osscenariotownmap";

        /// <summary>How near the track a facility's place in the plan is, metres.</summary>
        const float TrackReach = 80f;

        /// <summary>How near its points the shuttle line looks for the depot and the terminals, metres.</summary>
        const float LineRadius = 30f;

        /// <summary>The plan of a run for the Channel Tunnel's city, else null.</summary>
        TunnelTownsPlan m_Tunnel;

        /// <summary>How many steps the game refused.</summary>
        int m_Refused;

        void Refused(string what, string why)
        {
            m_Refused++;
            Debug.LogError(LogPrefix + $"{what} was refused: {why ?? "no reason given"}");
        }

        IEnumerator BuildTunnelTowns()
        {
            TunnelTownsPlan plan = m_Tunnel;
            ScenarioTownPlan main = plan.Main;
            yield return MenuReady();

            // ---- The map: a real one, only read ----
            string mapFolder = Path.GetFullPath(DevCommandLine.Value(MapFlag) ?? Path.Combine(MapStorage.DefaultMapsFolder, plan.MapFolder));
            if (!File.Exists(Path.Combine(mapFolder, MapStorage.MapFileName)))
            {
                Fail($"no map in {mapFolder} ({MapFlag} names another folder)");
                yield break;
            }

            TerrainMap map = MapStorage.Load(mapFolder, out string mapName);
            if (math.abs(map.Definition.Width - plan.Width) > 1f || math.abs(map.Definition.Length - plan.Length) > 1f)
            {
                Fail($"the map in {mapFolder} is {map.Definition.Width:0} x {map.Definition.Length:0} m; the plan is for one of {plan.Width:0} x {plan.Length:0}"); // units-ignore: a log line
                map.Dispose();
                yield break;
            }

            // ---- The game: the scenario editor, as for the other towns ----
            GameSetup setup = GameSetup.ForNewGame();
            setup.Mode = GameMode.Sandbox;
            setup.RulesetId = main.RulesetId;
            setup.Seed = main.Seed;
            setup.StartCalendarMs = GameCalendar.ToMilliseconds(main.BuildYear, main.BuildMonth, 1, 6);
            setup.StartMoneyCents = main.MoneyCents;
            setup.Pace = plan.Pace;
            setup.Disasters = DisasterSetting.Off;
            setup.CityName = plan.Towns[0].Name;
            setup.TrafficSides = TrafficSides.Default; // roads on the right; the British areas' own below
            var errors = new List<string>();
            if (!GameFlow.StartGame(setup, map, mapName, errors, mapFolder, editor: true))
            {
                Fail("the game did not start: " + string.Join(" ", errors));
                yield break;
            }

            RtsCameraController camera = null;
            while (GameFlow.InMenu || !MapSession.HasMap || World.DefaultGameObjectInjectionWorld == null ||
                   (camera = FindAnyObjectByType<RtsCameraController>()) == null)
            {
                yield return null;
            }

            for (int f = 0; f < 30; f++) yield return null;
            AutoPause.Choices = null;
            GameSpeed.Set(false, 1);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            map = MapSession.Current;
            foreach (TunnelTown town in plan.Towns)
            {
                byte at = Core.Terrain.Layers.TerritoryLayer.At(map, new float2(town.X, town.Z));
                if (at != town.Municipality) Debug.LogWarning(LogPrefix + $"{town.Name} stands in municipality {at}; the plan says {town.Municipality}");
            }

            // Driving on the left in Britain (#1729): what is laid from here on takes the side of the area it lies in.
            foreach (byte area in plan.LeftHandAreas)
            {
                var sides = new SetAreaSidesCommand(area, DrivingSides.All(DrivingSide.Left), inScenarioEditor: true);
                CommandQueue.EnqueueFromRules(sides);
                yield return Settle();
                if (!sides.Done) Refused($"driving on the left in municipality {area}", sides.Reason);
            }

            // The shuttle company's operator. The scenario's own rules will add it, with the company that owns it, under the same id.
            TransitRules rules = TransitRules.Current.Clone();
            rules.SetOperator(new TransitOperator { Id = TunnelTownsPlan.CompanyId, Name = "Shuttle company", Kind = OperatorKind.Commercial });
            TransitRules.Current = rules;

            // ---- The railways, the tunnel and the motorways, piece by piece ----
            foreach (TunnelRoute route in plan.Routes)
            {
                if (route.Kind != TunnelRouteKind.Street) yield return Lay(route);
            }

            // ---- The towns' streets, then the roads to them, and the towns' connections ----
            var layouts = plan.Towns.Select(t => new TownLayout(t.Town, map, new float3(t.X, 0f, t.Z), fixedPlace: true)).ToList();
            foreach (TownLayout layout in layouts)
            {
                var streets = layout.Streets().ToList();
                foreach (ISimCommand command in streets) CommandQueue.EnqueueFromRules(command);
                yield return Settle();
                foreach (BuildRoadGridCommand grid in streets.OfType<BuildRoadGridCommand>())
                {
                    if (grid.StreetsRefused > 0) Debug.LogWarning(LogPrefix + $"{grid.StreetsRefused} streets of a grid were not built: {grid.Reason}");
                }
            }

            foreach (TunnelRoute route in plan.Routes)
            {
                if (route.Kind == TunnelRouteKind.Street) yield return Lay(route);
            }

            foreach (TunnelTown town in plan.Towns) yield return Connect(town);

            // ---- The terminals, the depot, the stations, the shuttle lines and what the company owns ----
            yield return Shuttles(em, plan);

            if (m_Refused > 0)
            {
                Fail($"{m_Refused} steps of the plan were refused (above); the towns were not filled");
                yield break;
            }

            // ---- The services and the zones ----
            foreach (TownLayout layout in layouts)
            {
                foreach ((string type, float2 at, float yaw) in layout.Services()) CommandQueue.EnqueueFromRules(new PlaceServiceBuildingCommand(type, at, yaw, editor: true, approved: true));
                yield return Settle();
                foreach (ISimCommand command in layout.Zones()) CommandQueue.EnqueueFromRules(command);
                yield return Settle();
            }

            // ---- The buildings and their people, a town at a time ----
            for (int i = 0; i < layouts.Count; i++) yield return PutUpTown(em, map, plan.Towns[i], layouts[i]);

            // ---- To the scenario's first day ----
            long saveMs = GameCalendar.ToMilliseconds(main.SaveYear, main.SaveMonth, 1, 6);
            if (Now() > saveMs) Debug.LogWarning(LogPrefix + $"the building took longer than the month it had: the calendar is at {When()}, past the scenario's first day");
            yield return RunTo(saveMs);
            GameSpeed.Set(true, 1);
            int residents = Population(), wanted = plan.Towns.Sum(t => t.Town.Residents);
            Debug.Log(LogPrefix + $"{residents} residents on the scenario's first day (the plan wants {wanted})");
            if (ScenarioTowns.OffPlan(residents, wanted)) Debug.LogWarning(LogPrefix + $"{residents} residents is more than 15 % off the plan's {wanted}");

            yield return Picture(camera, layouts[0]);
            if (!WriteCity(em, mapName)) yield break;
            Debug.Log(LogPrefix + $"copy {Path.Combine(m_Out, "*")} into Assets/StreamingAssets/Packages/{ScenarioTowns.PackageId}; its map is the folder {mapFolder}, wanted as {main.MapPath} there");
        }

        /// <summary>
        /// Lays one route, a piece after the other, so that each starts at the node the last one ended at. Pieces at
        /// planned heights are of the mode that tunnels: the only one whose ends may be below the ground, and what
        /// digs the tunnel. Its ends' heights are given over the ground as it is by then.
        /// </summary>
        IEnumerator Lay(TunnelRoute route)
        {
            bool rail = route.Kind == TunnelRouteKind.Railway || route.Kind == TunnelRouteKind.Tunnel;
            string preset = rail ? RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current)
                : route.Kind == TunnelRouteKind.Motorway ? RoadPresets.Motorway : RoadPresets.Collector;
            // Laid out for the map's sides, as every road in hand; the game turns it to its area's (#1729).
            CrossSection section = RoadPresets.Get(preset, GameSetup.Current.TrafficSides);
            if (section == null)
            {
                Refused(route.Id, $"no preset '{preset}'");
                yield break;
            }

            TunnelLayout bores = route.Kind == TunnelRouteKind.Tunnel ? TunnelLayout.TwinBore : TunnelLayout.Auto;
            for (int i = 0; i < route.Pieces; i++)
            {
                Bezier3 curve = route.Curve(i);
                BuildRoadCommand command;
                if (route.Kind == TunnelRouteKind.Street)
                {
                    command = new BuildRoadCommand(curve, TerraformContext.ScenarioEditor, section);
                }
                else
                {
                    var shape = new RoadShape(default, curve.A.y - MapSession.GroundHeight(curve.A.x, curve.A.z), curve.D.y - MapSession.GroundHeight(curve.D.x, curve.D.z));
                    command = new BuildRoadCommand(curve, TerraformContext.ScenarioEditor, section, RoadVerticalMode.ConstantSlopeTunnel, null, bores, shape);
                }

                CommandQueue.EnqueueFromRules(command);
                for (int f = 0; f < 600 && CommandQueue.PendingCount > 0; f++) yield return null;
                yield return null;
                if (command.SegmentsCreated == 0) Refused($"piece {i} of {route.Id}, at ({curve.A.x:0}, {curve.A.z:0})", $"{command.Reason} {command.Problem} {command.ProblemDetail}");
            }

            yield return Settle();
            Debug.Log(LogPrefix + $"{route.Id}: {route.Pieces} pieces laid");
        }

        /// <summary>A town's power, transformer and water, as a new generated map's town gets them (<c>MapCreation.OutsideRoadCommands</c>).</summary>
        IEnumerator Connect(TunnelTown town)
        {
            static float3 At(float2 p) => new float3(p.x, 0f, p.y);
            var facilities = new[]
            {
                new PlaceUtilityFacilityCommand(MapCreation.StarterPowerConnection, At(town.PowerAt), 0f, editor: true),
                new PlaceUtilityFacilityCommand(MapCreation.StarterTransformer, At(town.TransformerAt), 0f, editor: true),
                new PlaceUtilityFacilityCommand(MapCreation.StarterWaterConnection, At(town.WaterAt), 0f, editor: true),
            };
            foreach (PlaceUtilityFacilityCommand c in facilities) CommandQueue.EnqueueFromRules(c);
            CommandQueue.EnqueueFromRules(new BuildUtilityLineCommand(MapCreation.StarterPowerLine, At(town.PowerAt), At(town.TransformerAt), editor: true));
            yield return Settle();
            foreach (PlaceUtilityFacilityCommand c in facilities)
            {
                if (c.Placed == Entity.Null) Refused($"{c.Type} of {town.Name}", c.Reason);
            }
        }

        /// <summary>The terminals, the depot and the stations beside their tracks, the company's lines between the terminals, and the terminals and the tunnel handed to the company.</summary>
        IEnumerator Shuttles(EntityManager em, TunnelTownsPlan plan)
        {
            var terminals = new List<float3>();
            float3? depot = null;
            foreach (TunnelFacility facility in plan.Facilities)
            {
                TransportFacilityType type = TransportCatalog.Type(facility.Type);
                var beside = new float3(facility.Beside.x, MapSession.GroundHeight(facility.Beside.x, facility.Beside.y), facility.Beside.y);
                if (type == null || !TransportEditor.BesideNearestRoad(em, type, beside, TrackReach, out float3 at, out float yaw))
                {
                    Refused($"{facility.Type} at ({beside.x:0}, {beside.z:0})", type == null ? "no such facility" : "no track near it");
                    continue;
                }

                var place = new PlaceTransportFacilityCommand(facility.Type, at, yaw, 0, editor: true);
                CommandQueue.EnqueueFromRules(place);
                yield return Settle();
                if (place.Placed == Entity.Null)
                {
                    Refused($"{facility.Type} at ({at.x:0}, {at.z:0})", place.Reason);
                    continue;
                }

                at = em.GetComponentData<TransportFacility>(place.Placed).Position;
                if (type.IsShuttleTerminal) terminals.Add(at);
                else if (type.IsDepot) depot = at;
                if (facility.Company) yield return Give(at, false, facility.Type);
            }

            yield return Give(plan.TunnelMiddle, true, "the tunnel");
            if (terminals.Count < 2 || depot == null) yield break; // refused above

            foreach (TunnelShuttle shuttle in plan.Shuttles)
            {
                var line = new AddBusLineCommand(depot.Value, terminals, shuttle.Trains, LineRadius, editor: true, approved: true, kind: TransitMode.HeavyRail);
                CommandQueue.EnqueueFromRules(line);
                yield return Settle();
                if (line.Line == Entity.Null)
                {
                    Refused($"the line of {shuttle.Train}", line.Reason);
                    continue;
                }

                var service = new SetBusLineServiceCommand(line.Number, null, shuttle.Train, TunnelTownsPlan.CompanyId, shuttle.Minutes, shuttle.Minutes);
                CommandQueue.EnqueueFromRules(service);
                yield return Settle();
                if (service.Reason != null) Refused($"{shuttle.Train} on line {line.Number}", service.Reason);
                else Debug.Log(LogPrefix + $"line {line.Number}: {shuttle.Trains} trains of {shuttle.Train}, one every {shuttle.Minutes} minutes");
            }

            // Step 10 of #1414 opens the other companies' trains here, from plan.RailEdges.british to plan.RailEdges.french,
            // once a line can have an end beyond the map on both sides.
        }

        IEnumerator Give(float3 at, bool tunnel, string what)
        {
            var give = new SetInfrastructureOwnerCommand(at, tunnel, TunnelTownsPlan.CompanyId);
            CommandQueue.EnqueueFromRules(give);
            yield return Settle();
            if (give.Changed == 0) Refused($"giving the company {what}", give.Reason);
            else if (tunnel) Debug.Log(LogPrefix + $"the company owns {give.Changed} pieces of the tunnel");
        }

        /// <summary>
        /// Puts one town's buildings up and fills them, in the batches the other towns get
        /// (<see cref="ScenarioTowns.NextBatch"/>). Its residents are those its own filling settled: the game counts
        /// the people of the whole map.
        /// </summary>
        IEnumerator PutUpTown(EntityManager em, TerrainMap map, TunnelTown town, TownLayout layout)
        {
            float halfX = town.Grid.Width * 0.5f, halfZ = town.Grid.Depth * 0.5f;
            PlotLayout plots = PlotService.Get(em, map);
            List<float2> order = plots == null ? new List<float2>()
                : layout.BuildOrder(plots, PlotService.OccupiedCount).Where(p => math.abs(p.x - town.X) <= halfX && math.abs(p.y - town.Z) <= halfZ).ToList();
            int target = ScenarioTowns.FillTarget(town.Town);
            int placed = 0, residents = 0;
            for (int batch = ScenarioTowns.NextBatch(target, 0, 0, order.Count); batch > 0;
                 batch = ScenarioTowns.NextBatch(target, residents, placed, order.Count - placed))
            {
                for (int i = placed; i < placed + batch; i++) CommandQueue.EnqueueFromRules(new PlaceBuildingCommand(order[i]));
                placed += batch;
                yield return Settle();
                yield return FinishSites(em);
                var fills = layout.Areas().Select(a => new FillBuildingsCommand(a.centre, a.radius)).ToList();
                foreach (FillBuildingsCommand fill in fills) CommandQueue.EnqueueFromRules(fill);
                yield return Settle();
                residents += fills.Sum(f => f.PeopleSettled);
                Debug.Log(LogPrefix + $"{town.Name}: {placed} of {order.Count} plots built; {residents} residents (filling to {target})");
            }

            if (residents < town.Town.Residents * 0.85)
            {
                Debug.LogWarning(LogPrefix + $"{town.Name}: every plot is built and it holds only {residents} residents: give it more blocks or denser ones in TunnelTownsPlan");
            }
        }
    }
}
