using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What an extra section of the lane editor is given each time the panel is
    /// redrawn (see <see cref="LaneEditorHud.RegisterSection"/>).
    /// </summary>
    public sealed class LaneEditorContext
    {
        /// <summary>The road being edited (the road tool's chosen road). Read it; change it only through <see cref="Edit"/>.</summary>
        public CrossSection Section;

        /// <summary>The side of the road <see cref="Section"/> is laid out for: a built road's own (#1729), the map's for a new one.</summary>
        public TrafficSide Side;

        /// <summary>Index of the strip selected in the lane strip, left to right; -1 when none is.</summary>
        public int Selected;

        /// <summary>
        /// Changes the road: the result is tidied and checked, and becomes the
        /// chosen road only when valid (the panel says so otherwise).
        /// </summary>
        public Action<Func<CrossSection, CrossSection>> Edit;

        /// <summary>Selects a strip (-1: none) and redraws the panel.</summary>
        public Action<int> Select;
    }

    /// <summary>A block of the lane editor added by another system, under the selected strip's rows.</summary>
    public sealed class LaneEditorSection
    {
        public string Id;

        /// <summary>Lower first.</summary>
        public int Order;

        /// <summary>Builds the block; null shows nothing this time.</summary>
        public Func<LaneEditorContext, VisualElement> Build;
    }

    /// <summary>
    /// A road's strips side by side, left to right looking the way it was drawn,
    /// each as wide as it is (relative to the others), with its pictogram, its
    /// direction and its width. Used by the lane editor; any panel that shows a
    /// road's lanes (a junction's arms, for example) can use it too.
    /// </summary>
    public static class LaneStrip
    {
        /// <summary>
        /// The strip of <paramref name="section"/>. <paramref name="selected"/> is lit;
        /// <paramref name="clicked"/> gets the index of a strip clicked (null: not clickable).
        /// </summary>
        public static VisualElement Build(CrossSection section, int selected, Action<int> clicked)
        {
            var strip = Ui.Box("os-row", "os-lane-strip");
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                int index = i;
                var cell = new Button(clicked == null ? null : () => clicked(index));
                cell.AddToClassList("os-lane-cell");
                cell.AddToClassList("os-lane-" + LaneStripChoices.Look(lane.Type).ToString().ToLowerInvariant());
                cell.style.flexGrow = Mathf.Max(0.1f, lane.Width);
                cell.Add(new Icon(LaneStripChoices.Icon(lane.Type)));
                if (LaneStripChoices.Directed(lane.Type))
                {
                    bool gauntlet = section.TramForm(i) == Core.Rail.TramTrackForm.Gauntlet;
                    cell.Add(new Icon(gauntlet ? LaneStripChoices.GauntletIcon : LaneStripChoices.DirectionIcon(lane.Direction)).Classes("os-lane-arrow"));
                }

                cell.Add(Ui.Raw(DisplayUnits.StripWidth(lane.Width), "os-lane-width"));
                Ui.LocaliseTooltip(cell, LaneStripChoices.Name(lane.Type));
                cell.SetSelected(i == selected);
                cell.pickingMode = clicked == null ? PickingMode.Ignore : PickingMode.Position;
                strip.Add(cell);
            }

            return strip;
        }
    }

    /// <summary>
    /// The lane editor's body (issue #159): a road's strips as a lane strip with
    /// pictograms; click one to retype it, turn it round, widen or narrow it,
    /// repave it, mark its turns, move it, add a strip beside it or remove it.
    /// What it edits, and the buttons beside its title and under it, are its
    /// owner's: the chosen road for new roads, or a built road's draft
    /// (issues #483, #733). Blocks other systems registered with
    /// <see cref="LaneEditorHud.RegisterSection"/> go under the selected strip's rows.
    /// </summary>
    public sealed class LaneEditorView
    {
        readonly Func<CrossSection> m_Get;
        readonly Func<Func<CrossSection, CrossSection>, bool> m_Change;
        int m_Selected = -1;

        /// <summary>Why the last change was refused, in English; null when it was not.</summary>
        string m_Refusal;

        /// <summary>The body, kept: the owner puts it in a frame or a card's page.</summary>
        public readonly VisualElement Root = Ui.Box("os-col", "os-lane-editor");

        /// <summary>Adds the owner's buttons to the title row.</summary>
        public Action<VisualElement> HeaderTools;

        /// <summary>Adds the owner's rows under the editor.</summary>
        public Action<VisualElement> Footer;

        /// <summary>The side the road is laid out for, where it may not be the map's (#1729); null for the map's.</summary>
        public Func<TrafficSide> Side;

        /// <summary>Set when it must be drawn again.</summary>
        public bool Dirty { get; private set; } = true;

        /// <summary>The road drawn last.</summary>
        public CrossSection Shown { get; private set; }

        /// <param name="get">The cross-section being edited.</param>
        /// <param name="change">Applies a change (tidied and checked by the owner); false when it would leave the road unusable.</param>
        public LaneEditorView(Func<CrossSection> get, Func<Func<CrossSection, CrossSection>, bool> change)
        {
            m_Get = get;
            m_Change = change;
        }

        public void MarkDirty() => Dirty = true;

        /// <summary>Selects a strip.</summary>
        public void Select(int strip)
        {
            m_Selected = strip;
            m_Refusal = null;
            Dirty = true;
        }

        /// <summary>No strip selected and no refusal: a new road to edit.</summary>
        public void Forget()
        {
            m_Selected = -1;
            m_Refusal = null;
            Dirty = true;
        }

        /// <summary>Draws the editor afresh.</summary>
        public void Redraw()
        {
            Dirty = false;
            CrossSection section = m_Get();
            Shown = section;
            Root.Clear();
            if (section == null)
            {
                return;
            }

            if (m_Selected >= section.Lanes.Count)
            {
                m_Selected = section.Lanes.Count - 1;
            }

            Root.Add(Header(section));
            Root.Add(LaneStrip.Build(section, m_Selected, i =>
            {
                m_Selected = i == m_Selected ? -1 : i;
                m_Refusal = null;
                Dirty = true;
            }));

            // The tram corridor's surface, both tracks and the strip between them at once (#1134).
            if (section.TramSurface() is Surface corridor)
            {
                var tram = Ui.Box("os-row", "os-lane-row");
                tram.Add(new Icon(LaneStripChoices.Icon(LaneType.LightRail)).Classes("os-lead"));
                foreach (Surface surface in LaneStripChoices.TramSurfaces)
                {
                    tram.Add(LaneEditorHud.LaneButton(LaneStripChoices.SurfaceIcon(surface), LaneStripChoices.TramSurfaceName(surface),
                        corridor == surface, true, () => Edit(s => s.WithTramSurface(surface))));
                }

                Root.Add(tram);
            }

            if (m_Selected < 0)
            {
                Root.Add(Ui.Text("Left to right, looking the way the road is drawn. Click a strip to change it.", "os-note"));
            }
            else
            {
                LaneRows(section, m_Selected);
            }

            var context = new LaneEditorContext
            {
                Section = section,
                Side = Side?.Invoke() ?? SegmentSides.OfMap.Road,
                Selected = m_Selected,
                Edit = change => Edit(change),
                Select = i =>
                {
                    m_Selected = i;
                    Dirty = true;
                },
            };
            foreach (LaneEditorSection extra in LaneEditorHud.Sections)
            {
                VisualElement block = extra.Build?.Invoke(context);
                if (block != null)
                {
                    Root.Add(block);
                }
            }

            if (m_Refusal != null)
            {
                Root.Add(Ui.Raw(Translations.T(m_Refusal), "os-note", "os-lane-refusal"));
            }

            Footer?.Invoke(Root);
        }

        VisualElement Header(CrossSection section)
        {
            var header = Ui.Box("os-row", "os-lane-header");
            header.Add(new Icon("rows-3").Classes("os-lead"));
            // TRANSLATORS: A text in the lane editor view. Short text: keep the translation short too
            string name = !string.IsNullOrEmpty(section.Name) ? Translations.T(section.Name) : Translations.T("Custom road");
            // TRANSLATORS: A text in the lane editor view (element os-lane-title). {0} is a name; {1} is the strip width
            header.Add(Ui.Raw(Translations.T("{0}, {1} wide", name, DisplayUnits.StripWidth(section.TotalWidth)), "os-lane-title"));
            header.Add(Ui.Box("os-grow"));
            HeaderTools?.Invoke(header);
            return header;
        }

        /// <summary>The rows that change the selected strip.</summary>
        void LaneRows(CrossSection section, int at)
        {
            LaneSpec lane = section.Lanes[at];

            // What it is.
            var types = Ui.Box("os-row", "os-lane-row");
            foreach (LaneType type in LaneStripChoices.PaletteFor(section))   // a path's own strips on a path (#1759)
            {
                types.Add(LaneEditorHud.LaneButton(LaneStripChoices.Icon(type), LaneStripChoices.Name(type), lane.Type == type, lane.Type == type || LaneStripChoices.OfferedOn(section, type),
                    () => Edit(s => s.SetLaneType(at, type))));
            }

            Root.Add(types);

            // Which way it runs, and its width.
            var shape = Ui.Box("os-row", "os-lane-row");
            IReadOnlyList<LaneDirection> directions = LaneStripChoices.Directions(lane.Type);
            if (directions.Count > 1)
            {
                foreach (LaneDirection direction in directions)
                {
                    shape.Add(LaneEditorHud.LaneButton(LaneStripChoices.DirectionIcon(direction), LaneStripChoices.DirectionName(direction),
                        lane.Direction == direction, true, () => Edit(s => s.SetDirection(at, direction))));
                }

                // Both tracks interlaced in the room of one (#1280).
                if (LaneStripChoices.HasGauntlet(lane))
                {
                    bool gauntlet = section.TramForm(at) == Core.Rail.TramTrackForm.Gauntlet;
                    shape.Add(LaneEditorHud.LaneButton(LaneStripChoices.GauntletIcon, LaneStripChoices.GauntletName,
                        gauntlet, true, () => Edit(s => s.SetGauntlet(at, !gauntlet))));
                }

                shape.Add(Ui.Box("os-lane-gap"));
            }

            float narrower = LaneStripChoices.StepWidth(lane.Type, lane.Width, false);
            float wider = LaneStripChoices.StepWidth(lane.Type, lane.Width, true);
            // TRANSLATORS: A button label in the lane editor view, beside the minus icon. Short text: keep the translation short too
            Button less = Ui.IconButton(IconKind.Minus, "Narrower", () => Edit(s => s.SetWidth(at, narrower)));
            less.SetEnabled(narrower < lane.Width - 1e-3f);
            shape.Add(less);
            shape.Add(Ui.Raw(DisplayUnits.StripWidth(lane.Width), "os-lane-value"));
            // TRANSLATORS: A button label in the lane editor view, beside the plus icon. Short text: keep the translation short too
            Button more = Ui.IconButton(IconKind.Plus, "Wider", () => Edit(s => s.SetWidth(at, wider)));
            more.SetEnabled(wider > lane.Width + 1e-3f);
            shape.Add(more);
            Root.Add(shape);

            // What it is paved with.
            var surfaces = Ui.Box("os-row", "os-lane-row");
            foreach (Surface surface in LaneStripChoices.Surfaces(lane.Type))
            {
                surfaces.Add(LaneEditorHud.LaneButton(LaneStripChoices.SurfaceIcon(surface), LaneStripChoices.SurfaceHint(lane.Type, surface),
                    lane.Surface == surface, true, () => Edit(s => s.SetSurface(at, surface))));
            }

            Root.Add(surfaces);

            // Turn markings, for lanes vehicles drive along.
            if (LaneStripChoices.HasTurns(lane.Type))
            {
                var turns = Ui.Box("os-row", "os-lane-row");
                turns.Add(LaneEditorHud.LaneButton(LaneStripChoices.TurnIcon(TurnMask.None), LaneStripChoices.TurnName(TurnMask.None),
                    lane.Turns == TurnMask.None, true, () => Edit(s => s.SetTurns(at, TurnMask.None))));
                foreach (TurnMask turn in LaneStripChoices.Turns)
                {
                    turns.Add(LaneEditorHud.LaneButton(LaneStripChoices.TurnIcon(turn), LaneStripChoices.TurnName(turn),
                        (lane.Turns & turn) != 0, true, () => Edit(s => s.ToggleTurn(at, turn))));
                }

                Root.Add(turns);
            }

            // Where it is: move it, add a strip beside it, remove it.
            int count = section.Lanes.Count;
            var arrange = Ui.Box("os-row", "os-lane-row");
            arrange.Add(LaneEditorHud.LaneButton("chevron-left", Translations.Mark("Move it left"), false, at > 0,
                () => Edit(s => s.MoveLane(at, -1), at - 1)));
            arrange.Add(LaneEditorHud.LaneButton("chevron-right", Translations.Mark("Move it right"), false, at < count - 1,
                () => Edit(s => s.MoveLane(at, 1), at + 1)));
            arrange.Add(Ui.Box("os-lane-gap"));
            LaneType like = LaneStripChoices.OfferedOn(section, lane.Type) ? lane.Type : LaneStripChoices.IsPath(section) ? LaneType.Sidewalk : LaneType.Driving;
            arrange.Add(LaneEditorHud.LaneButton("arrow-down-left", Translations.Mark("Add a strip like it on its left"), false, true,
                () => Edit(s => s.InsertLane(at, like), at)));
            arrange.Add(LaneEditorHud.LaneButton("arrow-up-right", Translations.Mark("Add a strip like it on its right"), false, true,
                () => Edit(s => s.InsertLane(at + 1, like), at + 1)));
            arrange.Add(Ui.Box("os-lane-gap"));
            // TRANSLATORS: A button label in the lane editor view. Short text: keep the translation short too
            arrange.Add(LaneEditorHud.LaneButton("trash-2", Translations.Mark("Remove it"), false, count > 1,
                () => Edit(s => s.RemoveLane(at), Math.Min(at, count - 2))));
            Root.Add(arrange);
        }

        /// <summary>
        /// Applies a change through the owner: taken only when the road stays
        /// valid, the panel saying so otherwise. <paramref name="select"/>, when
        /// given, is the strip selected after it.
        /// </summary>
        public void Edit(Func<CrossSection, CrossSection> change, int select = int.MinValue)
        {
            Dirty = true;
            if (!m_Change(change))
            {
                m_Refusal = Translations.Mark("That change would leave the road unusable, so it was not made.");
                return;
            }

            m_Refusal = null;
            if (select != int.MinValue)
            {
                m_Selected = select;
            }
        }
    }

    /// <summary>
    /// The lane editor (issues #159, #483, #733), in two places:
    /// <list type="bullet">
    /// <item>For new roads, a frame in the Selected slot (<see cref="PanelFrame"/>):
    /// it edits the road tool's chosen road (<see cref="RoadTool.Section"/>), as the
    /// rest of the roads menu does. New roads are built with it, and the upgrade tool
    /// (U) rebuilds a built road with it through <c>SetCrossSectionCommand</c>. The
    /// pick button (or Ctrl+click with the upgrade tool) takes a built road's lanes
    /// to start from. Opened from the roads menu; shown while the road tool draws
    /// or upgrades.</item>
    /// <item>For a built road, the Lanes page of its card (<see cref="RoadInspector"/>):
    /// the road's own lanes as a draft (<see cref="LaneDraft"/>), changed in place;
    /// the price of rebuilding it with them shows under the editor, and one button
    /// rebuilds it (<c>SetCrossSectionCommand</c>: permissions, costs and phased
    /// roadworks as for any rebuild). The card's Edit opens this page.</item>
    /// </list>
    /// Other systems add blocks under the selected strip's rows with
    /// <see cref="RegisterSection"/>, and <see cref="LaneStrip"/> draws a road's
    /// lanes anywhere else.
    /// </summary>
    public sealed class LaneEditorHud : MonoBehaviour
    {
        static readonly List<LaneEditorSection> s_Sections = new List<LaneEditorSection>();
        static bool s_SectionsChanged;

        /// <summary>The road card's page.</summary>
        internal const string LanesPage = "Lanes";

        /// <summary>The frame's id, in the Selected slot.</summary>
        const string FrameId = "lanes";

        /// <summary>Whether the player has the lane editor for new roads open (it shows while the road tool draws or upgrades).</summary>
        public static bool Open { get; set; }

        /// <summary>The blocks other systems added, in order.</summary>
        internal static IReadOnlyList<LaneEditorSection> Sections => s_Sections.ToArray();

        /// <summary>Adds or replaces (same id) a block of the lane editor.</summary>
        public static void RegisterSection(LaneEditorSection section)
        {
            s_Sections.RemoveAll(s => s.Id == section.Id);
            s_Sections.Add(section);
            s_Sections.Sort((a, b) => a.Order.CompareTo(b.Order));
            s_SectionsChanged = true;
        }

        /// <summary>Removes a block of the lane editor.</summary>
        public static void UnregisterSection(string id)
        {
            if (s_Sections.RemoveAll(s => s.Id == id) > 0) s_SectionsChanged = true;
        }

        /// <summary>The roads menu's button that opens and closes the lane editor.</summary>
        public static void RegisterOptions(RoadTool road)
        {
            HudRegistry.Register(new HudMenuOption
            {
                Id = "road.lanes", Group = "Roads", Row = "street", Order = 399,
                Name = "Lane editor: add, remove and change single lanes of the chosen road", LucideIcon = "rows-3",
                IsSelected = () => Open,
                Select = () =>
                {
                    Open = !Open;
                    if (Open && road != null && !Shows(road.CurrentMode)) road.SetMode(RoadTool.Mode.StraightRoad);
                },
            });
        }

        /// <summary>The road tool's modes the editor shows in: drawing and upgrading roads.</summary>
        static bool Shows(RoadTool.Mode mode) =>
            mode == RoadTool.Mode.StraightRoad || mode == RoadTool.Mode.CurvedRoad || mode == RoadTool.Mode.Upgrade || mode == RoadTool.Mode.Grid;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sections.Clear();
            s_SectionsChanged = false;
            Open = false;
        }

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<LaneEditorHud>() != null)
            {
                return;
            }

            new GameObject("Lane Editor UI").AddComponent<LaneEditorHud>();
        }

        RoadTool m_Tool;

        // ---------- New roads: the frame ----------

        PanelFrame m_Frame;
        LaneEditorView m_New;
        bool m_ShownPicking;
        RoadTool.Mode m_ShownMode;

        /// <summary>True while the frame closes because the road tool put the editor away, not the player.</summary>
        bool m_Hiding;

        // ---------- A built road: the card's page (#733) ----------

        LaneEditorView m_Built;
        LaneDraft m_Draft;
        Entity m_Segment;
        float3 m_SegmentMiddle;
        uint m_BuiltVersion = uint.MaxValue;
        bool m_BuiltMay = true;

        /// <summary>The rebuilds sent, one a piece of road, until the simulation has made or refused them; and why one was refused.</summary>
        List<RebuildStreetCommand> m_Pending;
        string m_PendingRefusal;

        /// <summary>
        /// Whether the rebuild takes the whole street (#412): every piece of it built as this one
        /// is (<see cref="RoadTool.StreetPieces"/>), rather than this stretch only; and those
        /// pieces, this one first, and their length.
        /// </summary>
        bool m_WholeStreet;
        List<Entity> m_StreetPieces = new List<Entity>();
        double m_StreetMetres;

        void Start()
        {
            m_Tool = FindAnyObjectByType<RoadTool>();

            m_New = new LaneEditorView(() => RoadTool.Section, change =>
            {
                CrossSection next = change(RoadTool.Section)?.Tidy();
                if (next == null || next.Validate().Count > 0) return false;
                RoadTool.Section = next;
                return true;
            })
            {
                HeaderTools = NewRoadTools,
                Footer = body => body.Add(Ui.Text("New roads get these lanes. The upgrade tool (U) rebuilds a road with them, priced and phased like any rebuild.", "os-note")),
            };
            // TRANSLATORS: A text in the lane editor hud, beside the road icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(FrameId, HudSlot.Selected, IconKind.Road, "Lanes", pinnable: false);
            m_Frame.Root.AddToClassList("os-lane-frame");
            m_Frame.Body.Add(m_New.Root);
            m_Frame.Closed += () =>
            {
                if (m_Hiding) return;
                Open = false;
                RoadTool.PickingLanes = false;
            };
            HudRegistry.Register(new HudPanel { Id = FrameId, Root = m_Frame.Root });

            m_Built = new LaneEditorView(() => m_Draft?.Draft, change => m_Draft != null && m_Draft.Edit(change))
            {
                HeaderTools = BuiltRoadTools,
                Footer = BuiltRoadFooter,
                Side = () => BuiltSides.Road,
            };
            NetworkPieceCard.AddPage(NetworkPiece.Segment, LanesPage, FillBuiltPage, ShowsBuiltPage);

            RoadTool.LanesPicked += OnLanesPicked;
            Translations.Changed += MarkDirty;
        }

        void OnDestroy()
        {
            RoadTool.LanesPicked -= OnLanesPicked;
            Translations.Changed -= MarkDirty;
            m_Frame?.Dispose();
        }

        void MarkDirty()
        {
            m_New?.MarkDirty();
            m_Built?.MarkDirty();
        }

        void OnLanesPicked()
        {
            Open = true;
            m_New.Forget();
        }

        void Update()
        {
            if (m_Frame == null)
            {
                return;
            }

            if (m_Tool == null)
            {
                m_Tool = FindAnyObjectByType<RoadTool>();
            }

            UpdateNewRoads();
            UpdateBuiltRoad();
            s_SectionsChanged = false;
        }

        void UpdateNewRoads()
        {
            bool shown = Open && m_Tool != null && Shows(m_Tool.CurrentMode);
            if (shown && !m_Frame.IsOpen)
            {
                m_Frame.Open();
                m_New.MarkDirty();
            }
            else if (!shown && m_Frame.IsOpen)
            {
                // Put away with the road tool, kept open for when it comes back.
                m_Hiding = true;
                m_Frame.Close();
                m_Hiding = false;
            }

            if (!shown)
            {
                return;
            }

            if (m_New.Dirty || s_SectionsChanged || !ReferenceEquals(RoadTool.Section, m_New.Shown) ||
                m_ShownPicking != RoadTool.PickingLanes || m_ShownMode != m_Tool.CurrentMode)
            {
                m_ShownPicking = RoadTool.PickingLanes;
                m_ShownMode = m_Tool.CurrentMode;
                m_New.Redraw();
            }
        }

        /// <summary>The frame's buttons: take a built road's lanes, the upgrade tool, back to the preset.</summary>
        void NewRoadTools(VisualElement header)
        {
            CrossSection section = RoadTool.Section;
            header.Add(LaneButton("crosshair", Translations.Mark("Take a built road's lanes: click it next (or Ctrl+click it with the upgrade tool)"),
                RoadTool.PickingLanes, m_Tool != null, () =>
                {
                    bool picking = !RoadTool.PickingLanes;
                    if (m_Tool.CurrentMode != RoadTool.Mode.Upgrade) m_Tool.SetMode(RoadTool.Mode.Upgrade);
                    RoadTool.PickingLanes = picking;
                }));

            Button upgrade = Ui.IconButton(IconKind.RoadUpgrade, "Rebuild built roads with these lanes: the upgrade tool (U)", () =>
            {
                RoadTool.PickingLanes = false;
                m_Tool?.SetMode(RoadTool.Mode.Upgrade);
            });
            upgrade.SetSelected(m_Tool != null && m_Tool.CurrentMode == RoadTool.Mode.Upgrade && !RoadTool.PickingLanes);
            header.Add(upgrade);

            CrossSection preset = string.IsNullOrEmpty(section.Id) ? null : RoadPresets.Get(section.Id, GameSetup.Current.TrafficSides);
            header.Add(LaneButton("undo-2", Translations.Mark("Back to the preset, as it comes"), false, preset != null, () =>
            {
                m_New.Forget();
                m_New.Edit(_ => preset);
            }));
        }

        // ---------- A built road's lanes, in place (#733) ----------

        /// <summary>A road's card has the page for roads and streets; railways and tram tracks keep the upgrade tool.</summary>
        static bool ShowsBuiltPage(EntityManager em, InspectTarget target)
        {
            CrossSection section = SegmentCrossSection.Read(em, target.Entity);
            return section != null && section.Network == TrackNetwork.Road;
        }

        void FillBuiltPage(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity segment = target.Entity;
            if (segment != m_Segment || m_Draft == null)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                m_Segment = segment;
                m_SegmentMiddle = data.Curve.Position(0.5f);
                m_Draft = new LaneDraft(SegmentCrossSection.Read(em, segment), data.Length);
                m_Pending = null;
                m_PendingRefusal = null;
                m_WholeStreet = false;
                ReadStreet(em);
                m_BuiltVersion = RoadNetworkEditor.GetDrawnVersion(em);
                m_Built.Forget();
            }

            // A line or lane clicked with the marking tool opens the page at its strip (#1406).
            if (s_StripOf == segment)
            {
                m_Built.Select(math.min(s_Strip, m_Draft.Draft.Lanes.Count - 1));
                s_StripOf = Entity.Null;
            }

            if (m_Built.Dirty) RedrawBuilt(em);
            view.Keep(m_Built.Root);
        }

        static Entity s_StripOf;
        static int s_Strip;

        /// <summary>Opens a built road's lanes with a strip selected (#1406).</summary>
        internal static void OpenStrip(Entity segment, int strip)
        {
            s_StripOf = segment;
            s_Strip = strip;
            NetworkPieceCard.Open(RoadInspector.Instance, new InspectTarget(segment), LanesPage);
        }

        void UpdateBuiltRoad()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_Draft == null || world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            CollectRebuild();
            if (!em.Exists(m_Segment) || !em.HasComponent<RoadSegment>(m_Segment))
            {
                m_Draft = null;
                m_Segment = Entity.Null;
                return;
            }

            // The road rebuilt (by this page or anyone): the draft follows what is built.
            uint version = RoadNetworkEditor.GetDrawnVersion(em);
            if (version != m_BuiltVersion)
            {
                m_BuiltVersion = version;
                RoadSegment data = em.GetComponentData<RoadSegment>(m_Segment);
                CrossSection now = SegmentCrossSection.Read(em, m_Segment);
                if (!LaneDraft.Same(now, m_Draft.Built))
                {
                    m_Draft.Follow(now, data.Length);
                    m_Built.MarkDirty();
                }

                int pieces = m_StreetPieces.Count;
                ReadStreet(em);
                if (pieces != m_StreetPieces.Count) m_Built.MarkDirty();
            }

            if (!NetworkPieceCard.OnScreen(m_Built.Root))
            {
                return;
            }

            if (m_Built.Dirty || s_SectionsChanged || Core.Politics.GovernanceSession.LocalMay(BuiltPermission()) != m_BuiltMay)
            {
                RedrawBuilt(em);
            }
        }

        void RedrawBuilt(EntityManager em)
        {
            m_BuiltMay = Core.Politics.GovernanceSession.LocalMay(BuiltPermission());
            m_Built.Redraw();
        }

        /// <summary>What rebuilding the road needs: the state's office for a state road (or one made one), the roads office otherwise.</summary>
        string BuiltPermission()
        {
            if (m_Draft == null) return Core.Politics.Permissions.RoadsBuild;
            if (RoadCosts.IsState(m_Draft.Built)) return RoadCosts.StatePermission(m_Draft.Built);
            if (RoadCosts.IsState(m_Draft.Draft)) return RoadCosts.StatePermission(m_Draft.Draft);
            return Core.Politics.Permissions.RoadsBuild;
        }

        /// <summary>The sides traffic keeps to on the built road (#1729): its lanes are shown and changed as they lie.</summary>
        TrafficSides BuiltSides
        {
            get
            {
                World world = World.DefaultGameObjectInjectionWorld;
                return world != null && world.IsCreated && world.EntityManager.Exists(m_Segment) ? SegmentSides.Of(world.EntityManager, m_Segment) : SegmentSides.OfMap;
            }
        }

        /// <summary>The page's buttons: back to the road as built, and the upgrade tool with these lanes for other roads.</summary>
        void BuiltRoadTools(VisualElement header)
        {
            header.Add(LaneButton("undo-2", Translations.Mark("Back to the road as built"), false, m_Draft != null && m_Draft.Changed, () =>
            {
                m_Draft?.Reset();
                m_Built.Forget();
            }));
            header.Add(Ui.IconButton(IconKind.RoadUpgrade, "Rebuild other roads with these lanes: the upgrade tool (U)", () =>
            {
                if (m_Draft != null) RoadTool.EditRoad(SegmentSides.Relaid(m_Draft.Draft, BuiltSides, SegmentSides.OfMap)); // a road in hand is laid out for the map's side (#1729)
            }));
        }

        /// <summary>Under the editor: what rebuilding costs, the button that does it, and why it was refused.</summary>
        void BuiltRoadFooter(VisualElement body)
        {
            if (m_Draft == null)
            {
                return;
            }

            // This stretch or the whole street (#412), when the street has more built alike.
            bool street = m_WholeStreet && m_StreetPieces.Count > 1;
            if (m_StreetPieces.Count > 1)
            {
                var scope = Ui.Box("os-row", "os-lane-row");
                // TRANSLATORS: A button label in the lane editor hud. Short text: keep the translation short too
                Button stretch = Ui.Button("This stretch", () => SetWholeStreet(false));
                // TRANSLATORS: A tooltip in the lane editor hud. {0} is a length
                stretch.tooltip = Translations.T("Rebuild this stretch only: {0}", DisplayUnits.Length((float)m_Draft.Metres));
                stretch.SetSelected(!street);
                // TRANSLATORS: A button label in the lane editor hud. Short text: keep the translation short too
                Button whole = Ui.Button("Whole street", () => SetWholeStreet(true));
                // TRANSLATORS: A tooltip in the lane editor hud. {0} is the count; {1} is a length
                whole.tooltip = Translations.T("Rebuild the {0} stretches of this street built like this one: {1}", m_StreetPieces.Count, DisplayUnits.Length((float)m_StreetMetres));
                whole.SetSelected(street);
                scope.Add(stretch);
                scope.Add(whole);
                body.Add(scope);
            }

            var row = Ui.Box("os-row", "os-lane-row", "os-lane-rebuild");
            bool changed = m_Draft.Changed;
            long cents = street && changed ? RoadCosts.Upgrade(m_Draft.Built, m_Draft.Draft, m_StreetMetres).Total : m_Draft.PriceCents;
            World worksWorld = World.DefaultGameObjectInjectionWorld;
            var tunnel = new RoadBills.TunnelRebuild();
            WoodOnClick wood = default;
            if (changed && worksWorld != null && worksWorld.IsCreated)
            {
                // In a tunnel (#1758): lanes that need wider bores are tunnel works, which close it, at their own price.
                tunnel = TunnelLanesOf(worksWorld.EntityManager, street);
                // A lane is kept open, at a price, only on the pieces that are not tunnel works: the commands charge none for those.
                bool allWorks = street ? tunnel.Works && tunnel.WorksMetres >= m_StreetMetres - 0.005 : tunnel.Works;
                if (!allWorks)
                {
                    long open = street ? RoadWorksRules.OpenRoadCents(cents, m_StreetMetres, tunnel.WorksMetres) : cents;
                    body.Add(WorksRow(worksWorld.EntityManager, open, out long traffic)); // a lane open, or the road closed (#730)
                    cents += traffic;
                }

                cents += tunnel.Cents;
                if (m_Draft.Widens) wood = WoodOnClick.Of(RebuildStreetCommand.WoodOf(worksWorld.EntityManager, RebuildPieces())); // #1823
                cents += wood.FeeCents;
            }

            // The ground beside it and its bridge's wider deck (#1765): paid with the rest, so in the price.
            WideningPlan wider = changed && worksWorld != null && worksWorld.IsCreated ? WideningOf(worksWorld.EntityManager, street) : default;
            cents += wider.Cents;
            var rebuild = new Button(Rebuild);
            rebuild.AddToClassList("os-primary");
            rebuild.AddToClassList("os-lane-rebuild-button");
            rebuild.Add(new Icon(IconKind.Construction).Classes("os-lead-sm"));
            // TRANSLATORS: A text in the lane editor hud. Short text: keep the translation short too
            rebuild.Add(Ui.Raw(changed ? DisplayUnits.Money(cents / 100.0) : Translations.T("As built")));
            Ui.LocaliseTooltip(rebuild, "Rebuild the road with these lanes, priced and phased like any rebuild");
            rebuild.SetEnabled(changed && m_BuiltMay && m_Pending == null && tunnel.Problem == null && wider.Refusal == null);
            row.Add(rebuild);
            body.Add(row);

            if (tunnel.Problem != null)
            {
                body.Add(Ui.Raw(Translations.T(tunnel.Problem), "os-note", "os-lane-refusal"));
            }
            else if (tunnel.Works)
            {
                // TRANSLATORS: A note under the lane editor's price when the road runs in a tunnel that must be made wider for the new lanes. {0} is an amount of money (already in the price above); {1} is a number of days
                body.Add(Ui.Raw(Translations.T("Tunnel works: {0}, {1} days.", DisplayUnits.Money(tunnel.Cents / 100.0), tunnel.Days)
                    + " " + (tunnel.HalfOpen ? Translations.T("Half of it stays open.") : Translations.T("It is closed meanwhile.")), "os-note"));
            }
            else if (tunnel.Keeps)
            {
                // TRANSLATORS: A note under the lane editor's price when the road runs in a tunnel and the new lanes are narrower than the tunnel. Nothing is paid back for the spare room
                body.Add(Ui.Text("The tunnel stays as wide as it was dug.", "os-note"));
            }

            if (wider.Refusal != null)
            {
                body.Add(Ui.Raw(Translations.T(wider.Refusal), "os-note", "os-lane-refusal"));
            }
            else if (wider.BridgeCents > 0)
            {
                // TRANSLATORS: A note under the lane editor's price when the new lanes need a wider bridge. {0} is an amount of money (already in the price above); {1} is a number of days
                body.Add(Ui.Raw(Translations.T("The bridge is made wider: {0}, {1} days.", DisplayUnits.Money(wider.BridgeCents / 100.0), wider.BridgeDays), "os-note"));
            }

            if (wood.Locked != null && wood.Locked != m_PendingRefusal) body.Add(Ui.Raw(Translations.T(wood.Locked), "os-note", "os-lane-refusal")); // the button offers to ask the state
            else if (wood.Locked == null && !string.IsNullOrEmpty(wood.Note)) body.Add(Ui.Raw(wood.Note, "os-note"));

            if (m_PendingRefusal != null)
            {
                body.Add(Ui.Raw(Translations.T(m_PendingRefusal), "os-note", "os-lane-refusal"));
            }
        }

        /// <summary>
        /// The tunnels' side of the rebuild, as the commands will find it (#1758, <see cref="RoadBills.TunnelRebuild"/>):
        /// each piece planned as <see cref="Rebuild"/> sends it and in that order, the method set up once in each
        /// tunnel the street runs through, the days of a tunnel's pieces one after another.
        /// </summary>
        RoadBills.TunnelRebuild TunnelLanesOf(EntityManager em, bool street)
        {
            var sum = new RoadBills.TunnelRebuild();
            TerraformContext context = GameSession.TerraformContext;
            bool asState = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);
            sum.Add(em, m_Segment, m_Draft.Draft, context, asState);
            if (street)
            {
                foreach (Entity piece in m_StreetPieces)
                {
                    if (piece != m_Segment && em.Exists(piece) && em.HasComponent<RoadSegment>(piece))
                    {
                        sum.Add(em, piece, RoadNetworkEditor.ForSegment(em, piece, RoadNetworkEditor.InHand(em, m_Segment, m_Draft.Draft)), context, asState);
                    }
                }
            }

            return sum;
        }

        /// <summary>The ground works and wider bridges of the rebuild, over the stretch or the street's pieces; the first refusal (#1765).</summary>
        WideningPlan WideningOf(EntityManager em, bool street)
        {
            WideningPlan sum = BridgeBills.Widening(em, m_Segment, m_Draft.Draft, GameSession.TerraformContext, RoadTool.CloseRoadForWorks);
            if (!street) return sum;
            foreach (Entity piece in m_StreetPieces)
            {
                if (piece == m_Segment || !em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                WideningPlan one = BridgeBills.Widening(em, piece, RoadNetworkEditor.ForSegment(em, piece, RoadNetworkEditor.InHand(em, m_Segment, m_Draft.Draft)), GameSession.TerraformContext, RoadTool.CloseRoadForWorks);
                sum.Refusal ??= one.Refusal;
                sum.Cents += one.Cents;
                sum.BridgeCents += one.BridgeCents;
                sum.BridgeDays = math.max(sum.BridgeDays, one.BridgeDays);
            }

            return sum;
        }

        /// <summary>
        /// How the rebuild's works are done (issue #730): a lane open, longer and with traffic
        /// management to pay (<paramref name="traffic"/>), or the road closed. The same choice as the
        /// upgrade tool's.
        /// </summary>
        VisualElement WorksRow(EntityManager em, long cents, out long traffic)
        {
            long open = RoadBills.TrafficManagementCents(em, m_Draft.Built, m_Draft.Draft, cents, GameSession.TerraformContext, false);
            traffic = RoadTool.CloseRoadForWorks ? 0 : open;
            var row = Ui.Box("os-row", "os-lane-row");
            if (RoadWorksSystem.ReworkedWidth(m_Draft.Built, m_Draft.Draft) <= 0f || GameSession.TerraformContext != TerraformContext.Game) return row;
            void Choice(string icon, bool close, string tip)
            {
                Button b = Ui.Button(string.Empty, () =>
                {
                    RoadTool.CloseRoadForWorks = close;
                    m_Built.MarkDirty();
                });
                b.Add(new Icon(icon).Classes("os-lead-sm"));
                b.tooltip = tip;
                b.SetSelected(RoadTool.CloseRoadForWorks == close);
                row.Add(b);
            }

            bool street = m_WholeStreet && m_StreetPieces.Count > 1;
            float metres = (float)(street ? m_StreetMetres / m_StreetPieces.Count : m_Draft.Metres);
            float reworked = RoadWorksSystem.ReworkedWidth(m_Draft.Built, m_Draft.Draft);
            int Days(bool phased) => ConstructionSpeeds.Days(RoadWorksRules.Current.RebuildDays(m_Draft.Draft.Class, metres, reworked, phased), Core.Setup.GameSetup.Current.ConstructionSpeed);
            // TRANSLATORS: A tooltip in the lane editor hud. {0} is a number of days; {1} is an amount of money
            Choice("traffic-cone", false, Translations.T("Keep a lane open: about {0} days, and {1} for signs, cones and barriers", Days(true), DisplayUnits.Money(open / 100.0)));
            // TRANSLATORS: A tooltip in the lane editor hud. {0} is a number of days
            Choice("construction", true, Translations.T("Close the road: about {0} days, and traffic goes round", Days(false)));
            return row;
        }

        void Rebuild()
        {
            if (m_Draft == null || !m_Draft.Changed || m_Pending != null)
            {
                return;
            }

            m_PendingRefusal = null;
            m_Pending = RebuildStreetCommand.Of(RebuildPieces()); // one work (#1823)
            foreach (RebuildStreetCommand command in m_Pending) SentCommands.Send(command);
            m_Built.MarkDirty();
        }

        /// <summary>What the rebuild button orders: this stretch, or each piece of the street.</summary>
        List<SetCrossSectionCommand> RebuildPieces()
        {
            var pieces = new List<SetCrossSectionCommand>();
            bool asState = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);
            pieces.Add(new SetCrossSectionCommand(m_SegmentMiddle, m_Draft.Draft) { AsState = asState, CloseRoad = RoadTool.CloseRoadForWorks });
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_WholeStreet && world != null && world.IsCreated)
            {
                // The rest of the street built alike, each piece by its middle (#412).
                EntityManager em = world.EntityManager;
                foreach (Entity piece in m_StreetPieces)
                {
                    if (piece == m_Segment || !em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                    float3 middle = em.GetComponentData<RoadSegment>(piece).Curve.Position(0.5f);
                    CrossSection alike = RoadNetworkEditor.ForSegment(em, piece, RoadNetworkEditor.InHand(em, m_Segment, m_Draft.Draft));   // #1729: each for its own side
                    pieces.Add(new SetCrossSectionCommand(middle, alike) { AsState = asState, CloseRoad = RoadTool.CloseRoadForWorks });
                }
            }

            return pieces;
        }

        void SetWholeStreet(bool whole)
        {
            m_WholeStreet = whole;
            m_Built.MarkDirty();
        }

        /// <summary>The pieces of this road's street built as it is, and their length.</summary>
        void ReadStreet(EntityManager em)
        {
            m_StreetPieces = RoadTool.StreetPieces(em, m_Segment);
            m_StreetMetres = 0;
            foreach (Entity piece in m_StreetPieces) m_StreetMetres += em.GetComponentData<RoadSegment>(piece).Length;
        }

        /// <summary>The rebuild made redraws with the road's version; one refused says why.</summary>
        void CollectRebuild()
        {
            if (m_Pending == null)
            {
                return;
            }

            // Done when every piece is rebuilt or refused; the first refusal is told.
            string refusal = null;
            foreach (RebuildStreetCommand sent in m_Pending)
            {
                RebuildStreetCommand done = SentCommands.Result(sent); // in a session, the copy that applied (issue #544)
                if (!done.Done) return;
                refusal ??= done.Reason;
            }

            m_PendingRefusal = refusal;
            m_Pending = null;
            m_Built.MarkDirty();
        }

        internal static Button LaneButton(string icon, [Localised] string name, bool selected, bool enabled, Action clicked)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-icon-button");
            button.Add(new Icon(icon));
            Ui.LocaliseTooltip(button, name);
            button.SetSelected(selected);
            button.SetEnabled(enabled);
            return button;
        }
    }
}
