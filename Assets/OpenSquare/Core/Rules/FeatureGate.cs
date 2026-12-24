using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Core.Rules
{
    /// <summary>
    /// The one check the placement commands make for a locked feature (issue #914, decision 9): a Career unlock,
    /// a scenario's lock or an achievement's. The HUD greys the tool out, but a command must refuse too, so a
    /// peer, a script or a replay cannot build what the town has not earned. Nothing is refused in the scenario editor.
    /// </summary>
    public static class FeatureGate
    {
        /// <summary>
        /// Why a feature may not be used yet (English, marked for translation), or null when it may. In a Career
        /// game the reason names the residents the next step needs.
        /// </summary>
        public static string Refusal(EntityManager em, string featureId, bool editor)
        {
            if (editor || string.IsNullOrEmpty(featureId) || RulesStateAccess.IsUnlocked(em, featureId))
            {
                return null;
            }

            if (ModifierReason(featureId) is string modifier) return modifier;
            int residents = CareerMilestones.PopulationFor(featureId);
            if (residents > 0 && RulesStateAccess.State(em).Mode == UnlockMode.CareerUnlocks && RulesStateAccess.IsLockedByScenario(em, featureId))
            {
                // TRANSLATORS: A text in the feature gate. {0} is the residents
                return Translations.T("Opens when the town has {0} residents.", residents);
            }

            return Translations.Mark("Not unlocked yet in this scenario.");
        }

        /// <summary>What a feature a challenge modifier locks says (#654), translated: the modifier's name. Null when none does.</summary>
        public static string ModifierReason(string featureId)
        {
            Goals.ActiveModifier m = Goals.GoalRunSession.Current.LockedBy(featureId);
            // TRANSLATORS: A text in the feature gate: why a tool cannot be used. {0} is the name of a challenge rule chosen for the game, such as "No motorways"
            return m == null ? null : Translations.T("Off in this game: {0}", Goals.GoalModifiers.NameOf(m.Id));
        }

        /// <summary>
        /// What a locked feature of a Career game says, translated: the step that opens it and the residents it needs
        /// ("Opens at Town: 3 000 residents"). Null outside a Career game, when no step opens the feature, or when it is open.
        /// </summary>
        public static string CareerReason(EntityManager em, string featureId)
        {
            if (string.IsNullOrEmpty(featureId) || !RulesStateAccess.TryGet(em, out _)
                || RulesStateAccess.State(em).Mode != UnlockMode.CareerUnlocks || !RulesStateAccess.IsLockedByScenario(em, featureId))
            {
                return null;
            }

            CareerMilestone? step = CareerMilestones.StepFor(featureId);
            // TRANSLATORS: A text in the feature gate. {0} is the t; {1} is the population
            return step.HasValue ? Translations.T("Opens at {0}: {1} residents", Translations.T(step.Value.Name), step.Value.Population) : null;
        }

        /// <summary>
        /// Why a policy may not be enacted yet (English, marked for translation), or null. A Career game opens the
        /// policies group by group (<c>policy.</c> and the policy's category, such as "policy.parking"); a scenario may lock
        /// one policy by its own id (<c>policy.speed_limit</c>). Repealing is never locked, so callers ask only for enacting.
        /// </summary>
        public static string PolicyRefusal(EntityManager em, string policyId, string category, bool editor)
        {
            string group = Refusal(em, CareerMilestones.PolicyFeature(category), editor);
            if (group != null || string.IsNullOrEmpty(policyId) || policyId.Length > 48) return group; // a longer id cannot name a feature
            return Refusal(em, Features.PolicyPrefix + policyId, editor);
        }
    }
}
