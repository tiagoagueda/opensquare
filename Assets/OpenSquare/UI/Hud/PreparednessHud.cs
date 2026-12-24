using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// How ready the city is for each risk (issue #770), on the toolbar: a row
    /// a risk with its picture, a bar coloured by the score, and the pictures
    /// of what it is made of; names and figures on mouse-over. Reads only.
    /// </summary>
    public static class PreparednessHud
    {
        public const string ToolId = "city.preparedness";

        /// <summary>How often an open panel reads the city again, milliseconds.</summary>
        const int RefreshMs = 5000;

        static PanelFrame s_Frame;

        /// <summary>Puts the panel on the toolbar of the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            // TRANSLATORS: The title of the panel of how ready the city is for disasters. Short text: keep the translation short too
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Trust, "Preparedness");
            frame.SetHelp();
            s_Frame = frame;

            var list = Ui.Box("os-col");
            frame.Body.Add(list);
            string shown = null;
            void Refresh()
            {
                List<RiskReadiness> risks = PreparednessViews.Read();
                var says = new StringBuilder(Translations.T("Preparedness"));
                foreach (RiskReadiness r in risks)
                {
                    says.Append('|').Append(r.KindId);
                    foreach ((ReadinessFactor factor, int bp) in r.Factors) says.Append(' ').Append((int)factor).Append(':').Append(bp / 100);
                }

                string now = says.ToString();
                if (now == shown) return;
                shown = now;
                Fill(list, risks);
            }

            frame.Root.schedule.Execute(() =>
            {
                if (frame.IsOpen) Refresh();
            }).Every(RefreshMs);
            HudRegistry.Register(new HudPanel { Id = ToolId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: The name of a tool on the toolbar. Short text: keep the translation short too
                Id = ToolId, Group = "City", Order = 97, Name = "Preparedness", Icon = IconKind.Trust,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen)
                    {
                        frame.Close();
                    }
                    else
                    {
                        shown = null;
                        frame.Open();
                        Refresh();
                    }
                },
            });
        }

        static void Fill(VisualElement list, List<RiskReadiness> risks)
        {
            list.Clear();
            foreach (RiskReadiness risk in risks)
            {
                string name = PreparednessViews.NameOf(risk.KindId);
                var box = Ui.Box("os-col", "os-promise-goal");
                var row = Ui.Box("os-row", "os-goals-row");
                var picture = new Icon(PreparednessViews.PictureOf(risk.KindId)).Classes("os-icon-sm", "os-lead-sm");
                row.Add(picture);
                row.Add(Ui.Box("os-grow"));
                foreach ((ReadinessFactor factor, int bp) in risk.Factors)
                {
                    var icon = new Icon(PreparednessViews.PictureOf(factor)).Classes("os-icon-sm");
                    if (Preparedness.LevelOf(bp) == ReadinessLevel.Poor) icon.AddToClassList("os-dim");
                    // TRANSLATORS: A factor of preparedness on mouse-over. {0} is its name; {1} is a percentage
                    icon.tooltip = Translations.T("{0}: {1}", PreparednessViews.NameOf(factor), PreparednessViews.Percent(bp));
                    row.Add(icon);
                }

                box.Add(row);
                var track = Ui.Box("os-politics-bar", "os-promise-bar");
                var fill = Ui.Box("os-politics-bar-fill", risk.Level == ReadinessLevel.Good ? "os-politics-good"
                    : risk.Level == ReadinessLevel.Fair ? "os-politics-mid" : "os-politics-bad");
                fill.style.width = Length.Percent(risk.ScoreBp / 100f);
                track.Add(fill);
                box.Add(track);
                box.tooltip = Translations.T("{0}: {1}", name, PreparednessViews.Percent(risk.ScoreBp));
                list.Add(box);
            }

            if (risks.Count == 0) list.Add(Ui.Text("No disaster can happen here.", "os-note", "os-wrap"));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Frame = null;
    }
}
