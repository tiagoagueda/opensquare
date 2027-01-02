using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lines and timetables panel (B, or the Buses menu): every public
    /// transport line with how full it runs and how much of its cost the fares
    /// cover; and for the line picked, its vehicle (with what each would need
    /// and cost on this line), buses, shape, operator, timetable period by
    /// period for weekdays, Saturdays and Sundays, its stops, and yesterday's
    /// riders, load, waits and money. Pictograms with numbers; names and
    /// explanations are tooltips. Mode-generic: a line's mode comes from its
    /// vehicle, and the vehicles offered are those of that mode. It reads the
    /// lines and the running service and acts only through commands.
    /// </summary>
    public sealed partial class LinesPanel : MonoBehaviour
    {
        PanelFrame m_Frame;
        VisualElement m_Root;
        VisualElement m_List;
        ScrollView m_Body;
        VisualElement m_Detail;
        VisualElement m_Stats;
        bool m_Open;
        int m_Selected;
        ServiceDay m_Day = ServiceDay.Weekday;
        uint m_ShownVersion = uint.MaxValue;
        int m_ShownRound; // the stops the selected line runs round: they follow the streets (#1321)
        int m_ShownSelected = -1;
        ServiceDay m_ShownDay;
        int m_ShownServiceLines = -1;
        float m_StatsAt;

        /// <summary>Edits waiting for the command to apply (so a second click builds on the first).</summary>
        Timetable m_Pending;
        int m_PendingLine;

        /// <summary>The colour a line with no colour of its own has, by its number, as on a network map.</summary>
        public static Color ColourOf(int number) => ToColor(LineColours.ByNumber(number));

        /// <summary>A line's colour: the one chosen for it, or its number's.</summary>
        public static Color ColourOf(BusLine line) => ToColor(line.ColourRgb);

        static Color ToColor(int rgb)
        {
            (float r, float g, float b) = LineColours.Rgb(rgb);
            return UiColours.FromFloats(r, g, b);
        }

        /// <summary>Pictograms over the stops while the lines overlay is on.</summary>
        VisualElement m_MapLayer;
        readonly List<(VisualElement element, float3 at)> m_MapStops = new List<(VisualElement, float3)>();
        int m_MapStopsBuiltFor = -1;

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<LinesPanel>() != null)
            {
                return;
            }

            new GameObject("Lines UI").AddComponent<LinesPanel>();
        }

        void Start()
        {
            // A frame in the Manage slot (#456, #457): the line chips under its header, the tools beside the pin and close.
            m_Frame = new PanelFrame("transport.lines.panel", HudSlot.Manage, IconKind.BusLine, "Lines and timetables", scroll: false);
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-lines");
            m_Frame.SetRoleNote("transport.lines.panel");
            m_Frame.Closed += () => m_Open = false;
            m_Root = m_Frame.Root;
            m_List = Ui.Box("os-row", "os-lines-list", "os-grow");
            m_Frame.Under.Add(m_List);
            m_Frame.Under.SetShown(true);
            m_Frame.Tools.Add(Ui.IconButton(IconKind.Plus, "New line: click a depot, then the stops in order, then Enter", NewLine, "os-frame-button"));
            m_Frame.Tools.Add(Ui.IconButton(IconKind.Transport, "Fleet: vehicles by type, to buy and sell (again for the lines)", ToggleFleet, "os-frame-button"));
            m_Frame.Tools.Add(Ui.IconButton(IconKind.Ticket, "Fares and fare zones (again for the lines)", ToggleFares, "os-frame-button"));
            m_Frame.Tools.Add(Ui.IconButton(IconKind.DrawArea, "Robotaxi service areas (again for the lines)", ToggleRobotaxi, "os-frame-button"));
            m_Frame.Tools.Add(NetworkDiagramPanel.OpenButton()); // the network as a metro map (#675)
            m_Body = new ScrollView(ScrollViewMode.Vertical);
            m_Body.AddToClassList("os-grow");
            m_Frame.Body.Add(m_Body);
            m_Detail = Ui.Box("os-col");
            m_Body.Add(m_Detail);

            // The lines overlay: the lines drawn over the city, a pictogram on each stop.
            if (GetComponent<LineMapView>() == null) gameObject.AddComponent<LineMapView>();
            ShowSteepStreets(); // #1339
            m_MapLayer = Ui.Box("os-lines-map");
            m_MapLayer.pickingMode = PickingMode.Ignore;
            m_MapLayer.style.position = Position.Absolute;
            m_MapLayer.style.left = m_MapLayer.style.top = m_MapLayer.style.right = m_MapLayer.style.bottom = 0;
            // Under the toolbar and the panels.
            m_MapLayer.RegisterCallback<AttachToPanelEvent>(_ => m_MapLayer.schedule.Execute(() => m_MapLayer.SendToBack()));
            Register();
        }

        void Register()
        {
            HudRegistry.Register(new HudPanel { Id = "transit.lines.map", Root = m_MapLayer });
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A name or label in the lines panel, beside the bus line icon. Short text: keep the translation short too
                Id = "transit.lines", Name = Translations.Mark("Transit lines"), Icon = IconKind.BusLine,
                IsShown = () => LineMapView.Shown,
                Show = shown => LineMapView.Shown = shown,
            });
            HudRegistry.Register(new HudPanel { Id = "transit.lines", Root = m_Root });

            // TRANSLATORS: A map lens title in the lines panel, beside the bus line icon. Short text: keep the translation short too
            // The lines overlay's key: its title and the line on how to improve it (issue #685).
            var key = new MapLegend(IconKind.BusLine, "Transit lines", () => LineMapView.Shown = false, lens: "transit-lines");
            key.Root.SetShown(false);
            HudRegistry.Register(new HudPanel { Id = "transit.lines.key", Root = key.Root });
            key.Root.schedule.Execute(() => key.Root.SetShown(LineMapView.Shown)).Every(250);
            RidershipKey(key);
            HudRegistry.Register(new HudTool
            {
                Id = "transport.lines.panel", Group = "Buses", Order = 41, Name = Translations.Mark("Lines and timetables"), Icon = IconKind.Calendar, Key = "B",
                Feature = Core.Rules.Features.Bus,
                IsActive = () => m_Open,
                Toggle = () => SetOpen(!m_Open),
                Hint = () => null,
            });
        }

        void SetOpen(bool open)
        {
            m_Open = open;
            if (open) m_Frame.Open();
            else m_Frame.Close();
            m_ShownVersion = uint.MaxValue;
        }

        void NewLine()
        {
            TransportTool tool = FindAnyObjectByType<TransportTool>();
            if (tool != null && !tool.Is(TransportTool.Mode.Line))
            {
                tool.SelectLine();
            }
        }

        void Update()
        {
            if (m_Root == null)
            {
                return;
            }

            if (!HudRegistry.Panels.Any(p => p.Id == "transit.lines"))
            {
                Register();
            }

            ShowWantedLine();

            Keyboard k = Keyboard.current;
            if (k != null && !ToolCoordinator.TextInputActive && !GameConsole.OwnsKeyboard && !RoadTool.DrawingRoad && KeyInput.Pressed(KeyIds.Lines, k))
            {
                SetOpen(!m_Open);
            }

            UpdateMap();

            if (!m_Open || !TryWorld(out EntityManager em, out BusService service))
            {
                return;
            }

            uint version = TransportEditor.Version(em);
            int serviceLines = service?.Lines.Count ?? 0;
            int round = BusService.LegLayoutOf(service?.LineByNumber(m_Selected));
            bool faresChanged = FaresChanged(em);
            bool monorailsChanged = MonorailsChanged(em); // monorails in the panel (issue #569)
            bool renewalsChanged = RenewalsChanged(); // auto-replace of worn vehicles (issue #719)
            bool othersChanged = OthersChanged(em); // ferries, cable cars, funiculars and helicopters (#613)
            bool fleetChanged = FleetChanged();
            bool standingChanged = StandingChanged(service); // no power, or cut (#1338, #1339)
            bool robotaxiChanged = RobotaxiChanged(); // robotaxi service areas (#592)
            bool fareCheckChanged = !FareCheckOf(service).Equals(m_ShownFareCheck); // evasion, once the lines run with a station's new staff (#1549)
            if (version != m_ShownVersion || m_Selected != m_ShownSelected || m_Day != m_ShownDay || serviceLines != m_ShownServiceLines || round != m_ShownRound || faresChanged || monorailsChanged || renewalsChanged
                || othersChanged || fleetChanged || robotaxiChanged || fareCheckChanged || standingChanged)
            {
                if (version != m_ShownVersion)
                {
                    m_Pending = null;
                }

                m_ShownVersion = version;
                m_ShownSelected = m_Selected;
                m_ShownDay = m_Day;
                m_ShownServiceLines = serviceLines;
                Build(em, service);
                m_ShownRound = BusService.LegLayoutOf(service?.LineByNumber(m_Selected));
                m_ShownFareCheck = FareCheckOf(service);
                m_StatsAt = 0f;
            }

            if (Time.unscaledTime >= m_StatsAt)
            {
                m_StatsAt = Time.unscaledTime + 1f;
                RefreshStats(em, service);
            }
        }

        static bool TryWorld(out EntityManager em, out BusService service)
        {
            em = default;
            service = null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            em = world.EntityManager;
            service = TransportSystem.Of(world)?.Buses;
            return true;
        }

        /// <summary>A line as the panel needs it.</summary>
        sealed class LineInfo
        {
            public Entity Entity;
            public BusLine Line;

            /// <summary>The name the player gave it (issue #721), empty for none.</summary>
            public string Name;
            public TransitVehicleType Type;
            public TransitMode Mode;
            public Timetable Timetable;
            public BusService.Line Running;
            public LineGeometry Geometry;
            public List<float3> Stops = new List<float3>();

            /// <summary>What each stop is, in calling order (#933: whose platform takes the trains).</summary>
            public List<TransportFacilityType> Stations = new List<TransportFacilityType>();

            /// <summary>Its mixed fleet (#190): the other types it runs and how many.</summary>
            public List<(string type, int count)> Mix;

            /// <summary>Train lines: the longest train it takes, and the stop and platform that set it (#1392); unlimited for others.</summary>
            public LineTrainLimit Limit = LineTrainLimit.Unlimited;
        }

        static LineInfo Read(EntityManager em, BusService service, Entity e, BusLine line)
        {
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            var info = new LineInfo
            {
                Entity = e,
                Line = line,
                Name = TransitLineNames.Get(em, e),
                Type = TransitVehicleCatalog.Type(line.VehicleTypeId) ?? TransitVehicleCatalog.DefaultFor(TransitMode.Bus),
                Timetable = TransportEditor.TimetableOf(em, e, line),
                Running = service?.LineByNumber(line.Number),
                Mix = TransportEditor.MixOf(em, e),
            };
            info.Mode = info.Type.Mode;
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
            {
                if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop))
                {
                    info.Stops.Add(em.GetComponentData<TransportFacility>(s.Stop).Position);
                    info.Stations.Add(TransportCatalog.Type(em.GetComponentData<TransportFacility>(s.Stop).Type.ToString()));
                }
                else if (OpenSquare.Simulation.Stations.LinePlatforms.PositionOf(em, s.Stop, out float3 station))
                {
                    info.Stops.Add(station); // a drawn station (#1392): its platforms' lengths are in Limit
                    info.Stations.Add(null);
                }
            }

            // The longest train the line takes and the platform that sets it (#1346, #1392).
            if (TrainRoutes.KindOf(info.Mode) != null) info.Limit = OpenSquare.Simulation.Stations.LinePlatforms.Limit(em, e);

            if (info.Running != null && info.Running.LegMetres.Count > 0)
            {
                info.Geometry = info.Running.RoundGeometry;
            }
            else
            {
                // Not running yet: from the stops, as the service would plan it.
                double metres = 0;
                int n = info.Stops.Count;
                bool loop = line.Shape == (byte)LineShape.Loop && !line.LeavesMap;
                for (int i = 0; i + 1 < n; i++) metres += math.distance(info.Stops[i].xz, info.Stops[i + 1].xz);
                if (line.IsThrough)
                {
                    // From edge to edge, by its stops or straight (#1414).
                    metres += n > 0 ? math.distance(line.NearAt, info.Stops[0].xz) + math.distance(info.Stops[n - 1].xz, line.OutsideAt) : math.distance(line.NearAt, line.OutsideAt);
                    n += 2;
                }
                else if (line.LeavesMap && n > 0)
                {
                    metres += math.distance(info.Stops[n - 1].xz, line.OutsideAt); // out to the map edge, its far terminus
                    n++;
                }

                metres = loop && n > 1 ? metres + math.distance(info.Stops[n - 1].xz, info.Stops[0].xz) : metres * 2;
                int calls = loop ? n : Math.Max(1, 2 * n - 2);
                info.Geometry = LineGeometry.FromStraightLine(info.Mode, metres, calls, loop ? 1 : 2, BusService.RunningSpeed, BusService.StreetDetour, line.OutsideKm, line.NearKm);
            }

            info.Geometry.Fare = LineFares.Get(em, e); // its planned stops by its fare check (#1556)
            return info;
        }

        // ---------- Building ----------

        void Build(EntityManager em, BusService service)
        {
            m_List.Clear();
            m_Detail.Clear();
            m_Stats = null;
            if (m_ShowFares)
            {
                BuildFares(em, service);
                return;
            }

            if (m_ShowFleet)
            {
                BuildFleet();
                return;
            }

            if (m_ShowRobotaxi)
            {
                BuildRobotaxi();
                return;
            }

            List<(Entity e, BusLine line)> lines = TransportEditor.Lines(em);
            lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
            int monorails = AddMonorailChips(em);
            List<OtherLine> others = AddOtherChips(em);
            if (lines.Count == 0)
            {
                if (monorails == 0 && m_Other == null && others.Count > 0) m_Other = (others[0].Kind, others[0].Number);
                if (BuildOtherDetail(em)) return;
                if (monorails > 0 && m_SelectedMonorail == 0) m_SelectedMonorail = MonorailEditor.Lines(em).Min(l => l.line.Number);
                if (monorails == 0 || !BuildMonorailDetail(em))
                {
                    m_Detail.Add(Ui.Text("No lines yet. Build a depot and stops, then draw a line with the plus button.", "os-note"));
                }

                return;
            }

            if (!lines.Exists(l => l.line.Number == m_Selected))
            {
                m_Selected = lines[0].line.Number;
                m_ShownSelected = m_Selected;
            }

            LineInfo selected = null;
            foreach ((Entity e, BusLine line) in lines)
            {
                LineInfo info = Read(em, service, e, line);
                m_List.Add(LineChip(info));
                if (line.Number == m_Selected)
                {
                    selected = info;
                }
            }

            if (BuildOtherDetail(em) || (m_SelectedMonorail != 0 && BuildMonorailDetail(em)))
            {
                return;
            }

            if (selected != null)
            {
                BuildDetail(selected, service);
            }
        }

        VisualElement LineChip(LineInfo info)
        {
            int number = info.Line.Number;
            var chip = new Button(() =>
            {
                m_Selected = number;
                m_SelectedMonorail = 0;
                m_Other = null;
            });
            chip.AddToClassList("os-line-chip");
            chip.SetSelected(number == m_Selected && m_SelectedMonorail == 0 && m_Other == null);
            chip.style.backgroundColor = ColourOf(info.Line);
            chip.Add(new Icon(ModeIcon(info.Type)).Classes("os-icon-sm", "os-lead-sm"));
            chip.Add(Ui.Raw(number.ToString(Translations.Culture), "os-line-chip-number"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the of; {1} is the t
            chip.tooltip = Translations.T("Line {0}: {1}", LineLabels.Of(number.ToString(Translations.Culture), info.Name), Translations.T(info.Type.Name));
            MarkStanding(chip, info);
            return chip;
        }

        /// <summary>A vehicle type's pictogram: its system's (issue #434), an electric bus's the electric one.</summary>
        static IconKind ModeIcon(TransitVehicleType type)
        {
            IconKind icon = TransitSystemIcons.Of(type.Mode);
            return icon == IconKind.Transport && type.IsElectric ? IconKind.Electric : icon;
        }

        /// <summary>A stop's pictogram on the map, by the system of the line calling there (issue #434).</summary>
        static IconKind ModeIcon(TransitMode mode) => TransitSystemIcons.Of(mode);

        void BuildDetail(LineInfo info, BusService service)
        {
            if (BuildStateLineDetail(info)) return;   // the state runs it (#893): asked of the state, not changed here
            int number = info.Line.Number;

            // Identity, shape, operator, close.
            var head = Ui.Box("os-row", "os-lines-section");
            var badge = Ui.Box("os-row", "os-line-badge");
            badge.style.backgroundColor = ColourOf(info.Line);
            badge.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            badge.Add(Ui.Raw(number.ToString(Translations.Culture), "os-line-badge-number"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the number
            badge.tooltip = Translations.T("Line {0}", number);
            head.Add(badge);

            // The line's colour on the map: each click the next of the palette.
            int nextColour = LineColours.Next(info.Line.Colour, number);
            var swatch = new Button(() => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, colour: nextColour)));
            swatch.AddToClassList("os-icon-button");
            swatch.style.backgroundColor = ColourOf(info.Line);
            swatch.Add(new Icon("paintbrush"));
            swatch.tooltip = Translations.T("Line colour on the map: click for the next one");
            head.Add(swatch);
            bool goods = TransportEditor.IsThroughFreight(info.Line); // #1414: LinesPanel.ThroughLine.cs
            if (!info.Line.IsThrough)
            {
                head.Add(Toggle(IconKind.LineLoop, "Loop: round and round its stops", info.Line.Shape == (byte)LineShape.Loop,
                    () => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, shape: LineShape.Loop))));
                head.Add(Toggle(IconKind.LineTwoWay, "There and back: out through the stops, back the same way", info.Line.Shape == (byte)LineShape.TwoWay,
                    () => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, shape: LineShape.TwoWay))));
            }

            head.Add(Ui.Box("os-lines-gap"));
            foreach (TransitOperator op in TransitRules.Current.Operators)
            {
                // A company on its own account only where it may run this line (#1414).
                if (goods || op.Kind == OperatorKind.Authority ||
                    (op.Kind == OperatorKind.Commercial && info.Line.OperatorId != op.Id && TransportEditor.CommercialReason(op, info.Line.Mode) != null))
                {
                    continue;
                }

                IconKind icon = op.Kind == OperatorKind.Municipal ? IconKind.Politics : op.Kind == OperatorKind.Commercial ? IconKind.Briefcase : op.Contract == ConcessionContract.GrossCost ? IconKind.Handshake : IconKind.Loan;
                string id = op.Id;
                Button b = Toggle(icon, null, info.Line.OperatorId == id, () => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, operatorId: id)));
                // TRANSLATORS: A tooltip in the lines panel. {0} is the t
                b.tooltip = Translations.T("Run by: {0}", Translations.T(op.Name));
                string refusal = TransportEditor.OperatorReason(id);
                int price = Simulation.Economy.CompanyBooks.PriceBp(id);
                b.SetEnabled(refusal == null || info.Line.OperatorId == id);
                if (refusal != null) b.tooltip += "\n" + Translations.T(refusal);
                // TRANSLATORS: A line of a tooltip on an operator that went insolvent before. {0} is a percentage
                else if (price > 10_000) b.tooltip += "\n" + Translations.T("Asks {0} more since its insolvency", DisplayUnits.Permille((price - 10_000) / 10));
                head.Add(b);
            }

            head.Add(Ui.Box("os-grow"));
            head.Add(Ui.IconButton(IconKind.Remove, "Close this line", () => CommandQueue.Enqueue(new RemoveBusLineCommand(number))));
            m_Detail.Add(head);
            BuildNameAndColour(NamedLineKind.Transit, number, info.Name, info.Line.ColourRgb,
                colour => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, colour: colour)));

            // A line its depot cannot reach every stop of runs nothing: say which leg is cut.
            if (info.Running?.CutReason != null)
            {
                VisualElement cutCard = CutCard(info.Running);
                bool fromAnother = false;
                if (TryWorld(out EntityManager cutEm, out _) && TransportSystem.Of(cutEm.World) is TransportSystem cutTransport && cutTransport.SplitReason(number, out fromAnother) == null) // #1816
                {
                    cutCard.Add(Ui.IconButton(IconKind.Split, TransportSystem.SplitLabel(fromAnother), () => CommandQueue.Enqueue(new SplitBusLineCommand(number))));
                }

                m_Detail.Add(cutCard);
            }

            AddStanding(info); // #1338, #1339
            if (goods)
            {
                BuildGoodsLine(info);
                return;
            }

            // A hauled train's locomotive cannot run round at a terminus on single track (#592): it waits there longer.
            if (info.Running?.RunRoundWarning() is string noLoop)
            {
                var warn = Ui.Box("os-row", "os-lines-section", "os-lines-warn");
                warn.Add(new Icon(IconKind.Warning).Classes("os-lead-sm"));
                warn.Add(Ui.Raw(noLoop));
                warn.tooltip = BusService.Line.RunRoundWarningTip();
                m_Detail.Add(warn);
            }

            // Trains a tunnel on the way was not dug for (#1763): they run, and the player is told.
            if (info.Running != null && TryWorld(out EntityManager tunnelEm, out BusService tunnelService)
                && Simulation.Underground.TunnelTrains.TooBig(tunnelEm, tunnelService, info.Running) is string tooBigInside)
            {
                var warn = Ui.Box("os-row", "os-lines-section", "os-lines-warn");
                warn.Add(new Icon(IconKind.Warning).Classes("os-lead-sm"));
                warn.Add(Ui.Raw(tooBigInside));
                m_Detail.Add(warn);
            }

            // Vehicles: what each would need and cost on this line.
            m_Detail.Add(SectionTitle(IconKind.Transport, "Vehicle: what each needs and costs a year on this line's timetable"));
            var cards = Ui.Box("os-row", "os-lines-cards");
            FleetEstimate current = null;
            // Only vehicles on the market today can be chosen; the one the line runs stays listed.
            long? today = AssetCalendar.Now();
            // Units coupled on the line (#933) are not in the catalog's list: the one it runs is shown too.
            // Each is the build for the line's gauge (#1315).
            // One too big for the track's loading gauge is left out of these and shown greyed below, with the reason (#966).
            IEnumerable<TransitVehicleType> choices = TransitVehicleCatalog.ChoicesForLine(info.Type).Where(t =>
                t.Id == info.Type.Id || ((!today.HasValue || TransitVehicleCatalog.Offered(t, today.Value)) && TransitVehicleCatalog.LoadingGaugeRefusal(t) == null));
            // The price of a single ticket for the usual ride, for the riders a weekday each vehicle needs to pay its way (#725); 0 while fares are free.
            long ticketCents = 0;
            if (TryWorld(out EntityManager fareEm, out _))
            {
                ticketCents = FareState.Effective(fareEm, TransitRules.Current.Fares).TypicalSingle(info.Geometry.OnMapKm * 1000.0);
            }

            foreach (FleetEstimate e in FleetEstimate.Compare(info.Geometry, info.Timetable, choices))
            {
                if (e.Type.Id == info.Type.Id)
                {
                    current = e;
                }

                cards.Add(VehicleCard(number, e, e.Type.Id == info.Type.Id, ticketCents));
            }

            foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesForLine(info.Type))
            {
                string tooBig = t.Id != info.Type.Id && (!today.HasValue || TransitVehicleCatalog.Offered(t, today.Value)) ? TransitVehicleCatalog.LoadingGaugeRefusal(t) : null;
                if (tooBig != null) cards.Add(LockedVehicleCard(t, null, tooBig));
            }

            // Those an achievement still locks follow, greyed, saying which one unlocks them.
            if (today.HasValue)
            {
                foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesForLine(info.Type))
                {
                    string locked = t.Id != info.Type.Id ? TransitVehicleCatalog.LockedAsset(t, today.Value) : null;
                    if (locked != null) cards.Add(LockedVehicleCard(t, locked));
                }
            }

            m_Detail.Add(cards);
            BuildTrain(number, info, today); // units coupled (#933) and top speed (#1002)

            // Buses running, against what the timetable needs.
            var fleet = Ui.Box("os-row", "os-lines-section");
            fleet.Add(Ui.IconButton(IconKind.Minus, "One vehicle fewer", () => SendBuses(number, Math.Max(1, info.Line.Buses - 1))));
            var count = Ui.Box("os-row", "os-lines-stat");
            count.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            count.Add(Ui.Raw(info.Line.Buses.ToString(Translations.Culture), "os-stat-value"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the buses
            count.tooltip = Translations.T("Vehicles on the line: {0}", info.Line.Buses);
            fleet.Add(count);
            fleet.Add(Ui.IconButton(IconKind.Plus, "One vehicle more (from the depot's free bays)", () => SendBuses(number, info.Line.Buses + 1)));
            if (current != null)
            {
                var need = Ui.Box("os-row", "os-lines-stat");
                bool short_ = info.Line.Buses < current.Vehicles;
                need.Add(new Icon(short_ ? IconKind.Warning : IconKind.Check).Classes("os-lead-sm"));
                need.Add(Ui.Raw(current.Vehicles.ToString(Translations.Culture), "os-stat-value"));
                need.EnableInClassList("os-lines-warn", short_);
                need.tooltip = current.RangeVehicles > current.PeakVehicles
                    // TRANSLATORS: A tooltip in the lines panel. {0} is the peak vehicles; {1} is the range vehicles
                    ? Translations.T("The timetable needs {0} in service at peak, and {1} so none runs out of charge in a day", current.PeakVehicles, current.RangeVehicles)
                    // TRANSLATORS: A tooltip in the lines panel. {0} is the peak vehicles
                    : Translations.T("The timetable needs {0} in service at peak; with fewer, vehicles come less often", current.PeakVehicles);
                fleet.Add(need);
                var round = Ui.Box("os-row", "os-lines-stat");
                round.Add(new Icon(IconKind.Clock).Classes("os-lead-sm"));
                // TRANSLATORS: A text in the lines panel (element os-stat-value). {0} is a number
                round.Add(Ui.Raw(Translations.T("{0} min", DisplayUnits.Number(current.CycleSeconds / 60.0, "0")), "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel. {0} is the kilometres
                round.tooltip = Translations.T("One round with stops and rests: {0}", DisplayUnits.Kilometres(info.Geometry.RoundKm * 1000.0, "0.0"));
                fleet.Add(round);
            }

            m_Detail.Add(fleet);
            BuildMix(number, info, today);

            // Timetable.
            m_Detail.Add(SectionTitle(IconKind.Calendar, "Timetable: how often vehicles leave, by time of day"));
            BuildTimetable(number, m_Pending != null && m_PendingLine == number ? m_Pending : info.Timetable);
            BuildHolding(number, info); // headway holding (#718)
            BuildFareCheck(number, info); // where fares are checked (#1549): LinesPanel.FareCheck.cs

            // Stops.
            m_Detail.Add(SectionTitle(IconKind.BusStop, "Stops, in order"));
            BuildStops(number, ColourOf(info.Line), info.Stops, info.Running, info.Line.IsThrough ? 0 : 2);
            if (info.Line.IsThrough)
            {
                if (info.Stops.Count == 0) BuildFirstStop(number);
                BuildThroughEnds(number, info.Line, info.Mode);
            }
            else if (OutsideLinks.CanLeaveMap(info.Mode))
            {
                BuildOutside(number, info.Line, info.Mode);
            }

            // Yesterday (or today so far).
            m_Stats = Ui.Box("os-col");
            m_Detail.Add(m_Stats);
        }

        // The name and colour fields keep what the player is typing across the panel's redraws.
        TextField m_LineName, m_LineHex;
        (NamedLineKind kind, int number, string name, int colour)? m_FieldsShow;

        /// <summary>
        /// A line's name and colour, freely chosen (issue #721): a field for
        /// the name, the palette's colours as buttons, and any colour as
        /// #RRGGBB.
        /// </summary>
        void BuildNameAndColour(NamedLineKind kind, int number, string name, int colour, Action<int> setColour)
        {
            m_LineName ??= new TextField { maxLength = Core.Roads.StreetNames.MaxChars };
            m_LineHex ??= new TextField { maxLength = 7 };
            var shows = (kind, number, name, colour);
            if (m_FieldsShow != shows)
            {
                (NamedLineKind kind, int number, string name, int colour)? before = m_FieldsShow;
                bool other = !before.HasValue || before.Value.kind != kind || before.Value.number != number;
                if (other || before.Value.name != name) m_LineName.SetValueWithoutNotify(name);
                if (other || before.Value.colour != colour) m_LineHex.SetValueWithoutNotify(LineColours.Hex(colour));
                m_FieldsShow = shows;
            }

            var names = Ui.Box("os-row", "os-lines-section");
            names.Add(new Icon(IconKind.Tag).Classes("os-lead-sm"));
            m_LineName.AddToClassList("os-grow");
            Ui.LocaliseTooltip(m_LineName, "The line's name, shown on its stops and on the map; leave it empty for the number alone");
            names.Add(m_LineName);
            // TRANSLATORS: A button label in the lines panel. Short text: keep the translation short too
            names.Add(Ui.Button("Rename", () => CommandQueue.Enqueue(new SetTransitLineNameCommand(kind, number, m_LineName.value))));
            m_Detail.Add(names);

            var colours = Ui.Box("os-row", "os-lines-section");
            foreach (int preset in LineColours.Palette)
            {
                int chosen = preset;
                var swatch = new Button(() => setColour(chosen));
                swatch.AddToClassList("os-line-chip");
                swatch.style.backgroundColor = ToColor(chosen);
                swatch.style.width = swatch.style.height = swatch.style.minWidth = 18;
                swatch.style.paddingLeft = swatch.style.paddingRight = 0;
                swatch.SetSelected(chosen == colour);
                swatch.tooltip = LineColours.Hex(chosen);
                colours.Add(swatch);
            }

            m_LineHex.style.width = 90;
            Ui.LocaliseTooltip(m_LineHex, "Any colour, as #RRGGBB");
            colours.Add(m_LineHex);
            // TRANSLATORS: A button label in the lines panel. Short text: keep the translation short too
            colours.Add(Ui.Button("Set colour", () =>
            {
                if (LineColours.TryParse(m_LineHex.value, out int typed)) setColour(typed);
                else m_LineHex.SetValueWithoutNotify(LineColours.Hex(colour));
            }));
            m_Detail.Add(colours);
        }

        static VisualElement SectionTitle(IconKind icon, [Localised] string tooltip)
        {
            var row = Ui.Box("os-row", "os-lines-title");
            row.Add(new Icon(icon).Classes("os-icon-md"));
            row.Add(Ui.Box("os-lines-rule", "os-grow"));
            Ui.LocaliseTooltip(row, tooltip);
            return row;
        }

        static Button Toggle(IconKind icon, [Localised] string tooltip, bool on, Action clicked)
        {
            Button b = Ui.IconButton(icon, tooltip, clicked);
            b.EnableInClassList("os-on", on);
            return b;
        }

        /// <summary>A vehicle an achievement locks: greyed, not to be chosen, its tooltip saying what unlocks it.</summary>
        VisualElement LockedVehicleCard(TransitVehicleType t, string lockedAsset, string reason = null)
        {
            var card = new Button();
            card.AddToClassList("os-vehicle-card");
            card.AddToClassList("os-locked");
            var top = Ui.Box("os-row");
            top.Add(new Icon(ModeIcon(t)));
            if (t.IsElectric) top.Add(new Icon(IconKind.Electric).Classes("os-icon-sm"));
            top.Add(Ui.Raw(DisplayUnits.Height(t.LengthMetres), "os-vehicle-card-small"));
            card.Add(top);
            card.Add(Figure(IconKind.Residents, DisplayUnits.Count(t.Capacity)));
            card.tooltip = reason != null
                ? Translations.T(t.Name) + "\n" + reason
                : Hud.LockedBecause(Translations.T(t.Name), Scripting.GameAchievements.WhyAssetLocked(lockedAsset));
            return card;
        }

        VisualElement VehicleCard(int number, FleetEstimate e, bool chosen, long ticketCents)
        {
            TransitVehicleType t = e.Type;
            string id = t.Id;
            var card = new Button(() => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, vehicleType: id)));
            card.AddToClassList("os-vehicle-card");
            card.SetSelected(chosen);
            var top = Ui.Box("os-row");
            top.Add(new Icon(ModeIcon(t)));
            if (t.IsElectric) top.Add(new Icon(IconKind.Electric).Classes("os-icon-sm"));
            top.Add(Ui.Raw(DisplayUnits.Height(t.LengthMetres), "os-vehicle-card-small"));
            card.Add(top);
            card.Add(Figure(IconKind.Residents, DisplayUnits.Count(t.Capacity)));
            card.Add(Figure(ModeIcon(t), DisplayUnits.Count(e.Fleet)));
            Hud.MarkCustomVehicle(card, id); // M13 w3 B4: the custom mark, as on the dock's tiles
            card.Add(Figure(IconKind.Money, Short(e.YearlyCents)));
            card.Add(Figure(IconKind.Environment, DisplayUnits.Number(e.YearlyCo2Tonnes, "0")));
            VisualElement pays = BreakEvenFigure(e, ticketCents);
            if (pays != null) card.Add(pays);

            // TRANSLATORS: A tooltip in the lines panel. {0} is the t; {1} is the seats; {2} is the capacity; {3} is the comfort capacity; {4} is the fleet; {5} is the vehicles; {6} is a number; {7} is an amount of money; {8} is an amount of money; {9} is an amount of money; {10} is a mass; {11} is an amount of money; {12} is the cents per place distance
            card.tooltip = Translations.T(
                "{0}\n{1} seats, {2} places in all ({3} in comfort)\nFleet {4} ({5} in service and spares) · {6} places an hour at peak\nA year: {7} ({8} running, {9} fleet costs) · {10} of CO₂\nBuying the fleet: {11} · {12}",
                Translations.T(t.Name) + ", " + DisplayUnits.Height(t.LengthMetres), t.Seats, t.Capacity, t.ComfortCapacity, e.Fleet, e.Vehicles, DisplayUnits.Count(e.PeakPlacesPerHour),
                MunicipalBudget.Money(e.YearlyCents), MunicipalBudget.Money(e.YearlyRunningCents), MunicipalBudget.Money(e.YearlyFixedCents),
                DisplayUnits.Mass(e.YearlyCo2Tonnes), MunicipalBudget.Money(e.FleetPurchaseCents), DisplayUnits.CentsPerPlaceDistance(e.CentsPerPlaceKm));
            if (e.RangeVehicles > e.PeakVehicles)
            {
                // TRANSLATORS: A tooltip in the lines panel. {0} is the kilometres; {1} is the range vehicles
                card.tooltip += "\n" + Translations.T("A charge lasts {0}: the line needs {1} vehicles so each charges overnight", DisplayUnits.Kilometres(t.RangeKm * 1000.0, "#,0"), e.RangeVehicles);
                card.Add(Figure(IconKind.Battery, DisplayUnits.Count(e.RangeVehicles)));
            }

            return card;
        }

        /// <summary>
        /// On a vehicle's card: the riders a weekday it takes for fares to cover this vehicle's year (#725), or
        /// null with free travel. They are real riders already, as on the line wizard's card, so the pace's
        /// trips per simulated rider have no part in it (#1627).
        /// </summary>
        public static VisualElement BreakEvenFigure(FleetEstimate e, long ticketCents)
        {
            long needs = LineDayReport.BreakEvenRidersPerWeekday(e, ticketCents);
            if (needs < 0) return null;
            VisualElement pays = Figure(IconKind.Ticket, DisplayUnits.Count(needs));
            pays.tooltip = Translations.T("Riders a weekday it needs for fares to cover its year, if each pays the price of a single ticket");
            return pays;
        }

        /// <summary>
        /// A mixed fleet (#190): the other vehicles the line runs besides its
        /// own (which runs the rest), each with one fewer or one more, and those
        /// on sale that could join it.
        /// </summary>
        void BuildMix(int number, LineInfo info, long? today)
        {
            var row = Ui.Box("os-row", "os-lines-section");
            Ui.LocaliseTooltip(row, "Mixed fleet: other vehicles the line runs besides its own, which runs the rest");
            int own = info.Line.Buses;
            foreach ((string _, int n) in info.Mix) own -= n;
            var ownStat = Ui.Box("os-row", "os-lines-stat");
            ownStat.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            ownStat.Add(Ui.Raw(DisplayUnits.Height(info.Type.LengthMetres), "os-vehicle-card-small"));
            ownStat.Add(Ui.Raw(Math.Max(0, own).ToString(Translations.Culture), "os-stat-value"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the t; {1} is the max
            ownStat.tooltip = Translations.T("{0}: {1} on the line", Translations.T(info.Type.Name), Math.Max(0, own));
            row.Add(ownStat);

            for (int i = 0; i < info.Mix.Count; i++)
            {
                int at = i;
                TransitVehicleType t = TransitVehicleCatalog.Type(info.Mix[i].type);
                if (t == null) continue;
                row.Add(Ui.IconButton(IconKind.Minus, "One vehicle of this kind fewer", () => SetMix(number, info.Mix, at, info.Mix[at].count - 1)));
                var stat = Ui.Box("os-row", "os-lines-stat");
                stat.Add(new Icon(ModeIcon(t)).Classes("os-lead-sm"));
                stat.Add(Ui.Raw(DisplayUnits.Height(t.LengthMetres), "os-vehicle-card-small"));
                stat.Add(Ui.Raw(info.Mix[i].count.ToString(Translations.Culture), "os-stat-value"));
                Hud.MarkCustomVehicle(stat, t.Id); // M13 w3 B4
                // TRANSLATORS: A tooltip in the lines panel. {0} is the t; {1} is the count
                stat.tooltip = Translations.T("{0}: {1} on the line", Translations.T(t.Name), info.Mix[i].count);
                row.Add(stat);
                row.Add(Ui.IconButton(IconKind.Plus, "One vehicle of this kind more, in place of one of the line's own", () => SetMix(number, info.Mix, at, info.Mix[at].count + 1)));
            }

            if (info.Mix.Count < FleetMix.MaxTypes - 1 && info.Line.Buses > 1)
            {
                foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesForLine(info.Type))
                {
                    if (t.Id == info.Type.Id || info.Mix.Exists(m => m.type == t.Id) || !TransportEditor.MixFits(info.Type, t))
                    {
                        continue;
                    }

                    if (today.HasValue && !TransitVehicleCatalog.Offered(t, today.Value))
                    {
                        // One an achievement alone keeps back is shown greyed, saying what unlocks it (#828).
                        string locked = TransitVehicleCatalog.LockedAsset(t, today.Value);
                        if (locked != null) row.Add(LockedMixButton(t, locked));
                        continue;
                    }

                    string id = t.Id;
                    var add = new Button(() => SetMix(number, info.Mix, -1, 1, id));
                    add.AddToClassList("os-row");
                    add.Add(new Icon(IconKind.Plus).Classes("os-icon-sm"));
                    add.Add(new Icon(ModeIcon(t)).Classes("os-icon-sm"));
                    add.Add(Ui.Raw(DisplayUnits.Height(t.LengthMetres), "os-vehicle-card-small"));
                    Hud.MarkCustomVehicle(add, id); // M13 w3 B4
                    // TRANSLATORS: A tooltip in the lines panel. {0} is the t; {1} is the capacity
                    add.tooltip = Translations.T("Run some {0} on this line too, {1} places each", Translations.T(t.Name), t.Capacity);
                    row.Add(add);
                }
            }

            m_Detail.Add(row);
        }

        /// <summary>A vehicle for the mixed fleet an achievement locks: greyed, its tooltip saying what unlocks it.</summary>
        static VisualElement LockedMixButton(TransitVehicleType t, string lockedAsset)
        {
            var add = new Button();
            add.AddToClassList("os-row");
            add.AddToClassList("os-locked");
            add.Add(new Icon(IconKind.Plus).Classes("os-icon-sm"));
            add.Add(new Icon(ModeIcon(t)).Classes("os-icon-sm"));
            add.Add(Ui.Raw(DisplayUnits.Height(t.LengthMetres), "os-vehicle-card-small"));
            add.tooltip = Hud.LockedBecause(Translations.T(t.Name), Scripting.GameAchievements.WhyAssetLocked(lockedAsset));
            return add;
        }

        /// <summary>The line's mix with one type's count changed (0 drops it; <paramref name="index"/> -1 adds <paramref name="addType"/>).</summary>
        static void SetMix(int number, List<(string type, int count)> mix, int index, int count, string addType = null)
        {
            var changed = new List<(string type, int count)>();
            for (int i = 0; i < mix.Count; i++)
            {
                int n = i == index ? count : mix[i].count;
                if (n > 0) changed.Add((mix[i].type, n));
            }

            if (index < 0 && addType != null) changed.Add((addType, count));
            CommandQueue.Enqueue(new SetBusLineMixCommand(number, changed));
        }

        static VisualElement Figure(IconKind icon, string value)
        {
            var row = Ui.Box("os-row", "os-vehicle-card-figure");
            row.Add(new Icon(icon).Classes("os-icon-sm", "os-lead-sm"));
            row.Add(Ui.Raw(value));
            return row;
        }

        /// <summary>Money kept short, for small cards: 840k, 1.2M.</summary>
        static string Short(long cents) => DisplayUnits.ShortMoney(cents / 100.0); // the game's currency (#772)

        // ---------- Timetable ----------

        static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

        void BuildTimetable(int number, Timetable shown)
        {
            var presets = Ui.Box("os-row", "os-lines-section");
            presets.Add(PresetButton(number, TimetablePreset.Frequent, IconKind.TimetableFrequent, "Frequent: every 5 minutes at peak, 8 between, 15 in the evening"));
            presets.Add(PresetButton(number, TimetablePreset.Urban, IconKind.TimetableUrban, "Urban (standard): every 8 minutes at peak, 12 between, 20 in the evening"));
            presets.Add(PresetButton(number, TimetablePreset.Suburban, IconKind.TimetableSuburban, "Suburban: every 15 minutes at peak, 30 otherwise, hourly on Sundays"));
            presets.Add(PresetButton(number, TimetablePreset.Rural, IconKind.TimetableRural, "Rural: hourly on weekdays, every two hours on Saturdays, none on Sundays"));
            presets.Add(PresetButton(number, TimetablePreset.DayNight, IconKind.Moon, "Every 10 minutes by day (7 to 20) and every 30 at night, round the clock")); // issue #726
            presets.Add(Ui.Box("os-grow"));
            Button weekdays = DayTab(ServiceDay.Weekday, IconKind.Weekday, "Monday to Friday");
            // TRANSLATORS: A text in the lines panel, beside the saturday icon. Short text: keep the translation short too
            Button saturdays = DayTab(ServiceDay.Saturday, IconKind.Saturday, "Saturdays");
            Button sundays = DayTab(ServiceDay.Sunday, IconKind.Sunday, "Sundays and public holidays");
            // Where other days are the rest days (issue #773) the tabs name the days that run each timetable.
            Core.Calendar.WeekShape week = Core.Calendar.RestDays.Current;
            if (week != Core.Calendar.WeekShape.SaturdaySunday)
            {
                weekdays.tooltip = GameDates.WeekdayList(week.RealDays(0x1F));
                saturdays.tooltip = GameDates.WeekdayList(week.RealDays(1 << 5));
                // TRANSLATORS: A tooltip in the lines panel. {0} is one or more days of the week, short ("Fri").
                sundays.tooltip = Translations.T("{0} and public holidays", GameDates.WeekdayList(week.RealDays(1 << 6)));
                saturdays.SetEnabled(week.RealDays(1 << 5) != 0);
            }

            presets.Add(weekdays);
            presets.Add(saturdays);
            presets.Add(sundays);
            m_Detail.Add(presets);

            // The day at a glance: 24 hours, darker where vehicles come more often.
            var bar = Ui.Box("os-row", "os-timetable-day");
            for (int h = 0; h < 24; h++)
            {
                int headway = shown.HeadwayAt(m_Day, h * 60 + 30);
                var cell = Ui.Box("os-timetable-hour");
                cell.style.backgroundColor = headway <= 0 ? UiColours.Tone(UiTone.Ground) : Color.Lerp(UiColours.Shade(UiColours.Tone(UiTone.Good), 0.45f), UiColours.Tone(UiTone.Good), Mathf.Clamp01(1f - (headway - 120f) / 1680f));
                // TRANSLATORS: "{0}: no service": A tooltip in the lines panel. {0} is the clock | "{0}: every {1} min": A tooltip in the lines panel. {0} is the clock; {1} is a number
                cell.tooltip = headway <= 0 ? Translations.T("{0}: no service", Clock(h * 60)) : Translations.T("{0}: every {1} min", Clock(h * 60), DisplayUnits.Number(headway / 60.0, "0.#"));
                bar.Add(cell);
            }

            m_Detail.Add(bar);

            IReadOnlyList<ServicePeriod> periods = shown.Periods(m_Day);
            if (periods.Count == 0)
            {
                var none = Ui.Box("os-row", "os-lines-section");
                none.Add(new Icon(IconKind.Ban).Classes("os-lead"));
                none.Add(Ui.IconButton(IconKind.Plus, "Run from 7 to 20, hourly", () => Edit(number, shown, t => t.SetPeriods(m_Day, new[] { new ServicePeriod(7 * 60, 20 * 60, 60 * 60) }))));
                Ui.LocaliseTooltip(none, "No service on this day");
                m_Detail.Add(none);
            }

            for (int i = 0; i < periods.Count; i++)
            {
                int index = i;
                ServicePeriod p = periods[i];
                var row = Ui.Box("os-row", "os-timetable-row");
                // TRANSLATORS: A text in the lines panel, beside the earlier icon. Short text: keep the translation short too
                row.Add(Small(IconKind.Earlier, i == 0 ? "Start earlier" : "Move this change earlier", () => Edit(number, shown, t =>
                {
                    if (index == 0) t.MoveBoundary(m_Day, index, -30, TimetableEdge.Before);
                    else t.MoveBoundary(m_Day, index - 1, -30);
                })));
                row.Add(Ui.Raw(Clock(p.StartMinute) + "–" + Clock(p.EndMinute), "os-timetable-range"));
                row.Add(Small(IconKind.Later, "Run this period later (the next starts later)", () => Edit(number, shown, t => t.MoveBoundary(m_Day, index, 30))));
                row.Add(Ui.Box("os-lines-gap"));
                // TRANSLATORS: "More often": A text in the lines panel, beside the plus icon. Short text: keep the translation short too
                row.Add(Small(IconKind.Plus, "More often", () => Edit(number, shown, t => t.SetHeadway(m_Day, index, Timetable.StepHeadway(p.HeadwaySeconds, true)))));
                var every = Ui.Box("os-row", "os-timetable-every");
                every.Add(new Icon(IconKind.Wait).Classes("os-icon-sm", "os-lead-sm"));
                // TRANSLATORS: A text in the lines panel (element os-stat-value). {0} is a number
                every.Add(Ui.Raw(p.HeadwaySeconds > 0 ? Translations.T("{0} min", DisplayUnits.Number(p.HeadwaySeconds / 60.0, "0.#")) : "–", "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel. {0} is a number
                every.tooltip = p.HeadwaySeconds > 0 ? Translations.T("A vehicle every {0} minutes", DisplayUnits.Number(p.HeadwaySeconds / 60.0, "0.#")) : Translations.T("No service in this period");
                if (ContractNote(number, p) is string contract) every.tooltip += "\n" + contract; // a concessionaire's player (#1412)
                row.Add(every);
                row.Add(Small(IconKind.Minus, "Less often (past two hours: none)", () => Edit(number, shown, t => t.SetHeadway(m_Day, index, Timetable.StepHeadway(p.HeadwaySeconds, false)))));
                row.Add(Ui.Box("os-grow"));
                row.Add(Small(IconKind.Split, "Split in two", () => Edit(number, shown, t => t.Split(m_Day, index))));
                if (i + 1 < periods.Count)
                {
                    row.Add(Small(IconKind.Join, "Join with the next period", () => Edit(number, shown, t => t.MergeWithNext(m_Day, index))));
                }

                m_Detail.Add(row);
            }

            var copy = Ui.Box("os-row", "os-lines-section");
            if (m_Day != ServiceDay.Weekday)
            {
                copy.Add(Ui.IconButton(IconKind.CopyDay, "Same as Monday to Friday", () => Edit(number, shown, t => t.CopyDay(ServiceDay.Weekday, m_Day))));
            }
            else
            {
                copy.Add(Ui.IconButton(IconKind.CopyDay, "Run the weekday timetable at weekends too", () => Edit(number, shown, t =>
                {
                    t.CopyDay(ServiceDay.Weekday, ServiceDay.Saturday);
                    t.CopyDay(ServiceDay.Weekday, ServiceDay.Sunday);
                })));
            }

            if (periods.Count > 0)
            {
                copy.Add(Ui.IconButton(IconKind.Ban, "No service on this day", () => Edit(number, shown, t => t.SetPeriods(m_Day, Array.Empty<ServicePeriod>()))));
            }

            m_Detail.Add(copy);
        }

        Button PresetButton(int number, TimetablePreset preset, IconKind icon, [Localised] string tooltip) =>
            Ui.IconButton(icon, tooltip, () =>
            {
                Timetable ready = Timetable.Preset(preset);
                if (!TimetableFits(number, ready)) return;
                m_Pending = ready;
                m_PendingLine = TimetableKey(number);
                SendTimetable(number, m_Pending);
                m_ShownVersion = uint.MaxValue;
            });

        Button DayTab(ServiceDay day, IconKind icon, [Localised] string tooltip)
        {
            Button b = Ui.IconButton(icon, tooltip, () => m_Day = day);
            b.EnableInClassList("os-on", m_Day == day);
            return b;
        }

        static Button Small(IconKind icon, [Localised] string tooltip, Action clicked) => Ui.IconButton(icon, tooltip, clicked, "os-lines-small");

        /// <summary>Changes a copy of the timetable shown and sends it as a command; refused edits (too short a period) do nothing.</summary>
        void Edit(int number, Timetable shown, Action<Timetable> change)
        {
            Timetable t = shown.Clone();
            try
            {
                change(t);
            }
            catch (ArgumentException)
            {
                return;
            }

            if (t.SameAs(shown) || !TimetableFits(number, t))
            {
                return;
            }

            m_Pending = t;
            m_PendingLine = TimetableKey(number);
            SendTimetable(number, t);
            m_ShownVersion = uint.MaxValue;
        }

        // ---------- Stops ----------

        void BuildStops(int number, Color colour, List<float3> stops, BusService.Line running, int least)
        {
            for (int i = 0; i < stops.Count; i++)
            {
                int index = i;
                var row = Ui.Box("os-row", "os-stop-row");
                var dot = Ui.Box("os-stop-dot");
                dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = colour;
                row.Add(dot);
                row.Add(Ui.Raw((i + 1).ToString(Translations.Culture), "os-stop-number"));
                if (i + 1 < stops.Count)
                {
                    float metres = math.distance(stops[i].xz, stops[i + 1].xz);
                    row.Add(Ui.Raw(DisplayUnits.Length(metres), "os-note"));
                }

                row.Add(Ui.Box("os-grow"));
                if (running?.OtherStop(i) is BusService.Point other)
                {
                    // Its other stop, across the street (#1321).
                    var across = new float3(other.Position.x, other.DeckHeight ?? stops[i].y, other.Position.y);
                    row.Add(Small(IconKind.LineTwoWay, "The other way, the line calls across the street: show that stop", () => FlyTo(across)));
                }

                row.Add(Small(IconKind.Follow, "Show this stop", () => FlyTo(stops[index])));
                row.Add(Small(IconKind.MoveUp, "Call here earlier", () => SetStops(number, Moved(stops, index, -1))));
                row.Add(Small(IconKind.MoveDown, "Call here later", () => SetStops(number, Moved(stops, index, 1))));
                row.Add(Small(IconKind.Plus, "Call next at the bus stop nearest the middle of the screen", () => InsertNearestAfter(number, stops, index)));
                if (stops.Count > least)
                {
                    row.Add(Small(IconKind.Remove, "Stop calling here", () =>
                    {
                        var list = new List<float3>(stops);
                        list.RemoveAt(index);
                        SetStops(number, list);
                    }));
                }

                m_Detail.Add(row);
            }
        }

        /// <summary>A coach (#185) or train (#211) line out of the map: the road or railway it leaves by and how far the town beyond is, or a way to send it out.</summary>
        void BuildOutside(int number, BusLine line, TransitMode mode)
        {
            var row = Ui.Box("os-row", "os-stop-row");
            row.Add(new Icon(IconKind.Globe).Classes("os-lead-sm"));
            if (!line.LeavesMap)
            {
                row.Add(Ui.Box("os-grow"));
                if (OutsideLinks.ByRail(mode))
                {
                    row.Add(Small(IconKind.Plus, "Leave the map by the railway nearest the middle of the screen, to a town beyond", () =>
                        CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, ViewCentre()))));
                }
                else
                {
                    row.Add(Small(IconKind.Plus, "Leave the map by the road nearest the middle of the screen, to a town beyond", () =>
                        CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, ViewCentre()))));
                }

                m_Detail.Add(row);
                return;
            }

            // TRANSLATORS: A text in the lines panel (element os-note). {0} is the kilometres
            var km = Ui.Raw(Translations.T("{0} beyond the map", DisplayUnits.Kilometres(line.OutsideKm * 1000.0)), "os-note");
            row.Add(km);
            row.Add(Ui.Box("os-grow"));
            float3 edge = new float3(line.OutsideAt.x, 0f, line.OutsideAt.y);
            row.Add(Small(IconKind.Follow, "Show where the line leaves the map", () => FlyTo(edge)));
            row.Add(Small(IconKind.Minus, "A nearer town", () =>
                CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, edge, OutsideLinks.ClampKm(mode, line.OutsideKm * 2 / 3)))));
            row.Add(Small(IconKind.Plus, "A town further away", () =>
                CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, edge, OutsideLinks.ClampKm(mode, line.OutsideKm * 3 / 2)))));
            row.Add(Small(IconKind.Remove, "Stay in town", () => CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, null))));
            m_Detail.Add(row);
        }

        static List<float3> Moved(List<float3> stops, int index, int by)
        {
            var list = new List<float3>(stops);
            int to = index + by;
            if (to < 0 || to >= list.Count)
            {
                return list;
            }

            (list[index], list[to]) = (list[to], list[index]);
            return list;
        }

        static void SetStops(int number, List<float3> stops) => CommandQueue.Enqueue(new SetBusLineStopsCommand(number, stops, 1f));

        static void InsertNearestAfter(int number, List<float3> stops, int index)
        {
            if (!TryWorld(out EntityManager em, out _))
            {
                return;
            }

            float3 centre = ViewCentre();
            Entity line = TransportEditor.FindLine(em, number);
            if (line == Entity.Null || !TransportEditor.NearestLineStop(em, centre, 300f, em.GetComponentData<BusLine>(line).Mode, out float3 found))
            {
                return;
            }

            var list = new List<float3>(stops);
            list.Insert(index + 1, found);
            SetStops(number, list);
        }

        static void FlyTo(float3 position)
        {
            RtsCameraController camera = FindAnyObjectByType<RtsCameraController>();
            if (camera != null) camera.JumpTo(position);
        }

        // ---------- The lines overlay ----------

        /// <summary>
        /// While the lines overlay is on: keeps a pictogram over each stop, and
        /// a click near a line (with no tool in hand and not on a panel) opens
        /// that line in the panel.
        /// </summary>
        void UpdateMap()
        {
            if (m_MapLayer == null)
            {
                return;
            }

            bool shown = LineMapView.Shown;
            m_MapLayer.SetShown(shown);
            if (!shown)
            {
                return;
            }

            PlaceMapStops();
            UpdateLegTip();

            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(screen) || HudRegistry.Tools.Any(t => t.Id != "transport.lines.panel" && t.Group != "Planning" && t.IsActive()))
            {
                return;
            }

            if (!GroundAt(screen, out float3 ground))
            {
                return;
            }

            if (LineMapView.Pick(ground, out NamedLineKind pickedKind, out int picked))
            {
                ShowLine(pickedKind, picked); // any kind of line (issue #829)
            }
        }

        // ---------- The ridership map (#674) ----------

        /// <summary>
        /// The lines lens's Ridership row (#674): picked, each line is drawn leg by leg as
        /// wide as its riders a day, amber where vehicles ran over comfort load, red where
        /// riders were left behind; the key then shows those two colours and the busiest leg.
        /// </summary>
        static void RidershipKey(MapLegend key)
        {
            void Entries()
            {
                var entries = new List<MapLegend.Entry>
                {
                    new MapLegend.Entry
                    {
                        // TRANSLATORS: A map lens title in the lines panel. Short text: keep the translation short too
                        Colour = UiColours.Tone(UiTone.Accent), Name = Translations.T("Ridership"), Id = "transit-lines-ridership",
                        IsPicked = () => LineMapView.Ridership,
                        Pick = () =>
                        {
                            LineMapView.Ridership = !LineMapView.Ridership;
                            Entries();
                        },
                    },
                };
                if (LineMapView.Ridership)
                {
                    entries.Add(new MapLegend.Entry { Colour = UiColours.Tone(UiTone.Warn), Name = Translations.T("Over comfort load") });
                    entries.Add(new MapLegend.Entry { Colour = UiColours.Tone(UiTone.Bad), Name = Translations.T("Riders left behind") });
                }

                key.SetEntries(entries);
            }

            Entries();
            key.Root.schedule.Execute(() => key.SetNote(RidershipNote())).Every(1000);
        }

        /// <summary>Under the key while the ridership map is on: what the widest leg stands for, and whether some lines are still counting.</summary>
        static string RidershipNote()
        {
            if (!LineMapView.Ridership)
            {
                return null;
            }

            // TRANSLATORS: A text in the lines panel. {0} is a number
            string note = Translations.T("Width: riders a day. Busiest leg: {0}.", DisplayUnits.Count(LineMapView.BusiestLeg));
            if (LineMapView.Lines.Any(l => l.Legs.Count > 0 && l.CountingSinceChange))
            {
                note += " " + Translations.T("Lines whose stops changed are counting since the change.");
            }

            return note;
        }

        /// <summary>The ridership map's mouse-over: the leg under the pointer and its figures (#674).</summary>
        Label m_LegTip;
        Vector2 m_LegTipPointer = new Vector2(-1f, -1f);

        void UpdateLegTip()
        {
            Mouse mouse = Mouse.current;
            if (!LineMapView.Ridership || mouse == null || m_MapLayer.panel == null)
            {
                m_LegTip?.SetShown(false);
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            if ((screen - m_LegTipPointer).sqrMagnitude < 4f)
            {
                return;
            }

            m_LegTipPointer = screen;
            if (ToolCoordinator.IsOverPanel(screen) || !GroundAt(screen, out float3 ground) || !LineMapView.PickLeg(ground, out LineMapView.DrawnLine line, out LineMapView.DrawnLeg leg))
            {
                m_LegTip?.SetShown(false);
                return;
            }

            if (m_LegTip == null)
            {
                m_LegTip = Ui.Raw(string.Empty, "os-panel", "os-note");
                m_LegTip.pickingMode = PickingMode.Ignore;
                m_LegTip.enableRichText = false;
                m_LegTip.style.position = Position.Absolute;
            }

            if (m_LegTip.parent != m_MapLayer)
            {
                m_MapLayer.Add(m_LegTip);
            }

            m_LegTip.text = LegTip(line, leg);
            Vector2 at = RuntimePanelUtils.ScreenToPanel(m_MapLayer.panel, new Vector2(screen.x, Screen.height - screen.y));
            Vector2 local = m_MapLayer.WorldToLocal(at);
            m_LegTip.style.left = local.x + 18f;
            m_LegTip.style.top = local.y + 18f;
            m_LegTip.SetShown(true);
            m_LegTip.BringToFront();
        }

        /// <summary>A leg in words: the line, the two stops, riders a day, the busiest load against comfort places, crowded calls and those left behind.</summary>
        static string LegTip(LineMapView.DrawnLine line, LineMapView.DrawnLeg leg)
        {
            LegRidership f = leg.Figures;
            // TRANSLATORS: A text in the lines panel. {0} is the of; {1} is the from stop; {2} is the to stop
            string head = Translations.T("{0}: stop {1} to stop {2}", LineLabels.Of(MapBadge(line), line.Name),
                leg.FromStop > 0 ? leg.FromStop.ToString(Translations.Culture) : "?", leg.ToStop > 0 ? leg.ToStop.ToString(Translations.Culture) : "?");
            if (!line.HasFigures)
            {
                return head + "\n" + Translations.T("No riders counted yet");
            }

            // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is a number; {2} is a number; {3} is a number; {4} is a number; {5} is a number
            string body = Translations.T("{0} riders a day; busiest load {1} of {2} comfortable places; {3} of {4} calls crowded; {5} left behind",
                DisplayUnits.Count(f.Riders), DisplayUnits.Count(f.PeakLoad), DisplayUnits.Count(f.PeakComfort),
                DisplayUnits.Count(f.Crowded), DisplayUnits.Count(f.Calls), DisplayUnits.Count(f.LeftBehind));
            return line.CountingSinceChange
                ? head + "\n" + body + "\n" + Translations.T("Counting since the stops changed (today so far)")
                : head + "\n" + body;
        }

        /// <summary>
        /// Under the line's day (#674): one bar per leg in stop order, as high as its riders
        /// against the line's busiest leg, amber where vehicles ran over comfort load, red
        /// where riders were left behind; the same picture as the ridership map.
        /// </summary>
        void AddLegStrip(BusService service, LineDayStats day, bool yesterday)
        {
            BusService.Line running = service?.LineByNumber(m_Selected);
            if (running == null || running.Round.Count < 2)
            {
                return;
            }

            int layout = BusService.LegLayoutOf(running);
            int scale = service.Book.TripsPerRider;
            LegRidership[] legs = Ridership.Legs(day, layout, scale);
            bool sinceChange = false;
            if (legs == null && yesterday && service.Book.Today.TryGetValue(m_Selected, out LineDayStats today))
            {
                legs = Ridership.Legs(today, layout, scale);
                sinceChange = true;
            }

            if (legs == null)
            {
                return;
            }

            long busiest = 1;
            foreach (LegRidership leg in legs) busiest = Math.Max(busiest, leg.Riders);
            var strip = Ui.Box("os-spark");
            for (int i = 0; i < legs.Length; i++)
            {
                LegRidership leg = legs[i];
                var bar = Ui.Box("os-spark-bar");
                bar.style.height = Length.Percent(Math.Max(2f, 100f * leg.Riders / busiest));
                int step = Ridership.Step(leg.Crowding);
                if (step >= 3) bar.style.backgroundColor = UiColours.Tone(UiTone.Bad);
                else if (step >= 1) bar.style.backgroundColor = UiColours.Tone(UiTone.Warn);
                // TRANSLATORS: A tooltip in the lines panel. {0} is a value; {1} is a number; {2} is a number; {3} is a number; {4} is a number; {5} is a number; {6} is a number
                bar.tooltip = Translations.T("Leg {0}: {1} riders a day; busiest load {2} of {3} comfortable places; {4} of {5} calls crowded; {6} left behind",
                    (i + 1).ToString(Translations.Culture), DisplayUnits.Count(leg.Riders), DisplayUnits.Count(leg.PeakLoad), DisplayUnits.Count(leg.PeakComfort),
                    DisplayUnits.Count(leg.Crowded), DisplayUnits.Count(leg.Calls), DisplayUnits.Count(leg.LeftBehind));
                strip.Add(bar);
            }

            Ui.LocaliseTooltip(strip, "Riders leg by leg, in stop order");
            m_Stats.Add(strip);
            if (sinceChange)
            {
                m_Stats.Add(Ui.Text("Counting since the stops changed (today so far)", "os-note"));
            }
        }

        /// <summary>The most lines written under one stop on the map; the rest are counted.</summary>
        const int StopTagsShown = 4;

        /// <summary>Under a stop's pictogram, the lines calling there, each in its colour with its number and name.</summary>
        static VisualElement StopTags(List<LineMapView.DrawnLine> lines)
        {
            var column = new VisualElement { pickingMode = PickingMode.Ignore };
            column.style.position = Position.Absolute;
            column.style.top = 18;
            column.style.left = 0;
            column.style.alignItems = Align.FlexStart;
            for (int i = 0; i < lines.Count && i < StopTagsShown; i++)
            {
                column.Add(MapTag(LineLabels.Of(MapBadge(lines[i]), lines[i].Name), lines[i].Colour));
            }

            if (lines.Count > StopTagsShown)
            {
                column.Add(MapTag("+" + (lines.Count - StopTagsShown).ToString(Translations.Culture), 0x333340));
            }

            return column;
        }

        /// <summary>A line's badge on the map: its number, with M before a monorail's as on its chip.</summary>
        static string MapBadge(LineMapView.DrawnLine line) =>
            (line.Kind == NamedLineKind.Monorail ? "M" : string.Empty) + line.Number.ToString(Translations.Culture);

        /// <summary>A stop's pictogram on the map for a line of any kind (issue #829): the pictogram of its chip for a ferry, cable car, funicular, helicopter or monorail.</summary>
        static Icon MapIcon(LineMapView.DrawnLine line) =>
            line.Kind == NamedLineKind.Transit ? new Icon(ModeIcon(line.Mode))
            : line.Kind == NamedLineKind.Monorail ? new Icon(IconKind.Train)
            : OtherIcon(line.Kind);

        static Label MapTag(string text, int colour)
        {
            Label tag = Ui.Raw(text);
            tag.pickingMode = PickingMode.Ignore;
            tag.enableRichText = false; // a player's text, shown as typed
            tag.style.backgroundColor = ToColor(colour);
            tag.style.color = UiColours.OnGround(LineColours.Dark(colour));
            tag.style.fontSize = 11;
            tag.style.unityFontStyleAndWeight = FontStyle.Bold;
            tag.style.whiteSpace = WhiteSpace.NoWrap;
            tag.style.paddingLeft = tag.style.paddingRight = 3;
            tag.style.borderTopLeftRadius = tag.style.borderTopRightRadius =
                tag.style.borderBottomLeftRadius = tag.style.borderBottomRightRadius = 3;
            return tag;
        }

        /// <summary>One pictogram per stop of the lines drawn (in the colour of the first line calling there), kept over it on the screen.</summary>
        void PlaceMapStops()
        {
            int key = 17;
            foreach (LineMapView.DrawnLine line in LineMapView.Lines)
            {
                key = key * 31 + line.Number;
                key = key * 31 + (int)line.Kind;
                key = key * 31 + line.Colour;
                key = key * 31 + line.Name.GetHashCode();
                foreach (float3 s in line.Stops) key = key * 31 + (int)math.round(s.x) * 7 + (int)math.round(s.z);
                foreach ((float3 s, int _) in line.Across) key = key * 31 + (int)math.round(s.x) * 5 + (int)math.round(s.z);
            }

            foreach ((float3 at, int zone) in LineMapView.ZoneLabels) key = key * 31 + zone * 7 + (int)math.round(at.x) * 3 + (int)math.round(at.z);

            if (key != m_MapStopsBuiltFor)
            {
                m_MapStopsBuiltFor = key;
                m_MapLayer.Clear();
                m_MapStops.Clear();
                // The lines calling at each stop, written under it (issue #721).
                var calling = new Dictionary<(int, int), List<LineMapView.DrawnLine>>();
                foreach (LineMapView.DrawnLine line in LineMapView.Lines)
                {
                    foreach (float3 s in line.Stops.Concat(line.Across.Select(a => a.at)))
                    {
                        var at = ((int)math.round(s.x), (int)math.round(s.z));
                        if (!calling.TryGetValue(at, out List<LineMapView.DrawnLine> there)) calling[at] = there = new List<LineMapView.DrawnLine>();
                        if (!there.Contains(line)) there.Add(line);
                    }
                }

                var seen = new HashSet<(int, int)>();
                foreach (LineMapView.DrawnLine line in LineMapView.Lines)
                {
                    foreach (float3 s in line.Stops)
                    {
                        if (!seen.Add(((int)math.round(s.x), (int)math.round(s.z))))
                        {
                            continue;
                        }

                        var pictogram = Ui.Box("os-lines-map-stop");
                        pictogram.pickingMode = PickingMode.Ignore;
                        pictogram.style.position = Position.Absolute;
                        pictogram.style.width = pictogram.style.height = 20;
                        pictogram.style.borderTopLeftRadius = pictogram.style.borderTopRightRadius =
                            pictogram.style.borderBottomLeftRadius = pictogram.style.borderBottomRightRadius = 10;
                        pictogram.style.borderTopWidth = pictogram.style.borderBottomWidth = pictogram.style.borderLeftWidth = pictogram.style.borderRightWidth = 2;
                        pictogram.style.borderTopColor = pictogram.style.borderBottomColor = pictogram.style.borderLeftColor = pictogram.style.borderRightColor = UiColours.Tone(UiTone.OnDark);
                        pictogram.style.backgroundColor = ToColor(line.Colour);
                        pictogram.style.alignItems = Align.Center;
                        pictogram.style.justifyContent = Justify.Center;
                        Icon icon = MapIcon(line);
                        icon.style.width = icon.style.height = 12;
                        pictogram.Add(icon);
                        pictogram.Add(StopTags(calling[((int)math.round(s.x), (int)math.round(s.z))]));
                        m_MapLayer.Add(pictogram);
                        m_MapStops.Add((pictogram, s));
                    }
                }

                // The stops across the street, smaller: the line calls there the other way (#1321).
                foreach (LineMapView.DrawnLine line in LineMapView.Lines)
                {
                    foreach ((float3 s, int _) in line.Across)
                    {
                        if (!seen.Add(((int)math.round(s.x), (int)math.round(s.z)))) continue;
                        var pictogram = Ui.Box("os-lines-map-stop");
                        pictogram.pickingMode = PickingMode.Ignore;
                        pictogram.style.position = Position.Absolute;
                        pictogram.style.width = pictogram.style.height = 14;
                        pictogram.style.marginLeft = pictogram.style.marginTop = 3; // centred like the others, 20 across
                        pictogram.style.borderTopLeftRadius = pictogram.style.borderTopRightRadius =
                            pictogram.style.borderBottomLeftRadius = pictogram.style.borderBottomRightRadius = 7;
                        pictogram.style.backgroundColor = ToColor(line.Colour);
                        pictogram.style.alignItems = Align.Center;
                        pictogram.style.justifyContent = Justify.Center;
                        var icon = new Icon(IconKind.LineTwoWay);
                        icon.style.width = icon.style.height = 10;
                        pictogram.Add(icon);
                        pictogram.Add(StopTags(calling[((int)math.round(s.x), (int)math.round(s.z))]));
                        m_MapLayer.Add(pictogram);
                        m_MapStops.Add((pictogram, s));
                    }
                }

                // A named line's name along it, half way (issue #721).
                foreach (LineMapView.DrawnLine line in LineMapView.Lines)
                {
                    if (line.Name.Length == 0 || line.Path.Count < 2) continue;
                    var holder = Ui.Box("os-lines-map-name");
                    holder.pickingMode = PickingMode.Ignore;
                    holder.style.position = Position.Absolute;
                    holder.Add(MapTag(LineLabels.Of(MapBadge(line), line.Name), line.Colour));
                    m_MapLayer.Add(holder);
                    float3 a = line.Path[(line.Path.Count - 1) / 2], b = line.Path[(line.Path.Count - 1) / 2 + 1];
                    m_MapStops.Add((holder, (a + b) * 0.5f));
                }

                // The fare zones' numbers (#567), in the zone they name.
                foreach ((float3 at, int zone) in LineMapView.ZoneLabels)
                {
                    var number = Ui.Box("os-lines-map-zone");
                    number.pickingMode = PickingMode.Ignore;
                    number.style.position = Position.Absolute;
                    number.style.width = number.style.height = 20;
                    number.style.alignItems = Align.Center;
                    number.style.justifyContent = Justify.Center;
                    number.style.backgroundColor = UiColours.Tone(UiTone.Raised, 0.85f);
                    number.style.borderTopLeftRadius = number.style.borderTopRightRadius =
                        number.style.borderBottomLeftRadius = number.style.borderBottomRightRadius = 4;
                    Label text = Ui.Raw(zone.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    text.pickingMode = PickingMode.Ignore;
                    text.style.color = UiColours.Tone(UiTone.OnDark);
                    text.style.unityFontStyleAndWeight = FontStyle.Bold;
                    number.Add(text);
                    m_MapLayer.Add(number);
                    m_MapStops.Add((number, at));
                }
            }

            Camera camera = Camera.main;
            if (camera == null || m_MapLayer.panel == null)
            {
                return;
            }

            foreach ((VisualElement element, float3 at) in m_MapStops)
            {
                var world = new Vector3(at.x, Core.Terrain.MapSession.GroundHeight(at.x, at.z) + 3f, at.z);
                Vector3 viewport = camera.WorldToViewportPoint(world);
                bool visible = viewport.z > 0f && viewport.x > -0.05f && viewport.x < 1.05f && viewport.y > -0.05f && viewport.y < 1.05f;
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible)
                {
                    continue;
                }

                Vector2 local = m_MapLayer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(m_MapLayer.panel, world, camera));
                element.style.left = local.x - 10f;
                element.style.top = local.y - 10f;
            }
        }

        /// <summary>Where a screen position (origin bottom left) meets the ground.</summary>
        static bool GroundAt(Vector2 screen, out float3 point)
        {
            point = default;
            Camera camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            Ray ray = camera.ScreenPointToRay(screen);
            if (Core.Terrain.MapSession.HasMap && Core.Terrain.MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                point = hit;
                return true;
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float distance))
            {
                return false;
            }

            point = ray.GetPoint(distance);
            return true;
        }

        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return float3.zero;
            }

            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (Core.Terrain.MapSession.HasMap && Core.Terrain.MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                return hit;
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : (float3)camera.transform.position;
        }

        // ---------- Statistics ----------

        void RefreshStats(EntityManager em, BusService service)
        {
            if (m_Stats == null)
            {
                return;
            }

            if (m_Other != null)
            {
                RefreshOtherStats(em);
                return;
            }

            m_Stats.Clear();
            Entity e = TransportEditor.FindLine(em, m_Selected);
            if (e == Entity.Null)
            {
                return;
            }

            BusLine line = em.GetComponentData<BusLine>(e);
            TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
            bool yesterday = service != null && service.Book.Yesterday.ContainsKey(m_Selected);
            LineDayStats day = service == null ? null
                : yesterday ? service.Book.Yesterday[m_Selected]
                : service.Book.Today.TryGetValue(m_Selected, out LineDayStats today) ? today : null;
            int scale = service?.Book.TripsPerRider ?? 1;
            LineDayReport r = LineDayReport.Of(day, type, line.Buses + ServicePlan.Spares(line.Buses), scale);
            if (day != null) r.CostCents += service.ValidatorYearlyCentsOf(m_Selected) / 365; // validators on board (#1549)

            // TRANSLATORS: A heading in the lines panel, beside the statistics icon. Short text: keep the translation short too
            m_Stats.Add(SectionTitle(IconKind.Statistics, yesterday ? "Yesterday" : "Today so far"));
            var tiles = Ui.Box("os-lines-tiles");
            // TRANSLATORS: A text in the lines panel, beside the residents icon. Short text: keep the translation short too
            Tile(tiles, IconKind.Residents, DisplayUnits.Count(r.Riders), "Riders");
            Tile(tiles, IconKind.Pace, DisplayUnits.Permille(r.LoadFactorBp / 10), "Load: the share of the places offered that passengers filled, over the distance run");
            // TRANSLATORS: A text in the lines panel, beside the wait icon. {0} is a number
            Tile(tiles, IconKind.Wait, Translations.T("{0} min", DisplayUnits.Number(r.AverageWaitSeconds / 60.0, "0.#")), "Average wait at the stop");
            Tile(tiles, IconKind.Ban, DisplayUnits.Count(r.RidersLeftBehind), "Left behind by a full vehicle");
            // Only where it happened: most lines never fill a platform (#1533).
            if (r.TurnedAway > 0) Tile(tiles, IconKind.Ban, DisplayUnits.Count(r.TurnedAway * scale), "Turned away by a full platform").EnableInClassList("os-lines-warn", true);
            // TRANSLATORS: A text in the lines panel, beside the ticket icon. Short text: keep the translation short too
            Tile(tiles, IconKind.Ticket, MunicipalBudget.Money(r.FaresCents), "Fares");
            Tile(tiles, IconKind.Expense, MunicipalBudget.Money(r.CostCents), "Costs: running, and a day's share of the fleet");
            VisualElement recovery = Tile(tiles, IconKind.Tax, DisplayUnits.Permille(r.CostRecoveryBp / 10), "Fares cover this share of the costs");
            recovery.EnableInClassList("os-lines-warn", r.CostCents > 0 && r.CostRecoveryBp < 2_500);
            FareRules inForce = FareState.Effective(em, TransitRules.Current.Fares);
            long ticketCents = inForce.Kind == FareKind.Free ? 0 : inForce.SingleCents;
            long breakEven = r.BreakEvenBoardings(ticketCents);
            if (breakEven >= 0 && r.CostCents > 0)
            {
                VisualElement pays = Tile(tiles, IconKind.Residents, DisplayUnits.Count(breakEven), r.HasAverageFare
                    ? "Riders a day it needs for fares to cover the costs, at today's average fare"
                    : "Riders a day it needs for fares to cover the costs, if each pays the price of a single ticket");
                pays.EnableInClassList("os-lines-warn", r.ShortOfBreakEven(ticketCents));
            }

            // TRANSLATORS: A text in the lines panel, beside the clock icon. Short text: keep the translation short too
            Tile(tiles, IconKind.Clock, r.PeakHour < 0 ? "–" : Clock(r.PeakHour * 60), "Busiest hour");
            m_Stats.Add(tiles);

            // Load through the day.
            var spark = Ui.Box("os-spark");
            for (int h = 0; h < LineDayStats.Hours; h++)
            {
                int bp = day?.LoadFactorBpAt(h) ?? 0;
                var bar = Ui.Box("os-spark-bar");
                bar.style.height = Length.Percent(Math.Max(2f, Math.Min(100f, bp / 100f)));
                bar.EnableInClassList("os-lines-crowded", day != null && day.CrowdedCalls[h] > 0);
                // TRANSLATORS: A tooltip in the lines panel. {0} is the clock; {1} is a percentage; {2} is a number; {3} is the day
                bar.tooltip = Translations.T("{0}: load {1}, {2} riders, highest load {3}", Clock(h * 60), DisplayUnits.Permille(bp / 10),
                    DisplayUnits.Count((long)(day?.Boardings[h] ?? 0) * scale), day?.MaxLoad[h] ?? 0);
                spark.Add(bar);
            }

            Ui.LocaliseTooltip(spark, "Load hour by hour");
            m_Stats.Add(spark);
            AddLegStrip(service, day, yesterday);
        }

        static VisualElement Tile(VisualElement parent, IconKind icon, string text, [Localised] string tooltip)
        {
            var tile = Ui.Box("os-row", "os-people-tile");
            tile.Add(new Icon(icon).Classes("os-lead-sm"));
            tile.Add(Ui.Raw(text, "os-stat-value"));
            tile.tooltip = Translations.T(tooltip);
            parent.Add(tile);
            return tile;
        }
    }
}
