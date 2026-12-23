using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The politics panel's interest groups (issue #756): a picture per group,
    /// its mood towards the mayor as a bar, a picture and a bar per demand with
    /// a button to promise it while the campaign is open, and the party it
    /// endorses. Names and figures are in the tooltips. Also the sides the
    /// groups take on a proposal's card, and its way to the map (issue #757).
    /// </summary>
    public sealed partial class PoliticsHud
    {
        /// <summary>Neighbourhood associations shown before the rest are asked for: the largest.</summary>
        const int AssociationsShown = 8;

        bool m_AllAssociations;

        internal static IconKind GroupIcon(InterestGroupKind kind) =>
            kind == InterestGroupKind.Business ? IconKind.Shop : kind == InterestGroupKind.Environment ? IconKind.Trees : IconKind.Home;

        void GroupsTab(VisualElement into, PoliticsWorld w)
        {
            if (w.Groups.Count == 0)
            {
                into.Add(Ui.Text("Residents organise once the town has enough of them.", "os-dim"));
                return;
            }

            // What the campaign may still promise, worked out once for every demand's button.
            List<PromiseSpec> options = w.InCampaign && w.CampaignPromisesMade(w.PlayerPartyId) < PoliticsWorld.MaxCampaignPromises
                ? w.PromiseOptions() : new List<PromiseSpec>();
            foreach (InterestGroup g in w.Groups.Where(g => g.Kind != InterestGroupKind.Neighbourhood)) into.Add(GroupCard(w, g, options));
            List<InterestGroup> associations = w.Groups.Where(g => g.Kind == InterestGroupKind.Neighbourhood)
                .OrderByDescending(g => g.Members).ThenBy(g => g.Id).ToList();
            foreach (InterestGroup g in m_AllAssociations ? associations : associations.Take(AssociationsShown)) into.Add(GroupCard(w, g, options));
            if (associations.Count <= AssociationsShown) return;
            var more = Ui.Box("os-row");
            more.Add(Ui.Box("os-grow"));
            more.Add(Ui.IconButton(m_AllAssociations ? IconKind.Minus : IconKind.Plus,
                m_AllAssociations ? "Show the largest associations only" : "Show every neighbourhood association", () =>
                {
                    m_AllAssociations = !m_AllAssociations;
                    Refresh();
                }, "os-quiet"));
            into.Add(more);
        }

        VisualElement GroupCard(PoliticsWorld w, InterestGroup g, List<PromiseSpec> options)
        {
            var card = Ui.Box("os-politics-card", "os-col");
            card.name = "politics.group." + g.Id;
            string name = g.Name.ToString();
            var head = Ui.Box("os-row");
            var icon = new Icon(GroupIcon(g.Kind)) { tooltip = name }.Classes("os-lead");
            icon.pickingMode = PickingMode.Position;
            head.Add(icon);
            head.Add(Bar(g.MoodBp, MoodClass(g.MoodBp),
                // TRANSLATORS: A tooltip in the politics hud. {0} is an interest group ("Residents of Alfama"); {1} is a percentage
                Translations.T("{0}: {1} happy with the mayor", name, Percent(g.MoodBp))));
            head.Add(Stat(IconKind.Residents, DisplayUnits.Number(g.Members), "Members who vote"));
            if (g.EndorsedParty >= 0 && g.EndorsedParty < w.Parties.Count)
            {
                Party party = w.Parties[g.EndorsedParty];
                VisualElement endorsed = Ui.Box("os-row");
                endorsed.Add(new Icon(IconKind.Megaphone).Classes("os-icon-sm"));
                VisualElement chip = Chip(party);
                // TRANSLATORS: A tooltip in the politics hud. {0} is a party an interest group asks its members to vote for
                chip.tooltip = Translations.T("Endorses {0}", party.Name);
                endorsed.Add(chip);
                head.Add(endorsed);
            }

            if (g.Kind == InterestGroupKind.Neighbourhood)
            {
                Core.Economy.MapPoint at = g.Centre;
                head.Add(Ui.IconButton(IconKind.Follow, "Show the neighbourhood", () => OpinionOverlay.LookAt(at), "os-quiet"));
            }

            card.Add(head);
            foreach (GroupDemand d in g.Demands) card.Add(DemandRow(w, g, d, options));
            return card;
        }

        VisualElement DemandRow(PoliticsWorld w, InterestGroup g, GroupDemand d, List<PromiseSpec> options)
        {
            var row = Ui.Box("os-row", "os-politics-promise");
            PromiseProgress progress = w.ProgressOf(g, d);
            string asks = d.Spec.Describe();
            // TRANSLATORS: A tooltip in the politics hud. {0} is what an interest group asks for ("Cleaner air"); {1} is how far along it is
            string tip = Translations.T("Asks for: {0}. {1}", asks, progress.Detail);
            var icon = new Icon(d.Spec.Kind == PromiseKind.BlockProject ? IconKind.Close : TopicIcon(d.Spec.Topic)) { tooltip = tip }.Classes("os-icon-sm", "os-lead");
            icon.pickingMode = PickingMode.Position;
            row.Add(icon);
            // Something not to do is held or not: its bar is the time it has held, which says little here.
            row.Add(Bar(progress.Holding ? (progress.Met ? 10_000 : 0) : progress.Bp, progress.Met ? "os-politics-good" : "os-politics-mid", tip));
            if (progress.Met)
            {
                row.Add(new Icon(IconKind.Check).Classes("os-icon-sm"));
            }

            if (!w.InCampaign) return row;
            PromiseSpec spec = d.Spec;
            bool promised = w.Promises.Any(p => p.PartyId == w.PlayerPartyId && p.Status == PromiseStatus.Open && !p.CoalitionTerm && p.Spec.Equals(spec));
            Button promise = Ui.IconButton(IconKind.Handshake, promised ? "You promised this" : "Promise this in the campaign",
                () => Act(new MakePromiseCommand(spec.Kind, spec.Target, spec.Topic)));
            promise.SetSelected(promised);
            promise.SetEnabled(!promised && options.Any(o => o.Equals(spec)));
            row.Add(promise);
            return row;
        }

        static string MoodClass(int bp) => bp >= 5_500 ? "os-politics-good" : bp <= 4_000 ? "os-politics-bad" : "os-politics-mid";

        /// <summary>The groups with a side on a proposal: each one's picture beside a thumb, its name on mouse-over; the associations of one side together.</summary>
        internal static VisualElement GroupSides(PoliticsWorld w, Proposal p)
        {
            VisualElement row = null;
            foreach (var sides in w.Groups.Where(g => p.SideOf(g) != 0).GroupBy(g => (g.Kind, side: p.SideOf(g))).OrderByDescending(s => s.Key.side).ThenByDescending(s => s.Key.Kind))
            {
                row ??= Ui.Box("os-row");
                bool backs = sides.Key.side > 0;
                var box = Ui.Box("os-stat", backs ? "os-politics-good" : "os-politics-bad");
                box.Add(new Icon(GroupIcon(sides.Key.Kind)));
                box.Add(new Icon(backs ? IconKind.ThumbsUp : IconKind.ThumbsDown).Classes("os-icon-sm"));
                string names = string.Join(", ", sides.Take(6).Select(g => g.Name.ToString()));
                if (sides.Count() > 6) names += "...";
                // TRANSLATORS: "Back it: {0}": A tooltip in the politics hud. {0} is a list of interest groups | "Object to it: {0}": A tooltip in the politics hud. {0} is a list of interest groups
                box.tooltip = backs ? Translations.T("Back it: {0}", names) : Translations.T("Object to it: {0}", names);
                row.Add(box);
            }

            return row;
        }
    }
}
