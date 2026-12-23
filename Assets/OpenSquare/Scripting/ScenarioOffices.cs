using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Simulation;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The offices of a scenario before its game exists (issue #1414), for the lobby: the main town's
    /// government with the scenario's own companies, and that of each neighbour the scenario gives a ruleset.
    /// </summary>
    public sealed class ScenarioOffices
    {
        readonly Dictionary<byte, GovernanceDefinition> m_Neighbours = new Dictionary<byte, GovernanceDefinition>();

        public string ScenarioId { get; private set; }

        /// <summary>The scenario's name, translated.</summary>
        public string Name { get; private set; }

        /// <summary>The main town's government.</summary>
        public GovernanceDefinition Main { get; private set; }

        /// <summary>The neighbours the scenario gives institutions of their own.</summary>
        public IReadOnlyList<ScenarioTown> Towns { get; private set; } = Array.Empty<ScenarioTown>();

        /// <summary>The government of neighbour <paramref name="municipality"/>, or null: it works under the main town's rules.</summary>
        public GovernanceDefinition Of(byte municipality) => m_Neighbours.TryGetValue(municipality, out GovernanceDefinition d) ? d : null;

        /// <summary>The scenarios of the installed packages: full id and translated name, by name.</summary>
        public static List<(string id, string name)> Choices()
        {
            var result = new List<(string id, string name)>();
            foreach (Scenario s in Scenario.LoadAll(Packages(), StartClock(), new List<string>()))
            {
                result.Add((s.FullId, NameOf(s)));
                s.Dispose();
            }

            return result.OrderBy(s => s.name, StringComparer.CurrentCulture).ThenBy(s => s.id, StringComparer.Ordinal).ToList();
        }

        /// <summary>The offices of scenario <paramref name="fullId"/>, or null when no installed package has it or it cannot be read.</summary>
        public static ScenarioOffices Load(string fullId)
        {
            List<ModPackage> packages = Packages();
            SimClock clock = StartClock();
            List<Scenario> scenarios = Scenario.LoadAll(packages, clock, new List<string>());
            try
            {
                Scenario s = scenarios.FirstOrDefault(x => x.FullId == fullId);
                return s == null ? null : Of(s, packages, clock);
            }
            catch (Exception e) when (e is ScriptException || e is ModException)
            {
                UnityEngine.Debug.LogWarning($"OpenSquare: the offices of scenario '{fullId}' cannot be listed: {e.Message}");
                return null;
            }
            finally
            {
                scenarios.ForEach(x => x.Dispose());
            }
        }

        /// <summary>The offices of <paramref name="scenario"/> under the rulesets of <paramref name="packages"/>, or null when its ruleset is not there.</summary>
        public static ScenarioOffices Of(Scenario scenario, IReadOnlyList<ModPackage> packages, in SimClock clock)
        {
            var offices = new ScenarioOffices { ScenarioId = scenario.FullId, Name = NameOf(scenario), Towns = scenario.Neighbours };
            Ruleset main = NeighbourRules.Load(packages, scenario.RulesetId, clock);
            if (main == null) return null;
            try
            {
                main.ApplyScenario(scenario.ExtraRules);
                offices.Main = main.Governance;
            }
            finally
            {
                main.Dispose();
            }

            foreach (ScenarioTown town in scenario.Neighbours)
            {
                Ruleset own = NeighbourRules.Load(packages, town.RulesetId, clock);
                if (own == null) continue;
                offices.m_Neighbours[town.Number] = own.Governance;
                own.Dispose();
            }

            return offices;
        }

        static string NameOf(Scenario s) => Translations.TP(s.PackageId, string.IsNullOrEmpty(s.Name) ? s.Id : s.Name);

        static SimClock StartClock() => SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);

        /// <summary>Every installed package, as the new-game page's scenarios come from them.</summary>
        static List<ModPackage> Packages()
        {
            List<ModPackage> installed = GameContent.FindInstalled(new List<string>());
            ModResolution resolution = ModResolver.Resolve(installed, installed.Select(p => p.Id).Distinct().Select(id => new ModRequest(id)));
            return resolution.Success ? resolution.LoadOrder.ToList() : installed;
        }
    }
}
