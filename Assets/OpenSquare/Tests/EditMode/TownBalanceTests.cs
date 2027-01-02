using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The money of whole towns of 2,000 and 20,000 people under the default
    /// rules, without the game around them (issue #1787): the shipped goods and
    /// firms, tax rates, fee, transfer and services' upkeep, with invented
    /// households and premises. Says what a town takes in, what its services
    /// cost and what the taxes really take, so <see cref="TaxBurden"/>'s
    /// typical household and firm stay close to the ones that pay.
    /// Every household owns its home here and nobody comes or leaves: who bears the tax on a let home and how
    /// taxes keep people and firms away are in <see cref="HomeTaxesTests"/>, <see cref="DevelopmentDemandTests"/> and
    /// <see cref="HouseholdVotersTests"/>, and the figures at the highest rates are for a town that keeps its people.
    /// Roads, networks and staff housing are not in it: their costs depend on
    /// what the player draws. Each figure is printed.
    /// </summary>
    public class TownBalanceTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static string Packages
        {
            get
            {
                string dir = Directory.GetCurrentDirectory();
                for (int i = 0; i < 8 && dir != null; i++, dir = Path.GetDirectoryName(dir))
                {
                    string candidate = Path.Combine(dir, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }

                throw new AssertionException("Assets/StreamingAssets/Packages not found");
            }
        }

        static LuaValue Run(params string[] path)
        {
            string file = Path.Combine(new[] { Packages }.Concat(path).ToArray());
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            state.OpenMathLibrary();
            return state.DoStringAsync(File.ReadAllText(file), Path.GetFileName(file)).AsTask().GetAwaiter().GetResult()[0];
        }

        static IEnumerable<IDictionary<string, object>> Entries(object list) => ((IEnumerable<object>)list).Cast<IDictionary<string, object>>();

        static long Cents(object euros) => (long)Math.Round((double)euros * 100);

        static int Bp(object share) => (int)Math.Round((double)share * 10_000);

        /// <summary>The default ruleset's taxes and the default profile's fee and transfer, as the game reads them.</summary>
        static FixedFiscalRules DefaultRules()
        {
            Assert.That(Run("core.rules", "rulesets", "default.lua").TryRead(out LuaTable root), Is.True);
            var rules = new FixedFiscalRules { TaxList = new List<TaxRate>(), FeeList = new List<FeeRule>(), TransferList = new List<TransferRule>(), GrantList = new List<GrantRule>() };
            foreach (IDictionary<string, object> t in Entries(LuaData.ToTree(root["taxes"], "taxes")))
            {
                string id = (string)t["id"];
                (TaxBase taxBase, PropertyScope scope) = id switch
                {
                    "property_residential" => (TaxBase.Property, PropertyScope.Homes),
                    "property_business" => (TaxBase.Property, PropertyScope.Business),
                    "income" => (TaxBase.Income, PropertyScope.All),
                    "business_profit" => (TaxBase.BusinessProfit, PropertyScope.All),
                    "sales" => (TaxBase.Sales, PropertyScope.All),
                    "tourist" => (TaxBase.RoomPrice, PropertyScope.All),
                    "property_transfer" => (TaxBase.PropertyTransfer, PropertyScope.All),
                    _ => throw new AssertionException($"a tax this test does not know: {id}"),
                };
                rules.TaxList.Add(new TaxRate
                {
                    Id = id, Name = id, Base = taxBase, Scope = scope, RateBp = Bp(t["default_rate"]), MinRateBp = Bp(t["min_rate"]), MaxRateBp = Bp(t["max_rate"]), MunicipalShareBp = 10_000,
                });
            }

            IDictionary<string, object> profile = Entries(LuaData.ToTree(Run("core.economy", "economy", "fiscal.lua"), "fiscal")).Single(p => (string)p["ruleset"] == "*");
            foreach (IDictionary<string, object> f in Entries(profile["fees"]))
            {
                rules.FeeList.Add(new FeeRule { Id = (string)f["id"], Name = (string)f["name"], AmountCents = Cents(f["default_amount"]), MinCents = Cents(f["min_amount"]), MaxCents = Cents(f["max_amount"]) });
            }

            foreach (IDictionary<string, object> t in Entries(profile["transfers"]))
            {
                rules.TransferList.Add(new TransferRule { Id = (string)t["id"], Name = (string)t["name"], BasePerYearCents = Cents(t["base_per_year"]), PerResidentPerYearCents = Cents(t["per_resident_per_year"]) });
            }

            rules.MinimumWageMonthCents = Cents(profile["minimum_wage_month"]);
            rules.StateIncomeTaxBp = Bp(profile["state_income_tax"]);
            return rules;
        }

        /// <summary>A month's upkeep of these service buildings (id, how many), cents, from the shipped files.</summary>
        static long UpkeepCents(params (string id, int count)[] buildings)
        {
            var upkeep = new Dictionary<string, long>();
            foreach (string[] file in new[]
            {
                new[] { "core.europe-services", "services", "health.lua" }, new[] { "core.europe-services", "services", "education.lua" },
                new[] { "core.europe-services", "services", "fire.lua" }, new[] { "core.europe-services", "services", "police.lua" },
                new[] { "core.europe-services", "services", "post.lua" }, new[] { "core.europe-services", "services", "deathcare.lua" },
                new[] { "core.europe-waste", "services", "waste.lua" }, new[] { "core.europe-parks", "services", "parks.lua" },
            })
            {
                var root = (IDictionary<string, object>)LuaData.ToTree(Run(file), file[2]);
                foreach (IDictionary<string, object> s in Entries(root["services"]))
                {
                    if (s.TryGetValue("upkeep", out object euros)) upkeep[(string)s["id"]] = Cents(euros);
                }
            }

            return buildings.Sum(b => upkeep[b.id] * b.count);
        }

        /// <summary>
        /// The invented households in homes at the game's price: the housing market lets an ordinary
        /// home of two bedrooms for 750 a month. The stand-in's own homes are worth half as much again.
        /// </summary>
        sealed class HouseholdsInOrdinaryHomes : IHouseholdDirectory, IEconomyMonthListener
        {
            readonly SyntheticHouseholds m_Of;
            readonly List<HouseholdView> m_Views = new List<HouseholdView>();

            public HouseholdsInOrdinaryHomes(SyntheticHouseholds of) => m_Of = of;

            public int Population => m_Of.Population;

            public void GetHouseholds(List<HouseholdView> into)
            {
                m_Views.Clear();
                m_Of.GetHouseholds(m_Views);
                foreach (HouseholdView view in m_Views)
                {
                    HouseholdView h = view;
                    h.HomeAssessedValueCents = RentMarket.Price(RentMarket.Housing, 750_00);
                    into.Add(h);
                }
            }

            public void GetJobSeekers(List<JobSeeker> into) => m_Of.GetJobSeekers(into);
            public void Credit(int householdId, long cents, MoneyReason reason) => m_Of.Credit(householdId, cents, reason);
            public bool TryDebit(int householdId, long cents, MoneyReason reason) => m_Of.TryDebit(householdId, cents, reason);
            public void TakeLeavers(List<JobLeaver> into) => m_Of.TakeLeavers(into);
            public void SetEmployment(long personId, int firmId, MapPoint workplace, long monthlyWageCents) => m_Of.SetEmployment(personId, firmId, workplace, monthlyWageCents);
            public void OnEconomyMonthClosed(long calendarMs) => ((IEconomyMonthListener)m_Of).OnEconomyMonthClosed(calendarMs);
        }

        /// <summary>One town's month, averaged over the last four months of its first year.</summary>
        sealed class Month
        {
            public int People;
            public long Taxes, Fees, Transfers, HouseholdIncome, HomeValue, ProfitOfFirms, PremisesValue, Sales;

            /// <summary>Of the households in which everybody who can work has a job.</summary>
            public long IncomeOfWorking, HomesOfWorking;
            public readonly Dictionary<string, long> ByTax = new Dictionary<string, long>();
            public long Revenue => Taxes + Fees + Transfers;
        }

        static Month Live(int people, Func<TaxRate, int> rate)
        {
            const int months = 12, counted = 4;
            var services = new EconomyServices { Households = new HouseholdsInOrdinaryHomes(new SyntheticHouseholds(people * 10 / 26, new MapPoint(0, 0), people >= 10_000 ? 3_000 : 1_200, 17)), Sites = new VirtualSites() };
            var links = new FixedConnections();
            links.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-6_000, 0), RegionId = 0 } });
            services.Connections = links;
            FixedFiscalRules rules = DefaultRules();
            var w = new EconomyWorld(FreightFixtures.ReadGoods(), rules, services, 17, Start);
            foreach (TaxRate t in rules.TaxList) Assert.That(w.Budget.SetTaxRate(t.Id, rate(t)), Is.Null);

            var m = new Month { People = services.Households.Population };
            long now = Start;
            var households = new List<HouseholdView>();
            var seekers = new List<JobSeeker>();
            for (int k = 0; k < months; k++)
            {
                int closed = w.Budget.History.Count;
                while (w.Budget.History.Count == closed) w.Step(now += EconomyMath.MsPerHour);
                if (k < months - counted) continue;
                foreach (KeyValuePair<string, long> line in w.Budget.History.Last().Income)
                {
                    if (line.Key.StartsWith("tax:", StringComparison.Ordinal))
                    {
                        m.Taxes += line.Value / counted;
                        string id = line.Key.Substring(4);
                        m.ByTax[id] = (m.ByTax.TryGetValue(id, out long sum) ? sum : 0) + line.Value / counted;
                    }
                    else if (line.Key.StartsWith("fee:", StringComparison.Ordinal)) m.Fees += line.Value / counted;
                    else if (line.Key.StartsWith("transfer:", StringComparison.Ordinal)) m.Transfers += line.Value / counted;
                }

                households.Clear();
                services.Households.GetHouseholds(households);
                m.HouseholdIncome += households.Sum(h => h.MonthlyIncomeCents) / counted;
                m.HomeValue += households.Sum(h => h.HomeAssessedValueCents) / counted;
                seekers.Clear();
                services.Households.GetJobSeekers(seekers);
                var looking = new HashSet<int>(seekers.Select(s => s.HouseholdId));
                foreach (HouseholdView h in households)
                {
                    if (h.Persons == h.Dependants || looking.Contains(h.Id)) continue;
                    m.IncomeOfWorking += h.MonthlyIncomeCents;
                    m.HomesOfWorking += h.HomeAssessedValueCents;
                }

                foreach (Firm f in w.Firms)
                {
                    if (f.State != FirmState.Active) continue;
                    m.ProfitOfFirms += Math.Max(0, f.LastMonth.Profit) / counted;
                    if (services.Sites.TryGetSite(f.SiteId, out FirmSite site)) m.PremisesValue += site.AssessedValueCents / counted;
                }
            }

            TestContext.WriteLine($"{m.People} people: {m.Revenue / 100:N0} a month = taxes {m.Taxes / 100:N0} ({string.Join(", ", m.ByTax.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key} {t.Value / 100:N0}"))}), fees {m.Fees / 100:N0}, transfers {m.Transfers / 100:N0}; "
                + $"households' income {m.HouseholdIncome / 100:N0}, homes worth {m.HomeValue / (double)m.HouseholdIncome:N0} months of it and {m.HomesOfWorking / (double)Math.Max(1, m.IncomeOfWorking):N0} where all who can work do; firms' profit {m.ProfitOfFirms / 100:N0}, premises worth {m.PremisesValue / (double)Math.Max(1, m.ProfitOfFirms):N0} months of it");
            return m;
        }

        /// <summary>What a town of this size runs every day: schools, fire, police, refuse, a cemetery, parks.</summary>
        static long EverydayServices(bool large) => large
            ? UpkeepCents(("education.primary", 4), ("education.secondary", 1), ("fire.station", 1), ("police.station", 1), ("garbage.depot", 1), ("garbage.landfill", 1), ("deathcare.cemetery", 2), ("parks.large", 2), ("parks.playground", 10))
            : UpkeepCents(("education.primary", 1), ("fire.volunteer", 1), ("police.post", 1), ("garbage.depot", 1), ("deathcare.cemetery", 1), ("parks.small", 1), ("parks.playground", 1));

        /// <summary>What the state pays for in some regions and the city does by default: health centres and post offices.</summary>
        static long HealthAndPost(bool large) => large
            ? UpkeepCents(("health.centre", 2), ("post.office", 2))
            : UpkeepCents(("health.centre", 1), ("post.office", 1));

        /// <summary>
        /// The city pays for health and post by default, and the default rates leave it short of them: the reason
        /// to raise taxes (issue #1787). In their first year the highest rates close the gap in the larger town;
        /// in the small one they pay for the everyday services and only part of health and post. A district
        /// hospital is out of reach of both at any rate; its cost is printed, not judged.
        /// </summary>
        [TestCase(2_000)]
        [TestCase(20_000, Category = TestCategories.Slow)]
        [Category(TestCategories.Slow)]
        public void ATownsMoneyUnderTheDefaultRules(int people)
        {
            bool large = people >= 10_000;
            Month normal = Live(people, t => t.RateBp);
            Month most = Live(people, t => t.MaxRateBp);
            long everyday = EverydayServices(large), health = HealthAndPost(large);
            TestContext.WriteLine($"everyday services {everyday / 100:N0}, health and post {health / 100:N0}, a district hospital {UpkeepCents(("health.hospital", 1)) / 100:N0}");

            Assert.That(normal.ByTax["property_residential"], Is.GreaterThan(0), "homes pay property tax");
            Assert.That(normal.Revenue, Is.GreaterThan(everyday * 2 / 5), "the default rates carry much of the everyday services");
            Assert.That(normal.Revenue, Is.LessThan(everyday + health), "but not health and post too");
            Assert.That(most.Revenue, Is.GreaterThan(large ? everyday + health : everyday), "higher taxes pay for more of them");

            // The typical firm of TaxBurden is like these, and its typical household like those that live on wages:
            // most people here find no job in the first year, and live on benefits in homes they could not pay for.
            Assert.That(normal.HomesOfWorking / (double)normal.IncomeOfWorking, Is.InRange(TaxBurden.HomeValueMonths / 2.0, TaxBurden.HomeValueMonths * 2.0));
            Assert.That(normal.PremisesValue / (double)normal.ProfitOfFirms, Is.InRange(TaxBurden.PremisesValueMonths / 2.0, TaxBurden.PremisesValueMonths * 2.0));
        }
    }
}
