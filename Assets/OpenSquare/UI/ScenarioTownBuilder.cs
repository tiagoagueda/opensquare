using System;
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
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The scripted builder of the shipped scenarios' starting towns (#652,
    /// docs/RULESETS.md "The shipped scenarios' towns"). Run by hand, never in
    /// CI: <c>-osscenariotown &lt;id&gt; -osscenariotownout &lt;folder&gt;</c>, one
    /// town per run, from the main menu. For the plan in
    /// <see cref="ScenarioTowns"/> it writes the generated map
    /// (<c>maps/&lt;id&gt;/map.json</c>: a generator and its seed), opens it in
    /// the scenario editor (building free, nothing locked) under the scenario's
    /// ruleset, lays the road to the outside, the streets, the zones, the
    /// services and the twist (a river with one bridge, a flood, a main line,
    /// an island cut from its road, closed works) with ordinary commands, puts
    /// the buildings up and fills them, runs the simulation to the scenario's
    /// first day, and writes the city (<c>cities/&lt;id&gt;.ossave</c>) and a
    /// picture of it (<c>pictures/&lt;id&gt;.png</c>). Everything comes from
    /// the plan and the map's seed, so running it again after the save format
    /// or the simulation changed makes the same town. Copy the folder's
    /// contents into <c>core.scenarios</c>. <c>-osscenariotownquit</c> quits
    /// when done (exit code 0, or 2 when it failed). The simulation runs flat
    /// out at the scenarios' pace (<see cref="FrameTickBudget.FlatOutSeconds"/>,
    /// <see cref="ScenarioTowns.Pace"/>), never paused by an alert, and a town
    /// that takes longer than <c>-osscenariotownminutes</c> (90 by default),
    /// or whose calendar stops, fails. <c>channel-tunnel</c> (#1414) is laid on a
    /// real map instead (<see cref="BuildTunnelTowns"/>).
    /// </summary>
    public sealed partial class ScenarioTownBuilder : MonoBehaviour
    {
        public const string Flag = "-osscenariotown", OutFlag = "-osscenariotownout", QuitFlag = "-osscenariotownquit", MinutesFlag = "-osscenariotownminutes";
        const string LogPrefix = "OpenSquare: scenario town: ";

        /// <summary>How far from the river a grid's near edge stays, metres: room for the bank and the bridge's ramp.</summary>
        const float RiverMargin = 70f;

        /// <summary>The farthest the builder moves a town's grids off water (<see cref="ScenarioTowns.ClearOfWater"/>), metres.</summary>
        const float ClearReach = 1500f;

        /// <summary>The picture's hour of the day, in photo mode's light.</summary>
        const float PictureHour = 11f;

        /// <summary>Real time a frame spends on ticks while the town runs: the picture is drawn about twice a second.</summary>
        const double FlatOutSeconds = 0.5;

        /// <summary>Most rounds of moving the building sites on before the builder gives up on finishing them.</summary>
        const int FinishRounds = 8;

        ScenarioTownPlan m_Plan;
        string m_Out;
        bool m_Failed;
        ScenarioTownWatch m_Watch;

        /// <summary>Whether a town is being built: true from the start until it is written or has failed.</summary>
        public static bool Busy { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string id = DevCommandLine.Value(Flag);
            if (id == null || FindAnyObjectByType<ScenarioTownBuilder>() != null) return;
            TunnelTownsPlan tunnel = TunnelTownsPlan.Find(id); // the one on a real map (#1414)
            ScenarioTownPlan plan = tunnel?.Main ?? ScenarioTowns.Find(id);
            if (plan == null)
            {
                Debug.LogError(LogPrefix + $"no town '{id}'; the towns are {string.Join(", ", ScenarioTowns.All.Select(p => p.Id))}, {TunnelTownsPlan.ChannelTunnelId}");
                if (DevCommandLine.Has(QuitFlag)) GameFlow.Quit(2);
                return;
            }

            string folder = DevCommandLine.Value(OutFlag) ?? Path.Combine(Application.persistentDataPath, "ScenarioTowns");
            Busy = true;
            var go = new GameObject("ScenarioTownBuilder");
            DontDestroyOnLoad(go);
            ScenarioTownBuilder builder = go.AddComponent<ScenarioTownBuilder>();
            builder.m_Plan = plan;
            builder.m_Tunnel = tunnel;
            builder.m_Out = Path.GetFullPath(folder);
            Debug.Log(LogPrefix + $"building '{plan.Id}' into {builder.m_Out}");
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            m_Watch = new ScenarioTownWatch(Time.realtimeSinceStartupAsDouble, ScenarioTownWatch.LimitMinutes(DevCommandLine.Value(MinutesFlag)));

            // The steps, nested ones run here rather than by Unity, so that the time limit is checked every frame whatever runs.
            var steps = new Stack<IEnumerator>();
            steps.Push(m_Tunnel != null ? BuildTunnelTowns() : Build());
            while (steps.Count > 0 && !m_Failed)
            {
                if (m_Watch.OverTime(Time.realtimeSinceStartupAsDouble))
                {
                    Fail($"gave up after {m_Watch.Minutes(Time.realtimeSinceStartupAsDouble):0} minutes ({MinutesFlag} gives more): " +
                         $"the calendar is at {When()}, {Population()} residents");
                    break;
                }

                bool more;
                try
                {
                    more = steps.Peek().MoveNext();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Fail("stopped: " + e.Message);
                    break;
                }

                if (!more)
                {
                    steps.Pop();
                    continue;
                }

                object current = steps.Peek().Current;
                if (current is IEnumerator nested && !(current is CustomYieldInstruction))
                {
                    steps.Push(nested);
                    continue;
                }

                yield return current;
            }

            // A step left half-way (a failure, the time limit) runs its finally blocks: photo mode closed, the camera given back.
            while (steps.Count > 0)
            {
                try
                {
                    (steps.Pop() as IDisposable)?.Dispose();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            FrameTickBudget.FlatOutSeconds = 0;
            Busy = false;
            Debug.Log(LogPrefix + (m_Failed ? "failed" : $"done: {m_Plan.Id} in {m_Out} after {m_Watch.Minutes(Time.realtimeSinceStartupAsDouble):0.0} minutes"));
            if (DevCommandLine.Has(QuitFlag))
            {
                if (m_Failed) GameFlow.Quit(2);
                else GameFlow.Quit();
            }
        }

        void Fail(string why)
        {
            m_Failed = true;
            Debug.LogError(LogPrefix + why);
        }

        /// <summary>
        /// Waits for the main menu, and for the content that updates itself from git when the game starts: no game
        /// starts meanwhile (<see cref="GameContent.StartGame"/>). After ten minutes the game is tried all the same,
        /// so that it says why.
        /// </summary>
        static IEnumerator MenuReady()
        {
            while (!GameFlow.InMenu) yield return null;
            for (int f = 0; f < 10; f++) yield return null;
            float until = Time.realtimeSinceStartup + 600f;
            while (Core.Modding.GitInstaller.AnyJobRunning && Time.realtimeSinceStartup < until) yield return null;
        }

        IEnumerator Build()
        {
            ScenarioTownPlan plan = m_Plan;
            yield return MenuReady();

            // ---- The map: a generator and its seed, in the package's own folder ----
            string mapFolder = Path.Combine(m_Out, plan.MapPath.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(mapFolder)) Directory.Delete(mapFolder, recursive: true);
            ProceduralSettings ground = ProceduralSettings.Default(plan.Seed);
            string climate = null;
            if (!MapLayoutSpec.TryParse(plan.LayoutParts, 0, ref ground, out string layoutError) || !MapLayoutSpec.TryParseClimate(plan.LayoutParts, 0, out climate, out layoutError))
            {
                Fail($"the layout '{plan.Layout}': {layoutError}");
                yield break;
            }

            MapDefinition definition = MapDefinition.Create(plan.Width, plan.Length);
            definition.Tide = Tide.WithRange(2f);
            MapStorage.WriteProcedural(mapFolder, plan.MapName, definition, ground, climate, LandformSet.ForNewMap(ground, climate)); // landforms only where the layout asks (#961)
            TerrainMap map = MapStorage.Load(mapFolder, out string mapName);

            // ---- The game: the scenario editor (free, nothing locked) under the scenario's ruleset ----
            GameSetup setup = GameSetup.ForNewGame();
            setup.Mode = GameMode.Sandbox;
            setup.RulesetId = plan.RulesetId;
            setup.Seed = plan.Seed;
            setup.StartCalendarMs = GameCalendar.ToMilliseconds(plan.BuildYear, plan.BuildMonth, 1, 6);
            setup.StartMoneyCents = plan.MoneyCents;
            setup.Pace = ScenarioTowns.Pace;
            setup.Disasters = DisasterSetting.Off;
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
            if (string.IsNullOrEmpty(GameSetup.Current.CityName))
            {
                GameSetup.Current.CityName = Core.Naming.CityNameCatalog.Current.Generate(Core.Naming.CityNameCatalog.RulesetCountry, plan.Seed);
            }

            // No alert (a bankruptcy warning, an election, a disaster warning) pauses the builder's game: nobody is there to press Space.
            AutoPause.Choices = null;
            GameSpeed.Set(false, 1);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            map = MapSession.Current;

            // ---- The road to the outside, as a new generated map gets it (the island's without its bridge) ----
            if (!(map.Source is ProceduralHeightSource source))
            {
                Fail("the map is not a generated one");
                yield break;
            }

            OutsideRoadPlan road = OutsideRoadPlan.Find(definition.Width, definition.Length, MapCreation.GroundForRoad(source, map.Definition));
            if (road == null)
            {
                Fail("no road leads out of this map: try another seed");
                yield break;
            }

            List<ISimCommand> outside = MapCreation.OutsideRoadCommands(road, GameSetup.Current.TrafficSides.Road);
            for (int i = 0; i < outside.Count; i++)
            {
                // The first Points.Count - 1 commands are the road's pieces, in order: piece i ends at point i + 1.
                bool bridge = i < road.Points.Count - 1 && road.IsBridged(i + 1);
                if (bridge && plan.Twist == TownTwist.Island) continue;
                CommandQueue.EnqueueFromRules(outside[i]);
            }

            if (plan.Twist == TownTwist.Island && !road.Bridged.Any(b => b))
            {
                Debug.LogWarning(LogPrefix + "the road out of the island crosses no water: the town is not on the island; try another seed");
            }

            var anchor = new float3((float)road.Points[0].X, 0f, (float)road.Points[0].Z);
            yield return Settle();

            // ---- The streets ----
            var layout = new TownLayout(plan, map, anchor);
            var streets = layout.Streets().ToList();
            foreach (ISimCommand command in streets) CommandQueue.Enqueue(command);
            yield return Settle();
            foreach (BuildRoadGridCommand grid in streets.OfType<BuildRoadGridCommand>())
            {
                if (grid.StreetsRefused > 0) Debug.LogWarning(LogPrefix + $"{grid.StreetsRefused} streets of a grid were not built: {grid.Reason}");
            }

            // ---- The services, in blocks kept free of zones ----
            foreach ((string type, float2 at, float yaw) in layout.Services()) CommandQueue.Enqueue(new PlaceServiceBuildingCommand(type, at, yaw, editor: true, approved: true));
            yield return Settle();

            // ---- The twist that needs the streets: the main line and its halt ----
            if (plan.Twist == TownTwist.MainLine) yield return MainLine(em, layout);

            // ---- The land-use plan and the zones, block by block ----
            foreach (ISimCommand command in layout.Zones()) CommandQueue.Enqueue(command);
            yield return Settle();

            // ---- The buildings, finished, and their people: from the middle out, until the town has its plan's residents ----
            PlotLayout plots = PlotService.Get(em, map);
            List<float2> order = plots == null ? new List<float2>() : layout.BuildOrder(plots, PlotService.OccupiedCount);
            int target = ScenarioTowns.FillTarget(plan);
            int placed = 0, residents = 0;
            for (int batch = ScenarioTowns.NextBatch(target, 0, 0, order.Count); batch > 0;
                 batch = ScenarioTowns.NextBatch(target, residents, placed, order.Count - placed))
            {
                for (int i = placed; i < placed + batch; i++) CommandQueue.Enqueue(new PlaceBuildingCommand(order[i]));
                placed += batch;
                yield return Settle();
                yield return FinishSites(em);
                foreach ((float3 centre, float radius) in layout.Areas()) CommandQueue.Enqueue(new FillBuildingsCommand(centre, radius));
                yield return Settle();
                residents = Population();
                Debug.Log(LogPrefix + $"{placed} of {order.Count} plots built; {residents} residents (filling to {target})");
            }

            Debug.Log(LogPrefix + $"{placed} buildings placed; {Population()} residents after filling them (the plan wants {plan.Residents}); {Homes(em)} homes");
            if (placed == order.Count && residents < plan.Residents * 0.85)
            {
                Debug.LogWarning(LogPrefix + $"every plot is built and the town holds only {residents} residents: give it more blocks or denser ones in ScenarioTowns");
            }

            // ---- The town runs to the twist, then to the scenario's first day ----
            long saveMs = GameCalendar.ToMilliseconds(plan.SaveYear, plan.SaveMonth, 1, 6);
            long twistMs = saveMs - plan.TwistDaysBefore * GameCalendar.MsPerDay;
            if (plan.TwistDaysBefore > 0)
            {
                yield return RunTo(twistMs);
                Twist(em, layout);
                yield return Settle();
            }

            yield return RunTo(saveMs);
            GameSpeed.Set(true, 1);
            residents = Population();
            Debug.Log(LogPrefix + $"{residents} residents on the scenario's first day (the plan wants {plan.Residents})");
            if (ScenarioTowns.OffPlan(residents, plan.Residents))
            {
                Debug.LogWarning(LogPrefix + $"{residents} residents is more than 15 % off the plan's {plan.Residents}: change the blocks in ScenarioTowns and build again");
            }

            // ---- The picture and the city ----
            yield return Picture(camera, layout);
            if (!WriteCity(em, mapName))
            {
                yield break;
            }

            Debug.Log(LogPrefix + $"copy {Path.Combine(m_Out, "*")} into Assets/StreamingAssets/Packages/{ScenarioTowns.PackageId}");
        }

        /// <summary>Lets the queued commands apply, and a few frames more for the systems that follow them.</summary>
        static IEnumerator Settle()
        {
            for (int f = 0; f < 600 && CommandQueue.PendingCount > 0; f++) yield return null;
            for (int f = 0; f < 20; f++) yield return null;
        }

        /// <summary>
        /// Finishes every building site: moves them on a random two years at a
        /// time (<see cref="AdvanceConstructionCommand"/>, three at once, so the
        /// sites keep different ages) until each is past its end, and waits for
        /// the construction system to hand them over (it looks once a second).
        /// A tall block waits months for its permit and takes a year or more
        /// to build; one move of up to two years left most of them unfinished
        /// and empty (#652).
        /// </summary>
        IEnumerator FinishSites(EntityManager em)
        {
            for (int round = 0; round < FinishRounds; round++)
            {
                (int sites, int due) = Sites(em);
                if (sites == 0) yield break;
                if (sites > due)
                {
                    for (int k = 0; k < 3; k++) CommandQueue.Enqueue(new AdvanceConstructionCommand(730));
                    yield return Settle();
                }

                // At 1x a second of game time is about a second; give the check a few.
                double since = Time.realtimeSinceStartupAsDouble;
                while (Sites(em).due > 0 && Time.realtimeSinceStartupAsDouble - since < 20.0) yield return null;
            }

            int left = Sites(em).sites;
            if (left > 0) Debug.LogWarning(LogPrefix + $"{left} building sites still unfinished after {FinishRounds} rounds");
        }

        /// <summary>The building sites, and those of them past their end, waiting for the construction system.</summary>
        static (int sites, int due) Sites(EntityManager em)
        {
            long now = Now();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<UnderConstruction>());
            using var sites = query.ToComponentDataArray<UnderConstruction>(Unity.Collections.Allocator.Temp);
            int due = 0;
            foreach (UnderConstruction site in sites)
            {
                if (site.EndMs <= now) due++;
            }

            return (sites.Length, due);
        }

        /// <summary>Homes in the finished buildings, for the log.</summary>
        static int Homes(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            using var buildings = query.ToComponentDataArray<Building>(Unity.Collections.Allocator.Temp);
            int homes = 0;
            foreach (Building b in buildings) homes += b.Homes;
            return homes;
        }

        /// <summary>
        /// Runs the simulation flat out (<see cref="FrameTickBudget.FlatOutSeconds"/>:
        /// as many ticks as the machine can, the picture drawn twice a second)
        /// until the calendar reaches <paramref name="calendarMs"/>. Nothing
        /// may pause it: whatever does (an alert the settings pause for) is
        /// logged and the game runs on. A calendar that stops moving fails the
        /// town (<see cref="ScenarioTownWatch.Stalled"/>).
        /// </summary>
        IEnumerator RunTo(long calendarMs)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            FrameTickBudget.FlatOutSeconds = FlatOutSeconds;
            GameSpeed.Set(false, GameSpeed.Fastest);
            m_Watch.Restart();
            long logged = 0;
            int pauses = 0;
            double started = Time.realtimeSinceStartupAsDouble;
            long from = Now();
            try
            {
                while (Now() < calendarMs)
                {
                    if (GameSpeed.Paused)
                    {
                        if (pauses++ < 5) Debug.LogWarning(LogPrefix + $"the game paused at {When()} ({AutoPause.Reason ?? "no reason given"}): running on");
                        GameSpeed.Set(false, GameSpeed.Fastest);
                    }

                    if (m_Watch.Stalled(Time.realtimeSinceStartupAsDouble, Now(), GameSpeed.Paused))
                    {
                        Fail($"the calendar has not moved from {When()} for {m_Watch.StallSeconds:0} s; {Population()} residents");
                        yield break;
                    }

                    if (Now() - logged > 15 * GameCalendar.MsPerDay)
                    {
                        logged = Now();
                        double minutes = (Time.realtimeSinceStartupAsDouble - started) / 60.0;
                        Debug.Log(LogPrefix + $"{GameCalendar.ToDate(logged)}: {Population()} residents ({minutes:0.0} min; {Days(Now() - from, minutes):0.0} days a minute)");
                    }

                    yield return null;
                }
            }
            finally
            {
                FrameTickBudget.FlatOutSeconds = 0;
            }

            GameSpeed.Set(false, 1);
        }

        static double Days(long ms, double minutes) => minutes <= 0 ? 0 : ms / (double)GameCalendar.MsPerDay / minutes;

        static long Now()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return long.MaxValue;
            using EntityQuery query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : long.MaxValue;
        }

        /// <summary>The calendar's date and time now, for the log.</summary>
        static string When()
        {
            long now = Now();
            return now == long.MaxValue ? "no city" : GameCalendar.ToDate(now).ToString();
        }

        static int Population() => (int)Math.Round(RuleStats.ReadForScript("population"));

        /// <summary>The flood and the closed works, on their day.</summary>
        void Twist(EntityManager em, TownLayout layout)
        {
            switch (m_Plan.Twist)
            {
                case TownTwist.Flood:
                    // The river rises over the low town: its edge by the water.
                    CommandQueue.Enqueue(new TriggerDisasterCommand(Core.Disasters.HazardKinds.RiverFlood, 0.7, layout.LowTown.xz, 500f) { Scripted = true });
                    Debug.Log(LogPrefix + $"the river floods the low town at ({layout.LowTown.x:0}, {layout.LowTown.z:0})");
                    break;
                case TownTwist.ClosedWorks:
                    PlotLayout plots = PlotService.Get(em, MapSession.Current);
                    int pulled = 0;
                    if (plots != null)
                    {
                        foreach (Plot plot in plots.Plots)
                        {
                            if (!layout.InWorks(plot.Area.Centre)) continue;
                            CommandQueue.Enqueue(new DemolishBuildingCommand(plot.Area.Centre, editor: true, approved: true));
                            pulled++;
                        }
                    }

                    Debug.Log(LogPrefix + $"the works close: {pulled} plots pulled down");
                    break;
            }
        }

        /// <summary>A double-track main line across the whole map by the town, both ends leaving it, and a halt beside the town.</summary>
        IEnumerator MainLine(EntityManager em, TownLayout layout)
        {
            RailRules rules = RailRules.Current;
            string preset = RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, rules);
            CrossSection section = RoadPresets.Get(preset);
            if (section == null)
            {
                Fail($"no railway preset '{preset}'");
                yield break;
            }

            MapDefinition d = MapSession.Current.Definition;
            float z = layout.LineZ;
            float west = d.Min.x + 5f, east = d.Max.x - 5f;
            const float Piece = 500f;
            for (float x = west; x < east; x += Piece)
            {
                float to = math.min(east, x + Piece);
                CommandQueue.Enqueue(new BuildRoadCommand(Bezier3.Line(new float3(x, 0f, z), new float3(to, 0f, z)), TerraformContext.ScenarioEditor, section,
                    RoadVerticalMode.ConstantSlopeGraded));
            }

            // A street from the town's edge to the line, for the halt to stand by.
            CommandQueue.Enqueue(new BuildRoadCommand(Bezier3.Line(layout.HaltStreetFrom, layout.HaltStreetTo), TerraformContext.ScenarioEditor));
            yield return Settle();

            Core.Transport.TransportFacilityType halt = Core.Transport.TransportCatalog.Type("rail.station");
            if (halt != null && Simulation.Transport.TransportEditor.BesideNearestRoad(em, halt, layout.HaltStreetTo, 80f, out float3 at, out float yaw))
            {
                CommandQueue.Enqueue(new PlaceTransportFacilityCommand("rail.station", at, yaw, 0, editor: true));
                yield return Settle();
            }
            else
            {
                Debug.LogWarning(LogPrefix + "no place for the halt by the line");
            }
        }

        /// <summary>A picture of the town from above at a slant, the interface hidden, as the scenario's card shows it.</summary>
        IEnumerator Picture(RtsCameraController camera, TownLayout layout)
        {
            string path = Path.Combine(m_Out, m_Plan.PicturePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (camera == null || (Application.isBatchMode && !OffscreenShots.Active))
            {
                Debug.LogWarning(LogPrefix + "no graphics: no picture (the card shows the map's layout)");
                yield break;
            }

            bool photo = NetworkAudit.OpenPhotoMode(PictureHour);
            List<(VisualElement root, StyleEnum<DisplayStyle> display)> hidden = NetworkAudit.HideInterface();
            camera.Scripted = true;
            try
            {
                float distance = layout.Radius * 1.6f;
                camera.Pose(new CameraView
                {
                    Focus = new float3(layout.Centre.x, MapSession.GroundHeight(layout.Centre.x, layout.Centre.z), layout.Centre.z),
                    Yaw = 30f, Distance = distance, Tilt = 0f,
                });
                yield return new WaitForSecondsRealtime(5f);
                for (int f = 0; f < 3; f++) yield return null;
                if (OffscreenShots.Active)
                {
                    string why = null;
                    yield return OffscreenShots.TakePicture(path, (ok, detail) => why = ok ? null : detail);
                    if (why != null) Debug.LogWarning(LogPrefix + $"no picture: {why}");
                }
                else
                {
                    while (Screenshots.Busy) yield return null;
                    if (!Screenshots.Take(false, path)) Debug.LogWarning(LogPrefix + "no picture");
                    yield return null;
                    while (Screenshots.Busy) yield return null;
                }
            }
            finally
            {
                camera.Scripted = false;
                if (photo) PhotoMode.Instance.SetOpen(false);
                foreach ((VisualElement root, StyleEnum<DisplayStyle> display) in hidden) root.style.display = display;
            }

            if (File.Exists(path)) Debug.Log(LogPrefix + $"picture {path} ({new FileInfo(path).Length / 1024} kB; give the player -screen-width 640 -screen-height 360 to keep it small)");
        }

        /// <summary>
        /// Writes the city as the scenario's starting city, as the scenario
        /// editor's export does, but pointing at its map by <c>map.json</c> alone
        /// (no folder of this machine's) and keeping the terraforming the streets
        /// made, since the map stays a generator and its seed.
        /// </summary>
        bool WriteCity(EntityManager em, string mapName)
        {
            var warnings = new List<string>();
            SaveFile city = SaveGames.Capture(em, m_Plan.MapName, false, warnings);
            SaveChunk mapChunk = city.Find(MapChunk.Id);
            if (mapChunk == null)
            {
                Fail("the city's save has no map");
                return false;
            }

            city.Set(new SaveChunk(mapChunk.Id, mapChunk.Version, ScenarioTowns.WithoutFolder(mapChunk.Data)));
            city.Header.MapName = mapName;
            string path = Path.Combine(m_Out, m_Plan.CityPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            city.WriteFile(path);
            foreach (string w in warnings) Debug.LogWarning(LogPrefix + "save: " + w);
            long bytes = new FileInfo(path).Length;
            Debug.Log(LogPrefix + $"city {path} ({bytes / 1024} kB)");
            if (bytes > 6L * 1024 * 1024) Debug.LogWarning(LogPrefix + "the city is over 6 MB, the most a shipped scenario's city may be (docs/design/GOALS.md)");
            return true;
        }

        /// <summary>
        /// Where a town's streets, zones and services go, worked out once from
        /// its plan, its map and the road to the outside's town end. Grids are
        /// turned to face the river where the town has one.
        /// </summary>
        internal sealed class TownLayout
        {
            readonly ScenarioTownPlan m_Plan;
            readonly TerrainMap m_Map;
            readonly float3 m_Anchor;

            /// <summary>The main grid's centre and the direction of its first side (radians from +x towards +z).</summary>
            public float3 Centre;
            public float Angle;

            /// <summary>The second grid's centre (across the river, or the works), when the plan has one.</summary>
            public float3 SecondCentre;

            /// <summary>The bridge's two ends (<see cref="TownTwist.OneBridge"/>).</summary>
            float3 m_BridgeFrom, m_BridgeTo;

            /// <summary>Where the river floods first: the main grid's edge by the water.</summary>
            public float3 LowTown;

            /// <summary>The main line's z (<see cref="TownTwist.MainLine"/>) and the street that leads to its halt.</summary>
            public float LineZ;
            public float3 HaltStreetFrom, HaltStreetTo;

            /// <summary>A radius that holds the whole town, metres.</summary>
            public float Radius;

            /// <summary>What each block of the main grid and the second is for (<see cref="ScenarioTowns.Blocks"/>).</summary>
            readonly TownBlock[,] m_MainBlocks, m_SecondBlocks;

            /// <summary>With <paramref name="fixedPlace"/> the grid stays round <paramref name="anchor"/>: a plan for a real map has chosen dry ground for it.</summary>
            public TownLayout(ScenarioTownPlan plan, TerrainMap map, float3 anchor, bool fixedPlace = false)
            {
                m_Plan = plan;
                m_Map = map;
                m_Anchor = anchor;
                Centre = anchor;
                float halfMain = plan.Columns * plan.BlockSize * 0.5f;
                if (plan.Twist == TownTwist.OneBridge || plan.Twist == TownTwist.Flood || plan.Twist == TownTwist.Riverside)
                {
                    // The grid faces the nearest water: its first side runs towards the river.
                    float2 water = NearestWater(anchor.xz, 3000f) ?? anchor.xz + new float2(halfMain + 400f, 0f);
                    float2 towards = math.normalizesafe(water - anchor.xz, new float2(1f, 0f));
                    Angle = math.atan2(towards.y, towards.x);
                    float near = plan.Twist == TownTwist.Flood ? RiverMargin * 0.6f : RiverMargin;
                    Centre = new float3(water.x - towards.x * (halfMain + near), 0f, water.y - towards.y * (halfMain + near));
                    LowTown = new float3(water.x - towards.x * near, 0f, water.y - towards.y * near);
                    if (plan.Twist == TownTwist.OneBridge)
                    {
                        float2 far = FarBank(water, towards);
                        float halfSecond = plan.SecondColumns * plan.SecondBlockSize * 0.5f;
                        SecondCentre = new float3(far.x + towards.x * (halfSecond + RiverMargin), 0f, far.y + towards.y * (halfSecond + RiverMargin));
                        m_BridgeFrom = new float3(water.x - towards.x * RiverMargin, 0f, water.y - towards.y * RiverMargin);
                        m_BridgeTo = new float3(far.x + towards.x * RiverMargin, 0f, far.y + towards.y * RiverMargin);
                    }
                }
                else if (plan.Twist == TownTwist.ClosedWorks)
                {
                    float halfWorks = plan.SecondColumns * plan.SecondBlockSize * 0.5f;
                    SecondCentre = anchor + new float3(halfMain + halfWorks + 60f, 0f, 0f);
                }

                if (!fixedPlace && (plan.Twist == TownTwist.None || plan.Twist == TownTwist.ClosedWorks || plan.Twist == TownTwist.Riverside))
                {
                    // A grid on the outside road's end may reach into a bend of the river, and a street
                    // over water is refused whole (#1170): move the grids clear of it, the road led on to them.
                    var grids = new List<StreetGrid> { Main };
                    if (plan.SecondColumns > 0) grids.Add(Second);
                    (float dx, float dz)? shift = ScenarioTowns.ClearOfWater(grids,
                        (x, z) => !map.Definition.Contains(new float2(x, z)) || map.IsWater(new float2(x, z)), RiverMargin, ClearReach);
                    if (shift.HasValue && (shift.Value.dx != 0f || shift.Value.dz != 0f))
                    {
                        var move = new float3(shift.Value.dx, 0f, shift.Value.dz);
                        Centre += move;
                        SecondCentre += move;
                        Debug.Log(LogPrefix + $"the grids are moved {math.length(move):0} m to keep {RiverMargin:0} m from water");
                    }
                    else if (shift == null)
                    {
                        Debug.LogWarning(LogPrefix + $"the grids reach water or the map's edge, and no place within {ClearReach:0} m is clear: streets over water will be left out");
                    }
                }
                else if (plan.Twist == TownTwist.MainLine)
                {
                    float halfRows = plan.Rows * plan.BlockSize * 0.5f;
                    LineZ = anchor.z + halfRows + 50f;
                    HaltStreetFrom = new float3(anchor.x + plan.BlockSize * 0.5f, 0f, anchor.z + halfRows);
                    HaltStreetTo = new float3(anchor.x + plan.BlockSize * 0.5f, 0f, LineZ - 18f);
                }

                float extent = halfMain * math.SQRT2;
                if (plan.SecondColumns > 0) extent = math.max(extent, math.distance(Centre.xz, SecondCentre.xz) + plan.SecondColumns * plan.SecondBlockSize * 0.75f);
                Radius = math.max(300f, extent);
                m_MainBlocks = ScenarioTowns.Blocks(plan, true);
                m_SecondBlocks = ScenarioTowns.Blocks(plan, false);
            }

            /// <summary>The layout of a town already built, worked out again from its generated map; null when the map is not one or has no road out.</summary>
            public static TownLayout OfPlan(ScenarioTownPlan plan, TerrainMap map)
            {
                if (!(map?.Source is ProceduralHeightSource source)) return null;
                OutsideRoadPlan road = OutsideRoadPlan.Find(map.Definition.Width, map.Definition.Length, MapCreation.GroundForRoad(source, map.Definition));
                return road == null ? null : new TownLayout(plan, map, new float3((float)road.Points[0].X, 0f, (float)road.Points[0].Z));
            }

            public StreetGrid Main => new StreetGrid(Centre.x, Centre.z, Angle, m_Plan.Columns, m_Plan.Rows, m_Plan.BlockSize);

            StreetGrid Second => new StreetGrid(SecondCentre.x, SecondCentre.z, m_Plan.Twist == TownTwist.OneBridge ? Angle : 0f,
                m_Plan.SecondColumns, m_Plan.SecondRows, m_Plan.SecondBlockSize);

            /// <summary>The grids, the road from the outside road's end into the town, and the one bridge or the works' road.</summary>
            public IEnumerable<ISimCommand> Streets()
            {
                CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet, GameSetup.Current.TrafficSides.Road);
                yield return new BuildRoadGridCommand(Main, street, null, TerraformContext.ScenarioEditor);
                if (math.distance(m_Anchor.xz, Centre.xz) > 1f)
                {
                    yield return new BuildRoadCommand(Bezier3.Line(m_Anchor, Centre), TerraformContext.ScenarioEditor);
                }

                if (m_Plan.SecondColumns > 0)
                {
                    yield return new BuildRoadGridCommand(Second, street, null, TerraformContext.ScenarioEditor);
                    if (m_Plan.Twist == TownTwist.OneBridge)
                    {
                        // The one bridge: a span over the river between the two grids' facing edges.
                        yield return new BuildRoadCommand(Bezier3.Line(m_BridgeFrom, m_BridgeTo), TerraformContext.ScenarioEditor, null, RoadVerticalMode.ConstantSlopeElevated);
                    }
                    else
                    {
                        yield return new BuildRoadCommand(Bezier3.Line(Centre, SecondCentre), TerraformContext.ScenarioEditor);
                    }
                }
            }

            /// <summary>Service buildings: type, place and yaw, at the middle of blocks by the town's centre, facing a street.</summary>
            public IEnumerable<(string type, float2 at, float yaw)> Services()
            {
                var wanted = new List<(string id, string category)> { ("education.primary", "education.primary"), ("health.centre", "health") };
                if (m_Plan.Police) wanted.Add(("police.station", "police"));
                if (m_Plan.FullServices)
                {
                    wanted.Add(("education.secondary", "education.secondary"));
                    wanted.Add(("fire.station", "fire"));
                }

                var blocks = new List<(int, int)>();
                for (int c = 0; c < m_Plan.Columns; c++)
                {
                    for (int r = 0; r < m_Plan.Rows; r++)
                    {
                        if (m_MainBlocks[c, r] == TownBlock.Service) blocks.Add((c, r));
                    }
                }

                for (int i = 0; i < wanted.Count && i < blocks.Count; i++)
                {
                    ServiceType type = ServiceRegistry.Current.Types.FirstOrDefault(t => t.Id == wanted[i].id)
                                       ?? ServiceRegistry.Current.Types.FirstOrDefault(t => t.CategoryId == wanted[i].category);
                    if (type == null)
                    {
                        Debug.LogWarning(LogPrefix + $"no service of '{wanted[i].category}' in these packages");
                        continue;
                    }

                    yield return (type.Id, BlockCentre(Main, blocks[i].Item1, blocks[i].Item2), math.degrees(Angle));
                }
            }

            /// <summary>The land-use plan and the zones, block by block as <see cref="ScenarioTowns.Blocks"/> has them: the centre mixed, dense homes round it, houses round the edge, shops, a corner for workshops, and the works.</summary>
            public IEnumerable<ISimCommand> Zones()
            {
                Ruleset rules = Rules.Current;
                foreach ((StreetGrid grid, bool main) in Grids())
                {
                    // The plan first: homes over the whole grid, then other uses where they go.
                    float half = math.max(grid.Columns * grid.BlockSize, grid.Rows * grid.BlockDepth) * 0.75f;
                    bool isWorks = !main && m_Plan.Twist == TownTwist.ClosedWorks;
                    yield return new ChangeLandUsePlanCommand(new float2(grid.CentreX, grid.CentreZ), half,
                        isWorks ? LandUse.IndustrialHeavy : LandUse.Residential, PlanAuthority.ScenarioEditor, true);
                    TownBlock[,] kinds = main ? m_MainBlocks : m_SecondBlocks;
                    for (int c = 0; c < grid.Columns; c++)
                    {
                        for (int r = 0; r < grid.Rows; r++)
                        {
                            string zone = ZoneFor(rules, kinds[c, r]);
                            if (zone == null) continue;
                            float2 at = BlockCentre(grid, c, r);
                            LandUse use = UseOf(rules, zone);
                            if (use != LandUse.Residential)
                            {
                                yield return new ChangeLandUsePlanCommand(at, grid.BlockSize * 0.5f, use, PlanAuthority.ScenarioEditor, true);
                            }

                            yield return new ZoneAreaCommand(ZoneShape.Fill, at, at, ZoneSelection.MinDepth, zone, true);
                        }
                    }
                }
            }

            /// <summary>Where to fill buildings with people: each grid, within the largest area the command takes.</summary>
            public IEnumerable<(float3 centre, float radius)> Areas()
            {
                foreach ((StreetGrid grid, bool _) in Grids())
                {
                    float radius = math.min(FillBuildingsCommand.MaxRadius,
                        math.max(grid.Columns * grid.BlockSize, grid.Rows * grid.BlockDepth) * 0.75f + 20f);
                    yield return (new float3(grid.CentreX, 0f, grid.CentreZ), radius);
                }
            }

            /// <summary>
            /// The free plots' middles in the order the builder puts buildings
            /// up: the works first (they must stand to close), then every
            /// grid's plots from its middle out, the grids side by side, so
            /// that a town that reaches its plan early leaves its edge zoned
            /// and empty for the game to grow.
            /// </summary>
            public List<float2> BuildOrder(PlotLayout plots, int firstFree)
            {
                var order = new List<(bool works, float reach, float2 at)>();
                var grids = Grids().Select(g => g.grid).ToList();
                for (int i = firstFree; i < plots.Plots.Count; i++)
                {
                    float2 at = plots.Plots[i].Area.Centre;
                    float reach = float.MaxValue;
                    foreach (StreetGrid g in grids)
                    {
                        float half = math.max(g.Columns * g.BlockSize, g.Rows * g.BlockDepth) * 0.5f;
                        reach = math.min(reach, math.distance(at, new float2(g.CentreX, g.CentreZ)) / math.max(1f, half));
                    }

                    order.Add((InWorks(at), reach, at));
                }

                return order.OrderByDescending(o => o.works).ThenBy(o => o.reach).ThenBy(o => o.at.x).ThenBy(o => o.at.y).Select(o => o.at).ToList();
            }

            /// <summary>Whether a point lies in the works (<see cref="TownTwist.ClosedWorks"/>).</summary>
            public bool InWorks(float2 p)
            {
                if (m_Plan.Twist != TownTwist.ClosedWorks) return false;
                float halfX = m_Plan.SecondColumns * m_Plan.SecondBlockSize * 0.5f, halfZ = m_Plan.SecondRows * m_Plan.SecondBlockSize * 0.5f;
                return math.abs(p.x - SecondCentre.x) <= halfX && math.abs(p.y - SecondCentre.z) <= halfZ;
            }

            IEnumerable<(StreetGrid grid, bool main)> Grids()
            {
                yield return (Main, true);
                if (m_Plan.SecondColumns > 0) yield return (Second, false);
            }

            internal static float2 BlockCentre(in StreetGrid grid, int c, int r)
            {
                float u = (c + 0.5f) * grid.BlockSize - grid.Columns * grid.BlockSize * 0.5f;
                float v = (r + 0.5f) * grid.BlockDepth - grid.Rows * grid.BlockDepth * 0.5f;
                float cos = math.cos(grid.Angle), sin = math.sin(grid.Angle);
                return new float2(grid.CentreX + u * cos - v * sin, grid.CentreZ + u * sin + v * cos);
            }

            /// <summary>The ruleset's zone for a block, or null for one kept free of zones.</summary>
            internal static string ZoneFor(Ruleset rules, TownBlock kind)
            {
                string dense = ZoneOf(rules, LandUseGroup.Residential, denser: true);
                string houses = ZoneOf(rules, LandUseGroup.Residential, denser: false);
                string centre = ZoneOf(rules, LandUseGroup.Mixed, denser: true) ?? ZoneOf(rules, LandUseGroup.Commercial, denser: true);
                return kind switch
                {
                    TownBlock.Service => null,
                    TownBlock.Works => IndustryOf(rules, heavy: true),
                    TownBlock.Centre => centre ?? dense ?? houses,
                    TownBlock.Shops => ZoneOf(rules, LandUseGroup.Commercial, denser: true) ?? centre ?? dense,
                    TownBlock.Workshops => IndustryOf(rules, heavy: false) ?? houses ?? dense,
                    TownBlock.Dense => dense ?? houses,
                    _ => houses ?? dense,
                };
            }

            /// <summary>A zone of the group: the densest or the least dense by floor area.</summary>
            static string ZoneOf(Ruleset rules, LandUseGroup group, bool denser)
            {
                var classes = rules?.LandUseClasses.Where(c => c.Group == group).ToList();
                if (classes == null || classes.Count == 0) return null;
                LandUseClass pick = denser
                    ? classes.OrderByDescending(c => c.MaxFloorAreaRatioMilli).ThenBy(c => c.Id, StringComparer.Ordinal).First()
                    : classes.OrderBy(c => c.MaxFloorAreaRatioMilli).ThenBy(c => c.Id, StringComparer.Ordinal).First();
                return pick.Id;
            }

            /// <summary>Industry by how much it may pollute: the cleanest for workshops, the dirtiest for works.</summary>
            static string IndustryOf(Ruleset rules, bool heavy)
            {
                var classes = rules?.LandUseClasses.Where(c => c.Group == LandUseGroup.Industrial).ToList();
                if (classes == null || classes.Count == 0) return null;
                return (heavy
                    ? classes.OrderByDescending(c => c.MaxPollutionClass).ThenBy(c => c.Id, StringComparer.Ordinal)
                    : classes.OrderBy(c => c.MaxPollutionClass).ThenBy(c => c.Id, StringComparer.Ordinal)).First().Id;
            }

            /// <summary>The land use a zone stands on in the plan.</summary>
            internal static LandUse UseOf(Ruleset rules, string zone)
            {
                LandUseClass c = rules?.LandUse(zone);
                if (c?.Rules != null && c.Rules.PlanClasses.Length > 0) return c.Rules.PlanClasses[0];
                return c?.Group switch
                {
                    LandUseGroup.Commercial => LandUse.Commercial,
                    LandUseGroup.Industrial => c.MaxPollutionClass >= 3 ? LandUse.IndustrialHeavy : LandUse.IndustrialLight,
                    _ => LandUse.Residential,
                };
            }

            /// <summary>The nearest water to a point, searched ring by ring, or null within <paramref name="reach"/>.</summary>
            float2? NearestWater(float2 from, float reach)
            {
                const float Step = 20f;
                for (float r = Step; r <= reach; r += Step)
                {
                    int samples = (int)math.ceil(2f * math.PI * r / Step);
                    for (int k = 0; k < samples; k++)
                    {
                        float a = 2f * math.PI * k / samples;
                        float2 p = from + new float2(math.cos(a), math.sin(a)) * r;
                        if (m_Map.Definition.Contains(p) && m_Map.IsWater(p)) return p;
                    }
                }

                return null;
            }

            /// <summary>Where the river ends across from <paramref name="water"/>, going on in <paramref name="towards"/>.</summary>
            float2 FarBank(float2 water, float2 towards)
            {
                float2 p = water;
                int dry = 0;
                for (int i = 0; i < 300 && dry < 3; i++)
                {
                    p += towards * 5f;
                    dry = m_Map.IsWater(p) ? 0 : dry + 1;
                }

                return p;
            }
        }
    }
}
