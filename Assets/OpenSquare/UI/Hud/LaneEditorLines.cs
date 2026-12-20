using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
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
    /// <item>On third-rail track, which side of its tracks the conductor rail lies and how the shoes touch it (issue #1177):
    /// so built track takes another side or contact in place, as an upgrade. A side that does not fit is greyed, the reason on mouse-over.</item>
    /// </list>
    /// Pictures only; what each means shows on mouse-over.
    /// </summary>
    public static class LaneEditorLines
    {
        const string CentreId = "lines.centre", ReturnRailId = "lines.return-rail", ThirdRailId = "lines.third-rail";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = CentreId, Order = 50, Build = CentreBlock });
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = ReturnRailId, Order = 60, Build = ReturnRailBlock });
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = ThirdRailId, Order = 61, Build = ThirdRailBlock });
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

        /// <summary>The conductor rail's sides and contacts (#1177); null for anything but third-rail track with a conductor rail.</summary>
        static VisualElement ThirdRailBlock(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            if (!ThirdRailChoices.Offers(section)) return null;

            var block = new VisualElement();
            var sides = Ui.Box("os-row", "os-lane-row");
            sides.Add(new Icon("zap").Classes("os-lead"));
            ThirdRailContact contact = ThirdRailChoices.Contact(section);
            ThirdRailPlacement current = ThirdRailChoices.Side(section);
            foreach (ThirdRailPlacement s in (ThirdRailPlacement[])System.Enum.GetValues(typeof(ThirdRailPlacement)))
            {
                ThirdRailPlacement side = s;
                string refusal = ThirdRailChoices.Refusal(section, side, contact);
                sides.Add(LaneEditorHud.LaneButton(RailPickerOptions.ThirdRailSideIcon(side), refusal ?? RailPickerOptions.ThirdRailSideName(side),
                    current == side, refusal == null, () => context.Edit(x => x.WithThirdRailSide(side))));
            }

            block.Add(sides);
            var contacts = Ui.Box("os-row", "os-lane-row");
            contacts.Add(new Icon("plug").Classes("os-lead"));
            foreach (ThirdRailContact c in new[] { ThirdRailContact.Top, ThirdRailContact.Side, ThirdRailContact.Bottom })
            {
                ThirdRailContact choice = c;
                contacts.Add(LaneEditorHud.LaneButton(RailPickerOptions.ThirdRailContactIcon(choice), RailPickerOptions.ThirdRailContactName(choice),
                    contact == choice, true, () => context.Edit(x => x.WithThirdRailContact(choice))));
            }

            block.Add(contacts);
            return block;
        }
    }
}
