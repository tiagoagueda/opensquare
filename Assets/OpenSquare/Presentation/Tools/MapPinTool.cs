using System;
using OpenSquare.Commands;
using OpenSquare.Core.Pins;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Notes on the map (issue #806, <see cref="MapPinBook"/>): draws the pins this
    /// player sees (their own, and the shared ones), tells the interface which one is
    /// under the pointer, and, armed, puts a pin where the player clicks with the words
    /// and colour the pins panel holds (<see cref="Draft"/>). A pin is a coloured post
    /// with a disc at its foot, kept a visible size from any distance; its words show
    /// only on mouse-over, in the interface (<see cref="Hovered"/>), as plain text.
    /// Placing and removing go through commands, so every machine of a game holds the same book.
    /// </summary>
    public sealed class MapPinTool : MonoBehaviour
    {
        /// <summary>How near the pointer, in pixels, a pin's post is taken as under it.</summary>
        const float HoverPixels = 18f;

        /// <summary>The tones of the six pin colours, in order.</summary>
        public static readonly ViewTone[] Tones = { ViewTone.Mark, ViewTone.Good, ViewTone.Warn, ViewTone.Bad, ViewTone.Special, ViewTone.Guide };

        public bool Armed { get; private set; }

        /// <summary>The words the next pin carries.</summary>
        public string Draft = "";

        /// <summary>Whether the next pin is shown to every player.</summary>
        public bool Shared = true;

        /// <summary>Colour of the next pin, 0 to <see cref="MapPinBook.Colours"/> minus 1.</summary>
        public byte Colour;

        /// <summary>The pin under the pointer, or null.</summary>
        public MapPin Hovered { get; private set; }

        /// <summary>Where the pointer is, in screen pixels, while a pin is hovered.</summary>
        public Vector2 HoverScreen { get; private set; }

        /// <summary>Why the last click put no pin up (English, translatable), or null.</summary>
        public string Refusal { get; private set; }

        /// <summary>Raised when what the interface shows may have changed.</summary>
        public event Action Changed;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(MapPinBook.Colours);
        Mesh m_Mesh;
        Material[] m_Materials;

        /// <summary>The player whose pins are drawn: the one at this machine.</summary>
        public static int Viewer => Core.Politics.GovernanceSession.LocalPlayer;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Map pins" };
            m_Mesh.MarkDynamic();
            m_Materials = new Material[Tones.Length];
            for (int i = 0; i < Tones.Length; i++) m_Materials[i] = ViewColours.Unlit(Tones[i]);
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            MapPins.Changed += OnPinsChanged;
            EscLadder.Join(this, EscRung.Tool, StepBack);
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            MapPins.Changed -= OnPinsChanged;
            ToolCoordinator.Activated -= OnToolActivated;
            Armed = false;
        }

        void OnDestroy() => Destroy(m_Mesh);

        void OnPinsChanged() => Changed?.Invoke();

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) Arm(false);
        }

        public void Arm(bool on)
        {
            if (Armed == on) return;
            Armed = on;
            Refusal = null;
            if (on) ToolCoordinator.Activate(this);
            Changed?.Invoke();
        }

        bool StepBack()
        {
            if (!Armed) return false;
            Arm(false);
            return true;
        }

        /// <summary>One line telling the player what to do, translated; null when the tool is off.</summary>
        public string Hint() => !Armed ? null
            : Core.Localization.Translations.T("Click the map to put a pin there. Write its words in the panel first. Esc stops.");

        /// <summary>Puts a pin at a place with the draft's words; null when it is sent, else why not (English, translatable).</summary>
        public string Place(float x, float z)
        {
            string problem = MapPins.Current.Problem(Viewer, x, z, Draft, Colour);
            if (problem != null) return problem;
            CommandQueue.Enqueue(new PlaceMapPinCommand(x, z, Draft, Shared, Colour));
            return null;
        }

        /// <summary>Takes one of this player's pins down.</summary>
        public void Remove(int id) => CommandQueue.Enqueue(new RemoveMapPinCommand(id));

        /// <summary>Moves the camera to a pin.</summary>
        public void GoTo(MapPin pin)
        {
            var camera = FindAnyObjectByType<RtsCameraController>();
            if (camera != null && pin != null) camera.JumpTo(new float3(pin.X, MapSession.GroundHeight(pin.X, pin.Z), pin.Z));
        }

        void Update()
        {
            if (!MapSession.HasMap) return;
            Camera camera = Camera.main;
            Mouse mouse = Mouse.current;
            if (camera == null || mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            bool overPanel = ToolCoordinator.IsOverPanel(pointer);

            MapPin hovered = overPanel ? null : PinAt(camera, pointer);
            if (hovered != Hovered)
            {
                Hovered = hovered;
                Changed?.Invoke();
            }

            HoverScreen = pointer;
            if (!Armed || overPanel || !mouse.leftButton.wasPressedThisFrame) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            Refusal = Place(hit.x, hit.z);
            Changed?.Invoke();
        }

        MapPin PinAt(Camera camera, Vector2 pointer)
        {
            MapPin best = null;
            float bestSq = HoverPixels * HoverPixels;
            int viewer = Viewer;
            foreach (MapPin pin in MapPins.Current.Pins)
            {
                if (!MapPinBook.IsVisibleTo(pin, viewer)) continue;
                float ground = MapSession.GroundHeight(pin.X, pin.Z);
                Vector3 head = camera.WorldToScreenPoint(new Vector3(pin.X, ground + PostHeight(camera, pin), pin.Z));
                Vector3 foot = camera.WorldToScreenPoint(new Vector3(pin.X, ground, pin.Z));
                if (head.z <= 0f) continue;
                float d = math.min(((Vector2)head - pointer).sqrMagnitude, ((Vector2)foot - pointer).sqrMagnitude);
                if (d <= bestSq)
                {
                    bestSq = d;
                    best = pin;
                }
            }

            return best;
        }

        /// <summary>A post keeps about the same size on the screen: taller the further the camera is.</summary>
        static float PostHeight(Camera camera, MapPin pin)
        {
            float distance = math.distance((float3)camera.transform.position, new float3(pin.X, MapSession.GroundHeight(pin.X, pin.Z), pin.Z));
            return math.clamp(distance * 0.04f, 6f, 120f);
        }

        void LateUpdate()
        {
            if (!MapSession.HasMap || MapPins.Current.Pins.Count == 0) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            m_Builder.Clear();
            int viewer = Viewer;
            bool any = false;
            foreach (MapPin pin in MapPins.Current.Pins)
            {
                if (!MapPinBook.IsVisibleTo(pin, viewer)) continue;
                any = true;
                float height = PostHeight(camera, pin);
                float width = height * 0.06f;
                int bucket = math.min(pin.Colour, MapPinBook.Colours - 1);
                var at = new float3(pin.X, 0f, pin.Z);
                m_Builder.AddBox(bucket, at, 0f, new float3(width, height, width));
                m_Builder.AddDisc(bucket, at, width * (pin == Hovered ? 5f : 3.5f), 0.3f);
                m_Builder.AddBox(bucket, at, 0.785f, new float3(width * 4f, width * 4f, width * 4f)); // the head: a block on the post's top
            }

            if (!any) return;
            m_Builder.ToMesh(m_Mesh);
            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }
    }
}
