using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>A plugin's goal (issue #811): a card on the goal card, met when its statistics are, with no reward.</summary>
    public sealed class PluginGoal
    {
        /// <summary>"package/plugin:id".</summary>
        public string Id = string.Empty;

        /// <summary>English, translated by the package's own files.</summary>
        public string Name = string.Empty;

        /// <summary>The package whose translations it takes.</summary>
        public string PackageId = string.Empty;

        public string Picture = "trophy";
        public IReadOnlyList<GoalPart> Goal = Array.Empty<GoalPart>();

        /// <summary>Months from the start of the game; 0 for no deadline.</summary>
        public int DeadlineMonths;

        /// <summary>The month from whose first day it is missed, or <see cref="GoalRun.NoMonth"/>: a save from before goals has no start to count from.</summary>
        public int DeadlineMonth(GoalRun run) =>
            DeadlineMonths <= 0 || run.StartMonth == GoalRun.NoMonth ? GoalRun.NoMonth : run.StartMonth + DeadlineMonths;
    }

    /// <summary>
    /// A plugin's goals, challenges and modifiers (issue #811, API level 3,
    /// docs/PLUGINS.md "Goals and challenges"), read from its table when it
    /// loads: plain data, so every machine judges the same.
    /// </summary>
    public sealed partial class Plugin
    {
        /// <summary>The most goals, and modifiers, one plugin may list.</summary>
        public const int MaxGoals = 50, MaxModifiers = 10;

        public IReadOnlyList<PluginGoal> Goals { get; private set; } = Array.Empty<PluginGoal>();

        public IReadOnlyList<ChallengeRule> Challenges { get; private set; } = Array.Empty<ChallengeRule>();

        public IReadOnlyList<GoalModifier> Modifiers { get; private set; } = Array.Empty<GoalModifier>();

        void ReadGoals(LuaTableReader table)
        {
            var goals = new List<PluginGoal>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (LuaTableReader g in table.List("goals"))
            {
                if (goals.Count == MaxGoals) throw table.Error($"a plugin may list at most {MaxGoals} goals");
                goals.Add(new PluginGoal
                {
                    Id = GoalId(g, FullId, ids),
                    Name = GoalName(g),
                    PackageId = PackageId,
                    Picture = g.String("picture", "trophy"),
                    Goal = Ruleset.ReadGoal(g),
                    DeadlineMonths = (int)g.Integer("deadline_months", 0, 0, 1200),
                });
            }

            Goals = goals;
            Modifiers = ReadModifiers(table, PackageId, FullId);

            List<ChallengeRule> challenges = Ruleset.ReadChallengeList(table.Table("challenges"));
            if (challenges.Count > 0 && !Grants.Covers(Permissions.FinanceGrants))
            {
                // Their rewards are money, so the player reads it on the Content page before the package is switched on.
                throw table.Error($"'challenges' pay the city, so the plugin must declare the permission '{Permissions.FinanceGrants}'");
            }

            foreach (ChallengeRule rule in challenges)
            {
                rule.Id = Prefixed(table, FullId, rule.Id);
                rule.Origin = "plugin:" + FullId;
            }

            Challenges = challenges;
        }

        /// <summary>The <c>modifiers</c> list; also read before the package is loaded, for the new-game page (<see cref="Declaration.Modifiers"/>).</summary>
        static List<GoalModifier> ReadModifiers(LuaTableReader table, string packageId, string fullId)
        {
            var modifiers = new List<GoalModifier>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (LuaTableReader m in table.List("modifiers"))
            {
                if (modifiers.Count == MaxModifiers) throw table.Error($"a plugin may list at most {MaxModifiers} modifiers");
                List<string> locks = m.Strings("locks");
                if (locks.Count > GoalModifiers.MaxLocks) throw m.Error($"'locks' lists at most {GoalModifiers.MaxLocks} features");
                foreach (string feature in locks)
                {
                    if (feature.Length > GoalModifiers.MaxIdLength) throw m.Error($"'locks': a feature is at most {GoalModifiers.MaxIdLength} characters");
                }

                string detail = m.String("detail", string.Empty);
                if (detail.Length > 400) throw m.Error("'detail' is longer than 400 characters");
                modifiers.Add(new GoalModifier
                {
                    Id = GoalId(m, fullId, ids),
                    Name = GoalName(m),
                    Detail = detail,
                    Picture = m.String("picture", "flag"),
                    BonusPercent = (int)m.Fixed("score_bonus", 100, 0, 0, GoalModifiers.MaxBonusPercent),
                    Locks = locks,
                    Origin = packageId,
                });
            }

            return modifiers;
        }

        static string GoalName(LuaTableReader t)
        {
            string name = t.String("name");
            return name.Length <= 200 ? name : throw t.Error("'name' is longer than 200 characters");
        }

        static string GoalId(LuaTableReader t, string fullId, HashSet<string> seen)
        {
            string id = t.String("id");
            if (id.Length > ChallengeRule.MaxRulesetIdLength || !Ruleset.IsId(id)) throw t.Error($"'id' must be snake_case, at most {ChallengeRule.MaxRulesetIdLength} characters");
            if (!seen.Add(id)) throw t.Error($"'{id}' is listed twice");
            return Prefixed(t, fullId, id);
        }

        /// <summary>"package/plugin:id": no two plugins' goals meet.</summary>
        static string Prefixed(LuaTableReader t, string fullId, string id)
        {
            string full = fullId + ":" + id;
            return full.Length <= ChallengeRule.MaxIdLength ? full : throw t.Error($"the package, plugin and goal ids together are longer than {ChallengeRule.MaxIdLength} characters");
        }
    }

    /// <summary>
    /// The goals of the loaded plugins as the rest of the game reads them
    /// (issue #811): cards (<see cref="GoalCards"/>), challenges
    /// (<see cref="ChallengeSources"/>) and modifiers
    /// (<see cref="GoalModifiers"/>), in package load order. Main thread.
    /// </summary>
    public static class PluginGoals
    {
        /// <summary>The name of all three sources.</summary>
        public const string Source = "plugins";

        /// <summary>Months a settled goal stays on the goal card.</summary>
        const int ShownAfter = 1;

        public static void Register()
        {
            GoalCards.Register(Source, Cards);
            ChallengeSources.Register(Source, Challenges);
            GoalModifiers.Register(Source, Modifiers);
        }

        // After the registries clear themselves (SubsystemRegistration) at start-up.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static IReadOnlyList<GoalModifier> Modifiers()
        {
            var all = new List<GoalModifier>();
            foreach (Plugin p in Plugins.Loaded) all.AddRange(p.Modifiers);
            return all;
        }

        static IReadOnlyList<ChallengeRule> Challenges()
        {
            List<ChallengeRule> all = null;
            foreach (Plugin p in Plugins.Loaded)
            {
                if (p.Challenges.Count == 0) continue;
                all ??= new List<ChallengeRule>();
                all.AddRange(p.Challenges);
            }

            return all;
        }

        /// <summary>
        /// The modifiers a new game with these community packages would
        /// offer: the built-in ones, then those the packages' plugins declare
        /// (<see cref="Plugin.Declarations"/>), before anything is loaded.
        /// </summary>
        public static List<GoalModifier> Offered(string[] enabledMods)
        {
            var offered = new List<GoalModifier>(GoalModifiers.BuiltIn);
            if (enabledMods == null || enabledMods.Length == 0) return offered; // the game's own packages declare none
            List<ModPackage> installed = GameContent.FindInstalled(new List<string>());
            try
            {
                ModResolution resolution = ModResolver.Resolve(installed, ModRequest.Enabled(installed, enabledMods));
                if (!resolution.Success) return offered;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (ModPackage package in resolution.LoadOrder)
                {
                    if (package.Manifest.Plugins.Count == 0) continue;
                    foreach (Plugin.Declaration d in Plugin.Declarations(package))
                    {
                        foreach (GoalModifier m in d.Modifiers)
                        {
                            if (seen.Add(m.Id)) offered.Add(m);
                        }
                    }
                }
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }

            return offered;
        }

        static IReadOnlyList<GoalCard> Cards()
        {
            var cards = new List<GoalCard>();
            if (GameSession.IsScenarioEditor) return cards;
            GoalRun run = GoalRunSession.Current;
            int? now = null;
            foreach (Plugin p in Plugins.Loaded)
            {
                foreach (PluginGoal g in p.Goals)
                {
                    bool settled = run.Settled.TryGetValue(g.Id, out SettledGoal s);
                    if (settled)
                    {
                        now ??= MonthNow();
                        if (now > s.Month + ShownAfter) continue;
                    }

                    int deadline = g.DeadlineMonth(run);
                    var detail = new List<string>();
                    foreach (GoalPart part in g.Goal) detail.Add(ChallengeSystem.Describe(part));
                    cards.Add(new GoalCard
                    {
                        Id = g.Id,
                        Source = "plugin:" + p.FullId,
                        Origin = p.PackageId,
                        Picture = g.Picture,
                        Words = g.Name,
                        ProgressBp = ChallengeProgress.Of(g.Goal, ChallengeSystem.Read),
                        Detail = string.Join("\n", detail),
                        DeadlineMs = deadline == GoalRun.NoMonth ? long.MaxValue : GameCalendar.MonthStartMs(deadline),
                        State = !settled ? GoalCardState.Open : s.Met ? GoalCardState.Met : GoalCardState.Missed,
                    });
                }
            }

            return cards;
        }

        static int MonthNow() => ScriptWorld.TryWorld(out EntityManager em) ? ChallengeCommandUtil.Month(em) : 0;

        /// <summary>
        /// What <c>game.query("goals")</c> returns: every plugin's goals, then
        /// the open challenges: <c>{ id, kind, state, progress }</c>. Read from
        /// simulation state only.
        /// </summary>
        public static List<object> Query()
        {
            var list = new List<object>();
            void Entry(string id, string kind, string state, int progressBp) => list.Add(new Dictionary<string, object>
            {
                ["id"] = id, ["kind"] = kind, ["state"] = state, ["progress"] = progressBp / 10_000.0,
            });
            GoalRun run = GoalRunSession.Current;
            foreach (Plugin p in Plugins.Loaded)
            {
                foreach (PluginGoal g in p.Goals)
                {
                    bool settled = run.Settled.TryGetValue(g.Id, out SettledGoal s);
                    Entry(g.Id, "goal", !settled ? "open" : s.Met ? "met" : "missed", ChallengeProgress.Of(g.Goal, ChallengeSystem.Read));
                }
            }

            ChallengeBook book = ScriptWorld.TryWorld(out EntityManager em) ? ChallengeBookState.Find(em) : null;
            if (book == null) return list;
            IReadOnlyList<ChallengeRule> rules = ChallengeSystem.RulesNow();
            foreach (ChallengeEntry e in book.Open)
            {
                int progress = 0;
                foreach (ChallengeRule r in rules)
                {
                    if (r.Id == e.Id) progress = ChallengeProgress.Of(r.Goal, ChallengeSystem.Read);
                }

                Entry(e.Id, "challenge", e.State == ChallengeState.Accepted ? "accepted" : "offered", progress);
            }

            return list;
        }

        /// <summary>What <c>game.query("modifiers")</c> returns: those in force, <c>{ id, score_bonus, locks }</c>.</summary>
        public static List<object> QueryModifiers()
        {
            var list = new List<object>();
            foreach (ActiveModifier m in GoalRunSession.Current.Modifiers)
            {
                var locks = new List<object>();
                foreach (string feature in m.Locks) locks.Add(feature);
                list.Add(new Dictionary<string, object> { ["id"] = m.Id, ["score_bonus"] = m.BonusPercent / 100.0, ["locks"] = locks });
            }

            return list;
        }

        /// <summary>What <c>game.query("score")</c> returns: <c>{ score, bonus, finished, final }</c>; final is 0 until it is taken.</summary>
        public static Dictionary<string, object> QueryScore()
        {
            GoalRun run = GoalRunSession.Current;
            return new Dictionary<string, object>
            {
                ["score"] = (double)run.Score,
                ["bonus"] = run.BonusPercent / 100.0,
                ["finished"] = run.Finished,
                ["final"] = (double)run.FinalScore,
            };
        }
    }

    /// <summary>
    /// Judges the plugins' goals once a day (issue #811), after their hooks:
    /// met as soon as the statistics are, missed from the first day of the
    /// deadline's month. It queues a rules command for each
    /// (<see cref="GoalResultCommand"/>), so a goal is settled once and the
    /// save keeps it (<c>goals.run</c>). Off in the scenario editor.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(PluginHookSystem))]
    public partial class PluginGoalSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (Plugins.Loaded.Count == 0 || GameSession.IsScenarioEditor) return;
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay) return;
            foreach (GoalResultCommand result in Judge(GoalRunSession.Current, (int)GameCalendar.MonthNumber(clock.CalendarMs))) CommandQueue.EnqueueFromRules(result);
        }

        /// <summary>The goals settled now, in load order.</summary>
        public static List<GoalResultCommand> Judge(GoalRun run, int month)
        {
            var results = new List<GoalResultCommand>();
            foreach (Plugin p in Plugins.Loaded)
            {
                foreach (PluginGoal g in p.Goals)
                {
                    if (run.Settled.ContainsKey(g.Id)) continue;
                    int deadline = g.DeadlineMonth(run);
                    if (ChallengeProgress.Met(g.Goal, ChallengeSystem.Read)) results.Add(new GoalResultCommand(g.Id, g.Name, true));
                    else if (deadline != GoalRun.NoMonth && month >= deadline) results.Add(new GoalResultCommand(g.Id, g.Name, false));
                }
            }

            return results;
        }
    }
}
