using System;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// "Improve this junction" (issue #728) on the junction's card and on its rules page: the change that
    /// would shorten the waits most as a pictogram, the mean wait now and the one estimated after it, and a button
    /// that does it. What it is, for which road and at what price on mouse-over.
    /// </summary>
    static class JunctionAdviceRow
    {
        /// <summary>Worked out again this often, seconds: the card draws itself every second.</summary>
        const float KeepSeconds = 5f;

        static Entity s_Node;
        static World s_World;
        static uint s_Version;
        static float s_Until;
        static JunctionAdvisor.Suggestion s_Suggestion;
        static long s_Cents;

        /// <summary>What is suggested at a junction now, kept a few seconds; null for nothing to say.</summary>
        public static JunctionAdvisor.Suggestion For(EntityManager em, Entity node)
        {
            uint version = RoadNetworkEditor.GetVersion(em);
            if (node == s_Node && em.World == s_World && version == s_Version && Time.unscaledTime < s_Until) return s_Suggestion;
            s_Node = node;
            s_World = em.World;
            s_Version = version;
            s_Until = Time.unscaledTime + KeepSeconds;
            s_Suggestion = JunctionAdvisor.For(em, node);
            s_Cents = s_Suggestion?.Advice.State == JunctionAdviceState.Suggested
                ? JunctionAdvisor.Cents(em, node, s_Suggestion, Core.GameSession.TerraformContext, AsState)
                : 0;
            return s_Suggestion;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_World = null;
            s_Suggestion = null;
            s_Node = Entity.Null;
            s_Until = 0f;
        }

        public static bool AsState => GovernanceSession.LocalMay(Permissions.StateGrid);

        /// <summary>The row, or null for nothing to say. <paramref name="apply"/> does what is suggested.</summary>
        public static VisualElement Build(EntityManager em, Entity node, Action<JunctionAdvisor.Suggestion> apply)
        {
            JunctionAdvisor.Suggestion suggestion = For(em, node);
            if (suggestion == null) return null;
            JunctionAdvice advice = suggestion.Advice;
            var row = Ui.Box("os-row", "os-junction-row", "os-junction-advice");
            row.Add(new Icon("lightbulb").Classes("os-lead"));
            if (advice.State == JunctionAdviceState.Watching)
            {
                row.Add(new Icon("hourglass"));
                row.tooltip = Translations.T("Watching the traffic: a suggestion comes once enough vehicles have been through since the roads last changed.");
                return row;
            }

            row.Add(new Icon(JunctionAdvice.Icon(advice.Change)));
            if (advice.State == JunctionAdviceState.Fine)
            {
                row.tooltip = Translations.T(JunctionAdvice.Describe(JunctionChange.None));
                return row;
            }

            row.Add(Ui.Raw(Translations.T("{0} s", DisplayUnits.Number(advice.WaitNow, "0")), "os-junction-value", "os-dim"));
            row.Add(new Icon("move-right"));
            row.Add(Ui.Raw(Translations.T("{0} s", DisplayUnits.Number(advice.WaitAfter, "0")), "os-junction-value", "os-econ-good"));
            row.tooltip = Tooltip(em, node, suggestion);
            row.Add(Ui.Box("os-grow"));
            // TRANSLATORS: Tooltip of the tick beside the change suggested for a junction: it carries the change out, such as putting up traffic lights.
            Button button = Ui.IconButton(IconKind.Check, Translations.Mark("Do this"), () =>
            {
                if (em.World != null && em.World.IsCreated && em.Exists(node) && RoadNetworkEditor.GetVersion(em) == s_Version) apply(suggestion);
            });
            button.SetEnabled(May(em, node, suggestion));
            row.Add(button);
            return row;
        }

        static bool May(EntityManager em, Entity node, JunctionAdvisor.Suggestion suggestion)
        {
            foreach (ISimCommand command in JunctionAdvisor.Commands(em, node, suggestion, AsState))
            {
                if (command is IWorldGovernedCommand governed && !GovernanceSession.LocalMay(governed.PermissionIn(em))) return false;
            }

            return true;
        }

        static string Tooltip(EntityManager em, Entity node, JunctionAdvisor.Suggestion suggestion)
        {
            JunctionAdvice advice = suggestion.Advice;
            string text = Translations.T(JunctionAdvice.Describe(advice.Change));
            if (advice.Change == JunctionChange.Roundabout)
            {
                // TRANSLATORS: On a junction card. {0} is what is suggested, such as "Rebuild the junction as a roundabout"; {1} which one, such as "Compact roundabout".
                text = Translations.T("{0}: {1}", text, Translations.T(RoundaboutDesign.Name(advice.Roundabout)));
            }
            else if (advice.Change == JunctionChange.PriorityRoad)
            {
                // TRANSLATORS: On a junction card. {0} is what is suggested; {1} and {2} are the main road's two sides, such as "north".
                text = Translations.T("{0}: from the {1} to the {2}", text, Side(em, node, suggestion.Roads[advice.MainA]), Side(em, node, suggestion.Roads[advice.MainB]));
            }
            else if (suggestion.Road != Entity.Null)
            {
                // TRANSLATORS: On a junction card. {0} is what is suggested; {1} the side of the junction the road is on, such as "north".
                text = Translations.T("{0}: the road from the {1}", text, Side(em, node, suggestion.Road));
            }

            if (s_Cents > 0) text += "\n" + Core.Economy.MunicipalBudget.Money(s_Cents);
            return text + "\n" + Translations.T("The mean wait of a vehicle now, and an estimate of it afterwards from the traffic counted here.");
        }

        static string Side(EntityManager em, Entity node, Entity road)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(road);
            float3 away = RoadGeometry.ArmDirection(data.Curve, data.Start == node);
            return RoadInspector.Towards(away.x, away.z);
        }
    }
}
