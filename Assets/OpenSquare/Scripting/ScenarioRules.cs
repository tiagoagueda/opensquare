using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Lua;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// What a scenario adds to its ruleset (<c>rules</c>, issue #1414, docs/RULESETS.md "A scenario's own rules,
    /// towns and events"): transit operators, the car shuttles' figures and the companies that own them, so a
    /// scenario can have a company of its own without a ruleset of its own. Plain data that outlives the
    /// scenario's script; <see cref="Ruleset.ApplyScenario"/> puts it in force for one game.
    /// </summary>
    public sealed class ScenarioRules
    {
        static readonly Regex s_OperatorId = new Regex("^[a-z0-9_-]{1,29}$", RegexOptions.CultureInvariant);

        static readonly string[] s_OperatorKeys = { "name", "kind", "contract", "price_per_km", "service_margin" };

        static readonly string[] s_ShuttleKeys =
        {
            "check_in_seconds", "drive_on_seconds", "drive_off_seconds", "boarding_closes_seconds",
            "car_fare", "coach_fare", "lorry_fare", "crossing",
        };

        static readonly string[] s_CrossingKeys =
        {
            "cars_per_year", "coaches_per_year", "lorries_per_year", "ferry_minutes", "ferry_car_fare", "ferry_coach_fare",
            "ferry_lorry_fare", "ferry_peak", "car_hour", "coach_hour", "lorry_hour", "stay_home",
        };

        readonly List<TransitOperator> m_Operators = new List<TransitOperator>();
        LuaTable m_Shuttles;
        DataTable m_Governance;
        string m_Where;

        /// <summary>The operators it adds.</summary>
        public IReadOnlyList<TransitOperator> Operators => m_Operators;

        ScenarioRules()
        {
        }

        /// <summary>Reads a scenario's <c>rules</c> table. What depends on the ruleset is checked by <see cref="Over(TransitRules)"/>.</summary>
        internal static ScenarioRules Read(LuaTableReader r)
        {
            r.RejectUnknown("transit", "governance");
            var rules = new ScenarioRules { m_Where = r.Where };
            LuaTableReader transit = r.Table("transit");
            if (transit != null)
            {
                transit.RejectUnknown("operators", "car_shuttles");
                LuaTableReader operators = transit.Table("operators");
                if (operators != null)
                {
                    foreach ((string id, LuaValue value) in operators.Entries())
                    {
                        if (!s_OperatorId.IsMatch(id))
                        {
                            throw operators.Error($"'{LuaData.Clip(id)}' cannot be an operator's id: 1 to 29 lower-case letters, digits, '_' or '-'");
                        }

                        LuaTableReader o = operators.Child(value, id);
                        o.RejectUnknown(s_OperatorKeys);
                        rules.m_Operators.Add(Ruleset.ReadOperator(o, id, null));
                    }
                }

                LuaTableReader shuttles = transit.Table("car_shuttles");
                if (shuttles != null)
                {
                    shuttles.RejectUnknown(s_ShuttleKeys);
                    shuttles.Table("crossing")?.RejectUnknown(s_CrossingKeys);
                    Ruleset.ReadCarShuttles(shuttles, new ShuttleRules()); // its figures' errors now, not as a game starts
                    LuaData.ToLua(LuaData.ToTree(shuttles.Source, shuttles.Where)).TryRead(out rules.m_Shuttles); // a copy: the script's own goes with its sandbox
                }
            }

            LuaTableReader governance = r.Table("governance");
            if (governance != null)
            {
                governance.RejectUnknown("organisations");
                try
                {
                    rules.m_Governance = LuaData.ToTable(governance.Source, governance.Where);
                }
                catch (GovernanceException e)
                {
                    throw new ScriptException(e.Message);
                }
            }

            return rules;
        }

        /// <summary>A copy of <paramref name="own"/> with the additions. An operator the ruleset already has is an error: a scenario adds, it does not change.</summary>
        internal TransitRules Over(TransitRules own)
        {
            if (m_Operators.Count == 0 && m_Shuttles == null) return own;
            TransitRules rules = (own ?? new TransitRules()).Clone();
            foreach (TransitOperator o in m_Operators)
            {
                if (rules.Operator(o.Id) != null)
                {
                    throw new ScriptException($"{m_Where}: transit: operators: the ruleset already has an operator '{o.Id}'");
                }

                rules.SetOperator(o);
            }

            if (m_Shuttles != null)
            {
                rules.CarShuttles = Ruleset.ReadCarShuttles(new LuaTableReader(m_Shuttles, $"{m_Where}: transit: car_shuttles"), rules.CarShuttles);
            }

            return rules;
        }

        /// <summary>
        /// A copy of <paramref name="own"/> with the scenario's organisations. A transit operator one of them owns
        /// must be in <paramref name="transit"/>, the rules with the scenario's operators.
        /// </summary>
        internal GovernanceDefinition Over(GovernanceDefinition own, TransitRules transit)
        {
            if (m_Governance == null) return own;
            GovernanceDefinition definition;
            try
            {
                definition = GovernanceReader.WithOrganisations(own, m_Governance);
            }
            catch (GovernanceException e)
            {
                throw new ScriptException(e.Message);
            }

            const string prefix = Owners.TransitOperatorKind + ":";
            foreach (OrganisationDefinition added in definition.Organisations.Skip(own.Organisations.Count))
            {
                foreach (string pattern in added.Owns)
                {
                    if (!pattern.StartsWith(prefix, StringComparison.Ordinal) || pattern.EndsWith("*", StringComparison.Ordinal)) continue;
                    string id = pattern.Substring(prefix.Length);
                    if (transit.Operator(id) == null)
                    {
                        throw new ScriptException($"{m_Where}: governance: organisation '{added.Id}' owns '{pattern}', but there is no transit operator '{id}'");
                    }
                }
            }

            return definition;
        }
    }
}
