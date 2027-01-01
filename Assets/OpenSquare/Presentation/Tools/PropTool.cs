using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Setup;
using AreaSelection = OpenSquare.Core.Roads.AreaSelection;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Precise placement of props and trees from the loaded packages: one at
    /// a time, or a row at an exact spacing along a line; and removal. The
    /// heading turns in steps of 15° (or 1°), positions can snap to a metre
    /// grid, and the hint reads out the exact position, heading, spacing and
    /// count. A ghost of the model shows where it goes, at its real size.
    /// Acts only through commands.
    /// </summary>
    public sealed class PropTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Single,
            Line,
            Remove,

            /// <summary>Pick up a placed asset and put it down elsewhere (issue #618).</summary>
            Move,

            /// <summary>Paint a wood with a brush: radius, density and a mix of species; Ctrl thins (issue #698).</summary>
            Brush,

            /// <summary>Copy the placed assets within reach, turn and mirror the copy, and put it down as often as wanted (issue #706).</summary>
            Copy,
        }

        public const float CoarseTurn = 15f;
        public const float FineTurn = 1f;
        public const float MinSpacing = 0.5f;
        public const float MaxSpacing = 100f;
        public static readonly float[] GridSizes = { 0f, 0.5f, 1f, 2f, 5f };

        public Mode CurrentMode { get; private set; }

        /// <summary>Full id of the asset placed (<c>core.europe-starter/tree-plane</c>).</summary>
        public string AssetId { get; private set; }

        /// <summary>
        /// Heading of a single prop, or the turn from the line's direction in a row, degrees clockwise;
        /// while a placed asset is held to be moved, its heading (the placing one is kept).
        /// </summary>
        public float Yaw
        {
            get => MovingId != 0 ? m_MoveYaw : m_Yaw;
            private set
            {
                if (MovingId != 0) m_MoveYaw = value;
                else m_Yaw = value;
            }
        }

        /// <summary>Id of the placed asset picked up to be moved, 0 for none.</summary>
        public int MovingId { get; private set; }

        /// <summary>
        /// The real landmark picked in the dock (#1665), null for none. A landmark is not put down by hand: it is
        /// shown at its real place, and a click opens its card (<see cref="LandmarkCard"/>), whose button proposes it
        /// there (<see cref="PlaceBlueprintCommand"/>) for the build price its file holds. One that already stands is
        /// only gone to.
        /// </summary>
        public Core.Blueprints.BlueprintEntry Landmark { get; private set; }

        /// <summary>
        /// The tool whose landmark card is open, null for none (decided 25 Dec 2026, #1665): a click on the map with
        /// a landmark picked spends nothing, it opens a card by the hint with the landmark's picture, its price and
        /// a build button (UI/Hud/LandmarkProposalHud.cs). Only that button sends the proposal. For a landmark of
        /// the state's that this player may only lobby for, the card shows the price and the button beside it asks
        /// the state (<see cref="StateAsks"/>). This machine's only.
        /// </summary>
        public static PropTool LandmarkCard
        {
            get
            {
                if (s_LandmarkCard == null) return null;
                PropTool tool = s_LandmarkCard;
                if (tool.CurrentMode != Mode.Single || tool.Landmark == null) return s_LandmarkCard = null;
                tool.RefreshLandmark();
                return tool.m_LandmarkStands ? s_LandmarkCard = null : tool;
            }
        }

        static PropTool s_LandmarkCard;

        /// <summary>Closes the landmark card without building anything.</summary>
        public static void CloseLandmarkCard() => s_LandmarkCard = null;

        /// <summary>What proposing the landmark picked costs, cents: the city's to pay, or the state's when it is the state's (<see cref="LandmarkIsTheStates"/>).</summary>
        public long LandmarkCents => m_LandmarkCents;

        /// <summary>Why the landmark picked would not be built now, translated; null when it would.</summary>
        public string LandmarkRefusal => m_LandmarkRefusal;

        /// <summary>Whether the landmark picked would be built over the one it stands in for, which stands: an upgrade, for its upgrade price (#1677).</summary>
        public bool LandmarkIsAnUpgrade => m_LandmarkUpgrade;

        /// <summary>What of <see cref="LandmarkCents"/> is for moving the pipes and cables in the landmark's way, cents (#1688); 0 while something there refuses it, since the price then leaves them out.</summary>
        public long LandmarkLineCents => m_LandmarkBelow == null || m_LandmarkBelow.Blocked ? 0 : m_LandmarkBelow.RelocateCents;

        /// <summary>Whether something below ground is in the way of the landmark picked (#1688): <see cref="ShowWhatIsInTheWay"/> goes there.</summary>
        public bool LandmarkIsBlockedBelow => m_LandmarkBelow != null && m_LandmarkBelow.Blocked;

        /// <summary>Takes the camera to the first place where something below ground is in the way of the landmark picked, with the underground view on.</summary>
        public void ShowWhatIsInTheWay()
        {
            if (!LandmarkIsBlockedBelow) return;
            System.Numerics.Vector3 at = m_LandmarkBelow.Blocking[0].At;
            if (Underground.UndergroundView.Mode == Core.Underground.UndergroundViewMode.Off) Underground.UndergroundView.SetMode(Core.Underground.UndergroundViewMode.XRay);
            UnityEngine.Object.FindAnyObjectByType<Cameras.RtsCameraController>()?.JumpTo(new float3(at.X, MapSession.GroundHeight(at.X, at.Z), at.Z));
        }

        /// <summary>Whether the landmark picked carries the state's roads or railways, so the state builds it and pays it.</summary>
        public bool LandmarkIsTheStates => m_LandmarkStates != null;

        /// <summary>Whether the landmark picked is asked of the state rather than proposed: it is the state's and this player's office may only lobby for it.</summary>
        public bool LandmarkAsksTheState =>
            Landmark != null && m_LandmarkStates != null && StateAsks.MayAsk && !Core.Politics.GovernanceSession.LocalMay(m_LandmarkStates);

        /// <summary>The asset whose picture stands for the landmark picked when it has none of its own: its lead unit's. Null for none.</summary>
        public string LandmarkLeadAsset =>
            Landmark == null ? null : Core.Blueprints.LandmarkBlueprints.LeadAsset(Landmark, AssetCatalog.Current)?.FullId;

        /// <summary>
        /// The card's build button: proposes the landmark picked at its real place, for its build price. Nothing
        /// for one that stands or that is asked of the state.
        /// </summary>
        public void BuildLandmark()
        {
            if (Landmark == null) return;
            m_LandmarkAskedAt = float.MinValue; // as it is now, not as it was half a second ago
            m_LandmarkFrame = -1;
            RefreshLandmark();
            s_LandmarkCard = null;
            if (m_LandmarkStands || LandmarkAsksTheState) return;
            m_LastLandmark = new PlaceBlueprintCommand(Landmark.Key, true); // the whole, at its real place (#1665)
            SentCommands.Send(m_LastLandmark);
        }

        /// <summary>Leaves the landmark picked to be asked of the state, for its build price (<see cref="LobbyForLandmarkCommand"/>).</summary>
        void OfferLandmarkToTheState()
        {
            Core.Blueprints.BlueprintEntry entry = Landmark;
            if (!LobbyForLandmarkCommand.PlaceOf(entry.Key, out Core.Economy.MapPoint at)) return;
            StateAsks.Offer(this, Core.Politics.LobbyKind.Works, LobbyForLandmarkCommand.TargetOf(entry), new float2(at.X, at.Z),
                share => new LobbyForLandmarkCommand(entry.Key, share),
                () => this != null && CurrentMode == Mode.Single && Landmark == entry);
        }

        /// <summary>The state's permission the landmark picked needs, when it is the state's to build; null for the city's own.</summary>
        string m_LandmarkStates;

        /// <summary>The proposal sent last: its reason is shown when it was refused.</summary>
        PlaceBlueprintCommand m_LastLandmark;

        // Why the landmark picked would not be built now, what the city would pay, whether it stands, and where its units go.
        string m_LandmarkRefusal;
        long m_LandmarkCents;
        bool m_LandmarkStands;
        bool m_LandmarkUpgrade;
        int m_LandmarkFrame = -1;

        // When and for which landmark the refusal and the price were asked last: what is below ground is read for it (#1688), too much for every frame.
        float m_LandmarkAskedAt = float.MinValue;
        string m_LandmarkAskedKey;
        Core.Underground.SitingVerdict m_LandmarkBelow;

        // What is below ground in the way of the points shown (#1688), and what moving the lines there costs.
        readonly List<Core.Underground.InTheWay> m_InTheWay = new List<Core.Underground.InTheWay>();
        readonly Underground.InTheWayMarks m_InTheWayMarks = new Underground.InTheWayMarks();
        long m_LineCents;

        readonly List<Core.Blueprints.UnitPlace> m_LandmarkUnits = new List<Core.Blueprints.UnitPlace>();

        float m_Yaw, m_MoveYaw;
        CatalogAsset m_Moving;
        /// <summary>The last move sent: its reason is shown when it was refused.</summary>
        MovePlacedAssetCommand m_LastMove;

        /// <summary>Grid the position snaps to, metres; 0 for none.</summary>
        public float Grid { get; private set; }

        /// <summary>Distance between props in a row, metres.</summary>
        public float Spacing { get; private set; } = 8f;

        public float RemoveRadius { get; private set; } = 2f;

        /// <summary>The forest brush's radius, metres (issue #698).</summary>
        public float BrushRadius { get; private set; } = ForestBrush.DefaultRadius;

        /// <summary>The forest brush's density, trees per hectare.</summary>
        public float Density { get; private set; } = ForestBrush.DefaultDensity;

        readonly List<string> m_Mix = new List<string>();

        /// <summary>The species the brush plants, by full id, in equal shares; empty for the asset picked last.</summary>
        public IReadOnlyList<string> Mix => m_Mix;

        public bool InMix(string fullId) => m_Mix.Contains(fullId);

        // The dabs of the stroke being painted: where the last one was, and the trunks they planted (their commands may not have applied yet).
        float2? m_LastDab;
        readonly List<(float x, float z)> m_StrokeTrunks = new List<(float x, float z)>();
        int m_Dabs;

        /// <summary>The copy held to be put down (issue #706), null for none.</summary>
        public PlacedGroup Held { get; private set; }

        readonly Dictionary<string, CatalogAsset> m_HeldAssets = new Dictionary<string, CatalogAsset>();

        /// <summary>Whether the last click of the copy found nothing to copy: the hint says why.</summary>
        bool m_CopyMissed;

        /// <summary>The blueprint the copy held came from (issue #688), null when it was copied from the map.</summary>
        public Core.Blueprints.BlueprintEntry HeldBlueprint { get; private set; }

        /// <summary>Where on the map the drawn stations held were copied from (#1523), for their blueprint's picture; null for a blueprint picked and for a copy without stations.</summary>
        public float2? CopiedFrom { get; private set; }

        /// <summary>What of the blueprint picked could not come (its roads' packages, unknown pieces), translated; null for nothing.</summary>
        string m_HeldProblems;

        // The rectangle being dragged to copy (issue #688): where the drag began, its turn, and whether it is one yet.
        float2? m_CopyFrom;
        float m_CopyAngle;
        AreaSelection m_CopyArea;
        bool m_CopyDragging;
        static readonly float[] s_CornerX = new float[4], s_CornerZ = new float[4];

        /// <summary>The smallest side, metres, a drag must have to copy a rectangle; less is a click.</summary>
        const float MinDrag = 1f;

        public bool HasHover { get; private set; }
        public float2 Hover { get; private set; }

        /// <summary>Start of the row being drawn, while one is.</summary>
        public float2? LineStart { get; private set; }

        /// <summary>A row runs along a curve: a bend point is clicked between its ends (issue #704).</summary>
        public bool Curve { get; set; }

        /// <summary>A row started beside a road follows its kerb (issue #704).</summary>
        public bool FollowKerb { get; set; }

        /// <summary>The bend point of the curved row being drawn.</summary>
        float2? m_Bend;

        /// <summary>The road a row follows, and the path beside it; no path while the row goes straight or curves.</summary>
        readonly RoadChain m_Kerb = new RoadChain();
        List<PlanarCubic> m_KerbPath;

        /// <summary>Whether the row in hand follows a path (a kerb or a curve) rather than a straight line.</summary>
        bool Pathed => m_KerbPath != null || m_Bend.HasValue;

        /// <summary>Lets go of the row being drawn.</summary>
        void ClearLine()
        {
            LineStart = null;
            m_Bend = null;
            m_Kerb.Clear();
            m_KerbPath = null;
        }

        /// <summary>Starts a row at a clicked point, on a road's kerb when one is clicked and kerbs are followed.</summary>
        void StartLine(Unity.Entities.EntityManager em, float2 at, float2 ground)
        {
            ClearLine();
            LineStart = at;
            if (FollowKerb) RoadFollow.Start(m_Kerb, em, ground);
        }

        /// <summary>Takes a followed kerb on to the cursor.</summary>
        void UpdateKerb(float2 ground)
        {
            m_KerbPath = null;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (!m_Kerb.Active || world == null || !world.IsCreated) return;
            RoadFollow.Move(m_Kerb, world.EntityManager, ground);
            List<PlanarCubic> path = m_Kerb.Beside((road, right) => RoadVerge.Offset(road.HalfWidth, road.Pavement(right), false));
            if (path != null && PlanarPath.Length(path) >= 1.0) m_KerbPath = path;
        }

        /// <summary>The points of the row in hand, up to the cursor: along the kerb, round the bend, or straight.</summary>
        void CurrentRow()
        {
            if (m_KerbPath != null) RowAlong(m_KerbPath, m_Points, m_Yaws);
            else if (m_Bend is float2 bend)
            {
                float2 a = LineStart.Value;
                var curve = PlanarCubic.FromQuadratic(new PlanarPoint(a.x, a.y), new PlanarPoint(bend.x, bend.y), new PlanarPoint(Hover.x, Hover.y));
                RowAlong(new[] { curve }, m_Points, m_Yaws);
            }
            else Row(LineStart.Value, Hover, m_Points, m_Yaws);
        }

        /// <summary>Points and headings of a row along a path, spaced along it; run pieces end to end (issue #704).</summary>
        public void RowAlong(IReadOnlyList<PlanarCubic> path, List<float2> points, List<float> yaws)
        {
            points.Clear();
            yaws.Clear();
            var row = RunPiece(Asset) is float piece
                ? AlongPath.Run(path, piece, Yaw, PlaceAssetsCommand.MaxCopies)
                : AlongPath.Row(path, Spacing, Yaw, PlaceAssetsCommand.MaxCopies);
            foreach ((PlanarPoint point, double heading) in row)
            {
                points.Add(new float2((float)point.X, (float)point.Z));
                yaws.Add((float)heading);
            }
        }

        readonly List<(CatalogAsset asset, float2 at, float yaw)> m_Ghosts = new List<(CatalogAsset, float2, float)>();

        /// <summary>The quays' decks as they would be with <see cref="m_Ghosts"/> placed; null without a game.</summary>
        QuayDecks DecksWithGhosts(int moving)
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated ? PortSession.DecksWith(world.EntityManager, m_Ghosts, moving) : null;
        }

        readonly List<float2> m_Points = new List<float2>();
        readonly List<float> m_Yaws = new List<float>();
        readonly RoadMeshBuilder m_Ring = new RoadMeshBuilder();
        Mesh m_RingMesh, m_BlockedMesh;

        // What stands in the way of each point of the single prop, the row or the asset being moved (issue #841); null for none.
        string[] m_Refused;
        int m_SitingKey;
        float m_SitingAt = float.MinValue;

        /// <summary>How many points of the row would be skipped, because a road, a track, a junction, a building or a facility is there (issue #841).</summary>
        public int SkippedCount { get; private set; }

        void Awake()
        {
            m_RingMesh = new Mesh { name = "Prop tool ring" };
            m_BlockedMesh = new Mesh { name = "Prop tool skipped points" };
        }

        void OnDestroy()
        {
            Destroy(m_RingMesh);
            Destroy(m_BlockedMesh);
            m_InTheWayMarks.Destroy();
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            ToolCoordinator.Activated -= OnToolActivated;
            EscLadder.Leave(this);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this && CurrentMode != Mode.None) SetMode(Mode.None);
        }

        /// <summary>The asset to place; the first prop of the packages the calendar offers until one is picked.</summary>
        public CatalogAsset Asset
        {
            get
            {
                CatalogAsset a = AssetCatalog.Current.Find(AssetId);
                if (a == null)
                {
                    a = AssetCatalog.Current.Props.FirstOrDefault(p => AssetCalendar.Offered(p));
                    AssetId = a?.FullId;
                }

                return a;
            }
        }

        public bool IsOn(Mode mode) => CurrentMode == mode;

        /// <summary>Whether it may put up a building now (#1363): a landmark or another building is picked, or it moves or copies them. Street furniture and trees are none.</summary>
        public bool HoldsBuilding => CurrentMode == Mode.Move || CurrentMode == Mode.Copy ||
            ((CurrentMode == Mode.Single || CurrentMode == Mode.Line) &&
             (Landmark != null || (Asset?.Definition is AssetDefinition d && d.Type != BuildingType.Prop && d.Type != BuildingType.Vehicle)));

        public void SetMode(Mode mode)
        {
            CurrentMode = mode;
            ClearLine();
            Drop();
            Landmark = null;
            m_LastLandmark = null;
            m_LandmarkFrame = -1;
            m_LandmarkStates = null;
            if (s_LandmarkCard == this) s_LandmarkCard = null;
            m_LastMove = null;
            m_Refused = null;
            SkippedCount = 0;
            m_SitingKey = 0;
            m_InTheWay.Clear();
            m_LineCents = 0;
            m_CopyNote = m_CopyRefusal = null;
            m_LastDab = null;
            m_StrokeTrunks.Clear();
            m_CopyMissed = false;
            DropCopy();
            if (mode != Mode.None) ToolCoordinator.Activate(this);
        }

        public void Toggle(Mode mode) => SetMode(CurrentMode == mode ? Mode.None : mode);

        /// <summary>Picks the asset to place and turns placing on (single, unless a row is being made); with the forest brush, adds it to the mix or takes it out.</summary>
        public void Pick(string fullId)
        {
            if (CurrentMode == Mode.Brush)
            {
                if (!m_Mix.Remove(fullId)) m_Mix.Add(fullId);
                AssetId = fullId;
                return;
            }

            // A unit of a real landmark that ships as one blueprint is not placed by itself: the whole is picked (#1665).
            if (!PlaceBlueprintCommand.ByHandAllowed && AssetCalendar.Landmarks().Of(fullId) is Core.Blueprints.BlueprintEntry whole)
            {
                PickLandmark(whole);
                return;
            }

            Landmark = null;
            m_LastLandmark = null;

            AssetId = fullId;
            if (CurrentMode == Mode.None || CurrentMode == Mode.Remove || CurrentMode == Mode.Move || CurrentMode == Mode.Copy) SetMode(Mode.Single);
        }

        /// <summary>
        /// Picks a real landmark (#1665): the camera goes to its real place, where it is shown, and a click proposes
        /// building it there. Nothing is held at the pointer and nothing turns: a landmark stands where it stands in reality.
        /// </summary>
        public void PickLandmark(Core.Blueprints.BlueprintEntry entry)
        {
            if (entry?.Blueprint == null) return;
            SetMode(Mode.Single);
            Landmark = entry;
            m_LandmarkStates = PlaceBlueprintCommand.StatePermission(entry);
            RefreshLandmark();
            if (m_LandmarkUnits.Count == 0) return;
            float2 middle = float2.zero;
            foreach (Core.Blueprints.UnitPlace u in m_LandmarkUnits) middle += new float2((float)u.X, (float)u.Z);
            middle /= m_LandmarkUnits.Count;
            UnityEngine.Object.FindAnyObjectByType<Cameras.RtsCameraController>()?.JumpTo(new float3(middle.x, MapSession.GroundHeight(middle.x, middle.y), middle.y));
        }

        /// <summary>
        /// Where the units of the landmark picked stand on this map, whether it stands already, what the city would
        /// pay and why it would not be built now (null when it would); where it stands once a frame, the rest twice a second.
        /// </summary>
        void RefreshLandmark()
        {
            if (m_LandmarkFrame == Time.frameCount) return;
            m_LandmarkFrame = Time.frameCount;
            m_LandmarkUnits.Clear();
            m_LandmarkStands = false;
            List<Core.Blueprints.UnitPlace> units = PlaceBlueprintCommand.PlacesOnMap(Landmark.Key);
            if (units != null) m_LandmarkUnits.AddRange(units);
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                (m_LandmarkRefusal, m_LandmarkCents, m_LandmarkUpgrade, m_LandmarkBelow, m_LandmarkAskedKey) = (null, 0, false, null, null);
                return;
            }

            m_LandmarkStands = Simulation.Assets.PlacedBlueprints.IsOnMap(world.EntityManager, Landmark.Key);
            if (m_LandmarkAskedKey == Landmark.Key && Time.unscaledTime - m_LandmarkAskedAt < 0.5f) return;
            m_LandmarkAskedKey = Landmark.Key;
            m_LandmarkAskedAt = Time.unscaledTime;
            m_LandmarkRefusal = PlaceBlueprintCommand.WhyNotProposed(world.EntityManager, Landmark.Key, out m_LandmarkCents, out m_LandmarkUpgrade, out m_LandmarkBelow);
        }

        /// <summary>The next brush density up (1) or down (-1).</summary>
        public void StepDensity(int direction) => Density = ForestBrush.StepDensity(Density, direction);

        /// <summary>The brush grows or shrinks by a quarter.</summary>
        public void ScaleBrush(float factor) => BrushRadius = math.clamp(BrushRadius * factor, ForestBrush.MinRadius, ForestBrush.MaxRadius);

        /// <summary>Lets go of the copy held.</summary>
        void DropCopy()
        {
            Held = null;
            HeldBlueprint = null;
            CopiedFrom = null;
            m_HeldProblems = null;
            m_HeldAssets.Clear();
            m_CopyFrom = null;
            m_CopyDragging = false;
        }

        /// <summary>
        /// Holds a blueprint to put down (issue #688), as a copy: copy mode, turned and mirrored as any copy.
        /// What cannot come (a road whose package is missing, a piece this game does not know) is left out and said in the hint.
        /// False, and nothing held, when nothing of it can come.
        /// </summary>
        public bool HoldBlueprint(Core.Blueprints.BlueprintEntry entry)
        {
            if (entry?.Blueprint == null) return false;
            var problems = new List<string>();
            PlacedGroup group = BlueprintSections.ToGroup(entry.Blueprint, problems);
            return Hold(group, entry, problems);
        }

        /// <summary>Holds a blueprint read from text (pasted from the clipboard, issue #688); as <see cref="HoldBlueprint"/>.</summary>
        public bool HoldBlueprint(Core.Blueprints.Blueprint blueprint, List<string> problems)
        {
            if (blueprint == null) return false;
            problems ??= new List<string>();
            PlacedGroup group = BlueprintSections.ToGroup(blueprint, problems);
            var entry = new Core.Blueprints.BlueprintEntry { Blueprint = blueprint };
            return Hold(group, entry, problems);
        }

        bool Hold(PlacedGroup group, Core.Blueprints.BlueprintEntry entry, List<string> problems)
        {
            SetMode(Mode.Copy);
            // A station preset (#1381) may hold nothing but platforms and parts: it is held all the same.
            bool preset = PresetPlacement.IsPreset(entry?.Blueprint);
            if (group == null || group.IsEmpty && !preset) return false;
            Held = group;
            HeldBlueprint = entry;
            m_HeldProblems = problems.Count == 0 ? null : LeftOutText(problems.Count, problems[0]);
            FindHeldModels();
            return true;
        }

        static string LeftOutText(int count, string reason) =>
            // TRANSLATORS: Added to the prop tool hint when a blueprint is held and some of it cannot be built here. {0} is how many pieces are left out; {1} is the first reason.
            Translations.N(count, "{0} piece left out: {1}", "{0} pieces left out: {1}", count, reason);

        /// <summary>The models of the copy held, for its ghost.</summary>
        void FindHeldModels()
        {
            m_HeldAssets.Clear();
            if (Held == null) return;
            foreach (PlacedGroup.Item it in Held.Items)
            {
                if (!m_HeldAssets.ContainsKey(it.AssetId) && AssetCatalog.Current.Find(it.AssetId) is CatalogAsset a) m_HeldAssets[it.AssetId] = a;
            }

            foreach (PlacedGroup.Service sv in Held.Services)
            {
                if (!m_HeldAssets.ContainsKey(sv.Id) && AssetCatalog.Current.Find(sv.Id) is CatalogAsset a) m_HeldAssets[sv.Id] = a;
            }
        }

        /// <summary>Mirrors the copy held across its north–south line (M).</summary>
        public void MirrorCopy() => Held?.Mirror();

        /// <summary>Lets go of the asset held to be moved; it stays where it stands.</summary>
        void Drop()
        {
            MovingId = 0;
            m_Moving = null;
        }

        /// <summary>
        /// Picks up the placed asset at a map point (the smallest footprint there, <see cref="PlacedPicking"/>),
        /// keeping its heading. False when nothing is there, or its package is not loaded.
        /// </summary>
        public bool PickUp(Unity.Entities.EntityManager em, float2 point)
        {
            float best = float.MaxValue;
            PlacedAsset found = default;
            CatalogAsset foundAsset = null;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                CatalogAsset a = AssetCatalog.Current.Find(placed.AssetKey);
                if (a == null) continue;
                float score = PlacedPicking.Score(point.x, point.y, placed.Position.x, placed.Position.y, placed.Yaw,
                    (float)a.Definition.WidthMetres, (float)a.Definition.DepthMetres);
                if (score < 0f || score >= best) continue;
                best = score;
                found = placed;
                foundAsset = a;
            }

            if (foundAsset == null) return false;
            m_LastMove = null;
            m_MoveYaw = found.Yaw;
            MovingId = found.Id;
            m_Moving = foundAsset;
            return true;
        }

        /// <summary>Turns the heading; the copy held turns as a whole about its middle.</summary>
        public void Turn(float degrees)
        {
            if (CurrentMode == Mode.Copy && Held != null) Held.Turn(degrees);
            else if (CurrentMode == Mode.Copy) m_CopyAngle = Wrap360(m_CopyAngle + degrees);   // the rectangle to copy (#688)
            else Yaw = Wrap360(Yaw + degrees);
        }

        public void SetYaw(float degrees) => Yaw = Wrap360(degrees);

        static float Wrap360(float degrees)
        {
            float d = degrees % 360f;
            return d < 0f ? d + 360f : d;
        }

        /// <summary>Next grid size: none, 0.5, 1, 2, 5 m.</summary>
        public void CycleGrid()
        {
            int i = System.Array.IndexOf(GridSizes, Grid);
            Grid = GridSizes[(i + 1) % GridSizes.Length];
        }

        public void SetSpacing(float metres) => Spacing = math.clamp(math.round(metres * 2f) / 2f, MinSpacing, MaxSpacing);

        public float2 SnapPoint(float2 p) => Grid > 0f ? math.round(p / Grid) * Grid : math.round(p * 100f) / 100f;

        /// <summary>Points and headings of a row from <paramref name="a"/> to <paramref name="b"/>, one every <see cref="Spacing"/>, both ends included when they fall on the spacing.</summary>
        public void Row(float2 a, float2 b, List<float2> points, List<float> yaws)
        {
            points.Clear();
            yaws.Clear();
            // A fence, a wall, a railing or a hedge is laid end to end along the line, its long side along it (issue #703).
            if (RunPiece(Asset) is float piece)
            {
                foreach ((float x, float z, float yaw) in RunPieces.Lay(a.x, a.y, b.x, b.y, piece, Yaw, PlaceAssetsCommand.MaxCopies))
                {
                    points.Add(new float2(x, z));
                    yaws.Add(yaw);
                }

                return;
            }

            float length = math.distance(a, b);
            float2 dir = length > 1e-3f ? (b - a) / length : new float2(0f, 1f);
            float heading = math.degrees(math.atan2(dir.x, dir.y)) + Yaw;
            int count = (int)math.floor(length / Spacing + 1e-3f) + 1;
            count = math.min(count, PlaceAssetsCommand.MaxCopies);
            for (int i = 0; i < count; i++)
            {
                points.Add(a + dir * (Spacing * i));
                yaws.Add(heading);
            }
        }

        /// <summary>The length of a run piece (its width), when the asset is laid end to end along a row (issue #703); null for one placed at the spacing.</summary>
        public static float? RunPiece(CatalogAsset asset) =>
            asset != null && RunPieces.IsRunPiece(asset.Definition.WidthMetres, asset.Definition.DepthMetres) ? (float)asset.Definition.WidthMetres : (float?)null;

        // The drawing aids for a row (#598): this frame's aim, and the row placed last, which Shift and Alt measure from.
        Aim m_Aim;
        float2 m_PrevRow;
        bool m_HasPrevRow;

        public string Hint()
        {
            CatalogAsset asset = Asset;
            string name = asset != null ? NameUnits.Shown(asset.Definition.Name) : Translations.T("No props in the loaded packages");
            // TRANSLATORS: "grid {0}": A text in the prop tool. {0} is a length | "no grid": A text in the prop tool. Short text: keep the translation short too
            string grid = Grid > 0f ? Translations.T("grid {0}", DisplayUnits.Length(Grid)) : Translations.T("no grid");
            string at = HasHover ? $"x {DisplayUnits.StripWidth(Hover.x)}, z {DisplayUnits.StripWidth(Hover.y)}" : string.Empty;
            string heading = Yaw.ToString("0.#", CultureInfo.InvariantCulture) + "°";
            switch (CurrentMode)
            {
                case Mode.Single when Landmark != null:
                    RefreshLandmark();
                    // TRANSLATORS: Hint of the prop tool when a real landmark that already stands was picked in the dock (#1665). {0} is the landmark's name
                    if (m_LandmarkStands) return Translations.T("{0} stands in this city, at its real place.", NameUnits.Shown(Landmark.Blueprint.Name));
                    // TRANSLATORS: A line of the prop tool's hint when the real landmark picked takes the place of one that stands (#1677): a package's own version of a bridge, built over the standing one
                    string over = m_LandmarkUpgrade ? "\n" + Translations.T("It is built over the one that stands, as an upgrade.") : string.Empty;
                    if (LandmarkAsksTheState)
                    {
                        // TRANSLATORS: Hint of the prop tool when a real landmark that is the state's to build was picked in the dock (#1665). {0} is the landmark's name
                        return Translations.T("{0} is the state's to build, at its real place, shown on the map. Click, then ask the state for it. Nothing is built until the state grants it.", NameUnits.Shown(Landmark.Blueprint.Name))
                               + over + (StateAsks.HintLine(this) is string asked ? "\n" + asked : string.Empty);
                    }

                    // TRANSLATORS: Hint of the prop tool when a real landmark was picked in the dock, before the click that opens its card (#1665). {0} is the landmark's name
                    string whole = Translations.T("{0} is built only at its real place, shown on the map. Click, then press the build button to build it there.", NameUnits.Shown(Landmark.Blueprint.Name)) + over;
                    return m_LastLandmark != null && SentCommands.Result(m_LastLandmark).Reason is string notBuilt ? whole + "\n" + Translations.T(notBuilt) : whole;
                case Mode.Single:
                    // TRANSLATORS: A text in the prop tool. {0} is a name
                    return Translations.T("{0}: click to place. R turns 15°, Shift+R 1°, G changes the grid.", name) +
                           $"\n{at}, {heading}, {grid}" + PortHint(asset);
                case Mode.Line:
                    // How many and how long are on the card by the cursor (#463, #598); a fence or hedge goes end to end (#703).
                    // TRANSLATORS: Part of the prop tool hint, about props placed along a line. {0} is a length with its unit: how long each piece is.
                    string every = RunPiece(asset) is float piece ? Translations.T("end to end, pieces of {0}", DisplayUnits.Length(piece))
                        // TRANSLATORS: A text in the prop tool. {0} is a length
                        : Translations.T("every {0}", DisplayUnits.Length(Spacing));
                    string row = LineStart.HasValue ? every : Translations.T("click where the row starts") + ", " + every;
                    if (LineStart.HasValue && SkippedCount > 0) row += ", " + SkippedText();
                    string shape = m_KerbPath != null ? "\n" + Translations.T("Following the road: move along it, on the side you want, and click.")
                        : Curve && LineStart.HasValue && !m_Bend.HasValue ? "\n" + Translations.T("Click the bend point.")
                        : string.Empty;
                    // TRANSLATORS: A text in the prop tool. {0} is a name
                    return Translations.T("{0}: click the start and the end of a row. [ and ] change the spacing, R turns them, G changes the grid.", name) +
                           $"\n{row}, {heading}, {grid}" + shape;
                case Mode.Move:
                    if (MovingId != 0)
                    {
                        // TRANSLATORS: A text in the prop tool. {0} is the shown
                        return Translations.T("{0}: click where it goes. R turns 15°, Shift+R 1°, G changes the grid; right-click leaves it where it was.",
                                   NameUnits.Shown(m_Moving.Definition.Name)) + $"\n{at}, {heading}, {grid}" + PortHint(m_Moving);
                    }

                    string moved = Translations.T("Click a prop, a tree or a placed building to pick it up.");
                    return m_LastMove?.Reason is string why ? moved + "\n" + Translations.T(why) : moved;
                case Mode.Brush:
                    return Translations.T("Hold the button to plant trees, Ctrl to thin them to the density. [ and ] change the brush, Shift+[ and Shift+] the density. Pick trees in the menu to mix them.") +
                           // TRANSLATORS: Hint of the tree brush. {0} is the width of the brush as a length with its unit, {1} a number of trees per hectare, {2} a short list of the tree kinds in the mix.
                           "\n" + Translations.T("{0} across, {1} trees a hectare, {2}", DisplayUnits.Length(BrushRadius * 2f), Density.ToString("0", CultureInfo.InvariantCulture), MixText());
                case Mode.Copy:
                    if (Held != null && PresetPlacement.IsPreset(HeldBlueprint?.Blueprint))
                    {
                        // TRANSLATORS: Hint of the prop tool while a station preset is held (#1381). {0} is the preset's name.
                        return Translations.T("Click a railway to put the station {0} beside it. Turned more than a quarter with R it runs the other way along the track; M puts it on the other side; right-click lets it go.", HeldBlueprint.Blueprint.Name) +
                               (m_HeldProblems != null ? "\n" + m_HeldProblems : string.Empty);
                    }

                    if (Held != null)
                    {
                        return Translations.T("Click to put the copy down, as often as you like. R turns it 15°, Shift+R 1°, M mirrors it; right-click lets it go.") +
                               // TRANSLATORS: Part of the prop tool hint. {0} is the number of props held in the copy; can be 1.
                               "\n" + Translations.N(Held.Count, "{0} in the copy", "{0} in the copy", Held.Count) +
                               // TRANSLATORS: Part of the prop tool hint, after the number of props in the copy. {0} is how many roads, tracks, utility lines and service buildings the copy also holds; can be 1.
                               (Held.PieceCount > 0 ? ", " + Translations.N(Held.PieceCount, "{0} road, line or service", "{0} roads, lines and services", Held.PieceCount) : string.Empty) +
                               ", " + Held.Turned.ToString("0.#", CultureInfo.InvariantCulture) + "°" +
                               // TRANSLATORS: Added to the prop tool hint when the copied props are flipped like in a mirror. An adjective.
                               (Held.Mirrored ? ", " + Translations.T("mirrored") : string.Empty) +
                               (m_HeldProblems != null ? "\n" + m_HeldProblems : string.Empty);
                    }

                    if (m_CopyDragging)
                    {
                        // TRANSLATORS: Hint of the prop tool while a rectangle is dragged to copy. {0} and {1} are lengths with their units, {2} the rectangle's turn in degrees.
                        return Translations.T("Let go to copy what is inside. R turns the rectangle.") + "\n" +
                               // TRANSLATORS: The size and turn of the rectangle dragged to copy with the prop tool (#688). {0} and {1} are lengths with their units, {2} the turn in degrees
                               Translations.T("{0} by {1}, {2}°", DisplayUnits.Length(m_CopyArea.Width), DisplayUnits.Length(m_CopyArea.Depth),
                                   m_CopyAngle.ToString("0.#", CultureInfo.InvariantCulture));
                    }

                    // TRANSLATORS: Hint of the prop tool in copy mode. {0} is a distance with its unit. [ and ] are keyboard keys; keep them.
                    string copy = Translations.T("Click to copy the props, trees, placed buildings, roads, utility lines and service buildings within {0}, or drag a rectangle round them. [ and ] change the reach.", DisplayUnits.Length(RemoveRadius));
                    if (m_CopyMissed && m_HeldProblems != null) return copy + "\n" + m_HeldProblems; // #1523: a station left out
                    // TRANSLATORS: Added to the prop tool hint in copy mode when the click found nothing to copy.
                    return m_CopyMissed ? copy + "\n" + Translations.T("Nothing there can be copied: real landmarks and their decks stay where they are.") : copy;
                case Mode.Remove:
                    // TRANSLATORS: A text in the prop tool. {0} is a length
                    // Why something here may not be removed is on the card by the cursor (#463).
                    return Translations.T("Click to remove the props and trees within {0}. [ and ] change the reach.", DisplayUnits.Length(RemoveRadius));
                default:
                    return null;
            }
        }

        /// <summary>The brush's species as the player reads them: the names of the mix, or of the asset picked.</summary>
        string MixText()
        {
            List<CatalogAsset> species = Species();
            if (species.Count == 0) return Translations.T("No props in the loaded packages");
            return string.Join(", ", species.Select(a => NameUnits.Shown(a.Definition.Name)));
        }

        /// <summary>What the brush plants: the mix's assets still loaded, else the one picked.</summary>
        List<CatalogAsset> Species()
        {
            var list = new List<CatalogAsset>();
            foreach (string id in m_Mix)
            {
                CatalogAsset a = AssetCatalog.Current.Find(id);
                if (a != null && PlaceAssetsCommand.CanPlace(a.Definition)) list.Add(a);
            }

            if (list.Count == 0 && Asset != null) list.Add(Asset);
            return list;
        }

        /// <summary>
        /// One dab of the brush at the cursor (issue #698): plants the mix there, clear of what stands and of
        /// the water, one place command per species (the commands leave out roads, tracks and buildings);
        /// with Ctrl, thins the trees there down to the density instead.
        /// </summary>
        void Dab(Unity.Entities.EntityManager em, float2 centre, bool thin)
        {
            m_Dabs++;
            ulong seed = (ulong)(uint)m_Dabs * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)math.hash(centre);
            if (thin)
            {
                CommandQueue.Enqueue(new ThinPlacedTreesCommand(centre, BrushRadius, Density, (int)(uint)seed));
                return;
            }

            List<CatalogAsset> species = Species();
            if (species.Count == 0) return;
            float reach = BrushRadius + ForestBrush.MinGap(Density);
            var standing = new List<(float x, float z)>(m_StrokeTrunks);
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                if (math.distancesq(placed.Position, centre) <= reach * reach) standing.Add((placed.Position.x, placed.Position.y));
            }

            var weights = new float[species.Count];
            for (int i = 0; i < weights.Length; i++) weights[i] = 1f;
            List<BrushTree> trees = ForestBrush.Scatter(centre.x, centre.y, BrushRadius, Density, weights, seed, standing, PlaceAssetsCommand.MaxCopies);
            var points = new List<float2>[species.Count];
            var yaws = new List<float>[species.Count];
            var sizes = new List<float>[species.Count];
            foreach (BrushTree t in trees)
            {
                var p = new float2(t.X, t.Z);
                if (MapSession.Current.IsWater(p)) continue;
                points[t.Species] ??= new List<float2>();
                yaws[t.Species] ??= new List<float>();
                sizes[t.Species] ??= new List<float>();
                points[t.Species].Add(p);
                yaws[t.Species].Add(t.Yaw);
                sizes[t.Species].Add(t.Size);
                m_StrokeTrunks.Add((t.X, t.Z));
            }

            for (int i = 0; i < species.Count; i++)
            {
                if (points[i] == null) continue;
                // Each tree 15 % smaller or larger than its model, as the brush drew it (#698).
                CommandQueue.Enqueue(new PlaceAssetsCommand(species[i].FullId, points[i].ToArray(), yaws[i].ToArray()) { Sizes = sizes[i].ToArray() });
            }
        }

        /// <summary>
        /// Copies what may be copied within reach of a point (issue #706) or inside the rectangle dragged (issue #688):
        /// placed assets whose package is loaded and that may be placed again (not a real landmark), each at its size,
        /// with the roads and tracks, utility lines, facilities and service buildings there (<see cref="CopyPieces"/>).
        /// With a drawn station wholly inside (#1523) the copy is a blueprint, held and put down as a station preset is.
        /// </summary>
        bool Copy(Unity.Entities.EntityManager em, AreaSelection? area, float2 centre)
        {
            CopyPieces.Copied copied = area is AreaSelection rectangle ? CopyPieces.WithStationsInside(em, rectangle) : CopyPieces.WithStationsNear(em, centre, RemoveRadius);
            Held = copied.IsEmpty ? null : copied.Group;
            HeldBlueprint = copied.Station == null ? null : new Core.Blueprints.BlueprintEntry { Blueprint = copied.Station };
            CopiedFrom = copied.Station == null ? (float2?)null : copied.Middle;
            m_HeldProblems = copied.LeftOut.Count == 0 ? null : LeftOutText(copied.LeftOut.Count, Translations.T(copied.LeftOut[0]));
            FindHeldModels();
            return Held != null;
        }

        /// <summary>Puts the copy held down with its middle at a point, as one command and one undo (issue #688).</summary>
        void PutCopyDown(float2 centre)
        {
            // A station preset (#1381) goes down as one command of its own: fitted onto the track under the cursor.
            if (PresetPlacement.IsPreset(HeldBlueprint?.Blueprint))
            {
                Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return;
                PlacePresetCommand preset = PresetPlacement.Command(world.EntityManager, HeldBlueprint, centre, Held.Turned, Held.Mirrored);
                if (preset != null) CommandQueue.Enqueue(preset);
                return;
            }

            CommandQueue.Enqueue(CopyPieces.Paste(Held, centre));
        }

        /// <summary>How many points of the row are skipped, as the player reads it (issue #841).</summary>
        string SkippedText() => SkippedText(SkippedCount);

        // TRANSLATORS: A text in the prop tool. {0} is the count
        static string SkippedText(int count) => Translations.N(count, "{0} skipped: something is in the way", "{0} skipped: something is in the way", count);

        /// <summary>
        /// Asks what stands where each point would go (issue #841), as the place command will: not more than twice a second,
        /// and at once when the points, the asset or the heading change. The asset being moved does not stand in its own way.
        /// </summary>
        void RefreshSiting()
        {
            CatalogAsset asset = CurrentMode == Mode.Move ? m_Moving : Asset;
            bool placing = CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0 || CurrentMode == Mode.Line && LineStart.HasValue;
            if (!placing || asset == null || m_Points.Count == 0)
            {
                m_Refused = null;
                SkippedCount = 0;
                m_SitingKey = 0;
                m_InTheWay.Clear();
                m_LineCents = 0;
                return;
            }

            var hash = new System.HashCode();
            hash.Add(asset.Key);
            hash.Add(m_Points.Count);
            hash.Add(m_Points[0]);
            hash.Add(m_Points[m_Points.Count - 1]);
            hash.Add(m_Yaws[0]);
            hash.Add(MovingId);
            int key = hash.ToHashCode();
            if (key == m_SitingKey && Time.unscaledTime - m_SitingAt < 0.5f) return;
            m_SitingKey = key;
            m_SitingAt = Time.unscaledTime;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            bool city = world != null && world.IsCreated;
            m_Refused = city ? PropSiting.Previewed(world.EntityManager, asset, m_Points, m_Yaws, MovingId) : null;
            if (city) m_Refused = PropSiting.Below(world.EntityManager, asset, m_Points, m_Yaws, MovingId, m_Refused, m_InTheWay, out m_LineCents); // #1688
            SkippedCount = 0;
            if (m_Refused == null) return;
            foreach (string r in m_Refused)
            {
                if (r != null) SkippedCount++;
            }
        }

        // What the card says of a held copy's buildings below ground (#1688), translated; null for nothing.
        string m_CopyNote, m_CopyRefusal;

        /// <summary>
        /// What is below ground in the way of the buildings of the copy or blueprint held (#1688), as their commands will find
        /// it: asked again twice a second, and sooner when it moves or turns. Not asked for a copy of trees or roads.
        /// </summary>
        void RefreshCopySiting()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            bool digs = false;
            foreach (CatalogAsset a in m_HeldAssets.Values) digs |= OpenSquare.Core.Underground.AssetUnderground.TakesRoom(a?.Definition);
            if (!digs || Held == null || world == null || !world.IsCreated)
            {
                m_InTheWay.Clear();
                m_LineCents = 0;
                m_CopyNote = m_CopyRefusal = null;
                return;
            }

            var hash = new System.HashCode();
            hash.Add(Hover);
            hash.Add(Held.Turned);
            hash.Add(Held.Mirrored);
            hash.Add(Held.Items.Count);
            int key = hash.ToHashCode();
            float age = Time.unscaledTime - m_SitingAt;
            if (m_SitingKey != 0 && age < (key == m_SitingKey ? 0.5f : 0.1f)) return;
            m_SitingKey = key == 0 ? 1 : key;
            m_SitingAt = Time.unscaledTime;

            bool preset = PresetPlacement.IsPreset(HeldBlueprint?.Blueprint);
            PasteBlueprintCommand paste = preset
                ? PresetPlacement.Command(world.EntityManager, HeldBlueprint, Hover, Held.Turned, Held.Mirrored)?.Pieces
                : CopyPieces.Paste(Held, Hover);
            PropSiting.PasteBelow below = PropSiting.Below(world.EntityManager, paste);
            m_InTheWay.Clear();
            m_InTheWay.AddRange(below.InTheWay);
            m_LineCents = below.LineCents;
            m_CopyNote = m_CopyRefusal = null;
            if (below.Refused > 0)
            {
                string why = Translations.T(below.Reason);
                if (!preset && Held.Count + Held.PieceCount == below.Refused) m_CopyRefusal = why; // nothing of it would be built
                else m_CopyNote = SkippedText(below.Refused) + "\n" + why;
            }

            if (LineNote(m_LineCents) is string moved) m_CopyNote = m_CopyNote == null ? moved : m_CopyNote + "\n" + moved;
        }

        string m_CopyWoodLocked;
        int m_CopyWoodKey;
        float m_CopyWoodMoved;
        bool m_CopyWoodAsked;

        /// <summary>
        /// Whether the roads and utility facilities of the copy or blueprint held take a wood the state has to permit first
        /// (#1823). Each road is planned for it, so only once the pointer has rested. A station preset's own quote says it.
        /// </summary>
        void RefreshCopyWood()
        {
            const float Rest = 0.2f;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (Held == null || (Held.Roads.Count == 0 && Held.Facilities.Count == 0) || PresetPlacement.IsPreset(HeldBlueprint?.Blueprint) ||
                world == null || !world.IsCreated)
            {
                m_CopyWoodLocked = null;
                m_CopyWoodKey = 0;
                return;
            }

            int key = System.HashCode.Combine(Held, Hover, Held.Turned, Held.Mirrored, RoadTool.WoodsVersion());
            if (key != m_CopyWoodKey)
            {
                m_CopyWoodKey = key;
                m_CopyWoodMoved = Time.unscaledTime;
                m_CopyWoodAsked = false;
                m_CopyWoodLocked = null;
            }

            if (m_CopyWoodAsked || Time.unscaledTime - m_CopyWoodMoved < Rest) return;
            m_CopyWoodAsked = true;
            m_CopyWoodLocked = CopyPieces.Paste(Held, Hover)?.PermitRefusal(world.EntityManager, OpenSquare.Core.Politics.GovernanceSession.LocalPlayer);
        }

        /// <summary>Whether the point at this index of the ghost would be left out.</summary>
        bool IsSkipped(int i) => m_Refused != null && i < m_Refused.Length && m_Refused[i] != null;

        /// <summary>The player acts as the state (<c>state.grid</c>); the commands check it again for the issuer (issue #818).</summary>
        static bool ActsAsState => OpenSquare.Core.Politics.GovernanceSession.LocalMay(OpenSquare.Core.Politics.Permissions.StateGrid);

        /// <summary>The number of the placed blueprint the removal would take as a whole: a unit of it is under the cursor and nothing else is; null otherwise (#1623).</summary>
        int? WholeUnderRemoval()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (!HasHover || world == null || !world.IsCreated) return null;
            Unity.Mathematics.float2 at = PlacedAssets.Snap(Hover);
            if (RemovePlacedAssetsCommand.IdsNear(world.EntityManager, at, RemoveRadius).Count > 0) return null;
            return RemovePlacedAssetsCommand.WholeNear(world.EntityManager, at, RemoveRadius)?.Id;
        }

        /// <summary>Why a structure under the cursor may not be removed, for another level's line under its decks (issue #818), translated; null otherwise.</summary>
        string RemovalRefusal()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (ActsAsState || OpenSquare.Core.GameSession.IsScenarioEditor || !HasHover || world == null || !world.IsCreated) return null;
            var ids = RemovePlacedAssetsCommand.IdsNear(world.EntityManager, PlacedAssets.Snap(Hover), RemoveRadius);
            string why = OpenSquare.Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(world.EntityManager, ids);
            return why == null ? null : Translations.T(why);
        }

        /// <summary>
        /// The card by the cursor (#463, #598): a row's length, angle and slope and how many it holds, with Shift
        /// snapping its angle and length and Alt keeping it straight on from the row before; why a removal is refused.
        /// </summary>
        void ShowCursorCard(Keyboard keyboard)
        {
            m_Aim = default;
            if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                if (!Pathed)
                {
                    float2 start = LineStart.Value;
                    float3 anchor = new float3(start.x, 0f, start.y);
                    float3 end = new float3(Hover.x, 0f, Hover.y);
                    m_Aim = LineAids.Apply(anchor, ref end, m_HasPrevRow, new float3(m_PrevRow.x, 0f, m_PrevRow.y), keyboard);
                    Hover = end.xz;
                    LineAids.Show(m_Aim, anchor, end);
                }

                CurrentRow();
                RefreshSiting();
                if (m_Points.Count > 0)
                {
                    // The points that fall on a road are left out and the rest keep their spacing: the card counts both (#841).
                    int kept = m_Points.Count - SkippedCount;
                    // TRANSLATORS: A text in the prop tool. {0} is the count
                    string note = Translations.N(kept, "{0} in the row", "{0} in the row", kept);
                    if (SkippedCount > 0) note += "\n" + SkippedText();
                    if (LineNote(m_LineCents) is string moved) note += "\n" + moved;
                    CostPreview.Show(new CostQuote { Note = note, CostCents = m_LineCents, Refusal = kept == 0 && SkippedCount > 0 ? Translations.T(PropSiting.First(m_Refused)) : null }, Time.frameCount);
                }
            }
            else if (CurrentMode == Mode.Single && Landmark != null)
            {
                // What proposing the landmark costs the city and why it would not be built, before the click (#1665).
                // Short of money, the card offers the ways out, as for anything else (#882).
                RefreshLandmark();
                if (!m_LandmarkStands) CostPreview.Show(new CostQuote { CostCents = m_LandmarkCents, Refusal = m_LandmarkRefusal, Note = LineNote(LandmarkLineCents) }, Time.frameCount);
            }
            else if ((CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0) && m_Points.Count == 1)
            {
                // Why a prop may not go here is on the card by the cursor, before the click (#632, #841).
                RefreshSiting();
                if (PropSiting.First(m_Refused) is string inTheWay)
                {
                    CostPreview.Show(new CostQuote { Refusal = Translations.T(inTheWay) }, Time.frameCount);
                }
                else
                {
                    long cents = (GroundCents() ?? 0) + m_LineCents; // the ground it levels (#1656) and the lines it moves (#1688)
                    if (cents > 0) CostPreview.Show(new CostQuote { CostCents = cents, Note = LineNote(m_LineCents) }, Time.frameCount);
                }
            }
            else if (CurrentMode == Mode.Copy && Held != null)
            {
                // What its buildings meet below ground, before the click (#1688); a station preset's price joins it as it is drawn.
                RefreshCopySiting();
                RefreshCopyWood();
                string stopped = m_CopyRefusal ?? (m_CopyWoodLocked != null ? Translations.T(m_CopyWoodLocked) : null);
                if (m_CopyNote != null || stopped != null) CostPreview.Show(new CostQuote { Note = m_CopyNote, Refusal = stopped }, Time.frameCount);
            }
            else if (CurrentMode == Mode.Remove && RemovalRefusal() is string refused)
            {
                CostPreview.Show(new CostQuote { Refusal = refused }, Time.frameCount);
            }
        }

        /// <summary>What of the price is for moving pipes and cables (#1688), translated; null for nothing.</summary>
        public static string LineNote(long cents) =>
            // TRANSLATORS: Part of the price of a landmark or building, shown before it is placed (#1688): the pipes and cables under it have to be moved. {0} is an amount of money
            cents > 0 ? Translations.T("Moving pipes and cables: {0}", DisplayUnits.Money(cents / 100.0)) : null;

        int m_GroundKey;
        float m_GroundSince;
        long? m_GroundCents;

        /// <summary>
        /// What the ground of a landmark would cost here (#1656), or null while the pointer moves: it reads the ground
        /// under a whole landmark, so it waits until the pointer rests.
        /// </summary>
        long? GroundCents()
        {
            CatalogAsset asset = CurrentMode == Mode.Move ? m_Moving : Asset;
            if (asset == null) return null;
            int key = System.HashCode.Combine(asset.Key, m_Points[0], m_Yaws[0], MovingId);
            if (key != m_GroundKey)
            {
                m_GroundKey = key;
                m_GroundSince = Time.unscaledTime;
                m_GroundCents = null;
            }

            if (m_GroundCents == null && Time.unscaledTime - m_GroundSince > 0.15f)
            {
                Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return null;
                m_GroundCents = PlaceAssetsCommand.GroundCents(world.EntityManager, asset.FullId, m_Points[0], m_Yaws[0], MovingId);
            }

            return m_GroundCents;
        }

        /// <summary>A port facility's berths where it would stand, or why it cannot (issue #213); empty for anything else.</summary>
        string PortHint(CatalogAsset asset)
        {
            if (asset?.Definition.Port == null || !HasHover) return string.Empty;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return string.Empty;
            string text = OpenSquare.Simulation.Transport.PortSession.Preview(world.EntityManager, asset, Hover, Yaw);
            return string.IsNullOrEmpty(text) ? string.Empty : "\n" + text;
        }

        /// <summary>Esc (the ladder, #465): the line started goes, then the asset being moved, then the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None || !MapSession.HasMap) return false;
            if (m_Bend.HasValue) m_Bend = null;
            else if (LineStart.HasValue) ClearLine();
            else if (MovingId != 0) Drop();
            else if (Held != null) DropCopy();
            else SetMode(Mode.None);
            return true;
        }

        void Update()
        {
            HasHover = false;
            if (CurrentMode == Mode.None || !MapSession.HasMap) return;
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (keyboard != null)
            {
                bool shift = keyboard.shiftKey.isPressed;
                if (KeyInput.Pressed(KeyIds.Rotate, keyboard)) Turn(shift ? FineTurn : CoarseTurn);
                if (KeyInput.Pressed(KeyIds.PropGrid, keyboard)) CycleGrid();
                if (KeyInput.Pressed(KeyIds.PropMirror, keyboard)) MirrorCopy();
                bool reach = CurrentMode == Mode.Remove || CurrentMode == Mode.Copy && Held == null;
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard))
                {
                    if (CurrentMode == Mode.Brush)
                    {
                        if (shift) StepDensity(-1);
                        else ScaleBrush(0.8f);
                    }
                    else if (reach) RemoveRadius = math.max(0.5f, RemoveRadius / 1.5f);
                    else SetSpacing(Spacing - (Spacing > 10f ? 1f : 0.5f));
                }

                if (KeyInput.Pressed(KeyIds.StepMore, keyboard))
                {
                    if (CurrentMode == Mode.Brush)
                    {
                        if (shift) StepDensity(1);
                        else ScaleBrush(1.25f);
                    }
                    else if (reach) RemoveRadius = math.min(RemovePlacedAssetsCommand.MaxRadius, RemoveRadius * 1.5f);
                    else SetSpacing(Spacing + (Spacing >= 10f ? 1f : 0.5f));
                }
            }

            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (m_CopyFrom.HasValue)
                {
                    m_CopyFrom = null;
                    m_CopyDragging = false;
                }
                else if (m_Bend.HasValue) m_Bend = null;
                else if (LineStart.HasValue) ClearLine();
                else if (MovingId != 0) Drop();
                else if (Held != null) DropCopy();
                else SetMode(Mode.None);
                return;
            }

            // A stroke ends when the button is let go: the next one keeps its distance from what has applied.
            if (!mouse.leftButton.isPressed)
            {
                m_LastDab = null;
                m_StrokeTrunks.Clear();
            }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            HasHover = true;
            Hover = CurrentMode == Mode.Remove || CurrentMode == Mode.Brush || CurrentMode == Mode.Move && MovingId == 0 || CurrentMode == Mode.Copy && Held == null
                ? hit.xz : SnapPoint(hit.xz);

            m_Points.Clear();
            m_Yaws.Clear();
            if (CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0)
            {
                m_Points.Add(Hover);
                m_Yaws.Add(Yaw);
            }
            else if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                UpdateKerb(hit.xz);
                CurrentRow();
            }

            ShowCursorCard(keyboard);

            // Copy: a click copies what is within reach, a drag what is inside its rectangle (#688).
            if (CurrentMode == Mode.Copy && Held == null)
            {
                if (mouse.leftButton.wasPressedThisFrame) m_CopyFrom = Hover;
                if (!m_CopyFrom.HasValue) return;
                float2 from = m_CopyFrom.Value;
                m_CopyArea = AreaSelection.Drag(from.x, from.y, Hover.x, Hover.y, m_CopyAngle);
                m_CopyDragging = m_CopyArea.Width >= MinDrag && m_CopyArea.Depth >= MinDrag;
                if (mouse.leftButton.isPressed) return;
                Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                bool copied = world != null && world.IsCreated && Copy(world.EntityManager, m_CopyDragging ? m_CopyArea : (AreaSelection?)null, from);
                m_CopyMissed = !copied;
                m_CopyFrom = null;
                m_CopyDragging = false;
                return;
            }

            // The brush paints while the button is held: a dab where it is pressed, then one each time it has moved most of the brush's radius (#698).
            if (CurrentMode == Mode.Brush)
            {
                if (!mouse.leftButton.isPressed) return;
                if (m_LastDab.HasValue && math.distance(m_LastDab.Value, Hover) < BrushRadius * 0.75f) return;
                Unity.Entities.World brushWorld = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                if (brushWorld == null || !brushWorld.IsCreated) return;
                m_LastDab = Hover;
                bool thin = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
                Dab(brushWorld.EntityManager, Hover, thin);
                return;
            }

            if (!mouse.leftButton.wasPressedThisFrame) return;
            CatalogAsset asset = Asset;
            switch (CurrentMode)
            {
                case Mode.Single when Landmark != null:
                    RefreshLandmark();
                    if (m_LandmarkStands) break; // it stands: nothing to propose
                    // The click spends nothing: it opens the landmark's card, whose button builds it (decided 25 Dec 2026).
                    s_LandmarkCard = this;
                    if (LandmarkAsksTheState) OfferLandmarkToTheState(); // the state's: the button beside the card asks for it
                    break;
                case Mode.Single:
                    if (asset != null) CommandQueue.Enqueue(new PlaceAssetsCommand(asset.FullId, Hover, Yaw) { Decks = DeckPicks.Texts(asset) }); // #823
                    break;
                case Mode.Line:
                    Unity.Entities.World rowWorld = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                    if (rowWorld == null || !rowWorld.IsCreated) break;
                    if (!LineStart.HasValue)
                    {
                        StartLine(rowWorld.EntityManager, Hover, hit.xz);
                        m_HasPrevRow = false;
                    }
                    else if (Curve && !Pathed && math.distance(LineStart.Value, Hover) > 1f)
                    {
                        m_Bend = Hover;   // the next click ends the curve
                        m_Kerb.Clear();   // bent by hand: it no longer follows the road it started beside
                    }
                    else if (asset != null)
                    {
                        CommandQueue.Enqueue(new PlaceAssetsCommand(asset.FullId, m_Points.ToArray(), m_Yaws.ToArray()) { Decks = DeckPicks.Texts(asset) }); // #823
                        m_PrevRow = Hover - LineStart.Value;
                        m_HasPrevRow = math.lengthsq(m_PrevRow) > 1e-4f;
                        // The next row carries on from where this one ended, at the spacing; a fence or hedge from the end of the line (#703).
                        float2 end = Hover;
                        if (m_Points.Count > 0 && RunPiece(asset) == null) end = m_Points[m_Points.Count - 1];
                        else if (m_KerbPath != null)
                        {
                            PlanarPoint edge = m_KerbPath[m_KerbPath.Count - 1].D;
                            end = new float2((float)edge.X, (float)edge.Z);
                        }

                        StartLine(rowWorld.EntityManager, end, end);
                    }

                    break;
                case Mode.Remove:
                    // On a piece of a landmark placed as one, with nothing else to take there, the whole goes (#1623).
                    if (WholeUnderRemoval() is int whole) CommandQueue.Enqueue(new RemoveBlueprintCommand(whole) { AsState = ActsAsState });
                    else CommandQueue.Enqueue(new RemovePlacedAssetsCommand(Hover, RemoveRadius) { AsState = ActsAsState });
                    break;
                case Mode.Copy:
                    if (Held != null) PutCopyDown(Hover);
                    break;
                case Mode.Move:
                    if (MovingId == 0)
                    {
                        Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                        if (world != null && world.IsCreated) PickUp(world.EntityManager, Hover);
                    }
                    else
                    {
                        m_LastMove = new MovePlacedAssetCommand(MovingId, Hover, Yaw) { AsState = ActsAsState };
                        CommandQueue.Enqueue(m_LastMove);
                        Drop();
                    }

                    break;
            }
        }

        void LateUpdate()
        {
            // What is below ground in the way of the landmark picked or of what is about to be placed (#1688), wherever the pointer is.
            if (CurrentMode == Mode.Single && Landmark != null)
            {
                RefreshLandmark();
                if (!m_LandmarkStands) m_InTheWayMarks.Draw(m_LandmarkBelow?.Blocking);
            }
            else if (HasHover && (CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0 || CurrentMode == Mode.Line && LineStart.HasValue || CurrentMode == Mode.Copy && Held != null))
            {
                m_InTheWayMarks.Draw(m_InTheWay);
            }

            if (!HasHover || CurrentMode == Mode.None) return;
            bool picking = CurrentMode == Mode.Move && MovingId == 0;
            bool copying = CurrentMode == Mode.Copy && Held == null;
            if (copying && m_CopyDragging)
            {
                // The rectangle being dragged, as marks along its sides (#688).
                m_CopyArea.Corners(s_CornerX, s_CornerZ);
                m_Ring.Clear();
                for (int side = 0; side < 4; side++)
                {
                    int next = (side + 1) % 4;
                    float length = math.distance(new float2(s_CornerX[side], s_CornerZ[side]), new float2(s_CornerX[next], s_CornerZ[next]));
                    int steps = math.clamp((int)(length / 4f), 1, 100);
                    for (int k = 0; k < steps; k++)
                    {
                        float t = k / (float)steps;
                        float x = math.lerp(s_CornerX[side], s_CornerX[next], t), z = math.lerp(s_CornerZ[side], s_CornerZ[next], t);
                        m_Ring.AddRing(new float3(x, MapSession.GroundHeight(x, z), z), 0.6f, 0.2f, 0.3f);
                    }
                }

                m_Ring.ToMesh(m_RingMesh);
                Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(ViewTone.Mark)), m_RingMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
                return;
            }

            if (CurrentMode == Mode.Remove || picking || copying || CurrentMode == Mode.Brush || CurrentMode == Mode.Line && !LineStart.HasValue)
            {
                float3 centre = new float3(Hover.x, MapSession.GroundHeight(Hover.x, Hover.y), Hover.y);
                float radius = CurrentMode == Mode.Remove || copying ? RemoveRadius : CurrentMode == Mode.Brush ? BrushRadius : picking ? PlacedPicking.Reach : 0.5f;
                m_Ring.Clear();
                m_Ring.AddRing(centre, radius, math.max(0.1f, radius * 0.08f), 0.3f);
                m_Ring.ToMesh(m_RingMesh);
                Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(ViewTone.Mark)), m_RingMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
                if (CurrentMode == Mode.Remove || picking || copying || CurrentMode == Mode.Brush) return;
            }

            // The copy held: each model where it would stand (#706).
            if (CurrentMode == Mode.Copy)
            {
                // A station preset (#1381): its platforms' track lines as marks, fitted onto the track under the cursor.
                if (PresetPlacement.IsPreset(HeldBlueprint?.Blueprint))
                {
                    Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                    if (world == null || !world.IsCreated) return;
                    OpenSquare.Core.Blueprints.Blueprint preset = HeldBlueprint.Blueprint;
                    OpenSquare.Core.Transit.PresetPose pose = PresetPlacement.Pose(world.EntityManager, preset, Hover, Held.Turned, Held.Mirrored);
                    ViewTone tone = ViewTone.Mark;
                    if (PresetPlacement.TryQuote(world.EntityManager, HeldBlueprint, pose, out CostQuote quote)) // #1537
                    {
                        if (quote.Refusal != null) tone = ViewTone.Invalid;
                        // The lines its own buildings move are part of its price (#1688).
                        if (quote.Refusal == null) quote.CostCents += m_LineCents;
                        if (m_CopyNote != null) quote.Note = string.IsNullOrEmpty(quote.Note) ? m_CopyNote : quote.Note + "\n" + m_CopyNote;
                        CostPreview.Show(quote, Time.frameCount);
                    }

                    m_Ring.Clear();
                    foreach (OpenSquare.Simulation.Stations.PresetPlatformOrder p in OpenSquare.Simulation.Stations.StationPresets.Platforms(preset, pose))
                    {
                        int steps = math.clamp((int)(math.distance(p.A.xz, p.B.xz) / 10f), 1, 60);
                        float2 outward = OpenSquare.Core.Transit.PresetFit.Right(math.normalizesafe(p.B.xz - p.A.xz)) * (p.Side * 4f);
                        for (int k = 0; k <= steps; k++)
                        {
                            float2 at = math.lerp(p.A.xz, p.B.xz, k / (float)steps) + outward;
                            m_Ring.AddRing(new float3(at.x, MapSession.GroundHeight(at.x, at.y), at.y), 1.2f, 0.35f, 0.3f);
                        }
                    }

                    m_Ring.ToMesh(m_RingMesh);
                    Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(tone)), m_RingMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
                    return;
                }

                m_Ghosts.Clear();
                foreach (PlacedGroup.Item it in Held.Items)
                {
                    m_HeldAssets.TryGetValue(it.AssetId, out CatalogAsset held);
                    m_Ghosts.Add((held, Hover + new float2(it.Dx, it.Dz), it.Yaw));
                }

                QuayDecks heldDecks = DecksWithGhosts(0);
                for (int i = 0; i < m_Ghosts.Count; i++)
                {
                    (CatalogAsset held, float2 p, float yaw) = m_Ghosts[i];
                    if (held != null) AssetModels.Draw(held.Key, PlacedAssetPresenter.Standing(heldDecks, PortSession.GhostId(i), p.x, p.y, yaw, Held.Items[i].Size));
                }

                foreach (PlacedGroup.Service sv in Held.Services)
                {
                    if (!m_HeldAssets.TryGetValue(sv.Id, out CatalogAsset held)) continue;
                    float x = Hover.x + sv.Dx, z = Hover.y + sv.Dz;
                    AssetModels.Draw(held.Key, new Vector3(x, MapSession.GroundHeight(x, z), z), sv.Yaw);
                }

                // Its roads and lines as marks along the ground where they will run.
                if (Held.Roads.Count > 0 || Held.Wires.Count > 0 || Held.Facilities.Count > 0)
                {
                    m_Ring.Clear();
                    foreach (PlacedGroup.Road road in Held.Roads)
                    {
                        float[] p = PlacedGroup.RoadAt(road, Hover.x, Hover.y);
                        var curve = new OpenSquare.Core.Roads.Bezier3(new float3(p[0], 0f, p[2]), new float3(p[3], 0f, p[5]), new float3(p[6], 0f, p[8]), new float3(p[9], 0f, p[11]));
                        for (int k = 0; k <= 8; k++)
                        {
                            float3 at = curve.Position(k / 8f);
                            m_Ring.AddRing(new float3(at.x, MapSession.GroundHeight(at.x, at.z), at.z), 1.5f, 0.4f, 0.3f);
                        }
                    }

                    foreach (PlacedGroup.Wire w in Held.Wires)
                    {
                        for (int k = 0; k <= 4; k++)
                        {
                            float t = k / 4f;
                            float x = Hover.x + w.Ax + (w.Bx - w.Ax) * t, z = Hover.y + w.Az + (w.Bz - w.Az) * t;
                            m_Ring.AddRing(new float3(x, MapSession.GroundHeight(x, z), z), 0.8f, 0.25f, 0.3f);
                        }
                    }

                    foreach (PlacedGroup.Facility f in Held.Facilities)
                    {
                        float x = Hover.x + f.Dx, z = Hover.y + f.Dz;
                        m_Ring.AddRing(new float3(x, MapSession.GroundHeight(x, z) + f.Dy, z), 2f, 0.4f, 0.3f);
                    }

                    m_Ring.ToMesh(m_RingMesh);
                    Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(m_CopyWoodLocked != null ? ViewTone.Invalid : ViewTone.Mark)), m_RingMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
                }

                return;
            }

            if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                float2 start = LineStart.Value;
                LineAids.DrawGuides(m_Aim, new float3(start.x, 0f, start.y), m_HasPrevRow, new float3(m_PrevRow.x, 0f, m_PrevRow.y));
            }

            // A real landmark picked: every unit where it stands in reality, a structure at the height it is built at (#1665).
            // Nothing follows the pointer. One that stands already is there to see.
            if (CurrentMode == Mode.Single && Landmark != null)
            {
                RefreshLandmark();
                if (m_LandmarkStands) return;
                float sea = MapSession.Current.Definition.SeaLevel;
                foreach (Core.Blueprints.UnitPlace u in m_LandmarkUnits)
                {
                    float x = (float)u.X, z = (float)u.Z;
                    float baseY = StructureSpec.BaseHeight(u.Asset.Definition, MapSession.GroundHeight(x, z), sea);
                    AssetModels.Draw(u.Asset.Key, new Vector3(x, baseY, z), (float)u.Heading);
                }

                return;
            }

            // The ghost: the models themselves, where they will stand.
            CatalogAsset asset = CurrentMode == Mode.Move ? m_Moving : Asset;
            if (asset == null) return;
            // A point that would be skipped shows a red ring where the model would have stood (#841).
            (float across, float along) = PropObstacles.Foot(asset.Definition);
            float ringRadius = math.max(0.6f, math.max(across, along) + 0.3f);
            m_Ring.Clear();
            m_Ghosts.Clear();
            for (int i = 0; i < m_Points.Count; i++) m_Ghosts.Add((IsSkipped(i) ? null : asset, m_Points[i], m_Yaws[i]));
            QuayDecks decks = DecksWithGhosts(CurrentMode == Mode.Move ? MovingId : 0);   // on the quay there, or a quay itself (#2125)
            bool anySkipped = false;
            for (int i = 0; i < m_Points.Count; i++)
            {
                float2 p = m_Points[i];
                float3 at = new float3(p.x, PortSession.StandingHeight(decks, p.x, p.y), p.y);
                if (IsSkipped(i))
                {
                    m_Ring.AddRing(at, ringRadius, math.max(0.1f, ringRadius * 0.12f), 0.3f);
                    anySkipped = true;
                    continue;
                }

                AssetModels.Draw(asset.Key, PlacedAssetPresenter.Standing(decks, PortSession.GhostId(i), p.x, p.y, m_Yaws[i]));
            }

            if (anySkipped)
            {
                m_Ring.ToMesh(m_BlockedMesh);
                Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(ViewTone.Bad)), m_BlockedMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            }
        }
    }
}
