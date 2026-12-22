using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Terrain;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The geology map mode and, in the scenario editor, its brush. Showing it
    /// colours the terrain by geology unit; the HUD shows the legend
    /// (UI/Hud/GeologyLegend.cs), where a unit is picked as the brush in the
    /// scenario editor. In a game the ground is what it is: the legend is a
    /// key only. Painting goes through <see cref="PaintGeologyCommand"/> as
    /// the brush moves, so it is replayed and saved like any command; [ and ]
    /// size the brush; Ctrl+Z (or the legend's undo) puts back what the last
    /// stroke changed, through <see cref="RestoreGeologyCommand"/>.
    /// A stroke is a list of paint commands whose <see cref="GeologyStroke"/>
    /// records are merged when undone. Besides units, the scenario editor can
    /// paint per-cell strata depths and the natural water table
    /// (<see cref="PickOverride"/>, <see cref="PaintGeologyOverrideCommand"/>):
    /// the map mode then shows that layer, and the same undo stack takes them.
    /// </summary>
    public sealed class GeologyTool : MonoBehaviour
    {
        sealed class Stroke
        {
            public GeologyEdit Edit;
            public readonly List<PaintGeologyCommand> Commands = new List<PaintGeologyCommand>();
            public readonly List<PaintGeologyOverrideCommand> Overrides = new List<PaintGeologyOverrideCommand>();

            /// <summary>Each command's state and what it changed, units or codes alike.</summary>
            public IEnumerable<(bool Applied, GeologyStroke Before)> Parts
            {
                get
                {
                    foreach (PaintGeologyCommand c in Commands) yield return (c.Applied, c.Before);
                    foreach (PaintGeologyOverrideCommand c in Overrides) yield return (c.Applied, c.Before);
                }
            }
        }

        bool m_Shown;
        GeologyUnit? m_Brush;
        GeologyEdit? m_Override;

        // The code each override brush paints (by GeologyEdit): strata 1.5x, water table 2 m down to start.
        readonly byte[] m_Codes = { 0, GeologyOverrides.StrataCode(1.5f), GeologyOverrides.WaterTableCode(2f) };
        float m_Radius = GeologyBrush.DefaultRadius;
        bool m_HasHover;
        float3 m_Hover;
        Mesh m_BrushMesh;

        // The preview of the permit in hand (issue #899): who counts as a neighbour and how the vote would go.
        Mesh m_HomesMesh, m_AgainstMesh;
        Material m_HomesMaterial, m_AgainstMaterial;
        readonly RoadMeshBuilder m_HomesBuilder = new RoadMeshBuilder(), m_AgainstBuilder = new RoadMeshBuilder();
        VotePreview m_Preview;
        float2 m_PreviewAt;
        int m_PreviewRadius;
        string m_PreviewResource;
        float m_PreviewTime = float.NegativeInfinity;
        bool m_PreviewDirty;

        /// <summary>How often the vote is worked out again while a permit is carried over the map, seconds.</summary>
        const float PreviewSeconds = 0.4f;

        /// <summary>The neighbourhood and vote of the permit in hand, as of where it hovers (issue #899); null when none is in hand or no politics runs.</summary>
        public VotePreview PermitPreview => m_Permit != null ? m_Preview : null;
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        Material m_BrushMaterial;

        Stroke m_Stroke;
        float2 m_LastDab = new float2(float.NaN);

        readonly List<Stroke> m_Undo = new List<Stroke>();
        TerrainMap m_UndoMap;
        RestoreGeologyCommand m_LastRestore;

        void Awake()
        {
            m_BrushMesh = new Mesh { name = "Geology brush" };
            m_BrushMaterial = ViewColours.Unlit(ViewTone.Guide);
            m_HomesMesh = new Mesh { name = "Permit neighbours" };
            m_AgainstMesh = new Mesh { name = "Permit neighbours against" };
            m_HomesMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_AgainstMaterial = ViewColours.Unlit(ViewTone.Bad);
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            ToolCoordinator.Activated -= OnToolActivated;
            Show(false);
        }

        void OnDestroy()
        {
            Destroy(m_BrushMesh);
            Destroy(m_HomesMesh);
            Destroy(m_AgainstMesh);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) Pick(null);
        }

        /// <summary>Whether the geology map mode is up.</summary>
        public bool Shown => m_Shown;

        /// <summary>The unit being painted, or null.</summary>
        public GeologyUnit? Brush => m_Brush;

        /// <summary>The brush radius in metres.</summary>
        public float Radius => m_Radius;

        /// <summary>Whether units can be painted now: only in the scenario editor.</summary>
        public static bool CanPaint => GameSession.IsScenarioEditor;

        /// <summary>The unit under the pointer while the map mode is up, or null.</summary>
        public GeologyUnit? Hovered { get; private set; }

        // Asking for an extraction permit on the map (issue #614): the resource being placed, or null.
        string m_Permit;
        int m_PermitRadius = ExtractionPermits.DefaultRadiusM;
        int m_PlacedFrame = -1;
        RequestExtractionPermitCommand m_Asked;

        /// <summary>The resource an extraction permit is being placed for (the next click on the map asks for it), or null.</summary>
        public string PermitResource => m_Permit;

        /// <summary>The radius of the disc the next permit is asked over, metres.</summary>
        public int PermitRadius => m_PermitRadius;

        /// <summary>
        /// Whether a click on the map is the geology tool's: a brush or a permit in hand (or the click that has just
        /// placed one). Otherwise the map mode is only a view, and a click inspects the deposit under it.
        /// </summary>
        public bool TakesClicks => m_Shown && (m_Brush != null || m_Override != null || m_Permit != null || m_PlacedFrame == Time.frameCount);

        /// <summary>Takes a permit for <paramref name="resource"/> in hand (null puts it down); the map mode comes up.</summary>
        public void PickPermit(string resource)
        {
            if (resource != null && !ExtractionPermits.Needed(resource)) resource = null;
            Pick(null);
            m_Permit = resource;
            m_Asked = null;
            if (resource != null)
            {
                if (!m_Shown) Show(true);
                ToolCoordinator.Activate(this);
            }
        }

        /// <summary>
        /// The numbers behind the ring and the dots, for the hint beside the cursor (issue #899): neighbouring homes, how
        /// many are against, and the assembly's seats on today's count. Empty without a preview.
        /// </summary>
        public static string PermitNumbers(VotePreview v)
        {
            if (v == null) return string.Empty;
            // TRANSLATORS: Shown while placing a mining or quarry permit. {0} is the number of homes in the ring, {1} how many of those households are against it.
            string homes = Translations.T("Homes in the ring: {0}, against: {1}.", DisplayUnits.Count(v.NeighbourHouseholds), DisplayUnits.Count(v.NeighbourHouseholdsAgainst));
            if (v.DecidedBy != Approver.Body || v.SeatsTotal <= 0) return homes;
            // TRANSLATORS: Shown while placing a mining or quarry permit. {0} is the seats for, {1} the seats against, {2} all seats.
            return homes + " " + Translations.T("Assembly today: {0} for, {1} against, of {2}.", DisplayUnits.Count(v.SeatsFor), DisplayUnits.Count(v.SeatsAgainst), DisplayUnits.Count(v.SeatsTotal));
        }

        /// <summary>Makes the disc of the next permit larger or smaller.</summary>
        public void ResizePermit(bool larger) =>
            m_PermitRadius = ExtractionPermits.ClampRadius(m_PermitRadius + (larger ? 1 : -1) * (m_PermitRadius + (larger ? 0 : -1) >= 500 ? 100 : 50));

        /// <summary>What to do now, for the HUD's hint.</summary>
        public string Hint()
        {
            if (m_Permit != null)
            {
                // TRANSLATORS: A label in the geology tool. {0} is the t; {1} is a length
                string ask = Translations.T("Click the middle of the ground to ask a permit for {0}, {1} around ([ and ] change it). Politics decides; Esc cancels.",
                    Translations.T(ExtractionPermits.Label(m_Permit)), DisplayUnits.Length(m_PermitRadius));
                string numbers = PermitNumbers(m_Preview);
                return numbers.Length > 0 ? ask + "\n" + numbers : ask;
            }

            string hint = GameSession.IsScenarioEditor
                ? Translations.T("Pick a unit in the legend and paint the ground under the map. Ctrl+Z undoes the last stroke.")
                : Translations.T("The ground under the map: click a deposit for its permits and pits, or ask for a permit in the legend.");
            RequestExtractionPermitCommand asked = SentCommands.Result(m_Asked);
            if (asked?.Permit != null) hint += "\n" + Translations.T("The permit is granted.");
            else if (asked?.Reason != null) hint += "\n" + Translations.T(asked.Reason);
            return hint;
        }

        /// <summary>Picks a unit to paint, or none (which also drops a strata or water table brush); picking makes this the active tool. Ignored outside the scenario editor.</summary>
        public void Pick(GeologyUnit? unit)
        {
            m_Permit = null;
            if (unit != null && (!CanPaint || !GeologyUnits.IsKnown((byte)unit.Value))) unit = null;
            bool dropOverride = m_Override != null;
            if (unit != m_Brush || dropOverride) EndStroke();
            m_Brush = unit;
            m_Override = null;
            if (dropOverride) ApplyOverlay();
            if (unit != null)
            {
                if (!m_Shown) Show(true);
                ToolCoordinator.Activate(this);
            }
        }

        /// <summary>The strata depth or water table brush picked, or null.</summary>
        public GeologyEdit? OverrideBrush => m_Override;

        /// <summary>The code the strata depth or water table brush paints (<see cref="GeologyOverrides"/>; 0 puts back the unit's own).</summary>
        public byte Code(GeologyEdit edit) => edit == GeologyEdit.Unit ? (byte)0 : m_Codes[(int)edit];

        /// <summary>Steps the value a strata depth or water table brush paints up or down.</summary>
        public void StepCode(GeologyEdit edit, bool up)
        {
            if (edit != GeologyEdit.Unit) m_Codes[(int)edit] = GeologyOverrides.Step(edit, m_Codes[(int)edit], up);
        }

        /// <summary>
        /// Picks the strata depth or water table brush, or none; the map mode
        /// then shows where that is set. Scenario editor only.
        /// </summary>
        public void PickOverride(GeologyEdit? edit)
        {
            if (edit == GeologyEdit.Unit || (edit != null && !CanPaint)) edit = null;
            m_Permit = null;
            if (edit != m_Override || m_Brush != null) EndStroke();
            m_Brush = null;
            m_Override = edit;
            if (edit != null)
            {
                if (!m_Shown) Show(true);
                ToolCoordinator.Activate(this);
            }

            ApplyOverlay();
        }

        /// <summary>The layer the map mode shows: the units, or the overrides being painted.</summary>
        static bool IsOurs(CategoryLayer overlay)
        {
            if (!MapSession.HasMap || overlay == null) return false;
            TerrainMap map = MapSession.Current;
            return overlay == map.Geology || overlay == map.Layer(GeologyOverrides.StrataLayerName) || overlay == map.Layer(GeologyOverrides.WaterTableLayerName);
        }

        void ApplyOverlay()
        {
            if (!m_Shown || !MapSession.HasMap) return;
            TerrainMap map = MapSession.Current;
            if (m_Override is GeologyEdit edit)
            {
                TerrainRenderer.Overlay = GeologyLayer.OverridesFor(map, edit);
                TerrainRenderer.OverlayColours = v => GeologyLayer.Colour(edit, v);
            }
            else
            {
                TerrainRenderer.Overlay = map.Geology;
                TerrainRenderer.OverlayColours = v => GeologyLayer.Colour((GeologyUnit)v);
            }
        }

        /// <summary>The ground under the pointer while a strata depth or water table brush is picked, or null.</summary>
        public GroundColumn HoveredColumn { get; private set; }

        /// <summary>Shows or hides the geology map mode; other map modes let go.</summary>
        public void Show(bool shown)
        {
            m_Shown = shown && MapSession.HasMap;
            if (m_Shown)
            {
                LandUseTool landUse = FindAnyObjectByType<LandUseTool>();
                if (landUse != null && landUse.Shown) landUse.Show(false);
                ApplyOverlay();
            }
            else
            {
                if (IsOurs(TerrainRenderer.Overlay)) TerrainRenderer.Overlay = null;
                Pick(null);
            }
        }

        /// <summary>Makes the brush larger or smaller ([ and ]).</summary>
        public void ResizeBrush(bool larger) => m_Radius = GeologyBrush.Resize(m_Radius, larger);

        /// <summary>Whether a stroke can be undone now (the last one has been applied).</summary>
        public bool CanUndo => CanPaint && LastUndoable() >= 0;

        /// <summary>Puts back what the last stroke changed (Ctrl+Z). Scenario editor only.</summary>
        public void Undo()
        {
            if (!CanPaint) return;
            int index = LastUndoable();
            if (index < 0) return;

            Stroke stroke = m_Undo[index];
            m_Undo.RemoveAt(index);
            GeologyStroke before = Restoring(stroke);
            if (before.Count == 0) return;

            m_LastRestore = new RestoreGeologyCommand(stroke.Edit, before.Before, inScenarioEditor: true);
            CommandQueue.Enqueue(m_LastRestore);
        }

        /// <summary>What each cell of a stroke was before its first command changed it.</summary>
        static GeologyStroke Restoring(Stroke stroke)
        {
            var before = new GeologyStroke();
            foreach (var (_, part) in stroke.Parts) before.Merge(part);
            return before;
        }

        /// <summary>The newest stroke that can be undone, dropping strokes that changed nothing; -1 when none is ready.</summary>
        int LastUndoable()
        {
            if (!MapSession.HasMap || MapSession.Current != m_UndoMap)
            {
                m_Undo.Clear();
                m_UndoMap = MapSession.HasMap ? MapSession.Current : null;
                return -1;
            }

            // Wait for an undo already sent, so two in a row never restore the same cells out of order.
            if (m_LastRestore != null && !m_LastRestore.Applied && CommandQueue.PendingCount > 0) return -1;

            for (int i = m_Undo.Count - 1; i >= 0; i--)
            {
                bool ready = true, changed = false;
                foreach ((bool applied, GeologyStroke part) in m_Undo[i].Parts)
                {
                    ready &= applied || CommandQueue.PendingCount == 0;
                    changed |= part.Count > 0;
                }

                if (!ready) return -1;
                if (changed) return i;
                m_Undo.RemoveAt(i);
            }

            return -1;
        }

        /// <summary>Esc (the ladder, #465): the permit or the brush in hand is put down; the geology map stays.</summary>
        bool StepBack()
        {
            if (!m_Shown) return false;
            if (m_Permit != null) PickPermit(null);
            else if (m_Brush != null || m_Override != null) Pick(null);
            else return false;
            return true;
        }

        void Update()
        {
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;

            m_HasHover = false;
            Hovered = null;
            HoveredColumn = null;
            if (!m_Shown) return;

            // Another map mode took the terrain (the overlay bar, districts...): this one is down.
            if (!MapSession.HasMap || !IsOurs(TerrainRenderer.Overlay))
            {
                m_Shown = false;
                Pick(null);
                return;
            }

            // The editor can be switched off (F9) while a unit is picked.
            if ((m_Brush != null || m_Override != null) && !CanPaint) Pick(null);
            if (CanPaint && KeyInput.Pressed(KeyIds.Undo, keyboard)) Undo();
            bool painting = m_Brush != null || m_Override != null;
            if (m_Permit != null)
            {
                PlacePermit(keyboard, mouse);
                return;
            }

            if (painting)
            {
                if (mouse.rightButton.wasPressedThisFrame) { Pick(null); return; }
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) ResizeBrush(false);
                if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) ResizeBrush(true);
                if (!mouse.leftButton.isPressed) EndStroke();
            }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out m_Hover)) return;
            byte under = MapSession.Current.Geology.At(m_Hover.xz);
            Hovered = GeologyUnits.IsKnown(under) ? (GeologyUnit)under : (GeologyUnit?)null;
            if (m_Override != null && MapGeology.Current != null) HoveredColumn = MapGeology.Current.ColumnAt(m_Hover.x, m_Hover.z);
            if (!painting) return;
            m_HasHover = true;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                EndStroke();
                m_Stroke = new Stroke { Edit = m_Override ?? GeologyEdit.Unit };
                m_LastDab = new float2(float.NaN);
            }

            if (m_Stroke != null && mouse.leftButton.isPressed &&
                (float.IsNaN(m_LastDab.x) || math.distance(m_LastDab, m_Hover.xz) > m_Radius * 0.3f))
            {
                m_LastDab = m_Hover.xz;
                if (m_Override is GeologyEdit edit)
                {
                    // A stroke keeps to one layer: picking another brush ended the last one.
                    var command = new PaintGeologyOverrideCommand(edit, m_Hover.xz, m_Radius, m_Codes[(int)edit], inScenarioEditor: true);
                    m_Stroke.Overrides.Add(command);
                    CommandQueue.Enqueue(command);
                }
                else
                {
                    var command = new PaintGeologyCommand(m_Hover.xz, m_Radius, m_Brush.Value, inScenarioEditor: true);
                    m_Stroke.Commands.Add(command);
                    CommandQueue.Enqueue(command);
                }
            }
        }

        /// <summary>A permit in hand: the disc follows the pointer, a click asks for it (<see cref="RequestExtractionPermitCommand"/>).</summary>
        void PlacePermit(Keyboard keyboard, Mouse mouse)
        {
            if (mouse.rightButton.wasPressedThisFrame)
            {
                PickPermit(null);
                return;
            }

            if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) ResizePermit(false);
            if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) ResizePermit(true);
            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out m_Hover)) return;
            m_HasHover = true;
            RefreshPreview();
            if (!mouse.leftButton.wasPressedThisFrame) return;

            var command = new RequestExtractionPermitCommand(m_Permit, m_Hover.xz, m_PermitRadius);
            SentCommands.Send(command);
            m_Asked = command;
            m_Permit = null;
            m_PlacedFrame = Time.frameCount;
        }

        /// <summary>
        /// Works out the permit's neighbourhood and vote again where it hovers (issue #899): when it moved 10 m or was resized,
        /// and at most every <see cref="PreviewSeconds"/>. Reads the electorate; changes nothing.
        /// </summary>
        void RefreshPreview()
        {
            PoliticsWorld politics = PoliticsSession.Current;
            if (politics == null)
            {
                m_Preview = null;
                return;
            }

            float2 at = math.round(m_Hover.xz);
            bool moved = m_Preview == null || m_PreviewResource != m_Permit || m_PreviewRadius != m_PermitRadius || math.distance(at, m_PreviewAt) >= 10f;
            if (!moved || Time.unscaledTime - m_PreviewTime < PreviewSeconds) return;
            m_PreviewTime = Time.unscaledTime;
            m_PreviewAt = at;
            m_PreviewRadius = m_PermitRadius;
            m_PreviewResource = m_Permit;
            ProposalRequest request = ExtractionPermits.Request(politics.PlayerPartyId, m_Permit, new OpenSquare.Core.Economy.MapPoint((int)at.x, (int)at.y), m_PermitRadius, null);
            m_Preview = politics.Preview(request);
            m_PreviewDirty = true;
        }

        /// <summary>Draws the neighbourhood's edge and its homes (against: red) round the permit in hand.</summary>
        void DrawPreview()
        {
            if (m_Permit == null || m_Preview == null || !m_HasHover) return;
            if (m_PreviewDirty)
            {
                m_PreviewDirty = false;
                m_HomesBuilder.Clear();
                m_AgainstBuilder.Clear();
                for (int i = 0; i < m_Preview.Homes.Count; i++)
                {
                    OpenSquare.Core.Economy.MapPoint home = m_Preview.Homes[i];
                    var at = new float3(home.X, MapSession.Current.HeightAt(new float2(home.X, home.Z)), home.Z);
                    (m_Preview.HomeAgainst[i] ? m_AgainstBuilder : m_HomesBuilder).AddDisc(at, 4f, 0.8f);
                }

                m_HomesBuilder.ToMesh(m_HomesMesh);
                m_AgainstBuilder.ToMesh(m_AgainstMesh);
            }

            Graphics.RenderMesh(new RenderParams(m_HomesMaterial), m_HomesMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            Graphics.RenderMesh(new RenderParams(m_AgainstMaterial), m_AgainstMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }

        /// <summary>Finishes the stroke and puts it on the undo stack.</summary>
        void EndStroke()
        {
            Stroke stroke = m_Stroke;
            m_Stroke = null;
            if (stroke == null || (stroke.Commands.Count == 0 && stroke.Overrides.Count == 0)) return;

            if (MapSession.HasMap && MapSession.Current != m_UndoMap)
            {
                m_Undo.Clear();
                m_UndoMap = MapSession.Current;
            }

            m_Undo.Add(stroke);
            if (m_Undo.Count > GeologyBrush.UndoDepth) m_Undo.RemoveAt(0);
        }

        void LateUpdate()
        {
            if (!m_HasHover) return;
            m_Builder.Clear();
            float radius = m_Permit != null ? m_PermitRadius : m_Radius;
            m_Builder.AddRing(m_Hover, radius, math.max(1.5f, radius * 0.03f), 0.6f);
            // The edge of the neighbourhood: homes inside it count their say (issue #899).
            if (m_Permit != null) m_Builder.AddRing(m_Hover, radius + ExtractionPermits.NeighbourhoodM, 3f, 0.6f);
            m_Builder.ToMesh(m_BrushMesh);
            Graphics.RenderMesh(new RenderParams(m_BrushMaterial), m_BrushMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            DrawPreview();
        }
    }
}
