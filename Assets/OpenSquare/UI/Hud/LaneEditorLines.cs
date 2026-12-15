using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Two whole-road blocks of the lane editor, for new roads and built ones alike (the road's own
    /// stretch, or the whole street, as the built road's page chooses):
    /// <list type="bullet">
    /// <item>On a road whose two directions meet, its centre line (issue #1139): as the region's rules
    /// give it, broken, continuous, double, overtaking one way only, or none. Saved per stretch.</item>
    /// <item>On third-rail track, a fourth rail between the running rails, the return rail (issue #1150).</item>
    /// </list>
    /// Pictures only; what each means shows on mouse-over.
    /// </summary>
    public static class LaneEditorLines
    {
        const string CentreId = "lines.centre", ReturnRailId = "lines.return-rail";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = CentreId, Order = 50, Build = CentreBlock });
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = ReturnRailId, Order = 60, Build = ReturnRailBlock });
        }

        /// <summary>The centre line's choices; null on a road with none (one way, or a median or turn lane between its directions).</summary>
        static VisualElement CentreBlock(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            if (!CentreLineEdits.HasCentreLine(section)) return null;

            var row = Ui.Box("os-row", "os-lane-row");
            row.Add(new Icon("route").Classes("os-lead"));
            Ui.LocaliseTooltip(row, "The centre line, between the two directions of traffic");
            foreach (CentreLineChoice choice in CentreLineChoices.All)
            {
                row.Add(LaneEditorHud.LaneButton(CentreLineChoices.Icon(choice), CentreLineChoices.Name(choice),
                    section.CentreLine == choice, true, () => context.Edit(s => s.WithCentreLine(choice))));
            }

            return row;
        }

        /// <summary>The return rail's switch; null for anything but third-rail track.</summary>
        static VisualElement ReturnRailBlock(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            if (!CentreLineEdits.OffersReturnRail(section)) return null;

            var row = Ui.Box("os-row", "os-lane-row");
            row.Add(new Icon("zap").Classes("os-lead"));
            bool on = section.HasReturnRail;
            row.Add(LaneEditorHud.LaneButton("equal", Translations.Mark("A fourth rail between the running rails: the return rail"), on, true,
                () => context.Edit(s => s.WithReturnRail(!on))));
            return row;
        }
    }
}
