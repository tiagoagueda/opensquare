using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A goal from a plugin or another feature (<see cref="GoalCard"/>, issue
    /// #811) on the goal card: its picture and words, a bar, the deadline and
    /// figures on mouse-over. Reads only.
    /// </summary>
    public static class GoalCardViews
    {
        /// <summary>The goal's words in the player's language.</summary>
        public static string Words(GoalCard c) =>
            c.Args == null || c.Args.Length == 0 ? Translations.TP(c.Origin, c.Words) : Translations.TP(c.Origin, c.Words, c.Args);

        public static string Tooltip(GoalCard c)
        {
            var lines = new List<string> { Words(c) };
            if (!string.IsNullOrEmpty(c.Detail)) lines.Add(c.Detail);
            // TRANSLATORS: A text in the challenge views. {0} is an amount of money
            if (c.RewardCents > 0) lines.Add(Translations.T("Reward: {0}, paid in full when it is met", MunicipalBudget.Money(c.RewardCents)));
            // TRANSLATORS: A text in the next goals hud. {0} is the day
            if (c.HasDeadline) lines.Add(Translations.T("By {0}", GameDates.Day(c.DeadlineMs)));
            return string.Join("\n", lines);
        }

        public static VisualElement Row(GoalCard c)
        {
            var box = Ui.Box("os-col", "os-promise-goal");
            var row = Ui.Box("os-row", "os-goals-row");
            Icon mark = c.State == GoalCardState.Met ? new Icon(IconKind.Check) : c.State == GoalCardState.Missed ? new Icon(IconKind.Close)
                : new Icon(string.IsNullOrEmpty(c.Picture) ? "trophy" : c.Picture);
            row.Add(mark.Classes("os-icon-sm", "os-lead-sm"));
            row.Add(Ui.Raw(Words(c), "os-goals-text", "os-grow"));
            if (c.HasDeadline && c.State == GoalCardState.Open) row.Add(new Icon(IconKind.Clock).Classes("os-icon-sm", "os-dim"));
            box.Add(row);
            if (c.State == GoalCardState.Open && c.ProgressBp >= 0)
            {
                var track = Ui.Box("os-politics-bar", "os-promise-bar");
                var fill = Ui.Box("os-politics-bar-fill", c.ProgressBp >= 10_000 ? "os-politics-good" : "os-politics-mid");
                fill.style.width = Length.Percent(System.Math.Min(10_000, c.ProgressBp) / 100f);
                track.Add(fill);
                box.Add(track);
            }

            box.tooltip = Tooltip(c);
            return box;
        }

        /// <summary>What a row says, to rebuild the card only when it changes.</summary>
        public static string Says(GoalCard c) => c.Id + " " + c.State + " " + c.ProgressBp / 100 + " " + Tooltip(c);
    }
}
