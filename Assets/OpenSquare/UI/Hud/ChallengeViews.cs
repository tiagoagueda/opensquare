using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A state challenge as the goal card and the budget panel show it (issue
    /// #651, docs/UI.md "Next-goal card"): its picture, a progress bar once it
    /// is under way, a tick and a cross while it is offered; its words, reward,
    /// deadline and figures on mouse-over. Reads only.
    /// </summary>
    public static class ChallengeViews
    {
        public static ChallengeRule RuleOf(string id)
        {
            IReadOnlyList<ChallengeRule> rules = Rules.Current?.Challenges;
            if (rules == null) return null;
            foreach (ChallengeRule r in rules)
            {
                if (r.Id == id) return r;
            }

            return null;
        }

        public static string Words(string id)
        {
            ChallengeRule r = RuleOf(id);
            return r != null && r.Name.Length > 0 ? Translations.T(r.Name) : id;
        }

        static string Picture(string id) => RuleOf(id)?.Picture ?? "trophy";

        /// <summary>0 to 10 000, from the statistics now; 0 when the ruleset no longer has it.</summary>
        public static int Progress(string id)
        {
            ChallengeRule r = RuleOf(id);
            return r == null ? 0 : ChallengeProgress.Of(r.Goal, ChallengeSystem.Read);
        }

        /// <summary>"March 2031": a month number (months since January 1970).</summary>
        public static string Month(int month) =>
            Translations.T("{0} {1}", GameDates.MonthName(month % 12 + 1), (1970 + month / 12).ToString("0", System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>One part of the goal: where the figure is and where it must get to.</summary>
        static string Part(GoalPart part)
        {
            double? now = ChallengeSystem.Read(part.Stat);
            string Show(double v) => RuleStats.UnitOf(part.Stat) switch
            {
                StatUnit.ShareBp => DisplayUnits.Number(v * 100.0, "0.#") + " %",
                StatUnit.MoneyCents => DisplayUnits.Money(v),
                _ => DisplayUnits.Number(v, "#,0.#"),
            };
            string target = Show(part.Target);
            string have = now.HasValue ? Show(now.Value) : "?";
            return part.AtMost
                // TRANSLATORS: A text in the challenge views. {0} is the stat; {1} is the have; {2} is the target
                ? Translations.T("{0}: {1} now, at most {2}", part.Stat, have, target)
                // TRANSLATORS: A text in the challenge views. {0} is the stat; {1} is the have; {2} is the target
                : Translations.T("{0}: {1} now, at least {2}", part.Stat, have, target);
        }

        /// <summary>The mouse-over: the words, the reward, the deadline, the figures.</summary>
        public static string Tooltip(ChallengeEntry e)
        {
            // TRANSLATORS: A text in the challenge views. {0} is an amount of money
            var lines = new List<string> { Words(e.Id), Translations.T("Reward: {0}, paid in full when it is met", MunicipalBudget.Money(e.RewardCents)) };
            switch (e.State)
            {
                case ChallengeState.Offered:
                    // TRANSLATORS: A text in the challenge views. {0} is the count
                    lines.Add(Translations.N(e.DeadlineMonths, "{0} month to meet it once accepted", "{0} months to meet it once accepted"));
                    // TRANSLATORS: A text in the challenge views. {0} is the month
                    lines.Add(Translations.T("The offer stands until {0}", Month(e.OfferedMonth + ChallengeBook.LapseMonths)));
                    break;
                case ChallengeState.Accepted:
                    // TRANSLATORS: A text in the challenge views. {0} is the month
                    lines.Add(Translations.T("By {0}; missing it costs nothing", Month(e.DeadlineMonth)));
                    break;
                // TRANSLATORS: A text in the challenge views. {0} is the month
                case ChallengeState.Met: lines.Add(Translations.T("Met in {0}", Month(e.ClosedMonth))); break;
                // TRANSLATORS: A text in the challenge views. {0} is the month
                case ChallengeState.Missed: lines.Add(Translations.T("Missed in {0}", Month(e.ClosedMonth))); break;
                // TRANSLATORS: A text in the challenge views. {0} is the month
                case ChallengeState.Declined: lines.Add(Translations.T("Declined in {0}", Month(e.ClosedMonth))); break;
                default: lines.Add(Translations.T("Not answered in time")); break;
            }

            ChallengeRule rule = RuleOf(e.Id);
            if (rule != null && e.IsOpen)
            {
                foreach (GoalPart part in rule.Goal) lines.Add(Part(part));
                if (HasServedShare(rule)) lines.Add(Translations.T("\"Within reach\" means served by a building of the service with a place free."));
            }

            return string.Join("\n", lines);
        }

        static bool HasServedShare(ChallengeRule rule)
        {
            foreach (GoalPart part in rule.Goal)
            {
                if (part.Stat.StartsWith("served_", System.StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>Why the local player cannot accept it now (translated), or null.</summary>
        public static string WhyNotAccept(ChallengeBook book, string id)
        {
            string why = book?.WhyNotAccept(id);
            return why == null ? null : Translations.T(why);
        }

        /// <summary>
        /// One challenge: picture, words (on mouse-over too), then a tick and a
        /// cross for an offer or a bar for one under way.
        /// </summary>
        public static VisualElement Row(ChallengeBook book, ChallengeEntry e, bool withWords = true)
        {
            string id = e.Id;
            var box = Ui.Box("os-col", "os-promise-goal", "os-challenge");
            var row = Ui.Box("os-row", "os-goals-row");
            row.Add(new Icon(Picture(id)).Classes("os-icon-sm", "os-lead-sm"));
            if (withWords) row.Add(Ui.Raw(Words(id), "os-goals-text", "os-grow"));
            else row.Add(Ui.Box("os-grow"));
            row.Add(Ui.Raw(MunicipalBudget.Money(e.RewardCents), "os-tiny", "os-dim"));
            if (e.State == ChallengeState.Offered)
            {
                Button accept = Ui.IconButton(IconKind.Check, "Accept this challenge", () => CommandQueue.Enqueue(new AcceptChallengeCommand(id)), "os-quiet");
                string why = WhyNotAccept(book, id);
                if (why != null)
                {
                    accept.SetEnabled(false);
                    accept.tooltip = why; // the reason before the click
                }

                row.Add(accept);
                row.Add(Ui.IconButton(IconKind.Close, "Decline it (the state may offer it again in a few years)", () => CommandQueue.Enqueue(new DeclineChallengeCommand(id)), "os-quiet"));
            }

            box.tooltip = Tooltip(e);
            box.Add(row);
            if (e.State == ChallengeState.Accepted)
            {
                int bp = Progress(id);
                var track = Ui.Box("os-politics-bar", "os-promise-bar");
                var fill = Ui.Box("os-politics-bar-fill", bp >= 10_000 ? "os-politics-good" : "os-politics-mid");
                fill.style.width = Length.Percent(bp / 100f);
                track.Add(fill);
                box.Add(track);
            }

            return box;
        }

        /// <summary>What a row says, to rebuild the card only when it changes.</summary>
        public static string Says(ChallengeBook book, ChallengeEntry e) =>
            e.Id + " " + e.State + " " + (e.State == ChallengeState.Accepted ? Progress(e.Id) / 100 : 0) + " " + (WhyNotAccept(book, e.Id) ?? string.Empty)
            + " " + Tooltip(e);
    }
}
