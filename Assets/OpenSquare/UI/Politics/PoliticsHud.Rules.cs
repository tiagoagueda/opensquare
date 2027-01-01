using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Politics manager's tabs for what was console-only (issue #488): the policies, proposed across the town or
    /// in a district with their value, and the permits, heritage and expropriation (the agreements are in
    /// PoliticsHud.Agreements.cs). Changes go through the same commands as the console's, so politics decides them
    /// as the rules say. Part of <see cref="PoliticsHud"/>.
    /// </summary>
    public sealed partial class PoliticsHud
    {
        static string PlaceName(byte district) =>
            district == 0 ? Translations.T("Across the town") : (MapSession.HasMap ? MapSession.Current.Districts.Find(district)?.Name : null) ?? district.ToString();

        // ---------- Policies ----------

        // The policy being proposed, its place and its value: kept across rebuilds of the page.
        string m_PolicyDraft;
        byte m_PolicyPlace;
        int m_PolicyValue;

        void PoliciesTab(VisualElement into, PoliticsWorld w)
        {
            PolicyBook book = PolicySession.Book;
            PolicyCatalog catalog = PolicySession.Catalog;
            if (book == null || catalog == null)
            {
                into.Add(Ui.Text("No policy is in force.", "os-dim"));
                return;
            }

            var districts = new List<byte>();
            if (MapSession.HasMap)
            {
                foreach (District district in MapSession.Current.Districts.All) districts.Add(district.Id);
            }

            // A Career game opens the policies by group as the town grows (#647); a locked one is greyed, with the step that opens it.
            Unity.Entities.World gameWorld = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            bool haveWorld = gameWorld != null && gameWorld.IsCreated;
            foreach (PolicyDefinition d in catalog.All)
            {
                string lockedWhy = haveWorld
                    ? Core.Rules.FeatureGate.CareerReason(gameWorld.EntityManager, Core.Setup.CareerMilestones.PolicyFeature(d.Category))
                      ?? Core.Rules.FeatureGate.PolicyRefusal(gameWorld.EntityManager, d.Id, d.Category, Core.GameSession.IsScenarioEditor)
                    : null;
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(IconKind.Gavel).Classes("os-lead"));
                Label name = Ui.Raw(Translations.T(d.Name), "os-politics-name", "os-grow");
                if (!string.IsNullOrEmpty(d.Description)) name.tooltip = Translations.T(d.Description);
                row.Add(name);

                var inForce = new List<PolicyInForce>();
                foreach (PolicyInForce p in book.All)
                {
                    if (p.Id == d.Id) inForce.Add(p);
                }

                // Town-wide in force: one button to propose repealing it; a proposal goes through politics.
                string id = d.Id;
                if (inForce.Exists(p => p.District == 0))
                {
                    Button repeal = Ui.IconButton(IconKind.Minus, "Propose repealing it across the town", () => Act(new RepealPolicyCommand(id, 0)));
                    repeal.name = "policy.repeal." + id;
                    int valueNow = inForce.Find(p => p.District == 0).Value;
                    Tooltips.SetExtra(repeal, () => VoteForecasts.Words(x => PolicyRequests.Repeal(d, PolicyPlace.City, valueNow, x.PlayerPartyId, null)));
                    row.Add(repeal);
                }

                // Propose it, or a new value: across the town or in a district, as the policy allows (#488).
                bool drafting = m_PolicyDraft == id;
                Button draft = Ui.IconButton(IconKind.Plus, "Propose it, across the town or in a district, or a new value", () =>
                {
                    if (lockedWhy != null)
                    {
                        return;
                    }

                    if (m_PolicyDraft == id)
                    {
                        m_PolicyDraft = null;
                    }
                    else
                    {
                        List<byte> places = PolicyDraft.Places(d, districts);
                        m_PolicyDraft = id;
                        m_PolicyPlace = places.Count > 0 ? places[0] : (byte)0;
                        m_PolicyValue = PolicyDraft.Start(d, ValueAt(book, id, m_PolicyPlace));
                    }

                    Refresh();
                });
                draft.name = "policy.draft." + id;
                if (lockedWhy != null)
                {
                    draft.AddToClassList("os-locked");
                    draft.tooltip = Hud.LockedBecause(Translations.T(d.Name), Translations.T(lockedWhy));
                }

                draft.SetSelected(drafting);
                row.Add(draft);

                card.Add(row);
                // What residents feel of it, at its usual value (issue #1791); the draft below shows its own.
                if (!drafting && VoteForecasts.Felt(PolicyRequests.Enact(d, PolicyPlace.City, d.DefaultValue, null, w.PlayerPartyId, null).CityImpactBp, null) is VisualElement felt) card.Add(felt);
                foreach (byte place in PolicyDraft.Places(d, districts))
                {
                    if (w.PendingFor(ProposalSubjects.Policy(id, place), w.PlayerPartyId) is not Proposal asked) continue;
                    PolicyRequests.ParseEffectTarget(asked.Effect.Target, out bool enact, out _, out _);
                    string value = PlaceName(place) + (enact && d.Value.Has ? ", " + (d.Value.IsChoice ? Translations.T(d.ValueText((int)asked.Effect.Value)) : d.ValueText((int)asked.Effect.Value)) : string.Empty);
                    card.Add(VoteForecasts.Pending(w, asked, value, Act));
                }

                foreach (PolicyInForce p in inForce)
                {
                    var line = Ui.Box("os-row");
                    line.Add(new Icon(IconKind.Check).Classes("os-lead-sm"));
                    string text = PlaceName(p.District);
                    if (d.Value.Has) text += ", " + (d.Value.IsChoice ? Translations.T(d.ValueText(p.Value)) : d.ValueText(p.Value));
                    line.Add(Ui.Raw(text, "os-grow"));
                    if (p.District != 0)
                    {
                        byte district = p.District;
                        int valueNow = p.Value;
                        Button here = Ui.IconButton(IconKind.Minus, "Propose repealing it here", () => Act(new RepealPolicyCommand(id, district)), "os-lines-small");
                        Tooltips.SetExtra(here, () => VoteForecasts.Words(x => PolicyRequests.Repeal(d, PolicyMechanisms.PlaceOf(d, district), valueNow, x.PlayerPartyId, null)));
                        line.Add(here);
                    }

                    card.Add(line);
                }

                if (drafting) PolicyDraftRows(card, w, book, d, districts);
                into.Add(card);
            }
        }

        static int? ValueAt(PolicyBook book, string id, byte place)
        {
            foreach (PolicyInForce p in book.All)
            {
                if (p.Id == id && p.District == place) return p.Value;
            }

            return null;
        }

        /// <summary>The place, the value and Propose, under the policy's card.</summary>
        void PolicyDraftRows(VisualElement card, PoliticsWorld w, PolicyBook book, PolicyDefinition d, List<byte> districts)
        {
            string id = d.Id;
            List<byte> places = PolicyDraft.Places(d, districts);
            if (places.Count == 0)
            {
                card.Add(Ui.Text("It applies in districts: draw one first, in Places.", "os-small", "os-dim", "os-wrap"));
                return;
            }

            if (!places.Contains(m_PolicyPlace)) m_PolicyPlace = places[0];
            if (places.Count > 1)
            {
                var names = new List<(string, bool)>();
                foreach (byte place in places) names.Add((PlaceName(place), true));
                Button where = Ui.Dropdown(names, () => places.IndexOf(m_PolicyPlace), i =>
                {
                    m_PolicyPlace = places[i];
                    m_PolicyValue = PolicyDraft.Start(d, ValueAt(book, id, m_PolicyPlace));
                    Refresh();
                });
                where.name = "policy.place." + id;
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                card.Add(Ui.Field("Where", where));
            }

            if (d.Value.Has && d.Value.IsChoice)
            {
                var choices = new List<(string, bool)>();
                for (int v = d.Value.Min; v <= d.Value.Max; v++) choices.Add((Translations.T(d.ValueText(v)), true));
                Button value = Ui.Dropdown(choices, () => m_PolicyValue - d.Value.Min, i =>
                {
                    m_PolicyValue = d.Value.Min + i;
                    Refresh();
                });
                value.name = "policy.value." + id;
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                card.Add(Ui.Field("Which", value));
            }
            else if (d.Value.Has)
            {
                // TRANSLATORS: A text in the politics hud, beside the gavel icon. Short text: keep the translation short too
                card.Add(TermStepper(IconKind.Gavel, d.ValueText(m_PolicyValue), "Its value",
                    () => m_PolicyValue = PolicyDraft.Move(d, m_PolicyValue, -1), () => m_PolicyValue = PolicyDraft.Move(d, m_PolicyValue, 1), "policy.value." + id));
            }

            byte at = m_PolicyPlace;
            int? chosen = d.Value.Has ? m_PolicyValue : (int?)null;
            // What residents would feel, and how the vote would go (issue #1791).
            int? now = ValueAt(book, id, at);
            if (now != (chosen ?? d.DefaultValue))
            {
                ProposalRequest request = PolicyRequests.Enact(d, PolicyMechanisms.PlaceOf(d, at), chosen ?? d.DefaultValue, now, w.PlayerPartyId, null);
                if (VoteForecasts.Felt(request.CityImpactBp, request.LocalImpactBp) is VisualElement felt) card.Add(felt);
                if (VoteForecasts.Row(w, request) is VisualElement forecast) card.Add(forecast);
            }

            // TRANSLATORS: A button label in the politics hud. Short text: keep the translation short too
            Button propose = Ui.Button("Propose", () =>
            {
                m_PolicyDraft = null;
                Act(new EnactPolicyCommand(id, at, chosen));
            });
            propose.name = "policy.enact." + id;
            card.Add(propose);
        }

        // ---------- Permits and heritage ----------

        readonly int[] m_ConfirmingPermit = new int[1];

        void PermitsTab(VisualElement into, PoliticsWorld w)
        {
            // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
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

            // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
            into.Add(Ui.Text("Heritage", "os-h3"));
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            int listed = world != null && world.IsCreated ? HeritageProtection.ListedCount(world.EntityManager) : 0;
            var heritage = Ui.Box("os-row");
            heritage.Add(new Icon(IconKind.Building).Classes("os-lead"));
            heritage.Add(Ui.Raw(listed.ToString("#,0"), "os-politics-name"));
            Ui.LocaliseTooltip(heritage, "Listed buildings: protected from demolition unless politics agrees");
            into.Add(heritage);
            SelectedBuildingCard(into);
        }

        /// <summary>The building whose card is open, when one is (<see cref="m_ShownBuilding"/> notices a new one).</summary>
        Entity m_ShownBuilding;

        /// <summary>
        /// The selected building (#488): listing it or lifting its listing, and expropriating it, with or without
        /// pulling it down. Each is a proposal through politics, the console's <c>heritage</c> and <c>expropriate</c>.
        /// </summary>
        void SelectedBuildingCard(VisualElement into)
        {
            Entity building = SelectedBuilding.Get(out EntityManager em);
            m_ShownBuilding = building;
            if (building == Entity.Null)
            {
                into.Add(SelectedBuilding.Hint("Select a building on the map to list it as heritage or to expropriate it."));
                return;
            }

            float2 at = SelectedBuilding.Point(em, building);
            var card = Ui.Box("os-politics-card", "os-col");
            var row = Ui.Box("os-row");
            row.Add(new Icon(IconKind.Building).Classes("os-lead"));
            row.Add(Ui.Raw(SelectedBuilding.Name(em, building), "os-politics-name", "os-grow"));
            card.Add(row);

            bool listed = HeritageProtection.IsListed(em, building);
            bool area = HeritageProtection.InHeritageArea(em, building);
            var heritage = Ui.Box("os-row");
            heritage.Add(new Icon(listed || area ? IconKind.Notable : IconKind.Building).Classes("os-lead-sm"));
            string state = listed && area ? Translations.T("Listed, and in a protected heritage area")
                // TRANSLATORS: "Listed": A text in the politics hud. Short text: keep the translation short too | "Not protected": A text in the politics hud. Short text: keep the translation short too
                : listed ? Translations.T("Listed") : area ? Translations.T("In a protected heritage area") : Translations.T("Not protected");
            heritage.Add(Ui.Raw(state, "os-small", "os-grow"));
            Button change = listed
                ? Ui.IconButton(IconKind.Minus, "Propose lifting its listing: decided like a heritage demolition", () => Act(new SetHeritageListingCommand(at, false)), "os-lines-small")
                : Ui.IconButton(IconKind.Plus, "Propose listing it: protected from demolition", () => Act(new SetHeritageListingCommand(at, true)), "os-lines-small");
            change.name = listed ? "heritage.delist" : "heritage.list";
            Building shown = em.GetComponentData<Building>(building);
            var spot = new MapPoint((int)math.round(at.x), (int)math.round(at.y));
            Tooltips.SetExtra(change, () => VoteForecasts.Words(w => listed
                ? HeritageListing.DelistRequest(w.PlayerPartyId, shown.BuiltYear, spot, null)
                : HeritageListing.ListRequest(w.PlayerPartyId, shown.BuiltYear, spot, null)));
            heritage.Add(change);
            card.Add(heritage);

            var expropriation = Ui.Box("os-row");
            expropriation.Add(new Icon(IconKind.Gavel).Classes("os-lead-sm"));
            string refusal = Expropriation.Refusal(ExpropriationOps.OwnerOf(em, building));
            if (refusal != null)
            {
                expropriation.Add(Ui.Raw(Translations.T(refusal), "os-small", "os-dim", "os-grow", "os-wrap"));
            }
            else
            {
                Building b = em.GetComponentData<Building>(building);
                long compensation = Expropriation.CompensationCents(b.FloorArea, b.Plot.Area);
                int households = ExpropriationOps.HouseholdsIn(em, building);
                string Forecast(bool demolish) => VoteForecasts.Words(w => Expropriation.Request(w.PlayerPartyId, b.Homes, households, b.Jobs, compensation, spot, demolish, null));
                string money = MunicipalBudget.Money(compensation);
                var price = Ui.Raw(money, "os-small", "os-grow");
                Ui.LocaliseTooltip(price, "Compensation to the owner");
                expropriation.Add(price);
                Button take = Ui.IconButton(IconKind.Gavel, "Propose expropriating it, for its compensation", () => Act(new ExpropriateBuildingCommand(at, false)), "os-lines-small");
                take.name = "expropriate";
                Tooltips.SetExtra(take, () => Forecast(false));
                expropriation.Add(take);
                Button down = Ui.IconButton(IconKind.Demolish, "Propose expropriating it and pulling it down", () => Act(new ExpropriateBuildingCommand(at, true)), "os-lines-small");
                down.name = "expropriate.demolish";
                Tooltips.SetExtra(down, () => Forecast(true));
                expropriation.Add(down);
            }

            card.Add(expropriation);
            into.Add(card);
        }
    }
}
