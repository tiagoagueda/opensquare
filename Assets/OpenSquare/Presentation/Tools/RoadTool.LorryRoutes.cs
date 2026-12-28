using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Painting lorry routes (issue #736; docs/ROADS.md, "Lorry routes"): the left button gives
    /// every road the brush takes <see cref="LorryOrder"/> (<see cref="SetLorryRoutesCommand"/>);
    /// the roads it would change are drawn under the ring, over the lorry map
    /// (<c>LorryMapView</c>). [ and ] size the brush.
    /// </summary>
    public sealed partial class RoadTool
    {
        const float DefaultLorryRadius = 15f;

        /// <summary>What the brush paints: a lorry route until changed; <see cref="LorryBan.None"/> takes orders away.</summary>
        public static LorryBan LorryOrder { get; set; } = LorryBan.Route;

        /// <summary>The lorry brush is in hand: the lorry map shows with it.</summary>
        public static bool PaintingLorryRoutes => s_Instance != null && s_Instance.isActiveAndEnabled && s_Instance.m_Mode == Mode.LorryRoutes;

        static float LorryRadius { get; set; } = DefaultLorryRadius;

        readonly List<Entity> m_LorryRoads = new List<Entity>();
        float2 m_LorryPainted = new float2(float.NaN);
        (int2 at, float radius, LorryBan ban, uint roads, uint orders) m_LorryKey;
        int m_LorryKept;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLorryRoutes()
        {
            LorryOrder = LorryBan.Route;
            LorryRadius = DefaultLorryRadius;
        }

        void UpdateLorryRoutes(EntityManager em, float3 ground, Mouse mouse, Keyboard keyboard)
        {
            if (!ToolCoordinator.TextInputActive)
            {
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) LorryRadius = math.max(SpeedZones.MinRadius, LorryRadius / 1.25f);
                if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) LorryRadius = math.min(SpeedZones.MaxRadius, LorryRadius * 1.25f);
            }

            m_Hover = ground;
            if (!MapSession.HasMap) return;
            m_Hover.y = MapSession.GroundHeight(ground.x, ground.z);

            if (mouse.leftButton.isPressed &&
                (mouse.leftButton.wasPressedThisFrame || float.IsNaN(m_LorryPainted.x) || math.distance(m_LorryPainted, ground.xz) > LorryRadius * 0.3f))
            {
                CommandQueue.Enqueue(new SetLorryRoutesCommand(ground.xz, LorryRadius, LorryOrder));
                m_LorryPainted = ground.xz;
            }

            if (!mouse.leftButton.isPressed) m_LorryPainted = new float2(float.NaN);

            // The preview again only when the pointer, the brush, the roads or their orders change.
            var key = (new int2(math.round(ground.xz / 2f)), LorryRadius, LorryOrder, RoadNetworkEditor.GetVersion(em), MapSession.Current.LorryBans.Revision);
            if (!key.Equals(m_LorryKey))
            {
                m_LorryKey = key;
                SetLorryRoutesCommand.Find(em, ground.xz, LorryRadius, LorryOrder, m_LorryRoads, out m_LorryKept);
            }
        }

        string LorryRoutesHint()
        {
            string what = LorryOrder switch
            {
                LorryBan.Route => Translations.T("Hold the left button to mark lorry routes. Once the town has one, its other streets and collectors take lorries for access only. [ and ] change the brush."),
                LorryBan.ExceptAccess => Translations.T("Hold the left button to close roads to through lorries. [ and ] change the brush."),
                LorryBan.All => Translations.T("Hold the left button to close roads to all lorries: vans serve them. [ and ] change the brush."),
                _ => Translations.T("Hold the left button to take lorry orders off roads. [ and ] change the brush."),
            };
            if (!m_HasHover) return what;
            // TRANSLATORS: A text in the road tool. {0} is the count
            what += "\n" + Translations.T("{0} roads under the brush change.", m_LorryRoads.Count);
            if (m_LorryKept > 0) what += " " + Translations.T("The state's roads stay open to lorries.");
            return what;
        }

        void DrawLorryRoutes()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            m_Builder.Clear();
            foreach (Entity segment in m_LorryRoads)
            {
                if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                StreetStrips.Lay(m_Builder, em, segment, s, SegmentCrossSection.HalfWidth(em, segment), PreviewY + 0.5f); // over the lorry map's strips
            }

            m_Builder.AddRing(m_Hover, LorryRadius, math.max(1f, LorryRadius * 0.04f), PreviewY + 0.52f);
            m_Builder.ToMesh(m_PreviewMesh);
            var parameters = new RenderParams(m_ValidMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(parameters, m_PreviewMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
