using System;

namespace OpenSquare.Core.Goals
{
    /// <summary>What the city's score is worked out from (issue #658): whole numbers read from the simulation.</summary>
    public struct ScoreFacts
    {
        public long Residents;

        /// <summary>The mayor's approval, basis points; -1 when nobody governs yet.</summary>
        public int ApprovalBp;

        /// <summary>The mean share of what the utilities and services should reach that they do reach, basis points.</summary>
        public int ServedBp;

        public long BalanceCents, DebtCents;

        /// <summary>Of the last full month.</summary>
        public long MonthIncomeCents, MonthSpendingCents;

        /// <summary>Scenario objectives and challenges met.</summary>
        public int GoalsMet;

        /// <summary>What the modifiers add, percent (<see cref="GoalRun.BonusPercent"/>).</summary>
        public int BonusPercent;
    }

    /// <summary>
    /// A city's score (issue #658, docs/design/GOALS.md): residents, approval,
    /// services, the budget and the goals met, so a small well-run city can
    /// beat a large poor one, times what the modifiers add. Whole numbers only,
    /// so every machine and every platform gives the same score. Unity-free.
    /// </summary>
    public readonly struct GameScore
    {
        /// <summary>Points for each doubling of the city, counted from <see cref="FirstResidents"/>.</summary>
        public const int PerDoubling = 300;

        public const int FirstResidents = 100;

        /// <summary>The most each part gives.</summary>
        public const int MaxApproval = 1000, MaxServices = 1500, MaxBudget = 1000, MaxGoals = 1000;

        public const int PerGoal = 100;

        /// <summary>Approval, services and the budget count in full from this many residents, and in proportion under it: an empty map scores nothing.</summary>
        public const int FullFrom = 1000;

        public readonly int Residents, Approval, Services, Budget, Goals, BonusPercent;

        GameScore(int residents, int approval, int services, int budget, int goals, int bonus)
        {
            Residents = residents;
            Approval = approval;
            Services = services;
            Budget = budget;
            Goals = goals;
            BonusPercent = bonus;
        }

        /// <summary>The points before the modifiers.</summary>
        public int Base => Residents + Approval + Services + Budget + Goals;

        public int Total => (int)((long)Base * (100 + BonusPercent) / 100);

        public static GameScore Of(in ScoreFacts f)
        {
            long people = Math.Max(0, f.Residents);
            int size = (int)Math.Min(FullFrom, people);
            int Sized(long points) => (int)(points * size / FullFrom);

            // Without politics the approval counts as half.
            int approval = f.ApprovalBp < 0 ? 5_000 : Math.Min(10_000, f.ApprovalBp);
            int served = Math.Max(0, Math.Min(10_000, f.ServedBp));
            return new GameScore(
                ResidentPoints(people),
                Sized((long)MaxApproval * approval / 10_000),
                Sized((long)MaxServices * served / 10_000),
                Sized(BudgetPoints(f)),
                (int)Math.Min(MaxGoals, (long)PerGoal * Math.Max(0, f.GoalsMet)),
                Math.Max(0, f.BonusPercent));
        }

        /// <summary><see cref="PerDoubling"/> points for each doubling, in a straight line between two of them.</summary>
        public static int ResidentPoints(long residents)
        {
            long step = FirstResidents, x = Math.Max(0, Math.Min(residents, 1_000_000_000L)) + FirstResidents;
            int points = 0;
            while (x >= step * 2)
            {
                step *= 2;
                points += PerDoubling;
            }

            return points + (int)(PerDoubling * (x - step) / step);
        }

        /// <summary>Half for owing nothing (none left at a year's income of debt), half for not spending more than comes in, with money in the bank.</summary>
        static int BudgetPoints(in ScoreFacts f)
        {
            long year = Math.Max(0, f.MonthIncomeCents) * 12;
            long half = MaxBudget / 2;
            long debt = f.DebtCents <= 0 ? half : f.DebtCents >= year ? 0 : half - (long)((decimal)half * f.DebtCents / year);
            long result = f.BalanceCents >= 0 && f.MonthIncomeCents >= f.MonthSpendingCents ? half : 0;
            return (int)(debt + result);
        }
    }
}
