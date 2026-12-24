using OpenSquare.Core.Goals;
using OpenSquare.Simulation.Disasters;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The recovery goal in the running game (issue #769): offers it through
    /// the challenges (<see cref="ChallengeSources"/>) and provides the
    /// statistic it reads. All the rules are <see cref="RecoveryGoalRules"/>;
    /// the offer, the accept and the payment are the challenges' own.
    /// </summary>
    public partial class RecoveryGoalSystem : SystemBase
    {
        protected override void OnCreate()
        {
            ChallengeSources.Register(RecoveryGoalRules.Source,
                () => RecoveryGoalRules.Rules(DisasterDamage.City, ChallengeBookState.Find(EntityManager)));
            RuleStats.Register(RecoveryGoalRules.Stat,
                () => RecoveryGoalRules.ShareNow(DisasterDamage.City, ChallengeBookState.Find(EntityManager)));
            Enabled = false; // nothing to do each tick
        }

        protected override void OnDestroy()
        {
            ChallengeSources.Unregister(RecoveryGoalRules.Source);
            RuleStats.Unregister(RecoveryGoalRules.Stat);
        }

        protected override void OnUpdate()
        {
        }
    }
}
