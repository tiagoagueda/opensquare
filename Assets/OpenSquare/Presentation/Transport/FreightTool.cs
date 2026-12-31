using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The freight tool (#1363): lays a yard's tracks, gives tracks their role, draws loading places and drags their ends and
    /// backs, places stores, gates and ready-made terminals, and takes them away. This reads the mouse and the keys and draws
    /// the preview, green, amber or red with the reason by the cursor; what is under the pointer and what it costs is
    /// <see cref="Draft"/>'s. While it is in hand the tracks show their roles (<see cref="FreightRoleOverlay"/>).
    /// </summary>
    public sealed class FreightTool : MonoBehaviour
    {
        /// <summary>The checks look at everything near: again only when the pointer moved this far, metres, and no sooner than this, seconds.</summary>
        const float Moved = 0.25f, Pause = 0.08f;

        /// <summary>Checked again after this without a move, seconds: what stands there may have changed.</summary>
        const float Still = 0.5f;

        /// <summary>The settings and the drag.</summary>
        public readonly FreightToolDraft Draft = new FreightToolDraft();

        /// <summary>Whether any freight tool is in hand.</summary>
        public static bool InHand { get; private set; }

        public bool Is(FreightToolMode mode) => Draft.Mode == mode;

        Mesh m_Mesh;
        readonly Material[] m_Materials = new Material[FreightToolDraft.Buckets];
        readonly PlatformSweep m_Sweep = new PlatformSweep(FreightToolDraft.Buckets);
        readonly List<Vector3> m_Vertices = new List<Vector3>(), m_Normals = new List<Vector3>();

        float3 m_AskedAt;
        float m_AskedWhen = float.NegativeInfinity;
        int m_AskedVersion;
        bool m_Ask, m_Dirty;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Freight preview", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m_Mesh.MarkDynamic();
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
            Take(FreightToolMode.None);
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) Take(FreightToolMode.None);
        }

        /// <summary>Picks what the tool does; None puts it down.</summary>
        public void SetMode(FreightToolMode mode)
        {
            Take(mode);
            if (mode != FreightToolMode.None) ToolCoordinator.Activate(this);
        }

        void Take(FreightToolMode mode)
        {
            Draft.SetMode(mode);
            InHand = mode != FreightToolMode.None;
            Again();
        }

        /// <summary>Takes a ready-made terminal in hand.</summary>
        public void PickPreset(string facilityType)
        {
            Draft.Preset = facilityType;
            SetMode(FreightToolMode.Preset);
        }

        /// <summary>A setting changed: what is under the pointer is worked out again.</summary>
        public void Again()
        {
            m_Ask = true;
            m_Dirty = true;
        }

        /// <summary>Esc and the right button: the drag first, then the tool.</summary>
        bool StepBack()
        {
            if (Draft.Mode == FreightToolMode.None) return false;
            if (Draft.Busy)
            {
                Draft.Drop();
                Again();
            }
            else
            {
                Take(FreightToolMode.None);
            }

            return true;
        }

        static bool TryEntities(out EntityManager em)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            bool any = world != null && world.IsCreated;
            em = any ? world.EntityManager : default;
            return any;
        }

        // ---- the terminal's points to the line --------------------------------------------------------------------

        /// <summary>Whether a terminal was pointed at whose points to the line can be chosen: not a firm's or one for parcels, nor, as on its card, a converted yard's that trains still reach the old way.</summary>
        public bool HasTerminal => Focused(out _);

        /// <summary>How the points of the terminal last pointed at are worked.</summary>
        public YardConnection Connection => Focused(out FreightTerminal t) ? t.Connection : YardConnection.None;

        /// <summary>What changing them costs, cents.</summary>
        public long ConnectionCents(YardConnection connection) =>
            Core.GameSession.IsScenarioEditor || !Focused(out FreightTerminal t) ? 0 : FreightPartChecks.ConnectionChangeCents(t.Connection, connection);

        public void SetConnection(YardConnection connection)
        {
            if (Focused(out FreightTerminal t) && t.Connection != connection) SentCommands.Send(new SetTerminalConnectionCommand(t.Number, connection));
        }

        // The dock asks several times a frame: looked up once in each.
        int m_FocusFrame = -1;
        bool m_Focused;
        FreightTerminal m_Focus;

        bool Focused(out FreightTerminal terminal)
        {
            if (m_FocusFrame != Time.frameCount)
            {
                m_FocusFrame = Time.frameCount;
                m_Focused = LookUp(out m_Focus);
            }

            terminal = m_Focus;
            return m_Focused;
        }

        bool LookUp(out FreightTerminal terminal)
        {
            terminal = default;
            if (Draft.Terminal == 0 || !TryEntities(out EntityManager em)) return false;
            Entity e = FreightQueries.TerminalByNumber(em, Draft.Terminal);
            if (e == Entity.Null) return false;
            terminal = em.GetComponentData<FreightTerminal>(e);
            return terminal.FirmBuilding == 0 && terminal.LegacyAccess == 0 && !FreightQueries.IsParcels(em, e);
        }

        // ---- input --------------------------------------------------------------------------------------------------

        void Update()
        {
            if (Draft.Mode == FreightToolMode.None || !MapSession.HasMap) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame)
            {
                StepBack();
                return;
            }

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f && keyboard != null && keyboard.ctrlKey.isPressed)
            {
                Draft.Nudge(scroll > 0f ? 1 : -1);
                Again();
            }

            if (keyboard != null && KeyInput.Pressed(KeyIds.Rotate, keyboard))
            {
                Draft.Rotate(keyboard.shiftKey.isPressed ? -1 : 1);
                Again();
            }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || !TryEntities(out EntityManager em)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (ToolCoordinator.IsOverPanel(pointer) || !MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                // A drag waits for the pointer to come back; let go over a panel it is dropped, for its end is not known.
                if (Draft.Bending || (Draft.Busy && mouse.leftButton.isPressed) || (!Draft.Busy && Draft.Offer == null && Draft.Shapes.Count == 0)) return;
                Draft.Drop();
                Again();
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame) Send(Draft.Press(em, hit, out string why), why);
            else if (mouse.leftButton.wasReleasedThisFrame) Send(Draft.Release(em, hit, out string why), why);
            else Look(em, hit);
            ShowQuote();
        }

        void Send(ISimCommand command, string refused)
        {
            if (command != null) SentCommands.Send(command);
            else if (!string.IsNullOrEmpty(refused))
            {
                SentCommands.Tell(refused);
                if (Draft.Offer?.NeedPermit is { } stands) StateAsks.OfferFelling(this, stands); // #1823
            }

            Again();
        }

        void Look(EntityManager em, float3 hit)
        {
            float since = Time.unscaledTime - m_AskedWhen;
            bool changed = m_Ask || m_AskedVersion != FreightQueries.Version || since > Still || math.distancesq(hit, m_AskedAt) > Moved * Moved;
            if (!changed || since < Pause) return;
            m_Ask = false;
            m_AskedAt = hit;
            m_AskedVersion = FreightQueries.Version;
            Draft.Look(em, hit);
            m_Dirty = true;
            m_AskedWhen = Time.unscaledTime;
        }

        /// <summary>The card by the cursor: why it cannot be built, else what it is, a warning, the price and the upkeep.</summary>
        void ShowQuote()
        {
            FreightToolOffer offer = Draft.Offer;
            if (offer == null) return;
            var quote = new CostQuote();
            if (!offer.Allowed)
            {
                quote.Refusal = Translations.T(offer.Reason);
            }
            else
            {
                quote.CostCents = offer.CostCents;
                quote.UpkeepPerYearCents = offer.UpkeepCentsPerYear;
                quote.Note = string.IsNullOrEmpty(offer.Reason) ? offer.Note : offer.Note + "\n" + Translations.T(offer.Reason);
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>One line for the HUD while the tool is in hand, translated.</summary>
        public string Hint()
        {
            string turn = KeyInput.Display(KeyIds.Rotate);
            switch (Draft.Mode)
            {
                case FreightToolMode.Yard:
                    // TRANSLATORS: Hint while laying curved tracks of a freight yard: the third click bends them
                    if (Draft.Bending) return Translations.T("Click to set the bend. Right click to drop the tracks.");
                    // TRANSLATORS: Hint while laying the tracks of a freight yard. {0} is a key on the keyboard
                    if (Draft.Busy) return Translations.T("Release to lay the tracks. {0} puts them on the other side. Right click to drop them.", turn);
                    // TRANSLATORS: Hint of the tool that lays the tracks of a freight yard
                    return Translations.T("Drag to lay parallel tracks, from the end of a track or beside one. Ctrl and the wheel change how many. Join them to the line with the track tool.");
                case FreightToolMode.Role:
                    // TRANSLATORS: Hint of the tool that says what railway tracks in a freight yard are for (arrivals, loading...)
                    return Translations.T("Click a track, or drag over several, to say what they are for.");
                case FreightToolMode.Place:
                    if (Draft.Busy) return Translations.T("Release to build it. Amber warns, red cannot be built. Right click to drop it.");
                    // TRANSLATORS: Hint of the tool that sets part of a station platform aside for parcels, which vans bring
                    if (LoadingPlaceKinds.Host(Draft.Kind) == LoadingHost.Platform) return Translations.T("Click or drag along a platform to load parcels there. Drag an end of one to change it. It needs a gate or lorry docks near it.");
                    // TRANSLATORS: Hint of the tool that draws docks for lorries at a goods terminal
                    if (LoadingPlaceKinds.Host(Draft.Kind) == LoadingHost.Ground) return Translations.T("Click or drag along a road to draw the docks. Drag an end or the back of one to change it. Ctrl and the wheel change the depth.");
                    // TRANSLATORS: Hint of the tool that draws places beside a railway track where goods are loaded
                    return Translations.T("Click or drag beside a track to draw the place. Drag an end or the back of one to change it. Ctrl and the wheel change the width.");
                case FreightToolMode.Storage:
                    // TRANSLATORS: Hint of the tool that builds silos and tanks at a goods terminal. {0} is a key on the keyboard
                    if (Draft.Steps.Count > 0) return Translations.T("Click to build it. Ctrl and the wheel change the size, {0} turns it.", turn);
                    // TRANSLATORS: Hint of the tool that builds stores (container stacks, stockpiles, sheds) at a goods terminal. {0} is a key on the keyboard
                    return Translations.T("Drag from corner to corner. {0} turns it.", turn);
                case FreightToolMode.Gate:
                    // TRANSLATORS: Hint of the tool that builds the gate for lorries at a goods terminal. {0} is a key on the keyboard
                    return Translations.T("Click by a road to build the gate. Ctrl and the wheel change its lanes, {0} turns it.", turn);
                case FreightToolMode.Preset:
                    // TRANSLATORS: Hint of the tool that puts down a ready-made railway goods terminal. {0} is a key on the keyboard
                    return Translations.T("Click to build it, best at the end of a track. {0} turns it. Join it to the line with the track tool, then choose how its points are worked.", turn);
                case FreightToolMode.Remove:
                    // TRANSLATORS: Hint of the tool that removes parts of a goods terminal
                    return Translations.T("Click a loading place, a store or a gate to remove it.");
                default:
                    return null;
            }
        }

        // ---- the preview ----------------------------------------------------------------------------------------------

        Material MaterialOf(int colour) => m_Materials[colour] != null ? m_Materials[colour] : m_Materials[colour] = colour switch
        {
            FreightToolDraft.Ok => ViewColours.Unlit(ViewTone.Valid),
            FreightToolDraft.Warned => ViewColours.Unlit(ViewTone.Warn),
            FreightToolDraft.Refused => ViewColours.Unlit(ViewTone.Invalid),
            FreightToolDraft.Held => ViewColours.Unlit(ViewTone.Mark),
            _ => FreightRoleOverlay.MaterialOf((FreightTrackRole)(colour - FreightToolDraft.Roles)),
        };

        void LateUpdate()
        {
            if (Draft.Mode == FreightToolMode.None) return;
            if (m_Dirty) Rebuild();
            for (int i = 0; i < FreightToolDraft.Buckets; i++)
            {
                if (m_Sweep.Triangles[i].Count > 0) Graphics.RenderMesh(new RenderParams(MaterialOf(i)), m_Mesh, i, Matrix4x4.identity);
            }
        }

        void Rebuild()
        {
            m_Dirty = false;
            m_Sweep.Clear();
            foreach (FreightToolShape shape in Draft.Shapes) m_Sweep.Add(shape.Edge, shape.Back, 0.1f, i => shape.Colours[i]);
            Fill(m_Mesh, m_Sweep, m_Vertices, m_Normals);
        }

        /// <summary>Puts a sweep in a mesh, a submesh for each of its buckets.</summary>
        internal static void Fill(Mesh mesh, PlatformSweep sweep, List<Vector3> vertices, List<Vector3> normals)
        {
            mesh.Clear();
            if (sweep.Vertices.Count == 0) return;
            vertices.Clear();
            normals.Clear();
            foreach (float3 v in sweep.Vertices) vertices.Add(v);
            foreach (float3 n in sweep.Normals) normals.Add(n);
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.subMeshCount = sweep.Buckets;
            for (int i = 0; i < sweep.Buckets; i++) mesh.SetTriangles(sweep.Triangles[i], i, false);
            mesh.RecalculateBounds();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => InHand = false;
    }
}
