using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Puts zoning on the toolbar: one pictogram per zone type of the ruleset
    /// in force, then remove zoning, start a building and demolish, plus the
    /// zoning map mode. Registers itself without editing the HUD, and again
    /// whenever the HUD or the ruleset changes.
    /// </summary>
    public sealed class ZoningHud : MonoBehaviour
    {
        public const string Group = "Zoning";
        public const int Order = 25;

        ZoningTool m_Tool;
        object m_RegisteredZones;
        string m_LastZone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<ZoningHud>() != null)
            {
                return;
            }

            new GameObject("Zoning UI").AddComponent<ZoningHud>();
        }

        void Update()
        {
            if (m_Tool == null)
            {
                m_Tool = FindAnyObjectByType<ZoningTool>();
                if (m_Tool == null) return;
            }

            // The HUD clears its entries when a city closes and lists zoning as "coming" until we are here.
            HudOverlay overlay = HudRegistry.Overlays.FirstOrDefault(o => o.Id == "zoning");
            bool missing = !HudRegistry.Tools.Any(t => t.Group == Group) || overlay == null || !overlay.Available;
            if (missing || !ReferenceEquals(m_RegisteredZones, ZoneCatalog.Zones))
            {
                Register();
            }
            else if (ModelsMoved())
            {
                RegisterModels(m_Tool);
            }

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (KeyInput.Pressed(KeyIds.ToolZoning, keyboard))
            {
                // Ctrl+Z is undo (the land-use plan tool), not zoning.
                string zone = m_LastZone ?? ZoneCatalog.Zones.FirstOrDefault(z => z.AllowsBuildings)?.Id;
                if (zone != null) m_Tool.Toggle(ZoningTool.Mode.Paint, zone);
            }

            if (m_Tool.CurrentMode == ZoningTool.Mode.Paint) m_LastZone = m_Tool.ZoneId;
        }

        /// <summary>A button for each zone buildings grow in; <paramref name="lastZone"/> wears the Z key.</summary>
        public static void RegisterZones(ZoningTool tool, string lastZone)
        {
            foreach (ZoneRules zone in ZoneCatalog.Zones)
            {
                if (!zone.AllowsBuildings) continue;
                string id = zone.Id;
                HudRegistry.Register(new HudTool
                {
                    Id = "zoning.zone." + id, Group = Group, Order = Order, Name = zone.Name, Icon = IconFor(zone),
                    Feature = Core.Rules.Features.ZonePrefix + id,
                    Key = id == lastZone ? "Z" : null,
                    IsActive = () => tool != null && tool.IsOn(ZoningTool.Mode.Paint, id),
                    Toggle = () => tool.Toggle(ZoningTool.Mode.Paint, id),
                    Hint = () => tool.Hint(),
                });
            }
        }

        void Register()
        {
            ZoningTool tool = m_Tool;
            m_RegisteredZones = ZoneCatalog.Zones;
            foreach (HudTool old in HudRegistry.Tools.Where(t => t.Group == Group).ToList())
            {
                HudRegistry.Unregister(old.Id);
            }

            RegisterZones(tool, m_LastZone);

            void Action(string id, [Localised] string name, IconKind icon, ZoningTool.Mode mode) => HudRegistry.Register(new HudTool
            {
                Id = id, Group = Group, Order = Order, Name = name, Icon = icon,
                IsActive = () => tool != null && tool.CurrentMode == mode,
                Toggle = () => tool.Toggle(mode),
                Hint = () => tool.Hint(),
            });
            // TRANSLATORS: A text in the zoning hud, beside the bulldoze icon. Short text: keep the translation short too
            Action("zoning.erase", "Remove zoning", IconKind.Bulldoze, ZoningTool.Mode.Erase);
            Action("zoning.build", "Start a building", IconKind.Construction, ZoningTool.Mode.Place);
            Action("zoning.demolish", "Demolish a building", IconKind.Demolish, ZoningTool.Mode.Demolish);

            RegisterModels(tool);
            RegisterShapes(tool);

            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the zoning hud, beside the zoning icon. Short text: keep the translation short too
                Id = "zoning", Name = "Zoning", Icon = IconKind.Zoning,
                IsShown = () => tool != null && tool.ZoningShown,
                Show = shown => tool.ShowZoning(shown),
            });

            RegisterZoneLegend(tool);
            RegisterDemand(tool);
        }

        /// <summary>The ids of the tiles that pick a building to put on a plot (issue #707): this and the asset's full id.</summary>
        public const string ModelPrefix = "zoning.build.model.";

        // The buildings listed, and the catalog, day and rules they were listed for.
        readonly List<string> m_Models = new List<string>();
        int m_ModelsFor = -1, m_ModelRules = -1;
        long m_ModelDay = long.MinValue;

        /// <summary>True when the packages, the day or the date rules changed since the buildings were listed.</summary>
        bool ModelsMoved()
        {
            long? now = AssetCalendar.Now();
            long day = now.HasValue ? Core.Calendar.GameCalendar.DayNumber(now.Value) : long.MinValue;
            if (m_ModelsFor == AssetCatalog.Generation && m_ModelRules == AssetAvailability.Version && m_ModelDay == day) return false;
            m_ModelsFor = AssetCatalog.Generation;
            m_ModelRules = AssetAvailability.Version;
            m_ModelDay = day;
            return !Buildings().Select(a => ModelPrefix + a.FullId).SequenceEqual(m_Models);
        }

        /// <summary>The package buildings that grow in a zone of the ruleset and that the calendar and the regions offer today.</summary>
        static List<CatalogAsset> Buildings() =>
            AssetCalendar.Offered(AssetCatalog.Current.Growables.Where(a => ZoneCatalog.Zones.Any(z => z.AllowsBuildings && a.Definition.Zones.Contains(z.Group))));

        /// <summary>
        /// Which building "Start a building" puts on the plot (issue #707): what the zone grows, or one model, a picture each.
        /// Shown while that tool is in hand.
        /// </summary>
        void RegisterModels(ZoningTool tool)
        {
            ModelsMoved();
            foreach (string old in m_Models) HudRegistry.UnregisterOption(old);
            m_Models.Clear();
            bool Placing() => tool != null && tool.CurrentMode == ZoningTool.Mode.Place;
            HudRegistry.Register(new HudMenuOption
            {
                // TRANSLATORS: The first choice of the building to start on a plot: none picked, one that fits the zone is
                Id = "zoning.build.any", Group = Group, Row = "assets", Order = 100, Name = "Any building the zone grows", LucideIcon = "dices",
                IsSelected = () => Placing() && tool.ModelId == null, Shown = Placing,
                Select = () => tool.PickModel(null),
            });
            int order = 101;
            foreach (CatalogAsset asset in Buildings())
            {
                string fullId = asset.FullId;
                m_Models.Add(ModelPrefix + fullId);
                HudRegistry.Register(new HudMenuOption
                {
                    Id = ModelPrefix + fullId, Group = Group, Row = "assets", Order = order++,
                    Name = asset.Definition.Name, LucideIcon = ModelIcon(asset.Definition),
                    Package = Core.Modding.ContentOrigin.PackageOfAsset(fullId),
                    IsSelected = () => Placing() && tool.ModelId == fullId, Shown = Placing,
                    Select = () => tool.PickModel(fullId),
                });
            }
        }

        static string ModelIcon(AssetDefinition d) =>
            !string.IsNullOrEmpty(d.Icon) && GlyphPictures.Has(d.Icon) ? d.Icon : PackBuildings.UseOf(d.Type) switch
            {
                BuildingUse.Housing => "house",
                BuildingUse.Shops => "store",
                BuildingUse.Industry => "factory",
                BuildingUse.Farming => "tractor",
                _ => "building-2",
            };

        static MapLegend s_Zones;

        /// <summary>
        /// The zoning map mode's key (M13 w8 U, #829): each zone of the ruleset in force in the colour the map paints
        /// it, above the demand. The lens box showed only the demand, so the map's colours had no key.
        /// </summary>
        static void RegisterZoneLegend(ZoningTool tool)
        {
            // Registered again (a new HUD or ruleset): the old key leaves the screen.
            s_Zones?.Root.RemoveFromHierarchy();
            // TRANSLATORS: A map lens title in the zoning hud, beside the zoning icon. Short text: keep the translation short too
            var legend = new MapLegend(IconKind.Zoning, "Zoning", () => tool?.ShowZoning(false), lens: "zoning");
            s_Zones = legend;
            MapModeLegend.Host(legend, "zoning.legend", () => tool != null && tool.ZoningShown, ZoneRows);
        }

        /// <summary>One row per zone of the ruleset in force, in its map colour.</summary>
        static IEnumerable<MapLegend.Entry> ZoneRows() =>
            ZoneCatalog.Zones.Select(z => MapModeLegend.Row(UiColours.FromRgb((int)z.Colour), Translations.T(z.Name)));

        /// <summary>The group of the shape choices (issue #687), one button whose submenu opens with a zoning tool.</summary>
        public const string ShapeGroup = "ZoningShape";

        void RegisterShapes(ZoningTool tool)
        {
            bool Zones() => tool != null && tool.CurrentMode is ZoningTool.Mode.Paint or ZoningTool.Mode.Erase;

            void Shape(string id, [Localised] string name, string icon, ZoneShape shape) => HudRegistry.Register(new HudTool
            {
                Id = id, Group = ShapeGroup, Order = Order + 1, Name = name, Icon = IconKind.DrawArea, LucideIcon = icon,
                IsActive = () => Zones() && tool.Shape == shape,
                Toggle = () =>
                {
                    if (Zones() && tool.Shape == shape)
                    {
                        tool.SetMode(ZoningTool.Mode.None);
                        return;
                    }

                    tool.SetShape(shape);
                    if (Zones()) return;
                    string zone = m_LastZone ?? ZoneCatalog.Zones.FirstOrDefault(z => z.AllowsBuildings)?.Id;
                    if (zone != null) tool.SetMode(ZoningTool.Mode.Paint, zone);
                },
                Hint = () => tool.Hint(),
            });
            Shape("zoning.shape.brush", "Zone with a brush", "paintbrush", ZoneShape.Brush);
            Shape("zoning.shape.rectangle", "Zone a dragged rectangle", "square-dashed", ZoneShape.Rectangle);
            Shape("zoning.shape.strip", "Zone along a road, to a chosen depth", "rows-3", ZoneShape.Strip);
            Shape("zoning.shape.fill", "Fill a block closed in by roads or water", "blocks", ZoneShape.Fill);
            HudRegistry.Register(new HudMenu { Group = ShapeGroup, Name = "Zoning shape: brush, rectangle, along a road or a whole block", Icon = IconKind.DrawArea });

            HudRegistry.Register(new HudMenuOption
            {
                Id = "zoning.shape.shallower", Group = ShapeGroup, Row = "depth", Order = 10, Name = "Shallower strip along a road ([)", Icon = IconKind.Minus,
                Select = () => tool.StepStripDepth(false),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "zoning.shape.depth", Group = ShapeGroup, Row = "depth", Order = 11, Name = "Depth of the strip along a road", LucideIcon = "ruler",
                Value = () => DisplayUnits.Length(tool.StripDepth),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "zoning.shape.deeper", Group = ShapeGroup, Row = "depth", Order = 12, Name = "Deeper strip along a road (])", Icon = IconKind.Plus,
                Select = () => tool.StepStripDepth(true),
            });
        }

        static MapLegend s_Demand;

        /// <summary>
        /// The demand indicator (issue #258): what developers are asked to
        /// build, by use, shown while a zoning tool is in hand or the zoning
        /// map is on (<see cref="DevelopmentSystem.LastDemand"/>, what is left
        /// of today's demand after the sites started today).
        /// </summary>
        static void RegisterDemand(ZoningTool tool)
        {
            // Registered again (a new HUD or ruleset): the old indicator leaves the screen.
            s_Demand?.Root.RemoveFromHierarchy();
            bool closed = false, wasWanted = false;
            // TRANSLATORS: A map lens title in the zoning hud, beside the construction icon. Short text: keep the translation short too
            var legend = new MapLegend(IconKind.Construction, "Demand", () => closed = true, lens: "demand");
            s_Demand = legend;

            void Refresh()
            {
                bool wanted = tool != null && (tool.CurrentMode != ZoningTool.Mode.None || tool.ZoningShown);
                if (wanted && !wasWanted) closed = false;
                wasWanted = wanted;
                legend.Root.SetShown(wanted && !closed);
                if (!wanted || closed) return;
                legend.SetEntries(DemandEntries(DevelopmentSystem.LastDemand));
                legend.SetHeadline(DemandReasonLine(DevelopmentSystem.LastDemand));
                legend.SetNote(DemandNote(DevelopmentSystem.LastDemand));
            }

            legend.AddBelow(DemandWhyRow());
            legend.Root.schedule.Execute(Refresh).Every(1000);
            Refresh();
            HudRegistry.Register(new HudPanel { Id = "zoning.demand", Root = legend.Root });
        }

        /// <summary>
        /// A why glyph per use (#664): homes, shops, offices and industry, each
        /// opening its demand in parts (what is asked for, taxes, what stands
        /// empty or is being built).
        /// </summary>
        static UnityEngine.UIElements.VisualElement DemandWhyRow()
        {
            var row = Ui.Box("os-row", "os-why-uses");
            IconKind[] icons = { IconKind.Home, IconKind.Shop, IconKind.Jobs, IconKind.Factory };
            for (int u = 0; u < icons.Length; u++)
            {
                int use = u;
                var item = Ui.Box("os-row", "os-why-use");
                item.Add(new Icon(icons[u]).Classes("os-icon-sm"));
                item.Add(WhyCard.Glyph(() => Core.Explain.WhyBuilders.Demand(DevelopmentSystem.LastDemand, use), HudSlot.Lens));
                row.Add(item);
            }

            return row;
        }

        // One series colour a use (homes, shops, offices, industry, farms), in the palette in force (#487).
        static readonly int[] s_DemandSeries = { 2, 0, 4, 1, 6 };

        static Color[] DemandColours()
        {
            var colours = new Color[DevelopmentDemand.UseCount];
            for (int u = 0; u < colours.Length; u++) colours[u] = UiColours.Series(s_DemandSeries[Mathf.Min(u, s_DemandSeries.Length - 1)]);
            return colours;
        }

        /// <summary>One row per use: its demand and what is still wanted.</summary>
        public static IEnumerable<MapLegend.Entry> DemandEntries(DevelopmentDemand demand)
        {
            if (demand == null || demand.Unconstrained) yield break;
            Color[] demandColours = DemandColours();
            for (int u = 0; u < DevelopmentDemand.UseCount; u++)
            {
                // Farms only show when a farm looked for land.
                if (u == DevelopmentDemand.Farming && demand.Wanted[u] == 0) continue;
                string level = DisplayUnits.Permille(demand.Permille[u]);
                string name = u switch
                {
                    // TRANSLATORS: A text in the zoning hud. {0} is the level; {1} is a number
                    DevelopmentDemand.Housing => Translations.T("Homes: {0} ({1} homes wanted)", level, DisplayUnits.Count(demand.Shortfall[u])),
                    // TRANSLATORS: A text in the zoning hud. {0} is the level; {1} is an area
                    DevelopmentDemand.Shops => Translations.T("Shops: {0} ({1} wanted)", level, DisplayUnits.Area(demand.Shortfall[u])),
                    // TRANSLATORS: A text in the zoning hud. {0} is the level; {1} is an area
                    DevelopmentDemand.Offices => Translations.T("Offices: {0} ({1} wanted)", level, DisplayUnits.Area(demand.Shortfall[u])),
                    // TRANSLATORS: A text in the zoning hud. {0} is the level; {1} is an area
                    DevelopmentDemand.Industry => Translations.T("Industry: {0} ({1} wanted)", level, DisplayUnits.Area(demand.Shortfall[u])),
                    // TRANSLATORS: A text in the zoning hud. {0} is the level; {1} is an area
                    _ => Translations.T("Farms: {0} ({1} wanted)", level, DisplayUnits.Area(demand.Shortfall[u])),
                };
                Color c = demandColours[u];
                // The swatch fades as the demand falls.
                c.a = 0.15f + 0.85f * demand.Permille[u] / 1000f;
                yield return new MapLegend.Entry { Colour = c, Name = name };
            }
        }

        /// <summary>The single biggest reason in one line (issue #678, <see cref="DevelopmentDemand.MainReason()"/>), or null when there is none to give.</summary>
        public static string DemandReasonLine(DevelopmentDemand demand) => (demand?.MainReason() ?? DemandReason.None) switch
        {
            DemandReason.NewcomersWantJobs => Translations.T("Nobody wants to move in: too few jobs here"),
            DemandReason.NewcomersWantQualityOfLife => Translations.T("Nobody wants to move in: life is better elsewhere"),
            DemandReason.HomelessHouseholds => Translations.T("Mostly homes: households have none"),
            DemandReason.HouseholdsMovingIn => Translations.T("Mostly homes: households want to move in"),
            DemandReason.EmptyHomesForMoves => Translations.T("Mostly homes: too few stand empty for people to move"),
            DemandReason.NoJobs => Translations.T("Mostly no jobs: residents are looking for work"),
            DemandReason.NoShops => Translations.T("Mostly no shops: firms found no space"),
            DemandReason.NoOffices => Translations.T("Mostly no offices: firms found no space"),
            DemandReason.NoIndustry => Translations.T("Mostly no industrial space: firms found none"),
            DemandReason.NoFarmBuildings => Translations.T("Mostly no farm space: farms found none"),
            DemandReason.EnoughBuilt => Translations.T("Little demand: what is wanted is empty or being built"),
            DemandReason.TaxesOnHouseholds => Translations.T("Held back by taxes: households pay more than is usual"),
            DemandReason.TaxesOnBusiness => Translations.T("Held back by taxes: firms pay more than is usual"),
            _ => null,
        };

        /// <summary>What the demand means, or why there is none to show.</summary>
        public static string DemandNote(DevelopmentDemand demand)
        {
            if (demand == null) return Translations.T("Developers look at the city once a day.");
            if (demand.Unconstrained) return Translations.T("Nobody lives here yet: developers build whatever the zones allow.");
            // TRANSLATORS: A text in the zoning hud. {0} is a number
            return Translations.T("How much of what is wanted nothing yet supplies. Homes: {0} households would move in this month, plus the homeless and a few empty homes for moves, less the homes empty or being built. Businesses: the floor space firms looked for and did not find, and room to employ job seekers, less the premises empty or being built.",
                DisplayUnits.Count(demand.WouldBeArrivals));
        }

        /// <summary>The pictogram the ruleset names for a zone, or one that fits its main use.</summary>
        public static IconKind IconFor(ZoneRules zone)
        {
            if (!string.IsNullOrEmpty(zone.Icon))
            {
                foreach (KeyValuePair<IconKind, string> pair in Icon.Glyphs)
                {
                    if (pair.Value == zone.Icon) return pair.Key;
                }
            }

            return zone.MainUse switch
            {
                BuildingUse.Housing => IconKind.Home,
                BuildingUse.Shops => IconKind.Shop,
                BuildingUse.Offices => IconKind.Building,
                BuildingUse.Industry => IconKind.Factory,
                BuildingUse.Farming => IconKind.Farm,
                _ => IconKind.Zoning,
            };
        }
    }

    /// <summary>Console commands for zoning and buildings.</summary>
    public static class ZoningConsole
    {
        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "zones", Help = "Lists the zone types of the ruleset in force and their rules.",
                Run = _ =>
                {
                    if (ZoneCatalog.Zones.Count == 0) return Translations.T("No ruleset is in force.");
                    return string.Join("\n", ZoneCatalog.Zones.Select(z => z.AllowsBuildings
                        ? $"{z.Id}: {Translations.T(z.Name)}, {DisplayUnits.Length(z.MaxHeight)}, FAR {z.MaxFloorAreaRatio.ToString("0.##", CultureInfo.InvariantCulture)}, " +
                          $"{(z.MaxSiteCoverage * 100f).ToString("0", CultureInfo.InvariantCulture)} %, " +
                          string.Join(" ", z.Uses.Select(u => $"{u.Use.ToString().ToLowerInvariant()} {u.MinMilli / 10}-{u.MaxMilli / 10} %"))
                        // TRANSLATORS: Console output in the zoning console. Short text: keep the translation short too
                        : $"{z.Id}: {Translations.T(z.Name)}, {Translations.T("no building")}"));
                },
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "zone", Usage = "<zone|none> <x> <z> [radius]",
                Help = "Paints a zone (or removes zoning) around a map point, where the land-use plan allows.",
                Run = args =>
                {
                    if (args.Length < 3 || !TryFloat(args[1], out float x) || !TryFloat(args[2], out float z))
                        return Translations.T("Usage: zone <zone|none> <x> <z> [radius]");
                    float radius = args.Length > 3 && TryFloat(args[3], out float r) ? r : 50f;
                    string id = args[0].ToLowerInvariant() == "none" ? null : args[0];
                    // TRANSLATORS: Console output in the zoning console. {0} is a value
                    if (id != null && ZoneCatalog.Find(id) == null) return Translations.T("Unknown zone '{0}'. Type zones for the list.", id);
                    CommandQueue.Enqueue(new PaintZoneCommand(new float2(x, z), radius, id));
                    // TRANSLATORS: Console output in the zoning console. Short text: keep the translation short too
                    return Translations.T("Zoning queued.");
                },
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "build", Usage = "<x> <z> [model]", Help = "Starts a building on the free plot at a map point: the package model named (its full id), or what the zone grows.",
                Run = args =>
                {
                    if (args.Length < 2 || !TryFloat(args[0], out float x) || !TryFloat(args[1], out float z))
                        return Translations.T("Usage: build <x> <z> [model]");
                    CatalogAsset model = args.Length > 2 ? AssetCatalog.Current.Find(args[2]) ?? AssetCatalog.Current.FindLoose(args[2]) : null;
                    if (args.Length > 2 && (model == null || !AssetDefinition.IsGrowable(model.Definition.Type)))
                        // TRANSLATORS: Console output in the zoning console. {0} is what the player typed
                        return Translations.T("No building of that name grows here: '{0}'.", args[2]);
                    CommandQueue.Enqueue(new PlaceBuildingCommand(new float2(x, z), model?.FullId));
                    // TRANSLATORS: Console output in the zoning console. Short text: keep the translation short too
                    return Translations.T("Building queued.");
                },
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "growth", Usage = "[on|off]", Help = "Turns developers building on zoned plots on or off on this computer.",
                Run = args =>
                {
                    // A switch on this computer only: in a shared game the other players' cities would go on growing (#1016).
                    if (args.Length > 0 && OpenSquare.Commands.Multiplayer.MultiplayerRuntime.InSession)
                        return Translations.T("Growth can only be switched off in a game of your own, not in a shared one.");
                    if (args.Length > 0) DevelopmentSystem.Enabled = args[0].ToLowerInvariant() != "off";
                    return DevelopmentSystem.Enabled ? Translations.T("Developers are building.") : Translations.T("Developers are not building.");
                },
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "demand", Help = "Shows what developers are asked to build, by use.",
                Run = _ =>
                {
                    DevelopmentDemand demand = DevelopmentSystem.LastDemand;
                    string rows = string.Join("\n", ZoningHud.DemandEntries(demand).Select(e => e.Name));
                    string reason = ZoningHud.DemandReasonLine(demand);
                    if (reason != null) rows += "\n" + reason;
                    return rows.Length == 0 ? ZoningHud.DemandNote(demand) : rows;
                },
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "buildings", Help = "Counts buildings, building sites, homes, jobs and plots.",
                Run = _ =>
                {
                    World world = World.DefaultGameObjectInjectionWorld;
                    if (world == null || !world.IsCreated) return Translations.T("No city is open.");
                    EntityManager em = world.EntityManager;
                    using EntityQuery query = em.CreateEntityQuery(typeof(Building));
                    using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                    using NativeArray<Building> all = query.ToComponentDataArray<Building>(Allocator.Temp);
                    int sites = 0, homes = 0, jobs = 0, demolitions = 0;
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (em.HasComponent<UnderConstruction>(entities[i])) sites++;
                        else if (em.HasComponent<UnderDemolition>(entities[i])) demolitions++;
                        else { homes += all[i].Homes; jobs += all[i].Jobs; }
                    }

                    PlotLayout layout = MapSession.HasMap ? PlotService.Get(em, MapSession.Current) : null;
                    int plots = layout?.Plots.Count ?? 0;
                    // TRANSLATORS: Console output in the zoning console. {0} is the length; {1} is the sites; {2} is the homes; {3} is the jobs; {4} is the occupied count; {5} is the demolitions
                    return Translations.T("{0} buildings, {1} of them building sites and {5} coming down; {2} homes and {3} jobs finished; {4} free plots.",
                        all.Length, sites, homes, jobs, plots - PlotService.OccupiedCount, demolitions);
                },
            });
        }

        static bool TryFloat(string s, out float value) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
