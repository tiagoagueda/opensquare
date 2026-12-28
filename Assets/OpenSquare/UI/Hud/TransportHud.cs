using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The parking and bus menus on the toolbar: one button each, opening the
    /// car parks, or the bus and tram depots, stops, lines and removal. Each tool is a
    /// pictogram; its name and what it costs are in the tooltip and the hint.
    ///
    /// The tools that build a transport type are listed from the catalogues
    /// (issue #610), here and in the ferry, cable car, air tour and path tool
    /// classes: each hands its types to <see cref="List"/>, and
    /// <see cref="ListAll"/> registers them in the order of their
    /// <see cref="TransportGroup"/>. A package's types so appear on their own.
    /// <see cref="Stale"/> says the catalogues changed since (another game's
    /// packages), and the HUD then lists them again.
    /// </summary>
    public static class TransportHud
    {
        static readonly List<(TransportGroup group, HudTool tool)> s_Pending = new List<(TransportGroup, HudTool)>();
        static readonly Dictionary<string, string> s_Modes = new Dictionary<string, string>();
        static readonly Dictionary<string, TransportGroup> s_Listed = new Dictionary<string, TransportGroup>();
        static TransportContent s_Content;

        /// <summary>True when the catalogues in play are not those the tools were listed from.</summary>
        public static bool Stale => s_Content != null && !ReferenceEquals(s_Content, TransportContent.Current);

        /// <summary>Takes the listed tools off the toolbar, before listing again.</summary>
        public static void Unlist()
        {
            foreach (string id in s_Listed.Keys.ToList()) HudRegistry.Unregister(id);
            s_Listed.Clear();
            s_Pending.Clear();
            s_Modes.Clear();
            s_Content = null;
        }

        /// <summary>A tool that builds a catalogue type, waiting for <see cref="ListAll"/>.</summary>
        internal static void List(TransportGroup group, HudTool tool) => s_Pending.Add((group, tool));

        /// <summary>As <see cref="List(TransportGroup, HudTool)"/>, for a tool of a kind of line: where no section names its id, its row is the kind's (<see cref="TransportRows"/>).</summary>
        internal static void List(TransportGroup group, HudTool tool, string mode)
        {
            if (mode != null) s_Modes[tool.Id] = mode;
            s_Pending.Add((group, tool));
        }

        /// <summary>Registers what was listed, group by group (a submenu shows its tools in the order registered).</summary>
        public static void ListAll()
        {
            s_Content = TransportContent.Current;
            foreach ((TransportGroup group, HudTool tool) in s_Pending.OrderBy(p => p.group).ToList())
            {
                s_Listed[tool.Id] = group;
                // The dock's transport category, a tab per group (#600); the registry adds the section from the dock's data (#419).
                tool.Category = HudTaxonomy.Transport;
                tool.Tab = TransportGroups.Id(group);
                // The named row (#601, #829): the section that names the tool, else that of its kind of line.
                s_Modes.TryGetValue(tool.Id, out string mode);
                tool.Section ??= TransportRows.SectionOf(DockCatalog.Current, tool.Tab, tool.Id, mode);
                HudRegistry.Register(tool);
            }

            s_Pending.Clear();
            s_Modes.Clear();
        }

        public static void Register(TransportTool tool)
        {
            if (tool == null)
            {
                return;
            }

            // TRANSLATORS: A name or label in the transport hud. Short text: keep the translation short too
            string parking = Translations.Mark("Parking"), buses = Translations.Mark("Buses");

            // Every car park, depot, stop and station in the catalogue; the id is the type's, after "transport.".
            foreach (TransportFacilityType type in TransportCatalog.Types)
            {
                if (FreightHud.Replaces(type)) continue; // drawn with the freight tools, whole or in parts (#1363)
                string id = type.Id;
                string menu = type.IsParking ? parking : buses;
                List(TransportGroups.Of(type), new HudTool
                {
                    Id = "transport." + id, Group = menu, Order = type.IsParking ? 40 : 41, Name = type.Name,
                    Icon = IconOf(type), Feature = FeatureOf(type), Refusal = () => EraRefusal(type.FirstYear) ?? RegionRefusal(type.AssetId),
                    // As placed by default, on ordinary ground (#600).
                    Price = () => HudPrice.Each(Core.Transport.TransportRules.Current.BuildCostCents(type, type.DefaultLevels)),
                    IsActive = () => tool.Is(TransportTool.Mode.Place, id),
                    Toggle = () =>
                    {
                        if (tool.Is(TransportTool.Mode.Place, id)) tool.Leave();
                        else tool.SelectPlace(id);
                    },
                    Hint = () => tool.Hint(),
                }, mode: TransportRows.ModeOf(type));
            }

            // Car sharing bays (#424): the station prop, placed with the props tool, here beside the other kerb uses.
            string carShare = Simulation.Transport.OnDemandSystem.CarShareStationAsset;
            Presentation.Tools.PropTool FindProps() => UnityEngine.Object.FindAnyObjectByType<Presentation.Tools.PropTool>();
            HudRegistry.Register(new HudTool
            {
                Id = "transport.car-share-station", Group = parking, Order = 40, Name = Translations.Mark("Car sharing bays"), Icon = IconKind.Battery, Feature = Features.Parking,
                IsActive = () => FindProps() is Presentation.Tools.PropTool p && p.AssetId == carShare && p.IsOn(Presentation.Tools.PropTool.Mode.Single),
                Toggle = () =>
                {
                    Presentation.Tools.PropTool p = FindProps();
                    if (p == null) return;
                    if (p.AssetId == carShare && p.IsOn(Presentation.Tools.PropTool.Mode.Single)) p.Toggle(Presentation.Tools.PropTool.Mode.Single);
                    else
                    {
                        p.Pick(carShare);
                        if (!p.IsOn(Presentation.Tools.PropTool.Mode.Single)) p.Toggle(Presentation.Tools.PropTool.Mode.Single);
                    }
                },
                Hint = () => FindProps()?.Hint() ?? string.Empty,
            });
            HudRegistry.Register(new HudTool
            {
                Id = "transport.bus.line", Group = buses, Order = 41, Name = Translations.Mark("Bus line"), Icon = IconKind.BusLine, Feature = Features.Bus,
                IsActive = () => tool.Is(TransportTool.Mode.Line),
                Toggle = () =>
                {
                    if (tool.Is(TransportTool.Mode.Line)) tool.Leave();
                    else tool.SelectLine();
                },
                Hint = () => tool.Hint(),
            });

            // The kind of line the line tool makes: automatic (the depot's usual kind, or what the
            // track takes), or one chosen. Choosing one opens the line tool.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.bus.line.kind.auto", Group = buses, Row = "line kinds", Order = 0,
                Name = Translations.Mark("Automatic kind of line: the depot's, or what its track takes"), LucideIcon = "sparkles",
                IsSelected = () => tool.Is(TransportTool.Mode.Line) && !tool.LineKind.HasValue,
                Select = () => tool.SelectLine(null),
            });
            int kindOrder = 1;
            foreach (TransitMode kind in LineKinds.All)
            {
                // A kind whose trains only the vehicle packs bring (light rail, rack, maglev, vacuum tube: #420, #427)
                // is greyed while no loaded package offers one, rather than left out.
                TransitMode k = kind;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "transport.bus.line.kind." + (System.Enum.IsDefined(typeof(TransitMode), k) ? k.ToString().ToLowerInvariant() : TransitSystems.Of(k).Id), Group = buses, Row = "line kinds", Order = kindOrder++,
                    Name = LineKinds.Name(k), Icon = TransitSystemIcons.Of(k), Feature = KindFeature(k),
                    Value = KindCode(k) is string code ? new System.Func<string>(() => Translations.T(code)) : null,
                    IsSelected = () => tool.Is(TransportTool.Mode.Line) && tool.LineKind == k,
                    Refusal = () => MissingVehicle(k),
                    Select = () => tool.SelectLine(k),
                });
            }

            // Goods trains that cross the map from edge to edge (#1414): no line of a depot's, so not among the kinds above.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "transport.bus.line.kind.freight", Group = buses, Row = "line kinds", Order = kindOrder,
                // TRANSLATORS: a kind of line in the transport menu: goods trains that come in at one edge of the map and go out at another
                Name = Translations.Mark("Goods trains through the map"), Icon = TransitSystemIcons.Of(TransitMode.Freight), Feature = KindFeature(TransitMode.Freight),
                IsSelected = () => tool.Is(TransportTool.Mode.Line) && tool.LineKind == TransitMode.Freight,
                Select = () => tool.SelectLine(TransitMode.Freight),
            });

            // How lines are drawn: the wizard, stop by stop, and suggestions (#715, #716).
            LineWizardCard.Register(tool, buses);

            foreach (string group in new[] { parking, buses })
            {
                HudRegistry.Register(new HudTool
                {
                    Id = "transport.remove." + group, Group = group, Order = group == parking ? 40 : 41,
                    Name = Translations.Mark("Remove a car park, depot or stop"), Icon = IconKind.Remove,
                    IsActive = () => tool.Is(TransportTool.Mode.Remove),
                    Toggle = () =>
                    {
                        if (tool.Is(TransportTool.Mode.Remove)) tool.Leave();
                        else tool.SelectRemove();
                    },
                    Hint = () => tool.Hint(),
                });
            }

            HudRegistry.Register(new HudMenu { Group = parking, Name = "Parking", Icon = IconKind.SurfaceParking });
            // TRANSLATORS: A text in the transport hud, beside the transport icon. Short text: keep the translation short too
            HudRegistry.Register(new HudMenu { Group = buses, Name = "Buses", Icon = IconKind.Transport });
        }

        static int s_EraFrame = -1;
        static int? s_EraYear;

        /// <summary>
        /// Why a type that opens in <paramref name="firstYear"/> cannot be built on the game's date (marked English), or null: its
        /// tool is greyed with it (issue #829, <see cref="TransportEra"/>). The scenario editor and a game with no clock refuse nothing.
        /// </summary>
        /// <summary>
        /// Why a facility drawn as an asset of other world regions than the game's cannot be built (#962), or null:
        /// a region pack's own depot or signal tower is offered only where its region is active.
        /// </summary>
        internal static string RegionRefusal(string assetId)
        {
            if (string.IsNullOrEmpty(assetId)) return null;
            Core.Assets.CatalogAsset asset = Core.Assets.AssetCatalog.Current?.Find(assetId);
            // TRANSLATORS: A tooltip in the transport hud: the building belongs to other world regions than the map's (#962).
            return asset != null && !Core.Regions.ActiveRegions.Shows(asset.Definition) ? Translations.Mark("Not of this map's world region") : null;
        }

        internal static string EraRefusal(int firstYear)
        {
            if (firstYear <= 0 || Core.GameSession.IsScenarioEditor) return null;
            // Asked each frame for every tool: the year is looked up once a frame.
            int frame = UnityEngine.Time.frameCount;
            if (frame != s_EraFrame)
            {
                s_EraFrame = frame;
                long? now = OpenSquare.Commands.AssetCalendar.Now();
                s_EraYear = now.HasValue ? Core.Calendar.GameCalendar.YearOf(now.Value) : (int?)null;
            }

            return TransportEra.Refusal(firstYear, s_EraYear);
        }

        /// <summary>The date's reason, then a map with no water to sail (marked English), or null: for the ferries.</summary>
        internal static string SailingRefusal(int firstYear) =>
            EraRefusal(firstYear) ?? TransportEra.WaterRefusal(Simulation.Utilities.UtilityEditor.MapHasWater());

        /// <summary>Why no line of a kind can be opened today for want of a vehicle (marked English), or null.</summary>
        static string MissingVehicle(TransitMode kind)
        {
            if (TransitVehicleCatalog.DefaultFor(kind) == null) return Translations.Mark("No vehicle for this kind of line is made yet.");
            long? now = OpenSquare.Commands.AssetCalendar.Now();
            return now.HasValue && TransitVehicleCatalog.DefaultFor(kind, now.Value) == null
                ? Translations.Mark("No vehicle of this kind can be ordered on this date.")
                : null;
        }

        static IconKind IconOf(TransportFacilityType type)
        {
            switch (type.Kind)
            {
                case TransportFacilityKind.SurfaceParking: return IconKind.SurfaceParking;
                case TransportFacilityKind.ParkingGarage: return IconKind.ParkingGarage;
                case TransportFacilityKind.UndergroundParking: return IconKind.UndergroundParking;
                case TransportFacilityKind.BusDepot: return IconKind.BusDepot;
                case TransportFacilityKind.BusStop:
                    if (type.ChargerKw > 0) return IconKind.Battery;
                    if (type.StopBays > 1) return IconKind.Transport;
                    return type.OffStreet || (type.AssetId?.Contains("shelter") ?? false) ? IconKind.BusShelter : IconKind.BusStop;
                case TransportFacilityKind.CoachTerminal: return IconKind.Coach;
                case TransportFacilityKind.TramDepot: return IconKind.TramDepot;
                case TransportFacilityKind.RailDepot: return IconKind.Warehouse;
                case TransportFacilityKind.FreightYard: return type.Sidings > 1 ? IconKind.Train : IconKind.Warehouse;
                default: return IconKind.Train;
            }
        }

        /// <summary>The feature a scenario locks a facility with: its kind's, a depot with a metro yard the metro's.</summary>
        static string FeatureOf(TransportFacilityType type)
        {
            if (type.IsParking) return Features.Parking;
            switch (type.Kind)
            {
                case TransportFacilityKind.TramDepot: return Features.Tram;
                case TransportFacilityKind.RailDepot: return type.Yards != null && type.Yards.Contains("metro") ? Features.Metro : Features.Rail;
                case TransportFacilityKind.RailStation:
                case TransportFacilityKind.FreightYard: return Features.Rail;
                default: return Features.Bus;
            }
        }

        /// <summary>A short mark beside the pictogram, telling systems with the same one apart: the system's <see cref="TransitSystem.LineLetter"/>; untranslated.</summary>
        static string KindCode(TransitMode kind) => TransitSystems.Of(kind).LineLetter;

        /// <summary>The feature a scenario locks a kind of line with: its system's (<see cref="TransitSystem.Feature"/>).</summary>
        static string KindFeature(TransitMode kind) => TransitSystems.Of(kind).Feature;
    }
}
