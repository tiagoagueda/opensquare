using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The city's score (issue #658, docs/design/GOALS.md): on the first day of
    /// each month it reads the statistics, works out <see cref="GameScore"/>
    /// and queues a <see cref="RecordScoreCommand"/>. Keeps nothing of its own
    /// (<see cref="GoalRun"/> is saved in <c>goals.run</c>). Off in the
    /// scenario editor.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(ChallengeSystem))]
    public partial class ScoreSystem : SystemBase
    {
        /// <summary>The shares that make the services part: each counts the same, and one that nothing provides is left out.</summary>
        static readonly string[] s_Served =
        {
            "power_supplied", "water_supplied", "sewage_collected",
            "served_health", "served_fire", "served_police", "served_primary_school", "served_secondary_school",
        };

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RuleStats.Register("score", () => GoalRunSession.Current.Score);
        }

        protected override void OnDestroy() => RuleStats.Unregister("score");

        /// <summary>The city's score as it stands now, with its parts. Only reads.</summary>
        public static GameScore Now(EntityManager em)
        {
            long Read(string stat) => RuleStats.Has(stat) ? RuleStats.Read(stat) : 0;
            long served = 0;
            int measured = 0;
            foreach (string stat in s_Served)
            {
                if (!RuleStats.Has(stat)) continue;
                served += RuleStats.Read(stat);
                measured++;
            }

            int goals = ChallengeBookState.Find(em)?.MetCount ?? 0;
            if (RulesStateAccess.TryGet(em, out Entity rules))
            {
                foreach (ObjectiveResult r in em.GetBuffer<ObjectiveResult>(rules, true))
                {
                    if (!r.Failed) goals++;
                }
            }

            PoliticsWorld politics = PoliticsSession.Current;
            return GameScore.Of(new ScoreFacts
            {
                Residents = Read("population"),
                ApprovalBp = politics != null && politics.Started ? politics.ApprovalBp : -1,
                ServedBp = measured == 0 ? 0 : (int)(served / measured),
                BalanceCents = Read("money"),
                DebtCents = Read("debt"),
                MonthIncomeCents = Read("monthly_income"),
                MonthSpendingCents = Read("monthly_spending"),
                GoalsMet = goals,
                BonusPercent = GoalRunSession.Current.BonusPercent,
            });
        }

        /// <summary>Whether the running game's score is marked: cheats or console tools were used.</summary>
        public static bool Marked(GameSetup setup) => setup != null && (setup.Cheats != Cheats.None || setup.UsedConsoleTools);

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewMonth || GameSession.IsScenarioEditor) return;
            CommandQueue.EnqueueFromRules(new RecordScoreCommand((int)GameCalendar.MonthNumber(clock.CalendarMs), Now(EntityManager).Total, Marked(GameSetup.Current)));
        }
    }
}
