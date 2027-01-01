using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Draws a path freehand (issue #701): hold the button and draw, let go to build. The stroke becomes
    /// smooth pieces (<see cref="FreePaths"/>) shown and priced as it grows, built by one
    /// <see cref="BuildFreePathCommand"/>. Esc or a right click drops the stroke; Esc again leaves the tool.
    /// </summary>
    public sealed class FreePathTool : MonoBehaviour
    {
        /// <summary>How often a growing stroke is planned on the ground and priced again, seconds.</summary>
        const float PlanEvery = 0.4f;

        public bool Active { get; private set; }

        /// <summary>True while the stroke is being drawn.</summary>
        public bool Drawing { get; private set; }

        /// <summary>The path it lays, by preset id.</summary>
        public static string PresetId { get; private set; } = RoadPresets.Footpath;

        /// <summary>It passes over every road and railway it crosses (#1765), not only those it cannot meet on the level.</summary>
        public static bool Over;

        /// <summary>The design and piers of its bridges.</summary>
        public static BridgeAsk Bridges;

        /// <summary>The longest stretch of the path being drawn that no pier may stand in, metres, and whether it is straight there.</summary>
        public float Gap { get; private set; }
        public bool GapStraight { get; private set; } = true;

        /// <summary>Metres of it that are raised, ramps included, and the longest span and its design.</summary>
        float m_Raised;
        BridgeSpan m_Main;

        List<FreePathRoad> m_Roads = new List<FreePathRoad>();
        readonly List<float2> m_Trail = new List<float2>();
        List<Bezier3> m_Pieces = new List<Bezier3>();
        string m_Reason;
        long m_Cents;

        /// <summary>The wood the path fells, on the card (#1823), and the stands that need the state's permit first, or null.</summary>
        string m_WoodNote;
        float2[] m_NeedPermit;
        float m_PlannedAt;
        bool m_Unplanned;
        float2? m_Hover;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(2);
        Material m_Ok, m_No;

        /// <summary>The path it lays, for this game's traffic side.</summary>
        public static CrossSection Section =>
            (GameSetup.Current != null ? RoadPresets.Get(PresetId, GameSetup.Current.TrafficSides.Road) : RoadPresets.Get(PresetId)) ?? RoadPresets.Get(RoadPresets.Footpath);

        void Awake()
        {
            m_Mesh = new Mesh { name = "Free path preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
        }

        void OnDestroy() => Destroy(m_Mesh);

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
            Drop();
            if (active) ToolCoordinator.Activate(this);
        }

        /// <summary>Takes up the tool with this path.</summary>
        public void Pick(string presetId)
        {
            if (!BuildFreePathCommand.Takes(RoadPresets.Get(presetId))) return;
            PresetId = presetId;
            Drop();
            SetActive(true);
        }

        void Drop()
        {
            Drawing = false;
            m_Trail.Clear();
            m_Pieces.Clear();
            m_Roads.Clear();
            m_Raised = Gap = 0f;
            m_Main = default;
            m_Reason = null;
            m_Cents = 0;
        }

        bool StepBack()
        {
            if (!Active) return false;
            if (Drawing) Drop();
            else SetActive(false);
            return true;
        }

        /// <summary>What to do now, for the hint line.</summary>
        public string Hint() => Drawing
            // TRANSLATORS: Hint of the free path tool while drawing. {0} is a distance with its unit: the path's length so far
            ? Translations.T("{0}. Let go to build the path.", DisplayUnits.Length(FreePaths.LengthOf(m_Pieces))) + (m_Raised <= 0f || m_Main.Length <= 0f ? string.Empty
                // TRANSLATORS: Added to the hint of the free path tool while the path being drawn crosses something on a bridge. {0} is the length of the bridge with its ramps; {1} the design with the longest span, such as "Arch"; {2} that span, a length
                : " " + Translations.T("{0} of it on a bridge and its ramps ({1}, spans up to {2}).", DisplayUnits.Length(m_Raised), BuildProblemText.BridgeFormName(m_Main.Type, m_Main.Form),
                    DisplayUnits.Length(m_Main.Length)))
            // TRANSLATORS: Hint of the free path tool (#701). {0} is a distance with its unit: the longest path
            : Translations.T("Hold the mouse button and draw the path, up to {0}.", DisplayUnits.Length(FreePaths.MaxLength));

        void Update()
        {
            m_Hover = null;
            Mouse mouse = Mouse.current;
            if (!Active || mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame && Drawing)
            {
                Drop();
                return;
            }

            Vector2 pointer = mouse.position.ReadValue();
            bool onMap = PathTool.TryGround(pointer, out float3 ground);
            if (onMap && !ToolCoordinator.IsOverPanel(pointer)) m_Hover = ground.xz;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            if (!Drawing)
            {
                if (!mouse.leftButton.wasPressedThisFrame || !m_Hover.HasValue) return;
                Drop();
                Drawing = true;
                FreePaths.Extend(m_Trail, ground.xz);
                return;
            }

            if (onMap && FreePaths.Extend(m_Trail, ground.xz))
            {
                m_Pieces = FreePaths.Fit(m_Trail);
                m_Unplanned = true;
            }

            bool letGo = !mouse.leftButton.isPressed;
            if (m_Unplanned && (letGo || Time.unscaledTime - m_PlannedAt > PlanEvery)) Plan(world.EntityManager);
            if (m_Pieces.Count > 0)
            {
                var quote = new CostQuote();
                if (m_Reason != null) quote.Refusal = m_Reason;
                else (quote.CostCents, quote.Note) = (m_Cents, m_WoodNote);
                if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
            }

            if (!letGo) return;
            if (m_Pieces.Count > 0 && m_Reason == null) SentCommands.Send(new BuildFreePathCommand(m_Pieces.ToArray(), Section, GameSession.TerraformContext, Over, Bridges));
            else if (m_Reason != null)
            {
                SentCommands.Tell(m_Reason);
                if (m_NeedPermit != null) StateAsks.OfferFelling(this, m_NeedPermit); // the button by the hint asks for it (#1823)
            }

            Drop();
        }

        /// <summary>The stroke planned on the ground: the first reason a piece cannot be built, or the price of them all.</summary>
        void Plan(EntityManager em)
        {
            m_Unplanned = false;
            m_PlannedAt = Time.unscaledTime;
            m_Reason = null;
            m_Cents = 0;
            m_Raised = Gap = 0f;
            m_Main = default;
            m_Roads.Clear();
            m_WoodNote = null;
            m_NeedPermit = null;
            CrossSection section = Section;
            var wood = new List<Core.Forestry.ForestStands.Felling>();
            foreach (Bezier3 piece in m_Pieces)
            {
                if (BuildRoadCommand.OnMap(piece)) continue;
                m_Reason = Translations.T("The road runs off the map.");
                return;
            }

            m_Roads = RoadNetworkEditor.PlanFreePath(em, m_Pieces, section, Bridges, Over, GameSession.TerraformContext, out m_Reason);
            if (m_Reason != null) return;
            foreach (FreePathRoad road in m_Roads)
            {
                Bezier3 piece = road.Curve;
                if (BuildRoadCommand.BridgeRefusal(em, piece, GameSession.TerraformContext == TerraformContext.ScenarioEditor) is string locked)
                {
                    m_Reason = Translations.T(locked);
                    return;
                }

                RoadPlan plan = RoadNetworkEditor.Plan(em, piece, section, road.Vertical, GameSession.TerraformContext, shape: road.Shape);
                if (road.Vertical != RoadVerticalMode.FollowTerrain) m_Raised += piece.Length();
                foreach (BridgeDesign design in plan.Bridges)
                {
                    if (design.LongestGap > Gap) (Gap, GapStraight) = (design.LongestGap, design.GapStraight);
                    foreach (BridgeStructure s in design.Structures)
                    {
                        foreach (BridgeSpan span in s.Spans) if (span.Length > m_Main.Length) m_Main = span;
                    }
                }

                if (!plan.Valid)
                {
                    m_Reason = RoadPlanText.Why(plan, section);
                    return;
                }

                if (GameSession.TerraformContext == TerraformContext.ScenarioEditor) continue;
                m_Cents += RoadBills.StreetCents(plan, section, piece);
                if (RoadCosts.OwnerOf(section) == Core.Transport.TransportOwner.Municipal) wood.Add(plan.Wood);
            }

            // The whole path is one work (#1823): its wood is part of the price, and needs the state's permit above a hectare.
            m_Cents = math.max(0L, m_Cents - Simulation.Zoning.WoodlandWorks.SharedCents(wood));
            m_WoodNote = Simulation.Zoning.WoodlandWorks.Note(Simulation.Zoning.WoodlandWorks.Together(wood));
            if (FellingPermit.Refusal(Core.Politics.GovernanceSession.LocalPlayer, wood.ToArray()) is string permit)
            {
                m_Reason = Translations.T(permit);
                m_NeedPermit = FellingPermit.Stands(wood.ToArray());
            }
        }

        void LateUpdate()
        {
            if (!Active) return;
            m_Builder.Clear();
            float half = math.max(1f, Section.HalfWidth);
            int bucket = m_Reason == null ? 0 : 1;
            foreach (FreePathRoad road in Shown())
            {
                Bezier3 piece = road.Curve;
                int steps = math.max(2, (int)math.ceil(piece.Length() / 3f));
                float3 last = Lifted(road, piece.A, 0f);
                for (int i = 1; i <= steps; i++)
                {
                    float3 next = Lifted(road, piece.Position(i / (float)steps), i / (float)steps);
                    m_Builder.AddRibbon(bucket, last, next, half, 0.5f);
                    last = next;
                }
            }

            if (m_Pieces.Count == 0)
            {
                for (int i = 1; i < m_Trail.Count; i++) m_Builder.AddRibbon(0, At(m_Trail[i - 1]), At(m_Trail[i]), half, 0.5f);
            }

            if (m_Hover.HasValue) m_Builder.AddDisc(bucket, At(m_Hover.Value), half * 1.3f, 0.8f);
            m_Builder.ToMesh(m_Mesh);
            for (int i = 0; i < 2; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(i == 0 ? m_Ok : m_No) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        /// <summary>The path as it would be built, or as drawn while it is not planned yet or cannot be.</summary>
        IEnumerable<FreePathRoad> Shown()
        {
            if (m_Roads.Count > 0 && !m_Unplanned) return m_Roads;
            var drawn = new List<FreePathRoad>(m_Pieces.Count);
            foreach (Bezier3 piece in m_Pieces) drawn.Add(new FreePathRoad { Curve = piece });
            return drawn;
        }

        /// <summary>A point of a piece at the height it will have: on the ground (as the ribbon lies), or on its slope.</summary>
        static float3 Lifted(in FreePathRoad road, float3 p, float t)
        {
            if (road.Shape.StartLevel is float from && road.Shape.EndLevel is float to) p.y = math.lerp(from, to, t);
            return p;
        }

        static float3 At(float2 p) => new float3(p.x, 0f, p.y);

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => (PresetId, Over, Bridges) = (RoadPresets.Footpath, false, default);
    }
}
