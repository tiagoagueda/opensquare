using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Chronicle;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The mayor's legacy (issue #656): the player's totals, then a row per
    /// term, newest first, in pictures. Figures and names come on mouse-over.
    /// Used by the politics panel, the scenario debrief and retiring from the
    /// pause menu. Reads only.
    /// </summary>
    public static class LegacyView
    {
        /// <summary>The most landmark pictures on a term's row; the rest are counted.</summary>
        const int LandmarksShown = 8;

        public static VisualElement Build(PoliticsWorld w) => Build(w, ChronicleSession.Current.Events);

        public static VisualElement Build(PoliticsWorld w, IReadOnlyList<ChronicleEvent> events)
        {
            var box = Ui.Box("os-col");
            List<TermRecord> terms = w.LegacyTerms();
            LegacySummary s = MayorLegacy.Summarise(terms, w.PlayerPartyId, events);
            var totals = Ui.Box("os-row", "os-wrap-items");
            totals.name = "legacy.totals";
            totals.Add(Stat(IconKind.Mayor, DisplayUnits.Number(s.Terms), "Your terms as mayor"));
            // TRANSLATORS: A mouse-over on a count of campaign promises, beside a tick. Short text: keep the translation short too
            totals.Add(Stat(IconKind.CheckCircle, DisplayUnits.Number(s.Kept), "Promises kept"));
            // TRANSLATORS: A mouse-over on a count of campaign promises, beside a cross. Short text: keep the translation short too
            totals.Add(Stat(IconKind.Close, DisplayUnits.Number(s.Broken), "Promises broken"));
            totals.Add(Stat(IconKind.Opinion, s.BestApprovalBp < 0 ? "-" : Percent(s.BestApprovalBp), "Your best approval"));
            totals.Add(Stat(IconKind.Statistics, DisplayUnits.Number(s.Landmarks), "Big builds in your terms"));
            // TRANSLATORS: A mouse-over on a count: how often the player won the office of mayor back after losing it. Short text: keep the translation short too
            if (s.Comebacks > 0) totals.Add(Stat(IconKind.Trophy, DisplayUnits.Number(s.Comebacks), "Comebacks"));
            box.Add(totals);

            for (int i = terms.Count - 1; i >= 0; i--) box.Add(Row(w, terms, i, events));
            return box;
        }

        static VisualElement Row(PoliticsWorld w, List<TermRecord> terms, int index, IReadOnlyList<ChronicleEvent> events)
        {
            TermRecord t = terms[index];
            bool mine = t.PartyId == w.PlayerPartyId;
            var row = Ui.Box("os-row", "os-wrap-items");
            row.name = "legacy.term";
            if (!mine) row.AddToClassList("os-dim");

            Party party = w.Parties[t.PartyId];
            var chip = Ui.Box("os-party-chip", "os-party-" + party.Colour.ToString().ToLowerInvariant());
            string from = t.StartDay == TermRecord.UnknownDay ? "-" : Date(t.StartDay);
            var who = Ui.Box("os-row");
            who.Add(chip);
            who.Add(new Icon(t.How == TermEnd.NoConfidence ? IconKind.Gavel : t.How == TermEnd.Election ? IconKind.Vote : IconKind.Clock).Classes("os-icon-sm"));
            who.Add(Ui.Raw(t.StartDay == TermRecord.UnknownDay ? "-" : Year(t.StartDay), "os-small"));
            // TRANSLATORS: The mouse-over of a mayor's term. {0} is a party; {1} and {2} are dates
            who.tooltip = Translations.T("{0}: {1} to {2}", party.Name, from, Date(t.EndDay))
                // TRANSLATORS: The mouse-over of a mayor's term, a term ended by a motion of no confidence
                + (t.How == TermEnd.NoConfidence ? "\n" + Translations.T("Ended by a motion of no confidence") : string.Empty);
            row.Add(who);

            var track = Ui.Box("os-politics-bar", "os-grow");
            track.style.minWidth = 80f; // the counts and pictures beside it wrap before it is squeezed away
            var fill = Ui.Box("os-politics-bar-fill", t.ApprovalBp >= 5_000 ? "os-politics-good" : "os-politics-mid");
            fill.style.width = Length.Percent(Mathf.Clamp(t.ApprovalBp / 100f, 0f, 100f));
            track.Add(fill);
            track.tooltip = t.ApprovalBp < 0 ? Translations.T("No approval recorded")
                // TRANSLATORS: The mouse-over of a term's approval bar. {0}, {1} and {2} are percentages
                : Translations.T("Approval: {0} on average, {1} at best, {2} at the end", Percent(t.ApprovalBp), Percent(t.BestApprovalBp), Percent(t.EndApprovalBp));
            row.Add(track);

            // TRANSLATORS: A mouse-over on a count of campaign promises, beside a tick. Short text: keep the translation short too
            row.Add(Stat(IconKind.CheckCircle, DisplayUnits.Number(t.Kept), "Promises kept"));
            // TRANSLATORS: A mouse-over on a count of campaign promises, beside a cross. Short text: keep the translation short too
            row.Add(Stat(IconKind.Close, DisplayUnits.Number(t.Broken), "Promises broken"));

            List<ChronicleEvent> built = MayorLegacy.Landmarks(events, t);
            var landmarks = Ui.Box("os-row");
            foreach (ChronicleEvent e in built.Take(LandmarksShown))
            {
                var mark = new Icon(IconKind.Statistics).Classes("os-icon-sm");
                mark.tooltip = e.Describe();
                landmarks.Add(mark);
            }

            if (built.Count > LandmarksShown) landmarks.Add(Ui.Raw("+" + DisplayUnits.Number(built.Count - LandmarksShown), "os-tiny"));
            row.Add(landmarks);

            if (mine && MayorLegacy.IsComeback(terms, index, w.PlayerPartyId))
            {
                var comeback = new Icon(IconKind.Trophy).Classes("os-icon-sm");
                Ui.LocaliseTooltip(comeback, "A comeback: you won the office back");
                row.Add(comeback);
            }

            return row;
        }

        static VisualElement Stat(IconKind icon, string value, [Localised] string tooltip)
        {
            var box = Ui.Box("os-stat");
            box.Add(new Icon(icon));
            box.Add(Ui.Raw(value, "os-stat-value"));
            Ui.LocaliseTooltip(box, tooltip);
            return box;
        }

        static string Date(long day) => GameDates.Day(day * GameCalendar.MsPerDay);

        static string Year(long day)
        {
            GameCalendar.CivilFromDays(day, out int year, out _, out _);
            return year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Percent(long bp) => DisplayUnits.Number(bp / 100.0, "0") + " %";
    }
}
