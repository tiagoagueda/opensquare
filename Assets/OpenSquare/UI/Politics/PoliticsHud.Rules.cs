using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Politics manager's tabs for what was console-only (issue #488): the policies and where each applies, the
    /// agreements with the neighbours and the region, and the permits and heritage. Changes go through the same
    /// commands as the console's, so politics decides them as the rules say. Part of <see cref="PoliticsHud"/>.
    /// </summary>
    public sealed partial class PoliticsHud
    {
        static string PlaceName(byte district) =>
            district == 0 ? Translations.T("Across the town") : (MapSession.HasMap ? MapSession.Current.Districts.Find(district)?.Name : null) ?? district.ToString();

        // ---------- Policies ----------

        void PoliciesTab(VisualElement into, PoliticsWorld w)
        {
            PolicyBook book = PolicySession.Book;
            PolicyCatalog catalog = PolicySession.Catalog;
            if (book == null || catalog == null)
            {
                into.Add(Ui.Text("No policy is in force.", "os-dim"));
                return;
            }

            foreach (PolicyDefinition d in catalog.All)
            {
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(IconKind.Gavel).Classes("os-lead"));
                row.Add(Ui.Raw(Translations.T(d.Name), "os-politics-name", "os-grow"));

                var inForce = new List<PolicyInForce>();
                foreach (PolicyInForce p in book.All)
                {
                    if (p.Id == d.Id) inForce.Add(p);
                }

                // Town-wide: one button to propose it or to repeal it; a proposal goes through politics.
                if (d.Allows(0))
                {
                    PolicyInForce? here = null;
                    foreach (PolicyInForce p in inForce)
                    {
                        if (p.District == 0) here = p;
                    }

                    string id = d.Id;
                    Button button = here != null
                        ? Ui.IconButton(IconKind.Minus, "Propose repealing it across the town", () => Act(new RepealPolicyCommand(id, 0)))
                        : Ui.IconButton(IconKind.Plus, "Propose it across the town", () => Act(new EnactPolicyCommand(id, 0, null)));
                    button.name = "policy." + (here != null ? "repeal." : "enact.") + id;
                    row.Add(button);
                }

                card.Add(row);
                foreach (PolicyInForce p in inForce)
                {
                    var line = Ui.Box("os-row");
                    line.Add(new Icon(IconKind.Check).Classes("os-lead-sm"));
                    string text = PlaceName(p.District);
                    if (d.Value.Has) text += ", " + (d.Value.IsChoice ? Translations.T(d.ValueText(p.Value)) : d.ValueText(p.Value));
                    line.Add(Ui.Raw(text, "os-grow"));
                    if (p.District != 0)
                    {
                        string id = d.Id;
                        byte district = p.District;
                        line.Add(Ui.IconButton(IconKind.Minus, "Propose repealing it here", () => Act(new RepealPolicyCommand(id, district)), "os-lines-small"));
                    }

                    card.Add(line);
                }

                into.Add(card);
            }
        }

        // ---------- Agreements ----------

        static string PartnerName(NeighbourSet neighbours, byte number)
        {
            if (number == AgreementBook.Region) return Translations.T("the region");
            string name = neighbours?.Find(number)?.Name;
            return string.IsNullOrEmpty(name) ? Translations.T("neighbouring municipality {0}", number) : name;
        }

        void AgreementsTab(VisualElement into, PoliticsWorld w)
        {
            AgreementBook book = MapSession.HasMap ? AgreementSession.Of(MapSession.Current) : null;
            if (book == null || book.All.Count == 0)
            {
                into.Add(Ui.Text("No agreements with the neighbours or the region.", "os-dim"));
                return;
            }

            NeighbourSet neighbours = NeighbourSession.Of(MapSession.Current);
            foreach (Agreement a in book.All)
            {
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(IconKind.Handshake).Classes("os-lead"));
                row.Add(Ui.Raw(PartnerName(neighbours, a.Terms.Partner), "os-politics-name", "os-grow"));
                int id = a.Id;
                row.Add(Ui.IconButton(IconKind.Close, "End this agreement early", () => Act(new EndAgreementCommand(id)), "os-lines-small"));
                card.Add(row);
                var terms = Ui.Box("os-row");
                terms.Add(Ui.Raw(Translations.T(Agreements.KindName(a.Terms.Kind)), "os-grow"));
                terms.Add(Ui.Raw(MunicipalBudget.Money(a.LastMonthCents), a.LastMonthCents < 0 ? "os-politics-bad" : "os-politics-good"));
                terms.tooltip = Agreements.Describe(a.Terms);
                card.Add(terms);
                into.Add(card);
            }
        }

        // ---------- Permits and heritage ----------

        readonly int[] m_ConfirmingPermit = new int[1];

        void PermitsTab(VisualElement into, PoliticsWorld w)
        {
            into.Add(Ui.Text("Extraction permits", "os-h3"));
            List<ExtractionPermitsView.Item> items = ExtractionPermitsView.Items();
            if (items.Count == 0) into.Add(Ui.Text("No environmental permits: no quarry, mine or field can open.", "os-dim"));
            foreach (ExtractionPermitsView.Item item in items)
            {
                var card = Ui.Box("os-politics-card");
                card.Add(Ui.Raw(item.Text, "os-wrap"));
                if (item.PermitId != 0) card.Add(ExtractionPermitsView.GiveUpButton(item.PermitId, m_ConfirmingPermit));
                into.Add(card);
            }

            into.Add(Ui.Text("Heritage", "os-h3"));
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            int listed = world != null && world.IsCreated ? HeritageProtection.ListedCount(world.EntityManager) : 0;
            var heritage = Ui.Box("os-row");
            heritage.Add(new Icon(IconKind.Building).Classes("os-lead"));
            heritage.Add(Ui.Raw(listed.ToString("#,0"), "os-politics-name"));
            Ui.LocaliseTooltip(heritage, "Listed buildings: protected from demolition unless politics agrees");
            into.Add(heritage);
        }
    }
}
