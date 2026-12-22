using System;
using NUnit.Framework;
using OpenSquare.Core.People;
using Unity.Collections;

namespace OpenSquare.Tests
{
    /// <summary>
    /// <c>HouseholdRules.Satisfaction</c> after its split into parts (issue
    /// #664) gives the very score it gave before, on households of real
    /// members, so saves and replays do not change. (The arithmetic alone is
    /// checked Unity-free in <see cref="WhyTests"/>.)
    /// </summary>
    public class WhySatisfactionTests
    {
        static int OldSatisfaction(NativeArray<Person> members, in Household household, int qualityOfLife, bool religiousServiceNear)
        {
            if (household.IsHomeless) return Homelessness.Satisfaction(household.HomelessState);
            int score = 50;
            int workingAge = 0, seeking = 0, religious = 0, health = 0;
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                if (p.Activity == Activity.Working || p.Activity == Activity.JobSeeking) workingAge++;
                if (p.Activity == Activity.JobSeeking) seeking++;
                if (p.IsReligious) religious++;
                health += p.Health;
            }

            if (workingAge > 0) score += 15 - 40 * seeking / workingAge;
            if (household.MonthlyIncomeCents > 0)
            {
                int rentShare = (int)((long)household.MonthlyRentCents * 100 / household.MonthlyIncomeCents);
                score += rentShare < 30 ? 10 : rentShare > 50 ? -20 : 0;
            }
            else if (household.MonthlyRentCents > 0)
            {
                score -= 25;
            }

            if (household.CashCents < 0) score -= 10;
            score += (qualityOfLife - 50) / 2;
            if (household.CommuteMinutes > 45) score -= (household.CommuteMinutes - 45) / 3;
            if (members.Length > 0 && health / members.Length < 50) score -= 10;
            if (religious > 0 && members.Length > 0) score += (religiousServiceNear ? 5 : -5) * religious / members.Length;
            return Math.Max(0, Math.Min(100, score));
        }

        [Test]
        public void TheSplitScoreIsTheOldScore()
        {
            var random = new System.Random(680);
            Activity[] activities = (Activity[])Enum.GetValues(typeof(Activity));
            for (int c = 0; c < 5_000; c++)
            {
                int count = random.Next(0, 6);
                var members = new NativeArray<Person>(count, Allocator.Temp);
                for (int i = 0; i < count; i++)
                {
                    members[i] = new Person
                    {
                        Activity = activities[random.Next(activities.Length)],
                        Health = (byte)random.Next(0, 101),
                        Religious = (byte)random.Next(0, 2),
                    };
                }

                var h = new Household
                {
                    HomeId = random.Next(8) == 0 ? -1 : 1,
                    Sheltered = random.Next(2) == 0,
                    MonthlyIncomeCents = random.Next(4) == 0 ? 0 : random.Next(0, 900_000),
                    MonthlyRentCents = random.Next(3) == 0 ? 0 : random.Next(0, 400_000),
                    CashCents = random.Next(-200_000, 900_000),
                    CommuteMinutes = (ushort)random.Next(0, 180),
                };
                int quality = random.Next(0, 101);
                bool near = random.Next(2) == 0;
                int old = OldSatisfaction(members, h, quality, near);
                Assert.AreEqual(old, HouseholdRules.Satisfaction(members, h, 0, quality, near), $"case {c}");
                Assert.AreEqual(old, HouseholdRules.SatisfactionPartsOf(members, h, quality, near).Score, $"case {c}");
                members.Dispose();
            }
        }
    }
}
