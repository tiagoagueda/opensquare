using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Building balloon fields and airship masts (issue #222): the site's
    /// footprint follows the cursor, R turns it (Shift, the other way), a click builds it; and
    /// taking one down by clicking it. Every change goes through a command;
    /// the preview uses the same checks.
    /// </summary>
    public sealed class AirTourTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Build,
            Remove,
        }

        /// <summary>Degrees R turns the site by.</summary>
        const float TurnStep = 15f;

        public Mode CurrentMode { get; private set; }

        /// <summary><see cref="AirTourType.Id"/> while building.</summary>
        public string TypeId { get; private set; } = AirTourCatalog.BalloonField;

        public string LastMessage { get; private set; }

        bool m_HasHover;
        float3 m_Hover;
        float m_Heading;
        string m_Reason;
        float3 m_Checked = new float3(float.MaxValue, 0f, float.MaxValue);
        float m_CheckedHeading;
        string m_CheckedType;
        uint m_CheckedVersion;
        int m_RemoveSite;
        Vector2 m_RightPress;
        ISimCommand m_Pending;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(2);
        Material m_Ok, m_No;

        public bool IsActive => CurrentMode != Mode.None;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Launch site tool preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
        }

        void OnDestroy() => Destroy(m_Mesh);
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

        public void SelectBuild(string typeId)
        {
            if (AirTourCatalog.Type(typeId) == null)
            {
                return;
            }

            Enter(Mode.Build);
            TypeId = typeId;
        }

        public void SelectRemove() => Enter(Mode.Remove);

        public bool Is(Mode mode, string typeId = null) => CurrentMode == mode && (typeId == null || TypeId == typeId);

        public void Leave() => CurrentMode = Mode.None;

        void Enter(Mode mode)
        {
            CurrentMode = mode;
            LastMessage = null;
            ToolCoordinator.Activate(this);
        }

        /// <summary>Esc (the ladder, #465) and a right click: the tool is put down.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None) return false;
            Leave();
            return true;
        }

        void Update()
        {
            CollectResult();
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null || CurrentMode == Mode.None)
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

            if (KeyInput.Pressed(KeyIds.Rotate, keyboard)) m_Heading += math.radians(keyboard.shiftKey.isPressed ? -TurnStep : TurnStep);

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            m_HasHover = false;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer) || !TryGround(pointer, out float3 ground))
            {
                return;
            }

            m_HasHover = true;
            m_Hover = ground;
            if (CurrentMode == Mode.Remove)
            {
                m_RemoveSite = AirTourEditor.SiteNear(em, ground, 5f);
                if (mouse.leftButton.wasPressedThisFrame && m_RemoveSite > 0)
                {
                    Send(new RemoveAirTourSiteCommand(m_RemoveSite));
                }

                return;
            }

            // Checked again only when the cursor moves a couple of metres, the site turns or something was built.
            uint version = AirTourEditor.Version(em);
            if (math.distancesq(ground.xz, m_Checked.xz) > 4f || m_CheckedHeading != m_Heading || m_CheckedType != TypeId || m_CheckedVersion != version || mouse.leftButton.wasPressedThisFrame)
            {
                m_Checked = ground;
                m_CheckedHeading = m_Heading;
                m_CheckedType = TypeId;
                m_CheckedVersion = version;
                m_Reason = AirTourEditor.Check(em, AirTourCatalog.Type(TypeId), ground, m_Heading, GameSession.IsScenarioEditor);
            }

            ShowPrice(AirTourCatalog.Type(TypeId));
            if (mouse.leftButton.wasPressedThisFrame && m_Reason == null)
            {
                Send(new AddAirTourSiteCommand(TypeId, ground, m_Heading));
            }
            else if (mouse.leftButton.wasPressedThisFrame) SentCommands.Tell(m_Reason); // #1931
        }

        /// <summary>The card by the cursor (#463): why the site is refused, else what it carries, its price and its upkeep a year.</summary>
        void ShowPrice(AirTourType type)
        {
            var quote = new CostQuote();
            if (m_Reason != null) quote.Refusal = Translations.T(m_Reason);
            else if (type != null)
            {
                // TRANSLATORS: A text in the air tour tool. {0} is the capacity per day; {1} is an amount of money
                quote.Note = Translations.T("{0} passengers a day at most, {1} a ticket", type.CapacityPerDay, DisplayUnits.Money(type.TicketCents / 100.0));
                quote.CostCents = type.BuildCents;
                quote.UpkeepPerYearCents = type.UpkeepYearCents;
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        void Send(ISimCommand command)
        {
            SentCommands.Send(command); // in a session the copy that applies carries the result (issue #544)
            m_Pending = command;
        }

        void CollectResult()
        {
            switch (SentCommands.Result(m_Pending))
            {
                case AddAirTourSiteCommand add when add.Site != Entity.Null || add.Reason != null:
                    LastMessage = add.Reason != null
                        ? Translations.T(add.Reason)
                        // TRANSLATORS: A text in the air tour tool. {0} is the number
                        : Translations.T("Launch site {0} is open.", add.Number) + (add.CostCents > 0 ? " " + DisplayUnits.Money(add.CostCents / 100.0) : "");
                    m_Pending = null;
                    break;
                case RemoveAirTourSiteCommand remove when remove.Removed:
                    // TRANSLATORS: A text in the air tour tool. {0} is the number
                    LastMessage = Translations.T("Launch site {0} was taken down.", remove.Number);
                    m_Pending = null;
                    break;
            }
        }

        static bool TryGround(Vector2 screen, out float3 point)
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
            if (CurrentMode == Mode.None || !m_HasHover)
            {
                return;
            }

            m_Builder.Clear();
            AirTourType type = AirTourCatalog.Type(TypeId);
            if (CurrentMode == Mode.Build && type != null)
            {
                float ground = MapSession.HasMap ? MapSession.GroundHeight(m_Hover.x, m_Hover.z) : 0f;
                m_Builder.AddBoxAt(m_Reason == null ? 0 : 1, m_Hover, ground, m_Heading, new float3(type.Width, 1.2f, type.Length));
            }
            else
            {
                m_Builder.AddDisc(m_RemoveSite > 0 ? 0 : 1, m_Hover, 8f, 1f);
            }

            m_Builder.ToMesh(m_Mesh);
            Material[] materials = { m_Ok, m_No };
            for (int i = 0; i < 2; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>What to do now, for the card by the cursor; what the site carries and costs, and a refusal, are its price part (#463).</summary>
        public string Hint()
        {
            string what;
            switch (CurrentMode)
            {
                case Mode.Build:
                    // TRANSLATORS: A text in the air tour tool. {0} is the display
                    what = Translations.T("Click to build; {0} turns it.", KeyInput.Display(KeyIds.Rotate));
                    break;

                case Mode.Remove:
                    what = Translations.T("Click a balloon field or airship mast to take it down.");
                    break;
                default:
                    return null;
            }

            return string.IsNullOrEmpty(LastMessage) ? what : what + "\n" + LastMessage;
        }
    }
}
