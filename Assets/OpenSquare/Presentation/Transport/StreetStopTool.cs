using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The street stop tool (#1401, C5): bus and tram stops drawn along a lane, with the street tools. In
    /// <see cref="Mode.Bus"/> or <see cref="Mode.Tram"/> a press on a street picks its road and the lane or track under the
    /// pointer (a press on the pavement, the kerb lane), and a drag along it draws the stretch where vehicles stand
    /// (<see cref="TransportEditor.PlanStreetStop"/>, <see cref="StreetStopPlan.Check"/>: the lane a bus may stop in, C7;
    /// the tram stop's form, #1262; the berths its length holds, C8). The stretch is shown green, amber where it warns and
    /// red where it is refused, and the card by the cursor gives the price, the berths and the reason (E3); released, it is
    /// one <see cref="DrawStreetStopCommand"/> (one undo). Drawn over an old street stop, the old stop is drawn again and
    /// keeps its lines (C11). The HUD row picks a shelter or a pole. Right click or Esc stops; acts only through commands.
    /// </summary>
    public sealed class StreetStopTool : MonoBehaviour
    {
        /// <summary>What the tool draws. Append only.</summary>
        public enum Mode : byte
        {
            None,
            Bus,
            Tram,
        }

        const int Ok = 0, Warned = 1, Refused = 2, Buckets = 3;

        public Mode CurrentMode { get; private set; }

        public bool Is(Mode mode) => CurrentMode == mode;

        /// <summary>Whether new stops get a shelter (a pole without).</summary>
        public bool Shelter { get; private set; } = true;

        /// <summary>Whether new kerbside stops and capes get step-free boarding: a raised kerb with its ramps, the road raised at a kerbside tram stop (#1403, C1, C9); else a plain kerb.</summary>
        public bool StepFree { get; private set; } = true;

        /// <summary>Whether buses call at new tram islands and capes too, stopping in the track lane (#1558, C2); off: trams only.</summary>
        public bool BusesToo { get; private set; }

        /// <summary>What the player chose for new stops' validators (#1557); null: the region's usual check for the mode (<see cref="Validators"/>).</summary>
        bool? m_Validators;

        /// <summary>Whether new stops get ticket validators (#1557): as chosen, else where the region's new bus or tram lines check fares at their stops.</summary>
        public bool Validators =>
            m_Validators ?? FareChecks.Default(Is(Mode.Tram) ? TransitMode.Tram : TransitMode.Bus).Mode is StationFare.Gates or StationFare.Validators;

        /// <summary>The plan under the pointer or being drawn, or null.</summary>
        public StreetStopPlan Plan => m_Plan;

        bool m_Drawing;
        Entity m_Segment;
        float3 m_Pressed;
        float m_Anchor, m_Across;
        float m_From, m_To; // the stretch the plan is for, as the command is given it
        StreetStopPlan m_Plan;
        Entity m_Redraws;
        readonly TransportEditor.StopCallers m_Callers = new TransportEditor.StopCallers(); // kept between frames, for the preview alone
        bool m_TakeParking; // the plan takes the parking lane, as offered (#1403, C9)

        Mesh m_Mesh;
        Material[] m_Materials;
        readonly PlatformSweep m_Sweep = new PlatformSweep(Buckets);
        readonly List<Vector3> m_Vertices = new(), m_Normals = new();
        readonly List<float3> m_Edge = new(), m_Back = new();

        StreetStopServes Serves => Is(Mode.Tram) ? (BusesToo ? StreetStopServes.Trams | StreetStopServes.Buses : StreetStopServes.Trams) : StreetStopServes.Buses;

        float DefaultLength => Is(Mode.Tram) ? StreetStopPlan.DefaultTramMetres : StreetStopPlan.DefaultBusMetres;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Street stop preview" };
            m_Materials = new[]
            {
                ViewColours.Unlit(Core.Setup.ViewTone.Valid),
                ViewColours.Unlit(Core.Setup.ViewTone.Warn),
                ViewColours.Unlit(Core.Setup.ViewTone.Invalid),
            };
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);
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

        /// <summary>Picks what the tool draws (None puts it down).</summary>
        public void SetMode(Mode mode) => SetMode(mode, announce: true);

        void SetMode(Mode mode, bool announce)
        {
            CurrentMode = mode;
            Cancel();
            if (announce && mode != Mode.None) ToolCoordinator.Activate(this);
        }

        public void ToggleShelter() => Shelter = !Shelter;

        public void ToggleStepFree() => StepFree = !StepFree;

        public void ToggleBusesToo() => BusesToo = !BusesToo;

        public void ToggleValidators() => m_Validators = !Validators;

        bool StepBack()
        {
            if (m_Drawing)
            {
                Cancel();
                return true;
            }

            if (CurrentMode == Mode.None) return false;
            SetMode(Mode.None, announce: false);
            return true;
        }

        void Cancel()
        {
            m_Drawing = false;
            m_Plan = null;
            m_Redraws = Entity.Null;
            m_Segment = Entity.Null;
            m_TakeParking = false;
            m_Callers.Clear();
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
                if (m_Drawing) Cancel();
                else SetMode(Mode.None, announce: false);
                return;
            }

            UnityEngine.Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            EntityManager? maybe = Em;
            if (camera == null || maybe == null) return;
            EntityManager em = maybe.Value;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (ToolCoordinator.IsOverPanel(pointer) || !MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                if (!m_Drawing) m_Plan = null;
                return;
            }

            if (!m_Drawing)
            {
                Entity segment = TransportEditor.StreetStopRoadAt(em, hit, Is(Mode.Tram), out float along, out float across);
                if (segment == Entity.Null)
                {
                    m_Plan = null;
                    return;
                }

                // Before a press: a stop of the usual length round the pointer.
                Ask(em, segment, along - DefaultLength * 0.5f, along + DefaultLength * 0.5f, across, click: true);
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    m_Drawing = true;
                    m_Segment = segment;
                    m_Pressed = hit;
                    m_Anchor = along;
                    m_Across = across;
                }

                ShowQuote();
                return;
            }

            if (!em.Exists(m_Segment) || !em.HasComponent<RoadSegment>(m_Segment))
            {
                Cancel();
                return;
            }

            Bezier3 curve = em.GetComponentData<RoadSegment>(m_Segment).Curve;
            float at = new ArcLength(curve).DistanceAt(curve.ClosestT(hit));
            // A click without a drag draws the usual length from where it was pressed.
            float from = math.min(m_Anchor, at), to = math.max(m_Anchor, at);
            bool click = to - from < 1f;
            if (click)
            {
                from = m_Anchor - DefaultLength * 0.5f;
                to = m_Anchor + DefaultLength * 0.5f;
            }

            Ask(em, m_Segment, from, to, m_Across, click);
            ShowQuote();
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (m_Plan != null && m_Plan.Allowed) SentCommands.Send(new DrawStreetStopCommand(m_Pressed, m_From, m_To, m_Across, Serves, Shelter, Core.GameSession.IsScenarioEditor, StepFree, m_TakeParking, Validators));
                else if (m_Plan != null) SentCommands.Tell(m_Plan.Reason);
                Cancel();
            }
        }

        /// <summary>Plans the stretch as the command will judge it (<see cref="TransportEditor.AskStreetStop"/>); a click's may move along the street to keep its length.</summary>
        void Ask(EntityManager em, Entity segment, float from, float to, float across, bool click)
        {
            var request = new StreetStopRequest { Serves = Serves, From = from, To = to, Across = across, Shelter = Shelter, StepFree = StepFree, Validators = Validators };
            StreetStopAsk ask = TransportEditor.AskStreetStop(em, segment, request, Core.GameSession.IsScenarioEditor, click, m_Callers);
            m_Plan = ask.Plan;
            m_Redraws = ask.Redraws;
            m_TakeParking = ask.TakeParking;
            m_From = ask.From;
            m_To = ask.To;
            m_Segment = segment;
        }

        /// <summary>The card by the cursor (E3): the refusal, else the price, the length and berths, and the warning.</summary>
        void ShowQuote()
        {
            if (m_Plan == null) return;
            var quote = new CostQuote();
            if (!m_Plan.Allowed)
            {
                quote.Refusal = Translations.T(m_Plan.Reason);
            }
            else
            {
                quote.CostCents = Core.GameSession.IsScenarioEditor ? 0 : m_Plan.CostCents;
                string note = StreetStopBuses.OneRow(m_Plan.Layout, m_Plan.Serves)
                    // TRANSLATORS: By the cursor while drawing a tram stop whose vehicles stand one behind the other (#1611). {0} is the stop's form (a boarding cape, an island); {1} its length; {2} how many of the longest trams stand at it at once: more vehicles do where they are shorter, such as buses
                    ? Translations.T("{0}, {1} long, at least {2} at once", StreetStopLayouts.Name(m_Plan.Layout), Core.Setup.DisplayUnits.Length(m_Plan.Length), m_Plan.Berths)
                    // TRANSLATORS: By the cursor while drawing a street stop (#1401). {0} is the stop's form (at the kerb, a boarding cape, an island, a median); {1} its length; {2} how many buses or trams stand at it at once
                    : Translations.T("{0}, {1} long, {2} at once", StreetStopLayouts.Name(m_Plan.Layout), Core.Setup.DisplayUnits.Length(m_Plan.Length), m_Plan.Berths);
                // TRANSLATORS: By the cursor while drawing a street stop over an old one (#1404): the old stop is drawn again and keeps its lines.
                if (m_Redraws != Entity.Null) note += "\n" + Translations.T("Draws the old stop again: its lines keep it.");
                // TRANSLATORS: By the cursor while drawing a street stop (#1403, C9): the pavement is too narrow for its ramps, so it is brought out over the parking lane.
                if (m_TakeParking) note += "\n" + Translations.T("Takes the parking lane for its ramps and a clear footway.");
                // TRANSLATORS: By the cursor while drawing a street stop (#1403): it has a raised kerb with ramps (and, for a tram at the kerb, a raised road), so people in wheelchairs can board. {0} is the kerb's height
                if (m_Plan.StepFree) note += "\n" + (NotLevel(m_Plan.Callers) ?? Translations.T("Step-free, raised to {0}", Core.Setup.DisplayUnits.Millimetres(m_Plan.HeightMm)));
                // TRANSLATORS: By the cursor while drawing a tram stop at the kerb (#1403, C1): a signal stops the traffic lanes between the kerb and the track while the tram's doors are open.
                if (m_Plan.HoldSignal) note += "\n" + Translations.T("A signal holds the traffic while doors are open.");
                if (IslandNote(m_Plan.Island, m_Plan.Callers) is string island) note += "\n" + island; // #1402
                // TRANSLATORS: By the cursor while drawing a tram island or cape (#1558): buses call there too, stopping in the tram track lane at its edge.
                if (m_Plan.BusesCall) note += "\n" + Translations.T("Buses call too, in the track lane");
                string warning = m_Plan.Worst.Reason;
                quote.Note = string.IsNullOrEmpty(warning) || m_Plan.Worst.IsOk ? note : note + "\n" + Translations.T(warning);
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>An island's new crossing (#1402) in the preview: a band over the whole street where it goes, kerb to kerb.</summary>
        void AddCrossing(Bezier3 curve, ArcLength arc, CrossSection section, float along, int bucket)
        {
            int n = section.Lanes.Count;
            if (n == 0) return;
            float left = section.LaneEdges(0).x, right = section.LaneEdges(n - 1).y;
            m_Edge.Clear();
            m_Back.Clear();
            foreach (float across in new[] { left, right })
            {
                foreach (float shift in new[] { -1.5f, 1.5f })
                {
                    float t = arc.TAt(math.clamp(along + shift, 0f, arc.Length));
                    float3 p = curve.Position(t);
                    float2 dir = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f));
                    float3 at = p + new float3(dir.y, 0f, -dir.x) * across;
                    at.y = math.max(p.y, MapSession.GroundHeight(at.x, at.z)) + 0.14f;
                    (shift < 0f ? m_Edge : m_Back).Add(at);
                }
            }

            m_Sweep.Add(m_Edge, m_Back, 0.05f, _ => bucket);
        }

        /// <summary>What the card says of a raised platform instead of "Step-free" where the vehicles of the lines that call already do not board level (no height of the region suits their floors); null where they do.</summary>
        static string NotLevel(BoardingAccess callers) => callers switch
        {
            BoardingAccess.Level => null,
            // TRANSLATORS: On the card while drawing a tram or bus stop again: the vehicles that call do not board level, but the crew put out a ramp. Short text: keep the translation short too
            BoardingAccess.Assisted => Translations.T("Step-free, assisted"),
            // TRANSLATORS: On the card while drawing a tram or bus stop again: the platform is raised, but the floors of the vehicles that call there are too high or too low for it
            _ => Translations.T("Not step-free: the vehicles that call do not match its height"),
        };

        /// <summary>What the way onto an island stop is, for the card (#1402): its crossing, and whether it is step-free.</summary>
        static string IslandNote(IslandAccess island, BoardingAccess callers)
        {
            if (island == null) return null;
            string crossing = island.Crossing switch
            {
                // TRANSLATORS: On the card while drawing an island tram or bus stop (#1402): riders cross at the signals of the junction nearby.
                IslandCrossingKind.Junction => Translations.T("Crossing at the junction's lights"),
                // TRANSLATORS: On the card while drawing an island stop (#1402): a new crossing with traffic lights (and tram signals) is built with it.
                IslandCrossingKind.Signals => Translations.T("New crossing with lights"),
                // TRANSLATORS: On the card while drawing an island stop (#1402): a new zebra crossing without lights is built with it.
                IslandCrossingKind.Zebra => Translations.T("New zebra crossing"),
                _ => null,
            };
            // TRANSLATORS: On the card while drawing an island stop (#1402): it has ramps and a crossing, so wheelchair users can use it.
            string access = island.StepFree ? NotLevel(callers) ?? Translations.T("Step-free") : null;
            if (crossing == null) return access;
            return access == null ? crossing : crossing + " · " + access;
        }

        /// <summary>One line for the HUD while the tool is in hand, translated.</summary>
        public string Hint()
        {
            if (CurrentMode == Mode.None) return null;
            if (m_Drawing) return Translations.T("Release to build it. Amber warns, red cannot be built. Right click to drop it.");
            return Is(Mode.Tram)
                ? Translations.T("Press on a street with tram track and drag along it to draw a tram stop: on the pavement at the kerb, over the lanes a cape, beside the track an island.")
                : Translations.T("Press in the kerb lane, or the lane beside a median, and drag along it to draw a bus stop.");
        }

        // ---- the preview -----------------------------------------------------------------------------------------

        void LateUpdate()
        {
            if (CurrentMode == Mode.None || m_Plan == null || m_Plan.Strip < 0) return;
            EntityManager? maybe = Em;
            if (maybe == null) return;
            EntityManager em = maybe.Value;
            if (m_Segment == Entity.Null || !em.Exists(m_Segment) || !em.HasComponent<RoadSegment>(m_Segment)) return;
            CrossSection section = SegmentCrossSection.Read(em, m_Segment);
            if (m_Plan.Strip >= section.Lanes.Count) return;

            // Where the vehicles stand: the lane or track along the stretch, in the plan's colour.
            Bezier3 curve = em.GetComponentData<RoadSegment>(m_Segment).Curve;
            var arc = new ArcLength(curve);
            float2 edges = section.LaneEdges(m_Plan.Strip);
            int bucket = !m_Plan.Allowed ? Refused : m_Plan.Worst.IsWarning ? Warned : Ok;
            int n = math.clamp((int)math.ceil(m_Plan.Length / 2f) + 1, 2, 64);
            m_Edge.Clear();
            m_Back.Clear();
            for (int i = 0; i < n; i++)
            {
                float t = arc.TAt(math.lerp(m_Plan.From, m_Plan.To, i / (float)(n - 1)));
                float3 p = curve.Position(t);
                float2 dir = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f));
                float3 right = new float3(dir.y, 0f, -dir.x);
                float y = math.max(p.y, MapSession.GroundHeight(p.x, p.z)) + 0.12f;
                float3 a = p + right * edges.x, b = p + right * edges.y;
                m_Edge.Add(new float3(a.x, y, a.z));
                m_Back.Add(new float3(b.x, y, b.z));
            }

            m_Sweep.Clear();
            m_Sweep.Add(m_Edge, m_Back, 0.05f, _ => bucket);
            if (m_Plan.Island != null && m_Plan.Island.NewCrossing) AddCrossing(curve, arc, section, m_Plan.Island.CrossingAt, bucket); // #1402
            if (m_Sweep.Vertices.Count == 0) return;
            m_Vertices.Clear();
            m_Normals.Clear();
            foreach (float3 v in m_Sweep.Vertices) m_Vertices.Add(v);
            foreach (float3 nrm in m_Sweep.Normals) m_Normals.Add(nrm);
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
    }
}
