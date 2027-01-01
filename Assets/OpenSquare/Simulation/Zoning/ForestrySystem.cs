using System;
using OpenSquare.Core;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Economy;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>The forest stands of the map open now (issue #311; <see cref="ForestStands"/>). Main thread.</summary>
    public static class ForestrySession
    {
        static ForestStands s_Stands;
        static TerrainMap s_Map;

        /// <summary>The stands of the map open now, made empty (not yet laid out) for a new map; null with no map.</summary>
        public static ForestStands Current
        {
            get
            {
                if (!MapSession.HasMap) return null;
                TerrainMap map = MapSession.Current;
                NumberLayer extent = GreenCover.TreeCover(map.NumberLayers);
                if (s_Stands == null || s_Map != map || !s_Stands.Covers(extent.OriginX, extent.OriginZ, extent.Width, extent.Length))
                {
                    s_Stands = new ForestStands(extent.OriginX, extent.OriginZ, extent.Width, extent.Length);
                    s_Map = map;
                }

                return s_Stands;
            }
        }

        /// <summary>The stands read from a save, for the map open now (null: lay them out afresh).</summary>
        public static void Set(ForestStands stands)
        {
            s_Stands = stands;
            s_Map = MapSession.HasMap ? MapSession.Current : null;
        }

        public static void Reset() => Set(null);

        /// <summary>
        /// Brings the stands in line with the plan, the soil and the trees placed by hand. In the scenario editor
        /// (<paramref name="editor"/>) land newly natural gets a grown wood, and one painted over goes again (issue #1823).
        /// </summary>
        public static void Sync(EntityManager em, bool editor)
        {
            ForestStands stands = Current;
            if (stands == null) return;
            TerrainMap map = MapSession.Current;
            CategoryLayer plan = map.LandUsePlan;
            NumberLayer soil = SoilFertilitySession.Layer(map);
            float half = ForestStands.CellMetres * 0.5f;
            CategoryLayer cover = map.CoverForTrees; // no stands on beaches and dunes (#1628), an invented map's salt and fresh lava (#1651) or real grassland (#1824)
            Func<float, float, float> fertility = null;
            if (soil != null) fertility = (x, z) => soil.Mean(new LayerArea(x - half, z - half, x + half, z + half));
            stands.Sync((x, z) => TerrainMap.StandPlanAt(plan, cover, new float2(x, z), editor), fertility, SkySession.Climate, stands.PaintedWoods(PaintedTrees(em)), grown: editor);
        }

        /// <summary>
        /// After the scenario editor changed the plan: the stands follow at once, so what it paints is a grown wood
        /// whatever happens next. Nothing before they are laid out, when every wood comes grown anyway.
        /// </summary>
        public static void PlanEdited(EntityManager em)
        {
            if (Current?.Seeded == true) Sync(em, editor: true);
        }

        /// <summary>Where every tree placed by hand stands (painted with the forest brush or one by one), for the painted woods (issue #698).</summary>
        static System.Collections.Generic.IEnumerable<(float x, float z)> PaintedTrees(EntityManager em)
        {
            var trees = new System.Collections.Generic.List<(float x, float z)>();
            OpenSquare.Core.Assets.AssetCatalog catalog = OpenSquare.Core.Assets.AssetCatalog.Current;
            if (catalog == null) return trees;
            foreach (OpenSquare.Simulation.Assets.PlacedAsset a in OpenSquare.Simulation.Assets.PlacedAssets.All(em))
            {
                if (OpenSquare.Core.Assets.LivingMotion.SwaysAsTree(catalog.Find(a.AssetKey)?.Definition)) trees.Add((a.Position.x, a.Position.y));
            }

            return trees;
        }

        /// <summary>
        /// Quality of life a household at <paramref name="home"/> loses to natural woodland cleared with the state's permit
        /// that is still regrowing near it (M13 wave 2; <see cref="WoodlandClearing.QualityPenalty"/>, the ruleset's
        /// <c>road_costs.woodland.wellbeing</c>): a few points at most, fading as the woods regrow.
        /// </summary>
        public static int QualityPenaltyAt(Unity.Mathematics.float3 home) =>
            s_Stands == null || s_Stands.ScarCount == 0
                ? 0
                : WoodlandClearing.QualityPenalty(s_Stands, home.x, home.z, OpenSquare.Core.Roads.RoadCostRules.Current.WoodlandWellbeingPoints);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Stands = null;
            s_Map = null;
        }
    }

    /// <summary>
    /// Vegetation growth and forestry (issue #311; docs/design/FORESTRY.md).
    /// Each day: the stands follow the land-use plan when it changed (woods on
    /// natural land, reserves on protected land; land newly left to nature
    /// regrows from bare ground, and a wood on land planned for something else
    /// stays), what is built is taken off them (<see cref="WoodlandWorks"/>), and every 30 days the trees grow by the soil
    /// under them. Forestry firms fell the mature stands within reach of their
    /// yard and replant them, through the economy's natural resources
    /// (<see cref="ForestResources"/>, hooked up by <c>FirmSitesHookupSystem</c>);
    /// the tree cover layer follows the stands (<c>GreenCoverSession</c>).
    /// Saved by <see cref="ForestrySaveSection"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(EconomySystem))]
    public partial class ForestrySystem : SystemBase
    {
        /// <summary>Lets tests stop it.</summary>
        public static bool Enabled = true;

        uint m_PlanRevision;
        ForestStands m_Synced;

        /// <summary>
        /// What was built when the stands last followed it (<see cref="WoodlandWorks.BuiltVersion"/>), and the stands that
        /// did. Not saved: a machine that has just loaded does the pass once more, which changes nothing.
        /// </summary>
        ulong m_BuiltVersion;
        ForestStands m_BuiltStands;

        /// <summary><see cref="OpenSquare.Simulation.Assets.PlacedAssets.Version"/> the painted woods were last counted at (issue #698).</summary>
        uint m_PlacedVersion = uint.MaxValue;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            if (!Enabled || !MapSession.HasMap) return;
            long today = SystemAPI.GetSingleton<SimClock>().DayNumber;
            ForestStands stands = ForestrySession.Current;
            TerrainMap map = MapSession.Current;
            CategoryLayer plan = map.LandUsePlan;
            uint placed = OpenSquare.Simulation.Assets.PlacedAssets.Version(EntityManager);
            bool planChanged = stands != m_Synced || plan.Revision != m_PlanRevision || placed != m_PlacedVersion;

            // On a growth day the layout first catches up with the plan and the soil, then the trees grow:
            // a loaded game (which syncs on its first tick) then grows exactly as the saved one would.
            bool due = stands.GrowthDue(today);
            if (due || planChanged || !stands.Seeded)
            {
                ForestrySession.Sync(EntityManager, GameSession.IsScenarioEditor);
                m_Synced = stands;
                m_PlanRevision = plan.Revision;
                m_PlacedVersion = placed;
            }

            // What is built comes off the stands, and what is gone grows back, once a day (issue #1823).
            if (!stands.BuiltKnown || today != stands.LastBuiltDay)
            {
                stands.ExpireJournal(SystemAPI.GetSingleton<SimClock>().Tick, WoodlandWorks.UndoTicks);
                if (!stands.BuiltKnown || stands != m_BuiltStands || stands.JournalExpired || WoodlandWorks.BuiltVersion(EntityManager, map, stands) != m_BuiltVersion)
                {
                    WoodlandWorks.Reconcile(EntityManager, map, stands, free: GameSession.IsScenarioEditor);
                    m_BuiltStands = stands;
                    m_BuiltVersion = WoodlandWorks.BuiltVersion(EntityManager, map, stands); // with what this very pass changed: the next would find nothing
                }

                stands.LastBuiltDay = today;
            }

            stands.StepDay(today);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Enabled = true;
    }

    /// <summary>
    /// The forest stands (issue #311, <see cref="ForestStands.Write"/>): the
    /// grid's extent, the last day the trees grew, whether they were laid out,
    /// what was felled all game, then every stand by index with its use, kind,
    /// age, standing timber and site factor. A save without it (from before
    /// #311) lays the woods out afresh, uneven-aged, on the first day.
    /// </summary>
    [SaveSection]
    public sealed class ForestrySaveSection : SaveSection
    {
        public override string Id => "forestry.stands";
        public override int Version => 3;   // 2: the stands cleared with a permit that still regrow (M13 wave 2); 3: what is built over, painted woods and felling permits (#1823)

        /// <summary>After the map's plan and the farm fields.</summary>
        public override int Order => 417;

        public override void Write(SaveWriter w)
        {
            ForestStands stands = ForestrySession.Current;
            w.Out.Write(stands != null);
            stands?.Write(w.Out);
        }

        public override void Read(SaveReader r) => ForestrySession.Set(r.In.ReadBoolean() ? ForestStands.Read(r.In) : null);

        public override void ReadMissing(SaveReader r) => ForestrySession.Reset();
    }
}
