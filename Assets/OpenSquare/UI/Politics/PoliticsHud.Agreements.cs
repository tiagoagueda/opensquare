using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Politics manager's Agreements tab (issues #336, #488): the agreements in force with the neighbours and
    /// the region, the talks under way with an offer to take, and terms to propose. The terms start at the
    /// partner's own first word (<see cref="AgreementDraft"/>); proposing sends the console's
    /// <see cref="NegotiateAgreementCommand"/>, and the answer comes back as news and in the talks.
    /// Part of <see cref="PoliticsHud"/>.
    /// </summary>
    public sealed partial class PoliticsHud
    {
        // The terms being drawn up: kept across rebuilds of the page.
        byte m_DraftPartner = byte.MaxValue;
        AgreementKind m_DraftKind = AgreementKind.WasteDisposal;
        AgreementSide m_DraftSide = AgreementSide.CityProvides;
        AgreementTerms m_Draft;
        bool m_HasDraft;

        static string PartnerName(NeighbourSet neighbours, byte number)
        {
            // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
            if (number == AgreementBook.Region) return Translations.T("the region");
            string name = neighbours?.Find(number)?.Name;
            // TRANSLATORS: A text in the politics hud. {0} is the number
            return string.IsNullOrEmpty(name) ? Translations.T("neighbouring municipality {0}", number) : name;
        }

        static IconKind KindIcon(AgreementKind kind) => kind switch
        {
            AgreementKind.WasteDisposal => IconKind.Freight,
            AgreementKind.SharedTransit => IconKind.BusLine,
            AgreementKind.EmergencyCover => IconKind.Hospital,
            AgreementKind.CostSharing => IconKind.Construction,
            _ => IconKind.Grant,
        };

        static bool TryClock(out SimClock clock)
        {
            clock = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1) return false;
            clock = q.GetSingleton<SimClock>();
            return true;
        }

        void AgreementsTab(VisualElement into, PoliticsWorld w)
        {
            if (!MapSession.HasMap || !TryClock(out SimClock clock))
            {
                into.Add(Ui.Text("No map is open.", "os-dim"));
                return;
            }

            TerrainMap map = MapSession.Current;
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            NeighbourSet neighbours = NeighbourSession.For(map, map.Territory, clock.WorldSeed);
            AgreementBook book = AgreementSession.Of(map);

            // In force.
            if (book == null || book.All.Count == 0) into.Add(Ui.Text("No agreements with the neighbours or the region.", "os-dim"));
            if (book != null)
            {
                foreach (Agreement a in book.All)
                {
                    var card = Ui.Box("os-politics-card");
                    var row = Ui.Box("os-row");
                    row.Add(new Icon(KindIcon(a.Terms.Kind)).Classes("os-lead"));
                    row.Add(Ui.Raw(PartnerName(neighbours, a.Terms.Partner), "os-politics-name", "os-grow"));
                    long left = a.EndMonth - Math.Max(month, a.StartMonth);
                    // TRANSLATORS: A text in the politics hud (element os-tiny). {0} is the count
                    row.Add(Ui.Raw(Translations.N(left, "{0} month left", "{0} months left"), "os-tiny", "os-dim"));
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

                Talks(into, book, neighbours, month);
                RegionCards(into, book, month);
            }

            Propose(into, book ?? new AgreementBook(clock.WorldSeed), neighbours, month);
        }

        /// <summary>Talks broken off, and the partners' counter-proposals and own approaches, each with Accept.</summary>
        void Talks(VisualElement into, AgreementBook book, NeighbourSet neighbours, long month)
        {
            bool any = false;
            foreach (AgreementTalks t in book.Talks)
            {
                bool cooling = month < t.CooldownUntil;
                if (!cooling && !t.HasOffer) continue;
                // TRANSLATORS: A label in the politics hud (element os-h3). Short text: keep the translation short too
                if (!any) into.Add(Ui.Text("Talks", "os-h3"));
                any = true;
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(KindIcon(t.Kind)).Classes("os-lead"));
                row.Add(Ui.Raw(PartnerName(neighbours, t.Partner), "os-politics-name", "os-grow"));
                if (cooling)
                {
                    // TRANSLATORS: A text in the politics hud (element os-tiny). {0} is the count
                    row.Add(Ui.Raw(Translations.N(t.CooldownUntil - month, "Broken off: {0} month before they talk again", "Broken off: {0} months before they talk again"),
                        "os-tiny", "os-dim"));
                    card.Add(row);
                }
                else
                {
                    AgreementTerms offer = t.Offer;
                    Button accept = Ui.IconButton(IconKind.Check, "Accept their terms", () => Act(new NegotiateAgreementCommand(offer)));
                    accept.name = "agreement.accept." + t.Partner + "." + (int)t.Kind;
                    row.Add(accept);
                    card.Add(row);
                    string who = t.OfferUntil != 0
                        // TRANSLATORS: A text in the politics hud. {0} is the describe
                        ? Translations.T("They offer: {0}", Agreements.Describe(t.Offer))
                        // TRANSLATORS: A text in the politics hud. {0} is the round; {1} is the counter rounds; {2} is the describe
                        : Translations.T("They counter (round {0} of {1}): {2}", t.Round, AgreementBook.CounterRounds, Agreements.Describe(t.Offer));
                    card.Add(Ui.Raw(who, "os-small", "os-wrap"));
                }

                into.Add(card);
            }
        }

        /// <summary>
        /// The region's president (issue #1408): the region's offers, each with Accept, and the
        /// town's requests waiting for an answer; the president grants or refuses them here.
        /// </summary>
        void RegionCards(VisualElement into, AgreementBook book, long month)
        {
            if (book.RegionOffers.Count == 0 && book.RegionAsks.Count == 0) return;
            // TRANSLATORS: A heading in the politics panel's agreements: the regional president's offers and the requests waiting for them (issue #1408). Short text: keep the translation short too
            into.Add(Ui.Text("The region", "os-h3"));
            bool president = GovernanceSession.LocalMay(Permissions.RegionFunding) && RegionalOffice.Played(Permissions.RegionFunding);
            foreach (RegionOffer o in book.RegionOffers)
            {
                if (month >= o.UntilMonth) continue;
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(KindIcon(o.Terms.Kind)).Classes("os-lead"));
                // TRANSLATORS: A text in the politics panel: an offer of the region's stands this many more months (issue #1408). {0} is the count
                row.Add(Ui.Raw(Translations.N(o.UntilMonth - month, "Offer: {0} month left", "Offer: {0} months left"), "os-grow", "os-tiny"));
                AgreementTerms terms = o.Terms;
                // TRANSLATORS: A button tooltip in the politics panel: the town takes up the region's offer of co-funding (issue #1408)
                Button accept = Ui.IconButton(IconKind.Check, "Accept the region's offer", () => Act(new NegotiateAgreementCommand(terms)));
                accept.name = "agreement.region.offer." + o.Id; // for scripted runs (-osuiscript)
                row.Add(accept);
                card.Add(row);
                card.tooltip = Agreements.Describe(o.Terms);
                into.Add(card);
            }

            foreach (RegionAsk a in book.RegionAsks)
            {
                var card = Ui.Box("os-politics-card");
                var row = Ui.Box("os-row");
                row.Add(new Icon(KindIcon(a.Terms.Kind)).Classes("os-lead"));
                long left = Math.Max(0, a.Month + AgreementBook.RegionAnswerMonths - month);
                // TRANSLATORS: A text in the politics panel: a request for regional co-funding waits this many more months for the regional president (issue #1408). {0} is the count
                row.Add(Ui.Raw(Translations.N(left, "Asked: {0} month to answer", "Asked: {0} months to answer"), "os-grow", "os-tiny"));
                if (president)
                {
                    int id = a.Id;
                    // TRANSLATORS: A button tooltip in the politics panel: the regional president grants the town's request (issue #1408)
                    Button grant = Ui.IconButton(IconKind.Check, "Grant the request", () => Act(new AnswerRegionalFundingCommand(id, true)));
                    grant.name = "agreement.region.grant." + id;
                    row.Add(grant);
                    // TRANSLATORS: A button tooltip in the politics panel: the regional president refuses the town's request (issue #1408)
                    Button refuse = Ui.IconButton(IconKind.Close, "Refuse the request", () => Act(new AnswerRegionalFundingCommand(id, false)));
                    refuse.name = "agreement.region.refuse." + id;
                    row.Add(refuse);
                }

                card.Add(row);
                card.tooltip = Agreements.Describe(a.Terms);
                into.Add(card);
            }
        }

        /// <summary>Terms to propose: a partner, a kind, who gives it, then the figure, the amount and the term with − and +.</summary>
        void Propose(VisualElement into, AgreementBook book, NeighbourSet neighbours, long month)
        {
            into.Add(Ui.Text("Propose an agreement", "os-h3"));
            int people = EconomySession.Current?.Services.Households.Population ?? 0;

            var partners = new List<AgreementPartner>();
            foreach (AgreementPartner n in Agreements.Neighbours(neighbours))
            {
                if (Agreements.Partner(neighbours, n.Number, people, out AgreementPartner p)) partners.Add(p);
            }

            Agreements.Partner(neighbours, AgreementBook.Region, people, out AgreementPartner region);
            partners.Add(region);

            int chosen = partners.FindIndex(p => p.Number == m_DraftPartner);
            if (chosen < 0)
            {
                chosen = 0;
                m_DraftPartner = partners[0].Number;
                m_HasDraft = false;
            }

            AgreementPartner partner = partners[chosen];
            IReadOnlyList<AgreementKind> kinds = AgreementDraft.KindsWith(partner.Number);
            if (!Contains(kinds, m_DraftKind))
            {
                m_DraftKind = kinds[0];
                m_HasDraft = false;
            }

            if (!m_HasDraft || m_Draft.Partner != partner.Number || m_Draft.Kind != m_DraftKind)
            {
                m_Draft = AgreementDraft.Start(book, partner, m_DraftKind, m_DraftSide, people, month);
                m_HasDraft = true;
            }

            var card = Ui.Box("os-politics-card", "os-col");

            // The partner.
            var names = new List<(string, bool)>();
            foreach (AgreementPartner p in partners) names.Add((PartnerName(neighbours, p.Number), true));
            Button partnerField = Ui.Dropdown(names, () => partners.FindIndex(p => p.Number == m_DraftPartner), i =>
            {
                m_DraftPartner = partners[i].Number;
                m_HasDraft = false;
                Refresh();
            });
            partnerField.name = "agreement.partner";
            // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
            card.Add(Ui.Field("Partner", partnerField));

            // The kind, as pictures.
            var kindRow = Ui.Box("os-row", "os-wrap-items");
            foreach (AgreementKind kind in kinds)
            {
                AgreementKind k = kind;
                var b = new Button(() =>
                {
                    m_DraftKind = k;
                    m_HasDraft = false;
                    Refresh();
                });
                b.AddToClassList("os-icon-button");
                b.Add(new Icon(KindIcon(k)));
                b.tooltip = Translations.T(Agreements.KindName(k));
                b.name = "agreement.kind." + (int)k;
                b.SetSelected(k == m_DraftKind);
                kindRow.Add(b);
            }

            card.Add(kindRow);

            if (AgreementDraft.HasSide(m_DraftKind))
            {
                VisualElement side = Ui.Segmented(new List<(AgreementSide, string)>
                {
                    (AgreementSide.CityProvides, Translations.Mark("The city gives it")),
                    (AgreementSide.PartnerProvides, Translations.Mark("The partner gives it")),
                }, () => m_DraftSide, v =>
                {
                    m_DraftSide = v;
                    m_HasDraft = false;
                    Refresh();
                });
                card.Add(side);
            }

            // The figure: a share, or a price a tonne or a month.
            string figure = Agreements.IsShare(m_Draft.Kind)
                ? DisplayUnits.Permille(m_Draft.SharePermille)
                : m_Draft.Kind == AgreementKind.WasteDisposal ? DisplayUnits.PricePerMass(m_Draft.PriceCents / 100.0) : MunicipalBudget.Money(m_Draft.PriceCents);
            card.Add(TermStepper(IconKind.Money, figure,
                Agreements.IsShare(m_Draft.Kind) ? "The partner's share" : m_Draft.Kind == AgreementKind.WasteDisposal ? "Price a tonne" : "Fee a month",
                () => m_Draft = AgreementDraft.MoveFigure(m_Draft, -1), () => m_Draft = AgreementDraft.MoveFigure(m_Draft, 1), "agreement.figure"));

            if (Agreements.HasQuantity(m_Draft.Kind))
            {
                long most = book.MaxQuantity(m_Draft.Kind, m_Draft.Side, partner, people, month);
                string amount = m_Draft.Kind == AgreementKind.WasteDisposal ? DisplayUnits.Mass(m_Draft.Quantity) : MunicipalBudget.Money(m_Draft.Quantity);
                card.Add(TermStepper(m_Draft.Kind == AgreementKind.WasteDisposal ? IconKind.Freight : IconKind.Grant, amount,
                    m_Draft.Kind == AgreementKind.WasteDisposal ? "Waste a month" : "The most they pay in all",
                    () => m_Draft = AgreementDraft.MoveQuantity(m_Draft, -1, most), () => m_Draft = AgreementDraft.MoveQuantity(m_Draft, 1, most), "agreement.amount"));
            }

            if (Agreements.IsFunding(m_Draft.Kind))
            {
                var tags = new List<(string, bool)>();
                foreach (string tag in Agreements.Tags) tags.Add((Translations.T(Agreements.TagName(tag)), true));
                Button tagField = Ui.Dropdown(tags, () => Array.IndexOf(Agreements.Tags, m_Draft.Tag), i =>
                {
                    m_Draft.Tag = Agreements.Tags[i];
                    Refresh();
                });
                // TRANSLATORS: A text in the politics hud. Short text: keep the translation short too
                card.Add(Ui.Field("Construction", tagField));
            }

            // TRANSLATORS: A text in the politics hud, beside the calendar icon. {0} is the count
            card.Add(TermStepper(IconKind.Calendar, Translations.N(m_Draft.Months, "{0} month", "{0} months"), "How long it runs",
                () => m_Draft = AgreementDraft.MoveMonths(m_Draft, -1), () => m_Draft = AgreementDraft.MoveMonths(m_Draft, 1), "agreement.months"));

            card.Add(Ui.Raw(Agreements.Describe(m_Draft), "os-small", "os-dim", "os-wrap"));
            AgreementTerms terms = m_Draft;
            // TRANSLATORS: A button label in the politics hud. Short text: keep the translation short too
            Button propose = Ui.Button("Propose", () => Act(new NegotiateAgreementCommand(terms)));
            propose.name = "agreement.propose";
            string refusal = book.Check(terms, partner, month);
            propose.SetEnabled(refusal == null);
            if (refusal != null) card.Add(Ui.Raw(Translations.T(refusal), "os-small", "os-politics-bad", "os-wrap"));
            card.Add(propose);
            into.Add(card);
        }

        /// <summary>A value with − and + either side; each press changes the draft and shows the page again.</summary>
        VisualElement TermStepper(IconKind icon, string value, [Localised] string tooltip, Action less, Action more, string name)
        {
            var row = Ui.Box("os-row");
            row.Add(new Icon(icon).Classes("os-lead"));
            // TRANSLATORS: A button label in the politics hud, beside the minus icon. Short text: keep the translation short too
            Button minus = Ui.IconButton(IconKind.Minus, "Less", () =>
            {
                less();
                Refresh();
            }, "os-lines-small");
            minus.name = name + ".less";
            row.Add(minus);
            row.Add(Ui.Raw(value, "os-politics-name"));
            // TRANSLATORS: A button label in the politics hud, beside the plus icon. Short text: keep the translation short too
            Button plus = Ui.IconButton(IconKind.Plus, "More", () =>
            {
                more();
                Refresh();
            }, "os-lines-small");
            plus.name = name + ".more";
            row.Add(plus);
            Ui.LocaliseTooltip(row, tooltip);
            return row;
        }

        static bool Contains(IReadOnlyList<AgreementKind> kinds, AgreementKind kind)
        {
            foreach (AgreementKind k in kinds)
            {
                if (k == kind) return true;
            }

            return false;
        }
    }
}
