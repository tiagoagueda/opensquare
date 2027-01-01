using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using OpenSquare.Core.Localization;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Road building and bulldozing. Shows a preview that snaps exactly like the
    /// simulation will, and hands the result to the simulation as a command.
    ///
    /// Keys: 1 straight road, 2 curved road, 3 bulldoze, Esc or right click to
    /// cancel the current road (a second press leaves the tool). While drawing:
    /// G slope mode, B bridge type, [ and ] the height of new road
    /// ends above the ground (Shift for 5 m steps).
    ///
    /// The HUD shows the tool buttons and the hint (see Hint).
    /// </summary>
    public sealed partial class RoadTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            StraightRoad,
            CurvedRoad,
            Bulldoze,
            /// <summary>Click a road to rebuild it with the tool's cross-section (preset and supplements).</summary>
            Upgrade,
            /// <summary>Click a junction, or a point along a road, to change who goes first there.</summary>
            Junction,

            /// <summary>Places a roundabout on a junction, on a road or on open ground.</summary>
            Roundabout,

            /// <summary>Draws a rectangle of streets (issue #686, RoadTool.Grid.cs).</summary>
            Grid,

            /// <summary>Paints a speed limit over an area (issue #734, RoadTool.SpeedZone.cs).</summary>
            SpeedZone,

            /// <summary>Paints lorry routes and bans over roads (issue #736, RoadTool.LorryRoutes.cs).</summary>
            LorryRoutes,

            /// <summary>Draws a low-traffic neighbourhood round streets (issue #735, RoadTool.LowTraffic.cs).</summary>
            LowTraffic,
        }

        /// <summary>A junction (or a point along a road) the junction tool picked, for the junction panel.</summary>
        public struct JunctionPick
        {
            public bool Has;

            /// <summary>Where the player clicked: the node's position, or the point on the road.</summary>
            public float3 Point;

            /// <summary>The node, or Entity.Null when the point is along a road with no node yet.</summary>
            public Entity Node;
        }

        /// <summary>What the junction tool picked; the junction panel shows it.</summary>
        public static JunctionPick Picked { get; private set; }

        /// <summary>Raised when <see cref="Picked"/> changes.</summary>
        public static event System.Action PickChanged;

        public static void ClearPick()
        {
            Picked = default;
            PickChanged?.Invoke();
        }

        // ---------- Editing what is built (#412, M12 G1) ----------

        /// <summary>
        /// Opens a junction's edit window (#412): the junction tool in hand,
        /// with <paramref name="node"/> picked, so its panel shows. From the
        /// junction's card, or a click on a junction with the upgrade tool.
        /// </summary>
        public static void EditJunction(float3 point, Entity node)
        {
            if (s_Instance == null) return;
            if (s_Instance.m_Mode != Mode.Junction) s_Instance.SetMode(Mode.Junction);
            Picked = new JunctionPick { Has = true, Point = point, Node = node };
            PickChanged?.Invoke();
        }

        /// <summary>
        /// Opens a road's edit (#412): the upgrade tool in hand with the road's
        /// own lanes taken (<see cref="Section"/>, as Ctrl+click does), so the
        /// roads menu and the lane editor start from what is built; a click on
        /// the road then rebuilds it with the changes.
        /// </summary>
        public static void EditRoad(CrossSection built)
        {
            if (s_Instance == null) return;
            if (built != null)
            {
                Section = built;
                LanesPicked?.Invoke();
            }

            if (s_Instance.m_Mode != Mode.Upgrade) s_Instance.SetMode(Mode.Upgrade);
        }

        /// <summary>Metres round a road's end that still pick it, and the least round a junction.</summary>
        const float EndPickRadius = 3f, JunctionPickMin = 4f, JunctionPickMax = 20f;

        /// <summary>
        /// The node whose junction covers <paramref name="p"/> (issues #411,
        /// #412): a node where three or more roads meet, within the length its
        /// roads are trimmed back for it (the junction's own area), or, with
        /// <paramref name="ends"/>, a road's dead end within a few metres. A
        /// bend between two roads is not a junction: the road is picked there.
        /// Entity.Null when there is none.
        /// </summary>
        public static Entity NodeAt(EntityManager em, float3 p, bool ends)
        {
            return PickedNode(em, RoadNetworkEditor.FindNode(em, p, JunctionPickMax), p, ends);
        }

        /// <summary>As <see cref="NodeAt"/>, of the two ends of a road alone: on a bridge, not what lies under it (#1765).</summary>
        public static Entity NodeOn(EntityManager em, Entity segment, float3 p, bool ends)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float Away(Entity node) => math.distancesq(em.GetComponentData<RoadNode>(node).Position.xz, p.xz);
            Entity nearer = Away(s.End) < Away(s.Start) ? s.End : s.Start;
            return PickedNode(em, nearer, p, ends);
        }

        static Entity PickedNode(EntityManager em, Entity node, float3 p, bool ends)
        {
            if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return Entity.Null;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            float d = math.distance(em.GetComponentData<RoadNode>(node).Position.xz, p.xz);
            if (arms.Length == 1) return ends && d <= EndPickRadius ? node : Entity.Null;
            if (arms.Length < 3) return Entity.Null;
            float reach = JunctionPickMin;
            foreach (NodeSegment arm in arms)
            {
                if (!em.HasComponent<RoadSegment>(arm.Segment)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(arm.Segment);
                reach = math.max(reach, s.Start == node ? s.StartTrim : s.EndTrim);
            }

            return d <= math.min(reach, JunctionPickMax) ? node : Entity.Null;
        }

        /// <summary>A junction the upgrade tool's click opens rather than rebuilds a road at (#412).</summary>
        static Entity EditableJunctionAt(EntityManager em, float3 p) => NodeAt(em, p, ends: false);

        /// <summary>
        /// True while the upgrade tool's next click takes a built road's lanes into
        /// <see cref="Section"/> instead of rebuilding the road (the lane editor's
        /// pick button; Ctrl+click does the same). Cleared by the pick.
        /// </summary>
        public static bool PickingLanes { get; set; }

        /// <summary>Raised when a built road's lanes were taken into <see cref="Section"/>.</summary>
        public static event System.Action LanesPicked;

        const float PreviewY = 0.8f;

        static CrossSection s_Section;

        /// <summary>
        /// The cross-section new roads are built with: a preset, maybe changed with
        /// <see cref="CrossSectionEdits"/>. Defaults to the default preset for the
        /// game's traffic side. Set by the road panel and the <c>road</c> console command.
        /// Taking up a vacuum tube starts it elevated, 7 m up; leaving it for other
        /// track gives back the slope mode and height from before (#1179, <see cref="Core.Rail.TubeLineParts.ToolOnPick"/>).
        /// </summary>
        public static CrossSection Section
        {
            get => s_Section ??= WithStarterLines(RoadNetworkEditor.DefaultCrossSection());
            set
            {
                bool wasTube = RoadMeshBuilder.IsTube(s_Section), isTube = RoadMeshBuilder.IsTube(value);
                s_Section = value?.Clone();
                if (wasTube == isTube) return;
                (RoadVerticalMode mode, float elevation) = Core.Rail.TubeLineParts.ToolOnPick(wasTube, isTube, Vertical, s_Elevation, s_BeforeTube);
                if (isTube) s_BeforeTube = (Vertical, s_Elevation);
                if (mode != Vertical) SetVertical(mode);
                s_Elevation = elevation;
            }
        }

        /// <summary>The slope mode and height before a vacuum tube was taken up, given back when it is left.</summary>
        static (RoadVerticalMode mode, float elevation) s_BeforeTube;

        /// <summary>
        /// Whether a street picked from the roads menu comes with its starter
        /// water main and low-voltage cable (issue #638); off, the streets are
        /// bare. This machine's choice (the road menu's switch), not the city's.
        /// </summary>
        public static bool StarterLines { get; set; } = true;

        /// <summary>
        /// A preset as the road tool takes it: with its starter lines while
        /// <see cref="StarterLines"/> is on, leaving out a utility the scenario
        /// still locks and a line another level of government owns (issue #818:
        /// a road holding one could not be removed by the city).
        /// </summary>
        public static CrossSection WithStarterLines(CrossSection preset)
        {
            if (preset == null || !StarterLines)
            {
                return preset;
            }

            return RoadPresets.WithStarterLines(preset, MayLayLine);
        }

        static bool MayLayLine(RoadSupplement line)
        {
            (Core.Networks.UtilityKind kind, ushort rating) = RoadSupplements.Module(line);
            Core.Utilities.LineType type = Core.Utilities.UtilityCatalog.ForModule(kind, rating);
            if (type != null && Core.Utilities.Transmission.StateOwns(Core.Utilities.UtilityRules.Current, type))
            {
                return false;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated || Simulation.Utilities.UtilityEditor.Unlocked(world.EntityManager, kind);
        }

        /// <summary>
        /// How new roads meet the ground: follow the terrain, or a constant slope
        /// from end to end with the ground cut and filled, or with viaducts where
        /// the road runs high. Set by the toolbar, the G key and the <c>road slope</c> console command.
        /// </summary>
        public static RoadVerticalMode Vertical { get; set; }

        /// <summary>The size of roundabout the roundabout tool places. Set by the roads menu and the <c>road roundabout</c> console command.</summary>
        public static RoundaboutSize RoundaboutSize { get; set; } = RoundaboutSize.SingleLane;

        /// <summary>Metres below the ground of the roundabouts placed (#1679); 0 for on it.</summary>
        public static float RoundaboutDepth { get; set; }

        float m_RoundaboutPlannedDepth;

        /// <summary>Raised when <see cref="Vertical"/> changes through <see cref="SetVertical"/>.</summary>
        public static event System.Action VerticalChanged;

        public static void SetVertical(RoadVerticalMode mode)
        {
            Vertical = mode;
            VerticalChanged?.Invoke();
        }

        /// <summary>The next vertical mode, for the G key.</summary>
        public static RoadVerticalMode NextVertical(RoadVerticalMode mode) => mode switch
        {
            RoadVerticalMode.FollowTerrain => RoadVerticalMode.ConstantSlopeGraded,
            RoadVerticalMode.ConstantSlopeGraded => RoadVerticalMode.ConstantSlopeElevated,
            RoadVerticalMode.ConstantSlopeElevated => RoadVerticalMode.ConstantSlopeTunnel,
            _ => RoadVerticalMode.FollowTerrain,
        };

        /// <summary>
        /// The bridge type new elevated roads are built with; Auto picks the
        /// cheapest that does each span. Set by the roads and tracks menus, the bridge key and the
        /// <c>road bridge</c> console command.
        /// </summary>
        public static BridgeStyle Bridge { get; private set; }

        /// <summary>
        /// The design within that type (#1765) and the form of the piers; 0 for the type's first design and its own piers.
        /// Set with <see cref="Bridge"/> by <see cref="ChooseBridge"/>.
        /// </summary>
        public static BridgeForm BridgeForm { get; private set; }
        public static BridgePierForm Piers { get; set; }

        /// <summary>New elevated roads get bridges of this design.</summary>
        public static void ChooseBridge(BridgeStyle style, BridgeForm form = BridgeForm.Standard)
        {
            Bridge = style;
            BridgeForm = style == BridgeStyle.Auto ? BridgeForm.Standard : form;
        }

        /// <summary>The longest stretch without piers the road being drawn must cross, metres, and whether it is straight there; 0 with nothing drawn: what the bridge menu greys designs by.</summary>
        public (float Metres, bool Straight) BridgeGap()
        {
            (float metres, bool straight) = (0f, true);
            if (m_Plan == null || !m_HasPreviewCurve) return (metres, straight);
            foreach (BridgeDesign d in m_Plan.Bridges)
            {
                if (d.LongestGap > metres) (metres, straight) = (d.LongestGap, d.GapStraight);
            }

            return (metres, straight);
        }

        /// <summary>The longest span of the road being drawn, or one that opens for ships, where the game picks its bridges; none (length 0) else: what the bridge menu explains.</summary>
        public BridgeSpan PickedSpan()
        {
            BridgeSpan longest = default;
            if (Bridge != BridgeStyle.Auto || m_Plan == null || !m_HasPreviewCurve) return longest;
            foreach (BridgeDesign d in m_Plan.Bridges)
            {
                BridgeSpan main = d.Main;
                if (main.Length > longest.Length) longest = main;
                foreach (BridgeStructure structure in d.Structures)
                {
                    foreach (BridgeSpan span in structure.Spans)
                    {
                        if (span.Why == BridgeWhy.Ships) return span;
                    }
                }
            }

            return longest;
        }

        /// <summary>The next bridge type, for the bridge key.</summary>
        public static BridgeStyle NextBridge(BridgeStyle style) =>
            style == BridgeStyle.VerticalLift ? BridgeStyle.Auto : style + 1;

        /// <summary>
        /// How high above the ground new road ends stand where they do not join a
        /// road, in metres (constant slopes only); below the ground (negative)
        /// when tunnelling, down to <see cref="RoadShape.MaxDepth"/>, so a road
        /// can start or end underground, e.g. low on the shore of a river it
        /// tunnels under. Set by [ and ] while drawing, the roads menu and the
        /// <c>road height</c> console command.
        /// </summary>
        public static float Elevation
        {
            get => Vertical.Tunnels() ? s_Elevation : math.max(0f, s_Elevation);
            set => s_Elevation = math.clamp(math.round(value), Vertical.Tunnels() ? -RoadShape.MaxDepth : 0f, RoadShape.MaxElevation);
        }

        /// <summary>
        /// Where new road ends stand, in words: so far above or below the ground. Once a road's start is clicked it keeps
        /// its height, so the two ends are said apart when the setting was changed since (#1748).
        /// </summary>
        public static string ElevationText()
        {
            (float start, float end) = EndHeights;
            if (start == end)
            {
                return end < 0f
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    ? Translations.T("New road ends {0} below the ground.", DisplayUnits.Length(-end))
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    : Translations.T("New road ends {0} above the ground.", DisplayUnits.Length(end));
            }

            string from = start < 0f
                // TRANSLATORS: A text in the road tool, about the road being drawn. {0} is a length
                ? Translations.T("The road starts {0} below the ground.", DisplayUnits.Length(-start))
                : start > 0f
                    // TRANSLATORS: A text in the road tool, about the road being drawn. {0} is a length
                    ? Translations.T("The road starts {0} above the ground.", DisplayUnits.Length(start))
                    // TRANSLATORS: A text in the road tool, about the road being drawn
                    : Translations.T("The road starts on the ground.");
            string to = end < 0f
                // TRANSLATORS: A text in the road tool, after "The road starts ...". {0} is a length
                ? Translations.T("It ends {0} below the ground.", DisplayUnits.Length(-end))
                : end > 0f
                    // TRANSLATORS: A text in the road tool, after "The road starts ...". {0} is a length
                    ? Translations.T("It ends {0} above the ground.", DisplayUnits.Length(end))
                    // TRANSLATORS: A text in the road tool, after "The road starts ..."
                    : Translations.T("It ends on the ground.");
            return from + " " + to;
        }

        static float s_Elevation;

        /// <summary>The height setting when the start of the road being drawn was clicked; null while none is started.</summary>
        static float? s_StartElevation;

        /// <summary>The heights of the two ends of the road being drawn, or of the next one (#1748).</summary>
        public static (float Start, float End) EndHeights => RoadShape.EndHeights(s_StartElevation, s_Elevation, Vertical.Tunnels());

        /// <summary>What new roads are built with besides their curve, slope and cross-section.</summary>
        public static RoadShape Shape
        {
            get
            {
                (float start, float end) = EndHeights;
                return new RoadShape(Bridge, start, end) { BridgeForm = BridgeForm, Piers = Piers, Walls = Walls,
                    // a bridge takes the slope of its ramps from the same choice (#1765)
                    Tunnel = Vertical.Tunnels() ? Tunnel : Vertical.Elevates() ? new TunnelWish { Ramps = Tunnel.Ramps } : default };
            }
        }

        /// <summary>
        /// What new roads' tunnels are asked for besides their method and bores (#1679): form, mooring, equipment and
        /// entrances. Set by <c>road form</c>, <c>road mooring</c>, <c>road fittings</c>, <c>road mouths</c> and <c>road portals</c>.
        /// Read back as the road or track in hand can have it (#1763, <see cref="UndergroundTunnels.Fitting(CrossSection, DigMethod?, TunnelLayout, TunnelWish)"/>):
        /// a form chosen for an avenue is not asked of a path, and is there again when the avenue is. Setting it keeps what
        /// was changed against what it read as (<see cref="TunnelWish.With"/>), so another choice made for the path leaves that form.
        /// </summary>
        public static TunnelWish Tunnel
        {
            get => UndergroundTunnels.Fitting(s_Section, Dig, Layout, s_Tunnel);
            set => s_Tunnel = s_Tunnel.With(Tunnel, value);
        }

        static TunnelWish s_Tunnel;

        /// <summary>
        /// New roads hold their cuttings and embankments with retaining walls
        /// instead of slopes (issue #571): they take only their own width, at the
        /// walls' price. Set by the roads menu's height row and the
        /// <c>road walls</c> console command.
        /// </summary>
        public static bool Walls { get; set; }
        /// How tunnels of new roads are dug, or null for the method the ground
        /// suggests. Set by the roads menu, the M key while drawing a tunnelled
        /// road and the <c>road dig</c> console command.
        /// </summary>
        public static DigMethod? Dig { get; set; }

        /// <summary>The next dig choice: suggested, cut and cover, boring machine, drill and blast, immersed tube, floating.</summary>
        public static DigMethod? NextDig(DigMethod? dig) => dig switch
        {
            null => DigMethod.CutAndCover,
            DigMethod.CutAndCover => DigMethod.TunnelBoring,
            DigMethod.TunnelBoring => DigMethod.DrillAndBlast,
            DigMethod.DrillAndBlast => DigMethod.ImmersedTube,
            DigMethod.ImmersedTube => DigMethod.Floating,
            _ => null,
        };

        /// <summary>
        /// How the bores of new roads' tunnels are laid out. Set by Shift+M while
        /// drawing a tunnelled road and the <c>road bores</c> console command. A path, a one-way road and a single track
        /// have nothing to part, so for them it reads as left to the game (#1763).
        /// </summary>
        public static TunnelLayout Layout
        {
            get => UndergroundTunnels.Fitting(s_Section, s_Layout);
            set => s_Layout = value;
        }

        static TunnelLayout s_Layout;

        /// <summary>
        /// The utility lines a tunnel or a bridge (#1765) of the road or track in hand carries besides its own, each chosen
        /// on its own (#1745): water, power by voltage, gas, heating, fibre, drains. Set by the roads menu and the
        /// <c>road lines</c> console command; used when drawing in tunnel mode or in the air only.
        /// </summary>
        public static BoreLineSet Lines { get; set; }

        /// <summary>
        /// The same as one of the old bundles, a shortcut for a set of lines (the menu's first row and the
        /// <c>road services</c> console command); <see cref="TunnelServicePresets.Mixed"/> when the lines in hand are no bundle.
        /// </summary>
        public static TunnelServices Services
        {
            get => TunnelServicePresets.Of(Lines);
            set => Lines = TunnelServicePresets.Lines(value);
        }

        /// <summary>The cross-section new roads are built with: <see cref="Section"/>, with the lines chosen for tunnels and bridges when drawing one.</summary>
        public static CrossSection BuildSection => (Vertical.Tunnels() || Vertical.Elevates()) && Lines != BoreLineSet.None ? BoreLines.Apply(Section, AllowedLines()) : Section;

        /// <summary>
        /// Why the player may not lay this line in a tunnel or over a bridge now (for the UI to translate), or null: the
        /// catalogue has no such pipe or cable, a scenario locks its utility, or another level owns it, as for a line under
        /// a road; over a bridge, also what the design in hand can never carry.
        /// </summary>
        public static string LineRefusal(BoreLine line)
        {
            (Core.Networks.UtilityKind kind, ushort rating) = BoreLines.Module(line);
            Core.Utilities.LineType type = Core.Utilities.UtilityCatalog.ForModule(kind, rating);
            // TRANSLATORS: Why a utility line cannot be chosen for a tunnel: the game's data has no pipe or cable of that kind. Tooltip of a greyed button in the roads menu
            if (type == null) return Translations.Mark("No such pipe or cable can be laid in this game.");
            if (Vertical.Elevates() && !Vertical.Tunnels() && BridgeLines.ProblemInHand(line, Section, BridgeInHand) is BridgeLineProblem problem && problem != BridgeLineProblem.None) return BridgeLines.Why(problem);
            World world = World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated
                ? null
                : Simulation.Utilities.UtilityEditor.ModuleTypeRefusal(world.EntityManager, type, GameSession.IsScenarioEditor, ActsAsState);
        }

        /// <summary>The design chosen for new bridges, or null: the game picks one by the span.</summary>
        static BridgeFormSpec BridgeInHand => Bridge.Type() is BridgeType type ? BridgeRules.Current.FormOf(type, BridgeForm) : null;

        static (BoreLineSet lines, RoadVerticalMode vertical, BridgeStyle bridge, BridgeForm form, CrossSection section) s_AllowedOf;
        static BoreLineSet s_Allowed;
        static int s_AllowedFrame = -1;

        /// <summary>The chosen lines the player may lay now (<see cref="LineRefusal"/>); worked out once a frame.</summary>
        static BoreLineSet AllowedLines()
        {
            var now = (Lines, Vertical, Bridge, BridgeForm, Section);
            if (s_AllowedFrame == Time.frameCount && s_AllowedOf.Equals(now)) return s_Allowed;
            BoreLineSet allowed = Lines;
            foreach (BoreLine line in BoreLines.In(Lines))
            {
                if (LineRefusal(line) != null) allowed = allowed.With(line, false);
            }

            (s_AllowedFrame, s_AllowedOf, s_Allowed) = (Time.frameCount, now, allowed);
            return allowed;
        }

        /// <summary>The lines a tunnel or bridge drawn now would carry: the chosen ones and those of the road or track in hand, as a list of names; empty for none.</summary>
        public static string LinesText()
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (BoreLine line in BoreLines.In(BoreLines.Of(BuildSection))) names.Add(Translations.T(BoreLines.Name(line)));
            return string.Join(", ", names);
        }

        /// <summary>The next bore layout: as the rules suggest, one bore, twin bores.</summary>
        public static TunnelLayout NextLayout(TunnelLayout layout) => layout switch
        {
            TunnelLayout.Auto => TunnelLayout.SingleBore,
            TunnelLayout.SingleBore => TunnelLayout.TwinBore,
            _ => TunnelLayout.Auto,
        };

        /// <summary>The layout's name, translated.</summary>
        public static string LayoutName(TunnelLayout layout) => layout switch
        {
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            TunnelLayout.SingleBore => Translations.T("One bore"),
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            TunnelLayout.TwinBore => Translations.T("Twin bores"),
            _ => Translations.T("Bores as the rules suggest"),
        };

        /// <summary>The dig choice's name, translated.</summary>
        public static string DigName(DigMethod? dig) =>
            dig == null ? Translations.T("Dig method suggested by the ground") : Translations.T(DigPlanner.Name(dig.Value));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Section = null;
            StarterLines = true;
            Vertical = RoadVerticalMode.FollowTerrain;
            RoundaboutSize = RoundaboutSize.SingleLane;
            RoundaboutDepth = 0f;
            VerticalChanged = null;
            ChooseBridge(BridgeStyle.Auto);
            Piers = BridgePierForm.Auto;
            Lines = BoreLineSet.None;
            s_AllowedFrame = -1;
            Walls = false;
            s_Elevation = 0f;
            s_StartElevation = null;
            s_StartLevel = null;
            s_BeforeTube = (RoadVerticalMode.FollowTerrain, 0f);
            Dig = null;
            Picked = default;
            PickChanged = null;
            PickingLanes = false;
            LanesPicked = null;
            RoadEditRequested = null;
        }

        Mode m_Mode = Mode.None;

        // Points placed so far for the road being drawn.
        int m_PointCount;
        float3 m_Start;
        float3 m_Control;

        // Hover state, refreshed every frame.
        bool m_HasHover;
        float3 m_Hover;
        bool m_HoverSnapped;
        bool m_PreviewValid;
        Bezier3 m_PreviewCurve;
        RoadPlan m_Plan;
        Bezier3 m_PlannedCurve;
        RoadVerticalMode m_PlannedMode;
        RoadShape m_PlannedShape;
        uint m_PlannedVersion;
        float m_PlannedHalfWidth;
        DigMethod? m_PlannedDig;
        TunnelLayout m_PlannedLayout;
        BoreLineSet m_PlannedLines, m_PlannedOwnLines;
        bool m_HasPreviewCurve;

        /// <summary>Why the planned line may not cross water now (#652, <see cref="BuildRoadCommand.BridgeRefusal"/>), or be a motorway (#654), or null.</summary>
        string m_BridgeLocked;

        /// <summary>Why the wood the planned line takes may not be felled without a permit (issue #1823), or null; and the woods it was planned with.</summary>
        string m_WoodLocked;

        /// <summary>Whether the line drawn is shown as one that cannot be built: a wood the state has to permit first counts too (#1823).</summary>
        bool ShowsRefused => !m_PreviewValid || m_WoodLocked != null;
        ulong m_PlannedWoods;

        internal static ulong WoodsVersion() =>
            Simulation.Zoning.ForestrySession.Current is { } stands ? unchecked((ulong)stands.Revision * 100_003UL + (ulong)stands.PermitCount) : 0UL;
        Entity m_HoverSegment;
        Entity m_HoverNode;
        Entity m_LastBulldozed;
        RoundaboutPlan m_RoundaboutPlan;
        float3 m_RoundaboutPlannedAt;
        uint m_RoundaboutPlannedVersion;

        Mesh m_PreviewMesh, m_AfloatMesh;
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder { OnTide = new RoadMeshBuilder() };
        Material m_ValidMaterial;
        Material m_InvalidMaterial;
        Material m_SnapMaterial;
        Material m_BulldozeMaterial;
        Material m_StructureMaterial;
        Vector2 m_RightPressPosition;

        public Mode CurrentMode => m_Mode;

        void Awake()
        {
            m_PreviewMesh = new Mesh { name = "Road Tool Preview" };
            m_PreviewMesh.MarkDynamic();
            m_ValidMaterial = ViewColours.Unlit(ViewTone.Valid);
            m_InvalidMaterial = ViewColours.Unlit(ViewTone.Invalid);
            m_SnapMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_BulldozeMaterial = ViewColours.Unlit(ViewTone.Bad);
            m_StructureMaterial = ViewColours.Unlit(ViewTone.Special);
        }

        void OnDestroy()
        {
            Destroy(m_PreviewMesh);
            if (m_AfloatMesh != null) Destroy(m_AfloatMesh);
            if (m_DeckMesh != null) Destroy(m_DeckMesh);
            if (m_DeckEndMesh != null) Destroy(m_DeckEndMesh);
            if (m_GridBadMesh != null) Destroy(m_GridBadMesh);
            m_LowTrafficStrips?.Destroy(); // #735
        }

        // ---------- A second deck in the preview (issue #569) ----------

        static Bezier3 s_DeckLine;
        static float s_DeckHalfWidth;
        static bool s_DeckValid;
        static int s_DeckFrame = -1;
        Mesh m_DeckMesh;
        readonly RoadMeshBuilder m_DeckBuilder = new RoadMeshBuilder();

        /// <summary>
        /// Draws a second deck in the road tool's preview this frame, at its
        /// own heights (the line <see cref="RoadNetworkEditor.PlanDeck"/> gives,
        /// the one <see cref="AddStructureDeckCommand"/> builds): the
        /// structure's colour when it can be built, red when not. The "Second
        /// deck" tools call it every frame they point at a structure.
        /// </summary>
        public static void ShowDeck(in Bezier3 line, float halfWidth, bool valid)
        {
            s_DeckLine = line;
            s_DeckHalfWidth = halfWidth;
            s_DeckValid = valid;
            s_DeckFrame = Time.frameCount;
        }

        void DrawDeck()
        {
            if (s_DeckFrame != Time.frameCount) return;
            if (m_DeckMesh == null)
            {
                m_DeckMesh = new Mesh { name = "Road Tool Deck Preview" };
                m_DeckMesh.MarkDynamic();
            }

            float3[] profile = RoadGrading.CurveProfile(s_DeckLine);
            var onStructure = new bool[profile.Length];
            for (int k = 0; k < onStructure.Length; k++) onStructure[k] = true;
            m_DeckBuilder.Clear();
            m_DeckBuilder.AddProfileStrip(profile, onStructure, System.Array.Empty<int>(), s_DeckHalfWidth, 0.3f, piers: false);
            m_DeckBuilder.ToMesh(m_DeckMesh);
            var deckParams = new RenderParams(s_DeckValid ? m_StructureMaterial : m_InvalidMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
            };
            Graphics.RenderMesh(deckParams, m_DeckMesh, RoadMeshBuilder.MarkingSubMesh, Matrix4x4.identity);
        }

        public void SetMode(Mode mode)
        {
            m_Mode = mode;
            m_PointCount = 0;
            s_StartElevation = null;
            s_StartLevel = null;
            DropLowTraffic(); // the area drawn so far (#735)
            if (mode != Mode.Upgrade)
            {
                PickingLanes = false;
            }

            if (mode != Mode.Junction && Picked.Has)
            {
                ClearPick();
            }

            if (mode != Mode.None)
            {
                ToolCoordinator.Activate(this);
            }
        }

        static RoadTool s_Instance;

        /// <summary>True while the road tool is drawing roads, so B changes the bridge type and nothing else uses it.</summary>
        public static bool DrawingRoad =>
            s_Instance != null && s_Instance.isActiveAndEnabled &&
            (s_Instance.m_Mode == Mode.StraightRoad || s_Instance.m_Mode == Mode.CurvedRoad);

        void OnEnable()
        {
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
            s_Instance = this;
            ToolCoordinator.Activated += OnOtherToolActivated;
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            if (s_Instance == this)
            {
                s_Instance = null;
            }

            ToolCoordinator.Activated -= OnOtherToolActivated;
        }

        void OnOtherToolActivated(object tool)
        {
            if (tool != (object)this)
            {
                m_Mode = Mode.None;
                m_PointCount = 0;
                s_StartElevation = null;
                s_StartLevel = null;
                DropLowTraffic();
                if (Picked.Has)
                {
                    ClearPick();
                }
            }
        }

        /// <summary>Esc (the ladder, #465) and a right click: the road started goes, then the junction picked, then the tool.</summary>
        bool StepBack()
        {
            if (m_Mode == Mode.None && m_PointCount == 0) return false;
            if (StepLowTrafficBack()) return true; // one corner at a time (#735)
            if (m_PointCount > 0) (m_PointCount, s_StartElevation) = (0, null);
            else if (m_Mode == Mode.Junction && Picked.Has) ClearPick();
            else SetMode(Mode.None);
            return true;
        }

        /// <summary>
        /// Whether the road tool's mode keys (1, 2, 3, O, Shift+U, J) act: while the road tool is in hand, or while no
        /// tool is, to take it up. Another tool in hand has its own keys, and the key map lets two tools share one
        /// (<see cref="KeyContexts.Overlap"/>): O faces a service building to the road (#1348).
        /// </summary>
        public static bool TakesModeKeys(bool roadInHand, bool toolInHand) => roadInHand || !toolInHand;

        void Update()
        {
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
            {
                return;
            }

            // The road tools' keys come from the key map (docs/UI.md "Keys"): the modes, the junction and upgrade tools, the vertical mode.
            // The mode keys are the road context's, so they wait while another tool is in hand: O there faces a service
            // building to its road, and took the roundabout tool instead (#1348).
            if (TakesModeKeys(m_Mode != Mode.None, ToolCoordinator.ToolInHand))
            {
                if (KeyInput.Pressed(KeyIds.RoadStraight, keyboard)) SetMode(Mode.StraightRoad);
                if (KeyInput.Pressed(KeyIds.RoadCurved, keyboard)) SetMode(Mode.CurvedRoad);
                if (KeyInput.Pressed(KeyIds.RoadBulldoze, keyboard)) SetMode(Mode.Bulldoze);
                if (KeyInput.Pressed(KeyIds.RoadRoundabout, keyboard)) SetMode(m_Mode == Mode.Roundabout ? Mode.None : Mode.Roundabout);
                if (KeyInput.Pressed(KeyIds.RoadUpgrade, keyboard)) SetMode(m_Mode == Mode.Upgrade ? Mode.None : Mode.Upgrade);
                if (KeyInput.Pressed(KeyIds.RoadJunction, keyboard)) SetMode(m_Mode == Mode.Junction ? Mode.None : Mode.Junction);
            }

            bool drawing = m_Mode == Mode.StraightRoad || m_Mode == Mode.CurvedRoad;
            if (KeyInput.Pressed(KeyIds.RoadVertical, keyboard) && drawing)
            {
                SetVertical(NextVertical(Vertical));
            }

            if (KeyInput.Pressed(KeyIds.RoadBridge, keyboard) && drawing)
            {
                ChooseBridge(NextBridge(Bridge));
            }

            if (KeyInput.Pressed(KeyIds.RoadSwitch, keyboard) && drawing && SwitchKind is Core.Rail.RailKind switchKind)
            {
                SwitchChoice = Core.Rail.RailSwitches.NextChoice(SwitchChoice, switchKind);
            }

            bool stepMore = KeyInput.Pressed(KeyIds.StepMore, keyboard);
            if (drawing && (stepMore || KeyInput.Pressed(KeyIds.StepLess, keyboard)))
            {
                float step = KeyInput.Shift(keyboard) ? 5f : 1f;
                Elevation += stepMore ? step : -step;
            }

            if (Vertical.Tunnels() && drawing)
            {
                if (KeyInput.Pressed(KeyIds.RoadDig, keyboard))
                {
                    Dig = NextDig(Dig);
                }
                else if (KeyInput.Pressed(KeyIds.RoadLayout, keyboard) && UndergroundTunnels.CanHaveTwinBores(Section))
                {
                    Layout = NextLayout(Layout);
                }
            }

            // Right click cancels only when it was a click, not a camera-rotate drag.
            if (mouse.rightButton.wasPressedThisFrame)
            {
                m_RightPressPosition = mouse.position.ReadValue();
            }

            bool rightClick = mouse.rightButton.wasReleasedThisFrame &&
                              (mouse.position.ReadValue() - m_RightPressPosition).sqrMagnitude < 25f;
            if (rightClick)
            {
                StepBack();
            }

            World world = World.DefaultGameObjectInjectionWorld;
            m_HasHover = false;
            m_HasPreviewCurve = false;
            m_HoverSegment = Entity.Null;
            m_HoverNode = Entity.Null;
            if (m_Mode == Mode.None || world == null || !world.IsCreated)
            {
                m_Plan = null;
                return;
            }

            Vector2 pointer = mouse.position.ReadValue();
            bool overUi = ToolCoordinator.IsOverPanel(pointer);
            if (overUi || !TryGroundPoint(pointer, out float3 ground))
            {
                return;
            }

            EntityManager em = world.EntityManager;
            m_HasHover = true;

            if (m_Mode == Mode.Bulldoze)
            {
                m_Hover = ground;
                m_HoverSegment = RoadNetworkEditor.FindSegment(em, ground, RoadSpec.HalfWidth, out _);
                if (m_HoverSegment != Entity.Null && !ActsAsState)
                {
                    // What bulldozing it gives back or costs, by the cursor (#463).
                    CostPreview.Show(new CostQuote
                    {
                        RefundCents = BulldozeRoadCommand.PreviewRefundCents(em, m_HoverSegment, out int days),
                        // An old bridge does not go at once (#1765).
                        // TRANSLATORS: Beside the cursor when a road on a bridge is about to be removed. {0} is a number of days
                        Note = days > 0 ? Translations.T("Bridge taken down in {0} days, closed until then", DisplayUnits.Count(days)) : null,
                    }, Time.frameCount);
                }

                if (!mouse.leftButton.isPressed)
                {
                    m_LastBulldozed = Entity.Null;
                }
                else if (BulldozeBlock(em) is string blocked)
                {
                    // A click on a road it may not remove says why by the pointer, as a refused command does (#591).
                    if (mouse.leftButton.wasPressedThisFrame) SentCommands.Tell(blocked);
                }
                else if (m_HoverSegment != Entity.Null && m_HoverSegment != m_LastBulldozed)
                {
                    // Holding the button bulldozes every road the cursor passes over, once each.
                    CommandQueue.Enqueue(new BulldozeRoadCommand(ground) { AsState = ActsAsState });
                    m_LastBulldozed = m_HoverSegment;
                }

                return;
            }

            if (m_Mode == Mode.Grid)
            {
                m_Plan = null;
                UpdateGrid(em, ground, mouse, keyboard);
                return;
            }

            if (m_Mode == Mode.SpeedZone)
            {
                m_Plan = null;
                UpdateSpeedZone(em, ground, mouse, keyboard);
                return;
            }

            if (m_Mode is Mode.LorryRoutes or Mode.LowTraffic)
            {
                m_Plan = null;
                if (m_Mode == Mode.LorryRoutes) UpdateLorryRoutes(em, ground, mouse, keyboard); // #736
                else UpdateLowTraffic(em, ground, mouse); // #735
                return;
            }

            if (m_Mode == Mode.Roundabout)
            {
                UpdateRoundabout(em, ground);
                ShowRoundaboutPrice();   // the whole price by the cursor (RoadTool.Prices.cs)
                if (mouse.leftButton.wasPressedThisFrame && RoundaboutAsksTheState(m_RoundaboutPlan))
                {
                    OfferRoundabout(ground, m_RoundaboutPlan);   // the state's to build: asked for (issue #829, RoadTool.StateAsks.cs)
                }
                else if (mouse.leftButton.wasPressedThisFrame && m_RoundaboutPlan != null && m_RoundaboutPlan.Valid &&
                    RoundaboutStateRefusal(m_RoundaboutPlan) == null)
                {
                    CommandQueue.Enqueue(new BuildRoundaboutCommand(ground, RoundaboutSize, GameSession.TerraformContext, RoundaboutDepth) { AsState = ActsAsState });
                }

                return;
            }

            if (m_Mode == Mode.Upgrade)
            {
                m_Hover = ground;
                m_HoverSegment = RoadNetworkEditor.FindSegment(em, ground, RoadSpec.HalfWidth, out _);
                ShowRebuildPrice(em, keyboard);   // the whole price by the cursor (RoadTool.Prices.cs)

                // A click on a junction opens its edit window (#412): the junction tool, with it picked.
                Entity junction = mouse.leftButton.wasPressedThisFrame && !PickingLanes ? EditableJunctionAt(em, ground) : Entity.Null;
                if (junction != Entity.Null)
                {
                    EditJunction(em.GetComponentData<RoadNode>(junction).Position, junction);
                    return;
                }

                if (!mouse.leftButton.isPressed)
                {
                    m_UpgradedInDrag.Clear();
                }

                if (mouse.leftButton.wasPressedThisFrame && m_HoverSegment != Entity.Null)
                {
                    if (PickingLanes || keyboard.ctrlKey.isPressed)
                    {
                        // Ctrl+click (or the lane editor's pick button): take the road's lanes to edit, change nothing.
                        Section = SegmentCrossSection.Read(em, m_HoverSegment);
                        PickingLanes = false;
                        LanesPicked?.Invoke();
                    }
                    else if (KeyInput.Shift(keyboard))
                    {
                        UpgradeStreet(em, m_HoverSegment);   // Shift+click: the whole street (#412, RoadTool.Street.cs)
                    }
                    else
                    {
                        UpgradeAt(em, ground, m_HoverSegment);
                    }
                }
                else if (mouse.leftButton.isPressed && m_UpgradedInDrag.Count > 0 && m_HoverSegment != Entity.Null)
                {
                    // Dragging on rebuilds each road the cursor passes over, once: a stretch (#412).
                    UpgradeAt(em, ground, m_HoverSegment);
                }

                return;
            }

            if (m_Mode == Mode.Junction)
            {
                m_Hover = ground;
                m_HoverNode = RoadNetworkEditor.FindNode(em, ground, SetJunctionCommand.Radius);
                if (m_HoverNode == Entity.Null)
                {
                    m_HoverSegment = RoadNetworkEditor.FindSegment(em, ground, RoadSpec.HalfWidth, out float t);
                    if (m_HoverSegment != Entity.Null)
                    {
                        m_Hover = em.GetComponentData<RoadSegment>(m_HoverSegment).Curve.Position(t);
                    }
                }
                else
                {
                    m_Hover = em.GetComponentData<RoadNode>(m_HoverNode).Position;
                }

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    Picked = m_HoverNode != Entity.Null || m_HoverSegment != Entity.Null
                        ? new JunctionPick { Has = true, Point = m_Hover, Node = m_HoverNode }
                        : default;
                    PickChanged?.Invoke();
                }

                return;
            }

            m_RoundaboutPlan = null;
            if (SnapToDeckEnd(em, pointer, ground))   // a landmark deck's end first, at its height (#925, RoadTool.DeckEnds.cs)
            {
                s_EndLevel = m_Hover.y;
            }
            else
            {
                SnapToLevel(em, keyboard, ground);   // N steps through roads over each other (#1765, RoadTool.Levels.cs)
            }

            ApplyDrawAids(keyboard);   // Shift snaps the angle, Alt keeps it straight on (RoadTool.Aims.cs)
            UpdatePreviewCurve(em);
            ShowPreviewAids();         // the length, angle and price by the cursor

            if (mouse.leftButton.wasPressedThisFrame && !OpenBuilt(em, pointer))   // a double-click on a road opens it (RoadTool.Street.cs)
            {
                int before = m_PointCount;
                Click();
                NoteStart(pointer, before == 0 && m_PointCount == 1);
            }
        }

        /// <summary>The player acts as the state (<c>state.grid</c>, god mode): the commands check it again for the issuer (issue #818).</summary>
        static bool ActsAsState => Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);

        /// <summary>Why the road under the cursor may not be bulldozed for the state's line under it, or null (issue #818).</summary>
        string BulldozeRefusal(EntityManager em) =>
            ActsAsState || GameSession.IsScenarioEditor || m_HoverSegment == Entity.Null || !em.Exists(m_HoverSegment)
                ? null
                : Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(SegmentCrossSection.Read(em, m_HoverSegment));

        /// <summary>
        /// Why the bulldozer may not remove the road under the cursor, translated, or null: a landmark's own deck
        /// (#591), which goes only with the landmark, or the state's line under it.
        /// </summary>
        string BulldozeBlock(EntityManager em)
        {
            if (m_HoverSegment == Entity.Null || !em.Exists(m_HoverSegment)) return null;
            if (RoadNetworkEditor.IsLandmarkDeck(em, m_HoverSegment))
            {
                // TRANSLATORS: A text in the road tool. {0} is the landmark name of
                return Translations.T("Part of {0}: remove the landmark to remove its road.", RoadNetworkEditor.LandmarkNameOf(em, m_HoverSegment));
            }

            return (BulldozeRefusal(em) ?? BridgeOperations.RemovalRefusal(em, m_HoverSegment)) is string states ? Translations.T(states) : null;
        }

        static string RoundaboutStateRefusal(RoundaboutPlan plan) =>
            ActsAsState || GameSession.IsScenarioEditor ? null : plan.StateLineRefusal;

        /// <summary>Said while rebuilding a road whose buried lines of another level stay as they are (issue #818), or empty.</summary>
        string KeptLinesNote()
        {
            World w = World.DefaultGameObjectInjectionWorld;
            if (ActsAsState || GameSession.IsScenarioEditor || !m_HasHover || w == null || !w.IsCreated || m_HoverSegment == Entity.Null ||
                !w.EntityManager.Exists(m_HoverSegment))
            {
                return string.Empty;
            }

            CrossSection old = SegmentCrossSection.Read(w.EntityManager, m_HoverSegment);
            return Simulation.Utilities.UtilityEditor.KeepStateModules(old, Section) == Section
                ? string.Empty
                : "\n" + Translations.T("Lines under this road that are not the municipality's stay as they are.");
        }

        void UpdateRoundabout(EntityManager em, float3 ground)
        {
            m_Hover = ground;
            uint version = RoadNetworkEditor.GetVersion(em);
            if (m_RoundaboutPlan == null || m_RoundaboutPlan.Size != RoundaboutSize || m_RoundaboutPlannedDepth != RoundaboutDepth || m_RoundaboutPlannedVersion != version ||
                math.distancesq(m_RoundaboutPlannedAt, ground) > 0.25f)
            {
                m_RoundaboutPlan = RoadNetworkEditor.PlanRoundabout(em, ground, RoundaboutSize, RoundaboutDepth);
                m_RoundaboutPlannedDepth = RoundaboutDepth;
                m_RoundaboutPlannedAt = ground;
                m_RoundaboutPlannedVersion = version;
            }

            m_HoverSnapped = m_RoundaboutPlan.Junction != Entity.Null || m_RoundaboutPlan.Road != Entity.Null || m_RoundaboutPlan.Replaces != null;
        }

        void UpdatePreviewCurve(EntityManager em)
        {
            if (m_PointCount == 0)
            {
                m_Plan = null;
                return;
            }

            if (m_Mode == Mode.StraightRoad || m_PointCount == 2)
            {
                m_PreviewCurve = m_Mode == Mode.StraightRoad
                    ? Bezier3.Line(m_Start, m_Hover)
                    : Bezier3.FromQuadratic(m_Start, m_Control, m_Hover);
            }
            else
            {
                // Curved road, bend point not placed yet: preview straight to the cursor.
                m_PreviewCurve = Bezier3.Line(m_Start, m_Hover);
            }

            if (m_Mode == Mode.StraightRoad || m_PointCount == 1)
            {
                m_PreviewCurve = CarryDeckHeading(m_PreviewCurve);   // on from, or on to, a deck's end (#925)
            }

            m_HasPreviewCurve = true;

            // Planning grades a corridor, so only plan again when something changed.
            uint version = RoadNetworkEditor.GetVersion(em);
            RoadShape shape = DrawnShape;
            ulong woods = WoodsVersion();
            bool same = m_Plan != null && m_PlannedWoods == woods && m_PlannedMode == Vertical && m_PlannedVersion == version && m_PlannedDig == Dig && m_PlannedLayout == Layout && m_PlannedLines == Lines && m_PlannedOwnLines == BoreLines.Of(Section) &&
                        m_PlannedShape.Bridge == shape.Bridge && m_PlannedShape.BridgeForm == shape.BridgeForm && m_PlannedShape.Piers == shape.Piers && m_PlannedShape.StartElevation == shape.StartElevation && m_PlannedShape.EndElevation == shape.EndElevation && m_PlannedShape.Walls == shape.Walls && m_PlannedShape.StartLevel == shape.StartLevel && m_PlannedShape.EndLevel == shape.EndLevel && m_PlannedShape.Tunnel.Same(shape.Tunnel) &&
                        math.abs(m_PlannedHalfWidth - Section.HalfWidth) < 0.01f &&
                        math.distancesq(m_PlannedCurve.A, m_PreviewCurve.A) < 0.01f && math.distancesq(m_PlannedCurve.B, m_PreviewCurve.B) < 0.25f &&
                        math.distancesq(m_PlannedCurve.C, m_PreviewCurve.C) < 0.25f && math.distancesq(m_PlannedCurve.D, m_PreviewCurve.D) < 0.25f;
            if (!same)
            {
                m_Plan = RoadNetworkEditor.Plan(em, m_PreviewCurve, BuildSection, Vertical, GameSession.TerraformContext, Dig, Layout, shape);
                m_PlannedShape = shape;
                m_PlannedWoods = woods;
                m_PlannedDig = Dig;
                m_PlannedLayout = Layout;
                m_PlannedLines = Lines;
                m_PlannedOwnLines = BoreLines.Of(Section);
                m_PlannedCurve = m_PreviewCurve;
                m_PlannedMode = Vertical;
                m_PlannedVersion = version;
                m_PlannedHalfWidth = Section.HalfWidth;
                // A scenario's locked bridges (#652): said before the click, as the command refuses it.
                bool author = GameSession.TerraformContext == TerraformContext.ScenarioEditor;
                m_BridgeLocked = BuildRoadCommand.BridgeRefusal(em, m_PreviewCurve, author) ?? BuildRoadCommand.MotorwayRefusal(em, BuildSection, author); // and a challenge's motorways (#654)
                m_WoodLocked = author || !m_Plan.Valid || RoadCosts.OwnerOf(BuildSection) != Core.Transport.TransportOwner.Municipal ? null
                    : FellingPermit.Refusal(Core.Politics.GovernanceSession.LocalPlayer, m_Plan.Wood);
            }

            m_PreviewValid = m_Plan.Valid && m_BridgeLocked == null;
        }

        void Click()
        {
            switch (m_PointCount)
            {
                case 0:
                    m_Start = m_Hover;
                    m_PointCount = 1;
                    StartAtLevel();
                    s_StartElevation = s_Elevation;   // the start keeps this height whatever is set afterwards (#1748)
                    BeginDirection();
                    World startWorld = World.DefaultGameObjectInjectionWorld;
                    if (startWorld != null && startWorld.IsCreated) StartAtDeckEnd(startWorld.EntityManager);   // #925
                    break;

                case 1 when m_Mode == Mode.CurvedRoad:
                    if (Bezier3.DistanceSqXZ(m_Start, m_Hover) > 1f)
                    {
                        m_Control = m_Hover;
                        m_PointCount = 2;
                    }

                    break;

                default:
                    if (!m_PreviewValid)
                    {
                        return;
                    }

                    if (m_WoodLocked != null)
                    {
                        // Nothing is built: the button by the hint asks the state for the permit (issue #1823).
                        StateAsks.OfferFelling(this, FellingPermit.Stands(m_Plan.Wood));
                        return;
                    }

                    if (AsksTheState(BuildSection))
                    {
                        // The state's road or railway, drawn by the mayor: nothing is built; the button by the hint
                        // asks the state for what was drawn (issues #325 and #608), which builds it if it grants it.
                        OfferToTheState(m_PreviewCurve, BuildSection, (long)math.round(m_Plan != null ? m_Plan.TotalCost * 100.0 : 0.0));
                    }
                    else
                    {
                        CommandQueue.Enqueue(new BuildRoadCommand(m_PreviewCurve, BuildSection, Vertical, Dig, Layout, DrawnShape));
                        LaneControlDraft.SendFor(m_PreviewCurve, Section, BuildSection); // #926: its reversible lanes or turns, set in the lane editor
                        SendSwitchChoice(m_PreviewCurve); // #1147: the switch size chosen in the tool, on the junction it branches at
                    }

                    // Keep drawing from where this road ended.
                    ChainDirection();
                    ChainLevel(m_Plan);
                    m_StartAtDeck = false;
                    m_Start = m_Hover;
                    m_PointCount = 1;
                    s_StartElevation = s_Elevation;   // the next piece starts at the end just set
                    break;
            }
        }

        /// <summary>Leaves the road just drawn to be asked of the state (<see cref="StateAsks"/>): as drawn now, whatever is changed afterwards.</summary>
        void OfferToTheState(Core.Roads.Bezier3 curve, CrossSection section, long estimateCents)
        {
            var command = new LobbyForWorksCommand(curve, section, Vertical, DrawnShape, estimateCents, dig: Dig, layout: Layout);
            string target = section.Id;
            float3 middle = curve.Position(0.5f);
            StateAsks.Offer(this, Core.Politics.LobbyKind.Works, target, middle.xz,
                share => new LobbyForWorksCommand(command.Curve, command.Section, command.Vertical, command.Shape, command.EstimateCents, share, command.Dig, command.Layout),
                () => this != null && (m_Mode == Mode.StraightRoad || m_Mode == Mode.CurvedRoad) && BuildSection?.Id == target);
        }

        void LateUpdate()
        {
            DrawDeck();
            DrawDeckEnds(); // snap markers on landmark decks' ends (#925, RoadTool.DeckEnds.cs)
            DrawCapacity(); // roads near capacity while the tool is open (#729, RoadTool.Capacity.cs)
            if (!m_HasHover && !(m_Mode == Mode.Junction && Picked.Has))
            {
                return;
            }

            if (m_Mode == Mode.Grid)
            {
                DrawGrid();
                return;
            }

            if (m_Mode == Mode.SpeedZone)
            {
                DrawSpeedZone();
                return;
            }

            if (m_Mode is Mode.LorryRoutes or Mode.LowTraffic)
            {
                if (m_Mode == Mode.LorryRoutes) DrawLorryRoutes(); // #736
                else DrawLowTraffic(); // #735
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            m_Builder.Clear();
            Material material;
            bool structures = false;

            if (m_Mode == Mode.Roundabout)
            {
                if (m_RoundaboutPlan == null)
                {
                    return;
                }

                // The ring as it would be built: carriageway and footway, centred where it would land.
                RoundaboutSpec spec = m_RoundaboutPlan.Spec;
                float3 c = m_RoundaboutPlan.Centre;
                float width = spec.OuterRadius - spec.IslandRadius;
                for (int q = 0; q < 4; q++)
                {
                    Bezier3 arc = RoundaboutDesign.Arc(c, spec.CentreRadius, q * math.PI * 0.5f, (q + 1) * math.PI * 0.5f);
                    m_Builder.AddFlatStrip(arc, arc.Length(), PreviewY, width * 0.5f);
                }

                m_Builder.AddDisc(c, m_HoverSnapped ? 3f : 2f, PreviewY + 0.02f);
                material = !m_RoundaboutPlan.Valid || RoundaboutStateRefusal(m_RoundaboutPlan) != null ? m_InvalidMaterial
                    : m_HoverSnapped ? m_SnapMaterial : m_ValidMaterial;
            }
            else if (m_Mode == Mode.Bulldoze || m_Mode == Mode.Upgrade)
            {
                if (m_HoverSegment == Entity.Null || world == null || !world.EntityManager.Exists(m_HoverSegment))
                {
                    return;
                }

                // Upgrading shows the new width over the old road.
                RoadSegment s = world.EntityManager.GetComponentData<RoadSegment>(m_HoverSegment);
                float half = m_Mode == Mode.Upgrade ? Section.HalfWidth : SegmentCrossSection.HalfWidth(world.EntityManager, m_HoverSegment);
                m_Builder.AddFlatStrip(s.Curve, s.Length, PreviewY, half);
                material = m_Mode == Mode.Upgrade ? RebuildShowsRefused ? m_InvalidMaterial : m_ValidMaterial
                    : BulldozeRefusal(world.EntityManager) != null ? m_InvalidMaterial : m_BulldozeMaterial;
            }
            else if (m_Mode == Mode.Junction)
            {
                // A ring round the junction under the cursor (or the point along the road), and one round the picked one.
                if (m_HoverNode != Entity.Null || m_HoverSegment != Entity.Null)
                {
                    m_Builder.AddRing(m_Hover, 8f, 1f, PreviewY + 0.02f);
                }

                if (Picked.Has)
                {
                    m_Builder.AddRing(Picked.Point, 10f, 1.5f, PreviewY + 0.03f);
                }

                material = m_SnapMaterial;
            }
            else if (m_HasPreviewCurve && m_Plan != null && m_Plan.Profile.Count > 1 && m_Plan.Mode != RoadVerticalMode.FollowTerrain)
            {
                // Constant slope (as planned: a ramp up to a deck in the air too, #925): the road at its planned heights, bridges with their piers, pylons and cables in their own colour.
                bool bridges = m_Plan.Bridges.Count > 0;
                m_Builder.AddProfileStrip(m_Plan.Profile, m_Plan.OnStructure, m_Plan.PieceStarts, Section.HalfWidth, PreviewY, piers: !bridges);
                for (int piece = 0; piece < m_Plan.Bridges.Count && piece < m_Plan.PieceStarts.Count; piece++)
                {
                    int from = m_Plan.PieceStarts[piece];
                    int to = piece + 1 < m_Plan.PieceStarts.Count ? m_Plan.PieceStarts[piece + 1] : m_Plan.Profile.Count;
                    var points = new float3[to - from];
                    m_Plan.Profile.CopyTo(from, points, 0, points.Length);
                    var spans = new System.Collections.Generic.List<BridgeSpan>();
                    foreach (BridgeStructure structure in m_Plan.Bridges[piece].Structures)
                    {
                        spans.AddRange(structure.Spans);
                        m_Builder.PlacedPiers.AddRange(structure.Placed);
                    }

                    m_Builder.SkipStartPier = piece > 0; // the piece before it draws the pier they share
                    var path = new BridgePath(points);
                    m_Builder.AddBridges(path.Hanging(path.HungBy(spans, BridgeRules.Current)), spans, Section.HalfWidth, RoadMeshBuilder.MarkingSubMesh);
                    m_Builder.ClearPiers();
                }

                material = ShowsRefused ? m_InvalidMaterial : m_ValidMaterial;
                structures = true;
            }
            else if (m_HasPreviewCurve)
            {
                m_Builder.AddFlatStrip(m_PreviewCurve, m_PreviewCurve.Length(), PreviewY, Section.HalfWidth);
                material = ShowsRefused ? m_InvalidMaterial : m_ValidMaterial;
            }
            else
            {
                material = m_HoverSnapped ? m_SnapMaterial : m_ValidMaterial;
            }

            if (m_HasPreviewCurve) AddChangeovers();
            if (m_Mode != Mode.Bulldoze && m_Mode != Mode.Upgrade && m_Mode != Mode.Junction && m_Mode != Mode.Roundabout)
            {
                m_Builder.AddDisc(m_Hover, m_HoverSnapped ? 3f : 2f, PreviewY + 0.02f);
                if (m_Mode is Mode.StraightRoad or Mode.CurvedRoad) AddLevelRings();
                if (m_PointCount == 2)
                {
                    m_Builder.AddDisc(m_Control, 1.2f, PreviewY + 0.02f);
                }
            }

            m_Builder.ToMesh(m_PreviewMesh);
            var renderParams = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, m_PreviewMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            if (structures)
            {
                var deckParams = new RenderParams(ShowsRefused ? m_InvalidMaterial : m_StructureMaterial)
                {
                    shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                };
                Graphics.RenderMesh(deckParams, m_PreviewMesh, RoadMeshBuilder.MarkingSubMesh, Matrix4x4.identity);
                if (m_Builder.OnTide.Vertices.Count > 0 && MapSession.HasMap)
                {
                    // A floating bridge's hulls, where the sea is now (#1765).
                    if (m_AfloatMesh == null) m_AfloatMesh = new Mesh { name = "Road Tool Preview, afloat" };
                    m_Builder.OnTide.ToMesh(m_AfloatMesh);
                    Graphics.RenderMesh(deckParams, m_AfloatMesh, RoadMeshBuilder.MarkingSubMesh, Matrix4x4.Translate(new Vector3(0f, Terrain.TideClock.RiseNow(MapSession.Current.Definition), 0f)));
                }
            }
        }

        static bool TryGroundPoint(Vector2 screen, out float3 point)
        {
            point = default;
            Camera camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            Ray ray = camera.ScreenPointToRay(screen);
            if (MapSession.HasMap)
            {
                if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
                {
                    return false;
                }

                point = new float3(hit.x, 0f, hit.z);
                return true;
            }

            if (math.abs(ray.direction.y) < 1e-4f)
            {
                return false;
            }

            float distance = -ray.origin.y / ray.direction.y;
            if (distance <= 0f)
            {
                return false;
            }

            Vector3 flat = ray.origin + ray.direction * distance;
            point = new float3(flat.x, 0f, flat.z);
            return true;
        }

        /// <summary>One line telling the player what to do next with the current mode, translated.</summary>
        public string Hint()
        {
            string hint = StateAsks.HintLine(this) is string asked ? ModeHint() + "\n" + asked : ModeHint();
            if (DeckEndLine() is string deck) hint += "\n" + deck;   // on a landmark deck's end (#925)
            return CapacityLine() is string full ? hint + "\n" + full : hint;
        }

        string ModeHint()
        {
            switch (m_Mode)
            {
                case Mode.StraightRoad:
                    return (m_PointCount == 0 ? StartLine() : Translations.T("Click where it ends. Esc to stop."))
                        + "\n" + PlanLine();
                case Mode.CurvedRoad:
                    return (m_PointCount == 0 ? StartLine()
                        : m_PointCount == 1 ? Translations.T("Click the bend point.") : Translations.T("Click where it ends. Esc to stop."))
                        + "\n" + PlanLine();
                case Mode.Bulldoze:
                {
                    World w = World.DefaultGameObjectInjectionWorld;
                    if (m_HasHover && w != null && w.IsCreated && BulldozeBlock(w.EntityManager) is string blocked)
                    {
                        return blocked;
                    }

                    return Translations.T("Click or drag over roads to remove them.");
                }
                case Mode.Roundabout:
                    return RoundaboutLine();
                case Mode.Grid:
                    return GridHint();
                case Mode.SpeedZone:
                    return SpeedZoneHint();
                case Mode.LorryRoutes:
                    return LorryRoutesHint();
                case Mode.LowTraffic:
                    return LowTrafficHint();
                case Mode.Upgrade:
                    return PickingLanes
                        ? Translations.T("Click a road to take its lanes into the lane editor. Esc to stop.")
                        : Translations.T("Click or drag over roads to rebuild them as the road chosen in the roads menu, with its supplements; Shift+click rebuilds the whole street. Ctrl+click takes a road's lanes to edit; a click on a junction opens it.")
                          + KeptLinesNote();
                case Mode.Junction:
                    return Picked.Has
                        ? Translations.T("Choose lights, signs and crossings in the junction panel. Esc to pick another.")
                        : Translations.T("Click a junction to change who goes first, or a road to put a toll or a crossing on it.");
                default:
                    // TRANSLATORS: A text in the road tool. {0} is the display
                    return Translations.T("Pick a tool. {0} debug overlay.", KeyInput.Display(KeyIds.DebugOverlay));
            }
        }

        /// <summary>The first click's hint: a track's, when track is in hand (#878), else a road's.</summary>
        static string StartLine() => Section != null && Section.Network != TrackNetwork.Road
            ? Translations.T("Click where the track starts. Double-click a track to open it.")
            : Translations.T("Click where the road starts. Double-click a road or a junction to open it.");

        /// <summary>What the roundabout under the cursor would be, or why it cannot be built there.</summary>
        string RoundaboutLine()
        {
            RoundaboutSize size = RoundaboutSize;
            RoundaboutSpec spec = RoundaboutDesign.Spec(size);
            // TRANSLATORS: A text in the road tool. {0} is the t; {1} is a length
            string what = Translations.T("{0}, {1} across.", Translations.T(RoundaboutDesign.Name(size)), DisplayUnits.Length(spec.InscribedDiameter));
            // TRANSLATORS: A text in the road tool, about a roundabout placed in a tunnel. {0} is a length
            if (RoundaboutDepth > 0f) what += " " + Translations.T("{0} below the ground.", DisplayUnits.Length(RoundaboutDepth));
            RoundaboutPlan plan = m_RoundaboutPlan;
            if (plan == null)
            {
                return Translations.T("Click a junction, a road or open ground.") + "\n" + what;
            }

            if (!plan.Valid)
            {
                return what + " " + (plan.Issue == RoundaboutPlan.Problem.Platform && plan.PlatformRefusal != null ? Translations.T(plan.PlatformRefusal)
                    : plan.Issue == RoundaboutPlan.Problem.Cavern ? Translations.T(JunctionArms.RoundaboutProblem(plan)) /* #1679 */ : RoundaboutProblem(plan.Issue));   // #1363: or a loading place
            }

            if (RoundaboutStateRefusal(plan) is string states)
            {
                return what + " " + Translations.T(states) + AskedLine(RoundaboutAsksTheState(plan));
            }

            string where = plan.Replaces != null
                ? Translations.T("Click to rebuild this roundabout with this design.") // #737
                : plan.Junction != Entity.Null
                ? Translations.T("Click to turn this junction into a roundabout.")
                : plan.Road != Entity.Null
                    ? Translations.T("Click to put a roundabout on this road.")
                    : Translations.T("Click to place a roundabout; draw roads to it later.");
            // TRANSLATORS: A text in the road tool. {0} is the count
            string line = where + "\n" + what + " " + Translations.T("{0} roads join it.", plan.ArmAngles.Count);
            if (GameSession.TerraformContext != TerraformContext.ScenarioEditor)
            {
                long whole = RoundaboutBill();   // with its earthworks (RoadTool.Prices.cs)
                // TRANSLATORS: A text in the road tool. {0} is an amount of money
                line += " " + Translations.T("Costs {0}.", DisplayUnits.Money((whole > 0 ? whole : plan.Construction.Total) / 100.0));
                // TRANSLATORS: A text in the road tool. {0} is an amount of money
                line += " " + Translations.T("Upkeep {0} a year.", DisplayUnits.Money(plan.UpkeepPerYearCents / 100.0));
            }

            if (plan.StateRoad)
            {
                line += " " + (Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateRoads)
                    ? Translations.T("A state road: the state pays.")
                    : Translations.T("A state road: only the state builds it."));
            }

            return line + AskedLine(RoundaboutAsksTheState(plan));
        }

        static string RoundaboutProblem(RoundaboutPlan.Problem problem) => problem switch
        {
            RoundaboutPlan.Problem.OutsideMap => Translations.T("Leaves the map."),
            RoundaboutPlan.Problem.Water => Translations.T("Cannot be built in water."),
            RoundaboutPlan.Problem.OnStructure => Translations.T("A bridge or tunnel passes here."),
            RoundaboutPlan.Problem.RoadTooClose => Translations.T("A road passes too close to the ring."),
            RoundaboutPlan.Problem.ArmsTooClose => Translations.T("Two roads would join the ring too close together. Try a bigger size."),
            RoundaboutPlan.Problem.TramTrack => Translations.T("Tram track cannot run through a roundabout yet."),
            RoundaboutPlan.Problem.JunctionTooClose => Translations.T("A junction is too close to the ring."),
            RoundaboutPlan.Problem.Platform => Translations.T(OpenSquare.Simulation.Stations.PlatformGuard.PlatformOnTrack),   // #1388
            RoundaboutPlan.Problem.SameDesign => Translations.T("This roundabout has that design already."), // #737
            RoundaboutPlan.Problem.BrokenRing => Translations.T("This roundabout is no longer a whole ring: take it away and build it again."),
            RoundaboutPlan.Problem.RoadMoves => Translations.T("A road here would have to move too far to reach the smaller ring."),
            RoundaboutPlan.Problem.TooSteep or RoundaboutPlan.Problem.Cavern => Translations.T(JunctionArms.RoundaboutProblem(problem)), // #1679
            _ => string.Empty,
        };

        /// <summary>The name of a bridge choice with a design of its own (#1765), translated.</summary>
        public static string BridgeName(BridgeStyle style, BridgeForm form) =>
            form == BridgeForm.Standard || !(style.Type() is BridgeType type) ? BridgeName(style)
                // TRANSLATORS: the bridges new roads get, in the road tool's hint and the console; {0} is a bridge design (Suspension, Bascule).
                : Translations.T("Bridges: {0}", BuildProblemText.BridgeFormName(type, form));

        /// <summary>The bridge choice's name, translated.</summary>
        public static string BridgeName(BridgeStyle style) => style switch
        {
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            BridgeStyle.Viaduct => Translations.T("Viaduct bridges"),
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            BridgeStyle.Girder => Translations.T("Girder bridges"),
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            BridgeStyle.Arch => Translations.T("Arch bridges"),
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            BridgeStyle.CableStayed => Translations.T("Cable-stayed bridges"),
            // TRANSLATORS: A text in the road tool. Short text: keep the translation short too
            BridgeStyle.Suspension => Translations.T("Suspension bridges"),
            BridgeStyle.Bascule => Translations.T("Bascule bridges (open for boats)"),
            BridgeStyle.Swing => Translations.T("Swing bridges (open for boats)"),
            BridgeStyle.VerticalLift => Translations.T("Vertical lift bridges (open for boats)"),
            _ => Translations.T("Bridge type chosen by span"),
        };

        /// <summary>A bridge type's name, translated.</summary>
        public static string BridgeTypeName(BridgeType type) => BuildProblemText.BridgeTypeName(type);

        /// <summary>The vertical mode's name, translated.</summary>
        public static string VerticalName(RoadVerticalMode mode) => mode switch
        {
            RoadVerticalMode.ConstantSlopeGraded => Translations.T("Constant slope, adapt the terrain"),
            RoadVerticalMode.ConstantSlopeElevated => Translations.T("Constant slope, elevated where high"),
            RoadVerticalMode.ConstantSlopeTunnel => Translations.T("Constant slope, elevated where high, tunnel where deep"),
            _ => Translations.T("Follow the terrain"),
        };

        /// <summary>
        /// What the road being drawn would be: its slope mode (G changes it), its
        /// grade against the limit, earthworks, viaduct and price, or why it cannot be built.
        /// </summary>
        string PlanLine()
        {
            // TRANSLATORS: A text in the road tool. {0} is the vertical name; {1} is the display
            string mode = Translations.T("{0} ({1} to change).", VerticalName(Vertical), KeyInput.Display(KeyIds.RoadVertical));
            if (Vertical != RoadVerticalMode.FollowTerrain)
            {
                // TRANSLATORS: A text in the road tool. {0} is the display; {1} is the display
                mode += " " + ElevationText() + " " + Translations.T("({0} and {1} to change; below the ground in tunnel mode).", KeyInput.Display(KeyIds.StepLess), KeyInput.Display(KeyIds.StepMore));
            }

            if (Vertical.Elevates())
            {
                // TRANSLATORS: A text in the road tool. {0} is the bridge name; {1} is the display
                mode += " " + Translations.T("{0} ({1} to change).", BridgeName(Bridge, BridgeForm), KeyInput.Display(KeyIds.RoadBridge));
            }

            if (LevelLine() is string levels) mode += " " + levels;
            // TRANSLATORS: shown while a road, railway or path is drawn whose ends are too low for a river's ships, a road, a railway or a building between them
            if (m_PointCount > 0 && m_Plan is { Crest: true }) mode += " " + Translations.T("It climbs over what is in its way and comes down again.");

            // TRANSLATORS: shown while a bridge is drawn on from one that stands in a river, when the whole crossing is wider than that one was built for
            if (m_PointCount > 0 && m_Plan is { RiverRaised: true }) mode += " " + Translations.T("The bridge built here before is too low or its piers too close for ships on so wide a crossing. It stays as it is.");

            if (SwitchKind != null)
            {
                // TRANSLATORS: A text in the road tool. {0} is the switch name; {1} is the display
                mode += " " + Translations.T("Switches: {0} ({1} to change).", SwitchName(SwitchChoice), KeyInput.Display(KeyIds.RoadSwitch));
            }

            RoadPlan plan = m_Plan;
            if (plan == null || m_PointCount == 0 || !m_HasPreviewCurve)
            {
                return mode;
            }

            if (m_BridgeLocked != null)
            {
                return mode + " " + Translations.T(m_BridgeLocked);
            }

            if (!plan.Valid)
            {
                return mode + " " + Problem(plan);
            }

            // TRANSLATORS: A text in the road tool. {0} is a percentage; {1} is a percentage
            string line = mode + " " + Translations.T("Grade {0} (limit {1}).",
                DisplayUnits.Permille((int)math.round(plan.Grade * 1000f)), DisplayUnits.Permille((int)math.round(plan.MaxGrade * 1000f)));
            if (plan.Earthworks.Volume > 1.0)
            {
                // TRANSLATORS: A text in the road tool. {0} is a volume
                line += " " + Translations.T("Earthworks {0}.", DisplayUnits.Volume(plan.Earthworks.Volume));
            }

            if (plan.Structures.Length > 0.0)
            {
                BridgeSpan main = plan.MainSpan;
                line += main.Length > 0f
                    // TRANSLATORS: A text in the road tool. {0} is a length; {1} is a length; {2} is the bridge type name
                    ? " " + Translations.T("Bridge {0}, longest span {1} ({2}).", DisplayUnits.Length((float)plan.Structures.Length),
                        DisplayUnits.Length(main.Length), BridgeTypeName(main.Type).ToLowerInvariant())
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    : " " + Translations.T("Viaduct {0}.", DisplayUnits.Length((float)plan.Structures.Length));
                string under = plan.Tunnel.Length <= 0.0 ? LinesText() : string.Empty; // with a tunnel too, said once below
                // TRANSLATORS: A text in the road tool, about the tunnel or bridge being drawn. {0} is a list of utility lines, such as "Water main, Fibre"
                if (under.Length > 0) line += " " + Translations.T("Carries: {0}.", under);
            }

            if (plan.BuildDays > 0 && !GameSetup.Current.Has(Cheats.InstantConstruction))
            {
                // TRANSLATORS: A text in the road tool. {0} is the build days
                // Built over those days and closed meanwhile (RoadWorksSystem).
                line += " " + Translations.T("Built in {0} days, closed until then.", plan.BuildDays);
            }

            if (RoadPlanText.DipNote(plan) is string dip) line += " " + dip;   // it meets the streets on the level (#1763)

            if (plan.Tunnel.Length > 0.0)
            {
                line += " " + BuildProblemText.InsideLimits(plan.Grades.Normal, plan.Grades.Short, plan.Grades.ShortLength);
                // TRANSLATORS: A text in the road tool, about a tunnel being drawn: a box dug from above right under the street's surface
                if (plan.StreetRoof) line += " " + Translations.T("The street lies right on its roof.");

                // TRANSLATORS: A text in the road tool. {0} is a length; {1} is the t; {2} is the has value; {3} is a number of days
                line += " " + Translations.T("Tunnel {0} through {1}, {2}, {3} days (M to change).",
                    DisplayUnits.Length((float)plan.Tunnel.Length), Translations.T(GroundModel.Name(plan.Tunnel.Ground)).ToLowerInvariant(),
                    plan.Tunnel.Method.HasValue ? Translations.T(DigPlanner.Name(plan.Tunnel.Method.Value)).ToLowerInvariant() : "?",
                    ConstructionSpeeds.Days(plan.Tunnel.Days, GameSetup.Current.ConstructionSpeed));
                // Built over those days and closed meanwhile (TunnelConstructionSystem); cut and cover closes the roads over it too.
                line += " " + (plan.Tunnel.Method == DigMethod.CutAndCover
                    ? Translations.T("Closed until built, and the roads over it while it is dug.")
                    : Translations.T("Closed until built."));
                if (plan.Tunnel.Wet > 1.0)
                {
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    line += " " + Translations.T("{0} below the water table.", DisplayUnits.Length((float)plan.Tunnel.Wet));
                }

                if (plan.Tunnel.UnderWater > 1.0)
                {
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    line += " " + Translations.T("{0} under water.", DisplayUnits.Length((float)plan.Tunnel.UnderWater));
                    if (plan.Tunnel.Method == DigMethod.Floating)
                    {
                        line += " " + Translations.T(TunnelForms.NeverBuilt);
                    }
                    else if (!float.IsNaN(plan.Tunnel.CoverUnderWater))
                    {
                        // What the view without the water (#1267) is for: how deep the water is over it, and how much bed is left above it.
                        // TRANSLATORS: road tool hint for a tunnel under water; {0} is the deepest water over the tunnel, {1} the least ground (river or sea bed) between the bed and the tunnel, both with units ("8 m").
                        line += " " + Translations.T("Water up to {0} deep over it, at least {1} of bed above it.",
                            DisplayUnits.Length(plan.Tunnel.WaterDepth), DisplayUnits.Length(math.max(0f, plan.Tunnel.CoverUnderWater)));
                    }
                }

                TunnelSection bores = plan.Tunnel.Section;
                line += " " + (!UndergroundTunnels.CanHaveTwinBores(Section)
                    // TRANSLATORS: A text in the road tool: a tunnel's only bore, for a road or track that can have no second one. {0} is a length
                    ? Translations.T("One bore {0} across.", DisplayUnits.Length(bores.OuterWidth))
                    : bores.Bores >= 2
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    ? Translations.T("Twin bores {0} across (Shift+M to change).", DisplayUnits.Length(bores.OuterWidth))
                    // TRANSLATORS: A text in the road tool. {0} is a length
                    : Translations.T("One bore {0} across (Shift+M to change).", DisplayUnits.Length(bores.OuterWidth)));
                if (plan.Tunnel.Form > TunnelForm.Plain)
                {
                    line += " " + Translations.T(TunnelForms.Name(plan.Tunnel.Form)) + ".";
                }

                if (Simulation.Underground.UndergroundTunnels.HasSidewalks(Section))
                {
                    // Whether people walk through (#1744): as the road, unless switched off or on two decks.
                    line += " " + Translations.T(TunnelSidewalkRules.Name(TunnelSidewalkRules.Walked(plan.Tunnel.Sidewalks))) + ".";
                }

                if (plan.Tunnel.Overhead != TunnelOverhead.Unchosen && (Section.Network == TrackNetwork.Rail || plan.Tunnel.OverheadLimitKmh > 0f))
                {
                    // How the overhead line is fixed to the roof (#1757), and a warning where that holds the line's trains to less than it is signed at.
                    string overhead = Translations.T(TunnelOverheads.Name(plan.Tunnel.Overhead));
                    line += " " + (plan.Tunnel.OverheadLimitKmh > 0f
                        ? Translations.T(TunnelOverheads.SlowsText, overhead, DisplayUnits.Speed(plan.Tunnel.OverheadLimitKmh))
                        : overhead + ".");
                }

                line += EntranceLine(plan.Tunnel);

                string safety = SafetyLine(plan.Tunnel);
                if (safety.Length > 0)
                {
                    line += " " + safety;
                }

                if (plan.Tunnel.SpeedLimitKmh > 0)
                {
                    // TRANSLATORS: A text in the road tool. {0} is a speed
                    line += " " + Translations.T("Speed limit inside {0}.", DisplayUnits.Speed(plan.Tunnel.SpeedLimitKmh));
                }

                if (plan.Tunnel.LoadKw > 0.0)
                {
                    // TRANSLATORS: A text in the road tool. {0} is the to string; {1} is a length
                    line += " " + Translations.T("Draws {0} kW from the power network: connect it within {1} of an end.",
                        plan.Tunnel.LoadKw.ToString("0", System.Globalization.CultureInfo.InvariantCulture), DisplayUnits.Length(Simulation.Underground.TunnelPower.Reach));
                }

                string carried = LinesText();
                // TRANSLATORS: A text in the road tool, about the tunnel being drawn. {0} is a list of utility lines, such as "Water main, Fibre"
                if (carried.Length > 0) line += " " + Translations.T("Carries: {0}.", carried);

                if (plan.Tunnel.RelocateCost > 0.0)
                {
                    // TRANSLATORS: A text in the road tool. {0} is an amount of money
                    line += " " + Translations.T("Moves utility lines in the way for {0}.", DisplayUnits.Money(plan.Tunnel.RelocateCost));
                }
            }

            if (plan.Ramp)
            {
                line += " " + Translations.T("A ramp off a road in the air: elevated where high.");
            }

            if (plan.TunnelRamp)
            {
                line += " " + Translations.T("Comes out of the ground from a deck under it: in a tunnel where deep.");
            }

            if (plan.GradeSeparations > 0)
            {
                // TRANSLATORS: A text in the road tool. {0} is the grade separations
                line += " " + Translations.T("Passes over or under {0} roads.", plan.GradeSeparations);
            }

            if (plan.Junctions > 0 && RailSections.RailOf(Section) is { Electrification: Core.Rail.Electrification.ThirdRail } third
                && Core.Rail.ThirdRailLayout.GapTooLong(Core.Rail.ThirdRailLayout.JunctionGap(third.Kind, third.SpeedLimit)))
            {
                line += " " + Translations.T("A junction here leaves a gap in the third rail longer than a short train: it could lose power.");
            }

            if (!float.IsInfinity(plan.AdvisedSpeedKmh))
            {
                // TRANSLATORS: A text in the road tool. {0} is a length; {1} is a speed
                line += " " + Translations.T("Tight curve ({0} radius): traffic slows to {1}.",
                    DisplayUnits.Length(plan.Radius), DisplayUnits.Speed(math.round(plan.AdvisedSpeedKmh)));
            }

            if (plan.TotalCost > 0.0)
            {
                // TRANSLATORS: A text in the road tool. {0} is an amount of money
                line += " " + Translations.T("Costs {0}.", DisplayUnits.Money(plan.TotalCost));
                string wood = Simulation.Zoning.WoodlandWorks.Note(plan.Wood); // #1823
                if (wood.Length > 0) line += " " + wood;
                if (m_WoodLocked != null)
                {
                    line += " " + Translations.T(m_WoodLocked);
                    if (StateAsks.MayAsk && StateAsks.HintLine(this) == null) line += " " + Translations.T("Click to draw it, then ask the state for the permit.");
                }
            }

            if (plan.UpkeepPerYearCents > 0)
            {
                // TRANSLATORS: A text in the road tool. {0} is an amount of money
                line += " " + Translations.T("Upkeep {0} a year.", DisplayUnits.Money(plan.UpkeepPerYearCents / 100.0));
            }

            if (plan.StateRoad && RoadCosts.IsRail(Section))
            {
                // The state's railways need state.rail (issue #329).
                line += " " + (Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateRail)
                    ? Translations.T("A state railway: the state pays.")
                    : Translations.T("A state railway: only the state builds it."));
            }
            else if (plan.StateRoad)
            {
                line += " " + (Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateRoads)
                    ? Translations.T("A state road: the state pays.")
                    : Translations.T("A state road: only the state builds it."));
            }

            if (plan.StateRoad && AsksTheState(BuildSection))
            {
                line += " " + Translations.T("Click to draw it, then ask the state for it.");
            }

            return line;
        }

        /// <summary>
        /// True when drawing <paramref name="section"/> asks the state for it
        /// (issue #325): the state's road or railway, which the local player
        /// may not build but whose office lobbies the state.
        /// </summary>
        public static bool AsksTheState(CrossSection section) =>
            section != null && RoadCosts.IsState(section) && GameSession.TerraformContext != TerraformContext.ScenarioEditor
            && !Core.Politics.GovernanceSession.LocalMay(RoadCosts.StatePermission(section))
            && Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.PoliticsLobby)
            && Core.Politics.PoliticsSession.Current != null;

        /// <summary>The entrances a planned tunnel gets, where it has any, and a warning where trains must slow down for want of a hood (#1679).</summary>
        static string EntranceLine(in Simulation.Underground.UndergroundTunnels.Result t)
        {
            string line = "";
            TunnelPortalKind a = t.PortalStart, b = t.PortalEnd;
            if (a == TunnelPortalKind.Auto) a = b;
            if (b == TunnelPortalKind.Auto) b = a;
            if (a != TunnelPortalKind.Auto)
            {
                string first = Entrance(a, t.PortalStart != TunnelPortalKind.Auto ? t.HoodStart : t.HoodEnd);
                string last = Entrance(b, t.PortalEnd != TunnelPortalKind.Auto ? t.HoodEnd : t.HoodStart);
                line = " " + (first == last
                    // TRANSLATORS: A text in the road tool. {0} is a kind of tunnel entrance, such as "straight wall"
                    ? Translations.T("Entrances: {0}.", first)
                    // TRANSLATORS: A text in the road tool. {0} and {1} are kinds of tunnel entrance, at its start and at its end
                    : Translations.T("Entrances: {0} and {1}.", first, last));
            }

            // TRANSLATORS: A text in the road tool: at least one of the tunnel's entrances goes level into the slope, and no trench is dug before it
            if (t.ApproachStart == MouthApproach.Straight || t.ApproachEnd == MouthApproach.Straight) line += " " + Translations.T("Straight into the hillside, without a cutting.");
            if (t.SlowKmh > 0f)
            {
                // TRANSLATORS: A warning in the road tool before a railway tunnel is built. A hood is a long roof before the entrance. {0} is a speed; {1} is a length
                line += " " + Translations.T("Trains must slow to {0} at an entrance: a hood of {1} lets them run on.", DisplayUnits.Speed(t.SlowKmh), DisplayUnits.Length(t.NeedsHood));
            }

            return line;

            static string Entrance(TunnelPortalKind kind, float hood)
            {
                string name = Translations.T(TunnelPortals.Name(kind)).ToLowerInvariant();
                return hood > 0f ? name + " " + DisplayUnits.Length(hood) : name;
            }
        }

        /// <summary>The safety works a planned tunnel gets, in a few words.</summary>
        static string SafetyLine(in Simulation.Underground.UndergroundTunnels.Result t)
        {
            var parts = new System.Collections.Generic.List<string>();
            // TRANSLATORS: A text in the road tool. {0} is the jet fan pairs
            if (t.JetFanPairs > 0) parts.Add(Translations.T("{0} jet fan pairs", t.JetFanPairs));
            // TRANSLATORS: A text in the road tool. {0} is the ventilation shafts
            if (t.VentilationShafts > 0) parts.Add(Translations.T("{0} ventilation shafts", t.VentilationShafts));
            // TRANSLATORS: A text in the road tool. {0} is the cross passages
            if (t.CrossPassages > 0) parts.Add(Translations.T("{0} cross-passages", t.CrossPassages));
            // TRANSLATORS: A text in the road tool. {0} is the exit shafts
            if (t.ExitShafts > 0) parts.Add(Translations.T("{0} emergency exits", t.ExitShafts));
            if (t.EscapeGallery > 1.0) parts.Add(Translations.T("an escape gallery"));
            // TRANSLATORS: A text in the road tool. {0} is the lay bys
            if (t.LayBys > 0) parts.Add(Translations.T("{0} lay-bys", t.LayBys));
            // TRANSLATORS: A text in the road tool. {0} is a list of names, joined with commas
            return parts.Count == 0 ? "" : Translations.T("Safety: {0}.", string.Join(", ", parts));
        }

        /// <summary>Why the plan cannot be built: the sentence a refused build command gives too (#1181), with the bridge key's hint.</summary>
        static string Problem(RoadPlan plan) => RoadPlanText.Why(plan, BuildSection, KeyInput.Display(KeyIds.RoadBridge), KeyInput.Display(KeyIds.RoadVertical));
    }
}
