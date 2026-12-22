using System.Collections.Generic;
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
                    CommandQueue.EnqueueFromRules(new CareerMilestoneCommand(CareerMilestones.All[i].Id));
                    break;
                }
            }
        }

        /// <summary>
        /// What <c>game.query("career")</c> returns (issue #647): the steps in rising order, each
        /// <c>{ id, name, population, reward, picture, features, open }</c>. <c>reward</c> is in basis points of the
        /// starting cash; <c>open</c> is true once everything the step opens is unlocked. Read only.
        /// </summary>
        public static List<object> Query(System.Func<string, bool> isUnlocked)
        {
            var steps = new List<object>();
            foreach (CareerMilestone m in CareerMilestones.All)
            {
                var features = new List<object>();
                bool open = true;
                foreach (string f in m.Features)
                {
                    features.Add(f);
                    open &= isUnlocked(f);
                }

                steps.Add(new Dictionary<string, object>
                {
                    ["id"] = m.Id,
                    ["name"] = m.Name,
                    ["population"] = (long)m.Population,
                    ["reward"] = (long)m.RewardBp,
                    ["picture"] = m.Picture,
                    ["features"] = features,
                    ["open"] = open,
                });
            }

            return steps;
        }
    }
}
