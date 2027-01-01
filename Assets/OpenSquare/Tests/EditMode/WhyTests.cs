using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Explain;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Why cards and residents' thoughts (issues #664, #680): the split
    /// formulas give exactly the numbers the whole ones gave, so saves and
    /// replays do not change, and the parts add up to the figure.
    /// </summary>
    public class WhyTests
    {
        // ---------- Satisfaction ----------

        /// <summary><c>HouseholdRules.Satisfaction</c> as it was before the split (#664), for housed households.</summary>
        static int OldSatisfaction(int members, int workingAge, int seeking, int religious, int health,
            int income, int rent, long cash, int commute, int qualityOfLife, bool religiousServiceNear)
        {
            int score = 50;
            if (workingAge > 0)
            {
                score += 15 - 40 * seeking / workingAge;
            }

            if (income > 0)
            {
                int rentShare = (int)((long)rent * 100 / income);
                score += rentShare < 30 ? 10 : rentShare > 50 ? -20 : 0;
            }
            else if (rent > 0)
            {
                score -= 25;
            }

            if (cash < 0) score -= 10;
            score += (qualityOfLife - 50) / 2;
            if (commute > 45) score -= (commute - 45) / 3;
            if (members > 0 && health / members < 50) score -= 10;
            if (religious > 0 && members > 0) score += (religiousServiceNear ? 5 : -5) * religious / members;
            return Math.Max(0, Math.Min(100, score));
        }

        [Test]
        public void SatisfactionPartsGiveTheOldScoreExactly()
        {
            var random = new Random(664);
            for (int i = 0; i < 50_000; i++)
            {
                int members = random.Next(0, 7);
                int workingAge = random.Next(0, members + 1);
                int seeking = random.Next(0, workingAge + 1);
                int religious = random.Next(0, members + 1);
                int health = random.Next(0, 101) * members;
                int income = random.Next(4) == 0 ? 0 : random.Next(-1000, 900_000);
                int rent = random.Next(3) == 0 ? 0 : random.Next(0, 400_000);
                long cash = random.Next(-500_000, 2_000_000);
                int commute = random.Next(0, 200);
                int quality = random.Next(0, 101);
                bool near = random.Next(2) == 0;

                SatisfactionParts p = SatisfactionParts.Of(members, workingAge, seeking, religious, health, income, rent, cash, commute, quality, near);
                Assert.AreEqual(OldSatisfaction(members, workingAge, seeking, religious, health, income, rent, cash, commute, quality, near), p.Score, $"case {i}");
                Assert.AreEqual(Math.Max(0, Math.Min(100, p.Sum)), p.Score);
            }
        }

        [Test]
        public void TheSatisfactionCardAddsUpToTheScore()
        {
            SatisfactionParts p = SatisfactionParts.Of(3, 2, 1, 1, 150, 200_000, 120_000, -10, 75, 40, false);
            WhyParts why = WhyBuilders.Satisfaction(p);
            Assert.AreEqual(p.Sum, why.Sum, 1e-9, "the neutral 50 and the bars add up to the sum before the clamp");
            Assert.AreEqual(p.Score, why.Figure, 1e-9);
            Assert.AreEqual("Rent against income", why.Top(1)[0].English, "a rent over half the income weighs most");

            WhyParts homeless = WhyBuilders.Satisfaction(SatisfactionParts.OfHomeless(Homelessness.Satisfaction(Homelessness.State.RoughSleeping)));
            Assert.AreEqual(Homelessness.Satisfaction(Homelessness.State.RoughSleeping), homeless.Figure, 1e-9);
        }

        // ---------- Approval ----------

        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public long MoneyCents => 0;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 900;
            public int TaxRateBp(string taxId) => 60;
        }

        static PoliticsWorld World(uint seed, int days)
        {
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 500, Seed = seed }, City = new City() };
            var w = new PoliticsWorld(new SimpleRules(), services, seed, Start, new PoliticsSetup());
            w.StepDay(Start);
            for (int i = 0; i < days; i++) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
            return w;
        }

        /// <summary><c>Electorate.UpdateApproval</c>'s sum for one household as it was before the split (#664), without the trust in the mayor's party, which counts once, in the vote (#1789).</summary>
        static int OldApproval(HouseholdOpinion o, in VoterHousehold v, PoliticsWorld world)
        {
            Party mayor = world.MayorParty;
            int approval = 5_000 + (o.MoodBp - 6_000) * 3 / 2;
            if (mayor != null)
            {
                approval += (150 - o.Ideology.DistanceTo(mayor.Ideology)) * 12;
                approval += world.News.EffectOn(mayor.Id, v.Home, world.Day);
            }

            approval += world.LocalProjectEffect(o, v);
            approval += PoliticsWorld.GroupEffect(o); // the interest groups came later (#756)
            return PMath.Clamp(approval, 0, 10_000);
        }

        [Test]
        public void ApprovalPartsGiveTheOldApprovalExactly([Values(3u, 11u, 47u)] uint seed)
        {
            PoliticsWorld w = World(seed, 150);
            Electorate e = w.Electorate;
            Assert.Greater(e.Opinions.Count, 0);
            for (int i = 0; i < e.Opinions.Count; i++)
            {
                HouseholdOpinion o = e.Opinions[i];
                VoterHousehold v = e.Voters[i];
                ApprovalParts parts = Electorate.ApprovalOf(o, v, w);
                Assert.AreEqual(OldApproval(o, v, w), parts.Approval, $"household {o.Id}");
                Assert.AreEqual(o.ApprovalBp, parts.Approval, "what the day's update kept");
            }
        }

        [Test]
        public void TheApprovalCardIsTheMeanOfTheHouseholdsParts()
        {
            PoliticsWorld w = World(5, 60);
            Electorate e = w.Electorate;
            double sum = 0, electors = 0;
            for (int i = 0; i < e.Opinions.Count; i++)
            {
                int n = Math.Max(0, e.Voters[i].Electors);
                sum += (double)Electorate.ApprovalOf(e.Opinions[i], e.Voters[i], w).Sum * n;
                electors += n;
            }

            WhyParts why = WhyBuilders.ApprovalNow(w);
            Assert.AreEqual(sum / electors, why.Sum, 1e-6, "undecided plus the mean parts is the mean leaning");
            Assert.AreSame(WhyBuilders.Approval(w), WhyBuilders.Approval(w), "kept for the rest of the game day");
            WhyBuilders.Reset();
        }

        [Test]
        public void MoodSplitByTopicAddsUpToTheMoodPart()
        {
            PoliticsWorld w = World(7, 30);
            foreach (HouseholdOpinion o in w.Electorate.Opinions.Take(50))
            {
                int mood = (o.MoodBp - 6_000) * 3 / 2;
                Assert.AreEqual(mood, WhyBuilders.MoodByTopic(o, mood).Sum(), 1e-6);
            }
        }

        // ---------- Demand ----------

        [Test]
        public void DemandPartsAddUpToTheShortfall()
        {
            var random = new Random(258);
            for (int i = 0; i < 2_000; i++)
            {
                var input = new DevelopmentDemand.Inputs
                {
                    Households = random.Next(0, 50_000),
                    Homeless = random.Next(0, 300),
                    Homes = random.Next(0, 60_000),
                    VacantHomes = random.Next(0, 3_000),
                    HomesBuilding = random.Next(0, 800),
                    Attraction = random.Next(0, 101),
                    JobSeekers = random.Next(0, 5_000),
                    OpenJobs = random.Next(0, 5_000),
                    PremisesWantedM2 = Enumerable.Range(0, DevelopmentDemand.UseCount).Select(_ => (long)random.Next(0, 90_000)).ToArray(),
                    PremisesVacantM2 = Enumerable.Range(0, DevelopmentDemand.UseCount).Select(_ => (long)random.Next(0, 40_000)).ToArray(),
                    PremisesBuildingM2 = Enumerable.Range(0, DevelopmentDemand.UseCount).Select(_ => (long)random.Next(0, 20_000)).ToArray(),
                    ResidentTaxExcessBp = random.Next(-500, 2_600),
                    BusinessTaxExcessBp = random.Next(-1_500, 9_000),
                    DemandPercent = random.Next(0, 3) * 50,
                };
                DevelopmentDemand d = DevelopmentDemand.Compute(input);
                for (int u = 0; u < DevelopmentDemand.UseCount; u++)
                {
                    DemandParts p = d.Parts(u);
                    Assert.AreEqual(d.Shortfall[u], Math.Max(0, p.Sum), $"case {i}, use {u}");
                    Assert.AreEqual(0, p.TakenToday);
                }

                // The day's developers take some: the card says so.
                d.Supply(random.Next(0, 200), new long[] { 0, 3_000, 2_000, 1_000, 0 });
                for (int u = 0; u < DevelopmentDemand.UseCount; u++)
                {
                    DemandParts p = d.Parts(u);
                    Assert.AreEqual(d.Shortfall[u], Math.Max(0, p.Sum) + p.TakenToday, $"case {i}, use {u}, after supply");
                    Assert.LessOrEqual(p.TakenToday, 0);
                    WhyParts why = WhyBuilders.Demand(d, u);
                    Assert.AreEqual(d.Shortfall[u], why.Figure, 1e-9);
                }
            }
        }

        // ---------- The card's bars ----------

        [Test]
        public void TopFoldsSmallPartsIntoOtherAndKeepsTheSum()
        {
            var why = new WhyParts("Test", WhyUnit.Points) { Start = 50 };
            why.AddPart("Home", "b", -20).AddPart("Work", "a", 20).AddPart("Traffic", "c", 5).AddPart("Health", "d", 0.5).AddPart("Money", "e", 0);
            List<WhyPart> top = why.Top(2);
            CollectionAssert.AreEqual(new[] { "a", "b", WhyParts.OtherEnglish }, top.Select(p => p.English), "largest first, ties by name, the rest folded");
            Assert.AreEqual(why.Sum - why.Start, top.Sum(p => p.Value), 1e-9, "the folded part keeps the bars adding up");
            Assert.AreEqual(4, why.Parts.Count, "a part of nothing is left out");
        }

        [Test]
        public void ProfitPartsAreTheAccounts()
        {
            var a = new FirmAccounts { Sales = 900_00, Exports = 100_00, Inputs = 300_00, Freight = 50_00, Wages = 500_00, Rent = 120_00, Taxes = 40_00 };
            Assert.AreEqual(a.Profit, WhyBuilders.Profit(a).Sum, 1e-9);
        }

        // ---------- Thoughts ----------

        static ThoughtInputs Housed(SatisfactionParts p, uint id = 1, int members = 3, int seeking = 0) =>
            new ThoughtInputs { HouseholdId = id, Parts = p, Members = members, Seeking = seeking, Working = members - seeking };

        [Test]
        public void TheThoughtIsTheHeaviestPart()
        {
            var p = new SatisfactionParts { Rent = -20, Quality = 5, Jobs = 15 };
            Assert.AreEqual("We can't keep up with the rent.", Thoughts.ForHousehold(Housed(p)).English);

            Thought jobs = Thoughts.ForHousehold(Housed(new SatisfactionParts { Jobs = -25 }, members: 4, seeking: 3));
            Assert.AreEqual(ThoughtCause.Jobs, jobs.Cause);
            Assert.AreEqual(3, jobs.Count);
            Assert.AreEqual("{0} of us are still looking for work.", jobs.ToString());

            Assert.AreEqual("Life here is fine.", Thoughts.ForHousehold(Housed(default)).English);
        }

        [Test]
        public void GoodThingsAreSaidToo()
        {
            var p = new SatisfactionParts { Quality = 20, Jobs = 15 };
            var topics = new int[Topics.Count];
            for (int t = 0; t < topics.Length; t++) topics[t] = 5_000;
            topics[(int)Topic.Services] = 9_000;
            ThoughtInputs input = Housed(p);
            input.TopicSatisfaction = topics;
            Thought t1 = Thoughts.ForHousehold(input);
            Assert.IsFalse(t1.IsComplaint);
            Assert.AreEqual("We like it here: the school is close.", t1.English);
        }

        [Test]
        public void AWorseNeighbourhoodNamesItsTrouble()
        {
            var topics = new int[Topics.Count];
            for (int t = 0; t < topics.Length; t++) topics[t] = 5_000;
            topics[(int)Topic.Noise] = 1_500;
            ThoughtInputs input = Housed(new SatisfactionParts { Quality = -20 });
            input.TopicSatisfaction = topics;
            Assert.AreEqual("The noise never stops around here.", Thoughts.ForHousehold(input).English);
        }

        [Test]
        public void TiesGoByHouseholdIdTheSameEveryTime()
        {
            var p = new SatisfactionParts { Rent = -10, Debt = -10 };
            string a = Thoughts.ForHousehold(Housed(p, id: 10)).English, b = Thoughts.ForHousehold(Housed(p, id: 11)).English;
            Assert.AreNotEqual(a, b, "two households with the same tie can say different things");
            Assert.AreEqual(a, Thoughts.ForHousehold(Housed(p, id: 10)).English, "and each always says the same");
        }

        [Test]
        public void HomelessHouseholdsSayWhereTheySleep()
        {
            ThoughtInputs input = Housed(SatisfactionParts.OfHomeless(10));
            input.Sheltered = true;
            Assert.AreEqual(ThoughtCause.Homeless, Thoughts.ForHousehold(input).Cause);
            Assert.AreEqual("We sleep in a shelter: no home here is cheap enough.", Thoughts.ForHousehold(input).English);
        }

        [Test]
        public void APersonSpeaksForThemselvesOnlyWhenTheyStandOut()
        {
            Assert.AreEqual(ThoughtCause.School, Thoughts.ForPerson(true, false, 0, 90).Value.Cause);
            Assert.AreEqual(7, Thoughts.ForPerson(false, true, 7, 90).Value.Count);
            Assert.IsNull(Thoughts.ForPerson(false, true, 1, 90));
            Assert.IsNull(Thoughts.ForPerson(false, false, 0, 80));
        }

        [Test]
        public void ThoughtsAreWrittenOutWithTheirCountAndName()
        {
            Thought jobs = Thoughts.ForHousehold(Housed(new SatisfactionParts { Jobs = -25 }, members: 4, seeking: 3));
            Assert.AreEqual("3 of us are still looking for work.", Thoughts.Say(jobs));
            Assert.AreEqual("Getting to work takes 80 minutes each way.", Thoughts.Say(Thoughts.ForHousehold(new ThoughtInputs
            {
                HouseholdId = 2, Members = 1, CommuteMinutes = 80, Parts = new SatisfactionParts { Commute = -11 },
            })));
            Assert.IsNull(OpenSquare.UI.HouseholdFacts.HouseholdName(" "), "no family name: the card keeps the household's kind");
            Assert.AreEqual("The Silva household", OpenSquare.UI.HouseholdFacts.HouseholdName("Silva"));

            PoliticsWorld w = World(13, 40);
            StringAssert.StartsWith("The Silva household: “", Thoughts.CitizenQuoteText(w.Electorate, true, _ => "Silva"));
            StringAssert.StartsWith("A resident: “", Thoughts.CitizenQuoteText(w.Electorate, true, _ => ""));
        }

        [Test]
        public void AFirmsWeakMonthGivesItsCausesWorstFirst()
        {
            var holdbacks = new List<OpenSquare.UI.FirmHoldback> { new OpenSquare.UI.FirmHoldback("No power at its premises", 0) };
            List<string> causes = OpenSquare.UI.FirmFacts.ProfitCauses(0, holdbacks, 3, 5, true, 0);
            Assert.AreEqual("No power at its premises", causes[0]);
            Assert.AreEqual(3, causes.Count, "the outage, the staff and the inputs");
            Assert.IsEmpty(OpenSquare.UI.FirmFacts.ProfitCauses(FirmOutages.Full, new List<OpenSquare.UI.FirmHoldback>(), 5, 5, false, 0));
        }

        [Test]
        public void TheCitizenFeedQuotesTheSameResidentEveryTime()
        {
            PoliticsWorld a = World(13, 40), b = World(13, 40);
            Assert.IsTrue(Thoughts.CitizenQuote(a.Electorate, true, out int idA, out Thought tA));
            Assert.IsTrue(Thoughts.CitizenQuote(b.Electorate, true, out int idB, out Thought tB));
            Assert.AreEqual(idA, idB);
            Assert.AreEqual(tA.English, tB.English);
            Assert.IsTrue(tA.IsComplaint);
            Assert.IsFalse(Thoughts.CitizenQuote(null, true, out _, out _));
        }
    }
}
