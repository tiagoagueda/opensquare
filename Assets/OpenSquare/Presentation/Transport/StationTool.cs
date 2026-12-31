using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The one station tool (#1362, #1389, plan P3): for metro, main-line, commuter, high-speed, maglev, vacuum tube and
    /// trams or light rail on their own track, at any level (track in a street's cross-section takes the street stop
    /// tool instead, C5). In <see cref="Mode.Platform"/> a press on the ground beside a track picks its segment and the
    /// side (<see cref="PlatformGeometry.SideOf"/>), and a drag from there to the end draws a platform at the kind's
    /// preferred width (<see cref="PlatformDrawing.StartWidth"/>) and the height chosen, released as one
    /// <see cref="DrawPlatformCommand"/> (one undo). A built platform's outer edge is its width handle and its ends move
    /// it along the track (<see cref="ResizePlatformCommand"/>). While drawing, each stretch of the preview is green,
    /// amber where it warns and red where it is refused (E3), and the card by the cursor gives the price, the upkeep and
    /// the reason (<see cref="CostPreview"/>). The preview runs the same check the command does
    /// (<see cref="StationQueries.Check"/>, <see cref="PlatformPlan.Check(PlatformTrack, float, float, int, float, in PlatformOptions, PlatformRules)"/>)
    /// and prices it as the command charges (<see cref="PlatformBuilds.PriceCents"/>). <see cref="Mode.Remove"/> takes a
    /// platform (or the part under the pointer, #1390) away; <see cref="Mode.Parts"/> places station parts with the
    /// <see cref="StationPartsMode"/> (#1390): a kind picked on the HUD row, the part laid out and judged under the pointer,
    /// a click sending <see cref="PlacePartCommand"/>. <see cref="Mode.Island"/> (#1397) draws an island between the track
    /// pressed beside and the next track across (<see cref="IslandBuilds.FarTrack"/>): both faces and, where the tracks
    /// are too close, the track moved apart are shown live with the price (<see cref="IslandBuilds.Check"/>, A11), released
    /// as one <see cref="DrawIslandCommand"/>, refused with the reason when the curves do not fit.
    /// Right click or Esc stops; acts only through commands.
    /// </summary>
    public sealed class StationTool : MonoBehaviour
    {
        /// <summary>What the tool does. Append only.</summary>
        public enum Mode : byte
        {
            None,
            /// <summary>Draw platforms, drag their outer edge and ends.</summary>
            Platform,
            /// <summary>Take a platform away.</summary>
            Remove,
            /// <summary>Place station parts (stairs, footbridges, canopies…, #1390): <see cref="StationPartsMode"/>.</summary>
            Parts,
            /// <summary>Draw island platforms between two tracks, moving them apart where they are too close (#1397).</summary>
            Island,
        }

        /// <summary>How far beside a track the pointer may be to draw a platform there, m.</summary>
        public const float TrackReach = 30f;

        /// <summary>Length of the ghost shown under the pointer before a press, m.</summary>
        const float GhostLength = 20f;

        const int Ok = 0, Warned = 1, Refused = 2, Held = 3, Buckets = 4;

        enum Phase : byte { Idle, Drawing, Resizing }

        public Mode CurrentMode { get; private set; }

        public bool Is(Mode mode) => CurrentMode == mode;

        /// <summary>The width a new platform (an island in <see cref="Mode.Island"/>) is drawn at, m, when the player set one (null: the kind's preferred width).</summary>
        public float? DraftWidth
        {
            get => Is(Mode.Island) ? m_DraftIsland : m_DraftPlatform;
            private set
            {
                if (Is(Mode.Island)) m_DraftIsland = value;
                else m_DraftPlatform = value;
            }
        }

        float? m_DraftPlatform, m_DraftIsland;

        /// <summary>The width the tool starts at for the kind: a side platform's, or an island's in <see cref="Mode.Island"/> (#1397).</summary>
        float StartWidth(float speedKmh) => Is(Mode.Island) ? IslandPlan.StartWidth(Kind, speedKmh) : PlatformDrawing.StartWidth(Kind, speedKmh);

        /// <summary>The island under the pointer or being drawn (<see cref="Mode.Island"/>), or null.</summary>
        public IslandPlan Island => m_Island;

        // The island (#1397): the track across and its plan.
        Entity m_Far;
        IslandPlan m_Island;

        /// <summary>The kind of the track the tool last pointed at (its heights are on offer).</summary>
        public PlatformKind Kind { get; private set; } = PlatformKind.Heavy;

        /// <summary>The platform's plan under the pointer or being drawn, or null.</summary>
        public PlatformPlan Plan => m_Plan;

        /// <summary>What it would cost, cents (0 in the scenario editor).</summary>
        public long PriceCents { get; private set; }

        readonly Dictionary<PlatformKind, int> m_Heights = new Dictionary<PlatformKind, int>();

        // The parts mode (#1390) and when its plan was last asked for.
        readonly StationPartsMode m_Parts = new StationPartsMode();
        float3 m_PartsAskedAt;
        StationPartKind m_PartsAskedKind;
        uint m_PartsAskedVersion;
        int m_PartsAskedTurn;

        /// <summary>The parts mode (#1390): the kind picked, the plan under the pointer.</summary>
        public StationPartsMode Parts => m_Parts;

        /// <summary>Picks a part to place (the HUD's parts row), putting the tool in <see cref="Mode.Parts"/>.</summary>
        public void ArmPart(StationPartKind kind)
        {
            if (!Is(Mode.Parts)) SetMode(Mode.Parts);
            m_Parts.Arm(kind);
            m_PartsAskedKind = 0;
        }

        Phase m_Phase;
        Entity m_Segment;
        PlatformTrack m_Track;
        int m_Side = 1;
        float m_Anchor, m_Along, m_Width, m_EndWidth;
        PlatformPlan m_Plan;
        string m_Asked;

        // Resizing: the platform held, its handle and its shape when pressed.
        Entity m_Platform;
        PlatformHandle m_Handle;
        Platform m_Before;
        float3 m_HeldAt;
        PlatformHandle m_HoverHandle;
        Entity m_HoverPlatform;

        Mesh m_Mesh;
        Material[] m_Materials;
        readonly PlatformSweep m_Sweep = new PlatformSweep(Buckets);
        readonly List<Vector3> m_Vertices = new(), m_Normals = new();
        readonly List<float3> m_EdgeLine = new(), m_BackLine = new();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Platform preview", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m_Materials = new[]
            {
                ViewColours.Unlit(Core.Setup.ViewTone.Valid),
                ViewColours.Unlit(Core.Setup.ViewTone.Warn),
                ViewColours.Unlit(Core.Setup.ViewTone.Invalid),
                ViewColours.Unlit(Core.Setup.ViewTone.Mark),
            };
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack); // Esc (#465)
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            ToolCoordinator.Activated -= OnToolActivated;
            CurrentMode = Mode.None;
            Cancel();
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) SetMode(Mode.None, announce: false);
        }

        /// <summary>Picks what the tool does (None puts it down).</summary>
        public void SetMode(Mode mode) => SetMode(mode, announce: true);

        void SetMode(Mode mode, bool announce)
        {
            CurrentMode = mode;
            Cancel();
            if (mode != Mode.Parts) m_Parts.Arm(0);
            if (announce && mode != Mode.None) ToolCoordinator.Activate(this);
        }

        /// <summary>Esc (the ladder, #465): a drag is dropped first, then the tool is put down.</summary>
        bool StepBack()
        {
            if (m_Phase != Phase.Idle)
            {
                Cancel();
                return true;
            }

            if (CurrentMode == Mode.Parts && m_Parts.From != null) return m_Parts.StepBack();
            if (CurrentMode == Mode.None) return false;
            SetMode(Mode.None, announce: false);
            return true;
        }

        void Cancel()
        {
            m_Phase = Phase.Idle;
            m_Plan = null;
            m_Island = null;
            m_IslandBase = null;
            m_Far = Entity.Null;
            m_Asked = null;
            m_Platform = Entity.Null;
            m_HoverPlatform = Entity.Null;
            m_RemoveRefusal = null;
            m_HoverPart = Entity.Null;
            m_HoverHandle = PlatformHandle.None;
            PriceCents = 0;
        }

        // ---- heights and width the player picks -----------------------------------------------------------------

        /// <summary>The heights on offer for the kind last pointed at (A5); empty where it is the vehicle's floor.</summary>
        public int[] Heights => PlatformDrawing.Heights(Kind);

        /// <summary>The height a platform of the kind is drawn at, mm (0: the vehicle's floor).</summary>
        public int HeightFor(PlatformKind kind) => m_Heights.TryGetValue(kind, out int mm) ? mm : PlatformDrawing.StartHeight(kind);

        public void SetHeight(int mm)
        {
            m_Heights[Kind] = mm;
            m_Asked = null;
        }

        /// <summary>Makes new platforms narrower or wider by <paramref name="metres"/> (from the kind's preferred width the first time).</summary>
        public void NudgeWidth(float metres)
        {
            float from = DraftWidth ?? StartWidth(m_Track?.SpeedKmh ?? 0f);
            DraftWidth = PlatformDrawing.SnapWidth(from + metres);
            if (m_Phase == Phase.Drawing) m_Width = DraftWidth.Value;
            m_Asked = null;
        }

        /// <summary>New platforms take the kind's preferred width again.</summary>
        public void ResetWidth()
        {
            DraftWidth = null;
            m_Asked = null;
        }

        static EntityManager? Em
        {
            get
            {
                World world = World.DefaultGameObjectInjectionWorld;
                return world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
            }
        }

        // ---- input --------------------------------------------------------------------------------------------

        void Update()
        {
            if (CurrentMode == Mode.None || !MapSession.HasMap) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (m_Phase != Phase.Idle) Cancel();
                else if (CurrentMode == Mode.Parts && m_Parts.From != null) m_Parts.StepBack();
                else SetMode(Mode.None, announce: false);
                return;
            }

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f && keyboard != null && keyboard.ctrlKey.isPressed && (CurrentMode == Mode.Platform || CurrentMode == Mode.Island)) NudgeWidth(scroll > 0f ? 0.5f : -0.5f);

            UnityEngine.Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            EntityManager? maybe = Em;
            if (camera == null || maybe == null) return;
            EntityManager em = maybe.Value;
            bool overPanel = ToolCoordinator.IsOverPanel(pointer);
            Ray ray = camera.ScreenPointToRay(pointer);
            if (overPanel || !MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                if (m_Phase == Phase.Idle) m_Plan = null;
                return;
            }

            if (CurrentMode == Mode.Parts)
            {
                PartsUpdate(em, hit, mouse, keyboard);
                return;
            }

            if (CurrentMode == Mode.Remove)
            {
                // A part under the pointer goes before the platform it stands on (#1390).
                m_HoverPart = StationPartPlacer.PartAt(em, hit, PartUnderPointer);
                if (m_HoverPart != Entity.Null)
                {
                    m_HoverPlatform = Entity.Null;
                    if (mouse.leftButton.wasPressedThisFrame) SentCommands.Send(new RemovePartCommand(hit, PartUnderPointer));
                    return;
                }

                m_HoverPlatform = StationQueries.PlatformAt(em, hit, PlatformDrawing.EndReach);
                if (m_HoverPlatform != Entity.Null && em.GetComponentData<Platform>(m_HoverPlatform).Legacy) m_HoverPlatform = Entity.Null;
                // Lines stop at it (#1392): the card says which, and a click only says it again (the command refuses too).
                m_RemoveRefusal = m_HoverPlatform != Entity.Null ? LinePlatforms.RemovalRefusal(em, m_HoverPlatform) : null;
                if (m_RemoveRefusal != null) CostPreview.Show(new CostQuote { Refusal = Translations.T(m_RemoveRefusal) }, Time.frameCount);
                if (mouse.leftButton.wasPressedThisFrame && m_HoverPlatform != Entity.Null)
                {
                    if (m_RemoveRefusal != null) SentCommands.Tell(m_RemoveRefusal);
                    else SentCommands.Send(new RemovePlatformCommand(hit, PlatformDrawing.EndReach));
                }

                return;
            }

            switch (m_Phase)
            {
                case Phase.Idle:
                    Hover(em, hit, mouse.leftButton.wasPressedThisFrame);
                    break;
                case Phase.Drawing:
                    Drawing(em, hit, mouse.leftButton.wasReleasedThisFrame);
                    break;
                case Phase.Resizing:
                    Resizing(em, hit, mouse.leftButton.wasReleasedThisFrame);
                    break;
            }

            ShowQuote();
        }

        /// <summary>How near a part's footprint the pointer must be for the bulldozer to take the part, m.</summary>
        const float PartUnderPointer = 0.5f;

        Entity m_HoverPart;

        /// <summary>
        /// The parts mode (#1390): R turns a part standing on its own, the plan is asked for again when the pointer moved
        /// a quarter metre, the kind or the turn changed or a part was placed or removed; a click sends the command, or
        /// says why it cannot go there (the first click of a way across only marks where it starts).
        /// </summary>
        void PartsUpdate(EntityManager em, float3 hit, Mouse mouse, Keyboard keyboard)
        {
            if (!m_Parts.Armed) return;
            if (keyboard != null && KeyInput.Pressed(KeyIds.Rotate, keyboard))
            {
                m_Parts.Turn(keyboard.shiftKey.isPressed ? -1 : 1);
                m_PartsAskedTurn++;
            }

            bool clicked = mouse.leftButton.wasPressedThisFrame;
            int turn = m_PartsAskedTurn;
            if (clicked || m_Parts.Preview == null || m_PartsAskedKind != m_Parts.Kind || m_PartsAskedVersion != StationPartPlacer.Version ||
                math.distancesq(hit, m_PartsAskedAt) > 0.0625f || m_LastTurn != turn)
            {
                m_PartsAskedAt = hit;
                m_PartsAskedKind = m_Parts.Kind;
                m_PartsAskedVersion = StationPartPlacer.Version;
                m_LastTurn = turn;
                m_Parts.Hover(em, hit);
            }

            WoodOnClick wood = PartWood(m_Parts.Preview);
            m_PartNeedsPermit = wood.Locked != null;
            if (clicked)
            {
                bool first = StationPartCatalog.TwoClicks(m_Parts.Kind) && m_Parts.From == null;
                PlacePartCommand place = first || wood.Locked == null ? m_Parts.Click(em, hit) : null;
                if (place != null) SentCommands.Send(place);
                else if (!first && wood.Locked != null)
                {
                    wood.Ask(this); // #1823: the state is asked first
                    SentCommands.Tell(wood.Locked);
                }
                else if (!first && m_Parts.Preview != null && !m_Parts.Preview.Allowed) SentCommands.Tell(m_Parts.Preview.Reason);
                m_PartsAskedKind = 0;
            }

            ShowPartQuote(m_Parts.Preview, wood);
        }

        /// <summary>The wood a part would fell (#1823).</summary>
        static WoodOnClick PartWood(StationPartPlan plan) =>
            plan == null || !plan.Allowed || Core.GameSession.IsScenarioEditor ? default : WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfParts(new[] { plan.Part }));

        int m_LastTurn;

        /// <summary>The part previewed takes a wood the state has to permit first (#1823): drawn as refused.</summary>
        bool m_PartNeedsPermit;

        /// <summary>The card by the cursor for a part: its name and price and upkeep, or why it cannot go there.</summary>
        void ShowPartQuote(StationPartPlan plan, in WoodOnClick wood)
        {
            if (plan == null) return;
            var quote = new CostQuote();
            StationPartKind kind = plan.Request.Kind;
            if (!plan.Allowed)
            {
                quote.Refusal = Translations.T(plan.Reason);
            }
            else if (wood.Locked != null)
            {
                quote.Refusal = Translations.T(wood.Locked);
            }
            else
            {
                bool editor = Core.GameSession.IsScenarioEditor;
                string key = StationPartKinds.CostKey(kind);
                quote.CostCents = editor ? 0 : plan.Cents + wood.FeeCents;
                quote.UpkeepPerYearCents = editor || key == null ? 0 : StationPricing.PartUpkeepCentsPerYear(key, plan.Cents);
                string warning = string.IsNullOrEmpty(plan.Reason) ? null : Translations.T(plan.Reason);
                quote.Note = warning == null ? StationPartCatalog.Name(kind) : StationPartCatalog.Name(kind) + "\n" + warning;
                if (!string.IsNullOrEmpty(wood.Note)) quote.Note += "\n" + wood.Note;
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>No drag yet: a handle of a platform under the pointer, else a ghost beside the nearest track; a press starts.</summary>
        void Hover(EntityManager em, float3 hit, bool pressed)
        {
            m_HoverHandle = HandleUnder(em, hit, out m_HoverPlatform);
            if (m_HoverHandle != PlatformHandle.None)
            {
                m_Plan = null;
                if (pressed) StartResize(em, hit);
                return;
            }

            if (!PickTrack(em, hit))
            {
                m_Plan = null;
                return;
            }

            m_Along = PlatformDrawing.Along(m_Track, hit);
            m_Width = DraftWidth ?? StartWidth(m_Track.SpeedKmh);
            m_EndWidth = 0f;
            // #1397: the track across, looked for again as the pointer moves until the press.
            // Between the two tracks of a double track laid as one segment: the island splits it (the far track is the same).
            if (Is(Mode.Island))
            {
                m_Far = IslandBuilds.BetweenItsTracks(m_Track, hit) ? m_Segment : IslandBuilds.FarTrack(em, m_Segment, m_Track, m_Along, m_Side);
            }
            float half = GhostLength * 0.5f;
            float from = math.clamp(m_Along - half, 0f, math.max(0f, m_Track.Length - GhostLength)), to = math.min(m_Track.Length, from + GhostLength);
            Check(em, from, to);
            CheckWood(em);
            if (pressed)
            {
                m_Phase = Phase.Drawing;
                m_Anchor = m_Along;
                m_Asked = null;
            }
        }

        /// <summary>The segment and side under the pointer: true when there is track (or a street's, which the check sends to the street tool).</summary>
        bool PickTrack(EntityManager em, float3 hit)
        {
            Entity segment = PlatformBuilds.FindTrack(em, hit, TrackReach);
            if (segment == Entity.Null) return false;
            if (segment != m_Segment || m_Track == null)
            {
                m_Segment = segment;
                m_Track = StationQueries.Track(em, segment);
                m_Asked = null;
            }

            if (m_Track == null) return false;
            int side = PlatformGeometry.SideOf(m_Track.Curve, hit);
            if (side != m_Side) m_Asked = null;
            m_Side = side;
            Kind = m_Track.Kind;
            return true;
        }

        void Drawing(EntityManager em, float3 hit, bool released)
        {
            if (m_Track == null || !em.Exists(m_Segment))
            {
                Cancel();
                return;
            }

            m_Along = PlatformDrawing.Along(m_Track, hit);
            float2 span = PlatformDrawing.Span(m_Anchor, m_Along, m_Track.Length);
            Check(em, span.x, span.y);
            CheckWood(em);
            if (!released) return;

            if (span.y - span.x >= PlatformDrawing.ClickLength)
            {
                if (AsksForWood())
                {
                    // Nothing is built: the state is asked first (#1823).
                }
                else if (m_Island != null)
                {
                    // #1397: one command for both faces and the track moved apart.
                    if (m_Island.Allowed && !m_Overlaps)
                    {
                        float3 at = m_Track.Curve.Position(m_Track.Arc.TAt((span.x + span.y) * 0.5f));
                        PlatformTrack far = StationQueries.Track(em, m_Far);
                        float3 farAt = far.Curve.Position(far.Arc.TAt((m_Island.FarFrom + m_Island.FarTo) * 0.5f));
                        SentCommands.Send(new DrawIslandCommand(at, farAt, span.x, span.y, (sbyte)m_Side, m_Width, (ushort)math.clamp(HeightFor(Kind), 0, ushort.MaxValue)));
                    }
                    else
                    {
                        SentCommands.Tell(m_Overlaps ? PlatformBuilds.Overlaps : m_Island.Refusal);
                    }
                }
                else if (m_Plan != null && m_Plan.Allowed && !m_Overlaps)
                {
                    float3 at = m_Track.Curve.Position(m_Track.Arc.TAt((span.x + span.y) * 0.5f));
                    SentCommands.Send(new DrawPlatformCommand(at, span.x, span.y, (sbyte)m_Side, m_Width, m_EndWidth, (ushort)math.clamp(HeightFor(Kind), 0, ushort.MaxValue)));
                }
                else if (m_Plan != null)
                {
                    SentCommands.Tell(m_Overlaps ? PlatformBuilds.Overlaps : PlatformDrawing.ReasonAt(m_Plan, m_Along));
                }
            }

            m_Phase = Phase.Idle;
            m_Asked = null;
        }

        /// <summary>Which handle of which built platform the pointer is on (the tool's own platforms only: not an old station's, not a landmark's).</summary>
        PlatformHandle HandleUnder(EntityManager em, float3 hit, out Entity platform)
        {
            platform = StationQueries.PlatformAt(em, hit, PlatformDrawing.HandleReach + 0.5f);
            if (platform == Entity.Null) return PlatformHandle.None;
            Platform p = em.GetComponentData<Platform>(platform);
            PlatformTrack track = StationQueries.Track(em, p.Segment);
            // #1397: an island's handles in island mode, a side platform's in platform mode; #1400: nor the platforms
            // a monorail station was built with (its model draws them).
            if (p.Legacy || p.Exempt || track == null || p.IsIsland != Is(Mode.Island) || MonorailStations.IsBuiltWithStation(em, platform))
            {
                platform = Entity.Null;
                return PlatformHandle.None;
            }

            float edge = track.Beam ? track.BeamEdgeOffset : PlatformGeometry.EdgeOffset(track.Section, p.Side);
            if (float.IsNaN(edge)) return PlatformHandle.None;
            return PlatformDrawing.HandleAt(PlatformDrawing.Along(track, hit), PlatformDrawing.Across(track.Curve, hit, p.Side), p.From, p.To, edge, p.Width);
        }

        void StartResize(EntityManager em, float3 hit)
        {
            m_Platform = m_HoverPlatform;
            m_Handle = m_HoverHandle;
            m_Before = em.GetComponentData<Platform>(m_Platform);
            m_Segment = m_Before.Segment;
            m_Track = StationQueries.Track(em, m_Segment);
            m_Side = m_Before.Side;
            Kind = m_Before.Kind;
            m_HeldAt = PlatformBuilds.DeckMiddle(em, m_Platform);
            m_Width = m_Before.Width;
            m_EndWidth = m_Before.EndWidth;
            m_Phase = Phase.Resizing;
            m_Asked = null;
            m_IslandBase = null;
            if (m_Before.IsIsland)
            {
                // #1397: both faces together, measured along the track as it stood before the island.
                m_IslandBase = IslandBuilds.BaseOf(em, m_Platform);
                m_Width = 2f * m_Before.Width;
                if (m_IslandBase.Refusal != null || m_IslandBase.NearTrack == null)
                {
                    SentCommands.Tell(m_IslandBase.Refusal ?? PlatformPlan.NoTrack);
                    Cancel();
                }
            }
        }

        // Resizing an island (#1397): its tracks before it, and the stretch and width as the handles leave them.
        IslandBase m_IslandBase;
        float m_IslandFrom, m_IslandTo;

        void ResizingIsland(EntityManager em, float3 hit, bool released)
        {
            if (!em.Exists(m_Platform) || !em.Exists(m_Before.Segment))
            {
                Cancel();
                return;
            }

            PlatformTrack baseTrack = m_IslandBase.NearTrack;
            float from = m_IslandBase.From, to = m_IslandBase.To;
            m_Width = 2f * m_Before.Width;
            m_Along = PlatformDrawing.Along(baseTrack, hit);
            switch (m_Handle)
            {
                case PlatformHandle.Back:
                    // The island's middle line: twice its distance from the held face's edge is the new width.
                    float edge = PlatformGeometry.EdgeOffset(m_Track.Section, m_Side);
                    m_Width = PlatformDrawing.SnapWidth(2f * PlatformDrawing.WidthTo(m_Track.Curve, hit, m_Side, float.IsNaN(edge) ? PlatformGeometry.TrackToEdge : edge));
                    break;
                case PlatformHandle.Start:
                case PlatformHandle.End:
                    // The held face's ends, on the base track (the far face of a split island runs the same way).
                    bool start = m_Handle == PlatformHandle.Start;
                    RoadSegment s = em.GetComponentData<RoadSegment>(m_Before.Segment);
                    var arc = new ArcLength(s.Curve);
                    float3 a = s.Curve.Position(arc.TAt(m_Before.From)), d = s.Curve.Position(arc.TAt(m_Before.To));
                    float fa = PlatformDrawing.Along(baseTrack, a), fd = PlatformDrawing.Along(baseTrack, d);
                    // Which end of the base stretch the handle is: the one nearer the held end.
                    bool low = math.abs((start ? fa : fd) - from) <= math.abs((start ? fa : fd) - to);
                    if (low) from = math.clamp(m_Along, 0f, to - PlatformPlan.MinLength);
                    else to = math.clamp(m_Along, from + PlatformPlan.MinLength, baseTrack.Length);
                    break;
            }

            m_IslandFrom = from;
            m_IslandTo = to;
            CheckIslandResize(em, from, to);
            CheckWood(em);
            if (!released) return;

            bool changed = math.abs(from - m_IslandBase.From) > 0.05f || math.abs(to - m_IslandBase.To) > 0.05f || math.abs(m_Width - 2f * m_Before.Width) > 0.05f;
            if (changed && AsksForWood())
            {
                // #1823
            }
            else if (changed && m_Island != null && m_Island.Allowed && !m_Overlaps)
            {
                SentCommands.Send(new ResizeIslandCommand(m_HeldAt, from, to, m_Width));
            }
            else if (changed && m_Island != null)
            {
                SentCommands.Tell(m_Overlaps ? PlatformBuilds.Overlaps : m_Island.Refusal);
            }

            Cancel();
        }

        /// <summary>The resize's check, as <see cref="ResizeIslandCommand"/> runs it, and its price (what the faces cost over what was paid, and the track laid again).</summary>
        void CheckIslandResize(EntityManager em, float from, float to)
        {
            string asked = m_Platform.Index + "|" + math.round(from * 4f) + "|" + math.round(to * 4f) + "|" + m_Width + "|resize";
            if (asked == m_Asked && m_Island != null && m_Plan != null) return;
            m_Asked = asked;
            Platform near = em.GetComponentData<Platform>(m_IslandBase.Near), far = em.GetComponentData<Platform>(m_IslandBase.Far);
            PlatformOptions options = StationQueries.OptionsOf(near);
            options.Island = true;
            options.EndWidth = 0f;
            m_Island = IslandBuilds.CheckResize(em, m_IslandBase, from, to, m_Width, options);
            (m_Offer, m_FarOffer) = PlatformSites.OfferIsland(em, near.Segment, far.Segment, m_Island, m_IslandBase.Near, m_IslandBase.Far);   // #1609
            m_Plan = m_Island.Near ?? StationQueries.Check(em, near.Segment, near.From, near.To, near.Side, near.Width, options);
            bool relays = m_IslandBase.Relays || m_IslandBase.Split || m_Island.Spreads;
            m_Overlaps = !relays && m_Island.Near != null && m_Island.Far != null &&
                         (PlatformBuilds.Overlapping(em, near.Segment, m_Island.Near.Side, m_Island.Near.From, m_Island.Near.To, m_IslandBase.Near) != Entity.Null ||
                          PlatformBuilds.Overlapping(em, far.Segment, m_Island.Far.Side, m_Island.Far.From, m_Island.Far.To, m_IslandBase.Far) != Entity.Null);
            bool editor = Core.GameSession.IsScenarioEditor;
            long price = PlatformBuilds.PriceCents(m_Island.Near, m_Offer) + PlatformBuilds.PriceCents(m_Island.Far, m_FarOffer);
            PriceCents = editor ? 0 : PlatformDrawing.ResizeCents(near.CostCents + far.CostCents, price) + m_Island.SpreadCents;
            m_UpkeepCents = 0;
        }

        void Resizing(EntityManager em, float3 hit, bool released)
        {
            if (m_IslandBase != null)
            {
                ResizingIsland(em, hit, released);
                return;
            }

            if (m_Track == null || !em.Exists(m_Platform) || !em.Exists(m_Segment))
            {
                Cancel();
                return;
            }

            float from = m_Before.From, to = m_Before.To;
            m_Width = m_Before.Width;
            m_Along = PlatformDrawing.Along(m_Track, hit);
            switch (m_Handle)
            {
                case PlatformHandle.Back:
                    float edge = m_Track.Beam ? m_Track.BeamEdgeOffset : PlatformGeometry.EdgeOffset(m_Track.Section, m_Side);   // #1400
                    m_Width = PlatformDrawing.WidthTo(m_Track.Curve, hit, m_Side, float.IsNaN(edge) ? PlatformGeometry.TrackToEdge : edge);
                    break;
                case PlatformHandle.Start:
                    from = math.clamp(m_Along, 0f, to - PlatformPlan.MinLength);
                    break;
                case PlatformHandle.End:
                    to = math.clamp(m_Along, from + PlatformPlan.MinLength, m_Track.Length);
                    break;
            }

            Check(em, from, to);
            CheckWood(em);
            if (!released) return;

            bool changed = math.abs(from - m_Before.From) > 0.05f || math.abs(to - m_Before.To) > 0.05f || math.abs(m_Width - m_Before.Width) > 0.05f;
            if (changed && AsksForWood())
            {
                // #1823
            }
            else if (changed && m_Plan != null && m_Plan.Allowed && !m_Overlaps)
            {
                SentCommands.Send(new ResizePlatformCommand(m_HeldAt, from, to, m_Width, m_EndWidth));
            }
            else if (changed && m_Plan != null)
            {
                SentCommands.Tell(m_Overlaps ? PlatformBuilds.Overlaps : PlatformDrawing.ReasonAt(m_Plan, m_Along));
            }

            Cancel();
        }

        /// <summary>The check the command runs, again only when the stretch, width, side or height changed; and its price.</summary>
        void Check(EntityManager em, float from, float to)
        {
            if (Is(Mode.Island))
            {
                CheckIsland(em, from, to);
                return;
            }

            m_Island = null;
            int height = m_Phase == Phase.Resizing ? m_Before.HeightMm : HeightFor(Kind);
            string asked = m_Segment.Index + ":" + m_Segment.Version + "|" + m_Side + "|" + math.round(from * 4f) + "|" + math.round(to * 4f) + "|" + m_Width + "|" + height + "|" + m_Phase;
            if (asked == m_Asked && m_Plan != null) return;
            m_Asked = asked;
            var options = new PlatformOptions { EndWidth = m_EndWidth, HeightMm = height };
            if (m_Phase == Phase.Resizing)
            {
                options = StationQueries.OptionsOf(m_Before);
                options.EndWidth = m_EndWidth;
                m_Plan = StationQueries.Check(em, m_Segment, from, to, m_Side, m_Width, m_Before.Kind, m_Track.SpeedKmh, options);
            }
            else
            {
                m_Plan = StationQueries.Check(em, m_Segment, from, to, m_Side, m_Width, options);
            }

            // #1398: what carries it (the viaduct's deck widened, a box or a mined cavern, a cutting cut back), judged and
            // priced as the commands do; a refusal turns the whole preview red with its reason.
            m_Offer = PlatformSites.Offer(em, m_Segment, m_Plan, m_Phase == Phase.Resizing ? m_Platform : Entity.Null);
            m_FarOffer = null;
            PlatformOffers.Judge(m_Plan, m_Offer);

            // As the commands refuse it: never over another platform on that side.
            Entity other = PlatformBuilds.Overlapping(em, m_Segment, m_Side, m_Plan.From, m_Plan.To, m_Phase == Phase.Resizing ? m_Platform : Entity.Null);
            m_Overlaps = other != Entity.Null;

            bool editor = Core.GameSession.IsScenarioEditor;
            long price = PlatformBuilds.PriceCents(m_Plan, m_Offer);
            PriceCents = editor ? 0 : m_Phase == Phase.Resizing ? PlatformDrawing.ResizeCents(m_Before.CostCents, price) : price;
            m_UpkeepCents = editor ? 0 : PlatformOffers.UpkeepCentsPerYear(m_Plan, m_Offer);
        }

        /// <summary>
        /// The island's check (#1397), as the command runs it: both faces, the gap, the track moved apart and its site;
        /// priced as the command charges (both faces and the track relaid).
        /// </summary>
        void CheckIsland(EntityManager em, float from, float to)
        {
            int height = HeightFor(Kind);
            string asked = m_Segment.Index + ":" + m_Segment.Version + "|" + m_Far.Index + ":" + m_Far.Version + "|" + m_Side + "|" +
                           math.round(from * 4f) + "|" + math.round(to * 4f) + "|" + m_Width + "|" + height + "|island";
            if (asked == m_Asked && m_Island != null && m_Plan != null) return;
            m_Asked = asked;
            var options = new PlatformOptions { HeightMm = height, Island = true };
            m_Island = IslandBuilds.Check(em, m_Segment, m_Far, from, to, m_Side, m_Width, options);
            (m_Offer, m_FarOffer) = PlatformSites.OfferIsland(em, m_Segment, m_Far, m_Island);   // #1609
            // With no track across, the near face is still shown where it would stand (red, with the reason).
            m_Plan = m_Island.Near ?? StationQueries.Check(em, m_Segment, from, to, m_Side, math.max(0.5f, m_Width * 0.5f), options);
            m_Overlaps = PlatformBuilds.Overlapping(em, m_Segment, m_Plan.Side, m_Plan.From, m_Plan.To) != Entity.Null ||
                         m_Island.Far != null && PlatformBuilds.Overlapping(em, m_Far, m_Island.Far.Side, m_Island.Far.From, m_Island.Far.To) != Entity.Null;

            bool editor = Core.GameSession.IsScenarioEditor;
            long faces = PlatformBuilds.PriceCents(m_Island.Near, m_Offer) + PlatformBuilds.PriceCents(m_Island.Far, m_FarOffer);
            PriceCents = editor ? 0 : faces + m_Island.SpreadCents;
            // #1709: with what carries each face, as a side platform's.
            m_UpkeepCents = editor ? 0 : PlatformOffers.UpkeepCentsPerYear(m_Island.Near, m_Offer) + PlatformOffers.UpkeepCentsPerYear(m_Island.Far, m_FarOffer);
        }

        bool m_Overlaps;

        // The wood the platform previewed would fell (#1823), for what was last checked and the woods as they are.
        WoodOnClick m_Wood;
        string m_WoodAsked;
        ulong m_WoodVersion;

        void CheckWood(EntityManager em)
        {
            ulong version = RoadTool.WoodsVersion();
            if (m_WoodAsked == m_Asked && m_WoodVersion == version) return;
            m_WoodAsked = m_Asked;
            m_WoodVersion = version;
            m_Wood = default;
            if (Core.GameSession.IsScenarioEditor || m_Overlaps || m_Plan == null || !(m_Island?.Allowed ?? m_Plan.Allowed)) return;
            if (m_Island == null) m_Wood = WoodOnClick.Of(Simulation.Freight.FreightQueries.WoodOf(em, m_Segment, m_Plan));
            else if (m_IslandBase == null) m_Wood = WoodOnClick.Of(Simulation.Freight.FreightQueries.WoodOf(em, m_Segment, m_Far, m_Island));
            else
            {
                Entity near = em.GetComponentData<Platform>(m_IslandBase.Near).Segment, far = em.GetComponentData<Platform>(m_IslandBase.Far).Segment;
                m_Wood = WoodOnClick.Of(Simulation.Freight.FreightQueries.WoodOf(em, near, far, m_Island));
            }
        }

        /// <summary>Whether the state has to permit the wood first: then the button by the hint asks for it, and nothing is built.</summary>
        bool AsksForWood()
        {
            if (m_Wood.Locked == null) return false;
            m_Wood.Ask(this);
            SentCommands.Tell(m_Wood.Locked);
            return true;
        }

        /// <summary>What carries the platform previewed; of an island its near face, and <see cref="m_FarOffer"/> its far one (null for a side platform).</summary>
        PlatformOffer m_Offer, m_FarOffer;

        string m_RemoveRefusal;
        long m_UpkeepCents;

        /// <summary>The card by the cursor (E3): the refusal, else the price, the upkeep and a warning under the pointer.</summary>
        void ShowQuote()
        {
            if (m_Plan == null) return;
            var quote = new CostQuote();
            string refusal = m_Overlaps ? PlatformBuilds.Overlaps : m_Island != null ? m_Island.Refusal : m_Plan.Refusal?.Judgement.Reason;
            if (string.IsNullOrEmpty(refusal)) refusal = m_Wood.Locked;
            if (!string.IsNullOrEmpty(refusal))
            {
                quote.Refusal = Translations.T(refusal);
            }
            else
            {
                quote.CostCents = PriceCents + m_Wood.FeeCents;
                quote.UpkeepPerYearCents = m_Phase == Phase.Resizing ? 0 : m_UpkeepCents;
                Judgement here = PlatformDrawing.AtCursor(m_Plan, m_Along);
                string warning = here.IsOk ? m_Plan.Worst.Reason : here.Reason;
                // TRANSLATORS: The length and width of a platform being drawn, by the cursor (#1389). {0} is a length; {1} is a width
                string size = Translations.T("{0} long, {1} wide", Core.Setup.DisplayUnits.Length(m_Plan.Length), Core.Setup.DisplayUnits.StripWidth(m_Island?.Width ?? m_Plan.Width));
                foreach (string what in PlatformOffers.WhatOf(m_Offer, m_FarOffer)) size += "\n" + Translations.T(what);   // #1398, #1709: the deck, the box, the cavern, the cutting
                if (m_Island != null && string.IsNullOrEmpty(warning)) warning = m_Island.Reason;
                // TRANSLATORS: Under the size of an island platform being drawn, when the tracks beside it must be moved apart for it (#1397).
                if (m_Island != null && m_Island.Spreads) size += "\n" + Translations.T("The tracks are moved apart for it.");
                if (!string.IsNullOrEmpty(m_Wood.Note)) size += "\n" + m_Wood.Note;
                quote.Note = string.IsNullOrEmpty(warning) ? size : size + "\n" + Translations.T(warning);
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>One line for the HUD while the tool is in hand, translated.</summary>
        public string Hint()
        {
            switch (CurrentMode)
            {
                case Mode.Platform:
                    return m_Phase == Phase.Idle
                        ? Translations.T("Press beside a track and drag along it to draw a platform. Drag a platform's outer edge to widen it, or an end to lengthen it. Ctrl and the wheel change the width.")
                        : Translations.T("Release to build it. Amber warns, red cannot be built. Right click to drop it.");
                case Mode.Island:
                    return m_Phase == Phase.Idle
                        ? Translations.T("Press between two tracks and drag along them to draw an island platform. Where they are too close they are moved apart. Drag an island's middle to widen it, or an end to lengthen it. Ctrl and the wheel change the width.")
                        : Translations.T("Release to build it. Amber warns, red cannot be built. Right click to drop it.");
                case Mode.Remove:
                    return Translations.T("Click a platform to remove it.");
                case Mode.Parts:
                    if (!m_Parts.Armed) return Translations.T("Pick a part to place: stairs, a lift, a footbridge, a canopy.");
                    return StationPartCatalog.TwoClicks(m_Parts.Kind)
                        ? m_Parts.From == null
                            ? Translations.T("Click the platform it starts from.")
                            : Translations.T("Click the platform it goes to. Right click to start again.")
                        : Translations.T("Click a platform to place it. R turns a part standing on its own.");
                default:
                    return null;
            }
        }

        // ---- the preview -----------------------------------------------------------------------------------------

        void LateUpdate()
        {
            if (CurrentMode == Mode.None) return;
            EntityManager? maybe = Em;
            if (maybe == null) return;
            EntityManager em = maybe.Value;
            if (CurrentMode == Mode.Parts)
            {
                m_Parts.Draw(m_PartNeedsPermit);
                return;
            }

            m_Sweep.Clear();
            if (CurrentMode == Mode.Remove)
            {
                if (m_HoverPlatform != Entity.Null && em.Exists(m_HoverPlatform))
                {
                    int bucket = m_RemoveRefusal != null ? Held : Refused;
                    AddBuilt(em, m_HoverPlatform, bucket);
                    Entity otherFace = IslandFaces.Other(em, m_HoverPlatform);   // #1397: an island goes whole
                    if (otherFace != Entity.Null) AddBuilt(em, otherFace, bucket);
                }
            }
            else if (m_HoverHandle != PlatformHandle.None && m_Phase == Phase.Idle && m_HoverPlatform != Entity.Null && em.Exists(m_HoverPlatform))
            {
                AddBuilt(em, m_HoverPlatform, Held);
                Entity otherFace = IslandFaces.Other(em, m_HoverPlatform);   // #1397: an island is resized whole
                if (otherFace != Entity.Null) AddBuilt(em, otherFace, Held);
            }
            else if (m_Island != null)
            {
                // #1397: both faces, and the track moved apart (marked where it fits, red where it does not).
                bool refused = m_Island.IslandRefusal != null || m_Wood.Locked != null;
                if (m_Plan != null && m_Plan.EdgePoints.Count >= 2) AddPlan(m_Plan, refused);
                if (m_Island.Far != null && m_Island.Far.EdgePoints.Count >= 2) AddPlan(m_Island.Far, refused);
                if (m_Island.NearSpread != null) AddLine(m_Island.NearSpread.Line, m_Island.NearSpread.Fits ? Held : Refused);
                if (m_Island.FarSpread != null) AddLine(m_Island.FarSpread.Line, m_Island.FarSpread.Fits ? Held : Refused);
            }
            else if (m_Plan != null && m_Plan.EdgePoints.Count >= 2)
            {
                AddPlan(m_Plan, m_Wood.Locked != null, m_Offer?.Carrier);
            }

            if (m_Sweep.Vertices.Count == 0) return;
            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (float3 v in m_Sweep.Vertices) m_Vertices.Add(v);
            foreach (float3 n in m_Sweep.Normals) m_Normals.Add(n);
            m_Mesh.Clear();
            m_Mesh.SetVertices(m_Vertices);
            m_Mesh.SetNormals(m_Normals);
            m_Mesh.subMeshCount = Buckets;
            for (int i = 0; i < Buckets; i++) m_Mesh.SetTriangles(m_Sweep.Triangles[i], i, false);
            m_Mesh.RecalculateBounds();
            for (int i = 0; i < Buckets; i++)
            {
                if (m_Sweep.Triangles[i].Count > 0) Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Mesh, i, Matrix4x4.identity);
            }
        }

        /// <summary>The plan drawn a little above its deck, each stretch in its verdict's colour (E3).</summary>
        void AddPlan(PlatformPlan plan, bool refused = false, PlatformCarrier? carrier = null)
        {
            int n = plan.EdgePoints.Count;
            bool overlap = m_Overlaps || refused;
            m_EdgeLine.Clear();
            m_BackLine.Clear();
            // The points stand at the platform's height; drawn as the built deck will be (PlatformView.Top), a little above.
            float lift = PlatformView.Top(math.max(0, plan.HeightMm), plan.Kind, m_Track?.Section) - math.max(0, plan.HeightMm) / 1000f + 0.05f;
            for (int i = 0; i < n; i++)
            {
                m_EdgeLine.Add(plan.EdgePoints[i] + new float3(0f, lift, 0f));
                m_BackLine.Add(plan.BackPoints[i] + new float3(0f, lift, 0f));
            }

            // #1538: beside a viaduct the deck widened for it is shown whole, as deep as it will be built.
            float depth = carrier == PlatformCarrier.Viaduct ? math.max(0, plan.HeightMm) / 1000f + lift + PlatformView.Below(carrier) : 0.1f;
            m_Sweep.Add(m_EdgeLine, m_BackLine, depth, i =>
            {
                if (overlap) return Refused;
                float along = math.lerp(plan.From, plan.To, (i + 0.5f) / (n - 1));
                Judgement j = PlatformDrawing.AtCursor(plan, along);
                return j.IsRefused ? Refused : j.IsWarning ? Warned : Ok;
            });
        }

        /// <summary>A track's new line (#1397) as a strip a little above it, about a track wide.</summary>
        void AddLine(IReadOnlyList<float3> line, int bucket)
        {
            int n = line?.Count ?? 0;
            if (n < 2) return;
            m_EdgeLine.Clear();
            m_BackLine.Clear();
            for (int i = 0; i < n; i++)
            {
                float3 d = line[math.min(i + 1, n - 1)] - line[math.max(i - 1, 0)];
                float3 right = math.normalizesafe(new float3(d.z, 0f, -d.x)) * 0.8f;
                float3 p = line[i] + new float3(0f, 0.3f, 0f);
                m_EdgeLine.Add(p - right);
                m_BackLine.Add(p + right);
            }

            m_Sweep.Add(m_EdgeLine, m_BackLine, 0.05f, _ => bucket);
        }

        /// <summary>A built platform outlined in one colour: the one a click removes, or the one whose handle is held.</summary>
        void AddBuilt(EntityManager em, Entity platform, int bucket)
        {
            PlatformPlan plan = StationQueries.Plan(em, platform);
            if (plan.EdgePoints.Count < 2) return;
            m_EdgeLine.Clear();
            m_BackLine.Clear();
            Platform p = em.GetComponentData<Platform>(platform);
            float top = PlatformView.Top(p, StationQueries.Track(em, p.Segment)?.Section) - p.HeightMm / 1000f + 0.06f;
            for (int i = 0; i < plan.EdgePoints.Count; i++)
            {
                m_EdgeLine.Add(plan.EdgePoints[i] + new float3(0f, top, 0f));
                m_BackLine.Add(plan.BackPoints[i] + new float3(0f, top, 0f));
            }

            m_Sweep.Add(m_EdgeLine, m_BackLine, 0.1f, _ => bucket);
        }
    }
}
