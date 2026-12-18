using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The fill cheat over an area (issue #879, <see cref="Cheats.FillBuildings"/>): drag
    /// a rectangle and every building inside gets its households and workers at
    /// once, as the building card's button does for one. Nothing is filled
    /// until the button is let go; Esc or a right click drops the rectangle, then the
    /// tool. A rectangle is at most <see cref="AreaSelection.MaxSide"/> a side. The
    /// game refuses the command without the cheat; the tool is offered only with it.
    /// </summary>
    public sealed class FillAreaTool : MonoBehaviour
    {
        const float PreviewY = 1f;

        public bool Active { get; private set; }

        /// <summary>True while the rectangle is being dragged.</summary>
        public bool Dragging { get; private set; }

        float2 m_From, m_To;
        AreaSelection m_Area;

        static readonly float[] s_CornerX = new float[4], s_CornerZ = new float[4];

        Mesh m_Mesh;
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        Material m_Material;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Fill area rectangle" };
            m_Material = ViewColours.Unlit(ViewTone.Mark);
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);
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
            Dragging = false;
            if (active) ToolCoordinator.Activate(this);
        }

        /// <summary>What to do now, for the hint line.</summary>
        public string Hint()
        {
            return Dragging
                // TRANSLATORS: Hint of the fill-area cheat tool while dragging a rectangle. {0} and {1} are its two sides, lengths with their unit.
                ? Translations.T("{0} by {1}. Let go to fill every building inside.", DisplayUnits.Length(m_Area.Width), DisplayUnits.Length(m_Area.Depth))
                // TRANSLATORS: Hint of the fill-area cheat tool. {0} is a distance with its unit, the longest side allowed.
                : Translations.T("Drag a rectangle over the buildings to fill with households and workers, up to {0} a side (a cheat).",
                    DisplayUnits.Length(AreaSelection.MaxSide));
        }

        /// <summary>Esc and a right click: the rectangle goes, then the tool.</summary>
        bool StepBack()
        {
            if (!Active || !MapSession.HasMap) return false;
            if (Dragging) Dragging = false;
            else SetActive(false);
            return true;
        }

        void Update()
        {
            if (!Active || !MapSession.HasMap) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame)
            {
                StepBack();
                return;
            }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            bool onMap = MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit);
            if (!Dragging)
            {
                if (!mouse.leftButton.wasPressedThisFrame || !onMap || ToolCoordinator.IsOverPanel(pointer)) return;
                Dragging = true;
                m_From = m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_From.x, m_From.y);
                return;
            }

            if (onMap)
            {
                m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_To.x, m_To.y);
            }

            if (mouse.leftButton.isPressed) return;
            Dragging = false;
            // A click is not a rectangle.
            if (m_Area.Width < 1f || m_Area.Depth < 1f) return;
            Fill(m_From, m_To);
        }

        /// <summary>Sends the cheat for the rectangle dragged between two corners (one command, the game checks the cheat is on).</summary>
        public static FillBuildingsCommand Fill(float2 from, float2 to)
        {
            var command = new FillBuildingsCommand(from.x, from.y, to.x, to.y, 0f);
            CommandQueue.Enqueue(command);
            return command;
        }

        void LateUpdate()
        {
            if (!Active || !Dragging) return;
            m_Area.Corners(s_CornerX, s_CornerZ);
            var a = new float3(s_CornerX[0], 0f, s_CornerZ[0]);
            var b = new float3(s_CornerX[1], 0f, s_CornerZ[1]);
            var c = new float3(s_CornerX[2], 0f, s_CornerZ[2]);
            var d = new float3(s_CornerX[3], 0f, s_CornerZ[3]);
            m_Builder.Clear();
            Side(a, b);
            Side(b, c);
            Side(c, d);
            Side(d, a);
            m_Builder.ToMesh(m_Mesh);
            var renderParams = new RenderParams(m_Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, m_Mesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }

        void Side(float3 from, float3 to)
        {
            Bezier3 line = Bezier3.Line(from, to);
            float length = line.Length();
            if (length > 0.5f) m_Builder.AddFlatStrip(line, length, PreviewY, 0.8f);
        }
    }
}
