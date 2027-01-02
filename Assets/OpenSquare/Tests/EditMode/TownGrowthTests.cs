using System;
using NUnit.Framework;
using OpenSquare.Core.People;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What open jobs and the homes' own quality of life do to a town's growth
    /// (issue #1865): with an economy no job was ever counted as open, and a
    /// small town was always judged as an ordinary one. Ten years of the same
    /// rules the game uses (<see cref="NeighbourMigration"/>, <see cref="EarlyNewcomers"/>,
    /// <see cref="DevelopmentDemand"/>), in a town whose developers build
    /// all that is asked for the day it is asked, and from which nobody leaves: the
    /// fastest a town can grow.
    /// </summary>
    public class TownGrowthTests
    {
        const int Years = 10, BuildingMonths = 9;

        /// <summary>
        /// Households after each of ten years: from an empty town of 20 homes (<paramref name="start"/> 0), or from one of
        /// that many households with a few homes free. With <paramref name="jobsToSpare"/> firms always have twice the jobs
        /// its workers fill; otherwise only the space asked for the job seekers brings jobs.
        /// </summary>
        static int[] Grow(bool countsOpenJobs, int quality, int start, bool jobsToSpare)
        {
            const int ReferenceUnemployment = 65, ReferenceQuality = 50;
            long households = start, homes = start == 0 ? 20 : start * 104L / 100, jobs = start == 0 ? 20 : start * 6L / 5;
            var homesComing = new long[BuildingMonths];
            var jobsComing = new long[BuildingMonths];
            var byYear = new int[Years];
            for (int month = 0; month < Years * 12; month++)
            {
                int at = month % BuildingMonths;
                homes += homesComing[at];
                jobs += jobsComing[at];

                long workers = households * 6 / 5;
                if (jobsToSpare) jobs = workers * 2 + 10;
                int seekers = (int)Math.Max(0, workers - jobs), open = countsOpenJobs ? (int)Math.Max(0, jobs - workers) : 0;
                int unemployment = workers == 0 ? 0 : (int)(seekers * 1000L / workers);
                int attraction = NeighbourMigration.Attraction(ReferenceUnemployment, ReferenceQuality, unemployment, quality, open, seekers);

                int vacant = (int)(homes - households);
                int wanted = NeighbourMigration.NewcomerHouseholds(vacant, attraction, 100, 1000, out int share);
                int residents = (int)(households * 5 / 2);
                if (EarlyNewcomers.Applies(residents))
                {
                    wanted = 0;
                    for (int day = 0; day < EarlyNewcomers.DaysPerMonth; day++)
                    {
                        wanted += EarlyNewcomers.DailyWanted(share, attraction, residents + wanted * 5 / 2, vacant - wanted, 7u, month * 30L + day);
                    }
                }

                households += wanted;
                long building = 0, jobsBuilding = 0;
                for (int m = 0; m < BuildingMonths; m++)
                {
                    if (m == at) continue;
                    building += homesComing[m];
                    jobsBuilding += jobsComing[m];
                }

                DevelopmentDemand demand = DevelopmentDemand.Compute(new DevelopmentDemand.Inputs
                {
                    Households = (int)households,
                    Homes = (int)homes,
                    VacantHomes = (int)(homes - households),
                    HomesBuilding = (int)building,
                    Attraction = attraction,
                    JobSeekers = seekers,
                    OpenJobs = open,
                    DemandPercent = 100,
                });
                homesComing[at] = demand.Shortfall[DevelopmentDemand.Housing];
                // Firms fill the space asked for the job seekers, a job each 25 m², and bring a fifth more jobs than that.
                long area = 0;
                for (int u = DevelopmentDemand.Shops; u < DevelopmentDemand.UseCount; u++) area += demand.Wanted[u];
                jobsComing[at] = Math.Max(0, area / DevelopmentDemand.FloorAreaPerSeekerM2 * 6 / 5 - jobsBuilding);
                if (month % 12 == 11) byYear[month / 12] = (int)households;
            }

            return byYear;
        }

        [Test]
        public void TenYearsOfGrowthStayBounded([Values(0, 2_000, 20_000)] int start, [Values(false, true)] bool jobsToSpare)
        {
            int[] before = Grow(false, 50, start, jobsToSpare);
            foreach (int quality in new[] { 35, 50, 65, 80 })
            {
                int[] after = Grow(true, quality, start, jobsToSpare);
                TestContext.WriteLine($"quality {quality}: before {string.Join(" ", before)}; after {string.Join(" ", after)}");
                Assert.That(after[Years - 1], Is.InRange(1, before[Years - 1] * 2), $"quality {quality}: never twice the town it would have been");
                for (int y = 4; y < Years; y++)
                {
                    Assert.That(after[y], Is.LessThanOrEqualTo(after[y - 1] * (start == 0 ? 15 : 11) / 10), $"quality {quality}, year {y + 1}: half as many again at most, a tenth in a grown town");
                }
            }
        }

        [Test]
        public void AYoungTownWithoutServicesStillGrows()
        {
            // No mains, no sewers: homes near 0, everyone at work, the 65 per thousand and 50 of outside.
            int At(int average, int residents) => NeighbourMigration.Attraction(65, 50, 0, EarlyNewcomers.JudgedQuality(average, residents), 0, 0);
            Assert.That(At(1, 300), Is.GreaterThanOrEqualTo(EarlyNewcomers.MinAttraction), "people still come");
            Assert.That(At(1, 300), Is.LessThan(At(50, 300)), "but fewer than to an ordinary town");
            Assert.That(At(1, EarlyNewcomers.GrownTownResidents), Is.LessThan(EarlyNewcomers.MinAttraction), "a grown town has no excuse");
            Assert.That(EarlyNewcomers.JudgedQuality(65, 300), Is.EqualTo(65), "a good town keeps what it has");
            for (int r = 0, last = 100; r <= 2_500; r += 50)
            {
                int q = EarlyNewcomers.JudgedQuality(0, r);
                Assert.That(q, Is.InRange(last == 100 ? 0 : last - 2, last), $"fades without a step, {r} residents");
                last = q;
            }
        }

        [Test]
        public void OpenJobsAndGoodHomesBringMorePeople()
        {
            int ordinary = Grow(false, 50, 0, true)[Years - 1];
            Assert.That(Grow(true, 50, 0, true)[Years - 1], Is.GreaterThan(ordinary), "open jobs count");
            Assert.That(Grow(true, 35, 0, false)[Years - 1], Is.LessThan(Grow(true, 65, 0, false)[Years - 1]), "a bad town grows slower than a good one");
        }
    }
}
