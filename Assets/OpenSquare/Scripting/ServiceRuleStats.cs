using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Gives rulesets, scenarios and challenges (issue #651) the services' and
    /// the damage's statistics: the served shares (<c>served_primary_school</c>,
    /// <c>served_secondary_school</c>, <c>served_health</c>, <c>served_fire</c>,
    /// <c>served_police</c>; <see cref="ServedShares"/>), as worked out at the
    /// services' monthly assignment and saved, and <c>damaged_buildings</c>,
    /// counted when read from the saved damage records. Before the first tick
    /// of a game loaded from a save that has no shares, it works them out once
    /// from the loaded services, before any rule reads them, the same on every
    /// machine.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(RulesetHookSystem))]
    public partial class ServiceRuleStatsSystem : SystemBase
    {
        protected override void OnCreate()
        {
            foreach ((string stat, string _) in ServedShares.Stats)
            {
                string name = stat;
                RuleStats.Register(name, StatUnit.ShareBp, () => ServedShareState.Find(EntityManager)?.Read(name) ?? 0);
            }

            RuleStats.Register("damaged_buildings", DamagedBuildings);
            RequireForUpdate<Core.SimClock>();
        }

        protected override void OnDestroy()
        {
            foreach ((string stat, string _) in ServedShares.Stats) RuleStats.Unregister(stat);
            RuleStats.Unregister("damaged_buildings");
        }

        protected override void OnUpdate()
        {
            ServedShareState state = ServedShareState.Of(EntityManager);
            if (state.Known) return;
            CompleteDependency();
            state.Remember(ServiceBuildings.Coverage(EntityManager), ServiceMonthSystem.Sites(EntityManager));
        }

        /// <summary>
        /// Buildings and service buildings with disaster damage not yet
        /// repaired, and buildings a flood damaged, each building once.
        /// </summary>
        long DamagedBuildings()
        {
            EntityManager em = EntityManager;
            var ids = new HashSet<ulong>();
            foreach (DamageRecord r in DisasterDamage.City.Records)
            {
                if (r.Target == DamageTarget.Building || r.Target == DamageTarget.Service) ids.Add(r.Id);
            }

            long count = ids.Count;
            foreach (Entity building in FloodDamageSession.Buildings.Keys)
            {
                ulong id = PersistentIds.Of(em, building);
                if (id == 0 || !ids.Contains(id)) count++;
            }

            return count;
        }
    }
}
