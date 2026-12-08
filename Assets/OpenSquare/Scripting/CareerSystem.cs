using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Opens a career game's milestones (issue #647): once per calendar day it
    /// reads the town's population and, for each milestone reached whose
    /// features are still locked, queues a <see cref="CareerMilestoneCommand"/>
    /// like the rules do. Keeps no state of its own: what is open is in the
    /// saved rules state, so a loaded game carries on where it stopped.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(RulesetHookSystem))]
    public partial class CareerSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (!SystemAPI.GetSingleton<SimClock>().StartedNewDay || !RuleStats.Has("population")) return;
            EntityManager em = EntityManager;
            if (!RulesStateAccess.TryGet(em, out _) || RulesStateAccess.State(em).Mode != UnlockMode.CareerUnlocks) return;
            long population = RuleStats.Read("population");
            int reached = CareerMilestones.Reached(population);
            for (int i = 0; i < reached; i++)
            {
                foreach (string feature in CareerMilestones.All[i].Features)
                {
                    if (!RulesStateAccess.IsLockedByScenario(em, feature)) continue;
                    CommandQueue.EnqueueFromRules(new CareerMilestoneCommand(i));
                    break;
                }
            }
        }
    }
}
