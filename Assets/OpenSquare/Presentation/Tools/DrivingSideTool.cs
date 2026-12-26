using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The driving-side brush (issue #1729; docs/ROADS.md, "Sides by place"): the left button has traffic keep to
    /// <see cref="Side"/> on the roads and tracks the brush takes (<see cref="PaintDrivingSideCommand"/>); those it would
    /// change are drawn under the ring, and every road and track in view shows the side it keeps
    /// (<see cref="DrivingSideArrowMesh"/>). [ and ] size the brush; right click or Escape put it down. Only in the scenario
    /// editor and in god mode: the command refuses it elsewhere, and the tool closes when the game leaves them
    /// (F9 may, while it plays).
    /// </summary>
    public sealed class DrivingSideTool : MonoBehaviour
    {
        const float PreviewY = 0.35f;

        public bool Active { get; private set; }

        /// <summary>The side painted.</summary>
        public DrivingSide Side { get; set; } = DrivingSide.Reverse;

        public float Radius { get; private set; } = SpeedZones.DefaultRadius;

        /// <summary>Whether the brush may be used now (<see cref="DrivingSideEdits.Allowed(bool)"/>).</summary>
        public bool Available { get; private set; }

        /// <summary>Told when <see cref="Available"/> changes: the toolbar shows the brush only then.</summary>
        public Action AvailableChanged { get; set; }

        readonly DrivingSideArrowMesh m_Arrows = new DrivingSideArrowMesh();
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        readonly List<Entity> m_Changes = new List<Entity>();
        Mesh m_Mesh;
        Material m_Material;
        bool m_HasHover;
        float3 m_Hover;
        float2 m_Painted = new float2(float.NaN);
        (int2 at, float radius, DrivingSide side, uint roads) m_PreviewKey;
        int m_Kept;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Driving side brush" };
            m_Material = ViewColours.Unlit(ViewTone.Valid);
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
            SetActive(false);
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            m_Arrows.Destroy();
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this && Active) SetActive(false);
        }

        public void SetActive(bool active)
        {
            if (active && !DrivingSideEdits.Allowed(GameSession.IsScenarioEditor)) return;
            if (Active == active) return;
            Active = active;
            m_HasHover = false;
            m_Painted = new float2(float.NaN);
            m_PreviewKey = default;
            m_Changes.Clear();
            if (active) ToolCoordinator.Activate(this);
            else m_Arrows.Forget();
        }

        public void ResizeBrush(bool larger) =>
            Radius = larger ? math.min(SpeedZones.MaxRadius, Radius * 1.25f) : math.max(SpeedZones.MinRadius, Radius / 1.25f);

        /// <summary>What to do now, for the hint line (translated).</summary>
        public string Hint()
        {
            string text = Translations.T("Hold the left button over roads and tracks. [ and ] change the brush.");
            // TRANSLATORS: Hint of the brush that sets whether traffic drives on the left or the right. {0} is the count of stretches of road and track under the brush
            if (m_HasHover) text += "\n" + Translations.N(m_Changes.Count, "{0} stretch under the brush changes.", "{0} stretches under the brush change.");
            if (m_HasHover && m_Kept > 0) text += " " + Translations.T("The decks of landmarks keep the side they were built for.");
            return text;
        }

        /// <summary>Esc and a right click: the brush is put down.</summary>
        bool StepBack()
        {
            if (!Active) return false;
            SetActive(false);
            return true;
        }

        void Update()
        {
            bool allowed = MapSession.HasMap && DrivingSideEdits.Allowed(GameSession.IsScenarioEditor);
            if (allowed != Available)
            {
                Available = allowed;
                AvailableChanged?.Invoke();
            }

            if (!Active) return;
            m_HasHover = false;
            if (!allowed)
            {
                SetActive(false);
                return;
            }

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard != null)
            {
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) ResizeBrush(false);
                if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) ResizeBrush(true);
            }

            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame)
            {
                StepBack();
                return;
            }

            if (!mouse.leftButton.isPressed) m_Painted = new float2(float.NaN);
            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer) || !TryWorld(out EntityManager em)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            m_HasHover = true;
            m_Hover = hit;

            // A dab where the button goes down, then one for every third of the brush it is drawn along.
            if (mouse.leftButton.wasPressedThisFrame || (mouse.leftButton.isPressed && math.distance(m_Painted, hit.xz) > Radius * 0.3f))
            {
                CommandQueue.Enqueue(new PaintDrivingSideCommand(hit.xz, Radius, Side));
                m_Painted = hit.xz;
            }

            // The preview again only when the pointer, the brush, the side or the roads change.
            var key = (new int2(math.round(hit.xz / 2f)), Radius, Side, RoadNetworkEditor.GetVersion(em));
            if (key.Equals(m_PreviewKey)) return;
            m_PreviewKey = key;
            PaintDrivingSideCommand.Find(em, hit.xz, Radius, Side, m_Changes, out m_Kept);
        }

        static bool TryWorld(out EntityManager em)
        {
            em = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            em = world.EntityManager;
            return true;
        }

        void LateUpdate()
        {
            if (!Active || !MapSession.HasMap || !TryWorld(out EntityManager em)) return;
            Camera camera = Camera.main;
            if (camera != null) m_Arrows.Draw(em, camera);
            if (!m_HasHover) return;

            m_Builder.Clear();
            foreach (Entity segment in m_Changes)
            {
                if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                m_Builder.AddFlatStrip(s.Curve, s.Length, PreviewY, SegmentCrossSection.HalfWidth(em, segment));
            }

            m_Builder.AddRing(m_Hover, Radius, math.max(1f, Radius * 0.04f), PreviewY + 0.02f);
            m_Builder.ToMesh(m_Mesh);
            var parameters = new RenderParams(m_Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(parameters, m_Mesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
