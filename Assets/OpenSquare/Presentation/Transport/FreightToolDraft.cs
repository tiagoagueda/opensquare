using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>What the freight tool does (#1363).</summary>
    public enum FreightToolMode : byte
    {
        None,
        /// <summary>Lays parallel tracks.</summary>
        Yard,
        /// <summary>Gives tracks a role.</summary>
        Role,
        /// <summary>Draws loading places, and drags the ends and backs of those there are.</summary>
        Place,
        Storage,
        Gate,
        /// <summary>Puts down a ready-made terminal.</summary>
        Preset,
        /// <summary>Takes a place, a store or a gate away.</summary>
        Remove,
    }

    /// <summary>What a click or the end of the drag would build: allowed or why not, its price and what it is.</summary>
    public sealed class FreightToolOffer
    {
        public bool Allowed = true;

        /// <summary>Why it is refused, or warned about; English, translated when shown; empty when nothing is said.</summary>
        public string Reason = string.Empty;

        /// <summary>The part of it that is refused, translated; empty when it is the whole.</summary>
        public string About = string.Empty;

        /// <summary>All it is warned about, where that may be more than <see cref="Reason"/>; null otherwise.</summary>
        public IReadOnlyList<string> Warnings;
        public long CostCents, UpkeepCentsPerYear;

        /// <summary>What it is, translated.</summary>
        public string Note = string.Empty;

        /// <summary>What the cursor says against it, translated: why it is refused, else each warning on a line of its own; empty when nothing is said.</summary>
        public string Said()
        {
            // TRANSLATORS: By the cursor, why a ready-made railway goods terminal cannot be put down (#2128). {0} is the part that is in the way, such as "Container pad"; {1} is why, such as "A road is in the way"
            if (!Allowed && !string.IsNullOrEmpty(About) && !string.IsNullOrEmpty(Reason)) return Translations.T("{0}: {1}", About, Translations.T(Reason));
            if (!Allowed || Warnings == null || Warnings.Count == 0) return string.IsNullOrEmpty(Reason) ? string.Empty : Translations.T(Reason);
            var lines = new List<string>();
            foreach (string warning in Warnings) lines.Add(Translations.T(warning));
            return string.Join("\n", lines);
        }

        /// <summary>The stands the state has to permit to be felled first (#1823), when that is what refuses it; else null.</summary>
        public float2[] NeedPermit;
    }

    /// <summary>A strip of the preview: two lines of points, and a colour (<see cref="FreightToolDraft"/>'s buckets) for each piece between them.</summary>
    public sealed class FreightToolShape
    {
        public readonly List<float3> Edge = new List<float3>(), Back = new List<float3>();
        public readonly List<int> Colours = new List<int>();
    }

    /// <summary>
    /// What the player has in hand with the freight tool (#1363): its settings, the drag so far, and what it would build with
    /// its price, asked of the checks the commands ask (<see cref="FreightQueries"/>). <see cref="Command"/> is what was
    /// judged, so what is sent is what was shown. Without mouse or screen, so tests can draw with it.
    /// </summary>
    public sealed partial class FreightToolDraft
    {
        /// <summary>The preview's colours: it can be built, it is warned about, it cannot be, it is held; then one for each role.</summary>
        public const int Ok = 0, Warned = 1, Refused = 2, Held = 3, Roles = 4, Buckets = Roles + (int)FreightTrackRole.Depot + 1;

        /// <summary>How far from a track the pointer may be to give it a role, and to draw a place beside it, metres.</summary>
        public const float RoleReach = 8f, TrackReach = 30f;

        /// <summary>Degrees of a turn.</summary>
        public const float TurnStep = 15f;

        enum Phase : byte { Idle, Dragging, Bending, Resizing }

        Phase m_Phase;

        public FreightToolMode Mode { get; private set; }

        /// <summary>What is under the pointer or being drawn; null when nothing is.</summary>
        public FreightToolOffer Offer { get; private set; }

        /// <summary>What builds it, or null.</summary>
        public ISimCommand Command { get; private set; }

        public readonly List<FreightToolShape> Shapes = new List<FreightToolShape>();

        /// <summary>Whether something is being drawn or dragged.</summary>
        public bool Busy => m_Phase != Phase.Idle;

        /// <summary>Whether the far end is set and the bend is being chosen.</summary>
        public bool Bending => m_Phase == Phase.Bending;

        /// <summary>The number of the terminal last pointed at, whose connection the options change; 0 for none.</summary>
        public int Terminal { get; private set; }

        public void SetMode(FreightToolMode mode)
        {
            Mode = mode;
            m_Ghost = default;
            if (mode == FreightToolMode.None) Terminal = 0;   // the next time, or in the next city, another is meant
            Drop();
        }

        /// <summary>Forgets the drag.</summary>
        public void Drop()
        {
            m_Phase = Phase.Idle;
            m_Painted.Clear();
            Clear();
        }

        void Clear()
        {
            Offer = null;
            Command = null;
            Shapes.Clear();
            Zones.Clear();
            Looks++;
            FirmBuilding = 0;
        }

        // ---------------------------------------------------------------- settings

        FreightTrackRole[] m_YardRoles = YardPlanner.DefaultRoles(4);
        bool m_RolesChosen;
        float m_Spacing;

        /// <summary>The role of each track the yard tool lays, from the first outwards.</summary>
        public IReadOnlyList<FreightTrackRole> YardRoles => m_YardRoles;

        public int Tracks => m_YardRoles.Length;

        /// <summary>More or fewer tracks: with the usual roles, or those chosen and loading tracks after them.</summary>
        public void SetTracks(int count)
        {
            count = math.clamp(count, 1, YardPlanner.MaxTracks);
            FreightTrackRole[] roles = YardPlanner.DefaultRoles(count);
            for (int i = 0; m_RolesChosen && i < count; i++) roles[i] = i < m_YardRoles.Length ? m_YardRoles[i] : FreightTrackRole.Loading;
            m_YardRoles = roles;
        }

        // A yard's track may be all but a firm's siding; ordinary track comes last.
        static readonly FreightTrackRole[] s_YardRoles =
        {
            FreightTrackRole.Arrival, FreightTrackRole.Departure, FreightTrackRole.Loading, FreightTrackRole.Holding, FreightTrackRole.Loop,
            FreightTrackRole.Bowl, FreightTrackRole.Hump, FreightTrackRole.Depot, FreightTrackRole.None,
        };

        /// <summary>The next role for one of the yard's tracks.</summary>
        public void NextRole(int track)
        {
            if (track < 0 || track >= m_YardRoles.Length) return;
            m_YardRoles[track] = s_YardRoles[(Array.IndexOf(s_YardRoles, m_YardRoles[track]) + 1) % s_YardRoles.Length];
            m_RolesChosen = true;
        }

        public void ResetRoles()
        {
            m_RolesChosen = false;
            SetTracks(Tracks);
        }

        /// <summary>Metres between the yard's tracks.</summary>
        public float Spacing => m_Spacing > 0f ? m_Spacing : FreightTrackRules.Current.Spacing.Preferred;

        public void NudgeSpacing(float metres) => m_Spacing = math.clamp(math.round((Spacing + metres) * 2f) / 2f, FreightTrackRules.Current.Spacing.Hard, 12f);

        /// <summary>The side of the first track the others lie on: 1 right, -1 left; beside other track, 1 is away from it.</summary>
        public sbyte YardSide { get; private set; } = 1;

        /// <summary>Whether a third click bends the yard's tracks.</summary>
        public bool Curved { get; set; }

        /// <summary>The role the role tool gives.</summary>
        public FreightTrackRole Role { get; set; } = FreightTrackRole.Loading;

        LoadingPlaceKind m_Kind = LoadingPlaceKind.ContainerPad;
        readonly Dictionary<LoadingPlaceKind, float> m_Widths = new Dictionary<LoadingPlaceKind, float>();
        PlaceFlags m_Flags = PlaceFlags.Reefer;
        TankProduct m_Tank = TankProduct.Oil;

        public LoadingPlaceKind Kind
        {
            get => m_Kind;
            set
            {
                m_Kind = value;
                Drop();
            }
        }

        static PlaceRule RuleOf(LoadingPlaceKind kind) => FreightPlaceRules.Current.Of(kind);

        /// <summary>The width new places of the kind in hand are drawn at: what the kind should have, until changed.</summary>
        public float Width => m_Widths.TryGetValue(m_Kind, out float w) ? w : FreightDrawing.StartWidth(RuleOf(m_Kind));

        public void NudgeWidth(float metres) => m_Widths[m_Kind] = FreightDrawing.SnapWidth(Width + metres, RuleOf(m_Kind));

        public void ResetWidth() => m_Widths.Remove(m_Kind);

        /// <summary>What the kinds in hand may be marked with.</summary>
        public PlaceFlags FlagsOnOffer => Mode == FreightToolMode.Storage ? FreightPlaceRules.Current.FlagsOf(m_Store) : FreightPlaceRules.Current.FlagsOf(m_Kind);

        public bool Has(PlaceFlags flag) => (m_Flags & flag) != 0;

        public void Toggle(PlaceFlags flag) => m_Flags ^= flag;

        /// <summary>What a rack or a tank is for.</summary>
        public TankProduct Tank
        {
            get => m_Tank;
            set => m_Tank = value;
        }

        TankProduct ProductOf(bool tank, bool gas) => gas ? TankProduct.Gas : tank ? m_Tank : TankProduct.None;

        FreightStorageKind m_Store = FreightStorageKind.ContainerStack;
        readonly Dictionary<FreightStorageKind, int> m_Steps = new Dictionary<FreightStorageKind, int>();

        public FreightStorageKind Store
        {
            get => m_Store;
            set
            {
                m_Store = value;
                Drop();
            }
        }

        /// <summary>The sizes a silo or tank comes in; empty for a store drawn to its size.</summary>
        public IReadOnlyList<int> Steps => FreightStorageKinds.IsStepped(m_Store) && FreightPlaceRules.Current.Of(m_Store)?.Steps is int[] steps ? steps : Array.Empty<int>();

        /// <summary>The size in hand; 0 for a store drawn to its size.</summary>
        public int Step
        {
            get
            {
                IReadOnlyList<int> steps = Steps;
                if (steps.Count == 0) return 0;
                int chosen = m_Steps.TryGetValue(m_Store, out int s) ? s : steps[0];
                foreach (int step in steps)
                {
                    if (step == chosen) return step;
                }

                return steps[0];
            }
            set => m_Steps[m_Store] = value;
        }

        void NextStep(int by)
        {
            IReadOnlyList<int> steps = Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] != Step) continue;
                Step = steps[math.clamp(i + by, 0, steps.Count - 1)];
                return;
            }
        }

        int m_Lanes = 2;

        public int Lanes
        {
            get => m_Lanes;
            set => m_Lanes = math.clamp(value, 1, FreightPartChecks.MaxLanes);
        }

        string m_Preset = string.Empty;

        /// <summary>The facility type whose ready-made terminal is in hand.</summary>
        public string Preset
        {
            get => m_Preset;
            set
            {
                m_Preset = value ?? string.Empty;
                m_Ghost = default;
                Drop();
            }
        }

        /// <summary>Degrees the player turned a store, a gate or a ready-made terminal.</summary>
        public float Turn { get; private set; }

        /// <summary>The turn key: a yard's tracks go to the other side, anything else turns.</summary>
        public void Rotate(int way)
        {
            if (Mode == FreightToolMode.Yard) YardSide = (sbyte)-YardSide;
            else Turn = (Turn + way * TurnStep) % 360f;
        }

        /// <summary>The wheel with Ctrl: one more or less of what the tool draws.</summary>
        public void Nudge(int by)
        {
            switch (Mode)
            {
                case FreightToolMode.Yard:
                    SetTracks(Tracks + by);
                    break;
                case FreightToolMode.Place:
                    if (m_Phase != Phase.Resizing) NudgeWidth(by * FreightDrawing.WidthStep);
                    break;
                case FreightToolMode.Storage:
                    NextStep(by);
                    break;
                case FreightToolMode.Gate:
                    Lanes += by;
                    break;
            }
        }

        // ---------------------------------------------------------------- the pointer

        static bool Editor => Core.GameSession.IsScenarioEditor;

        static TerraformContext Context => Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;

        /// <summary>The pointer is over a place on the ground: works out what would be built there.</summary>
        public void Look(EntityManager em, float3 hit)
        {
            Clear();
            switch (Mode)
            {
                case FreightToolMode.Yard:
                    Yard(em, hit);
                    break;
                case FreightToolMode.Role:
                    Paint(em, hit);
                    break;
                case FreightToolMode.Place:
                    if (m_Phase == Phase.Resizing) Resizing(em, hit);
                    else if (LoadingPlaceKinds.Host(m_Kind) == LoadingHost.Ground) Dock(em, hit);
                    else Beside(em, hit);
                    break;
                case FreightToolMode.Storage:
                    Storing(em, hit);
                    break;
                case FreightToolMode.Gate:
                    Gate(em, hit);
                    break;
                case FreightToolMode.Preset:
                    ReadyMade(em, hit);
                    break;
                case FreightToolMode.Remove:
                    Removing(em, hit);
                    break;
            }

            if (Mode >= FreightToolMode.Place) Point(em, hit.xz);
        }

        // Remembers the terminal pointed at until another is, or it is gone.
        void Point(EntityManager em, float2 at)
        {
            Entity near = FreightEditor.TerminalNear(em, at, FreightPartChecks.JoinReach);
            if (near != Entity.Null) Terminal = em.GetComponentData<FreightTerminal>(near).Number;
            else if (Terminal != 0 && FreightQueries.TerminalByNumber(em, Terminal) == Entity.Null) Terminal = 0;
        }

        /// <summary>The button goes down: a drag starts, or what needs none is built. Null when there is nothing to send; <paramref name="refused"/> says why, or is null.</summary>
        public ISimCommand Press(EntityManager em, float3 hit, out string refused)
        {
            refused = null;
            Look(em, hit);
            switch (Mode)
            {
                case FreightToolMode.Yard when m_Phase == Phase.Idle:
                    RailSnap start = FreightQueries.SnapRail(em, hit, Spacing);
                    m_Start = start.Any ? start.At : hit.xz;
                    m_Snap = start;
                    m_Phase = Phase.Dragging;
                    Look(em, hit);
                    return null;
                case FreightToolMode.Role:
                    m_Phase = Phase.Dragging;
                    return null;
                case FreightToolMode.Place:
                    if (m_Hover != PlatformHandle.None) StartResize(em);
                    else if (Offer != null) StartPlace(hit);
                    return null;
                case FreightToolMode.Storage:
                    if (Offer == null) return null;
                    m_Pressed = hit.xz;
                    m_Start = FreightDrawing.SnapCorner(hit.xz, m_Forward, m_Near);
                    m_Phase = Phase.Dragging;
                    return null;
                case FreightToolMode.Yard:
                case FreightToolMode.Gate:
                case FreightToolMode.Preset:
                case FreightToolMode.Remove:
                    return Build(out refused);
                default:
                    return null;
            }
        }

        /// <summary>The button comes up: what was drawn is built.</summary>
        public ISimCommand Release(EntityManager em, float3 hit, out string refused)
        {
            refused = null;
            if (m_Phase == Phase.Idle || m_Phase == Phase.Bending) return null;
            Look(em, hit);
            if (Mode == FreightToolMode.Yard && Curved && Offer != null)
            {
                m_Phase = Phase.Bending;
                return null;
            }

            return Build(out refused);
        }

        ISimCommand Build(out string refused)
        {
            ISimCommand command = Offer != null && Offer.Allowed ? Command : null;
            refused = Offer != null && !Offer.Allowed ? Offer.Reason : null;
            m_Phase = Phase.Idle;
            m_Painted.Clear();
            return command;
        }

        // ---------------------------------------------------------------- tracks

        float2 m_Start, m_End;
        RailSnap m_Snap;

        void Yard(EntityManager em, float3 hit)
        {
            if (m_Phase == Phase.Idle)
            {
                RailSnap at = FreightQueries.SnapRail(em, hit, Spacing);
                float2 p = at.Any ? at.At : hit.xz;
                Square(new Rect2(p, new float2(0f, 1f), new float2(1.5f, 1.5f)), at.Any ? Held : Ok);
                return;
            }

            float2 leaving = m_Snap.Any ? Towards(m_Snap, hit.xz - m_Start) : float2.zero, control;
            if (m_Phase == Phase.Bending)
            {
                control = hit.xz;
            }
            else
            {
                RailSnap end = math.distance(hit.xz, m_Start) > YardPlanner.MinLength ? FreightQueries.SnapRail(em, hit, Spacing) : default;
                m_End = end.Any ? end.At : FreightDrawing.FarEnd(m_Start, hit.xz, leaving);
                control = FreightDrawing.Control(m_Start, m_End, leaving, end.Any ? Towards(end, m_Start - m_End) : float2.zero);
            }

            if (math.distance(m_Start, m_End) < PlatformDrawing.ClickLength) return;
            var lay = new LayYardCommand(new float3(m_Start.x, 0f, m_Start.y), new float3(control.x, 0f, control.y), new float3(m_End.x, 0f, m_End.y), Spacing,
                Array.ConvertAll(m_YardRoles, r => (byte)r), SideNow(m_End - m_Start));
            YardOffer yard = FreightQueries.CheckYard(em, lay.Request, Context);
            Command = lay;
            // TRANSLATORS: What the freight yard tool would lay, by the cursor (#1363). {0} is the number of tracks; {1} is their length
            string note = Translations.N(Tracks, "{0} track, {1} long", "{0} tracks, {1} long", DisplayUnits.Length(lay.Request.First.Length()));
            Offer = new FreightToolOffer { Allowed = yard.Allowed, Reason = yard.Reason, CostCents = yard.CostCents, UpkeepCentsPerYear = Editor ? 0 : yard.Plan.UpkeepCentsPerYear, Note = note };
            AddWood(yard.Wood, permit: true);
            if (yard.Plan.Tracks.Count == 0) Line(lay.Request.First, 1.3f, 0.2f, Refused);
            else Lines(yard);
            ShowPermit();
        }

        // Of the two ways a track beside the pointer runs, the one meant; a free end has one.
        static float2 Towards(in RailSnap snap, float2 to) => !snap.FreeEnd && math.dot(snap.Way, to) < 0f ? -snap.Way : snap.Way;

        sbyte SideNow(float2 along)
        {
            if (math.lengthsq(m_Snap.Away) < 0.5f) return YardSide;
            bool right = math.dot(new float2(along.y, -along.x), m_Snap.Away) >= 0f;
            return (sbyte)(right ? YardSide : -YardSide);
        }

        // The tracks in the colour of what is said of them, their role's along the middle.
        /// <param name="refusedTrack">The only one that is red when the tracks are refused; -1: those that are refused by themselves, else all.</param>
        void Lines(YardOffer yard, int refusedTrack = -1)
        {
            bool known = false;
            foreach (YardTrackPlan t in yard.Plan.Tracks) known |= t.Worst.IsRefused;
            for (int i = 0; i < yard.Plan.Tracks.Count; i++)
            {
                YardTrackPlan t = yard.Plan.Tracks[i];
                bool refused = !yard.Allowed && (refusedTrack >= 0 ? i == refusedTrack : !known || t.Worst.IsRefused);
                Line(t.Curve, 1.3f, 0.2f, refused ? Refused : t.Worst.IsWarning ? Warned : Ok);
                if (t.Role != FreightTrackRole.None) Line(t.Curve, 0.5f, 0.35f, Roles + (int)t.Role);
            }
        }

        readonly List<Entity> m_Painted = new List<Entity>();

        // On which of them no train would wait, and what that was asked for: finding it is work for the pathfinder.
        Dictionary<Entity, WaitBar> m_Barred = new Dictionary<Entity, WaitBar>();
        (int tracks, Entity last, FreightTrackRole role, int version, object railway) m_BarredFor;

        WaitBar BarOn(EntityManager em, Entity track)
        {
            var now = (m_Painted.Count, m_Painted[m_Painted.Count - 1], Role, FreightQueries.Version, (object)Simulation.Traffic.TrafficSystem.Of(em.World)?.Network);
            if (!m_BarredFor.Equals(now))
            {
                m_BarredFor = now;
                m_Barred = Simulation.Transport.TransportSystem.BarsWith(em, m_Painted, Role);
            }

            return m_Barred.TryGetValue(track, out WaitBar bar) ? bar : WaitBar.Unknown;
        }

        void Paint(EntityManager em, float3 hit)
        {
            if (m_Phase == Phase.Idle) m_Painted.Clear();
            m_Painted.RemoveAll(e => !em.Exists(e) || !em.HasComponent<RoadSegment>(e));
            Entity under = PlatformBuilds.FindTrack(em, hit, RoleReach);
            if (under != Entity.Null && em.HasComponent<RoadSegment>(under) && !m_Painted.Contains(under) && m_Painted.Count < SetTrackRoleCommand.MaxTracks) m_Painted.Add(under);
            if (m_Painted.Count == 0) return;

            var points = new float3[m_Painted.Count];
            var changed = new List<Entity>();
            string refusal = null, warning = null;
            for (int i = 0; i < points.Length; i++)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(m_Painted[i]).Curve;
                points[i] = curve.Position(0.5f);
                int colour = Held;
                if (FreightQueries.RoleOf(em, m_Painted[i]) != Role)
                {
                    changed.Add(m_Painted[i]);
                    Judgement judged = FreightQueries.CheckRole(em, m_Painted[i], Role);
                    if (judged.IsRefused) refusal ??= judged.Reason;
                    else if (judged.IsWarning) warning ??= judged.Reason;
                    colour = judged.IsRefused ? Refused : judged.IsWarning ? Warned : Ok;
                }

                // Also of a track that is one already: pointing at it says why it stands empty.
                if (colour != Refused && TerminalStands.Reason(BarOn(em, m_Painted[i])) is string empty)
                {
                    warning ??= empty;
                    colour = Warned;
                }

                Track(curve, 1.3f, 0.3f, colour);
            }

            // Tracks that all have the role already: nothing to send, and nothing to refuse.
            if (changed.Count > 0) Command = new SetTrackRoleCommand(points, Role);
            Offer = new FreightToolOffer
            {
                Allowed = refusal == null, Reason = refusal ?? warning ?? string.Empty, Note = Translations.T(FreightTrackRoles.Name(Role)),
                CostCents = Editor || refusal != null || changed.Count == 0 ? 0 : FreightQueries.RoleCents(em, changed, Role),
            };
        }

        // ---------------------------------------------------------------- loading places

        Entity m_Segment;
        PlatformTrack m_Track;
        int m_Side = 1;
        float m_Anchor;
        float2 m_Pressed;
        bool m_HasFront;
        RoadFront m_Front;
        readonly List<float> m_Marks = new List<float>();
        readonly List<Rect2> m_Near = new List<Rect2>();

        PlatformHandle m_Hover, m_Handle;
        Entity m_Place;
        LoadingPlace m_Before;

        void StartPlace(float3 hit)
        {
            m_Pressed = hit.xz;
            m_Anchor = m_Track != null ? PlatformDrawing.Along(m_Track, hit) : m_HasFront ? math.dot(hit.xz - m_Front.Origin, m_Front.Right) : 0f;
            m_Phase = Phase.Dragging;
        }

        bool Dragged(float2 p) => m_Phase == Phase.Dragging && math.distance(p, m_Pressed) >= PlatformDrawing.ClickLength;

        // A handle of a place there is, before anything new.
        bool Handle(EntityManager em, float3 hit)
        {
            m_Hover = PlatformHandle.None;
            if (m_Phase != Phase.Idle) return false;
            Entity e = FreightQueries.At<LoadingPlace>(em, hit, PlatformDrawing.HandleReach);
            if (e == Entity.Null) return false;
            LoadingPlace p = FreightQueries.Now(em, em.GetComponentData<LoadingPlace>(e));
            if (p.Host == LoadingHost.Ground)
            {
                m_Hover = FreightDrawing.HandleAt(FreightQueries.GroundOf(p.Centre, p.Size, p.Yaw), hit.xz);
            }
            else if (StationQueries.Track(em, p.Segment) is PlatformTrack track)
            {
                m_Hover = FreightDrawing.HandleAt(PlatformDrawing.Along(track, hit), PlatformDrawing.Across(track.Curve, hit, p.Side < 0 ? -1 : 1), p.From, p.To, p.Side, EdgeOf(track, p.Side), p.Width);
            }

            // A parcel place is as wide as its platform.
            if (m_Hover == PlatformHandle.Back && p.Host == LoadingHost.Platform) m_Hover = PlatformHandle.None;
            if (m_Hover == PlatformHandle.None) return false;
            m_Place = e;
            Built(em, e, Held);
            return true;
        }

        static float EdgeOf(PlatformTrack track, int side)
        {
            float edge = side == 0 ? 0f : PlatformGeometry.EdgeOffset(track.Section, side);
            return float.IsNaN(edge) ? PlatformGeometry.TrackToEdge : edge;
        }

        void Beside(EntityManager em, float3 hit)
        {
            if (Handle(em, hit)) return;
            if (m_Phase == Phase.Idle && !OnPlatform(em, hit))
            {
                m_Segment = PlatformBuilds.FindTrack(em, hit, TrackReach);
                m_Track = m_Segment == Entity.Null ? null : StationQueries.Track(em, m_Segment);
                if (m_Track == null) return;
                m_Side = LoadingPlaceKinds.BothSides(m_Kind) ? 0 : PlatformGeometry.SideOf(m_Track.Curve, hit);
                FreightQueries.MarksOn(em, m_Segment, m_Side, Entity.Null, m_Marks);
            }
            else if (m_Track == null || !em.Exists(m_Segment))
            {
                Drop();
                return;
            }

            PlaceRule rule = RuleOf(m_Kind);
            float along = PlatformDrawing.Along(m_Track, hit);
            float2 room = RoomOn(em);
            float2 span = Dragged(hit.xz) ? FreightDrawing.Stretch(m_Anchor, along, rule, room, m_Marks)
                : FreightDrawing.Ghost(m_Phase == Phase.Dragging ? m_Anchor : along, rule, room, m_Marks);
            // A lorry ramp stands only at the end of a track, so it goes there (#1363).
            if (m_Kind == LoadingPlaceKind.RollingRoadRamp && RollingRoadLines.AtEnd(m_Track, along, rule, out float rampFrom, out float rampTo)) span = new float2(rampFrom, rampTo);
            if (!(span.y > span.x)) return;
            var draw = new DrawLoadingPlaceCommand(m_Track.Curve.Position(m_Track.Arc.TAt((span.x + span.y) / 2f)), span.x, span.y, (sbyte)m_Side, Width, m_Kind,
                m_Flags & FreightPlaceRules.Current.FlagsOf(m_Kind), ProductOf(m_Kind == LoadingPlaceKind.TankRack, m_Kind == LoadingPlaceKind.GasRack));
            LoadingPlacePlan plan = draw.Host == LoadingHost.Platform ? FreightQueries.CheckPlatform(em, m_Segment, draw.Request) : FreightQueries.Check(em, m_Segment, draw.Request);
            Command = draw;
            Offer = OfferOf(plan);
            AddWood(FreightQueries.WoodOf(em, m_Segment, plan));
            if (plan.Allowed && draw.Host == LoadingHost.Track && FreightQueries.BringsConnection(em, m_Segment, draw.Request) is var connection && connection != YardConnection.None)
            {
                Offer.Note += "\n+ " + Translations.T(FreightToolText.Name(connection));   // Its price is in this place's.
            }

            Strip(m_Track, m_Side, plan);
            Zone(plan);
            Lot(em, plan);
            Joins(em, plan.Joined);
        }

        void Dock(EntityManager em, float3 hit)
        {
            m_Track = null;
            if (Handle(em, hit)) return;
            if (m_Phase == Phase.Idle)
            {
                FreightQueries.GroundNear(em, hit.xz, 60f, Entity.Null, m_Near);
                m_HasFront = FreightQueries.FrontAt(em, hit.xz, out m_Front);
            }
            else if (m_HasFront && !em.Exists(m_Front.Road))
            {
                Drop();
                return;
            }

            PlaceRule rule = RuleOf(m_Kind);
            float width = Width;
            Rect2 ground;
            if (m_HasFront)
            {
                var room = new float2(-10_000f, 10_000f);
                float x = math.dot(hit.xz - m_Front.Origin, m_Front.Right);
                EdgesAlong(m_Near, m_Front.Origin, m_Front.Right, m_Marks);
                float2 span = Dragged(hit.xz) ? FreightDrawing.Stretch(m_Anchor, x, rule, room, m_Marks)
                    : FreightDrawing.Ghost(m_Phase == Phase.Dragging ? m_Anchor : x, rule, room, m_Marks);
                float behind = FreightQueries.BehindRoad(em, m_Front, span.x, span.y);
                ground = new Rect2(m_Front.Origin + m_Front.Right * ((span.x + span.y) / 2f) - m_Front.Forward * (behind + width / 2f), m_Front.Forward, new float2(span.y - span.x, width) / 2f);
            }
            else
            {
                ground = new Rect2(hit.xz, FreightQueries.WayAt(em, hit.xz, m_Near), new float2(FreightDrawing.GhostLength(rule), width) / 2f);
            }

            var draw = new DrawLoadingPlaceCommand(ground.Centre, ground.HalfSize * 2f, FreightDrawing.YawOf(ground.Forward), m_Kind, m_Flags & FreightPlaceRules.Current.FlagsOf(m_Kind));
            LoadingPlacePlan plan = FreightQueries.CheckGround(em, draw.Request);
            Command = draw;
            Offer = OfferOf(plan);
            AddWood(FreightQueries.WoodOf(em, Entity.Null, plan));
            Square(ground, ColourOf(plan));
            Zone(plan);
            Joins(em, plan.Joined);
        }

        // Where the parts that lie the same way begin and end along a line.
        static void EdgesAlong(List<Rect2> near, float2 origin, float2 axis, List<float> into)
        {
            into.Clear();
            foreach (Rect2 r in near)
            {
                float ahead = math.abs(math.dot(r.Forward, axis)), beside = math.abs(math.dot(r.Right, axis));
                if (ahead < 0.999f && beside < 0.999f) continue;
                float middle = math.dot(r.Centre - origin, axis), half = ahead > beside ? r.HalfSize.y : r.HalfSize.x;
                into.Add(middle - half);
                into.Add(middle + half);
            }
        }

        static FreightToolOffer OfferOf(LoadingPlacePlan plan)
        {
            LoadingPlaceRequest r = plan.Request;
            bool ground = r.Host == LoadingHost.Ground;
            float length = ground ? r.Ground.HalfSize.x * 2f : r.To - r.From, width = ground ? r.Ground.HalfSize.y * 2f : r.Width;
            string note = Translations.T(LoadingPlaceKinds.Name(r.Kind)) + "\n" + FreightToolText.Size(length, width);
            if (RuleOf(r.Kind)?.MetresPerPosition > 0f && plan.Positions > 0)
            {
                // TRANSLATORS: By the cursor, how many wagons or lorries can be worked at once at a place where goods are loaded (#1363). {0} is the number
                note += "\n" + Translations.N(plan.Positions, "{0} at a time", "{0} at a time", DisplayUnits.Count(plan.Positions));
            }

            return new FreightToolOffer { Allowed = plan.Allowed, Reason = plan.Reason, Warnings = plan.Warnings, CostCents = Editor ? 0 : plan.CostCents, UpkeepCentsPerYear = Editor ? 0 : plan.UpkeepCentsPerYear, Note = note };
        }

        static int ColourOf(LoadingPlacePlan plan) => !plan.Allowed ? Refused : plan.Warns ? Warned : Ok;

        void StartResize(EntityManager em)
        {
            m_Handle = m_Hover;
            m_Before = FreightQueries.Now(em, em.GetComponentData<LoadingPlace>(m_Place));
            m_Platform = m_Before.Platform;
            m_Segment = m_Before.Segment;
            m_Track = m_Before.Host == LoadingHost.Ground ? null : StationQueries.Track(em, m_Segment);
            m_Side = m_Before.Side;
            if (m_Platform != Entity.Null)
            {
                FreightQueries.ParcelMarks(em, m_Platform, m_Place, m_Marks);
            }
            else if (m_Track != null)
            {
                FreightQueries.MarksOn(em, m_Segment, m_Side, m_Place, m_Marks);
            }
            else
            {
                Rect2 ground = FreightQueries.GroundOf(m_Before.Centre, m_Before.Size, m_Before.Yaw);
                FreightQueries.GroundNear(em, m_Before.Centre, 60f + m_Before.Size.x, m_Place, m_Near);
                EdgesAlong(m_Near, ground.Centre + ground.Forward * ground.HalfSize.y - ground.Right * ground.HalfSize.x, ground.Right, m_Marks);
            }

            m_Phase = Phase.Resizing;
            Clear();
        }

        void Resizing(EntityManager em, float3 hit)
        {
            if (!em.Exists(m_Place) || !em.HasComponent<LoadingPlace>(m_Place) || (m_Track != null && !em.Exists(m_Segment)))
            {
                Drop();
                return;
            }

            PlaceRule rule = RuleOf(m_Before.Kind);
            bool onGround = m_Track == null;
            float from = onGround ? 0f : m_Before.From, to = onGround ? m_Before.Size.x : m_Before.To, width = onGround ? m_Before.Size.y : m_Before.Width;
            float was = width, wasFrom = from, wasTo = to;
            float2 local = onGround ? FreightDrawing.FromFrontLeft(FreightQueries.GroundOf(m_Before.Centre, m_Before.Size, m_Before.Yaw), hit.xz)
                : new float2(PlatformDrawing.Along(m_Track, hit), PlatformDrawing.Across(m_Track.Curve, hit, m_Side < 0 ? -1 : 1));
            if (m_Handle == PlatformHandle.Back)
            {
                width = FreightDrawing.SnapWidth(onGround ? local.y : m_Side == 0 ? 2f * math.abs(local.y) : local.y - EdgeOf(m_Track, m_Side), rule);
            }
            else
            {
                float2 span = FreightDrawing.Resize(from, to, m_Handle, local.x, rule, onGround ? new float2(-10_000f, 10_000f) : RoomOn(em), m_Marks);
                from = span.x;
                to = span.y;
            }

            LoadingPlacePlan plan = FreightQueries.CheckResize(em, m_Place, from, to, width);
            bool changed = math.abs(from - wasFrom) > 0.05f || math.abs(to - wasTo) > 0.05f || math.abs(width - was) > 0.05f;
            Offer = OfferOf(plan);
            AddWood(FreightQueries.WoodOf(em, em.GetComponentData<LoadingPlace>(m_Place).Segment, plan));
            Offer.UpkeepCentsPerYear = 0;
            if (changed) Command = new ResizeLoadingPlaceCommand(FreightQueries.Middle(em, m_Place), from, to, width);
            else Offer.Allowed = true;   // Nothing to build, and nothing to refuse.
            if (onGround) Square(plan.Request.Ground, ColourOf(plan));
            else Strip(m_Track, m_Side, plan);
            Zone(plan);
            Lot(em, plan);
        }

        // ---------------------------------------------------------------- stores, gates, ready-made terminals

        float2 m_Forward = new float2(0f, 1f);

        void Storing(EntityManager em, float3 hit)
        {
            float2 p = hit.xz;
            bool stepped = FreightStorageKinds.IsStepped(m_Store);
            if (m_Phase == Phase.Idle)
            {
                FreightQueries.GroundNear(em, p, 60f, Entity.Null, m_Near);
                m_Forward = FreightDrawing.Turned(FreightQueries.WayAt(em, p, m_Near), Turn);
            }

            Rect2 ground;
            if (!stepped && Dragged(p))
            {
                ground = FreightDrawing.Between(m_Start, FreightDrawing.SnapCorner(p, m_Forward, m_Near, m_Start), m_Forward);
                ground.HalfSize = math.max(ground.HalfSize, new float2(0.5f, 0.5f));
            }
            else
            {
                float side = stepped ? FreightPartChecks.StepSide(m_Store, Step) : FreightDrawing.StoreSide;
                ground = FreightDrawing.SnapRect(new Rect2(p, m_Forward, new float2(side, side) / 2f), m_Near);
            }

            var place = new PlaceFreightStorageCommand(ground.Centre, ground.HalfSize * 2f, FreightDrawing.YawOf(m_Forward), m_Store, Step,
                ProductOf(m_Store == FreightStorageKind.Tank, m_Store == FreightStorageKind.GasTank), m_Flags & FreightPlaceRules.Current.FlagsOf(m_Store));
            var request = new StorageRequest
            {
                Kind = place.Kind, Flags = place.Flags, Product = place.Product, Step = place.Step, Ground = FreightQueries.GroundOf(place.Centre, place.Size, place.Yaw),
            };
            FreightPartPlan plan = FreightQueries.CheckStorage(em, request);
            Zones.Add(FreightQueries.SiteOf(em, request));
            Command = place;
            Offer = OfferOf(plan, Translations.T(FreightStorageKinds.Name(m_Store)) + "\n" + FreightToolText.Size(plan.Ground.HalfSize.x * 2f, plan.Ground.HalfSize.y * 2f));
            AddWood(FreightQueries.WoodOf(plan));
            long holds = FreightQueries.HoldsKg(em, m_Store, plan.Ground, place.Step, place.Product);
            // TRANSLATORS: By the cursor, how much a store at a railway goods terminal holds (#1363). {0} is a weight, such as "1,200 t"
            if (holds > 0) Offer.Note += "\n" + Translations.T("Holds {0}", DisplayUnits.Mass(holds / 1000.0, "#,0"));
            int bays = m_Store == FreightStorageKind.LorryPark ? FreightPlaceRules.Current.LorryBays(plan.Ground.Area) : 0;
            // TRANSLATORS: By the cursor, for a waiting area for lorries at a railway terminal (#1363). {0} is how many lorries can wait there.
            if (bays > 0) Offer.Note += "\n" + Translations.N(bays, "Room for {0} lorry to wait", "Room for {0} lorries to wait");
            Joins(em, plan.Joined);
            Square(plan.Ground, ColourOf(plan.Verdict));
        }

        static FreightToolOffer OfferOf(FreightPartPlan plan, string note) => new FreightToolOffer
        {
            Allowed = plan.Allowed, Reason = plan.Reason, CostCents = Editor ? 0 : plan.CostCents, UpkeepCentsPerYear = Editor ? 0 : plan.UpkeepCentsPerYear, Note = note,
        };

        /// <summary>Adds the wood it stands on to the offer (#1823): its fee to the price, a line that says so, and with <paramref name="permit"/> the state's permit it needs.</summary>
        void AddWood(Core.Forestry.ForestStands.Felling wood, bool permit = false)
        {
            if (Editor || wood == null || !wood.Any) return;
            Offer.CostCents += Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            Offer.Note += "\n" + Simulation.Zoning.WoodlandWorks.Note(wood);
            if (!permit || !Offer.Allowed || !(FellingPermit.Refusal(Core.Politics.GovernanceSession.LocalPlayer, wood) is string why)) return;
            Offer.Allowed = false;
            Offer.Reason = why;
            Offer.NeedPermit = FellingPermit.Stands(wood); // the click offers to ask for it
        }

        /// <summary>What the state has to permit first is drawn as refused, whole; a track keeps its role's colour along the middle.</summary>
        void ShowPermit()
        {
            if (Offer.NeedPermit == null) return;
            foreach (FreightToolShape shape in Shapes)
            {
                for (int i = 0; i < shape.Colours.Count; i++)
                {
                    if (shape.Colours[i] == Ok || shape.Colours[i] == Warned) shape.Colours[i] = Refused;
                }
            }
        }

        static int ColourOf(LimitVerdict verdict) => verdict == LimitVerdict.Refuse ? Refused : verdict == LimitVerdict.Warn ? Warned : Ok;

        void Gate(EntityManager em, float3 hit)
        {
            float2 centre = hit.xz, forward;
            float half = m_Lanes * FreightPartChecks.LaneWidth / 2f;
            if (FreightQueries.FrontAt(em, hit.xz, out RoadFront front))
            {
                centre = front.Origin - front.Forward * (FreightQueries.BehindRoad(em, front, -half, half) + FreightPartChecks.GateDepth / 2f);
                forward = front.Forward;
            }
            else
            {
                FreightQueries.GroundNear(em, hit.xz, 60f, Entity.Null, m_Near);
                forward = FreightQueries.WayAt(em, hit.xz, m_Near);
            }

            var place = new PlaceTerminalPartCommand(centre, FreightDrawing.YawOf(FreightDrawing.Turned(forward, Turn)), TerminalPartKind.Gate, m_Lanes);
            FreightPartPlan plan = FreightQueries.CheckGate(em, place.Centre, place.Yaw, place.Lanes);
            Command = place;
            // TRANSLATORS: What the gate tool would build at a railway goods terminal, by the cursor (#1363). {0} is the number of lorry lanes
            Offer = OfferOf(plan, Translations.N(m_Lanes, "Lorry gate, {0} lane", "Lorry gate, {0} lanes", DisplayUnits.Count(m_Lanes)));
            AddWood(FreightQueries.WoodOf(plan));
            Joins(em, plan.Joined);
            Square(plan.Ground, ColourOf(plan.Verdict));
        }

        // Where the ready-made terminal was last shown unturned, for which pointer, and whether it has left there with the pointer since it was turned.
        (bool any, float2 at, float yaw, float2 pointer, bool left) m_Ghost;

        // As far as a hand that only presses a key may move the pointer, metres.
        const float Still = 0.5f;

        // Until it is turned it lies where it can be built; then it is turned from how it lay there (#2128), not from what the pointer comes
        // to next: it stays there until the pointer moves, and lies at the pointer from then on.
        (float2 at, float yaw) PresetAt(EntityManager em, float2 pointer)
        {
            bool turned = math.abs(Turn) > 0.01f;
            if (!turned || !m_Ghost.any)
            {
                (float2 at, float yaw) = FreightQueries.PresetAt(em, m_Preset, pointer);
                m_Ghost = (true, at, yaw, pointer, turned);
            }

            if (!turned) return (m_Ghost.at, m_Ghost.yaw);
            m_Ghost.left |= math.distance(pointer, m_Ghost.pointer) > Still;
            return (m_Ghost.left ? pointer : m_Ghost.at, FreightQueries.TurnedYaw(m_Ghost.yaw, Turn));
        }

        void ReadyMade(EntityManager em, float3 hit)
        {
            TransportFacilityType type = TransportCatalog.Type(m_Preset);
            if (type == null || TerminalLayouts.Preset(type).Count == 0) return;
            (float2 at, float yaw) = PresetAt(em, hit.xz);
            var place = new PlaceTerminalPresetCommand(m_Preset, at, yaw);
            PresetOffer preset = FreightQueries.CheckPreset(em, m_Preset, at, yaw, Context);
            Command = place;
            Offer = new FreightToolOffer
            {
                Allowed = preset.Allowed, Reason = preset.Reason, About = preset.About.Length == 0 ? string.Empty : Translations.T(preset.About), CostCents = preset.CostCents, Note = Translations.T(type.Name),
            };
            if (preset.Unmarked.Count > 0) Offer.Note += "\n" + FreightToolText.Unmarked(preset.Unmarked);
            AddWood(preset.Wood, permit: true);
            if (preset.Tracks != null) Lines(preset.Tracks, preset.Tracks.Looked);
            foreach (PresetOffer.Part part in preset.Parts) Square(part.Ground, ColourOf(part.Verdict));
            Zone(preset);
            ShowPermit();
        }

        void Removing(EntityManager em, float3 hit)
        {
            foreach (float reach in s_RemoveReach)
            {
                Entity e = FreightQueries.At<TerminalPart>(em, hit, reach);
                if (e != Entity.Null)
                {
                    // TRANSLATORS: What the freight remover would take away, by the cursor (#1363): the gate for lorries of a railway goods terminal
                    Take(em, e, new RemoveTerminalPartCommand(FreightQueries.Middle(em, e)), Translations.T("Lorry gate"));
                    return;
                }

                e = FreightQueries.At<FreightStorage>(em, hit, reach);
                if (e != Entity.Null)
                {
                    Take(em, e, new RemoveFreightStorageCommand(FreightQueries.Middle(em, e)), Translations.T(FreightStorageKinds.Name(em.GetComponentData<FreightStorage>(e).Kind)));
                    return;
                }

                e = FreightQueries.At<LoadingPlace>(em, hit, reach);
                if (e != Entity.Null)
                {
                    Take(em, e, new RemoveLoadingPlaceCommand(FreightQueries.Middle(em, e)), Translations.T(LoadingPlaceKinds.Name(em.GetComponentData<LoadingPlace>(e).Kind)));
                    return;
                }
            }
        }

        // What the pointer is in, else what it is nearly at.
        static readonly float[] s_RemoveReach = { 0f, PlatformDrawing.HandleReach };

        void Take(EntityManager em, Entity e, ISimCommand command, string note)
        {
            Command = command;
            Offer = new FreightToolOffer { Note = note };
            Built(em, e, Refused);
        }

        // ---------------------------------------------------------------- shapes

        static float3 OnGround(float2 p, float rise) => new float3(p.x, MapSession.GroundHeight(p.x, p.y) + rise, p.y);

        static float3 Above(float3 p, float rise) => new float3(p.x, math.max(p.y, MapSession.GroundHeight(p.x, p.z)) + rise, p.z);

        void Square(Rect2 r, int colour)
        {
            var shape = new FreightToolShape();
            int pieces = math.clamp((int)math.ceil(r.HalfSize.x / 5f), 1, 100);
            for (int i = 0; i <= pieces; i++)
            {
                float x = math.lerp(-r.HalfSize.x, r.HalfSize.x, i / (float)pieces);
                shape.Edge.Add(OnGround(r.Point(new float2(x, r.HalfSize.y)), 0.2f));
                shape.Back.Add(OnGround(r.Point(new float2(x, -r.HalfSize.y)), 0.2f));
                if (i > 0) shape.Colours.Add(colour);
            }

            Shapes.Add(shape);
        }

        // A track not built yet lies on no height: the ground's.
        void Line(in Bezier3 curve, float half, float rise, int colour) => Ribbon(curve, half, colour, p => OnGround(p.xz, rise));

        void Track(in Bezier3 curve, float half, float rise, int colour) => Ribbon(curve, half, colour, p => p + new float3(0f, rise, 0f));

        void Ribbon(in Bezier3 curve, float half, int colour, Func<float3, float3> lift)
        {
            var shape = new FreightToolShape();
            int pieces = math.clamp((int)math.ceil(curve.Length() / 5f), 1, 200);
            for (int i = 0; i <= pieces; i++)
            {
                float t = i / (float)pieces;
                float3 p = curve.Position(t), right = curve.Right(t) * half;
                shape.Edge.Add(lift(p - right));
                shape.Back.Add(lift(p + right));
                if (i > 0) shape.Colours.Add(colour);
            }

            Shapes.Add(shape);
        }

        // A place beside its track, each stretch in the colour of what is said of it.
        void Strip(PlatformTrack track, int side, LoadingPlacePlan plan)
        {
            var shape = new FreightToolShape();
            float width = plan.Request.Width, edge = side == 0 ? -width / 2f : side * EdgeOf(track, side), back = side == 0 ? width / 2f : edge + side * width;
            void Add(float along)
            {
                float t = track.Arc.TAt(math.clamp(along, 0f, track.Length));
                shape.Edge.Add(Above(PlatformGeometry.Beside(track.Curve, t, edge), 0.2f));
                shape.Back.Add(Above(PlatformGeometry.Beside(track.Curve, t, back), 0.2f));
            }

            foreach ((float from, float to, Judgement judgement) in plan.Stretches)
            {
                int pieces = math.max(1, (int)math.ceil((to - from) / LoadingPlaceChecks.StretchLength));
                for (int i = 0; i < pieces; i++)
                {
                    if (shape.Edge.Count == 0) Add(from);
                    Add(math.lerp(from, to, (i + 1) / (float)pieces));
                    shape.Colours.Add(ColourOf(judgement.Verdict));
                }
            }

            if (shape.Colours.Count > 0) Shapes.Add(shape);
        }

        // Something built, in one colour.
        void Built(EntityManager em, Entity e, int colour)
        {
            var ground = new List<Rect2>();
            FreightQueries.Footprint(em, e, ground);
            foreach (Rect2 r in ground) Square(r, colour);
        }
    }

    /// <summary>Words the freight tool and its buttons share (#1363).</summary>
    public static partial class FreightToolText
    {
        /// <summary>The name of the points to the line, English, translated when shown.</summary>
        public static string Name(YardConnection connection) => connection switch
        {
            YardConnection.GroundFrame => HandName,
            YardConnection.Signalled => SignalName,
            _ => string.Empty,
        };

        // TRANSLATORS: how the points between a railway goods terminal and the running line are worked: by the train's crew, with a lever beside the track. Cheap, but the train blocks the line meanwhile.
        static readonly string HandName = Translations.Mark("Points worked by hand");
        // TRANSLATORS: how the points between a railway goods terminal and the running line are worked: by the signaller, with signals. Dearer, and trains leave the line quickly.
        static readonly string SignalName = Translations.Mark("Points with signals");

        /// <summary>A length and a width as one line.</summary>
        // TRANSLATORS: The size of a place or store at a railway goods terminal, by the cursor (#1363). {0} is a length; {1} is a width
        public static string Size(float length, float width) => Translations.T("{0} by {1}", DisplayUnits.StripWidth(math.round(length * 10f) / 10f), DisplayUnits.StripWidth(math.round(width * 10f) / 10f));
    }
}
