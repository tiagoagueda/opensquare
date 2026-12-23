using System;
using System.Collections.Generic;
using Lua;
using OpenSquare.Core;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Modding;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// A ruleset's challenges (issue #651, docs/RULESETS.md "Challenges"): the
    /// goals the state or region offers the city, each paid in full when met.
    /// The <c>challenges</c> key holds the list itself, or the path of a Lua
    /// file in the same package that returns it (the game's rulesets keep
    /// theirs in <c>challenges/</c>).
    /// </summary>
    public sealed partial class Ruleset
    {
        /// <summary>The challenges the state offers under these rules, in the ruleset's order; empty for none.</summary>
        public IReadOnlyList<ChallengeRule> Challenges { get; private set; } = Array.Empty<ChallengeRule>();

        /// <summary>The file named by <c>challenges</c>, read when the ruleset is loaded from its package.</summary>
        string m_ChallengesPath;

        /// <summary>The most challenges one ruleset may list.</summary>
        public const int MaxChallenges = 200;

        void ReadChallenges(LuaTableReader root)
        {
            LuaValue v = root.Raw("challenges");
            if (v.Type == LuaValueType.Nil) return;
            if (v.TryRead(out string path))
            {
                if (path.Length == 0) throw root.Error("'challenges' must be a list or the path of a Lua file");
                m_ChallengesPath = path;
                return;
            }

            Challenges = ReadChallengeList(root.Table("challenges"));
        }

        /// <summary>Reads the file <c>challenges</c> names, in this ruleset's sandbox (it may not act).</summary>
        void LoadChallengeFile(ModPackage package, in SimClock clock)
        {
            if (m_ChallengesPath == null) return;
            m_Sandbox.Enter(clock);
            LuaValue[] returned = m_Sandbox.RunWithoutCommands(package.ReadText(m_ChallengesPath), m_ChallengesPath);
            if (returned.Length == 0 || !returned[0].TryRead(out LuaTable table))
            {
                throw new ScriptException($"{package.Id}: {m_ChallengesPath} must return a list of challenges");
            }

            Challenges = ReadChallengeList(new LuaTableReader(table, $"{package.Id}: {m_ChallengesPath}"));
        }

        /// <summary>Reads a list of challenges; every statistic must be known, ids unique.</summary>
        internal static List<ChallengeRule> ReadChallengeList(LuaTableReader list)
        {
            var rules = new List<ChallengeRule>();
            if (list == null) return rules;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (LuaTableReader c in list.Items())
            {
                if (rules.Count == MaxChallenges) throw c.Error($"the list holds at most {MaxChallenges} challenges");
                var rule = new ChallengeRule
                {
                    Id = c.String("id"),
                    Name = c.String("name"),
                    Picture = c.String("picture", "trophy"),
                    DeadlineMonths = (int)c.Integer("deadline_months", 48, 1, 600),
                    RewardCents = c.Fixed("reward", 100, 0, 0, 10_000_000_000L * 100),
                    CooldownYears = (int)c.Integer("cooldown_years", 3, 0, 100),
                };
                if (rule.Id.Length > ChallengeRule.MaxRulesetIdLength || !IsId(rule.Id)) throw c.Error($"'id' must be snake_case, at most {ChallengeRule.MaxRulesetIdLength} characters");
                if (!ids.Add(rule.Id)) throw c.Error($"challenge '{rule.Id}' is listed twice");
                if (rule.Name.Length > 200) throw c.Error("'name' is longer than 200 characters");
                if (rule.RewardCents <= 0) throw c.Error("'reward' must be more than 0");

                rule.Goal = ReadGoal(c);

                string when = c.String("offer_when", null);
                if (when != null)
                {
                    try
                    {
                        rule.OfferWhen = AchievementCondition.Parse(when);
                    }
                    catch (FormatException e)
                    {
                        throw c.Error($"'offer_when': {e.Message}");
                    }

                    foreach (string stat in rule.OfferWhen.Stats)
                    {
                        if (!RuleStats.IsKnown(stat)) throw c.Error($"'offer_when': unknown statistic '{stat}'");
                    }
                }

                rules.Add(rule);
            }

            return rules;
        }

        /// <summary>The statistics to reach: <c>at_least</c> and <c>at_most</c>, one of them at the least.</summary>
        internal static List<GoalPart> ReadGoal(LuaTableReader c)
        {
            var goal = new List<GoalPart>();
            ReadParts(c, "at_least", false, goal);
            ReadParts(c, "at_most", true, goal);
            return goal.Count > 0 ? goal : throw c.Error("a goal is needed: 'at_least' or 'at_most'");
        }

        static void ReadParts(LuaTableReader c, string key, bool atMost, List<GoalPart> into)
        {
            foreach ((string stat, LuaValue value) in c.Entries(key))
            {
                if (!RuleStats.IsKnown(stat)) throw c.Error($"'{key}': unknown statistic '{stat}' (known: {string.Join(", ", RuleStats.Names)})");
                if (!value.TryRead(out double d) || double.IsNaN(d) || double.IsInfinity(d)) throw c.Error($"'{key}': '{stat}' must be a number");
                into.Add(new GoalPart(stat, atMost, d));
            }
        }

        internal static bool IsId(string id)
        {
            if (id.Length == 0 || !(id[0] >= 'a' && id[0] <= 'z')) return false;
            foreach (char ch in id)
            {
                if (!(ch >= 'a' && ch <= 'z' || ch >= '0' && ch <= '9' || ch == '_')) return false;
            }

            return true;
        }
    }
}
