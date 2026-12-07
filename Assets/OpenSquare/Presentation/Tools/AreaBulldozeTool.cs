using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Clearing an area (issue #689): drag a rectangle, see what in it the
    /// filter takes lit up, and confirm (the panel's button or Enter). What
    /// goes is found by <see cref="AreaBulldoze"/> and removed by the ordinary
    /// commands, one each, at most <see cref="AreaSelection.MaxItems"/> a go.
    /// The rotate key turns the rectangle (issue #828); the card by the cursor
    /// says what the roads in it give back; and the props and trees it takes
    /// can be put back with undo for a minute (<see cref="AreaClearUndo"/>).
    /// </summary>
    public sealed class AreaBulldozeTool : MonoBehaviour
    {
        const float PreviewY = 1f;

        /// <summary>One press of the rotate key turns the rectangle this many degrees (Shift the other way).</summary>
        const float TurnStep = 15f;

        /// <summary>The most often what the rectangle holds is looked up while it is dragged, seconds.</summary>
        const float LiveLookSeconds = 0.25f;
        const DemolitionFilter DefaultFilter = DemolitionFilter.All & ~DemolitionFilter.Underground;

        public bool Active { get; private set; }

        /// <summary>What the next confirmation takes. Underground is off until asked for: it is out of sight.</summary>
        public DemolitionFilter Filter { get; private set; } = DefaultFilter;

        /// <summary>True while the rectangle is being dragged.</summary>
        public bool Dragging { get; private set; }

        /// <summary>True while a rectangle waits to be confirmed.</summary>
        public bool Waiting => m_Found != null && !Dragging;

        /// <summary>What the rectangle holds, or null while there is none.</summary>
        public AreaBulldoze.Found Found => m_Found;

        /// <summary>What confirming would remove now: the filter's items the player's offices allow, bounded.</summary>
        public IReadOnlyList<AreaBulldoze.Item> Chosen => m_Chosen;

        /// <summary>Chosen things over the most one confirmation removes.</summary>
        public int LeftOut { get; private set; }

        /// <summary>Chosen things none of the player's offices may remove.</summary>
        public int NotAllowed { get; private set; }

        /// <summary>How far the next (or the waiting) rectangle is turned, degrees.</summary>
        public float AngleDegrees => m_Angle;

        /// <summary>Raised when what the panel shows changes.</summary>
        public event System.Action Changed;

        float2 m_From, m_To;
        float m_Angle;
        float m_LastLook = float.NegativeInfinity;
        CostQuote m_Quote;
        AreaSelection m_Area;
        AreaBulldoze.Found m_Found;
        readonly List<AreaBulldoze.Item> m_Chosen = new List<AreaBulldoze.Item>();

        static readonly float[] s_CornerX = new float[4], s_CornerZ = new float[4];

        Mesh m_AreaMesh, m_ItemMesh;
        readonly RoadMeshBuilder m_AreaBuilder = new RoadMeshBuilder();
        readonly RoadMeshBuilder m_ItemBuilder = new RoadMeshBuilder();
        Material m_AreaMaterial, m_ItemMaterial;
        bool m_ItemsStale;

        void Awake()
        {
            m_AreaMesh = new Mesh { name = "Area bulldoze rectangle" };
            m_ItemMesh = new Mesh { name = "Area bulldoze items" };
            m_AreaMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_ItemMaterial = ViewColours.Unlit(ViewTone.Bad);
        }

        void OnDestroy()
        {
            Destroy(m_AreaMesh);
            Destroy(m_ItemMesh);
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
            if (tool != (object)this && Active) SetActive(false);
        }

        public void SetActive(bool active)
        {
            if (Active == active) return;
            Active = active;
            Clear();
            if (active) ToolCoordinator.Activate(this);
        }

        public bool Takes(DemolitionFilter kind) => (Filter & kind) != 0;

        public void Toggle(DemolitionFilter kind)
        {
            Filter ^= kind;
            Choose();
        }

        /// <summary>Forgets the rectangle.</summary>
        public void Clear()
        {
            Dragging = false;
            m_Found = null;
            Choose();
        }

        /// <summary>Removes what is chosen: looked up again first, as the city went on while the panel was up.</summary>
        public void Confirm()
        {
            if (!Waiting || !Look()) return;
            AreaClearUndo.Keep(m_Chosen);   // the props and trees can come back for a minute (#828)
            foreach (AreaBulldoze.Item item in m_Chosen) CommandQueue.Enqueue(item.Command);
            Clear();
        }

        bool Look()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            m_Found = AreaBulldoze.Find(world.EntityManager, m_Area);
            Choose();
            return true;
        }

        void Choose()
        {
            m_Chosen.Clear();
            LeftOut = 0;
            NotAllowed = 0;
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_Found != null && world != null && world.IsCreated)
            {
                foreach (AreaBulldoze.Item item in m_Found.Items)
                {
                    if (!Takes(item.Kind)) continue;
                    // What no office of the player's allows is left out here, so one go does not fill the timeline with refusals.
                    // A territorial office's limits are checked as each command applies.
                    bool allowed = AreaBulldoze.StateRefusal(world.EntityManager, item.Command) == null;   // the state's lines (#818)
                    foreach (string needed in CommandPermissions.AllFor(item.Command, world.EntityManager))
                    {
                        allowed &= GovernanceSession.LocalMay(needed);
                    }

                    if (allowed) m_Chosen.Add(item);
                    else NotAllowed++;
                }

                LeftOut = AreaSelection.Bound(m_Chosen);
            }

            m_Quote = Quote(world);
            m_ItemsStale = true;
            Changed?.Invoke();
        }

        /// <summary>What the card by the cursor says: how many go, and what the roads among them give back or cost (issue #828).</summary>
        CostQuote Quote(World world)
        {
            var quote = new CostQuote();
            if (m_Chosen.Count == 0 || world == null || !world.IsCreated) return quote;
            long refund = 0;
            int roads = 0;
            foreach (AreaBulldoze.Item item in m_Chosen)
            {
                if (!(item.Command is BulldozeRoadCommand road)) continue;
                roads++;
                refund += BulldozeRoadCommand.PreviewRefundCents(world.EntityManager,
                    OpenSquare.Simulation.Roads.RoadNetworkEditor.FindSegment(world.EntityManager, road.Point, road.Radius, out _));
            }

            quote.RefundCents = refund;
            string count = Translations.N(m_Chosen.Count, "{0} thing to clear", "{0} things to clear", DisplayUnits.Count(m_Chosen.Count));
            quote.Note = roads > 0 && roads < m_Chosen.Count
                ? count + "\n" + Translations.T("Only the roads are priced here; the rest is priced as it goes.")
                : count;
            return quote;
        }

        public string Hint()
        {
            if (Dragging)
            {
                return Translations.T("{0} by {1}. Let go to see what is inside.",
                    DisplayUnits.Length(m_Area.Width), DisplayUnits.Length(m_Area.Depth));
            }

            string turn = KeyInput.Display(KeyIds.Rotate);
            return Waiting
                ? Translations.T("Press Enter or use the panel to remove what is lit. {0} turns the rectangle. Esc to drag again.", turn)
                : Translations.T("Drag a rectangle over what to clear, up to {0} a side; {1} turns it. Nothing goes until you confirm.",
                    DisplayUnits.Length(AreaSelection.MaxSide), turn);
        }

        /// <summary>Esc (the ladder, #465) and a right click: the area drawn goes, then the tool.</summary>
        bool StepBack()
        {
            if (!Active || !MapSession.HasMap) return false;
            if (Dragging || m_Found != null) Clear();
            else SetActive(false);
            return true;
        }

        void Update()
        {
            if (!Active || !MapSession.HasMap) return;
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                StepBack();
                return;
            }

            if (keyboard != null && KeyInput.Pressed(KeyIds.Confirm, keyboard))
            {
                Confirm();
                return;
            }

            if (keyboard != null && KeyInput.Pressed(KeyIds.Rotate, keyboard)) Turn(keyboard.shiftKey.isPressed ? -TurnStep : TurnStep);

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            bool onMap = MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit);
            if (!Dragging)
            {
                if (!mouse.leftButton.wasPressedThisFrame || !onMap || ToolCoordinator.IsOverPanel(pointer)) return;
                m_Found = null;
                Dragging = true;
                m_From = m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_From.x, m_From.y, m_Angle);
                Choose();
                return;
            }

            if (onMap)
            {
                m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_To.x, m_To.y, m_Angle);
            }

            if (mouse.leftButton.isPressed)
            {
                // The price follows the cursor while it is dragged: what is inside is looked up a few times a second.
                if (Time.unscaledTime - m_LastLook >= LiveLookSeconds && m_Area.Width >= 1f && m_Area.Depth >= 1f)
                {
                    m_LastLook = Time.unscaledTime;
                    Look();
                }

                return;
            }

            Dragging = false;
            // A click is not a rectangle.
            if (m_Area.Width < 1f || m_Area.Depth < 1f || !Look()) Clear();
        }

        /// <summary>Turns the rectangle (the one being dragged, or the one waiting) about where it began.</summary>
        void Turn(float degrees)
        {
            m_Angle = ((m_Angle + degrees) % 360f + 360f) % 360f;
            if (!Dragging && m_Found == null) return;
            m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_To.x, m_To.y, m_Angle);
            if (!Dragging && !Look()) Clear();
        }

        void LateUpdate()
        {
            if (!Active || (!Dragging && m_Found == null)) return;
            if (m_Chosen.Count > 0) CostPreview.Show(m_Quote, Time.frameCount);
            m_Area.Corners(s_CornerX, s_CornerZ);
            var a = new float3(s_CornerX[0], 0f, s_CornerZ[0]);
            var b = new float3(s_CornerX[1], 0f, s_CornerZ[1]);
            var c = new float3(s_CornerX[2], 0f, s_CornerZ[2]);
            var d = new float3(s_CornerX[3], 0f, s_CornerZ[3]);
            m_AreaBuilder.Clear();
            Side(a, b);
            Side(b, c);
            Side(c, d);
            Side(d, a);
            Draw(m_AreaBuilder, m_AreaMesh, m_AreaMaterial, upload: true);

            if (m_ItemsStale)
            {
                m_ItemBuilder.Clear();
                foreach (AreaBulldoze.Item item in m_Chosen)
                {
                    if (item.Parts != null)
                    {
                        foreach (Bezier3 part in item.Parts) m_ItemBuilder.AddFlatStrip(part, part.Length(), PreviewY, item.HalfWidth);
                    }
                    else if (item.IsPoint) m_ItemBuilder.AddDisc(item.Shape.A, item.HalfWidth, PreviewY + 0.02f);
                    else m_ItemBuilder.AddFlatStrip(item.Shape, item.Shape.Length(), PreviewY, item.HalfWidth);
                }
            }

            Draw(m_ItemBuilder, m_ItemMesh, m_ItemMaterial, m_ItemsStale);
            m_ItemsStale = false;
        }

        void Side(float3 from, float3 to)
        {
            Bezier3 line = Bezier3.Line(from, to);
            float length = line.Length();
            if (length > 0.5f) m_AreaBuilder.AddFlatStrip(line, length, PreviewY, 0.8f);
        }

        static void Draw(RoadMeshBuilder builder, Mesh mesh, Material material, bool upload)
        {
            if (upload) builder.ToMesh(mesh);
            var renderParams = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, mesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
