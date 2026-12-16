using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Gives rulesets and scenarios the building statistics: <c>buildings</c>,
    /// <c>homes</c> and <c>jobs</c>, counting finished buildings only (a
    /// building site has no homes or jobs yet), and <c>abandoned_buildings</c>
    /// (issue #651), the finished ones left to rot.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    public partial class ZoningStatsSystem : SystemBase
    {
        EntityQuery m_Finished;
        EntityQuery m_Conditions;

        protected override void OnCreate()
        {
            m_Finished = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            RuleStats.Register("buildings", () => m_Finished.CalculateEntityCount());
            RuleStats.Register("homes", () => Sum(true));
            RuleStats.Register("jobs", () => Sum(false));
            m_Conditions = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<BuildingCondition>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            RuleStats.Register("abandoned_buildings", Abandoned);
            Enabled = false;
        }

        long Sum(bool homes)
        {
            using NativeArray<Building> all = m_Finished.ToComponentDataArray<Building>(Allocator.Temp);
            long total = 0;
            foreach (Building b in all) total += homes ? b.Homes : b.Jobs;
            return total;
        }

        long Abandoned()
        {
            using NativeArray<BuildingCondition> all = m_Conditions.ToComponentDataArray<BuildingCondition>(Allocator.Temp);
            long n = 0;
            foreach (BuildingCondition c in all)
            {
                if (c.Abandoned) n++;
            }

            return n;
        }

        protected override void OnDestroy()
        {
            RuleStats.Unregister("abandoned_buildings");
            RuleStats.Unregister("buildings");
            RuleStats.Unregister("homes");
            RuleStats.Unregister("jobs");
        }

        protected override void OnUpdate()
        {
        }
    }
}
