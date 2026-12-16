using System;

namespace OpenSquare.Core.People
{
    /// <summary>
    /// A household's satisfaction in its seven parts (issue #664): the terms
    /// <c>HouseholdRules.Satisfaction</c> adds to the neutral 50, kept apart so
    /// the why card and the residents' thoughts (#680) read the very numbers
    /// the score is made of. <see cref="Score"/> is the score: the clamped
    /// sum, exactly as before the split. Unity-free.
    /// </summary>
    public struct SatisfactionParts
    {
        /// <summary>Where every score starts.</summary>
        public const int Neutral = 50;

        /// <summary>Work: +15 with everyone working, down to -25 with everyone looking.</summary>
        public int Jobs;

        /// <summary>Rent against income: +10 under 30 %, -20 over 50 %, -25 for rent with no income.</summary>
        public int Rent;

        /// <summary>-10 in debt.</summary>
        public int Debt;

        /// <summary>Half of how far the quality of life where they live is from 50.</summary>
        public int Quality;

        /// <summary>A third of every minute of commute over 45, taken away.</summary>
        public int Commute;

        /// <summary>-10 when the members' mean health is under 50.</summary>
        public int Health;

        /// <summary>For the religious members' share: +5 with a place of worship near, -5 without.</summary>
        public int Worship;

        /// <summary>Homeless (issue #268): the score is the shelter's or the street's alone, and the parts above are 0.</summary>
        public bool Homeless;

        /// <summary>The homeless score, when <see cref="Homeless"/>.</summary>
        public int HomelessScore;

        /// <summary>The neutral 50 and every part, before the clamp.</summary>
        public int Sum => Homeless ? HomelessScore : Neutral + Jobs + Rent + Debt + Quality + Commute + Health + Worship;

        /// <summary>The score, 0 to 100 (homeless: as <c>Homelessness.Satisfaction</c> gives it).</summary>
        public int Score => Homeless ? HomelessScore : Math.Max(0, Math.Min(100, Sum));

        /// <summary>
        /// The parts from what the household is like: its members counted
        /// (working age, looking for work, religious, the sum of their health),
        /// its money, its commute and the quality of life where it lives.
        /// The arithmetic is <c>HouseholdRules.Satisfaction</c>'s, term by term.
        /// </summary>
        public static SatisfactionParts Of(int members, int workingAge, int seeking, int religious, int healthSum,
            int monthlyIncomeCents, int monthlyRentCents, long cashCents, int commuteMinutes, int qualityOfLife, bool religiousServiceNear)
        {
            var p = new SatisfactionParts();
            if (workingAge > 0)
            {
                p.Jobs = 15 - 40 * seeking / workingAge;
            }

            if (monthlyIncomeCents > 0)
            {
                int rentShare = (int)((long)monthlyRentCents * 100 / monthlyIncomeCents);
                p.Rent = rentShare < 30 ? 10 : rentShare > 50 ? -20 : 0;
            }
            else if (monthlyRentCents > 0)
            {
                p.Rent = -25;
            }

            if (cashCents < 0) p.Debt = -10;
            p.Quality = (qualityOfLife - 50) / 2;
            if (commuteMinutes > 45) p.Commute = -((commuteMinutes - 45) / 3);
            if (members > 0 && healthSum / members < 50) p.Health = -10;
            if (religious > 0 && members > 0) p.Worship = (religiousServiceNear ? 5 : -5) * religious / members;
            return p;
        }

        /// <summary>A homeless household's parts: its score alone.</summary>
        public static SatisfactionParts OfHomeless(int score) => new SatisfactionParts { Homeless = true, HomelessScore = score };
    }
}
