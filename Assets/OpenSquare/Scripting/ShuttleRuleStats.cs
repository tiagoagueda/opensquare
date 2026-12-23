using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Gives rulesets and scenarios the figures of the company a player runs and of the car shuttles (issue #1414,
    /// docs/RULESETS.md "Statistics"): the company's cash, a year's result and insolvencies; a year's vehicles, punctuality,
    /// waits and share of the through traffic. Saved game state only, in whole numbers, so every machine reads the same.
    /// </summary>
    public static class ShuttleRuleStats
    {
        public static void Register()
        {
            RuleStats.Register("company_money", () => Company()?.CashCents ?? 0);
            RuleStats.Register("company_profit", YearsResult);
            RuleStats.Register("company_insolvencies", () => Company()?.Insolvencies ?? 0);
            RuleStats.Register("shuttle_cars", () => Year().Cars);
            RuleStats.Register("shuttle_coaches", () => Year().Coaches);
            RuleStats.Register("shuttle_lorries", () => Year().Lorries);
            RuleStats.Register("shuttle_punctuality", () => System.Math.Max(0, Year().PunctualityBp));
            RuleStats.Register("shuttle_share", () => System.Math.Max(0, Year().ShareBp));
            RuleStats.Register("shuttle_turned_away", () => Year().TurnedAway);
            RuleStats.Register("shuttle_wait_minutes", () => Records()?.LongestWaitMinutes() ?? 0);
        }

        static ShuttleRecords Records() => CarShuttleSystem.Of(World.DefaultGameObjectInjectionWorld)?.Records;

        static ShuttleMonth Year() => Records()?.Year() ?? new ShuttleMonth();

        /// <summary>The books of the first company in the rules' order that someone plays; null when nobody plays one.</summary>
        static CompanyBook Company()
        {
            GovernanceDefinition d = CompanyBooks.Definition;
            if (d == null) return null;
            foreach (OrganisationDefinition org in d.Organisations)
            {
                if (CompanyBooks.IsPlayed(org)) return CompanyAccounts.Current.Of(org.Id);
            }

            return null;
        }

        /// <summary>What the last twelve settled months earned less what they cost, cents.</summary>
        static long YearsResult()
        {
            CompanyBook b = Company();
            if (b == null) return 0;
            long sum = 0;
            foreach (CompanyMonth m in b.Months)
            {
                if (m.Month <= b.SettledMonth && m.Month > b.SettledMonth - 12) sum += m.OperatingCents;
            }

            return sum;
        }

        // After RuleStats clears itself (SubsystemRegistration) at start-up.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();
    }
}
