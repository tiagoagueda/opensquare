using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// What one <see cref="PathTool"/> builds (issue #569): how many points it
    /// takes, how it checks and prices them before the click, and the command
    /// that builds them. The same command the console sends.
    /// </summary>
    public sealed class PathToolSpec
    {
        /// <summary>The HUD tool's id.</summary>
        public string Id;

        /// <summary>Points needed before it can build; with <see cref="MaxPoints"/> reached it builds at once, else Enter builds.</summary>
        public int MinPoints = 2;
        public int MaxPoints = 64;

        /// <summary>Shift-click adds a bend instead of a stop (a monorail's beam through a curve).</summary>
        public bool Bends;

        /// <summary>With <see cref="Bends"/>: the stop that makes this many builds at once, as <see cref="MaxPoints"/> does (a funicular's top station, #1144); 0 for none.</summary>
        public int MaxStops;

        /// <summary>
        /// What each point keeps of the choices beside the tool when it is clicked, so that a line can be shallow here and deep
        /// there (#1763): how deep the way to it runs, and how deep the station at it lies. Read back in
        /// <see cref="PathTool.Values"/>. Null for a tool whose choices are of the whole path.
        /// </summary>
        public Func<float2> Value;

        /// <summary>Half the preview ribbon's width, metres.</summary>
        public float HalfWidth = 1.5f;

        /// <summary>What to do, in English (translated when shown): "Click the stations in order...".</summary>
        public string Instructions;

        /// <summary>Values <see cref="Instructions"/> holds, read when shown so they follow the units chosen (#776); null for none.</summary>
        public Func<object[]> InstructionValues;

        /// <summary>
        /// Checks the points as they would be built (stops marks which are
        /// stops, not bends): null when they can be, else why not
        /// (translatable). <paramref name="quote"/> says what it would be and
        /// cost, translated, when it can.
        /// </summary>
        public Func<EntityManager, IReadOnlyList<float3>, IReadOnlyList<bool>, (string reason, string quote)> Check;

        /// <summary>What the last <see cref="Check"/> found below ground in the way of the line's tunnels, marked on the map while the preview stands (#2006); null for a tool without tunnels.</summary>
        public Func<IReadOnlyList<InTheWay>> Blocking;

        /// <summary>The command that builds the points.</summary>
        public Func<IReadOnlyList<float3>, IReadOnlyList<bool>, ISimCommand> Make;

        /// <summary>What the applied command says (translated), or null while it has not applied.</summary>
        public Func<ISimCommand, string> Result;

        /// <summary>
        /// Big transport the state's national transport programme pays (issue #887): for the finished points,
        /// the request to ask of the state instead of building (given the city's offered share), or null to
        /// build them. A path it returns one for is left drawn, and the button by the hint asks for it.
        /// </summary>
        public Func<EntityManager, IReadOnlyList<float3>, IReadOnlyList<bool>, Func<int, ISimCommand>> Ask;

        /// <summary>
        /// A tool that acts on what is already built (take down, repair, a gate):
        /// for the point under the cursor, what a click would do (translated)
        /// and the command, or (null, null) when nothing is there. Set, the
        /// tool picks instead of drawing: no points, a click sends the command.
        /// </summary>
        public Func<EntityManager, float3, (string what, ISimCommand command)> Pick;

        /// <summary>
        /// For a picking tool that needs more from the player before it sends anything (a name to type):
        /// a click calls this with the picked command instead of sending it.
        /// </summary>
        public Action<ISimCommand> PickedHere;

        /// <summary>
        /// What else to draw on the map while the tool is open, as segments (in the
        /// marks' colour): a helicopter line's corridor for the points so far and the
        /// cursor, a service area's edge. Asked again when the points or cursor move,
        /// and once a second. Null for nothing.
        /// </summary>
        public Func<EntityManager, IReadOnlyList<float3>, IReadOnlyList<(float2 a, float2 b)>> Overlay;

        /// <summary>Exact shapes (painted ground, #702): checked and priced again as the cursor moves at all, not after a couple of metres.</summary>
        public bool Precise;

        /// <summary>A shape that closes (#701): a click on its first corner builds it, as Enter does.</summary>
        public bool Closes;

        /// <summary>The least radius of the marks on the points and the cursor, metres.</summary>
        public float PointRadius = 2f;

        /// <summary>What the turn key does: called with the degrees to turn (Shift for a finer turn); null for nothing.</summary>
        public Action<float> Turn;

        /// <summary>Half the overlay's lines' width, metres.</summary>
        public float OverlayHalfWidth = 3f;

        /// <summary>A brush: the radius of the ring drawn round the cursor, metres; null for none.</summary>
        public Func<float> HoverRing;

        /// <summary>A brush's size, or a building's grade: called with -1 for <c>[</c> (smaller) and +1 for <c>]</c> (larger).</summary>
        public Action<int> ResizeRing;
    }

    /// <summary>
    /// A click tool for what is built along points (issue #569): monorails,
    /// street lifts, airports' runways, oil pipelines, walls, levees, quays,
    /// canals and irrigation canals. Click the points; a tool of two points
    /// builds on the second click, others when Enter is pressed. Right click
    /// or Esc takes the last point back. The preview is checked and priced as
    /// it moves (<see cref="PathToolSpec.Check"/>), and every change goes
    /// through the spec's command, read back with <see cref="SentCommands"/>.
    /// One component serves every spec; the HUD picks which.
    /// </summary>
    public sealed class PathTool : MonoBehaviour
    {
        /// <summary>About the most pieces of ribbon a spec's overlay is drawn in.</summary>
        const int OverlayPieces = 4_000;

        public PathToolSpec Spec { get; private set; }
        public string LastMessage { get; private set; }

        readonly List<float3> m_Points = new List<float3>();
        readonly List<bool> m_Stops = new List<bool>();
        readonly List<float2> m_Values = new List<float2>();

        /// <summary>For each point being checked or built, what it kept when it was clicked (<see cref="PathToolSpec.Value"/>); the one under the cursor has what is chosen now.</summary>
        public IReadOnlyList<float2> Values { get; private set; } = Array.Empty<float2>();

        /// <summary>A choice beside the tool changed: the path is checked and priced again though nothing moved.</summary>
        public void Recheck() => m_Checked.Clear();

        float2 ValueNow => Spec.Value != null ? Spec.Value() : default;
        bool m_HasHover;
        float3 m_Hover;
        Vector2 m_RightPress;
        ISimCommand m_Pending;
        PathToolSpec m_PendingSpec;

        // The preview's check, worked out again only when the points or the cursor move.
        readonly List<float3> m_Checked = new List<float3>();
        IReadOnlyList<InTheWay> m_Blocking;
        readonly Underground.InTheWayMarks m_InTheWayMarks = new Underground.InTheWayMarks();
        string m_Reason;
        string m_Quote;
        string m_Picked;

        // The drawing aids (#598): this frame's aim from the last point.
        Aim m_Aim;

        // What the spec draws besides the points (a corridor, an area's edge), and when it was last asked.
        IReadOnlyList<(float2 a, float2 b)> m_Overlay;
        float m_OverlayAt = float.NegativeInfinity;
        bool m_OverlayStale = true;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(3);
        Material m_Ok, m_No, m_Mark;

        public bool IsActive => Spec != null;

        public bool Is(string id) => Spec != null && Spec.Id == id;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Path tool preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
            m_Mark = ViewColours.Unlit(ViewTone.Mark);
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            m_InTheWayMarks.Destroy();
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnOtherTool;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            ToolCoordinator.Activated -= OnOtherTool;
            EscLadder.Leave(this);
        }

        void OnOtherTool(object tool)
        {
            if (tool != (object)this)
            {
                Leave();
            }
        }

        public void Select(PathToolSpec spec)
        {
            if (spec == null)
            {
                return;
            }

            Spec = spec;
            Clear();
            LastMessage = null;
            ToolCoordinator.Activate(this);
        }

        public void Leave()
        {
            Spec = null;
            Clear();
        }

        void Clear()
        {
            m_Points.Clear();
            m_Stops.Clear();
            m_Values.Clear();
            Values = m_Values;
            m_Checked.Clear();
            m_Reason = m_Quote = m_Picked = null;
            m_Blocking = null;
            m_Overlay = null;
            m_OverlayStale = true;
        }

        void RefreshOverlay(EntityManager em, IReadOnlyList<float3> points)
        {
            if (Spec?.Overlay == null)
            {
                m_Overlay = null;
                return;
            }

            if (!m_OverlayStale && Time.unscaledTime - m_OverlayAt < 1f)
            {
                return;
            }

            m_OverlayStale = false;
            m_OverlayAt = Time.unscaledTime;
            m_Overlay = Spec.Overlay(em, points);
        }

        /// <summary>Esc (the ladder, #465) and a right click: the last point goes, then the tool.</summary>
        bool StepBack()
        {
            if (Spec == null) return false;
            if (m_Points.Count > 0)
            {
                m_Points.RemoveAt(m_Points.Count - 1);
                m_Stops.RemoveAt(m_Stops.Count - 1);
                m_Values.RemoveAt(m_Values.Count - 1);
                m_Checked.Clear();
            }
            else
            {
                Leave();
            }

            return true;
        }

        void Update()
        {
            CollectResult();
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null || Spec == null)
            {
                m_HasHover = false;
                return;
            }

            if (mouse.rightButton.wasPressedThisFrame) m_RightPress = mouse.position.ReadValue();
            bool rightClick = mouse.rightButton.wasReleasedThisFrame && (mouse.position.ReadValue() - m_RightPress).sqrMagnitude < 25f;
            if (rightClick)
            {
                StepBack();
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            bool enter = KeyInput.Pressed(KeyIds.Confirm, keyboard);
            if (enter && m_Points.Count >= Spec.MinPoints)
            {
                Values = m_Values;
                (string reason, _) = Spec.Check(em, m_Points, m_Stops);
                if (reason == null) Build();
                else LastMessage = Translations.T(reason);
                return;
            }

            m_HasHover = false;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer) || !TryGround(pointer, out float3 ground))
            {
                return;
            }

            m_HasHover = true;
            m_Hover = ground;
            if (Spec.ResizeRing != null)
            {
                bool less = KeyInput.Pressed(KeyIds.StepLess, keyboard), more = KeyInput.Pressed(KeyIds.StepMore, keyboard);
                if (less) Spec.ResizeRing(-1);
                if (more) Spec.ResizeRing(1);
                if (less || more)
                {
                    m_Checked.Clear(); // priced again at its new size
                    m_OverlayStale = true;
                }
            }

            if (Spec.Turn != null && KeyInput.Pressed(KeyIds.Rotate, keyboard))
            {
                Spec.Turn(keyboard.shiftKey.isPressed ? 1f : 15f);
                m_OverlayStale = true;
            }

            if (Spec.Pick != null)
            {
                if (Spec.Precise) m_OverlayStale = true;
                (string what, ISimCommand pick) = Spec.Pick(em, ground);
                m_Picked = what;
                m_Reason = pick == null ? string.Empty : null;
                if (mouse.leftButton.wasPressedThisFrame && pick != null && Spec.PickedHere != null)
                {
                    Spec.PickedHere(pick);
                }
                else if (mouse.leftButton.wasPressedThisFrame && pick != null)
                {
                    SentCommands.Send(pick);
                    m_Pending = pick;
                    m_PendingSpec = Spec;
                    LastMessage = what;
                }

                RefreshOverlay(em, m_Points);
                ShowPrice();
                return;
            }

            bool bend = Spec.Bends && (keyboard.shiftKey.isPressed);

            // Shift snaps the angle and length from the last point, Alt keeps straight on (#598); a tool whose Shift adds a bend keeps Alt only.
            m_Aim = default;
            if (m_Points.Count > 0)
            {
                float3 last = m_Points[m_Points.Count - 1];
                bool hasReference = m_Points.Count > 1;
                float3 reference = hasReference ? last - m_Points[m_Points.Count - 2] : default;
                m_Aim = LineAids.Apply(last, ref ground, hasReference, reference, keyboard, shiftIsTaken: Spec.Bends);
                m_Hover = ground;
                LineAids.Show(m_Aim, last, ground);
            }

            // A click on the first corner closes the shape (#701).
            if (Spec.Closes && mouse.leftButton.wasPressedThisFrame && m_Points.Count >= Spec.MinPoints &&
                math.distance(m_Points[0].xz, ground.xz) < math.max(0.5f, Spec.PointRadius * 1.5f))
            {
                Values = m_Values;
                (string open, _) = Spec.Check(em, m_Points, m_Stops);
                if (open == null) Build();
                else LastMessage = Translations.T(open);
                return;
            }

            // The path as it would be with a point at the cursor.
            var points = new List<float3>(m_Points) { ground };
            var stops = new List<bool>(m_Stops) { !bend };
            if (!SameAs(points))
            {
                m_Checked.Clear();
                m_Checked.AddRange(points);
                if (points.Count >= Spec.MinPoints)
                {
                    Values = new List<float2>(m_Values) { ValueNow };
                    (m_Reason, m_Quote) = Spec.Check(em, points, stops);
                    m_Blocking = Spec.Blocking?.Invoke();
                }
                else
                {
                    m_Reason = m_Quote = null;
                    m_Blocking = null;
                }

                m_OverlayStale = true;
            }

            RefreshOverlay(em, points);
            ShowPrice();

            if (mouse.leftButton.wasPressedThisFrame && (points.Count < Spec.MinPoints || m_Reason == null || points.Count < Spec.MaxPoints))
            {
                m_Points.Add(ground);
                m_Stops.Add(!bend);
                m_Values.Add(ValueNow);
                m_Checked.Clear();
                bool full = m_Points.Count >= Spec.MaxPoints || (Spec.MaxStops > 0 && !bend && m_Stops.FindAll(stop => stop).Count >= Spec.MaxStops);
                if (full && m_Reason == null)
                {
                    Build();
                }
                else if (full)
                {
                    // Full but not buildable: keep the first points, try another last one.
                    m_Points.RemoveAt(m_Points.Count - 1);
                    m_Stops.RemoveAt(m_Stops.Count - 1);
                    m_Values.RemoveAt(m_Values.Count - 1);
                    LastMessage = m_Reason != null ? Translations.T(m_Reason) : null;
                }
            }
        }

        /// <summary>
        /// The card by the cursor (#463): why the path cannot be built, else what it would be and cost as the spec
        /// words it; for a tool that acts on what is built, what a click would do.
        /// </summary>
        void ShowPrice()
        {
            var quote = new CostQuote();
            if (Spec.Pick != null) quote.Note = m_Picked;
            else if (!string.IsNullOrEmpty(m_Reason)) quote.Refusal = Translations.T(m_Reason);
            else quote.Note = m_Quote;
            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        void Build()
        {
            Values = m_Values;
            World world = World.DefaultGameObjectInjectionWorld;
            if (Spec.Ask != null && world != null && world.IsCreated && Spec.Ask(world.EntityManager, m_Points, m_Stops) is Func<int, ISimCommand> ask)
            {
                PathToolSpec spec = Spec;
                // As the request says it is: the type's id, at the path's middle (a runway's centre).
                float3 middle = m_Points.Count == 2 ? (m_Points[0] + m_Points[1]) * 0.5f : m_Points[m_Points.Count / 2];
                string target = spec.Id.StartsWith("transport.", StringComparison.Ordinal) ? spec.Id.Substring("transport.".Length) : spec.Id;
                StateAsks.Offer(this, Core.Politics.LobbyKind.Transport, target, middle.xz, ask, () => this != null && Spec == spec);
                LastMessage = null;
                Clear();
                return;
            }

            ISimCommand command = Spec.Make(m_Points, m_Stops);
            if (command != null)
            {
                SentCommands.Send(command); // in a session the copy that applies carries the result (issue #544)
                m_Pending = command;
                m_PendingSpec = Spec;
            }

            Clear();
        }

        void CollectResult()
        {
            if (m_Pending == null || m_PendingSpec == null)
            {
                return;
            }

            string said = m_PendingSpec.Result(SentCommands.Result(m_Pending));
            if (said != null)
            {
                LastMessage = said;
                m_Pending = null;
                m_PendingSpec = null;
            }
        }

        // Whether the preview is already of these points (the cursor moved less than a couple of metres).
        bool SameAs(List<float3> points)
        {
            if (points.Count != m_Checked.Count)
            {
                return false;
            }

            for (int i = 0; i < points.Count; i++)
            {
                if (math.distancesq(points[i].xz, m_Checked[i].xz) > (Spec.Precise ? 0.0025f : 4f))
                {
                    return false;
                }
            }

            return true;
        }

        internal static bool TryGround(Vector2 screen, out float3 point)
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
            if (distance < 0f)
            {
                return false;
            }

            Vector3 p = ray.origin + ray.direction * distance;
            point = new float3(p.x, 0f, p.z);
            return true;
        }

        void LateUpdate()
        {
            if (Spec == null)
            {
                return;
            }

            if (m_HasHover) m_InTheWayMarks.Draw(m_Blocking); // where the line's tunnel meets something below ground (#2006)
            m_Builder.Clear();
            int bucket = m_Reason == null ? 0 : 1;
            float w = Spec.HalfWidth;
            for (int i = 0; i < m_Points.Count; i++)
            {
                m_Builder.AddDisc(m_Stops[i] ? 2 : 0, m_Points[i], math.max(Spec.PointRadius, w * 1.5f), 1f);
                if (i > 0) m_Builder.AddRibbon(bucket, m_Points[i - 1], m_Points[i], w, 0.5f);
            }

            if (m_HasHover)
            {
                m_Builder.AddDisc(bucket, m_Hover, math.max(Spec.PointRadius, w * 1.5f), 1.2f);
                if (m_Points.Count > 0) m_Builder.AddRibbon(bucket, m_Points[m_Points.Count - 1], m_Hover, w, 0.5f);
            }

            if (m_HasHover && Spec.HoverRing != null)
            {
                // The brush's ring round the cursor.
                float r = Spec.HoverRing();
                const int sides = 48;
                for (int i = 0; i < sides && r > 0f; i++)
                {
                    math.sincos(2f * math.PI * i / sides, out float s0, out float c0);
                    math.sincos(2f * math.PI * (i + 1) / sides, out float s1, out float c1);
                    m_Builder.AddRibbon(2, m_Hover + new float3(c0 * r, 0f, s0 * r), m_Hover + new float3(c1 * r, 0f, s1 * r), math.max(1.5f, r * 0.01f), 1f);
                }
            }

            if (m_HasHover && m_Points.Count > 0)
            {
                float3 last = m_Points[m_Points.Count - 1];
                bool hasReference = m_Points.Count > 1;
                LineAids.DrawGuides(m_Aim, last, hasReference, hasReference ? last - m_Points[m_Points.Count - 2] : default);
            }

            if (m_Overlay != null)
            {
                // Drawn again every frame: a radar's zones are 280 km of line, so long ones go in longer pieces.
                double total = 0;
                foreach ((float2 a, float2 b) in m_Overlay) total += math.distance(a, b);
                float step = Core.Air.AirspaceLines.StepFor(total, OverlayPieces), height = 0.8f + Core.Air.AirspaceLines.LiftFor(step);
                foreach ((float2 a, float2 b) in m_Overlay)
                {
                    m_Builder.AddRibbon(2, new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), Spec.OverlayHalfWidth, height, step);
                }
            }

            m_Builder.ToMesh(m_Mesh);
            Material[] materials = { m_Ok, m_No, m_Mark };
            for (int i = 0; i < 3; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>One line for the HUD: what to do, what it would be and cost, and why it cannot be built.</summary>
        public string Hint()
        {
            if (Spec == null)
            {
                return null;
            }

            string what = Spec.InstructionValues == null ? Translations.T(Spec.Instructions) : Translations.T(Spec.Instructions, Spec.InstructionValues());
            // What a click would do or build, its price, and why it cannot be, are on the card by the cursor (#463).
            if (Spec.Pick != null)
            {
                bool picking = m_HasHover && m_Picked != null;
                return picking || string.IsNullOrEmpty(LastMessage) ? what : what + "\n" + LastMessage;
            }

            if (StateAsks.HintLine(this) is string asked) what += "\n" + asked; // big transport asked of the state (#887)
            string extra = m_HasHover && !string.IsNullOrEmpty(m_Reason) ? null : LastMessage;
            return string.IsNullOrEmpty(extra) ? what : what + "\n" + extra;
        }
    }
}
