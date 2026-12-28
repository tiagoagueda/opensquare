using System;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A bridge in place of a path's level crossing (#1765), on the junction's card: ramps, stairs, or stairs and lifts, each
    /// a picture with its price, or grey with the reason, on mouse-over; and the bridge's design under them, the game's pick
    /// unless another is lit. A click on the ends builds it.
    /// </summary>
    static class CrossingBridgeRow
    {
        /// <summary>Worked out again this often, seconds: the card draws itself every second.</summary>
        const float KeepSeconds = 5f;

        static readonly (CrossingEnds Ends, string Icon)[] s_Ends = { (CrossingEnds.Ramps, "bike"), (CrossingEnds.Stairs, "footprints"), (CrossingEnds.Lifts, "accessibility") };

        static BridgeAsk s_Ask;
        static World s_World;
        static (Entity node, uint version, BridgeStyle style, BridgeForm form, string language) s_For;
        static float s_Until;
        static readonly CrossingBridgePlan[] s_Plans = new CrossingBridgePlan[3];
        static readonly long[] s_Cents = new long[3];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Ask = default;
            s_World = null;
            s_For = default;
            s_Until = 0f;
            Array.Clear(s_Plans, 0, s_Plans.Length);
        }

        static void Fresh(EntityManager em, Entity node)
        {
            var now = (node, RoadNetworkEditor.GetVersion(em), s_Ask.Style, s_Ask.Form, Translations.Language);
            if (em.World == s_World && now.Equals(s_For) && Time.unscaledTime < s_Until) return;
            s_World = em.World;
            s_For = now;
            s_Until = Time.unscaledTime + KeepSeconds;
            for (int i = 0; i < s_Ends.Length; i++)
            {
                s_Plans[i] = BuildCrossingBridgeCommand.Plan(em, node, s_Ends[i].Ends, s_Ask, GameSession.TerraformContext);
                s_Cents[i] = BuildCrossingBridgeCommand.BillCents(em, s_Plans[i], GameSession.TerraformContext);
            }
        }

        /// <summary>Adds the rows to a junction's card where a path crosses a road or railway on the level; else nothing.</summary>
        public static void Fill(EntityManager em, Entity node, float3 at, InspectView view)
        {
            if (!RoadNetworkEditor.IsPathCrossing(em, node)) return;
            Fresh(em, node);
            // TRANSLATORS: A heading on a level crossing's card, over pictures of the ways to replace it. Short text: keep the translation short too
            view.Section(IconKind.RoadElevated, Translations.T("Bridge instead"));
            var ends = Row();
            for (int i = 0; i < s_Ends.Length; i++)
            {
                CrossingBridgePlan plan = s_Plans[i];
                CrossingEnds each = s_Ends[i].Ends;
                BridgeAsk ask = s_Ask;
                Button b = Picture(s_Ends[i].Icon, plan.Reason != null ? Name(each) + ". " + plan.Reason : Words(each, plan, s_Cents[i]), false,
                    () => SentCommands.Send(new BuildCrossingBridgeCommand(at, each, ask)));
                b.SetEnabled(plan.Reason == null && GovernanceSession.LocalMay(Permissions.RoadsBuild));
                ends.Add(b);
            }

            view.Add(ends);
            CrossingBridgePlan first = s_Plans[0].LongestGap > 0f ? s_Plans[0] : s_Plans[1];
            if (first.Width <= 0f) first = s_Plans[0];
            int year = GameSession.TerraformContext == TerraformContext.Game ? UtilityEditor.GameYear(em) ?? 0 : 0;
            var designs = Row();
            designs.Add(Picture(GameIcons.BridgeAuto, Translations.T("Bridge type chosen by span"), !s_Ask.Chosen, () => s_Ask = default));
            foreach (BridgeFormSpec form in BridgeRules.Current.Forms)
            {
                if (!form.Offered) continue;
                BridgeFormSpec f = form;
                string name = BuildProblemText.BridgeFormName(f.Family, f.Form);
                BridgeIssue? issue = BridgeChoice.Refusal(f, first.LongestGap, first.Loads, year, first.GapStraight, first.Width);
                Button b = Picture(f.Glyph, issue is BridgeIssue why ? name + ". " + BuildProblemText.BridgeSentence(why, false, null) : name, s_Ask.Chosen && s_Ask.Style.Type() == f.Family && s_Ask.Form == f.Form,
                    () => s_Ask = new BridgeAsk(f.Family.Style(), f.Form));
                b.SetEnabled(issue == null);
                designs.Add(b);
            }

            view.Add(designs);
        }

        static string Name(CrossingEnds ends) => ends switch
        {
            // TRANSLATORS: A picture on a level crossing's card: a footbridge in its place that people walk and cycle up on ramps
            CrossingEnds.Ramps => Translations.T("Bridge with ramps"),
            // TRANSLATORS: A picture on a level crossing's card: a footbridge in its place with stairs at both ends
            CrossingEnds.Stairs => Translations.T("Bridge with stairs"),
            // TRANSLATORS: A picture on a level crossing's card: a footbridge in its place with stairs and a lift at both ends
            _ => Translations.T("Bridge with stairs and lifts"),
        };

        static string Words(CrossingEnds ends, CrossingBridgePlan plan, long cents)
        {
            // TRANSLATORS: On mouse-over of a bridge in place of a level crossing. {0} is which, such as "Bridge with ramps"; {1} its design, such as "Arch"; {2} its longest span and {3} its length with ramps or stairs, both lengths
            string text = plan.Main.Length <= 0f ? Name(ends) : Translations.T("{0}: {1}, spans up to {2}, {3} long with its ends.", Name(ends), BuildProblemText.BridgeFormName(plan.Main.Type, plan.Main.Form),
                DisplayUnits.Length(plan.Main.Length), DisplayUnits.Length(plan.Length));
            return cents > 0 ? text + "\n" + Core.Economy.MunicipalBudget.Money(cents) : text;
        }

        static VisualElement Row()
        {
            VisualElement row = Ui.Box("os-row", "os-inspect-row");
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        static Button Picture(string glyph, string tooltip, bool selected, Action pick)
        {
            Button b = Ui.Plain(new Button(pick));
            b.AddToClassList("os-icon-button");
            b.Add(new Icon(glyph));
            b.tooltip = tooltip;
            b.SetSelected(selected);
            return b;
        }
    }
}
