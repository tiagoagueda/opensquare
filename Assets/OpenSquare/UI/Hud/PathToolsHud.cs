using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// Click tools for what only the console built before (issue #569), all
    /// on one <see cref="PathTool"/>: monorails and street lifts with the
    /// public transport tools, airports' runways, oil pipelines with the gas
    /// tools, irrigation canals with the water tools, and walls, levees,
    /// quays and canals in a menu of their own. Each spec checks and prices
    /// its points with the same code as its console command and builds with
    /// the same command. In the current HUD's registry; the M12 redesign
    /// places them in the dock (#461, #419).
    /// </summary>
    public static partial class PathToolsHud
    {
        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static bool Editor => GameSession.IsScenarioEditor;

        /// <summary>Whether big transport the city cannot pay for is asked of the state (#887): a game, not the editor, whose player's office lobbies.</summary>
        static bool AsksTheState => !Editor && OpenSquare.Presentation.Tools.StateAsks.MayAsk;

        static bool CityAffords(long cents) => OpenSquare.Core.Economy.EconomySession.Current?.Budget is not OpenSquare.Core.Economy.MunicipalBudget budget || budget.CanAfford(cents);

        static float2[] Line(IReadOnlyList<float3> points) => points.Select(p => p.xz).ToArray();

        public static void Register(PathTool tool)
        {
            if (tool == null)
            {
                return;
            }

            s_InHand = tool;
            HudTool PathHudTool(PathToolSpec spec, string group, int order, [Localised] string name, IconKind icon, string feature, int firstYear = 0) => new HudTool
            {
                Id = spec.Id, Group = group, Order = order, Name = name, Icon = icon, Feature = feature,
                Refusal = firstYear > 0 ? () => TransportHud.EraRefusal(firstYear) : (System.Func<string>)null,
                IsActive = () => tool.Is(spec.Id),
                Toggle = () =>
                {
                    if (tool.Is(spec.Id)) tool.Leave();
                    else tool.Select(spec);
                },
                Hint = () => tool.Hint(),
            };

            void AddPathTool(PathToolSpec spec, string group, int order, [Localised] string name, IconKind icon, string feature = null) =>
                HudRegistry.Register(PathHudTool(spec, group, order, name, icon, feature));

            // TRANSLATORS: A name or label in the path tools hud. Short text: keep the translation short too
            string buses = Translations.Mark("Buses");
            // One tool per catalogue type (#610): funiculars (#611) between their two stations, monorails,
            // street lifts, airports and, from pad to pad, helicopter lines (#425).
            foreach (FunicularType t in Funiculars.Types)
            {
                TransportHud.List(TransportGroups.Of(t), PathHudTool(Funicular(t.Id), buses, 41, t.Name, IconKind.Mountain, null, t.FirstYear), "funicular");
            }

            foreach (MonorailType t in MonorailCatalog.Types)
            {
                TransportHud.List(TransportGroups.Of(t), PathHudTool(Monorail(t.Id), buses, 42, t.Name, IconKind.Train, MonorailEditor.Feature, t.FirstYear), "monorail");
            }

            foreach (StreetLiftType t in StreetLifts.Types)
            {
                TransportHud.List(TransportGroups.Of(t), PathHudTool(Lift(t.Id), buses, 43, t.Name, IconKind.Raise, null, t.FirstYear));
            }

            foreach (AirportType t in Airports.Types)
            {
                TransportHud.List(TransportGroups.Of(t), PathHudTool(Airport(t.Id), buses, 44, t.Name, IconKind.Departures, OpenSquare.Core.Rules.Features.Airport));
            }

            foreach (HelicopterServiceType t in TransportContent.Current.Helicopters.All)
            {
                TransportHud.List(TransportGroups.Of(t), PathHudTool(HeliLine(t.Id), buses, 45, t.Name, IconKind.Departures, null, t.FirstYear));
            }

            AddPathTool(RemoveFunicular(), buses, 41, "Take up a funicular", IconKind.Remove);
            // Robotaxi service areas (#423): draw, paint or erase where the operator picks up and drops off, or give it the whole municipality.
            AddPathTool(RobotaxiPolygon(), buses, 46, "Robotaxi service area: draw", IconKind.DrawArea);
            AddPathTool(RobotaxiBrush(true), buses, 46, "Robotaxi service area: paint", IconKind.Paint);
            AddPathTool(RobotaxiBrush(false), buses, 46, "Robotaxi service area: erase", IconKind.Remove);
            AddPathTool(RobotaxiWhole(), buses, 46, "Robotaxi service area: whole municipality", IconKind.District);
            RobotaxiOptions(buses);
            // Flight corridors (#425): lines over the town the helicopters may follow over its dense parts.
            AddPathTool(HeliCorridor(), buses, 45, "Helicopter flight corridor", IconKind.Departures);
            AddPathTool(RenameHeliCorridor(), buses, 45, "Name a helicopter flight corridor", IconKind.Tag);
            AddPathTool(RemoveHeliCorridor(), buses, 45, "Remove a helicopter flight corridor", IconKind.Remove);
            // TRANSLATORS: The name of a transit tool, shown on mouse-over: builds a monorail depot (#1145). Short text: keep the translation short too
            AddPathTool(MonorailDepotTool(), buses, 42, "Monorail depot", IconKind.Warehouse, MonorailEditor.Feature);   // #1145
            AddPathTool(RemoveMonorail(), buses, 45, "Take down a monorail", IconKind.Remove, MonorailEditor.Feature);
            AddPathTool(RemoveLift(), buses, 45, "Take down a street lift", IconKind.Remove);
            AddPathTool(CloseAirport(), buses, 45, "Close an airport", IconKind.Remove, OpenSquare.Core.Rules.Features.Airport);
            LineTunnelOptions(buses, tool);
            LineBridgeOptions(buses, tool);   // #1765
            TunnelPlatformTools(buses, AddPathTool);
            AirportOptions(buses);
            AirportPartTools(buses, AddPathTool);   // airports from parts (#1415)
            SeaplaneTools(buses, AddPathTool, PathHudTool);   // seaplane bases and lines (#1437)
            HeliportTools(buses, AddPathTool);   // heliports and vertiports from parts (#1444)

            // TRANSLATORS: A name or label in the path tools hud. Short text: keep the translation short too
            string gas = Translations.Mark("Gas");
            // Their diameters are in the tool's hint, in the player's units (#776).
            AddPathTool(Pipeline("oil.crude_300"), gas, 60, "Crude oil pipeline", IconKind.Gas);
            AddPathTool(Pipeline("oil.crude_600"), gas, 60, "Large crude oil pipeline", IconKind.Gas);
            AddPathTool(Pipeline("oil.products_250"), gas, 60, "Oil products pipeline", IconKind.Gas);
            AddPathTool(RemovePipeline(), gas, 61, "Take out an oil pipeline", IconKind.Remove);

            // TRANSLATORS: "Irrigation canal": A text in the path tools hud, beside the water icon. Short text: keep the translation short too | "Water": A name or label in the path tools hud, beside the water icon. Short text: keep the translation short too
            AddPathTool(Irrigation(), Translations.Mark("Water"), 32, "Irrigation canal", IconKind.Water);
            // TRANSLATORS: A name or label in the path tools hud, beside the remove icon. Short text: keep the translation short too
            AddPathTool(RemoveIrrigation(), Translations.Mark("Water"), 33, "Remove an irrigation canal", IconKind.Remove);

            string waterworks = Translations.Mark("Walls and canals");
            HudRegistry.Register(new HudMenu { Group = waterworks, Name = "Walls and canals", Icon = IconKind.Water });
            AddPathTool(Wall(WallKind.FloodWall), waterworks, 70, "Flood wall", IconKind.Building);
            // TRANSLATORS: A text in the path tools hud, beside the mountain icon. Short text: keep the translation short too
            AddPathTool(Wall(WallKind.Levee), waterworks, 70, "Levee", IconKind.Mountain);
            AddPathTool(Wall(WallKind.Retaining), waterworks, 70, "Retaining wall", IconKind.Building);
            // TRANSLATORS: A text in the path tools hud, beside the water icon. Short text: keep the translation short too
            AddPathTool(Wall(WallKind.Quay), waterworks, 70, "Quay", IconKind.Water);
            // TRANSLATORS: A text in the path tools hud, beside the water icon. Short text: keep the translation short too
            AddPathTool(Canal(CanalUse.Navigation), waterworks, 71, "Navigation canal", IconKind.Water);
            // TRANSLATORS: A text in the path tools hud, beside the storm drain icon. Short text: keep the translation short too
            AddPathTool(Canal(CanalUse.Drainage), waterworks, 71, "Drainage channel", IconKind.StormDrain);
            AddPathTool(Canal(CanalUse.MillRace), waterworks, 71, "Mill race: water led to a mill", IconKind.Water);
            AddPathTool(Canal(CanalUse.StormChannel), waterworks, 71, "Storm channel: also carries floodwater", IconKind.StormDrain);
            // TRANSLATORS: The name of a tool, shown on mouse-over: digs a tunnel for boats through a hill (#1679). Short text: keep the translation short too
            AddPathTool(CanalTunnel(), waterworks, 71, "Canal tunnel", IconKind.Ferry);
            // TRANSLATORS: The name of a tool, shown on mouse-over (#1679). Short text: keep the translation short too
            AddPathTool(RemoveCanalTunnel(), waterworks, 73, "Fill in a canal tunnel", IconKind.Remove);
            // TRANSLATORS: The name of a tool, shown on mouse-over: carries a canal over a valley, a road or a river (#1765). Short text: keep the translation short too
            AddPathTool(CanalBridge(), waterworks, 71, "Canal bridge", IconKind.Ferry);
            // TRANSLATORS: The name of a tool, shown on mouse-over (#1765). Short text: keep the translation short too
            AddPathTool(RemoveCanalBridge(), waterworks, 73, "Take down a canal bridge", IconKind.Remove);
            AddPathTool(ReshapeCanal(), waterworks, 71, "Reshape a canal: its width and depth at a point", IconKind.Ruler);
            AddPathTool(PlaceLock(), waterworks, 71, "Canal lock or weir, placed by hand", IconKind.Ferry);   // #842, M13 wave 6
            AddPathTool(AddGate(), waterworks, 72, "Add a flood gate to a wall", IconKind.Link);
            AddPathTool(SwitchGates(), waterworks, 72, "Open or close a wall's gates", IconKind.Link);
            AddPathTool(RepairWall(), waterworks, 72, "Repair a breached wall", IconKind.Construction);
            AddPathTool(RemoveWall(), waterworks, 73, "Remove a wall, levee or quay", IconKind.Remove);
            AddPathTool(RemoveCanal(), waterworks, 73, "Remove a canal", IconKind.Remove);
            AddPathTool(RemoveLock(), waterworks, 73, "Take out a lock placed by hand", IconKind.Remove);
            WaterworksOptions(waterworks);
            CanalTunnelOptions(waterworks, tool);
            CanalBridgeOptions(waterworks, tool);

            // A second deck on a bridge or tunnel (issue #34), in the road tool's cross-section.
            AddPathTool(Deck(Core.Roads.Bridges.StructureLevel.Beside, false), "Roads", 20, "Second deck: beside, on the right", IconKind.RoadModule);
            AddPathTool(Deck(Core.Roads.Bridges.StructureLevel.Beside, true), "Roads", 20, "Second deck: beside, on the left", IconKind.RoadModule);
            AddPathTool(Deck(Core.Roads.Bridges.StructureLevel.Below, false), "Roads", 20, "Second deck: below", IconKind.Lower);
            AddPathTool(Deck(Core.Roads.Bridges.StructureLevel.Above, false), "Roads", 20, "Second deck: above", IconKind.Raise);
        }

        // ---------- Public transport ----------

        /// <summary>How near a click must be to a pad's middle to pick it, metres.</summary>
        const float PadPickMetres = 60f;

        static HeliAirspace s_Airspace;
        static float s_AirspaceAt = float.NegativeInfinity;

        /// <summary>The town as helicopters see it for the line tool's preview (#425), built again every few seconds (the command plans afresh).</summary>
        static HeliAirspace Airspace(EntityManager em)
        {
            if (s_Airspace == null || UnityEngine.Time.unscaledTime - s_AirspaceAt > 5f)
            {
                s_Airspace = HeliShuttleSystem.BuildAirspace(em);
                s_AirspaceAt = UnityEngine.Time.unscaledTime;
            }

            return s_Airspace;
        }

        static PathToolSpec HeliLine(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            MaxPoints = 2,
            HalfWidth = 2f,
            Instructions = Translations.Mark("Click the pad it leaves from, then the pad it flies to: a heliport, a rooftop helipad or the airport."),
            Check = (em, points, _) =>
            {
                HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                HelicopterServiceType type = OpenSquare.Core.Transport.TransportContent.Current.Helicopters.Find(typeId);
                if (system == null || type == null) return (Translations.Mark("This kind of helicopter service is not in the loaded content."), null);
                if (points.Count == 0 || !system.NearestPad(em, points[0].x, points[0].z, PadPickMetres, out HeliPad from)) return (Translations.Mark("Click on a helipad."), null);
                if (points.Count < 2) return (null, null);
                if (!system.NearestPad(em, points[1].x, points[1].z, PadPickMetres, out HeliPad to)) return (Translations.Mark("Click on a helipad."), null);
                // The way it would fly over the town (#425), shown on the map by the overlay; refused as the command does, by the pads' own rules too (#1728).
                HeliAirspace town = Airspace(em);
                from.Congested = HeliShuttleSystem.IsDense(town, from);
                to.Congested = HeliShuttleSystem.IsDense(town, to);
                HeliRoute route = HeliShuttles.Refusal(from, to, type) == null ? HeliCorridors.Plan(town, from, to, TransitRules.Current.Helicopters) : null;
                string reason = system.Lines.Refusal(typeId, from, to, type, route, id => OpenSquare.Core.Transport.TransportContent.Current.Helicopters.Find(id));
                if (reason != null) return (reason, null);
                double km = route.Km;
                // TRANSLATORS: A text in the path tools hud. {0} is the kilometres; {1} is the departures per day; {2} is an amount of money
                string quote = Translations.T("{0}, up to {1} flights a day each way, {2} a seat.", DisplayUnits.Kilometres(km * 1000.0, "0.0"),
                    type.DeparturesPerDay, Money(type.FareCents(km)));
                if (route.ViaCorridor) quote += " " + Translations.T("Round the dense town along a corridor.");
                // TRANSLATORS: A text in the path tools hud. {0} is a height; {1} is the ceil
                else if (route.High) quote += " " + Translations.T("Over the dense town at {0}, {1} minutes longer.", DisplayUnits.Height(route.CruiseM), (int)math.ceil(route.ExtraMinutes));
                return (null, quote);
            },
            Overlay = (em, points) =>
            {
                HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                if (system == null || points.Count < 2 || !system.NearestPad(em, points[0].x, points[0].z, PadPickMetres, out HeliPad from)
                    || !system.NearestPad(em, points[1].x, points[1].z, PadPickMetres, out HeliPad to) || from.Id == to.Id)
                {
                    return null;
                }

                HeliRoute route = HeliCorridors.Plan(Airspace(em), from, to, TransitRules.Current.Helicopters);
                var segments = new List<(float2, float2)>(CorridorSegments(em));
                for (int i = 1; i < route.Points.Count; i++)
                {
                    segments.Add((new float2(route.Points[i - 1].x, route.Points[i - 1].z), new float2(route.Points[i].x, route.Points[i].z)));
                }

                return segments;
            },
            OverlayHalfWidth = 6f,
            Make = (points, _) =>
            {
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                long a = system != null && system.NearestPad(em, points[0].x, points[0].z, PadPickMetres, out HeliPad from) ? from.Id : 0;
                long b = system != null && points.Count > 1 && system.NearestPad(em, points[1].x, points[1].z, PadPickMetres, out HeliPad to) ? to.Id : 0;
                return new AddHeliLineCommand(typeId, a, b);
            },
            Result = c => c is AddHeliLineCommand add && (add.Number > 0 || add.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the number
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Helicopter line {0} is open.", add.Number)
                : null,
        };

        /// <summary>The flight corridors the player drew (#425), as segments for the overlay.</summary>
        /// <summary>Every monorail's switches (#1145) as marks on the map: a bar along each switch or crossover, a ring for each loop.</summary>
        static List<(float2 a, float2 b)> MonorailSwitchMarks(EntityManager em)
        {
            var segments = new List<(float2, float2)>();
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null) continue;
                foreach (MonorailSwitch w in MonorailEditor.Built(em, e).Switches(type))
                {
                    var at = new float2(w.X, w.Z);
                    var forward = new float2(math.sin(w.Yaw), math.cos(w.Yaw));
                    if (w.Kind == MonorailSwitchKind.Loop)
                    {
                        for (int k = 0; k < 12; k++)
                        {
                            float a0 = k * math.PI / 6f, a1 = (k + 1) * math.PI / 6f;
                            segments.Add((at + new float2(math.cos(a0), math.sin(a0)) * type.LoopRadiusM, at + new float2(math.cos(a1), math.sin(a1)) * type.LoopRadiusM));
                        }

                        continue;
                    }

                    segments.Add((at - forward * (type.SwitchLengthM * 0.5f), at + forward * (type.SwitchLengthM * 0.5f)));
                }
            }

            // Depots' switches and access beams (#1145).
            foreach ((Entity e, MonorailDepot d) in MonorailDepotEditor.Depots(em))
            {
                MonorailType type = MonorailCatalog.Type(d.TypeId);
                if (type == null) continue;
                if (d.Switch)
                {
                    float2 at = d.SwitchPosition.xz, forward = d.SwitchDirection;
                    segments.Add((at - forward * (type.SwitchLengthM * 0.5f), at + forward * (type.SwitchLengthM * 0.5f)));
                }

                MonorailDepotLayout l = MonorailDepotEditor.Built(em, e);
                for (int i = 1; i < l.Access.Count; i++) segments.Add((new float2(l.Access[i - 1].X, l.Access[i - 1].Z), new float2(l.Access[i].X, l.Access[i].Z)));
            }

            return segments;
        }

        static List<(float2 a, float2 b)> CorridorSegments(EntityManager em)
        {
            var segments = new List<(float2, float2)>();
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            if (system == null) return segments;
            foreach (KeyValuePair<int, List<(float x, float z)>> c in system.Lines.Corridors.All)
            {
                for (int i = 1; i < c.Value.Count; i++) segments.Add((new float2(c.Value[i - 1].x, c.Value[i - 1].z), new float2(c.Value[i].x, c.Value[i].z)));
            }

            return segments;
        }

        static PathToolSpec HeliCorridor() => new PathToolSpec
        {
            Id = "transport.heli.corridor",
            MaxPoints = HeliCorridorSet.MaxPoints,
            HalfWidth = 4f,
            Instructions = Translations.Mark("Click a flight corridor's line over the town, point by point; Enter draws it. Helicopter lines may follow it over the dense town."),
            Check = (em, points, _) =>
            {
                float metres = 0f;
                for (int i = 1; i < points.Count; i++) metres += math.distance(points[i - 1].xz, points[i].xz);
                // TRANSLATORS: A text in the path tools hud. {0} is a length
                if (metres < HeliCorridorSet.MinLengthM) return (Translations.T("A flight corridor is at least {0} long.", DisplayUnits.Length(HeliCorridorSet.MinLengthM)), null);
                // TRANSLATORS: A text in the path tools hud. {0} is a length
                return (null, Translations.T("A corridor {0} long.", DisplayUnits.Length(metres)));
            },
            Make = (points, _) => new AddHeliCorridorCommand(Line(points)),
            Result = c => c is AddHeliCorridorCommand add && (add.Number > 0 || add.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the corridor title
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("{0} is drawn.", CorridorTitle(add.Number))
                : null,
            Overlay = (em, _) => CorridorSegments(em),
        };

        /// <summary>A corridor as the player sees it: its number and name, or the way it runs (issue #592).</summary>
        static string CorridorTitle(int number)
        {
            HeliShuttleSystem system = HeliShuttleSystem.Of(World.DefaultGameObjectInjectionWorld);
            string title = system?.Lines.Corridors.Title(number);
            // TRANSLATORS: A text in the path tools hud. {0} is the number
            return string.IsNullOrEmpty(title) ? Translations.T("Flight corridor {0}", number) : title;
        }

        /// <summary>Click a flight corridor to name it (issue #592): a dialog like the city's asks for the name.</summary>
        static PathToolSpec RenameHeliCorridor() => new PathToolSpec
        {
            Id = "transport.heli.corridor.rename",
            HalfWidth = 4f,
            Instructions = Translations.Mark("Click a flight corridor to give it a name."),
            Pick = (em, at) =>
            {
                HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                int n = system?.Lines.Corridors.Nearest(at.x, at.z, 100f) ?? 0;
                if (n == 0) return (null, null);
                // TRANSLATORS: A heading in the path tools hud. {0} is the corridor title
                return (Translations.T("Name {0}.", CorridorTitle(n)), new RenameHeliCorridorCommand(n, system.Lines.Corridors.NameOf(n)));
            },
            PickedHere = c =>
            {
                if (c is RenameHeliCorridorCommand rename) HeliCorridorRenameDialog.Open(rename.Number, rename.Name);
            },
            // TRANSLATORS: A text in the path tools hud. {0} is the number
            Result = c => c is RenameHeliCorridorCommand rm && rm.Done ? Translations.T("Flight corridor {0} is named.", rm.Number) : null,
            Overlay = (em, _) => CorridorSegments(em),
        };

        static PathToolSpec RemoveHeliCorridor() => new PathToolSpec
        {
            Id = "transport.heli.corridor.remove",
            HalfWidth = 4f,
            Instructions = Translations.Mark("Click a flight corridor to take it away."),
            Pick = (em, at) =>
            {
                HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                int n = system?.Lines.Corridors.Nearest(at.x, at.z, 100f) ?? 0;
                if (n == 0) return (null, null);
                // TRANSLATORS: A heading in the path tools hud. {0} is the corridor title
                return (Translations.T("Take away {0}.", CorridorTitle(n)), new RemoveHeliCorridorCommand(n));
            },
            // TRANSLATORS: A text in the path tools hud. {0} is the number
            Result = c => c is RemoveHeliCorridorCommand rm && rm.Removed ? Translations.T("Flight corridor {0} is taken away.", rm.Number) : null,
            Overlay = (em, _) => CorridorSegments(em),
        };

        static PathToolSpec Funicular(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            Bends = true,
            MaxStops = 2,
            MaxPoints = PlaceFunicularCommand.MaxBends + 2,
            HalfWidth = FunicularLines.ClearHalfWidthM,
            Value = LineValue,
            // TRANSLATORS: the funicular tool's hint, under the tools; Shift and right click are the keys and mouse button.
            Instructions = Translations.Mark("Click one station, then the other: the lower becomes the bottom station. Shift-click between them for a bend the track curves round. Right click takes a point back."),
            Check = (em, points, stops) =>
            {
                s_LineBridges = null;
                FunicularType type = Funiculars.Type(typeId);
                if (type == null) return (Translations.Mark("This kind of funicular is not in the loaded content."), null);
                if (FunicularPoints(points, stops, out float3 from, out float3 to, out List<float3> bends) is string wrong) return (wrong, null);
                string reason = FunicularLines.Check(em, type, from, to, bends, FunicularDepth(type, points.Count), WishFor(Core.Underground.TunnelUse.Funicular), Editor, out FunicularProfile p, out float3 _, out float3 _, out FunicularTrack track, out Core.Underground.LineTunnelPlan tunnels, out Core.Roads.Bridges.LineBridgePlan bridges);
                s_LineBridges = bridges;
                if (reason != null) return (reason, null);
                // TRANSLATORS: A text in the path tools hud. {0} is a length; {1} is a height; {2} is a number; {3} is the capacity per hour; {4} is an amount of money
                string quote = Translations.T("{0} of track climbing {1}, {2} % on average, {3} riders an hour, {4}.",
                    DisplayUnits.Length(p.LengthM), DisplayUnits.Height(p.RiseM), DisplayUnits.Number(p.AverageGradientPct, "0.#"),
                    Funiculars.CapacityPerHour(type, p.LengthM), Money(Funiculars.BuildCostCents(type, p)));
                // TRANSLATORS: a funicular's track curving round bends; {0} the number of bends, {1} a radius such as "30 m".
                if (bends.Count > 0) quote += " " + Translations.N(bends.Count, "Round {0} bend of {1} radius.", "Round {0} bends of {1} radius.", bends.Count, DisplayUnits.Length(type.MinRadiusM));
                return (null, quote + TunnelQuote(tunnels, p.TunnelCents) + BridgeQuote(bridges));
            },
            Make = (points, stops) => FunicularPoints(points, stops, out float3 from, out float3 to, out List<float3> bends) == null
                ? new PlaceFunicularCommand(typeId, from, to, bends, FunicularDepth(Funiculars.Type(typeId), points.Count), Editor, WishFor(Core.Underground.TunnelUse.Funicular))
                : null,
            Result = c => c is PlaceFunicularCommand place && (place.Placed != Entity.Null || place.Reason != null)
                ? place.Reason != null ? Translations.T(place.Reason) : Translations.T("The funicular is open.") + Cost(place.CostCents)
                : null,
        };

        /// <summary>
        /// A funicular's stations and bends from the tool's points (#1144): the first and last are its stations,
        /// those between bends. While the last is still a bend under the cursor, it stands in for the far station.
        /// Why not, untranslated, when a point between is a station.
        /// </summary>
        static string FunicularPoints(IReadOnlyList<float3> points, IReadOnlyList<bool> stops, out float3 from, out float3 to, out List<float3> bends)
        {
            from = points[0];
            to = points[points.Count - 1];
            bends = new List<float3>();
            for (int i = 1; i + 1 < points.Count; i++)
            {
                // TRANSLATORS: why a funicular cannot be built: a station was clicked between its two ends; shown by the cursor in the funicular tool.
                if (stops != null && i < stops.Count && stops[i]) return Translations.Mark("A funicular has two stations, one at each end: Shift-click for a bend.");
                bends.Add(points[i]);
            }

            return null;
        }

        static PathToolSpec Monorail(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            Bends = true,
            HalfWidth = 1.5f,
            Value = LineValue,
            Instructions = Translations.Mark("Click the stations in order; Shift-click for a bend that is not a station. Start on another monorail's station or beam to branch from it. Enter builds the line; right click takes a point back."),
            Check = (em, points, stops) =>
            {
                MonorailType type = MonorailCatalog.Type(typeId);
                if (type == null) return (Translations.Mark("This kind of monorail is not in the loaded content."), null);
                string reason = MonorailEditor.Check(em, type, points, stops, MonorailDepths(points, stops), Editor, out MonorailLayout layout, MonorailStationDepths(type, points, stops),
                    WishFor(Core.Underground.TunnelUse.Monorail), LineBridgeAsk(type));
                s_LineBridges = layout?.Bridges;
                if (reason != null) return (reason, null);
                int trains = MonorailEditor.TrainsFor(em, type, layout, 0);
                // #1400: a station on a tighter curve than its platforms should have (A16) is built, with the warning.
                string warned = (layout.Warnings.Count > 0 ? " " + Translations.T(layout.Warnings[0]) : "")
                    + TunnelQuote(layout.Tunnels, layout.Tunnels == null ? 0 : layout.Tunnels.CostCents + layout.CuttingCents) // #1679
                    + BridgeQuote(layout.Bridges);
                if (layout.Shared > 0 && layout.EndShared > 0)
                {
                    // A line linking two others at its ends (#1145).
                    layout.CountSwitches(type, out int linking, out int _);
                    // TRANSLATORS: a monorail line starting on one line and ending on another; {0} and {1} the other lines' numbers, {2} a length such as "1.2 km", {3} to {5} counts, {6} a price.
                    return (null, Translations.T("Joins monorails {0} and {1}: {2} of its own beam, {3} switches, {4} stations, {5} trains, {6}.", layout.Host, layout.EndHost,
                        DisplayUnits.Length(layout.OwnBeamMetres), linking, layout.Stations, trains, Money(layout.BuildCents(type, trains))) + warned);
                }

                if (layout.Shared > 0)
                {
                    // A branch (#1145): what it shares, and its switches.
                    layout.CountSwitches(type, out int switches, out int _);
                    // TRANSLATORS: a monorail line starting on another; {0} the other line's number, {1} a length such as "1.2 km", {2} to {4} counts, {5} a price.
                    return (null, Translations.T("Branches from monorail {0}: {1} of its own beam, {2} switches, {3} stations, {4} trains, {5}.", layout.Host,
                        DisplayUnits.Length(layout.OwnBeamMetres), switches, layout.Stations, trains, Money(layout.BuildCents(type, trains))) + warned);
                }

                // TRANSLATORS: A text in the path tools hud. {0} is a length; {1} is the stations; {2} is the trains; {3} is an amount of money
                return (null, Translations.T("{0} of beam, {1} stations, {2} trains, {3}.", DisplayUnits.Length(layout.BeamMetres), layout.Stations, trains,
                    Money(layout.BuildCents(type, trains))) + warned);
            },
            // The switches, crossovers and loops already built: where a branch may and may not start.
            Overlay = (em, _) => MonorailSwitchMarks(em),
            Make = (points, stops) => MonorailCatalog.Type(typeId) is MonorailType type
                ? new AddMonorailLineCommand(typeId, points, stops, MonorailDepths(points, stops), 0, Editor, MonorailStationDepths(type, points, stops), WishFor(Core.Underground.TunnelUse.Monorail), LineBridgeAsk(type))
                : null,
            // More than the city has: asked of the state's national transport programme (#887).
            Ask = (em, points, stops) =>
            {
                MonorailType type = MonorailCatalog.Type(typeId);
                if (type == null || !AsksTheState || LineBridgeAsk(type).Chosen) return null; // the state builds the bridges the game picks (#1765)
                // Its tunnels go with the request (#1763).
                IReadOnlyList<float> depths = MonorailDepths(points, stops), below = MonorailStationDepths(type, points, stops);
                Core.Underground.LineTunnelWish wish = WishFor(Core.Underground.TunnelUse.Monorail);
                MonorailLayout layout = MonorailEditor.Plan(em, type, points, stops, depths, below, wish);
                if (!layout.Ok) return null;
                long cents = layout.BuildCents(type, MonorailEditor.TrainsFor(em, type, layout, 0));
                if (CityAffords(cents)) return null;
                float3[] at = points.ToArray();
                bool[] stations = stops?.ToArray();
                return share => new LobbyForMonorailCommand(typeId, at, stations, cents, share, depths, below, wish);
            },
            Result = c => c is AddMonorailLineCommand add && (add.Line != Entity.Null || add.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the number
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Monorail {0} is open.", add.Number) + Cost(add.CostCents)
                : null,
        };

        /// <summary>
        /// A monorail depot (#1145): click the line's beam where its switch goes, then where
        /// its yard goes; the access beam bends off and ramps down to the yard on the ground.
        /// </summary>
        static PathToolSpec MonorailDepotTool() => new PathToolSpec
        {
            Id = "transport.monorail.depot",
            MaxPoints = 2,
            HalfWidth = 2f,
            Instructions = Translations.Mark("Click a monorail's beam where the depot's switch goes, then where its yard goes. Every new line needs a depot for its trains."),
            Check = (em, points, _) =>
            {
                string reason = MonorailDepotEditor.Check(em, null, points[0], points[1], Editor, out MonorailDepotLayout layout, out int line);
                if (reason != null) return (reason, null);
                // The wood on its yard (#1823): a click on what is refused offers to ask the state for the permit.
                WoodOnClick wood = Editor ? default : WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfYard(layout));
                if (wood.Locked != null) return (wood.Locked, null);
                MonorailType type = MonorailCatalog.Type(em.GetComponentData<MonorailLine>(MonorailEditor.FindLine(em, line)).TypeId);
                // TRANSLATORS: the monorail depot tool's preview; {0} the line's number, {1} a count of trains, {2} a length such as "150 m", {3} a price.
                return (null, Translations.T("Depot for monorail {0}: {1} trains, a {2} ramp, {3}.", line, layout.Bays, DisplayUnits.Length(layout.RampMetres), Money(layout.BuildCents(type) + wood.FeeCents)) + (string.IsNullOrEmpty(wood.Note) ? string.Empty : " " + wood.Note));
            },
            Overlay = (em, _) => MonorailSwitchMarks(em),
            Make = (points, _) => new AddMonorailDepotCommand(null, points[0], points[1]),
            Result = c => c is AddMonorailDepotCommand add && (add.Number > 0 || add.Reason != null)
                // TRANSLATORS: A message after the monorail depot tool builds one (#1145). {0} is the depot's number
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Monorail depot {0} is built.", add.Number) + Cost(add.CostCents)
                : null,
        };

        static PathToolSpec Lift(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            MaxPoints = 2,
            HalfWidth = 1.5f,
            Instructions = Translations.Mark("Click the two streets it links, one below and one above: the shaft rises from the lower, the footbridge lands on the upper."),
            Check = (em, points, _) =>
            {
                StreetLiftType type = StreetLifts.Type(typeId);
                if (type == null) return (Translations.Mark("This kind of street lift is not in the loaded content."), null);
                string reason = StreetLiftEditor.Check(em, type, points[0], points[1]);
                if (reason != null) return (reason, null);
                (float3 bottom, float3 top) = StreetLiftEditor.Ends(points[0], points[1]);
                // TRANSLATORS: A text in the path tools hud. {0} is a height; {1} is a length; {2} is an amount of money
                return (null, Translations.T("{0} up, {1} of footbridge, {2}.", DisplayUnits.Height(top.y - bottom.y), DisplayUnits.Length(math.distance(bottom.xz, top.xz)),
                    Money(StreetLiftEditor.CostCents(type, points[0], points[1]))));
            },
            Make = (points, _) => new PlaceStreetLiftCommand(typeId, points[0], points[1]),
            Result = c => c is PlaceStreetLiftCommand lift && (lift.Placed != Entity.Null || lift.Reason != null)
                ? lift.Reason != null ? Translations.T(lift.Reason) : Translations.T("The street lift is built.") + Cost(lift.CostCents)
                : null,
        };

        /// <summary>The runway's middle, heading (degrees clockwise from north) and length from its two ends.</summary>
        static (float2 centre, float heading, float length) Runway(IReadOnlyList<float3> points)
        {
            float2 a = points[0].xz, b = points[1].xz;
            float2 d = b - a;
            float heading = math.degrees(math.atan2(d.x, d.y));
            if (heading < 0f) heading += 360f;
            return ((a + b) * 0.5f, heading, math.length(d));
        }

        static PathToolSpec Airport(string typeId) => new PathToolSpec
        {
            Id = "transport." + typeId,
            MaxPoints = 2,
            HalfWidth = 22f,
            Instructions = Translations.Mark("Click the two ends of the runway: its length and heading follow and the ground is levelled under it. The submenu says which side of it the terminal goes."),
            Check = (em, points, _) =>
            {
                AirportType type = Airports.Type(typeId);
                if (type == null) return (Translations.Mark("This kind of airport is not in the loaded content."), null);
                (float2 centre, float heading, float length) = Runway(points);
                string reason = AirportEditor.Check(em, type, centre, heading, length, s_AirportSide, Editor, out AirportLayout layout);
                if (reason != null) return (reason, null);
                // TRANSLATORS: A text in the path tools hud. {0} is a name (of the runway); {1} is a height; {2} is the stands; {3} is an amount of money
                return (null, Translations.T("Runway {0}, {1}, {2} stands, {3}.", layout.Runway.Name, DisplayUnits.Height(layout.Runway.LengthM), type.Stands,
                    Money(Airports.BuildCostCents(type, (int)layout.Runway.LengthM))));
            },
            Make = (points, _) =>
            {
                (float2 centre, float heading, float length) = Runway(points);
                return new PlaceAirportCommand(typeId, centre, heading, length, s_AirportSide);
            },
            // More than the city has: asked of the state's national transport programme (#887).
            Ask = (em, points, _) =>
            {
                AirportType type = Airports.Type(typeId);
                if (type == null || !AsksTheState) return null;
                (float2 centre, float heading, float length) = Runway(points);
                int side = s_AirportSide;
                long cents = AirportEditor.CostCents(em, type, centre, heading, length, side);
                if (cents <= 0 || CityAffords(cents)) return null;
                return share => new LobbyForAirportCommand(typeId, centre, heading, length, side, cents, share);
            },
            Result = c => c is PlaceAirportCommand place && (place.Placed != 0 || place.Reason != null)
                ? place.Reason != null ? Translations.T(place.Reason) : Translations.T("The airport is built.") + Cost(place.CostCents)
                : null,
        };

        // ---------- Pipelines and water ----------

        static PathToolSpec Pipeline(string typeId) => new PathToolSpec
        {
            Id = "economy." + typeId,
            MaxPoints = 2,
            HalfWidth = 1f,
            // TRANSLATORS: A name or label in the path tools hud. {0} is a value
            Instructions = Translations.Mark("Click the two ends of the pipeline: an end within {0} of another pipeline's joins it, and one at the map's edge connects to the outside. The oil companies build and pay for it."),
            InstructionValues = () => new object[] { DisplayUnits.Length(25) },
            Check = (em, points, _) =>
            {
                PipelineType type = OilPipelines.Type(typeId);
                if (type == null) return (Translations.Mark("There is no such kind of pipeline."), null);
                if (MapSession.HasMap && (!OnMap(points[0].xz) || !OnMap(points[1].xz)))
                {
                    return (Translations.Mark("That is off the map."), null);
                }

                float length = math.distance(points[0].xz, points[1].xz);
                // TRANSLATORS: A text in the path tools hud. {0} is a length
                if (length < OilPipelines.MinLengthM) return (Translations.T("A pipeline needs its ends at least {0} apart.", DisplayUnits.Length(OilPipelines.MinLengthM)), null);
                // TRANSLATORS: A text in the path tools hud. {0} is the label; {1} is a length; {2} is a mass
                return (null, Translations.T("{0}: {1}, up to {2} a day.", type.Label, DisplayUnits.Length(length), DisplayUnits.Mass(type.CapacityKgPerDay / 1000.0, "#,0")));
            },
            Make = (points, _) => new BuildOilPipelineCommand(typeId, points[0].xz, points[1].xz),
            Result = c => c is BuildOilPipelineCommand build && (build.Built != null || build.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the built
                ? build.Reason != null ? Translations.T(build.Reason) : Translations.T("Pipeline {0} is laid.", build.Built.Id)
                : null,
        };

        /// <summary>An outlet at a dam when the first point is at one, else an intake on a river at it.</summary>
        static (IrrigationSource source, int dam, float2[] canal) Scheme(IReadOnlyList<float3> points)
        {
            Dam dam = ReservoirWaterSession.DamAt(points[0].xz, 150f);
            if (dam != null)
            {
                return (IrrigationSource.Reservoir, dam.Id, points.Skip(1).Select(p => p.xz).ToArray());
            }

            return (IrrigationSource.River, 0, Line(points));
        }

        static PathToolSpec Irrigation() => new PathToolSpec
        {
            Id = "water.irrigation",
            HalfWidth = 1.5f,
            // TRANSLATORS: A name or label in the path tools hud. {0} is a value
            Instructions = Translations.Mark("Click the start, at a dam or on a river, then the canal's course; Enter builds it. Farm fields within {0} of it are watered."),
            InstructionValues = () => new object[] { DisplayUnits.Length(300) },
            Check = (em, points, _) =>
            {
                (IrrigationSource source, int dam, float2[] canal) = Scheme(points);
                IrrigationScheme planned = IrrigationSession.Plan(source, dam, canal, 0f, out string reason);
                if (reason != null) return (reason, null);
                // TRANSLATORS: A text in the path tools hud. {0} is a length; {1} is an amount of money
                return (null, Translations.T("{0} of canal, {1}.", DisplayUnits.Length(planned.LengthM), Money(planned.CostCents)));
            },
            Make = (points, _) =>
            {
                (IrrigationSource source, int dam, float2[] canal) = Scheme(points);
                return new BuildIrrigationCommand(source, dam, canal);
            },
            Result = c => c is BuildIrrigationCommand build && (build.Built != 0 || build.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the built
                ? build.Reason != null ? Translations.T(build.Reason) : Translations.T("Irrigation scheme {0} is built.", build.Built) + Cost(build.CostCents)
                : null,
        };

        static (BuildWallCommand command, WallPlan plan) WallOf(WallKind kind, float2[] line, bool plan)
        {
            switch (kind)
            {
                case WallKind.Retaining:
                    return (new BuildWallCommand(WallKind.Retaining, line, float.NaN, float.NaN, null, s_RetainLeft),
                        plan ? WaterworksSession.PlanWall(WallKind.Retaining, null, line, float.NaN, float.NaN, s_RetainLeft, float.NaN, Editor) : null);
                case WallKind.Quay:
                    return (new BuildWallCommand(WallKind.Quay, line, float.NaN, s_QuayDepthM),
                        plan ? WaterworksSession.PlanWall(WallKind.Quay, null, line, float.NaN, s_QuayDepthM, true, float.NaN, Editor) : null);
                default:
                    float crest = WaterworksSession.CrestFor(line, HeightFor(kind));
                    return (new BuildWallCommand(kind, line, crest), plan ? WaterworksSession.PlanWall(kind, null, line, crest, float.NaN, true, float.NaN, Editor) : null);
            }
        }

        static PathToolSpec Wall(WallKind kind) => new PathToolSpec
        {
            Id = "waterworks.wall." + kind.ToString().ToLowerInvariant(),
            HalfWidth = kind == WallKind.Levee ? 4f : 1f,
            Instructions = Translations.Mark("Click the wall's line, point by point; Enter builds it. Right click takes a point back."),
            Check = (em, points, _) =>
            {
                InTheWay(em, null);
                WallPlan plan = WallOf(kind, Line(points), true).plan;
                if (plan == null) return (Translations.Mark("No map is open."), null);
                if (plan.Reason != null) return (plan.Reason, null);
                if (InTheWay(em, StandingOnGround.Wall(em, MapSession.Current, plan), WaterworksSession.StateOwned(kind)) is string stands) return (stands, null);   // #1808
                // TRANSLATORS: A text in the path tools hud. {0} is a length; {1} is a height; {2} is an amount of money
                return (null, Translations.T("{0} long, up to {1} high, {2}.", DisplayUnits.Length(plan.LengthM), DisplayUnits.Height(plan.MaxHeightM), Money(plan.CostCents + s_RelayCents)) + RelayNote());
            },
            Overlay = (em, points) => InTheWayOutlines(),
            Make = (points, _) => WallOf(kind, Line(points), false).command,
            Result = c => c is BuildWallCommand build && (build.Built != 0 || build.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the built
                ? build.Reason != null ? Translations.T(build.Reason) : Translations.T("Wall {0} is built.", build.Built) + Cost(build.CostCents)
                : null,
        };

        static (float[] widths, float[] depths, CanalBank bank) CanalShape(CanalUse use) =>
            (new[] { s_CanalWidthM }, new[] { s_CanalDepthM }, s_CanalWalled ? CanalBank.Walled : CanalBank.Earth);

        static PathToolSpec Canal(CanalUse use) => new PathToolSpec
        {
            Id = "waterworks.canal." + use.ToString().ToLowerInvariant(),
            HalfWidth = 3f,
            Instructions = Translations.Mark("Click the canal's course from the water it fills from; Enter digs it. Locks or weirs go where the ground needs them."),
            Check = (em, points, _) =>
            {
                InTheWay(em, null);
                (float[] widths, float[] depths, CanalBank bank) = CanalShape(use);
                CanalPlan plan = WaterworksSession.PlanCanal(Line(points), widths, depths, bank, use, Editor);
                ShowCanalLocks(plan);   // each lock and its lift (#842)
                if (plan == null) return (Translations.Mark("No map is open."), null);
                if (plan.Reason != null) return (plan.Reason, null);
                if (InTheWay(em, StandingOnGround.Canal(em, MapSession.Current, plan), WaterworksSession.StateOwned(null)) is string stands) return (stands, null);   // #1808
                // TRANSLATORS: A text in the path tools hud. {0} is a length; {1} is the count; {2} is an amount of money
                return (null, Translations.T("{0} long, {1} locks or weirs, {2}.", DisplayUnits.Length(plan.LengthM), plan.Locks.Count, Money(plan.CostCents + s_RelayCents)) + RelayNote() + CanalLifts(plan));
            },
            Overlay = (em, points) => s_InTheWay.Count > 0 ? InTheWayOutlines() : CanalLockOutlines(),
            Make = (points, _) =>
            {
                (float[] widths, float[] depths, CanalBank bank) = CanalShape(use);
                return new DigCanalCommand(Line(points), widths, depths, bank, use);
            },
            Result = c => c is DigCanalCommand dig && (dig.Built != 0 || dig.Reason != null)
                // TRANSLATORS: A text in the path tools hud. {0} is the built
                ? dig.Reason != null ? Translations.T(dig.Reason) : Translations.T("Canal {0} is dug.", dig.Built) + Cost(dig.CostCents)
                : null,
        };

        static bool OnMap(float2 p)
        {
            float2 min = MapSession.Current.Definition.Min, max = MapSession.Current.Definition.Max;
            return p.x >= min.x && p.y >= min.y && p.x <= max.x && p.y <= max.y;
        }

        static string Cost(long cents) => cents > 0 ? " " + Money(cents) : string.Empty;
    }
}
