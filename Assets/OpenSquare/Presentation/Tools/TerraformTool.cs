using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Reshapes the ground by painting layer 1. Hold the left button to keep
    /// applying the brush. Free in the scenario editor; in a game every stroke
    /// is priced per cubic metre and the running total is shown.
    ///
    /// The brush works at the resolution its size calls for (issue #130): a
    /// small one shapes the detail layer at 4, 2 or 1 m
    /// (<see cref="TerrainDetail.SpacingForBrush"/>), a large one layer 1 on
    /// the map's own cells. Restore clears both.
    ///
    /// Keys: 4 raise, 5 lower, 6 flatten (to the height where the stroke
    /// started), 7 smooth, 8 restore the original ground; [ and ] brush size;
    /// in a game started with <c>-oseditor</c>, F9 switches between scenario
    /// editor and game pricing (issue #1809).
    ///
    /// Two more from the toolbar's terraforming menu (issue #699): an even
    /// slope between two clicks (<see cref="TerraformSlopeCommand"/>; the brush
    /// size is the strip's half width) and the brush levelling to a typed
    /// height.
    /// </summary>
    public sealed class TerraformTool : MonoBehaviour
    {
        const float ApplicationsPerSecond = 10f;
        const float MinRadius = 16f;
        const float MaxRadius = TerraformCommand.MaxRadius;

        /// <summary>How the ground is being shaped: painted with the brush, an even slope between two clicks, or the brush levelling to a typed height (issue #699).</summary>
        public enum GroundMode
        {
            Brush,
            Slope,
            Level,
        }

        bool m_Active;
        GroundMode m_Mode;
        TerraformOperation m_Operation = TerraformOperation.Raise;
        float? m_LevelHeight;
        float2? m_SlopeStart;
        float2 m_EstimatedEnd;
        float m_NextEstimate;
        float m_Radius = 48f;
        float m_Strength = 1f;

        bool m_HasHover;
        float3 m_Hover;
        float m_FlattenTarget;
        bool m_Held;
        readonly GroundStroke m_Stroke = new GroundStroke();

        /// <summary>The button is down and its stroke has begun; and that stroke's number (<see cref="RelayStrokes"/>), the last one's until the next begins.</summary>
        bool m_Down;
        int m_StrokeNumber;
        float m_NextApplication;
        TerraformResult m_Estimate;

        /// <summary>What stands in the way where the pointer is (issue #1808), asked a few times a second: null while nothing was asked.</summary>
        GroundVerdict m_Verdict;
        float m_NextVerdict;
        bool m_Around;

        /// <summary>The game was started with <c>-oseditor</c>: only then does F9 switch editor pricing (#1809). Not a player's key, so not in the key map.</summary>
        bool m_EditorSwitch;

        Mesh m_BrushMesh;
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder();
        Material m_BrushMaterial;
        Material m_RefusedMaterial;

        void Awake()
        {
            m_BrushMesh = new Mesh { name = "Terraform Brush" };
            m_BrushMesh.MarkDynamic();
            m_BrushMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_RefusedMaterial = ViewColours.Unlit(ViewTone.Invalid);
            // Only switches the editor on: the start menu's Scenario editor, or a loaded save, may already have.
            m_EditorSwitch = DevCommandLineHas("-oseditor");
            if (m_EditorSwitch) GameSession.IsScenarioEditor = true;
        }

        static bool DevCommandLineHas(string flag) => Debugging.DevCommandLine.Has(flag);

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            ApplyCommandsSystem.Applied += OnApplied;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            ToolCoordinator.Activated -= OnToolActivated;
            ApplyCommandsSystem.Applied -= OnApplied;
            EscLadder.Leave(this);
        }
        void OnDestroy() => Destroy(m_BrushMesh);

        void OnToolActivated(object tool)
        {
            if (tool != (object)this)
            {
                Deactivate();
            }
        }

        /// <summary>Counts what the player's own strokes really moved (issue #1810).</summary>
        void OnApplied(ISimCommand command, int issuer, bool applied)
        {
            if (applied && m_Active && command is TerraformCommand { Result: { Applied: true } r } && issuer == Core.Politics.GovernanceSession.LocalPlayer)
            {
                m_Stroke.Add(r.Cut, r.Fill, r.Cost);
            }
        }

        /// <summary>Why the ground may not be moved where the pointer is (English, marked), or null.</summary>
        public string Refusal => m_HasHover ? m_Verdict?.Reason : null;

        /// <summary>Asks what stands in the way and what the brush would move and cost: a few times a second, or <paramref name="now"/> before a step is sent.</summary>
        void Ask(TerrainMap map, bool now, float2? slopeFrom = null)
        {
            if (!now && Time.unscaledTime < m_NextVerdict) return;
            m_NextVerdict = Time.unscaledTime + 0.2f;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                m_Verdict = null;
                return;
            }

            StandingOnGround.Asked asked = slopeFrom is float2 from
                ? StandingOnGround.Slope(world.EntityManager, map, from, m_Hover.xz, m_Radius)
                : StandingOnGround.Brush(world.EntityManager, map, Brush());
            m_Verdict = asked.Verdict;
            m_Around = asked.Around;
            // Priced for the ground that really moves, around the plots there.
            if (slopeFrom == null) m_Estimate = Terraformer.Estimate(map, Brush(), GameSession.TerraformContext, asked.Spared);
            double earth = m_Estimate.Cost;
            m_SecondCost = GroundStroke.PerSecond(earth, ApplicationsPerSecond);
            if (GameSession.TerraformContext != TerraformContext.Game) return;

            // And the roads, tracks and poles that go along, each once in a stroke (issue #1808).
            RelayWork Stroke() => slopeFrom == null ? RelayStrokes.Of(world.EntityManager, Core.Politics.GovernanceSession.LocalPlayer, m_Down ? m_StrokeNumber : 0, Tick(world.EntityManager)) : null;
            m_Estimate = m_Estimate.WithRelay(asked.RelayCents(world.EntityManager, Stroke()));
            if (slopeFrom == null) m_SecondCost += asked.RelayCents(world.EntityManager, Stroke(), ApplicationsPerSecond) / 100.0;
        }

        int NextStroke()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated ? m_StrokeNumber + 1 : RelayStrokes.Next(world.EntityManager, Core.Politics.GovernanceSession.LocalPlayer, m_StrokeNumber);
        }

        static ulong Tick(Unity.Entities.EntityManager em)
        {
            using Unity.Entities.EntityQuery q = em.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.Tick : 0;
        }

        double m_SecondCost;

        /// <summary>Whether the brush leaves plots under it as they are (issue #1808).</summary>
        public bool Around => m_HasHover && m_Around && m_Mode != GroundMode.Slope;

        /// <summary>What the stroke has moved and cost so far; the last one's until the next begins.</summary>
        public GroundStroke Stroke => m_Stroke;

        /// <summary>What a second of the button held costs here, in currency units.</summary>
        public double CostPerSecond => m_SecondCost;

        public bool IsActive => m_Active;
        public float Radius => m_Radius;

        /// <summary>Volume and cost of one application of the brush where the pointer is.</summary>
        public TerraformResult Estimate => m_Estimate;

        public bool HasHover => m_HasHover;

        /// <summary>
        /// Whole metres between the samples the brush shapes, for the panel: 4, 2 or 1 for detail, 0 for the
        /// map's own cells (a brush never goes below 1 m). The brush itself carries <see cref="DetailHalves"/>.
        /// </summary>
        public int DetailSpacing => DetailHalves / TerrainDetail.HalvesPerMetre;

        /// <summary>The brush's detail spacing in half-metres (issue #1083, the detail layer's unit): 8, 4 or 2, or 0.</summary>
        public int DetailHalves => MapSession.HasMap ? MapSession.Current.Detail.SpacingForBrush(m_Radius) : 0;
        public TerraformOperation Operation => m_Operation;

        public void Deactivate()
        {
            m_Active = false;
            m_SlopeStart = null;
        }

        public GroundMode Mode => m_Mode;

        /// <summary>The height the level tool takes the ground to, metres; null until one is typed.</summary>
        public float? LevelHeight
        {
            get => m_LevelHeight;
            set => m_LevelHeight = value;
        }

        /// <summary>The slope's first point once clicked.</summary>
        public float2? SlopeStart => m_SlopeStart;

        /// <summary>The ground under the pointer, while <see cref="HasHover"/>.</summary>
        public float3 Hover => m_Hover;

        /// <summary>Takes up the slope tool: click one end, then the other.</summary>
        public void SelectSlope() => Take(GroundMode.Slope);

        /// <summary>Takes up the brush that levels the ground to <see cref="LevelHeight"/>.</summary>
        public void SelectLevel() => Take(GroundMode.Level);

        void Take(GroundMode mode)
        {
            if (!IsUnlocked())
            {
                return;
            }

            m_Mode = mode;
            m_SlopeStart = null;
            m_Estimate = default;
            m_Active = true;
            ToolCoordinator.Activate(this);
        }

        /// <summary>One step bigger or smaller brush, as the ] and [ keys (the toolbar's terraforming menu uses it too).</summary>
        public void ResizeBrush(bool larger) =>
            m_Radius = larger ? math.min(MaxRadius, m_Radius * 1.25f) : math.max(MinRadius, m_Radius / 1.25f);

        /// <summary>False when a scenario keeps terraforming locked (see Core.Rules.Features.Terraform).</summary>
        public static bool IsUnlocked()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            return world == null || !world.IsCreated ||
                   OpenSquare.Core.Rules.RulesStateAccess.IsUnlocked(world.EntityManager, OpenSquare.Core.Rules.Features.Terraform);
        }

        public void Select(TerraformOperation operation)
        {
            if (!IsUnlocked())
            {
                return;
            }

            m_Mode = GroundMode.Brush;
            m_SlopeStart = null;
            m_Operation = operation;
            m_Active = true;
            ToolCoordinator.Activate(this);
        }

        /// <summary>Esc (the ladder, #465): the brush is put down.</summary>
        bool StepBack()
        {
            if (!m_Active) return false;
            Deactivate();
            return true;
        }

        void Update()
        {
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.isPressed) m_Down = false;
            if (keyboard == null || mouse == null)
            {
                return;
            }

            if (KeyInput.Pressed(KeyIds.TerrainRaise, keyboard)) Select(TerraformOperation.Raise);
            if (KeyInput.Pressed(KeyIds.TerrainLower, keyboard)) Select(TerraformOperation.Lower);
            if (KeyInput.Pressed(KeyIds.TerrainFlatten, keyboard)) Select(TerraformOperation.Flatten);
            if (KeyInput.Pressed(KeyIds.TerrainSmooth, keyboard)) Select(TerraformOperation.Smooth);
            if (KeyInput.Pressed(KeyIds.TerrainRestore, keyboard)) Select(TerraformOperation.Restore);
            if (m_EditorSwitch && !ToolCoordinator.MenuOpen && keyboard.f9Key.wasPressedThisFrame) CommandQueue.Enqueue(new SwitchEditorPricingCommand(!GameSession.IsScenarioEditor));

            m_HasHover = false;
            if (!m_Active || !MapSession.HasMap)
            {
                return;
            }

            if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) ResizeBrush(false);
            if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) ResizeBrush(true);

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer))
            {
                return;
            }

            Ray ray = camera.ScreenPointToRay(pointer);
            TerrainMap map = MapSession.Current;
            if (!map.Raycast(ray.origin, ray.direction, camera.farClipPlane, out m_Hover))
            {
                return;
            }

            m_HasHover = true;
            if (m_Mode == GroundMode.Slope)
            {
                UpdateSlope(map, mouse);
                return;
            }

            // Nothing moves until a height is typed.
            if (m_Mode == GroundMode.Level && m_LevelHeight == null)
            {
                m_Estimate = default;
                m_SecondCost = 0.0;
                m_Verdict = null;
                m_Around = false;
                return;
            }

            // Before the button goes down the price is for flattening to the ground under the pointer, as a click would (issue #1810).
            m_Held = m_Down;
            m_FlattenTarget = GroundStroke.FlattenTo(m_Held, m_FlattenTarget, m_Hover.y);

            if (mouse.leftButton.isPressed && !m_Down)
            {
                m_Down = true;
                m_StrokeNumber = NextStroke();
                m_Stroke.Begin();
                m_NextApplication = 0f;
            }

            bool step = mouse.leftButton.isPressed && Time.unscaledTime >= m_NextApplication;
            Ask(map, step);
            if (step)
            {
                m_NextApplication = Time.unscaledTime + 1f / ApplicationsPerSecond;
                if (m_Verdict != null && !m_Verdict.Allowed) return; // the hint says why, once, not ten times a second
                CommandQueue.Enqueue(new TerraformCommand(Brush(), GameSession.TerraformContext, stroke: m_StrokeNumber));
            }
        }

        /// <summary>The slope's two clicks. The right button forgets the first.</summary>
        void UpdateSlope(TerrainMap map, Mouse mouse)
        {
            if (mouse.rightButton.wasPressedThisFrame) m_SlopeStart = null;
            if (m_SlopeStart is not float2 start)
            {
                m_Estimate = default;
                m_Verdict = null;
                if (mouse.leftButton.wasPressedThisFrame)
                {
                    m_SlopeStart = m_Hover.xz;
                    m_NextEstimate = 0f;
                }

                return;
            }

            float2 end = m_Hover.xz;
            float length = math.distance(start, end);
            bool valid = length >= SlopeRun.MinLength && length <= SlopeRun.MaxLength;
            if (!valid)
            {
                m_Estimate = default;
                m_Verdict = null;
                return;
            }

            // A long strip is a lot of samples: priced a few times a second, not every frame.
            if (Time.unscaledTime >= m_NextEstimate && (m_NextEstimate == 0f || math.distance(end, m_EstimatedEnd) > 1f))
            {
                m_NextEstimate = Time.unscaledTime + 0.2f;
                m_EstimatedEnd = end;
                m_Estimate = Terraformer.GradeSlope(map, start, end, m_Radius, GameSession.TerraformContext, apply: false);
                Ask(map, true, start);
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                CommandQueue.Enqueue(new TerraformSlopeCommand(start, end, m_Radius, GameSession.TerraformContext));
                m_SlopeStart = null;
            }
        }

        TerraformBrush Brush()
        {
            bool level = m_Mode == GroundMode.Level;
            TerraformOperation operation = level ? TerraformOperation.Flatten : m_Operation;
            return new TerraformBrush
            {
                Centre = m_Hover.xz,
                Radius = m_Radius,
                Operation = operation,
                TargetHeight = level ? m_LevelHeight ?? m_Hover.y : m_FlattenTarget,
                DetailSpacing = DetailHalves,
                // Metres per application for raise and lower; a fraction for the others.
                Strength = operation == TerraformOperation.Raise || operation == TerraformOperation.Lower
                    ? m_Strength * 0.5f
                    : 0.35f,
            };
        }

        /// <summary>The card by the cursor: why the ground may not be moved here, else the price (free in the scenario editor, so none).</summary>
        void ShowPrice()
        {
            CostQuote quote = default;
            if (Refusal is string reason) quote.Refusal = Translations.T(reason);
            else if (GameSession.TerraformContext == TerraformContext.Game)
            {
                quote = GroundStroke.Quote(m_Estimate.Cost, m_Estimate.Relay, m_Mode == GroundMode.Slope ? 0.0 : m_SecondCost, m_Down ? m_Stroke : null);
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        void LateUpdate()
        {
            if (!m_HasHover)
            {
                return;
            }

            ShowPrice();

            m_Builder.Clear();
            m_Builder.AddRing(m_Hover, m_Radius, math.max(1.5f, m_Radius * 0.03f), 0.6f);
            m_Builder.AddRing(m_Hover, m_Radius * 0.5f, math.max(0.8f, m_Radius * 0.015f), 0.6f);
            if (m_Mode == GroundMode.Slope && m_SlopeStart is float2 start)
            {
                // The strip: the first end's ring, and a mark every half width or so along the line.
                float length = math.distance(start, m_Hover.xz);
                m_Builder.AddRing(new float3(start.x, 0f, start.y), m_Radius, math.max(1.5f, m_Radius * 0.03f), 0.6f);
                int marks = math.min(200, (int)(length / math.max(m_Radius, 16f)));
                for (int k = 1; k <= marks; k++)
                {
                    float2 p = math.lerp(start, m_Hover.xz, k / (float)(marks + 1));
                    m_Builder.AddRing(new float3(p.x, 0f, p.y), math.max(2f, m_Radius * 0.12f), 1.5f, 0.6f);
                }
            }

            // Refused: the brush in the colour of what cannot be built, and a ring round each thing in the way (issue #1808).
            bool refused = m_Verdict != null && !m_Verdict.Allowed;
            if (refused)
            {
                foreach (StandingThing thing in m_Verdict.Things) m_Builder.AddRing(new float3(thing.X, 0f, thing.Z), thing.RadiusM + 2f, 1.5f, 0.6f);
            }

            m_Builder.ToMesh(m_BrushMesh);
            var renderParams = new RenderParams(refused ? m_RefusedMaterial : m_BrushMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, m_BrushMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
