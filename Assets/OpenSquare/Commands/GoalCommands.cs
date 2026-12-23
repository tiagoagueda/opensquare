using OpenSquare.Core;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Books the city's score of a month (issue #658,
    /// <see cref="GoalRun.Record"/>). Queued by the rules (<c>ScoreSystem</c>)
    /// with the score it worked out, so a replay books the same. The first one
    /// from the challenge's end on is the final score, and is told.
    /// </summary>
    public sealed class RecordScoreCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The calendar month whose first day it is (<c>GameCalendar.MonthNumber</c>).</summary>
        public readonly int Month;

        public readonly int Score;

        /// <summary>Cheats or console tools were used: the score is marked.</summary>
        public readonly bool Cheated;

        public RecordScoreCommand(int month, int score, bool cheated)
        {
            Month = month;
            Score = score;
            Cheated = cheated;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Month", (long)Month, -12_000L, 60_000L),
            CommandLimits.Range("Score", (long)Score, 0L, 1_000_000_000L));

        public void Apply(EntityManager em, ulong tick)
        {
            if (Validate() != null) return;
            GoalRun run = GoalRunSession.Current;
            if (!run.Record(Month, Score, Cheated)) return;
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.General, Importance.Notable,
                // TRANSLATORS: A notice when a challenge's years are over. {0} is the city's score, a number of points
                Translations.T("Final score: {0}", DisplayUnits.Number(run.FinalScore, "#,0")),
                run.FinalCheated
                    ? Translations.T("The challenge's years are over. Cheats were used, so the score is marked. The city goes on.")
                    : Translations.T("The challenge's years are over. The city goes on."), source: "goals");
        }
    }

    /// <summary>
    /// Settles a plugin's goal (issue #811), once: met or missed. Queued by the
    /// rules (<c>PluginGoalSystem</c>), with the words of the notice.
    /// </summary>
    public sealed class GoalResultCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>"package/plugin:goal".</summary>
        public readonly string Id;

        /// <summary>The words already filled in, for the notice.</summary>
        public readonly string Words;

        public readonly bool Met;

        public GoalResultCommand(string id, string words, bool met)
        {
            Id = id;
            Words = words;
            Met = met;
        }

        public string Validate() => CommandLimits.First(
            ChallengeCommandUtil.ValidateId(Id),
            Words != null && Words.Length > 400 ? "Words is longer than 400 characters" : null);

        public void Apply(EntityManager em, ulong tick)
        {
            if (Validate() != null) return;
            if (!GoalRunSession.Current.Settle(Id, Met, ChallengeCommandUtil.Month(em))) return;
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.General, Met ? Importance.Notable : Importance.Info,
                // TRANSLATORS: "Goal met": A title of a notice. Short text: keep the translation short too | "Goal missed": A title of a notice. Short text: keep the translation short too
                Met ? Translations.T("Goal met") : Translations.T("Goal missed"),
                string.IsNullOrEmpty(Words) ? Id : Words, source: "goals");
        }
    }
}
