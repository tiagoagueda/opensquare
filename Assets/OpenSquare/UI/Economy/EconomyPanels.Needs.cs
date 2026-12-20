using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Cameras;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// On the economy panel: the firms short of workers or customers with what
    /// would help (issue #753), and the residents who work in the regions
    /// (issue #682). The lists come from <see cref="EconomyWorld.FirmsInNeed"/>
    /// and <see cref="EconomyWorld.OutCommutersByRegion"/>; this only draws them.
    /// </summary>
    public sealed partial class EconomyPanels
    {
        const int NeedsListed = 8;

        public static string NeedText(FirmNeed n) => n.Kind switch
        {
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need. {0} is the number of workers it lacks; can be 1.
            FirmNeedKind.Workers => Translations.N(n.Missing, "{0} worker short", "{0} workers short"),
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need: not enough people buy from it.
            FirmNeedKind.Customers => Translations.T("Few customers"),
            FirmNeedKind.Buyers => Translations.T("Goods piling up unsold"),
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need. {0} is the name of a good it makes things from and is running short of.
            FirmNeedKind.Inputs => Translations.T("Short of {0}", InputName(n.Good)),
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need. {0} is the already translated cause that holds it back.
            _ => Translations.T("Held back: {0}", n.Firm.Hindered != null ? Translations.T(n.Firm.Hindered) : string.Empty),
        };

        static string InputName(int good)
        {
            GoodsCatalog catalog = EconomySession.Catalog;
            return catalog != null && good >= 0 && good < catalog.Goods.Count ? Translations.T(catalog.Goods[good].Name) : string.Empty;
        }

        public static string NeedHelp(FirmHelp help) => help switch
        {
            FirmHelp.NoOneLooking => Translations.T("Nobody with this skill is looking for work: homes for such people, or schooling, bring them."),
            FirmHelp.OutOfReach => Translations.T("People with this skill are looking for work but cannot get here: roads or transit between their homes and the firm would help."),
            FirmHelp.MoreCustomers => Translations.T("Homes, and better roads or transit, near it bring customers."),
            FirmHelp.FreightLinks => Translations.T("Roads, rail, a port or an airport let its goods reach buyers."),
            FirmHelp.SupplierLinks => Translations.T("A maker of what it lacks, with roads, rail, a port or an airport between them, supplies it."),
            _ => Translations.T("Restore the power, water or broadband it lacks."),
        };

        void BuildNeeds(EconomyWorld world)
        {
            m_Body.Add(Section(IconKind.Warning, "Firms that need help, and what would help them"));
            List<FirmNeed> needs = world.FirmsInNeed(NeedsListed);
            if (needs.Count == 0)
            {
                m_Body.Add(Ui.Text("No firm is short of workers or customers.", "os-dim"));
                return;
            }

            foreach (FirmNeed n in needs)
            {
                string name = Translations.T(n.Firm.Industry.Name);
                string tip = name + "\n" + NeedText(n) + "\n" + NeedHelp(n.Help);
                var point = new float3(n.Firm.Position.X, 0f, n.Firm.Position.Z);
                VisualElement row = Line(new Icon(IconKind.Building), tip,
                    Cell(name, "os-econ-right"),
                    Cell(NeedText(n), "os-dim"),
                    // TRANSLATORS: "Go to": A text in the economy panels, beside the building icon. Short text: keep the translation short too
                    Small(IconKind.Focus, "Go to", () => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(point)));
                row.name = "need-" + n.Kind + "-" + n.Firm.Id + "-" + (int)n.Skill;
                m_Body.Add(row);
            }
        }

        void BuildOutCommuters(EconomyWorld world)
        {
            m_Body.Add(Section(IconKind.Transport, "Residents working in the neighbouring towns"));
            List<OutCommuterRegion> regions = world.OutCommutersByRegion();
            if (regions.Count == 0)
            {
                m_Body.Add(Ui.Text("Nobody from the city works outside it.", "os-dim"));
                return;
            }

            foreach (OutCommuterRegion r in regions)
            {
                string name = r.RegionId >= 0 && r.RegionId < world.Regions.Count ? world.Regions[r.RegionId].Name : string.Empty;
                string tip = name
                    // TRANSLATORS: Tooltip on a region whose residents commute out to work. {0} is an amount of money: the wages all those commuters earn together in a month.
                    + "\n" + Translations.T("Pay together each month: {0}", Money(r.MonthlyWagesCents))
                    + "\n" + Translations.T("They leave by road or rail and use no road capacity at the edge of the map.");
                VisualElement row = Line(new Icon(IconKind.Residents), tip,
                    Cell(name, "os-econ-right"),
                    Cell(r.Workers.ToString("#,0", Inv), "os-econ-strong"));
                row.name = "outcommuters-" + r.RegionId;
                m_Body.Add(row);
            }
        }
    }
}
