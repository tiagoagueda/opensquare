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
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need: its building was pulled down, burnt or abandoned.
            FirmNeedKind.Premises => Translations.T("Lost its premises"),
            // TRANSLATORS: Reason a firm is struggling, in the list of firms in need. {0} is the already translated cause that holds it back.
            _ => Translations.T("Held back: {0}", n.Firm.Hindered != null ? Translations.T(n.Firm.Hindered) : string.Empty),
        };

        static string InputName(int good)
        {
            GoodsCatalog catalog = EconomySession.Catalog;
            return catalog != null && good >= 0 && good < catalog.Goods.Count ? Translations.T(catalog.Goods[good].Name) : string.Empty;
        }

        public static string NeedHelp(FirmNeed need) => need.Help switch
        {
            FirmHelp.NoOneLooking => Translations.T("Nobody with this skill is looking for work: homes for such people, or schooling, bring them."),
            FirmHelp.OutOfReach => Translations.T("People with this skill are looking for work but cannot get here: roads or transit between their homes and the firm would help."),
            FirmHelp.MoreCustomers => Translations.T("Homes, and better roads or transit, near it bring customers."),
            FirmHelp.FreightLinks => Translations.T("Roads, rail, a port or an airport let its goods reach buyers."),
            FirmHelp.SupplierLinks => Translations.T("A maker of what it lacks, with roads, rail, a port or an airport between them, supplies it."),
            FirmHelp.EmptyPremises => Translations.T("Empty premises of its kind, or land zoned for them, give it a new place."),
            // TRANSLATORS: What would help a firm that is short of a good it makes things from. "It" is that good. {0} is how many days an order takes to come.
            FirmHelp.SlowDeliveries => Translations.N(need.Days, "It is on the way, which takes about {0} day. A maker nearer by, quicker roads or railways, or more loading bays help.",
                "It is on the way, which takes about {0} days. A maker nearer by, quicker roads or railways, or more loading bays help."),
            _ => Translations.T("Restore the power, water or broadband it lacks."),
        };

        /// <summary>Whether the list of firms in need shows all of them (issue #753), and the one kind of need it is cut to, or null for every kind.</summary>
        bool m_NeedsAll;
        FirmNeedKind? m_NeedsKind;

        public static IconKind NeedIcon(FirmNeedKind kind) => kind switch
        {
            FirmNeedKind.Workers => IconKind.Jobs,
            FirmNeedKind.Customers => IconKind.Residents,
            FirmNeedKind.Buyers => IconKind.Freight,
            FirmNeedKind.Inputs => IconKind.Import,
            FirmNeedKind.Premises => IconKind.Building,
            _ => IconKind.Warning,
        };

        public static string NeedKindName(FirmNeedKind kind) => kind switch
        {
            FirmNeedKind.Workers => Translations.T("Short of workers"),
            FirmNeedKind.Customers => Translations.T("Few customers"),
            FirmNeedKind.Buyers => Translations.T("Goods piling up unsold"),
            FirmNeedKind.Inputs => Translations.T("Short of the goods they make things from"),
            // TRANSLATORS: A group in the list of firms in need: firms whose building was pulled down, burnt or abandoned.
            FirmNeedKind.Premises => Translations.T("Without premises"),
            _ => Translations.T("Held back by an outage"),
        };

        void BuildNeeds(EconomyWorld world)
        {
            VisualElement heading = Section(IconKind.Warning, "Firms that need help, and what would help them");
            m_Body.Add(heading);
            List<FirmNeed> all = world.FirmsInNeed(int.MaxValue);
            if (all.Count == 0)
            {
                m_Body.Add(Ui.Text("No firm is short of workers or customers.", "os-dim"));
                return;
            }

            // One button a kind that is in need, with how many; click to cut the list to it, click again for all.
            int[] counts = FirmNeedLists.CountByKind(all);
            foreach (FirmNeedKind kind in System.Enum.GetValues(typeof(FirmNeedKind)))
            {
                if (counts[(int)kind] == 0) continue;
                FirmNeedKind k = kind;
                Button chip = Ui.IconButton(NeedIcon(kind), null, () =>
                {
                    m_NeedsKind = m_NeedsKind == k ? (FirmNeedKind?)null : k;
                    Build(force: true);
                }, "os-econ-small");
                // TRANSLATORS: Tooltip on a button that cuts the list of firms in need to one kind of need. {0} is the kind ("Few customers"...); {1} is how many needs of that kind there are.
                chip.tooltip = Translations.T("{0}: {1}", NeedKindName(kind), counts[(int)kind].ToString("#,0", Inv));
                chip.EnableInClassList("os-on", m_NeedsKind == kind);
                chip.name = "need-kind-" + kind;
                heading.Add(chip);
            }

            List<FirmNeed> shown = FirmNeedLists.OfKind(all, m_NeedsKind);
            int limit = m_NeedsAll ? shown.Count : System.Math.Min(NeedsListed, shown.Count);
            for (int i = 0; i < limit; i++)
            {
                FirmNeed n = shown[i];
                string name = Translations.T(n.Firm.Industry.Name);
                string tip = name + "\n" + NeedText(n) + "\n" + NeedHelp(n);
                var point = new float3(n.Firm.Position.X, 0f, n.Firm.Position.Z);
                VisualElement row = Line(new Icon(NeedIcon(n.Kind)), tip,
                    Cell(name, "os-econ-right"),
                    Cell(NeedText(n), "os-dim"),
                    // TRANSLATORS: "Go to": A text in the economy panels, beside the building icon. Short text: keep the translation short too
                    Small(IconKind.Focus, "Go to", () => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(point)));
                row.name = "need-" + n.Kind + "-" + n.Firm.Id + "-" + (int)n.Skill;
                m_Body.Add(row);
            }

            if (shown.Count > NeedsListed)
            {
                // The whole list is a click away, and a click back.
                Button more = Ui.IconButton(m_NeedsAll ? IconKind.Minus : IconKind.Plus, null, () =>
                {
                    m_NeedsAll = !m_NeedsAll;
                    Build(force: true);
                }, "os-econ-small");
                // TRANSLATORS: Tooltip on the button that opens the whole list of firms in need. {0} is how many there are.
                more.tooltip = m_NeedsAll ? Translations.T("Show the worst eight only") : Translations.T("Show every firm in need ({0})", shown.Count.ToString("#,0", Inv));
                more.name = "need-show-all";
                m_Body.Add(more);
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
