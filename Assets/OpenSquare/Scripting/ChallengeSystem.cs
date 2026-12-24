using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The state's challenges (issue #651, docs/ECONOMY.md "Challenges"): on
    /// the first day of each month it reads the statistics once and, from the
    /// ruleset's <c>challenges</c> list (<see cref="Ruleset.Challenges"/>),
    /// settles accepted ones that are met or past their deadline, lets
    /// unanswered offers lapse and makes at most one new offer
    /// (<see cref="ChallengePlanner"/>). It queues rules commands, as
    /// <see cref="CareerSystem"/> does, and keeps no state of its own: the
    /// book is saved (<c>goals.challenges</c>). Off in the scenario editor,
    /// when the new game turned them off, and in a scenario that does not ask
    /// for them.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(ScenarioSystem))]
    public partial class ChallengeSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RuleStats.Register("challenges_met", () => ChallengeBookState.Find(EntityManager)?.MetCount ?? 0);
        }

        protected override void OnDestroy() => RuleStats.Unregister("challenges_met");

        /// <summary>Whether this game has challenges.</summary>
        public static bool On() =>
            !GameSession.IsScenarioEditor && (GameSetup.Current?.ChallengesRun(ScenarioAsks()) ?? false);

        /// <summary>A scenario has challenges only when its file says <c>challenges = true</c> (#652, <see cref="Scenario.Challenges"/>).</summary>
        static bool ScenarioAsks() => Scenarios.Current?.Challenges == true;

        /// <summary>A statistic as the goals read it: the script's units, or null when nothing provides it.</summary>
        public static double? Read(string stat) => RuleStats.Has(stat) ? RuleStats.ReadForScript(stat) : (double?)null;

        /// <summary>One part of a goal, translated: where the figure is and where it must get to.</summary>
        public static string Describe(GoalPart part)
        {
            double? now = Read(part.Stat);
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

        /// <summary>The challenges in force: the ruleset's, then those of the other sources (<see cref="ChallengeSources"/>, issue #811).</summary>
        public static IReadOnlyList<ChallengeRule> RulesNow() => ChallengeSources.With(Rules.Current?.Challenges);

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewMonth || !On()) return;
            if (Rules.Current == null) return;
            IReadOnlyList<ChallengeRule> rules = RulesNow();
            EntityManager em = EntityManager;
            ChallengeBook book = ChallengeBookState.Of(em);
            int month = (int)GameCalendar.MonthNumber(clock.CalendarMs);
            foreach (ChallengeAction a in ChallengePlanner.Month(book, rules, month, Read))
            {
                string name = a.Rule?.Name ?? NameOf(rules, a.Id);
                if (a.Outcome == ChallengeState.Offered)
                {
                    CommandQueue.EnqueueFromRules(new OfferChallengeCommand(a.Id, name, a.Rule.RewardCents, a.Rule.DeadlineMonths, a.Rule.CooldownYears));
                }
                else
                {
                    CommandQueue.EnqueueFromRules(new ChallengeResultCommand(a.Id, name, a.Outcome));
                }
            }
        }

        static string NameOf(IReadOnlyList<ChallengeRule> rules, string id)
        {
            foreach (ChallengeRule r in rules)
            {
                if (r.Id == id) return r.Name;
            }

            return string.Empty;
        }
    }
}
