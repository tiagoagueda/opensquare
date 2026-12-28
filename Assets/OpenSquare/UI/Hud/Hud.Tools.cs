using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The tools the HUD registers: roads and their presets, tracks, transport and the built-in toolbar groups. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        /// <summary>The tram corridor's surface last chosen in the Roads menu (#1134): tram tracks added as a supplement are laid in it.</summary>
        static Surface s_TramSurface = Surface.Setts;

        /// <summary>A road's or track's building price a kilometre on open ground (#600); earthworks, bridges and tunnels come on top.</summary>
        internal static HudPrice RoadPrice(CrossSection section) =>
            section == null ? HudPrice.None : HudPrice.PerKm(RoadCosts.Build(section, 1000.0).Total);

        /// <summary>
        /// Whether a row of the roads submenu applies to the road tool in hand (#875): the chosen road's rows
        /// for drawing, upgrading, the grid and a second deck; slopes, bridges, height and tunnels for drawing
        /// as the slope mode uses them (as the tool's hint names them); each tool's own row with it. With no
        /// tool, the presets only. A row it does not know is always shown.
        /// </summary>
        public static bool RoadRowShown(string row, RoadTool.Mode mode, RoadVerticalMode vertical, bool deckInHand)
        {
            bool drawing = mode is RoadTool.Mode.StraightRoad or RoadTool.Mode.CurvedRoad;
            bool section = drawing || mode is RoadTool.Mode.Upgrade or RoadTool.Mode.Grid || deckInHand;
            return row switch
            {
                "presets" => section || mode == RoadTool.Mode.None,
                "vertical" => drawing,
                "bridge" => drawing && vertical.Elevates(),
                "height" => drawing && vertical != RoadVerticalMode.FollowTerrain,
                "dig" or "bores" or "tunnel-services" or "tunnel-ramps" or "tunnel-form" or "tunnel-mooring" or "tunnel-fittings" or "tunnel-entrance" or "tunnel-mouth" => drawing && vertical.Tunnels(),
                "roundabout" => mode == RoadTool.Mode.Roundabout,
                "grid" => mode == RoadTool.Mode.Grid,
                "speedzone" => mode == RoadTool.Mode.SpeedZone,
                "works" => mode == RoadTool.Mode.Upgrade,
                "lorries" => mode == RoadTool.Mode.LorryRoutes,
                "low-traffic" => mode == RoadTool.Mode.LowTraffic,
                "underground" or "street" or "lamps" or "speed" or "parking" or "chargers" or "tram-gauge" or "tram-surface" => section,
                _ => true,
            };
        }

        /// <summary>The road the tool builds: a pictogram per road preset, the name in the tooltip (tram track of its own is in the Tracks menu).</summary>
        public static void RegisterRoadPresets(RoadTool road)
        {
            for (int i = 0; i < RoadPresets.Ids.Count; i++)
            {
                string presetId = RoadPresets.Ids[i];
                CrossSection preset = RoadPresets.Get(presetId);
                if (preset.Network != TrackNetwork.Road)
                {
                    continue;
                }

                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.preset." + presetId, Group = "Roads", Row = "presets", Order = 100 + i,
                    Name = preset.Name ?? presetId, LucideIcon = RoadPresetIcon(preset),
                    IsSelected = () => RoadTool.Section.Id == presetId,
                    Price = () => RoadPrice(preset),
                    // Trunk roads and motorways are the state's: greyed unless the player holds the state's office (god mode).
                    Permission = () => RoadCosts.PermissionFor(preset, null),
                    Feature = preset.Class == RoadClass.Motorway ? Core.Rules.Features.Motorway : null, // a challenge may lock them (#654)
                    AsksState = () => RoadTool.AsksTheState(preset), // greyed, and still drawn to ask for (#608)
                    Select = () =>
                    {
                        CrossSection chosen = RoadPresets.Get(presetId, GameSetup.Current.TrafficSides.Road);
                        if (chosen == null) return;
                        RoadTool.Section = RoadTool.WithStarterLines(chosen); // a town street's water and power (#638)
                        if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze) road.SetMode(RoadTool.Mode.StraightRoad);
                    },
                });
            }
        }

        void RegisterBuiltIns()
        {
            if (m_RoadTool != null)
            {
                RoadTool road = m_RoadTool;
                void Road(string id, [Localised] string name, IconKind icon, string key, RoadTool.Mode mode) => HudRegistry.Register(new HudTool
                {
                    Id = id, Group = "Roads", Order = 0, Name = name, Icon = icon, Key = key,
                    IsActive = () => road != null && road.CurrentMode == mode,
                    Toggle = () => road.SetMode(road.CurrentMode == mode ? RoadTool.Mode.None : mode),
                    Hint = () => road.Hint(),
                    Price = mode is RoadTool.Mode.StraightRoad or RoadTool.Mode.CurvedRoad
                        ? (System.Func<HudPrice>)(() => RoadPrice(RoadTool.Section)) : null,
                });
                // TRANSLATORS: A text in the hud, beside the road icon. Short text: keep the translation short too
                Road("road.straight", "Road", IconKind.Road, "1", RoadTool.Mode.StraightRoad);
                // TRANSLATORS: A text in the hud, beside the curved road icon. Short text: keep the translation short too
                Road("road.curved", "Curved road", IconKind.CurvedRoad, "2", RoadTool.Mode.CurvedRoad);
                // TRANSLATORS: A text in the hud, beside the bulldoze icon. Short text: keep the translation short too
                Road("road.bulldoze", "Bulldoze", IconKind.Bulldoze, "3", RoadTool.Mode.Bulldoze);
                Road("road.upgrade", "Upgrade a road to the chosen road", IconKind.RoadUpgrade, "U", RoadTool.Mode.Upgrade);
                Road("road.junction", "Junctions: lights, priority, crossings, tolls", IconKind.Junction, "J", RoadTool.Mode.Junction);
                Road("road.roundabout", "Roundabout", IconKind.Roundabout, "O", RoadTool.Mode.Roundabout);
                GridHud.Register(road); // a rectangle of streets (#686)
                AreaBulldozeHud.Register(FindAnyObjectByType<AreaBulldozeTool>()); // rectangle demolition with filters (#689)
                SurfacesHud.Register(FindAnyObjectByType<PathTool>(), FindAnyObjectByType<FreePathTool>()); // plazas, painted ground, strips, stamps, freehand paths (#701, #702)
                AreaReplaceHud.Register(FindAnyObjectByType<AreaReplaceTool>()); // one thing for another over a rectangle (#692)
                RoadPaintHud.Register(FindAnyObjectByType<PathTool>()); // road markings (#1406)
                FillAreaHud.Register(FindAnyObjectByType<FillAreaTool>()); // the fill cheat over a rectangle (#879)
                DrivingSideHud.Register(FindAnyObjectByType<DrivingSideTool>()); // the side of the road, painted: editor and god mode only (#1729)
                // TRANSLATORS: A text in the hud, beside the road icon. Short text: keep the translation short too
                HudRegistry.Register(new HudMenu { Group = "Roads", Name = "Roads", Icon = IconKind.Road });

                RegisterRoadPresets(road);

                StarterStreetsHud.Register(); // the switch for bare streets (#638)
                SpeedZoneHud.Register(road); // painting a speed limit over an area (#734)
                RoadWorksHud.Register(); // a lane open or the road closed for a rebuild's works (#730)
                LorryRoutesHud.Register(road); // lorry routes and bans, and their map (#736)
                LowTrafficHud.Register(road); // low-traffic neighbourhoods, and their map (#735)

                RegisterTracks(road);
                TrackRestrictionHud.Register(road); // the speed restriction brush on track (#1002)

                // Roundabout sizes, the real width beside the pictogram, in the player's units (#776).
                void RoundaboutOption(string id, [Localised] string name, string icon, RoundaboutSize size, int acrossM, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "roundabout", Order = order, Name = name, LucideIcon = icon,
                    Value = () => DisplayUnits.Height(acrossM),
                    IsSelected = () => RoadTool.RoundaboutSize == size,
                    Select = () =>
                    {
                        RoadTool.RoundaboutSize = size;
                        if (road.CurrentMode != RoadTool.Mode.Roundabout) road.SetMode(RoadTool.Mode.Roundabout);
                    },
                });
                RoundaboutOption("road.roundabout.compact", "Compact roundabout, one lane", "circle-dot", RoundaboutSize.Compact, 26, 310);
                // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                RoundaboutOption("road.roundabout.single", "Single-lane roundabout", "circle", RoundaboutSize.SingleLane, 36, 311);
                // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                RoundaboutOption("road.roundabout.two-lane", "Two-lane roundabout", "target", RoundaboutSize.TwoLane, 50, 312);
                RoundaboutOption("road.roundabout.turbo", "Turbo roundabout, two lanes kept apart: pick your lane before entering",
                    "refresh-ccw", RoundaboutSize.Turbo, 46, 313);
                RoundaboutOption("road.roundabout.signalised", "Signalised roundabout, two lanes, traffic lights at every entry",
                    "ellipsis-vertical", RoundaboutSize.Signalised, 60, 314);

                RoundaboutDepthOption(road);

                // How new roads meet the ground: a choice, not a tool, so it is a submenu row. G cycles it while drawing.
                void Slope(string id, [Localised] string name, IconKind icon, RoadVerticalMode vertical, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "vertical", Order = order, Name = name, Icon = icon,
                    IsSelected = () => RoadTool.Vertical == vertical,
                    Select = () =>
                    {
                        RoadTool.SetVertical(vertical);
                        if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                        {
                            road.SetMode(RoadTool.Mode.StraightRoad);
                        }
                    },
                });
                Slope("road.slope.terrain", "Follow the terrain (G)", IconKind.RoadFollowTerrain, RoadVerticalMode.FollowTerrain, 200);
                Slope("road.slope.adapt", "Constant slope, adapt the terrain (G)", IconKind.RoadAdaptTerrain, RoadVerticalMode.ConstantSlopeGraded, 201);
                Slope("road.slope.elevated", "Constant slope, elevated where high (G)", IconKind.RoadElevated, RoadVerticalMode.ConstantSlopeElevated, 202);
                Slope("road.slope.tunnel", "Constant slope, elevated where high, tunnel where deep (G)", IconKind.RoadTunnel, RoadVerticalMode.ConstantSlopeTunnel, 203);

                // Cuttings and embankments on retaining walls instead of slopes (#571): a switch beside the slopes.
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.slope.walls", Group = "Roads", Row = "vertical", Order = 204, LucideIcon = "brick-wall",
                    Name = "Retaining walls instead of slopes: the road takes only its own width, at the walls' price",
                    IsSelected = () => RoadTool.Walls,
                    Select = () => RoadTool.Walls = !RoadTool.Walls,
                });

                // Bridges of elevated roads: a pictogram per type. B cycles it while drawing.
                void Bridge(string id, [Localised] string name, string icon, Core.Roads.Bridges.BridgeStyle style, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "bridge", Order = order, Name = name, LucideIcon = icon,
                    IsSelected = () => RoadTool.Bridge == style,
                    Select = () =>
                    {
                        RoadTool.Bridge = style;
                        if (!RoadTool.Vertical.Elevates()) RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeElevated);
                        if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                        {
                            road.SetMode(RoadTool.Mode.StraightRoad);
                        }
                    },
                });
                Bridge("road.bridge.auto", "Bridge type chosen by span (B)", GameIcons.BridgeAuto, Core.Roads.Bridges.BridgeStyle.Auto, 250);
                // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                Bridge("road.bridge.viaduct", "Viaduct (B)", GameIcons.BridgeViaduct, Core.Roads.Bridges.BridgeStyle.Viaduct, 251);
                Bridge("road.bridge.girder", "Girder bridge (B)", GameIcons.BridgeGirder, Core.Roads.Bridges.BridgeStyle.Girder, 252);
                Bridge("road.bridge.arch", "Arch bridge (B)", GameIcons.BridgeArch, Core.Roads.Bridges.BridgeStyle.Arch, 253);
                Bridge("road.bridge.cable", "Cable-stayed bridge (B)", GameIcons.BridgeCableStayed, Core.Roads.Bridges.BridgeStyle.CableStayed, 254);
                Bridge("road.bridge.suspension", "Suspension bridge (B)", GameIcons.BridgeSuspension, Core.Roads.Bridges.BridgeStyle.Suspension, 255);
                // Movable bridges, opening for boats (#39).
                Bridge("road.bridge.bascule", "Bascule bridge, opens for boats (B)", "chevrons-up", Core.Roads.Bridges.BridgeStyle.Bascule, 256);
                Bridge("road.bridge.swing", "Swing bridge, opens for boats (B)", "rotate-ccw", Core.Roads.Bridges.BridgeStyle.Swing, 257);
                Bridge("road.bridge.lift", "Vertical lift bridge, opens for boats (B)", "arrow-up-from-line", Core.Roads.Bridges.BridgeStyle.VerticalLift, 258);

                // Height of new road ends above the ground (constant slopes): [ and ] while drawing.
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.height.lower", Group = "Roads", Row = "height", Order = 260,
                    Name = "Lower new road ends ([)", LucideIcon = "arrow-down-to-line", Select = () => RoadTool.Elevation -= 1f,
                });
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.height.value", Group = "Roads", Row = "height", Order = 261,
                    Name = "Height of new road ends above the ground (below it, negative, in tunnel mode)", LucideIcon = GameIcons.RoadHeight, Value = () => DisplayUnits.Length(RoadTool.Elevation),
                });
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.height.raise", Group = "Roads", Row = "height", Order = 262,
                    Name = "Raise new road ends (])", LucideIcon = "arrow-up-from-line", Select = () => RoadTool.Elevation += 1f,
                });

                // The chosen road's speed limit, its class default and the heavy-vehicle limit.
                RoadSpeedOptions.Register();

                // The lane editor's button (#159): single lanes of the chosen road, with pictograms.
                LaneEditorHud.RegisterOptions(road);

                // How tunnels are dug: shown with the tunnel slope only. M cycles it while drawing.
                void DigOption(string id, [Localised] string name, string lucide, Core.Underground.DigMethod? dig, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Refusal = () => DigRefusal(dig), // #1763
                    Id = id, Group = "Roads", Row = "dig", Order = order, Name = name, LucideIcon = lucide,
                    IsSelected = () => RoadTool.Vertical == RoadVerticalMode.ConstantSlopeTunnel && RoadTool.Dig == dig,
                    Select = () =>
                    {
                        RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeTunnel);
                        RoadTool.Dig = dig;
                        if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                        {
                            road.SetMode(RoadTool.Mode.StraightRoad);
                        }
                    },
                });
                DigOption("road.dig.auto", "Tunnels: the method the ground suggests (M)", "gem", null, 300);
                DigOption("road.dig.cut", "Tunnels: cut and cover, cheap when shallow, closes the surface while it lasts (M)", "shovel", Core.Underground.DigMethod.CutAndCover, 301);
                DigOption("road.dig.tbm", "Tunnels: tunnel boring machine, dear to set up, fast in soft ground (M)", "cog", Core.Underground.DigMethod.TunnelBoring, 302);
                DigOption("road.dig.blast", "Tunnels: drill and blast, for rock (M)", "pickaxe", Core.Underground.DigMethod.DrillAndBlast, 303);
                DigOption("road.dig.immersed", "Tunnels: immersed tube, sunk into a trench in the river or sea bed (M)", "waves", Core.Underground.DigMethod.ImmersedTube, 304);
                DigOption("road.dig.floating", "Tunnels: floating tube, held in water too deep for the others, very dear; none has ever been built (M)", "ship", Core.Underground.DigMethod.Floating, 304);
                RegisterTunnelOptions(road);

                // How a tunnel's bores are laid out (#617): a row beside the dig method's. Shift+M cycles it while drawing.
                void BoreOption(string id, [Localised] string name, string lucide, string count, Core.Underground.TunnelLayout layout, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Shown = () => TunnelRowShown(road, "bores") && Simulation.Underground.UndergroundTunnels.CanHaveTwinBores(RoadTool.Section), // #1763
                    Id = id, Group = "Roads", Row = "bores", Order = order, Name = name, LucideIcon = lucide, Value = count == null ? null : () => count,
                    IsSelected = () => RoadTool.Vertical == RoadVerticalMode.ConstantSlopeTunnel && RoadTool.Layout == layout,
                    Select = () =>
                    {
                        RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeTunnel);
                        RoadTool.Layout = layout;
                        if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                        {
                            road.SetMode(RoadTool.Mode.StraightRoad);
                        }
                    },
                });
                BoreOption("road.bores.auto", "Tunnel bores: as the tunnel rules suggest (Shift+M)", "sparkles", null, Core.Underground.TunnelLayout.Auto, 305);
                BoreOption("road.bores.one", "Tunnel bores: one bore (Shift+M)", "circle", "1", Core.Underground.TunnelLayout.SingleBore, 306);
                BoreOption("road.bores.twin", "Tunnel bores: twin bores, one per direction (Shift+M)", "circle", "2", Core.Underground.TunnelLayout.TwinBore, 307);

                // What tunnels carry besides traffic: utility lines through the bore.
                void ServicesOption(string id, [Localised] string name, TunnelServices services, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "tunnel-services", Order = order, Name = name, LucideIcon = TunnelServicePresets.Icon(services),
                    IsSelected = () => RoadTool.Vertical == RoadVerticalMode.ConstantSlopeTunnel && RoadTool.Services == services,
                    Select = () =>
                    {
                        RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeTunnel);
                        RoadTool.Services = services;
                        if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                        {
                            road.SetMode(RoadTool.Mode.StraightRoad);
                        }
                    },
                });
                ServicesOption("road.tunnel.services.road", "Tunnels carry only the road's own lines", TunnelServices.AsTheRoad, 310);
                ServicesOption("road.tunnel.services.own", "Tunnels carry their own supply: low voltage and fibre", TunnelServices.Own, 311);
                ServicesOption("road.tunnel.services.utilities", "Tunnels carry utilities: medium and low voltage, fibre, water main", TunnelServices.Utilities, 312);
                ServicesOption("road.tunnel.services.energy", "Tunnels carry energy: 60 kV and medium voltage, fibre, gas, district heating", TunnelServices.Energy, 313);
                ServicesOption("road.tunnel.services.all", "Tunnels carry everything: 60 kV and medium voltage, fibre, water, gas, district heating", TunnelServices.All, 314);

                // Supplements of the chosen road: what goes under it, then what is on it. Each a toggle.
                void Supplement(RoadSupplement supplement, string row, int order) => HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.supplement." + supplement, Group = "Roads", Row = row, Order = order,
                    Name = RoadSupplements.Name(supplement), LucideIcon = RoadSupplements.Icon(supplement),
                    IsSelected = () => RoadSupplements.Has(RoadTool.Section, supplement),
                    Select = () =>
                    {
                        CrossSection next = RoadSupplements.Toggle(RoadTool.Section, supplement, s_TramSurface); // tram tracks in the last corridor surface chosen (#1134)
                        if (next.Validate().Count == 0) RoadTool.Section = next;
                        if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze or RoadTool.Mode.Junction) road.SetMode(RoadTool.Mode.StraightRoad);
                    },
                });
                for (int i = 0; i < RoadSupplements.Utilities.Length; i++)
                {
                    Supplement(RoadSupplements.Utilities[i], "underground", 300 + i);
                }

                for (int i = 0; i < RoadSupplements.Street.Length; i++)
                {
                    Supplement(RoadSupplements.Street[i], "street", 400 + i);
                }

                // Street lamps of the road in hand (#1146): automatic, the whole way or none; the preset's kind starts it.
                for (int i = 0; i < LampChoices.All.Length; i++)
                {
                    LampChoice lamps = LampChoices.All[i];
                    string badge = LampChoices.Badge(lamps);
                    HudRegistry.Register(new HudMenuOption
                    {
                        Id = "road.lamps." + lamps.ToString().ToLowerInvariant(), Group = "Roads", Row = "lamps", Order = 420 + i,
                        Name = LampChoices.Name(lamps), LucideIcon = LampChoices.Icon(lamps), Value = badge == null ? null : () => badge,
                        IsSelected = () => RoadTool.Section.Lamps == lamps,
                        Select = () =>
                        {
                            if (RoadSupplements.AppliesTo(RoadTool.Section, RoadSupplement.StreetLights)) RoadTool.Section = RoadTool.Section.WithLamps(lamps);
                            if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze or RoadTool.Mode.Junction) road.SetMode(RoadTool.Mode.StraightRoad);
                        },
                    });
                }

                // A city saved before automatic lamps has every road lit: one click gives each road its kind's lamps.
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.lamps.defaults", Group = "Roads", Row = "lamps", Order = 425,
                    Name = Translations.Mark("Street lamps: every road as its kind's default now (automatic between towns)"), LucideIcon = "sparkles",
                    IsSelected = () => false,
                    Select = () => SentCommands.Send(new ApplyLampDefaultsCommand()),
                });

                // Kerbside parking: layout of the bays, bays reserved for special uses, chargers.
                void Parking(string id, string row, int order, string name, string icon, System.Func<bool> selected, System.Func<CrossSection, CrossSection> apply, System.Func<string> value = null) =>
                    HudRegistry.Register(new HudMenuOption
                    {
                        Id = id, Group = "Roads", Row = row, Order = order, Name = name, LucideIcon = icon, IsSelected = selected, Value = value,
                        Select = () =>
                        {
                            CrossSection next = apply(RoadTool.Section);
                            if (next.Validate().Count == 0) RoadTool.Section = next;
                            if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze or RoadTool.Mode.Junction) road.SetMode(RoadTool.Mode.StraightRoad);
                        },
                    });
                bool HasParking() => RoadTool.Section.Has(LaneType.Parking);
                for (int i = 0; i < KerbParkingChoices.Layouts.Length; i++)
                {
                    ParkingLayout layout = KerbParkingChoices.Layouts[i];
                    Parking("road.parking." + layout, "parking", 500 + i, KerbParkingChoices.LayoutName(layout), KerbParkingChoices.LayoutIcon(layout),
                        () => HasParking() && RoadTool.Section.Kerb.Layout == layout, s => KerbParkingChoices.SetLayout(s, layout));
                }

                for (int i = 0; i < KerbParkingChoices.Uses.Length; i++)
                {
                    BayUse use = KerbParkingChoices.Uses[i];
                    Parking("road.bays." + use, "parking", 510 + i, KerbParkingChoices.UseName(use), KerbParkingChoices.UseIcon(use),
                        () => HasParking() && RoadTool.Section.Kerb.PerHundred(use) > 0, s => KerbParkingChoices.ToggleReserved(s, use),
                        () => HasParking() && RoadTool.Section.Kerb.PerHundred(use) > 0 ? DisplayUnits.PerHundredLength(RoadTool.Section.Kerb.PerHundred(use)) : null);
                }

                for (int i = 0; i < Chargers.All.Length; i++)
                {
                    ChargerKind charger = Chargers.All[i];
                    Parking("road.charger." + charger, "chargers", 530 + i, KerbParkingChoices.ChargerName(charger), Chargers.Icon(charger),
                        () => HasParking() && RoadTool.Section.Kerb.EvCharging > 0 && RoadTool.Section.Kerb.Charger == charger,
                        s => KerbParkingChoices.SetCharger(s, charger));
                }

                // Each row only with the mode it applies to, so the submenu leaves the map clear (#875).
                // Their keys (G, B, M, [ and ]) work whether the row is shown or not.
                PathTool paths = FindAnyObjectByType<PathTool>();
                bool DeckInHand() => paths != null && paths.Spec?.Id != null && paths.Spec.Id.StartsWith("road.deck.", System.StringComparison.Ordinal);

                // The gauge of the tram lines of the chosen street, the choices of the Tracks menu's tram row (#612, #829); only with tram lines in it.
                System.Collections.Generic.List<int> tramGauges = Core.Rail.RailPicker.TramGauges(Core.Rail.RailRules.Current);
                for (int i = 0; i < tramGauges.Count; i++)
                {
                    int gauge = tramGauges[i];
                    HudRegistry.Register(new HudMenuOption
                    {
                        Id = "road.tram-gauge." + gauge, Group = "Roads", Row = "tram-gauge", Order = 600 + i,
                        Name = Translations.Mark("Tram track gauge: a tram only runs on track of its own gauge"), LucideIcon = "ruler",
                        Label = () => DisplayUnits.Millimetres(gauge),
                        Shown = () => RoadSupplements.HasTramLines(RoadTool.Section) && RoadRowShown("tram-gauge", road.CurrentMode, RoadTool.Vertical, DeckInHand()),
                        IsSelected = () => RoadSupplements.HasTramLines(RoadTool.Section) && RoadSupplements.TramGaugeMm(RoadTool.Section) == gauge,
                        Select = () => RoadTool.Section = RoadSupplements.WithTramGauge(RoadTool.Section, gauge),
                    });
                }

                // Tram track with a central guide rail (#1261): no gauge, after the gauges.
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.tram-gauge." + Core.Rail.CentralRail.Word, Group = "Roads", Row = "tram-gauge", Order = 619,
                    Name = RailPickerOptions.CentralRailName, LucideIcon = "ruler",
                    Label = () => Translations.T(RailPickerOptions.CentralRailLabel),
                    Shown = () => RoadSupplements.HasTramLines(RoadTool.Section) && RoadRowShown("tram-gauge", road.CurrentMode, RoadTool.Vertical, DeckInHand()),
                    IsSelected = () => RoadSupplements.HasTramLines(RoadTool.Section) && Core.Rail.CentralRail.Is(RoadSupplements.TramGaugeMm(RoadTool.Section)),
                    Select = () => RoadTool.Section = RoadSupplements.WithTramGauge(RoadTool.Section, Core.Rail.CentralRail.GaugeMm),
                });

                // What the tram corridor of the chosen street is paved with (#1134): both tracks and the strip between them; only with tram lines in it.
                for (int i = 0; i < LaneStripChoices.TramSurfaces.Length; i++)
                {
                    Surface surface = LaneStripChoices.TramSurfaces[i];
                    HudRegistry.Register(new HudMenuOption
                    {
                        Id = "road.tram-surface." + surface.ToString().ToLowerInvariant(), Group = "Roads", Row = "tram-surface", Order = 620 + i,
                        Name = LaneStripChoices.TramSurfaceName(surface), LucideIcon = LaneStripChoices.SurfaceIcon(surface),
                        Shown = () => RoadSupplements.HasTramLines(RoadTool.Section) && RoadRowShown("tram-surface", road.CurrentMode, RoadTool.Vertical, DeckInHand()),
                        IsSelected = () => RoadSupplements.HasTramLines(RoadTool.Section) && RoadTool.Section.TramSurface() == surface,
                        Select = () =>
                        {
                            s_TramSurface = surface;
                            CrossSection next = RoadTool.Section.WithTramSurface(surface);
                            if (next.Validate().Count == 0) RoadTool.Section = next;
                        },
                    });
                }

                foreach (HudMenuOption option in HudRegistry.Options)
                {
                    if (option.Group != "Roads" || option.Shown != null) continue;
                    string row = option.Row;
                    option.Shown = () => RoadRowShown(row, road.CurrentMode, RoadTool.Vertical, DeckInHand());
                }
            }

            if (m_TerraformTool != null)
            {
                TerraformTool terraform = m_TerraformTool;
                void Ground(string id, [Localised] string name, IconKind icon, string key, TerraformOperation operation) => HudRegistry.Register(new HudTool
                {
                    Id = id, Group = "Terrain", Order = 10, Name = name, Icon = icon, Key = key, Feature = Features.Terraform,
                    IsActive = () => terraform != null && terraform.IsActive && terraform.Mode == TerraformTool.GroundMode.Brush && terraform.Operation == operation,
                    Toggle = () =>
                    {
                        if (terraform.IsActive && terraform.Mode == TerraformTool.GroundMode.Brush && terraform.Operation == operation) terraform.Deactivate();
                        else terraform.Select(operation);
                    },
                    Hint = () =>
                    {
                        string how = GameSession.IsScenarioEditor
                            ? Translations.T("Hold the left button on the ground. [ and ] change the brush. Free in the scenario editor.")
                            : Translations.T("Hold the left button on the ground. [ and ] change the brush. Moving earth costs money in a game.");
                        if (!terraform.HasHover)
                        {
                            return how;
                        }

                        // TRANSLATORS: A text in the hud. {0} is a length; {1} is a volume; {2} is an amount of money
                        string step = Translations.T("Brush {0}: each step moves {1} for {2}.",
                            DisplayUnits.Length(terraform.Radius), DisplayUnits.Volume(terraform.Estimate.Volume), DisplayUnits.Money(terraform.Estimate.Cost));
                        int spacing = terraform.DetailSpacing;
                        // TRANSLATORS: A text in the hud. {0} is a height
                        return how + "\n" + (spacing > 0 ? step + " " + Translations.T("Fine detail: every {0}.", DisplayUnits.Height(spacing)) : step);
                    },
                });
                Ground("terrain.raise", "Raise the ground", IconKind.Raise, "4", TerraformOperation.Raise);
                Ground("terrain.lower", "Lower the ground", IconKind.Lower, "5", TerraformOperation.Lower);
                Ground("terrain.flatten", "Flatten to where the stroke starts", IconKind.Flatten, "6", TerraformOperation.Flatten);
                // TRANSLATORS: A text in the hud, beside the smooth icon. Short text: keep the translation short too
                Ground("terrain.smooth", "Smooth", IconKind.Smooth, "7", TerraformOperation.Smooth);
                Ground("terrain.restore", "Restore the original ground", IconKind.Restore, "8", TerraformOperation.Restore);
                GroundHud.Register(terraform); // an even slope between two clicks, levelling to a typed height (#699)
                // TRANSLATORS: A text in the hud, beside the mountain icon. Short text: keep the translation short too
                HudRegistry.Register(new HudMenu { Group = "Terrain", Name = "Terraforming", Icon = IconKind.Mountain });
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "terrain.brush.smaller", Group = "Terrain", Row = "brush", Order = 100, Feature = Features.Terraform,
                    // TRANSLATORS: A text in the hud, beside the minus icon
                    Name = "Smaller brush ([)", Icon = IconKind.Minus, Select = () => terraform.ResizeBrush(false),
                });
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "terrain.brush.size", Group = "Terrain", Row = "brush", Order = 101, Feature = Features.Terraform,
                    // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                    Name = "Brush size", LucideIcon = "circle-dot", Value = () => DisplayUnits.Length(terraform.Radius),
                });
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "terrain.brush.larger", Group = "Terrain", Row = "brush", Order = 102, Feature = Features.Terraform,
                    // TRANSLATORS: A text in the hud, beside the plus icon
                    Name = "Larger brush (])", Icon = IconKind.Plus, Select = () => terraform.ResizeBrush(true),
                });
            }

            if (m_LandUseTool != null)
            {
                LandUseTool landUse = m_LandUseTool;
                HudRegistry.Register(new HudTool
                {
                    // TRANSLATORS: A text in the hud, beside the land use icon. Short text: keep the translation short too
                    Id = "planning.landuse", Group = "Planning", Order = 20, Name = "Land-use plan", Icon = IconKind.LandUse, Key = "L",
                    IsActive = () => landUse != null && landUse.Shown,
                    Toggle = () => landUse.Show(!landUse.Shown),
                    Hint = () => GameSession.IsScenarioEditor
                        ? Translations.T("Pick a class in the legend and paint. Ctrl+Z undoes the last stroke.")
                        : Translations.T("What may be built where. Pick a class in the legend and paint a change: politics decides it as the ruleset says. Ctrl+Z undoes the last stroke."),
                });
                HudRegistry.Register(new HudOverlay
                {
                    // TRANSLATORS: A text in the hud, beside the land use icon. Short text: keep the translation short too
                    Id = "landuse", Name = "Land-use plan", Icon = IconKind.LandUse,
                    IsShown = () => landUse != null && landUse.Shown,
                    Show = shown => landUse.Show(shown),
                });
            }

            // The geology units under the map (details: the geology console command);
            // with its legend, and in the scenario editor its brush (GeologyTool).
            if (m_GeologyTool != null)
            {
                GeologyTool geology = m_GeologyTool;
                HudRegistry.Register(new HudTool
                {
                    // TRANSLATORS: A text in the hud, beside the geology icon. Short text: keep the translation short too
                    Id = "terrain.geology", Group = "Terrain", Order = 10, Name = "Geology", Icon = IconKind.Geology,
                    IsActive = () => geology != null && geology.Shown,
                    Toggle = () => geology.Show(!geology.Shown),
                    Hint = () => geology.Hint(),
                });
            }

            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the hud, beside the geology icon. Short text: keep the translation short too
                Id = "geology", Name = "Geology", Icon = IconKind.Geology,
                IsShown = () => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.Geology,
                Show = shown =>
                {
                    if (!MapSession.HasMap) return;
                    if (m_GeologyTool != null)
                    {
                        m_GeologyTool.Show(shown);
                        return;
                    }

                    if (shown)
                    {
                        TerrainRenderer.Overlay = MapSession.Current.Geology;
                        TerrainRenderer.OverlayColours = v => GeologyLayer.Colour((OpenSquare.Core.Geology.GeologyUnit)v);
                    }
                    else if (TerrainRenderer.Overlay == MapSession.Current.Geology)
                    {
                        TerrainRenderer.Overlay = null;
                    }
                },
            });

            // The most valuable deposit under each place (details: the geology console command).
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the hud, beside the resources icon. Short text: keep the translation short too
                Id = "resources", Name = "Natural resources", Icon = IconKind.Resources,
                IsShown = () => MapSession.HasMap && TerrainRenderer.Overlay != null && TerrainRenderer.Overlay.Name == GeologyLayer.ResourcesLayerName,
                Show = shown =>
                {
                    if (!MapSession.HasMap) return;
                    if (shown)
                    {
                        TerrainRenderer.Overlay = MapSession.Current.Resources;
                        TerrainRenderer.OverlayColours = v => GeologyLayer.Colour((OpenSquare.Core.Geology.ResourceKind)v);
                    }
                    else if (TerrainRenderer.Overlay != null && TerrainRenderer.Overlay.Name == GeologyLayer.ResourcesLayerName)
                    {
                        TerrainRenderer.Overlay = null;
                    }
                },
            });

            // TRANSLATORS: A map lens title in the hud, beside the resources icon. Short text: keep the translation short too
            // Its legend: each deposit in its colour (issue #479).
            var resourcesLegend = new MapLegend(IconKind.Resources, "Natural resources", () => { if (TerrainRenderer.Overlay != null && TerrainRenderer.Overlay.Name == GeologyLayer.ResourcesLayerName) TerrainRenderer.Overlay = null; }, lens: "resources");
            MapModeLegend.Host(resourcesLegend, "resources.legend", () => MapSession.HasMap && TerrainRenderer.Overlay != null && TerrainRenderer.Overlay.Name == GeologyLayer.ResourcesLayerName, MapModeLegend.ResourceRows);

            // The governed municipality and its neighbours (details: the territory console command).
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the hud, beside the draw area icon. Short text: keep the translation short too
                Id = "territory", Name = "Municipality", Icon = IconKind.DrawArea,
                IsShown = () => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.TerritoryCells,
                Show = shown =>
                {
                    if (!MapSession.HasMap) return;
                    if (shown)
                    {
                        TerrainRenderer.Overlay = MapSession.Current.TerritoryCells;
                        TerrainRenderer.OverlayColours = TerritoryLayer.Colour;
                    }
                    else if (TerrainRenderer.Overlay == MapSession.Current.TerritoryCells)
                    {
                        TerrainRenderer.Overlay = null;
                    }
                },
            });

            // Protected areas: heritage, nature reserves, flood plains (details: the protected console command).
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the hud, beside the environment icon. Short text: keep the translation short too
                Id = "protected", Name = "Protected areas", Icon = IconKind.Environment,
                IsShown = () => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.ProtectedCells,
                Show = shown =>
                {
                    if (!MapSession.HasMap) return;
                    if (shown)
                    {
                        TerrainRenderer.Overlay = MapSession.Current.ProtectedCells;
                        TerrainRenderer.OverlayColours = ProtectedAreas.CellColour;
                    }
                    else if (TerrainRenderer.Overlay == MapSession.Current.ProtectedCells)
                    {
                        TerrainRenderer.Overlay = null;
                    }
                },
            });

            // TRANSLATORS: A map lens title in the hud, beside the draw area icon. Short text: keep the translation short too
            // Its legend: the territory colours (issue #479).
            var territoryLegend = new MapLegend(IconKind.DrawArea, "Municipality", () => { if (MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.TerritoryCells) TerrainRenderer.Overlay = null; }, lens: "territory");
            MapModeLegend.Host(territoryLegend, "territory.legend", () => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.TerritoryCells, MapModeLegend.TerritoryRows);

            // TRANSLATORS: A map lens title in the hud, beside the environment icon. Short text: keep the translation short too
            // Its legend: heritage, nature reserves and flood plains in their colours (issue #479).
            var protectedLegend = new MapLegend(IconKind.Environment, "Protected areas", () => { if (MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.ProtectedCells) TerrainRenderer.Overlay = null; }, lens: "protected");
            MapModeLegend.Host(protectedLegend, "protected.legend", () => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.ProtectedCells, MapModeLegend.ProtectedRows);

            DistrictsHud.Register(FindAnyObjectByType<DistrictTool>());
            ConnectionLabels.Register(); // where a new town meets the outside world (#637)
            ContourLabels.Register(); // the heights on the contour lines (#413)
            StreetLabels.Register(); // street names along the streets (#627)
            DisasterHud.Register(FindAnyObjectByType<DisasterTool>()); // god mode's disaster trigger (#343)
            CityOptionsHud.Register(); // which disasters happen (#765) and clearing ruins (#690)
            WarningLabelsHud.Register(); // the countdowns over warned areas (#766)
            MallHud.Register(FindAnyObjectByType<MallTool>()); // underground malls (#572)
            PluginToolsHud.Register(FindAnyObjectByType<ScriptedTool>()); // Lua plugins' tools (#366)
            PluginPanelsHud.Register(); // Lua plugins' panels (#367)
            UtilityHud.Register(FindAnyObjectByType<Presentation.Utilities.UtilityTool>());
            DamHud.Register(FindAnyObjectByType<Presentation.Utilities.DamTool>()); // dams (#394)
            RegisterTransport();
            UndergroundHud.Register();

            // Map modes from the player experience design, listed with the milestone that brings each.
            void Coming(string id, [Localised] string name, IconKind icon, [Localised] string coming) =>
                HudRegistry.Register(new HudOverlay { Id = id, Name = name, Icon = icon, Coming = coming });
            TrafficHud.Register();
            AccidentOverlay.Register(); // where crashes and flood stalls happen (#683)
            // TRANSLATORS: A text in the hud, beside the zoning icon. Short text: keep the translation short too
            Coming("zoning", "Zoning", IconKind.Zoning, "Arrives with zoning and buildings (M2).");
            LandValueOverlay.Register(); // land value per plot (#109)
            AirPollutionOverlay.Register();
            NoiseOverlay.Register();
            AirportNoiseOverlay.Register(); // the airports' noise rings (#1435)
            ServiceCoverageOverlay.Register();
            ResponseTimeOverlay.Register(); // emergency response times by district (#741)
            OpinionOverlay.Register();
            AccessibilityOverlay.Register(); // jobs within 30 minutes by mode, and walkability (#117)
            ContaminationOverlay.Register();
            HeightLimitOverlay.Register(); // airport cones and protected views (#119)
            AirspaceOverlay.Register(); // control zones, terminal and restricted areas, the runways' pairs (#1447)
            Presentation.Tools.ProtectedViewTool views = FindAnyObjectByType<Presentation.Tools.ProtectedViewTool>();
            if (views != null)
            {
                // Drawing protected views on the map (#573), which the console alone could do before.
                HudRegistry.Register(new HudTool
                {
                    // TRANSLATORS: A text in the hud, beside the eye icon. Short text: keep the translation short too
                    Id = "planning.protected-views", Group = "Planning", Order = 22, Name = "Protected views", Icon = IconKind.Eye,
                    IsActive = () => views.Armed,
                    Toggle = () => views.Arm(!views.Armed),
                    Hint = () => views.Last?.Reason is string refused && !views.HasEye ? Translations.T(refused) + " " + views.Hint() : views.Hint(),
                });
            }
            MeasureTool measure = FindAnyObjectByType<MeasureTool>();
            if (measure != null)
            {
                // Distances, height differences and areas (#705); looking only, so it needs no permission.
                HudRegistry.Register(new HudTool
                {
                    Id = "planning.measure", Group = "Planning", Order = 23, Name = "Measure distance, height and area", Icon = IconKind.Ruler,
                    IsActive = () => measure.Armed,
                    Toggle = () => measure.Arm(!measure.Armed),
                    Hint = () => measure.Hint(),
                });
            }
            Presentation.Tools.AnnexTool annex = FindAnyObjectByType<Presentation.Tools.AnnexTool>();
            if (annex != null)
            {
                // Annexing a neighbour's land from the map (#576), which the console alone could do before.
                HudRegistry.Register(new HudTool
                {
                    // TRANSLATORS: A text in the hud, beside the eye icon. Short text: keep the translation short too
                    Id = "planning.annex", Group = "Planning", Order = 24, Name = "Annex land", Icon = IconKind.Eye,
                    IsActive = () => annex.Armed,
                    Toggle = () => annex.Arm(!annex.Armed),
                    Hint = () => annex.Hint(),
                });
            }
            SoilFertilityOverlay.Register(); // how well the ground grows crops, worn by farming (#120)
            LandslideRiskOverlay.Register(); // slopes that could slide, from slope and geology (#124)
            ResourceAmountsOverlay.Register(); // what is left of each natural resource (#121)
            WaterPollutionOverlay.Register();
            FloodDepthOverlay.Register(); // flood water on the ground: river, coastal, rain, dam breaks (#123)
            RiverFlowOverlay.Register();  // rivers by their flow now, and the dams (#581)
            GreenCoverOverlay.Register();
            HeatIslandOverlay.Register(); // degrees warmer than the country (#116)
            WindOverlay.Register(); // the wind at a turbine's hub, its direction and the wakes (#836)
            FireRiskOverlay.Register(); // fire spread risk and wildfires (#125, #347)
            CrimeOverlay.Register(); // crime index from its causes, held down by police (#287)
            WellbeingOverlay.Register(); // the other layers and households' satisfaction blended into one index (#126)
            ParkingOverlay.Register(); // parking taken, and the walk from car to door (#732)
            AffordabilityOverlay.Register(); // rents against incomes, and the households displaced (#754)
            HomeStandardOverlay.Register(); // how well homes are served and looked after (#660)
            FlowLinesOverlay.Register(); // the goods map's flow lines (#723)
            EconomyLensOverlay.Register(); // goods on their way, residents working in other towns, firms in need (#723, #682, #753)
            HarvestOverlay.Register(); // fields, woods and fishing grounds: food and timber (#681)
            CityProblemsPanel.Register(); // the five worst problems, each with Go to and its map mode (#665)
            TourismPanel.Register(); // visitors, cruise ships, hotels, attractions and seasons (#752)
            EvacuationHud.Register(FindAnyObjectByType<EvacuationTool>()); // drawing, ordering and lifting evacuations (#615)
            MapPinsHud.Register(FindAnyObjectByType<MapPinTool>()); // notes on the map (#806)
            JourneyPlannerCard.Register(FindAnyObjectByType<JourneyPlannerTool>()); // how a resident would go from A to B (#717)
            NetworkDiagramPanel.Register(); // the lines as a metro map, opened from the lines panel (#675)
            ReferenceImageHud.Register(FindAnyObjectByType<ReferenceImageTool>()); // plans and old maps to trace (#700)
            RepairsHud.Register(); // what is left to repair and what goes first (#767)
            PreparednessHud.Register(); // how ready the city is for each risk (#770)
        }

        /// <summary>The public transport tools and, among them, those listed from the transport catalogues (#610).</summary>
        void RegisterTransport()
        {
            TransportHud.Unlist();
            TransportHud.Register(FindAnyObjectByType<Presentation.Transport.TransportTool>());
            RopewayHud.Register(FindAnyObjectByType<Presentation.Transport.RopewayTool>()); // cable cars (#196)
            FerryHud.Register(FindAnyObjectByType<Presentation.Transport.FerryTool>()); // ferry lines (#215)
            AirTourHud.Register(FindAnyObjectByType<Presentation.Transport.AirTourTool>()); // balloons and airships (#222)
            PathToolsHud.Register(FindAnyObjectByType<PathTool>()); // monorails, street lifts, airports, pipelines, walls, canals, irrigation (#569)
            StationHud.Register(FindAnyObjectByType<Presentation.Transport.StationTool>()); // the one station tool: drawn platforms (#1389)
            StreetStopHud.Register(FindAnyObjectByType<Presentation.Transport.StreetStopTool>()); // bus and tram stops drawn along a lane (#1401)
            FreightHud.Register(FindAnyObjectByType<Presentation.Transport.FreightTool>()); // freight terminals: tracks, loading places, stores (#1363)
            TransportHud.ListAll();
        }

        /// <summary>
        /// The Tracks menu: tram track of its own and railways, drawn with the
        /// road tool as their own networks. Tram track joins street track at
        /// junctions; railways cross roads at level crossings.
        /// </summary>
        public static void RegisterTracks(RoadTool road)
        {
            const string group = "Tracks";
            bool OnTrack() => RoadTool.Section != null && RoadTool.Section.Network != TrackNetwork.Road;
            void Pick(string presetId)
            {
                // Each network keeps its own side: a railway its kind's, tram track the trams'.
                CrossSection chosen = RoadPresets.Get(presetId, GameSetup.Current.TrafficSides);
                if (chosen == null) return;
                RoadTool.Section = chosen;
                // A maglev stands on its piers by default (#1178): elevated where high, its ends raised, unless already raised or dug in.
                if (OpenSquare.Presentation.Roads.RoadMeshBuilder.IsMaglevGuideway(chosen) && !RoadTool.Vertical.Elevates())
                {
                    RoadTool.SetVertical(RoadVerticalMode.ConstantSlopeElevated);
                    if (RoadTool.Elevation < Core.Rail.MaglevGuideway.UsualLowest) RoadTool.Elevation = Core.Rail.MaglevGuideway.DefaultElevation;
                }

                if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze) road.SetMode(RoadTool.Mode.StraightRoad);
            }

            void Tool(string id, [Localised] string name, IconKind icon, RoadTool.Mode mode) => HudRegistry.Register(new HudTool
            {
                Id = id, Group = group, Order = 1, Name = name, Icon = icon,
                IsActive = () => road != null && road.CurrentMode == mode && OnTrack(),
                Price = () => OnTrack() ? RoadPrice(RoadTool.Section) : HudPrice.None,
                Toggle = () =>
                {
                    if (road.CurrentMode == mode && OnTrack()) { road.SetMode(RoadTool.Mode.None); return; }
                    if (!OnTrack()) Pick(RoadPresets.TramTrack);
                    road.SetMode(mode);
                },
                Hint = () => road.Hint(),
            });
            // TRANSLATORS: "Track": A text in the hud, beside the road icon. Short text: keep the translation short too
            Tool("track.straight", "Track", IconKind.Road, RoadTool.Mode.StraightRoad);
            // TRANSLATORS: "Curved track": A text in the hud, beside the curved road icon. Short text: keep the translation short too
            Tool("track.curved", "Curved track", IconKind.CurvedRoad, RoadTool.Mode.CurvedRoad);
            HudRegistry.Register(new HudMenu { Group = group, Name = "Rail and tram track", Icon = IconKind.Train });

            var presets = new List<(string id, string icon)>
            {
                (RoadPresets.TramTrack, "sprout"), (RoadPresets.TramTrackBallast, "circle-dot"),
                (RoadPresets.TramSingleTrack, "minus"), // single track worked both ways (#1263)
            };
            Core.Rail.RailRules rules = Core.Rail.RailRules.Current;
            foreach ((Core.Rail.RailKind kind, string icon) in new[]
            {
                (Core.Rail.RailKind.LightRail, "tram-front"), (Core.Rail.RailKind.Metro, "zap"), (Core.Rail.RailKind.Commuter, "train-front"),
                (Core.Rail.RailKind.Heavy, "milestone"), (Core.Rail.RailKind.HighSpeed, "gauge"),
                // Rack sections for steep mountain lines (#427); future rail (#420): a maglev guideway and a vacuum tube.
                (Core.Rail.RailKind.Rack, "cog"), (Core.Rail.RailKind.Maglev, "wind"), (Core.Rail.RailKind.VacuumTube, "cylinder"),
            })
            {
                Core.Rail.Electrification power = Core.Rail.RailPresets.Allowed(kind, Core.Rail.Electrification.Overhead, rules)
                    ? Core.Rail.Electrification.Overhead : Core.Rail.Electrification.None;
                presets.Add((Core.Rail.RailPresets.DefaultId(kind, 2, power, rules), icon));
            }

            // The other rack systems (#427): Strub, Riggenbach's ladder, Locher's 48 % (Abt is the rack preset above).
            for (int rack = 1; rack < rules.RackSystems.Count; rack++)
            {
                presets.Add((Core.Rail.RailPresets.IdOf(Core.Rail.RailKind.Rack, 2, Core.Rail.Electrification.Overhead,
                    rules.PowerOf(Core.Rail.RailKind.Rack, Core.Rail.Electrification.Overhead), rules.GaugeName(rules.Kind(Core.Rail.RailKind.Rack).GaugeMm),
                    rules.RackSystems[rack].Key), "cog"));
            }

            // A short gauge changer, for variable-gauge trains between lines of two gauges.
            presets.Add((RailSections.GaugeChangerId, "arrow-left-right"));

            // And one for each pair of gauges the rules can lay on one track (#1151): Spain's, Poland's.
            foreach ((int first, int second) in rules.DualGauges)
            {
                presets.Add((Core.Rail.GaugeChangers.Id(first, second), "arrow-left-right"));
            }

            // Tram track of its own that packages add among their road presets (#603).
            foreach (string id in RoadPresets.Ids)
            {
                if (id != RoadPresets.TramTrack && id != RoadPresets.TramTrackBallast && id != RoadPresets.TramSingleTrack && RoadPresets.Get(id).Network != TrackNetwork.Road)
                {
                    presets.Add((id, "tram-front"));
                }
            }

            for (int i = 0; i < presets.Count; i++)
            {
                (string presetId, string icon) = presets[i];
                CrossSection preset = RoadPresets.Get(presetId);
                if (preset == null) continue;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "track.preset." + presetId, Group = group, Row = "presets", Order = 100 + i,
                    Name = preset.Name ?? presetId, LucideIcon = icon,
                    IsSelected = () => RoadTool.Section != null && RoadTool.Section.Id == presetId,
                    Price = () => RoadPrice(preset),
                    // Main lines are the state's in most rulesets: greyed unless the player holds the state's office (state.rail);
                    // and track not yet built anywhere in the game's year (rack 1871, maglev 2004, vacuum tube 2045) is greyed too.
                    Permission = () => RoadCosts.PermissionFor(preset, null),
                    AsksState = () => TrackEraReason(presetId) == null && RoadTool.AsksTheState(preset), // #608
                    Refusal = () => TrackEraReason(presetId),
                    Select = () => Pick(presetId),
                });
            }

            // Tracks, electrification, power system, gauge, the tram track's gauge and the packages' presets (#612).
            RailPickerOptions.Register(presetId =>
            {
                bool walls = OnTrack() && RoadSupplements.Has(RoadTool.Section, RoadSupplement.NoiseWalls);
                // The conductor rail's side and contact the player chose stay through a change of another axis (#1177).
                byte railSide = RoadTool.Section?.ThirdRailSideChoice ?? 0, railContact = RoadTool.Section?.ThirdRailContactChoice ?? 0;
                Pick(presetId);
                if ((railSide != 0 || railContact != 0) && ThirdRailChoices.Offers(RoadTool.Section))
                {
                    CrossSection kept = RoadTool.Section.Clone();
                    kept.ThirdRailContactChoice = railContact;
                    kept.ThirdRailSideChoice = railSide;
                    // A side that no longer fits between the tracks (fewer tracks, closer) goes back to the kind's rule.
                    if (railSide != 0 && ThirdRailChoices.Refusal(kept, ThirdRailChoices.SideOf(railSide), ThirdRailChoices.Contact(kept)) != null) kept.ThirdRailSideChoice = 0;
                    RoadTool.Section = kept;
                }
                if (walls && !RoadSupplements.Has(RoadTool.Section, RoadSupplement.NoiseWalls))
                {
                    CrossSection walled = RoadSupplements.Toggle(RoadTool.Section, RoadSupplement.NoiseWalls);
                    if (walled.Validate().Count == 0) RoadTool.Section = walled; // the walls stay on through a change of track
                }
            }, TrackEraReason);

            // How new track meets the ground (#878): the roads' slope modes, as buttons beside the presets; G cycles them while drawing.
            void Slope(string id, [Localised] string name, IconKind icon, RoadVerticalMode vertical, int order) => HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = group, Row = "vertical", Order = order, Name = name, Icon = icon,
                IsSelected = () => OnTrack() && RoadTool.Vertical == vertical,
                Select = () =>
                {
                    if (!OnTrack()) Pick(RoadPresets.TramTrack);
                    RoadTool.SetVertical(vertical);
                    if (road.CurrentMode != RoadTool.Mode.StraightRoad && road.CurrentMode != RoadTool.Mode.CurvedRoad)
                    {
                        road.SetMode(RoadTool.Mode.StraightRoad);
                    }
                },
            });
            Slope("track.slope.terrain", "Follow the terrain (G)", IconKind.RoadFollowTerrain, RoadVerticalMode.FollowTerrain, 150);
            Slope("track.slope.adapt", "Constant slope, adapt the terrain (G)", IconKind.RoadAdaptTerrain, RoadVerticalMode.ConstantSlopeGraded, 151);
            Slope("track.slope.elevated", "Constant slope, elevated where high (G)", IconKind.RoadElevated, RoadVerticalMode.ConstantSlopeElevated, 152);
            Slope("track.slope.tunnel", "Constant slope, elevated where high, tunnel where deep (G)", IconKind.RoadTunnel, RoadVerticalMode.ConstantSlopeTunnel, 153);

            // Noise walls along the track (issue #111): the same toggle as the roads' supplement.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.supplement.noise-walls", Group = group, Row = "extras", Order = 200,
                Name = RoadSupplements.Name(RoadSupplement.NoiseWalls), LucideIcon = RoadSupplements.Icon(RoadSupplement.NoiseWalls),
                IsSelected = () => OnTrack() && RoadSupplements.Has(RoadTool.Section, RoadSupplement.NoiseWalls),
                Select = () =>
                {
                    if (!OnTrack()) Pick(RoadPresets.TramTrack);
                    CrossSection next = RoadSupplements.Toggle(RoadTool.Section, RoadSupplement.NoiseWalls);
                    if (next.Validate().Count == 0) RoadTool.Section = next;
                    if (road.CurrentMode is RoadTool.Mode.None or RoadTool.Mode.Bulldoze or RoadTool.Mode.Junction) road.SetMode(RoadTool.Mode.StraightRoad);
                },
            });
        }

        /// <summary>Why a railway preset is not offered yet in the game's year (its rail rules' <c>AvailableYear</c>), or null; the scenario editor offers everything.</summary>
        static string TrackEraReason(string presetId)
        {
            Core.Rail.RailCrossSection rail = Core.Rail.RailPresets.Get(presetId);
            int year = rail == null ? 0 : Core.Rail.RailRules.Current.AvailableYear(rail);
            World world = World.DefaultGameObjectInjectionWorld;
            if (year <= 0 || GameSession.IsScenarioEditor || world == null || !world.IsCreated)
            {
                return null;
            }

            using EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) && GameCalendar.ToDate(clock.CalendarMs).Year < year
                ? Translations.Mark("Not built anywhere yet in this year.")
                : null;
        }

        /// <summary>Pictogram of a road preset: by its id for the built-in ones, by its class for the rest.</summary>
        public static string RoadPresetIcon(CrossSection preset)
        {
            switch (preset.Id)
            {
                case RoadPresets.LocalStreet: return "house";
                case RoadPresets.LocalStreetParking: return "square-parking";
                case RoadPresets.OneWayStreet: return "move-right";
                case RoadPresets.Collector: return "merge";
                case RoadPresets.Avenue: return "trees";
                case RoadPresets.RuralRoad: return "wheat";
                case RoadPresets.CountryLane: return "fence";
                case RoadPresets.Motorway: return "car";
                case RoadPresets.MotorwayViaduct: return GameIcons.BridgeViaduct;
                case RoadPresets.SlipRoad: return GameIcons.SlipRoad;                 // off a motorway (#1763)
                case RoadPresets.SlipRoadTwoLanes: return GameIcons.SlipRoadTwoLanes;
                case RoadPresets.PedestrianStreet: return "footprints";
                case RoadPresets.NarrowStreet: return "brick-wall";
                case RoadPresets.ServicedStreet: return "plug-zap";
                case RoadPresets.WideStreet: return "unfold-horizontal";
                case RoadPresets.TramStreet: return "tram-front";
                case RoadPresets.TramTrack: return "sprout";
                case RoadPresets.TramTrackBallast: return "circle-dot";
                case RoadPresets.TramSingleTrack: return "minus";            // one track, both ways (#1263)
                case RoadPresets.TramGauntletStreet: return "fold-horizontal"; // two tracks interlaced to fit a narrow street, not the tram street's tram-front (#1263)
                case RoadPresets.TrolleybusAvenue: return "cable-car";
                case RoadPresets.BusRapidTransitAvenue: return "bus-front"; // its own, not the avenues' trees (#421)
                case RoadPresets.Busway: return "bus";              // buses alone, each way (#1763)
                case RoadPresets.BuswayPassing: return "arrow-left-right"; // the busway where buses pass others at a stop (#1763)
                case RoadPresets.TrunkRoad: return "route";
                case RoadPresets.Expressway: return "gauge";
                case RoadPresets.GravelRoad: return "mountain";
                case RoadPresets.DirtTrack: return "tractor";
                case RoadPresets.CycleTrack: return "bike";
                case RoadPresets.Footpath: return "signpost";
                case RoadPresets.TramAvenue: return "train-front"; // tracks down the middle of an avenue, not the tram street's tram-front
                case RoadPresets.SharedPath: return "split";       // walkers and cyclists side by side
                case RoadPresets.Trail: return "backpack";         // a dirt footpath for hikers (#1138), not the gravel road's mountain
                case RoadPresets.GravelRoute: return "waypoints";  // a gravel cycle route (#1138), not the cycle track's bike
                case RoadPresets.Stairs: return "chevrons-up";     // up a flight of steps (#701)
                case RoadPresets.ApronServiceRoad: return "plane-takeoff"; // the ground vehicles' road on an airport's apron (#1417)
            }

            return preset.Class switch
            {
                RoadClass.Local => "house",
                RoadClass.Collector => "merge",
                RoadClass.Arterial => "trees",
                RoadClass.Rural => "wheat",
                RoadClass.Motorway => "car",
                RoadClass.Footway => "footprints",
                RoadClass.Trunk => "route",
                _ => "route",
            };
        }

        // ---------- Layout ----------
    }
}
