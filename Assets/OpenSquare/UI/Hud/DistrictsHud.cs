using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Tools;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Districts: the toolbar tool (Planning), the district map mode, the
    /// district names over the map, and the district panel: the list of
    /// districts, adding, renaming, recolouring and deleting one, painting it
    /// on the map, and its statistics (residents, households, homes, jobs,
    /// buildings, area) beside the whole municipality's. Every change is a
    /// command needing <c>planning.districts</c>; looking is open to all.
    /// </summary>
    public static class DistrictsHud
    {
        const float StatsEverySeconds = 2f;

        static DistrictTool s_Tool;
        static PanelFrame s_Frame;
        static VisualElement s_Panel;
        static bool s_Comparing;
        static VisualElement s_Body;
        static VisualElement s_Stats;
        static VisualElement s_Labels;
        static TextField s_NewName;
        static TextField s_Rename;
        static Label s_Message;
        static readonly List<(VisualElement label, byte id)> s_LabelElements = new List<(VisualElement, byte)>();
        static readonly Dictionary<byte, float3> s_LabelAt = new Dictionary<byte, float3>();

        static TerrainMap s_BuiltFor;
        static uint s_BuiltNames = uint.MaxValue;
        static uint s_BuiltCells = uint.MaxValue;
        static byte s_BuiltSelected = byte.MaxValue;
        static bool s_BuiltMay;
        static uint s_BuiltParking = uint.MaxValue;
        static uint s_BuiltFocus = uint.MaxValue;
        static uint s_LabelsFocus = uint.MaxValue;
        static float s_StatsAt = float.MinValue;
        static CreateDistrictCommand s_PendingCreate;

        static bool Shown => s_Tool != null && s_Tool.Shown && s_Tool.MapShown;

        /// <summary>The district names drawn over any lens, as a layer of the lens box (#480).</summary>
        public static bool NamesLayer;

        static TerrainMap s_NamesFor;
        static uint s_NamesRevision = uint.MaxValue;
        static uint s_NamesCells = uint.MaxValue;

        public static void Register(DistrictTool tool)
        {
            if (tool == null) return;
            s_Tool = tool;

            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the districts hud, beside the district icon. Short text: keep the translation short too
                Id = "planning.districts", Group = "Planning", Order = 21, Name = "Districts", Icon = IconKind.District,
                IsActive = () => tool != null && tool.Shown,
                Toggle = () => tool.Show(!tool.Shown),
                Hint = () => tool.CurrentMode switch
                {
                    DistrictTool.Mode.Paint => Translations.T("Hold the left button to paint the district. [ and ] change the brush. Right click to stop."),
                    DistrictTool.Mode.Erase => Translations.T("Hold the left button to take land out of its district. [ and ] change the brush."),
                    _ => Translations.T("Add a district in the panel, then paint it on the map. Click a district on the map to see its figures."),
                },
            });
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the districts hud, beside the district icon. Short text: keep the translation short too
                Id = "districts", Name = "Districts", Icon = IconKind.District,
                IsShown = () => tool != null && tool.Shown,
                Show = shown => tool.Show(shown),
            });

            if (s_Panel == null) BuildPanel();
            DistrictCompareHud.Register(id => s_Tool?.Select(id));
            HudRegistry.Register(new HudPanel { Id = "districts", Root = s_Panel });
            HudRegistry.Register(new HudPanel { Id = "districts.labels", Root = s_Labels });
        }

        /// <summary>The panel and the names layer, made once (the HUD may register its tools again).</summary>
        static void BuildPanel()
        {
            // TRANSLATORS: A text in the districts hud, beside the district icon. Short text: keep the translation short too
            // The Places manager (#457): a frame in the Manage slot, open while the districts are shown on the map (#456).
            s_Frame = new PanelFrame("planning.districts", HudSlot.Manage, IconKind.District, "Districts");
            s_Frame.SetHelp();
            s_Panel = s_Frame.Root;
            s_Panel.AddToClassList("os-districts");
            // TRANSLATORS: A button label in the districts hud, beside the statistics icon. Short text: keep the translation short too
            s_Frame.Tools.Add(Ui.IconButton(IconKind.Statistics, "Compare districts", () =>
            {
                s_Comparing = true; // the comparison takes the slot; the districts' tool stays on
                DistrictCompareHud.Toggle();
            }, "os-frame-button"));
            s_Frame.Closed += () =>
            {
                if (s_Comparing)
                {
                    s_Comparing = false;
                    return;
                }

                if (s_Tool != null && s_Tool.Shown) s_Tool.Show(false); // closed by its button, Esc or another manager
            };
            // M12 w4 M: the Places manager's tabs, Districts and Territory (#490); the districts' page is kept and put back.
            var districtsPage = Ui.Box("os-col");
            s_Body = Ui.Box("os-col");
            districtsPage.Add(s_Body);
            s_Stats = Ui.Box("os-col");
            districtsPage.Add(s_Stats);
            s_Message = Ui.Raw(string.Empty, "os-note");
            s_Message.SetShown(false);
            districtsPage.Add(s_Message);
            districtsPage.Add(MapLegend.HelpLine("districts"));
            // TRANSLATORS: "Districts": A name or label in the districts hud. Short text: keep the translation short too | "Territory": A name or label in the districts hud. Short text: keep the translation short too
            s_Frame.SetTabs(new[] { (false, Translations.Mark("Districts")), (true, Translations.Mark("Territory")) }, false, (territory, page) =>
            {
                if (territory) TerritoryView.Build(page);
                else page.Add(districtsPage);
            });
            s_Panel.schedule.Execute(Refresh).Every(250);

            s_Labels = Ui.Box("os-district-labels");
            s_Labels.pickingMode = PickingMode.Ignore;
            s_Labels.style.position = Position.Absolute;
            s_Labels.style.left = s_Labels.style.top = s_Labels.style.right = s_Labels.style.bottom = 0;
            // Under the toolbar and the panels.
            s_Labels.RegisterCallback<AttachToPanelEvent>(_ => s_Labels.schedule.Execute(() => s_Labels.SendToBack()));
            s_Labels.schedule.Execute(PlaceLabels).Every(0);
        }

        static bool May => GovernanceSession.LocalMay(Permissions.PlanningDistricts);

        static void Refresh()
        {
            bool shown = Shown;
            if (shown && !s_Frame.IsOpen && !DistrictCompareHud.IsOpen) s_Frame.Open();
            else if (!shown && s_Frame.IsOpen) s_Frame.Close();
            bool names = shown || (NamesLayer && MapSession.HasMap && s_Tool != null);
            s_Labels.SetShown(names);
            if (!shown)
            {
                if (names) RefreshNamesLayer();
                return;
            }

            TerrainMap map = MapSession.Current;
            DistrictSet districts = map.Districts;

            // A district just added is picked, so it can be painted straight away.
            // In a session the copy that applied carries the result (issue #544).
            CreateDistrictCommand created = SentCommands.Result(s_PendingCreate);
            if (created != null && created.Result != DistrictEdit.Unknown)
            {
                if (created.Result == DistrictEdit.Ok) s_Tool.Select(created.Created);
                else Say(Refusal(created.Result));
                s_PendingCreate = null;
            }

            bool may = May;
            uint parking = Zones?.Revision ?? 0;
            uint focus = DistrictFocusHud.Stamp; // what each specialises in, and the proposals for it (#751)
            if (s_BuiltFor != map || s_BuiltNames != districts.Revision || s_BuiltSelected != s_Tool.Selected || s_BuiltMay != may || s_BuiltParking != parking
                || s_BuiltFocus != focus)
            {
                s_BuiltFocus = focus;
                s_BuiltParking = parking;
                s_BuiltFor = map;
                s_BuiltNames = districts.Revision;
                s_BuiltSelected = s_Tool.Selected;
                s_BuiltMay = may;
                Build(map, districts, may);
                s_BuiltCells = uint.MaxValue;
                s_StatsAt = float.MinValue;
            }

            foreach (VisualElement mode in s_Body.Query(className: "os-district-mode").ToList())
            {
                mode.SetSelected(mode.userData is DistrictTool.Mode m && s_Tool.CurrentMode == m);
            }

            if (s_BuiltCells != map.DistrictCells.Revision || s_LabelsFocus != PolicySession.Book.Revision)
            {
                s_BuiltCells = map.DistrictCells.Revision;
                BuildLabels(map);
            }

            if (Time.realtimeSinceStartup - s_StatsAt > StatsEverySeconds)
            {
                s_StatsAt = Time.realtimeSinceStartup;
                FillStats(map);
            }
        }

        /// <summary>The names layer on its own (no district map up): the labels, made again when the districts change.</summary>
        static void RefreshNamesLayer()
        {
            TerrainMap map = MapSession.Current;
            if (s_NamesFor == map && s_NamesRevision == map.Districts.Revision && s_NamesCells == map.DistrictCells.Revision
                && s_LabelsFocus == PolicySession.Book.Revision) return;
            s_NamesFor = map;
            s_NamesRevision = map.Districts.Revision;
            s_NamesCells = map.DistrictCells.Revision;
            BuildLabels(map);
            s_BuiltCells = uint.MaxValue; // the district map, when it comes up, makes them again
        }

        static void Build(TerrainMap map, DistrictSet districts, bool may)
        {
            s_Body.Clear();

            // The list: a row per district, its colour and name; a click picks it.
            var list = Ui.Box("os-col");
            foreach (District d in districts.All)
            {
                byte id = d.Id;
                var row = new Button(() => s_Tool.Select(s_Tool.Selected == id ? DistrictSet.None : id));
                row.AddToClassList("os-legend-row");
                row.AddToClassList("os-legend-pickable");
                var swatch = Ui.Box("os-legend-swatch");
                swatch.style.backgroundColor = ToColor(d.Colour);
                row.Add(swatch);
                row.Add(Ui.Raw(d.Name, "os-legend-name"));
                row.SetSelected(s_Tool.Selected == id);
                list.Add(row);
            }

            if (districts.Count == 0)
            {
                list.Add(Ui.Text("No districts yet.", "os-note"));
            }

            s_Body.Add(list);

            // A new district.
            var add = Ui.Box("os-row", "os-district-row");
            s_NewName = new TextField { value = string.Empty, maxLength = DistrictSet.MaxNameLength };
            s_NewName.AddToClassList("os-grow");
            Ui.LocaliseTooltip(s_NewName, "Name of the new district");
            add.Add(s_NewName);
            add.Add(Ui.IconButton(IconKind.Plus, "Add a district", Create));
            add.SetEnabled(may);
            s_Body.Add(add);

            District picked = districts.Find(s_Tool.Selected);
            if (picked == null)
            {
                s_Rename = null;
                return;
            }

            // The district picked: rename, colour, delivery window, paint, erase, delete.
            byte selected = picked.Id;
            var rename = Ui.Box("os-row", "os-district-row");
            s_Rename = new TextField { value = picked.Name, maxLength = DistrictSet.MaxNameLength };
            s_Rename.AddToClassList("os-grow");
            Ui.LocaliseTooltip(s_Rename, "Name of the district");
            rename.Add(s_Rename);
            // TRANSLATORS: A button label in the districts hud, beside the tag icon. Short text: keep the translation short too
            rename.Add(Ui.IconButton(IconKind.Tag, "Rename", () =>
            {
                var command = new RenameDistrictCommand(selected, s_Rename.value);
                DistrictEdit check = districts.CheckName(s_Rename.value, selected);
                if (check != DistrictEdit.Ok) { Say(Refusal(check)); return; }
                Say(null);
                CommandQueue.Enqueue(command);
            }));
            rename.SetEnabled(may);
            s_Body.Add(rename);

            var colours = Ui.Box("os-row", "os-district-row", "os-wrap-items");
            foreach (uint colour in DistrictSet.Palette)
            {
                uint c = colour;
                var swatch = new Button(() => CommandQueue.Enqueue(new SetDistrictColourCommand(selected, c)));
                swatch.AddToClassList("os-district-colour");
                swatch.style.backgroundColor = ToColor(c);
                swatch.SetSelected(picked.Colour == c);
                Ui.LocaliseTooltip(swatch, "Colour on the map");
                colours.Add(swatch);
            }

            colours.SetEnabled(may);
            s_Body.Add(colours);

            // What it specialises in (issue #751).
            DistrictFocusHud.Add(s_Body, picked, map);

            // Its delivery window (issue #182): lorries load and unload in it only at the ruleset's hours, or at any time.
            var window = Ui.Box("os-row", "os-district-row");
            bool limited = picked.LorryWindow.Limited;
            window.Add(Ui.Raw(limited
                // TRANSLATORS: A text in the districts hud (element os-note). {0} is the to string
                ? Translations.T("Lorries load and unload here {0} only", picked.LorryWindow.ToString())
                : Translations.T("Lorries load and unload here at any time"), "os-note", "os-grow"));
            window.Add(limited
                ? Ui.IconButton(IconKind.Clock, "Let lorries load and unload at any time", () => CommandQueue.Enqueue(new SetDistrictDeliveryWindowCommand(selected, false)))
                : Ui.IconButton(IconKind.Clock, "Keep lorries to a delivery window (vans may come at any time)", () => CommandQueue.Enqueue(new SetDistrictDeliveryWindowCommand(selected, true))));
            window.SetEnabled(may);
            s_Body.Add(window);

            AddParkingRules(selected);

            var tools = Ui.Box("os-row", "os-district-row");
            Button paint = Ui.IconButton(IconKind.Paint, "Paint the district on the map", () => s_Tool.Toggle(DistrictTool.Mode.Paint), "os-district-mode");
            paint.userData = DistrictTool.Mode.Paint;
            tools.Add(paint);
            Button erase = Ui.IconButton(IconKind.Remove, "Take land out of its district", () => s_Tool.Toggle(DistrictTool.Mode.Erase), "os-district-mode");
            erase.userData = DistrictTool.Mode.Erase;
            tools.Add(erase);
            // TRANSLATORS: A button label in the districts hud, beside the minus icon
            tools.Add(Ui.IconButton(IconKind.Minus, "Smaller brush ([)", () => s_Tool.ResizeBrush(false)));
            // TRANSLATORS: A button label in the districts hud, beside the plus icon
            tools.Add(Ui.IconButton(IconKind.Plus, "Larger brush (])", () => s_Tool.ResizeBrush(true)));
            tools.Add(Ui.Box("os-grow"));
            tools.Add(Ui.IconButton(IconKind.Demolish, "Delete the district (its land is then in none)", () =>
            {
                s_Tool.SetMode(DistrictTool.Mode.None);
                CommandQueue.Enqueue(new DeleteDistrictCommand(selected));
            }));
            tools.SetEnabled(may);
            s_Body.Add(tools);

            if (!may)
            {
                s_Body.Add(Ui.Text("Changing districts needs the planning office's permission.", "os-note"));
            }
        }

        /// <summary>Parking rules on the kerbs (issue #183), by the transport system's zones; null without one.</summary>
        static Core.Transport.ParkingZoneSet Zones =>
            Simulation.Transport.TransportSystem.Of(World.DefaultGameObjectInjectionWorld)?.Parking?.Zones;

        /// <summary>Charges a district's kerbs may be given in turn, cents an hour: the city's, free, then €1 to €3.</summary>
        static readonly long[] s_Charges = { Core.Transport.ParkingZoneRules.CityFee, 0, 100, 200, 300 };

        /// <summary>Time limits in turn, minutes: none, 1, 2 and 4 hours.</summary>
        static readonly int[] s_Limits = { 0, 60, 120, 240 };

        /// <summary>A permit's yearly price when a scheme is first turned on, cents (Lisbon's EMEL asks about €12 to €30 for a first car).</summary>
        const long DefaultPermitCents = 3_000;

        static int Next(long[] values, long now) { int i = System.Array.IndexOf(values, now); return (i + 1) % values.Length; }

        /// <summary>
        /// The district's on-street parking rules (issue #183): what its kerbs charge, how long a car may stay and
        /// whether residents have permits; each button steps to the next choice. Needs <c>roads.traffic</c>.
        /// </summary>
        static void AddParkingRules(byte selected)
        {
            Core.Transport.ParkingZoneSet zones = Zones;
            if (zones == null)
            {
                return;
            }

            Core.Transport.ParkingZoneRules r = zones.Of(selected);
            string fee = r.FeePerHourCents == Core.Transport.ParkingZoneRules.CityFee ? Translations.T("the city's charge")
                // TRANSLATORS: A text in the districts hud. Short text: keep the translation short too
                : r.FeePerHourCents == 0 ? Translations.T("free")
                // TRANSLATORS: A text in the districts hud. {0} is an amount of money
                : Translations.T("{0} an hour", DisplayUnits.Money(r.FeePerHourCents / 100.0));
            // TRANSLATORS: A text in the districts hud. {0} is the max stay minutes
            string limit = r.MaxStayMinutes > 0 ? Translations.T("{0} min at most", r.MaxStayMinutes) : Translations.T("no time limit");
            string permits = r.Permits switch
            {
                // TRANSLATORS: A text in the districts hud. {0} is an amount of money
                Core.Transport.ParkingPermits.ResidentsExempt => Translations.T("residents park free with a permit ({0} a year)", DisplayUnits.Money(r.PermitCentsPerYear / 100.0)),
                // TRANSLATORS: A text in the districts hud. {0} is an amount of money
                Core.Transport.ParkingPermits.ResidentsOnly => Translations.T("residents only, with a permit ({0} a year)", DisplayUnits.Money(r.PermitCentsPerYear / 100.0)),
                _ => Translations.T("no residents' permits"),
            };

            var row = Ui.Box("os-row", "os-district-row");
            // TRANSLATORS: A text in the districts hud (element os-note). {0} is the fee; {1} is the limit; {2} is the permits
            row.Add(Ui.Raw(Translations.T("Kerb parking: {0} · {1} · {2}", fee, limit, permits), "os-note", "os-grow"));
            long permitPrice = r.PermitCentsPerYear > 0 ? r.PermitCentsPerYear : DefaultPermitCents;
            // TRANSLATORS: A button label in the districts hud, beside the money icon. {0} is an amount of money; {1} is an amount of money; {2} is an amount of money
            row.Add(Ui.IconButton(IconKind.Money, Translations.T("Change what the kerbs charge (the city's, free, {0}, {1}, {2} an hour)",
                DisplayUnits.Money(1), DisplayUnits.Money(2), DisplayUnits.Money(3)), () =>
                Enqueue(selected, new Core.Transport.ParkingZoneRules(s_Charges[Next(s_Charges, r.FeePerHourCents)], r.MaxStayMinutes, r.Permits, r.PermitCentsPerYear, r.Motorcycles, r.MotorcyclesFree))));
            row.Add(Ui.IconButton(IconKind.Clock, "Change the time limit on the kerbs (none, 1, 2 or 4 hours)", () =>
            {
                int i = System.Array.IndexOf(s_Limits, r.MaxStayMinutes);
                Enqueue(selected, new Core.Transport.ParkingZoneRules(r.FeePerHourCents, s_Limits[(i + 1) % s_Limits.Length], r.Permits, r.PermitCentsPerYear, r.Motorcycles, r.MotorcyclesFree));
            }));
            row.Add(Ui.IconButton(IconKind.Person, "Change the residents' permits (none, residents park free, residents only)", () =>
            {
                var next = (Core.Transport.ParkingPermits)(((int)r.Permits + 1) % 3);
                Enqueue(selected, new Core.Transport.ParkingZoneRules(r.FeePerHourCents, r.MaxStayMinutes, next, permitPrice, r.Motorcycles, r.MotorcyclesFree));
            }));
            row.SetEnabled(GovernanceSession.LocalMay(Permissions.RoadsTraffic));
            s_Body.Add(row);
            AddMotorcycleParking(selected, r);
        }

        /// <summary>
        /// Where motorcycles may park in the district and whether they pay (issue #935), as pictures: the region's rule,
        /// their own bays only, car bays too, wide pavements too; the coins are lit while they pay their share.
        /// </summary>
        static void AddMotorcycleParking(byte selected, Core.Transport.ParkingZoneRules r)
        {
            var row = Ui.Box("os-row", "os-lane-row");
            var lead = new Icon("motorbike").Classes("os-lead");
            Ui.LocaliseTooltip(lead, Translations.Mark("Where motorcycles park in this district"));
            row.Add(lead);
            void Rule(string icon, [Localised] string name, Core.Traffic.MotorcycleParking rule) =>
                row.Add(LaneEditorHud.LaneButton(icon, name, r.Motorcycles == rule, true, () => Enqueue(selected, r.WithMotorcycles(rule, r.MotorcyclesFree))));
            Rule("undo-2", Translations.Mark("Motorcycles park where they usually do in this region"), Core.Traffic.MotorcycleParking.Region);
            Rule("motorbike", Translations.Mark("Motorcycles park in motorcycle bays only"), Core.Traffic.MotorcycleParking.BaysOnly);
            Rule("square-parking", Translations.Mark("Motorcycles also park in car bays, several to a bay"), Core.Traffic.MotorcycleParking.CarBays);
            Rule("footprints", Translations.Mark("Motorcycles also park on wide pavements"), Core.Traffic.MotorcycleParking.Pavements);
            row.Add(Ui.Box("os-lane-gap"));
            row.Add(LaneEditorHud.LaneButton("coins", Translations.Mark("Motorcycles pay their share of a bay's charge"), !r.MotorcyclesFree, true,
                () => Enqueue(selected, r.WithMotorcycles(r.Motorcycles, !r.MotorcyclesFree))));
            row.SetEnabled(GovernanceSession.LocalMay(Permissions.RoadsTraffic));
            s_Body.Add(row);
        }

        static void Enqueue(byte district, Core.Transport.ParkingZoneRules rules)
        {
            string check = rules.Check();
            if (check != null) { Say(Translations.T(check)); return; }
            Say(null);
            CommandQueue.Enqueue(new SetDistrictParkingCommand(district, rules));
        }

        static void Create()
        {
            DistrictSet districts = MapSession.Current.Districts;
            string name = s_NewName.value;
            if (string.IsNullOrWhiteSpace(name))
            {
                // No name given: "District N", the first N no district has.
                int n = districts.Count + 1;
                do
                {
                    // TRANSLATORS: A text in the districts hud. {0} is a value
                    name = Translations.T("District {0}", n++);
                }
                while (districts.CheckName(name) == DistrictEdit.NameTaken && n <= DistrictSet.MaxDistricts + 1);
            }

            DistrictEdit check = districts.CheckName(name);
            if (check == DistrictEdit.Ok && districts.NextId() == DistrictSet.None) check = DistrictEdit.Full;
            if (check != DistrictEdit.Ok) { Say(Refusal(check)); return; }
            Say(null);
            s_PendingCreate = new CreateDistrictCommand(name);
            SentCommands.Send(s_PendingCreate);
        }

        static string Refusal(DistrictEdit edit) => edit switch
        {
            DistrictEdit.EmptyName => Translations.T("A district needs a name."),
            DistrictEdit.NameTaken => Translations.T("Another district already has this name."),
            DistrictEdit.Full => Translations.T("The map has as many districts as it can hold."),
            DistrictEdit.Unknown => Translations.T("That district no longer exists."),
            _ => null,
        };

        static void Say(string message)
        {
            s_Message.text = message ?? string.Empty;
            s_Message.SetShown(!string.IsNullOrEmpty(message));
        }

        // ---------- Statistics ----------

        static void FillStats(TerrainMap map)
        {
            s_Stats.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;

            DistrictTally tally = DistrictLayer.Count(world.EntityManager, map);
            foreach (HomeStandardSpot s in HomeStandardOverlay.Current(world.EntityManager).Spots)
            {
                tally.AddHomeStandard(DistrictLayer.At(map, new float2(s.X, s.Z)), s.Homes, (int)s.Level);
            }

            float cellArea = map.DistrictCells.CellSize * map.DistrictCells.CellSize;
            District picked = map.Districts.Find(s_Tool.Selected);
            if (picked != null)
            {
                s_Stats.Add(Ui.Raw(picked.Name, "os-district-heading"));
                AddFigures(tally[picked.Id], cellArea, true);
                double share = tally.ResidentShare(picked.Id);
                if (tally.Total.Residents > 0)
                {
                    // TRANSLATORS: A text in the districts hud (element os-note). {0} is a percentage
                    s_Stats.Add(Ui.Raw(Translations.T("{0} of the municipality's residents.", DisplayUnits.Permille((int)math.round(share * 1000))), "os-note"));
                }
            }

            s_Stats.Add(Ui.Text("The whole municipality", "os-district-heading"));
            AddFigures(tally.Total, cellArea, false);
            DistrictFigures outside = tally[DistrictSet.None];
            if (map.Districts.Count > 0 && outside.Residents + outside.Buildings > 0)
            {
                // TRANSLATORS: A text in the districts hud (element os-note). {0} is a number; {1} is a number
                s_Stats.Add(Ui.Raw(Translations.T("Outside any district: {0} residents, {1} buildings.",
                    DisplayUnits.Count(outside.Residents), DisplayUnits.Count(outside.Buildings)), "os-note"));
            }
        }

        static void AddFigures(DistrictFigures f, float cellArea, bool withArea)
        {
            var row = Ui.Box("os-row", "os-wrap-items");
            // TRANSLATORS: A text in the districts hud, beside the person icon. Short text: keep the translation short too
            DistrictStatTile(row, IconKind.Person, DisplayUnits.Count(f.Residents), "Residents");
            // TRANSLATORS: A text in the districts hud, beside the home icon. Short text: keep the translation short too
            DistrictStatTile(row, IconKind.Home, DisplayUnits.Count(f.Households), "Households");
            // TRANSLATORS: A text in the districts hud, beside the flats icon. Short text: keep the translation short too
            DistrictStatTile(row, IconKind.Flats, DisplayUnits.Count(f.Homes), "Homes");
            // TRANSLATORS: A text in the districts hud: how well homes are served, on average, out of 5. Short text: keep the translation short too
            if (f.StandardHomes > 0) DistrictStatTile(row, IconKind.Trophy, HomeStandardOverlay.MeanText(f.HomeStandard), "Home standard");
            // TRANSLATORS: A text in the districts hud, beside the jobs icon. Short text: keep the translation short too
            DistrictStatTile(row, IconKind.Jobs, DisplayUnits.Count(f.Jobs), "Jobs");
            // TRANSLATORS: A text in the districts hud, beside the building icon. Short text: keep the translation short too
            DistrictStatTile(row, IconKind.Building, DisplayUnits.Count(f.Buildings), "Buildings");
            // TRANSLATORS: A text in the districts hud, beside the construction icon. Short text: keep the translation short too
            if (f.BuildingSites > 0) DistrictStatTile(row, IconKind.Construction, DisplayUnits.Count(f.BuildingSites), "Being built");
            // TRANSLATORS: A text in the districts hud, beside the ruler icon. Short text: keep the translation short too
            if (withArea) DistrictStatTile(row, IconKind.Ruler, DisplayUnits.Area(f.Cells * (double)cellArea), "Area");
            s_Stats.Add(row);
        }

        static void DistrictStatTile(VisualElement row, IconKind icon, string value, [Localised] string tooltip)
        {
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(icon));
            stat.Add(Ui.Raw(value, "os-stat-value"));
            Ui.LocaliseTooltip(stat, tooltip);
            row.Add(stat);
        }

        // ---------- Names on the map ----------

        static void BuildLabels(TerrainMap map)
        {
            s_Labels.Clear();
            s_LabelElements.Clear();
            s_LabelAt.Clear();
            s_LabelsFocus = PolicySession.Book.Revision;
            foreach (KeyValuePair<byte, DistrictLayer.Shape> e in DistrictLayer.Shapes(map.DistrictCells))
            {
                District d = map.Districts.Find(e.Key);
                if (d == null) continue;
                // The name, after the picture of what the district specialises in (issue #751).
                var label = Ui.Box("os-row", "os-district-label");
                Icon focus = DistrictFocusHud.Picture(d.Id);
                if (focus != null) label.Add(focus.Classes("os-lead"));
                label.Add(Ui.Raw(d.Name));
                label.pickingMode = PickingMode.Ignore;
                label.style.position = Position.Absolute;
                label.style.borderBottomColor = ToColor(d.Colour);
                s_Labels.Add(label);
                s_LabelElements.Add((label, d.Id));
                float2 at = e.Value.LabelAt;
                s_LabelAt[d.Id] = new float3(at.x, MapSession.GroundHeight(at.x, at.y) + 4f, at.y);
            }
        }

        static void PlaceLabels()
        {
            if (s_Labels.ClassListContains("os-hidden") || s_LabelElements.Count == 0) return;
            Camera camera = Camera.main;
            if (camera == null || s_Labels.panel == null) return;

            bool inTunnel = OpenSquare.Presentation.Underground.TunnelPresenter.CameraInside;   // they would show through its lining (#1679)
            foreach ((VisualElement label, byte id) in s_LabelElements)
            {
                Vector3 world = s_LabelAt[id];
                Vector3 viewport = camera.WorldToViewportPoint(world);
                bool visible = !inTunnel && viewport.z > 0f && viewport.x > -0.05f && viewport.x < 1.05f && viewport.y > -0.05f && viewport.y < 1.05f;
                label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Vector2 local = s_Labels.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(s_Labels.panel, world, camera));
                float width = label.resolvedStyle.width;
                float height = label.resolvedStyle.height;
                label.style.left = local.x - (float.IsNaN(width) ? 0f : width * 0.5f);
                label.style.top = local.y - (float.IsNaN(height) ? 0f : height * 0.5f);
            }
        }

        static Color ToColor(uint rgb) => UiColours.FromRgb((int)rgb);

#if UNITY_5_3_OR_NEWER
        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Tool = null;
            s_Frame = null;
            s_Panel = s_Body = s_Stats = s_Labels = null;
            s_NewName = s_Rename = null;
            s_Message = null;
            s_LabelElements.Clear();
            s_LabelAt.Clear();
            s_BuiltFor = null;
            NamesLayer = false;
            s_NamesFor = null;
            s_NamesRevision = uint.MaxValue;
            s_NamesCells = uint.MaxValue;
            s_BuiltFocus = uint.MaxValue;
            s_LabelsFocus = uint.MaxValue;
            s_BuiltNames = uint.MaxValue;
            s_BuiltCells = uint.MaxValue;
            s_BuiltSelected = byte.MaxValue;
            s_BuiltMay = false;
            s_StatsAt = float.MinValue;
            s_PendingCreate = null;
        }
#endif
    }
}
