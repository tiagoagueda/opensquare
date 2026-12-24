using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Disasters;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>preparedness</c> and <c>relief</c> console commands (issues #770
    /// and #768, see docs/COMMANDS.md).
    /// </summary>
    static class PreparednessConsole
    {
        const string ReliefUsage = "Usage: relief [0-5]";

        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "preparedness",
                Help = "Lists how ready the city is for each risk, and what each score is made of.",
                Run = _ => Describe(),
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "relief",
                Usage = "[0-5]",
                Help = "Shows the disaster relief fund; or sets the share of each month's taxes put into it, per cent.",
                Run = Relief,
            });
        }

        static string Describe()
        {
            var text = new StringBuilder();
            foreach (RiskReadiness risk in PreparednessViews.Read())
            {
                text.Append(PreparednessViews.NameOf(risk.KindId)).Append(": ").Append(PreparednessViews.Percent(risk.ScoreBp));
                foreach ((ReadinessFactor factor, int bp) in risk.Factors)
                {
                    text.Append("\n  ").Append(PreparednessViews.NameOf(factor)).Append(": ").Append(PreparednessViews.Percent(bp));
                }

                text.Append('\n');
            }

            return text.Length == 0 ? Translations.T("No disaster can happen here.") : text.ToString().TrimEnd('\n');
        }

        static string Relief(string[] args)
        {
            if (args.Length == 0)
            {
                ReliefFund fund = ReliefFundSession.Current;
                // TRANSLATORS: A console answer. {0} is a percentage; {1} is an amount of money; {2} is an amount of money
                return Translations.T("Relief fund: {0} % of taxes a month, {1} in it, {2} paid out.",
                    fund.RatePercent, MunicipalBudget.Money(fund.BalanceCents), MunicipalBudget.Money(fund.PaidOutCents));
            }

            if (args.Length != 1 || !int.TryParse(args[0], out int percent) || percent < 0 || percent > ReliefFund.MaxRatePercent) return ReliefUsage;
            CommandQueue.Enqueue(new SetReliefFundCommand(percent));
            return Translations.T("The relief fund's share changes from the next step.");
        }
    }
}
