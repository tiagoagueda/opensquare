using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Zoning: paint zones inside what the land-use plan allows, remove
    /// zoning, start a building on a plot, demolish one. Zoning and removing
    /// work with a brush, a dragged rectangle, a strip along a road or a
    /// whole block (<see cref="ZoneShape"/>, issue #687). While it is on, the
    /// zoning is shown over the ground and the plots near the pointer are
    /// outlined. Acts only through commands.
    /// </summary>
    public sealed partial class ZoningTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Paint,
            Erase,
            Place,
            Demolish,
        }

        public Mode CurrentMode { get; private set; }

        /// <summary>Zone painted in <see cref="Mode.Paint"/>.</summary>
        public string ZoneId { get; private set; }

        /// <summary>The package model <see cref="Mode.Place"/> puts on a plot (issue #707), or null to let the zone's rules choose.</summary>
        public string ModelId { get; private set; }

        /// <summary>Why the chosen model does not go on the plot under the pointer (marked English), or null.</summary>
        string m_ModelRefusal;

        // The plot and model it was last asked for: the fit is worked out once a plot, not every frame.
        (ulong plot, byte zone, string model) m_AskedFor;

        public float Radius { get; private set; } = 24f;
        public bool HasHover { get; private set; }
        public float3 Hover { get; private set; }

        /// <summary>The plot under the pointer, if any.</summary>
        public Plot? HoverPlot { get; private set; }

        const float OutlineRange = 250f;

        Mesh m_OutlineMesh;
        Mesh m_BrushMesh;
        Material m_OutlineMaterial;
        Material m_HoverMaterial;
        Material m_BrushMaterial;
        Material m_SteepMaterial;
        readonly List<int> m_Steep = new List<int>();

        // The free plot under the pointer when it is too steep for what its zone grows (issue #1170): its slope, the steepest that use takes, and the use.
        float m_HoverSlope, m_HoverMaxSlope;
        BuildingUse m_HoverUse;
        bool m_HoverTooSteep;

        // Nothing grows at the pointer: it is inside an airport's grounds (issue #1728).
        bool m_HoverAirport;
        readonly RoadMeshBuilder m_Ring = new RoadMeshBuilder();
        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<int> m_Lines = new List<int>();
        readonly List<int> m_Hovered = new List<int>();
        float2 m_LastPaint = new float2(float.NaN);

        void Awake()
        {
            m_OutlineMesh = new Mesh { name = "Plot outlines" };
            m_BrushMesh = new Mesh { name = "Zoning brush" };
            m_OutlineMaterial = ViewColours.Unlit(ViewTone.Guide);
            m_HoverMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_BrushMaterial = ViewColours.Unlit(ViewTone.Guide);
            m_SteepMaterial = ViewColours.Unlit(ViewTone.Bad);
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

        void OnDestroy()
        {
            Destroy(m_OutlineMesh);
            Destroy(m_BrushMesh);
            DestroyAreaMesh();
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this && CurrentMode != Mode.None) SetMode(Mode.None);
        }

        public bool IsOn(Mode mode, string zoneId = null) =>
            CurrentMode == mode && (mode != Mode.Paint || zoneId == null || zoneId == ZoneId);

        /// <summary>Turns a mode on (or the tool off with <see cref="Mode.None"/>).</summary>
        public void SetMode(Mode mode, string zoneId = null)
        {
            CurrentMode = mode;
            ZoneId = mode == Mode.Paint ? zoneId : null;
            // A strip as deep as the zone's plots need (#619), however deep or shallow the last zone's was.
            ZoneRules chosen = ZoneId == null ? null : ZoneCatalog.Find(ZoneId);
            if (chosen != null) StripDepth = ZoneSelection.DepthFor(chosen.MinDepth);
            m_LastPaint = new float2(float.NaN);
            ResetArea();
            if (mode != Mode.None)
            {
                ToolCoordinator.Activate(this);
                LandUseTool landUse = FindAnyObjectByType<LandUseTool>();
                // A lesson's plan stays, with the zones striped over it (#1998).
                if (landUse != null && landUse.Shown && !LandUseTool.PlanForLesson) landUse.Show(false);
                if (!LandUseTool.PlanForLesson) ShowZoning(true);
            }
            else
            {
                ShowZoning(false);
            }
        }

        /// <summary>Picks the model to build (null: whatever the zone grows) and takes the tool in hand (issue #707).</summary>
        public void PickModel(string assetId)
        {
            ModelId = assetId;
            m_AskedFor = default;
            if (CurrentMode != Mode.Place) SetMode(Mode.Place);
        }

        /// <summary>Whether the chosen model goes on the plot under the pointer, by the zone's rules; asked again when either changes.</summary>
        void LookAtModel(in Plot plot)
        {
            CatalogAsset model = ModelId == null ? null : AssetCatalog.Current.Find(ModelId);
            if (model == null)
            {
                ModelId = null; // its package is not loaded in this game
                m_ModelRefusal = null;
                return;
            }

            if (m_AskedFor == (plot.Key, plot.Zone, ModelId)) return;
            m_AskedFor = (plot.Key, plot.Zone, ModelId);
            m_ModelRefusal = GrowableFit.Text(BuildingPlacement.FitsPlot(plot, AssetCalendar.Now() ?? 0L, MapSession.Current, model));
        }

        /// <summary>Toggles a mode: on, or off when it is already on.</summary>
        public void Toggle(Mode mode, string zoneId = null) => SetMode(IsOn(mode, zoneId) ? Mode.None : mode, zoneId);

        public bool ZoningShown => MapSession.HasMap && TerrainRenderer.Overlay == MapSession.Current.Zoning;

        /// <summary>Shows or hides the zoning over the ground (also used by the zoning map mode).</summary>
        public void ShowZoning(bool shown)
        {
            if (shown && MapSession.HasMap)
            {
                TerrainRenderer.Overlay = MapSession.Current.Zoning;
                TerrainRenderer.OverlayColours = ZoneColour;
            }
            else if (ZoningShown)
            {
                TerrainRenderer.Overlay = null;
            }
        }

        public static Color32 ZoneColour(byte value)
        {
            ZoneRules zone = ZoneCatalog.FromValue(value);
            if (zone == null) return new Color32(0, 0, 0, 0);
            uint rgb = zone.Colour;
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        public string Hint()
        {
            switch (CurrentMode)
            {
                case Mode.Paint:
                    ZoneRules zone = ZoneCatalog.Find(ZoneId);
                    string name = zone != null ? Translations.T(zone.Name) : ZoneId;
                    string rules = zone == null || !zone.AllowsBuildings ? string.Empty
                        // TRANSLATORS: A text in the zoning tool. {0} is a length; {1} is the to string; {2} is a value
                        : "\n" + Translations.T("Up to {0} high, floor area {1}× the plot, {2} of the plot covered.",
                            DisplayUnits.Length(zone.MaxHeight), zone.MaxFloorAreaRatio.ToString("0.##"), (zone.MaxSiteCoverage * 100f).ToString("0") + " %");
                    return (Shape == ZoneShape.Brush
                        // TRANSLATORS: A text in the zoning tool. {0} is a name
                        ? Translations.T("{0}: hold the left button to paint where the land-use plan allows. [ and ] change the brush.", name)
                        : name + ": " + AreaHint()) + rules + SteepNote();
                case Mode.Erase:
                    return Shape == ZoneShape.Brush
                        ? Translations.T("Hold the left button to remove zoning. Buildings stay.")
                        : Translations.T("Remove zoning (buildings stay).") + " " + AreaHint();
                case Mode.Place:
                    if (HoverPlot.HasValue && m_HoverAirport) return Translations.T(GrowableFit.Text(GrowableRefusal.AirportGround));
                    if (HoverPlot.HasValue && m_ModelRefusal != null) return Translations.T(m_ModelRefusal) + SteepNote();
                    return (HoverPlot.HasValue
                        ? Translations.T("Click to start a building on this plot.")   // its size is on the card by the cursor (#463)
                        : Translations.T("Point at a free plot along a road in a zone.")) + SteepNote();
                case Mode.Demolish:
                    return Translations.T("Click a building or building site to demolish it.");
                default:
                    return null;
            }
        }

        /// <summary>Why the free plot under the pointer stays empty when it is too steep (issue #1170), on a line of its own; empty otherwise.</summary>
        string SteepNote()
        {
            if (!m_HoverTooSteep) return string.Empty;
            string slope = (m_HoverSlope * 100f).ToString("0") + " %", max = (m_HoverMaxSlope * 100f).ToString("0") + " %";
            string note = m_HoverUse switch
            {
                // TRANSLATORS: A refusal of the zoning tool on a steep plot (#1170). {0} is the plot's slope, {1} the steepest such buildings take (both percentages)
                BuildingUse.Housing => Translations.T("Too steep for homes: this plot slopes {0}, homes take up to {1}.", slope, max),
                // TRANSLATORS: A refusal of the zoning tool on a steep plot (#1170). {0} is the plot's slope, {1} the steepest such buildings take (both percentages)
                BuildingUse.Shops => Translations.T("Too steep for shops: this plot slopes {0}, shops take up to {1}.", slope, max),
                // TRANSLATORS: A refusal of the zoning tool on a steep plot (#1170). {0} is the plot's slope, {1} the steepest such buildings take (both percentages)
                BuildingUse.Offices => Translations.T("Too steep for offices: this plot slopes {0}, offices take up to {1}.", slope, max),
                // TRANSLATORS: A refusal of the zoning tool on a steep plot (#1170). {0} is the plot's slope, {1} the steepest such buildings take (both percentages)
                BuildingUse.Industry => Translations.T("Too steep for industry: this plot slopes {0}, industry takes up to {1}.", slope, max),
                // TRANSLATORS: A refusal of the zoning tool on a steep plot (#1170). {0} is the plot's slope, {1} the steepest such buildings take (both percentages)
                _ => Translations.T("Too steep for farm buildings: this plot slopes {0}, they take up to {1}.", slope, max),
            };
            return "\n" + note;
        }

        // The main use of each zone value, kept while the zone stays the same (the plots near the pointer are checked every frame).
        static readonly ZoneRules[] s_UseOf = new ZoneRules[256];
        static readonly BuildingUse[] s_Use = new BuildingUse[256];

        /// <summary>The use a zone mostly grows (as the developers weigh it), whose steepest plot decides whether anything grows.</summary>
        static BuildingUse MainUse(byte value, ZoneRules zone)
        {
            if (s_UseOf[value] == zone) return s_Use[value];
            long[] weights = DevelopmentSystem.UseWeights(zone);
            int use = 0;
            for (int u = 1; u < weights.Length; u++) if (weights[u] > weights[use]) use = u;
            s_UseOf[value] = zone;
            s_Use[value] = (BuildingUse)use;
            return (BuildingUse)use;
        }

        /// <summary>
        /// Whether a plot is too steep for what its zone grows (issue #1170):
        /// nothing grows there, and the tool marks it (<see cref="ViewTone.Bad"/>)
        /// and says so on hover. <c>SlopedSite</c> decides by the footprint, so a
        /// plot just over the limit may still take a narrower building.
        /// </summary>
        static bool TooSteep(TerrainMap map, in Plot plot, out float slope, out float max, out BuildingUse use)
        {
            slope = max = 0f;
            use = BuildingUse.Housing;
            ZoneRules zone = ZoneCatalog.FromValue(plot.Zone);
            if (zone == null || !zone.AllowsBuildings) return false;
            use = MainUse(plot.Zone, zone);
            max = SlopedSite.MaxSlope((int)use);
            SlopeSurvey ground = BuildingPlacement.Survey(map, plot.Area);
            slope = ground.Slope;
            return !SlopedSite.Fits(ground, max);
        }

        /// <summary>Esc (the ladder, #465): the drag goes, then the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None || !MapSession.HasMap) return false;
            if (!CancelDrag()) SetMode(Mode.None);
            return true;
        }

        void Update()
        {
            HasHover = false;
            HoverPlot = null;
            m_HoverTooSteep = false;
            m_HoverAirport = false;
            if (CurrentMode == Mode.None || !MapSession.HasMap) return;
            if (!ZoningShown && !LandUseTool.PlanForLesson) ShowZoning(true);

            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (keyboard != null)
            {
                if (Shape == ZoneShape.Strip)
                {
                    if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) StepStripDepth(false);
                    if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) StepStripDepth(true);
                }
                else
                {
                    if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) Radius = math.max(8f, Radius / 1.25f);
                    if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) Radius = math.min(PaintZoneCommand.MaxRadius, Radius * 1.25f);
                }
            }

            if (mouse.rightButton.wasPressedThisFrame) { if (!CancelDrag()) SetMode(Mode.None); return; }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            HasHover = true;
            Hover = hit;

            PlotLayout layout = Plots();
            if (layout != null)
            {
                int index = layout.PlotAt(hit.xz);
                if (index >= 0) HoverPlot = layout.Plots[index];
                bool free = index >= PlotService.OccupiedCount;
                if (CurrentMode == Mode.Place && !free) HoverPlot = null;
                if (CurrentMode == Mode.Place && HoverPlot.HasValue) LookAtModel(HoverPlot.Value);
                if (index >= 0 && free) m_HoverTooSteep = TooSteep(MapSession.Current, layout.Plots[index], out m_HoverSlope, out m_HoverMaxSlope, out m_HoverUse);
            }

            // Inside an airport's grounds nothing grows (#1728), so the noise does not matter there.
            m_HoverAirport = OnAirport(layout, hit.xz);
            if (m_HoverAirport) CostPreview.Show(new CostQuote { Refusal = Translations.T(GrowableFit.Text(GrowableRefusal.AirportGround)) }, Time.frameCount);
            // Homes under aircraft noise (#1435): the zone in hand, or the free plot's a building would start on.
            else if (CurrentMode == Mode.Paint) ShowAircraftNoise(ZoneCatalog.Find(ZoneId), hit.xz);
            else if (CurrentMode == Mode.Place && HoverPlot.HasValue) ShowAircraftNoise(ZoneCatalog.FromValue(HoverPlot.Value.Zone), HoverPlot.Value.Area.Centre);

            switch (CurrentMode)
            {
                case Mode.Paint:
                case Mode.Erase:
                    if (Shape != ZoneShape.Brush)
                    {
                        UpdateArea(mouse, hit.xz);
                        break;
                    }

                    if (mouse.leftButton.isPressed && (float.IsNaN(m_LastPaint.x) || math.distance(m_LastPaint, hit.xz) > Radius * 0.3f))
                    {
                        CommandQueue.Enqueue(new PaintZoneCommand(hit.xz, Radius, CurrentMode == Mode.Paint ? ZoneId : null));
                        m_LastPaint = hit.xz;
                    }

                    if (!mouse.leftButton.isPressed) m_LastPaint = new float2(float.NaN);
                    break;
                case Mode.Place:
                    // The plot's size on the card by the cursor (#463).
                    if (HoverPlot.HasValue) DrawAids.ShowArea(HoverPlot.Value.Frontage, HoverPlot.Value.Depth, Time.frameCount);
                    if (mouse.leftButton.wasPressedThisFrame && HoverPlot.HasValue)
                        CommandQueue.Enqueue(new PlaceBuildingCommand(HoverPlot.Value.Area.Centre, ModelId));
                    break;
                case Mode.Demolish:
                    ShowDemolitionPrice(hit.xz);
                    if (mouse.leftButton.wasPressedThisFrame)
                        CommandQueue.Enqueue(new DemolishBuildingCommand(hit.xz));
                    break;
            }
        }

        /// <summary>The most often the building under the pointer is priced, seconds.</summary>
        const float PriceSeconds = 0.1f;

        float m_PricedAt = float.NegativeInfinity;
        DemolitionQuote m_Demolition;

        /// <summary>What pulling down the building under the pointer costs, on the card by the cursor before the click (issue #1792).</summary>
        void ShowDemolitionPrice(float2 at)
        {
            if (Time.unscaledTime - m_PricedAt >= PriceSeconds)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                if (world == null || !world.IsCreated) return;
                m_PricedAt = Time.unscaledTime;
                m_Demolition = DemolitionCompensation.Quote(world.EntityManager, at, Core.GameSession.IsScenarioEditor);
            }

            if (!m_Demolition.Any || m_Demolition.TotalCents <= 0) return;
            CostPreview.Show(new CostQuote
            {
                CostCents = m_Demolition.TotalCents,
                Note = m_Demolition.NeedsApproval
                    ? Translations.T("A protected building: it goes to a vote")
                    : Translations.T("Its owner is paid what it is worth"),
            }, Time.frameCount);
        }

        static PlotLayout Plots()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated ? null : PlotService.Get(world.EntityManager, MapSession.Current);
        }

        void LateUpdate()
        {
            if (!HasHover || CurrentMode == Mode.None) return;
            TerrainMap map = MapSession.Current;

            if ((CurrentMode == Mode.Paint || CurrentMode == Mode.Erase) && Shape != ZoneShape.Brush)
            {
                DrawArea(map);
            }
            else if (CurrentMode == Mode.Paint || CurrentMode == Mode.Erase)
            {
                m_Ring.Clear();
                m_Ring.AddRing(Hover, Radius, math.max(1f, Radius * 0.04f), 0.6f);
                m_Ring.ToMesh(m_BrushMesh);
                Graphics.RenderMesh(new RenderParams(m_BrushMaterial), m_BrushMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            }

            PlotLayout layout = Plots();
            if (layout == null) return;

            // Outline the plots near the pointer; the one under it in another colour.
            m_Vertices.Clear();
            m_Lines.Clear();
            m_Hovered.Clear();
            m_Steep.Clear();
            IReadOnlyList<Plot> plots = layout.Plots;
            int occupied = PlotService.OccupiedCount;
            for (int i = 0; i < plots.Count; i++)
            {
                Plot p = plots[i];
                if (math.distancesq(p.Area.Centre, Hover.xz) > OutlineRange * OutlineRange) continue;
                bool hovered = HoverPlot.HasValue && HoverPlot.Value.Key == p.Key;
                // Free plots too steep for what their zone grows (issue #1170), or inside an airport's grounds (#1728), are marked: nothing will grow there.
                bool steep = !hovered && i >= occupied && (TooSteep(map, p, out _, out _, out _) || HeldByAirport(p.Area));
                bool unfit = hovered && CurrentMode == Mode.Place && (m_ModelRefusal != null || m_HoverAirport); // the chosen building does not go here (#707)
                AddOutline(map, p.Area, unfit || steep ? m_Steep : hovered ? m_Hovered : m_Lines);
            }

            m_OutlineMesh.Clear();
            m_OutlineMesh.indexFormat = m_Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m_OutlineMesh.SetVertices(m_Vertices);
            m_OutlineMesh.subMeshCount = 3;
            m_OutlineMesh.SetIndices(m_Lines, MeshTopology.Lines, 0, false);
            m_OutlineMesh.SetIndices(m_Hovered, MeshTopology.Lines, 1, false);
            m_OutlineMesh.SetIndices(m_Steep, MeshTopology.Lines, 2, false);
            m_OutlineMesh.RecalculateBounds();
            Graphics.RenderMesh(new RenderParams(m_OutlineMaterial), m_OutlineMesh, 0, Matrix4x4.identity);
            Graphics.RenderMesh(new RenderParams(m_HoverMaterial), m_OutlineMesh, 1, Matrix4x4.identity);
            if (m_Steep.Count > 0) Graphics.RenderMesh(new RenderParams(m_SteepMaterial), m_OutlineMesh, 2, Matrix4x4.identity);
        }

        void AddOutline(TerrainMap map, in Rect2 area, List<int> lines)
        {
            System.Span<float2> corners = stackalloc float2[4];
            area.Corners(corners);
            int start = m_Vertices.Count;
            for (int k = 0; k < 4; k++)
            {
                float2 c = corners[k];
                m_Vertices.Add(new Vector3(c.x, map.HeightAt(c) + 0.5f, c.y));
            }

            for (int k = 0; k < 4; k++)
            {
                lines.Add(start + k);
                lines.Add(start + (k + 1) % 4);
            }
        }
    }
}
