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

            int residents = CareerMilestones.PopulationFor(featureId);
            if (residents > 0 && RulesStateAccess.State(em).Mode == UnlockMode.CareerUnlocks && RulesStateAccess.IsLockedByScenario(em, featureId))
            {
                return Translations.T("Opens when the town has {0} residents.", residents);
            }

            return Translations.Mark("Not unlocked yet in this scenario.");
        }
    }
}
