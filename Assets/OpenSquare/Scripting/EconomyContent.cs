using System;
using System.Collections.Generic;
using System.Linq;
using Lua;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Loads goods and industries from the <c>economy</c> files packages list
    /// in their manifest (<c>economy = ["economy/goods.lua"]</c>), in load
    /// order, into one <see cref="GoodsCatalog"/>. Each file runs in its own
    /// sandbox and returns a table (format in <see cref="GoodsContentReader"/>).
    /// </summary>
    public static class EconomyContent
    {
        public const string ManifestKey = "economy";
        public const string FiscalKey = "fiscal";

        public static GoodsCatalog LoadCatalog(IEnumerable<ModPackage> loadOrder, in SimClock clock, List<string> errors = null)
        {
            var catalog = new GoodsCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in Files(package.Manifest, ManifestKey))
                {
                    try
                    {
                        AddSource(catalog, package.Id, package.ReadText(path), path, clock);
                    }
                    catch (Exception e) when (e is ScriptException || e is ModException || e is GoodsContentReader.ContentException)
                    {
                        if (errors == null) throw;
                        errors.Add(e.Message);
                    }
                }
            }

            return catalog;
        }

        /// <summary>Every fiscal profile the packages declare, in load order.</summary>
        public static List<FiscalProfile> LoadFiscalProfiles(IEnumerable<ModPackage> loadOrder, in SimClock clock, List<string> errors = null)
        {
            var profiles = new List<FiscalProfile>();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in Files(package.Manifest, FiscalKey))
                {
                    try
                    {
                        profiles.AddRange(FiscalFromSource(package.Id, package.ReadText(path), path, clock));
                    }
                    catch (Exception e) when (e is ScriptException || e is ModException || e is GoodsContentReader.ContentException)
                    {
                        if (errors == null) throw;
                        errors.Add(e.Message);
                    }
                }
            }

            return profiles;
        }

        public static List<FiscalProfile> FiscalFromSource(string packageId, string source, string chunkName, in SimClock clock)
        {
            using var sandbox = new LuaSandbox(packageId);
            sandbox.Enter(clock);
            // Content is read at every start and load: it may not act on the world (#509).
            LuaValue[] returned = sandbox.RunWithoutCommands(source, chunkName);
            if (returned.Length == 0) throw new ScriptException($"{packageId}: {chunkName} must return a list of profiles");
            return GoodsContentReader.ReadFiscal(LuaData.ToTree(returned[0], $"{packageId}: {chunkName}"), $"{packageId}: {chunkName}");
        }

        /// <summary>Files a manifest lists under <paramref name="key"/>.</summary>
        public static IEnumerable<string> Files(ModManifest manifest, string key)
        {
            if (manifest.Raw == null || !manifest.Raw.TryGetValue(key, out object v)) return Array.Empty<string>();
            if (v is IList<object> list && list.All(x => x is string)) return list.Cast<string>();
            throw new ModException($"{manifest.Id}: '{key}' must be a list of file names");
        }

        /// <summary>The economy's figures for rulesets and scenarios (money, debt, monthly income and spending, jobs).</summary>
        public static void RegisterStats()
        {
            RuleStats.Register("money", () => EconomySession.Current?.Budget.BalanceCents ?? 0);
            RuleStats.Register("debt", () => EconomySession.Current?.Budget.DebtCents ?? 0);
            RuleStats.Register("monthly_income", () => LastMonth()?.TotalIncome ?? 0);
            RuleStats.Register("monthly_spending", () => LastMonth()?.TotalExpenses ?? 0);
            RuleStats.Register("jobs", () => EconomySession.Current?.ActiveFirms.Sum(f => (long)Math.Max(f.Workers, f.TargetWorkers)) ?? 0);
        }

        static BudgetMonth LastMonth()
        {
            IReadOnlyList<BudgetMonth> h = EconomySession.Current?.Budget.History;
            return h == null || h.Count == 0 ? null : h[h.Count - 1];
        }

        /// <summary>Runs one content file and adds what it returns.</summary>
        public static void AddSource(GoodsCatalog catalog, string packageId, string source, string chunkName, in SimClock clock)
        {
            using var sandbox = new LuaSandbox(packageId);
            sandbox.Enter(clock);
            LuaValue[] returned = sandbox.RunWithoutCommands(source, chunkName); // no commands while content is read (#509)
            if (returned.Length == 0 || !(LuaData.ToTree(returned[0], $"{packageId}: {chunkName}") is IDictionary<string, object> root))
            {
                throw new ScriptException($"{packageId}: {chunkName} must return a table");
            }

            GoodsContentReader.Read(catalog, root, $"{packageId}: {chunkName}");
        }

        /// <summary>
        /// A Lua value as plain data: tables with a list part become lists,
        /// others dictionaries; bounded in values, a shared table counted
        /// each time it is reached (<see cref="LuaData.ToTree"/>, #1064).
        /// </summary>
        public static object ToTree(LuaValue v, int depth) => LuaData.ToTree(v, "content");
    }

    /// <summary>
    /// The economy's fiscal rules: taxes and the debt limit from the ruleset in
    /// force, the rest from the fiscal profile for it, starting money from the
    /// scenario when it gives one.
    /// </summary>
    public sealed class RulesetFiscalRules : IFiscalRules, IPropertyTransferRules, IHomeTaxRules, OpenSquare.Core.Disasters.IRecoveryRules
    {
        readonly Ruleset m_Ruleset;
        readonly FiscalProfile m_Profile;
        readonly List<TaxRate> m_Taxes = new List<TaxRate>();
        SimClock m_Clock;

        public RulesetFiscalRules(Ruleset ruleset, FiscalProfile profile, in SimClock clock)
        {
            m_Ruleset = ruleset ?? throw new ArgumentNullException(nameof(ruleset));
            m_Profile = profile ?? new FiscalProfile();
            m_Clock = clock;
            foreach (TaxRule t in ruleset.Taxes)
            {
                if (!TryMapBase(t, out TaxBase taxBase)) continue;
                m_Taxes.Add(new TaxRate
                {
                    Id = t.Id,
                    Name = t.Name,
                    Base = taxBase,
                    Scope = ScopeOf(t.Id),
                    RateBp = t.DefaultRateBp,
                    MinRateBp = t.MinRateBp,
                    MaxRateBp = t.MaxRateBp,
                    MunicipalShareBp = t.MunicipalShareBp,
                    SetByState = !t.MunicipalitySetsRate,
                    RentedHomePayer = t.RentedHomePayer,
                });
            }
        }

        /// <summary>
        /// The economy's reading of a tax's base. Property transfer taxes
        /// (sale_price on property: an id with "transfer" or "mutation", or
        /// Portugal's "imt") are charged on home sales (issue #275).
        /// </summary>
        public static bool TryMapBase(TaxRule t, out TaxBase taxBase)
        {
            taxBase = default;
            string id = t.Id ?? string.Empty;
            switch (t.Base)
            {
                case "assessed_value": taxBase = TaxBase.Property; return true;
                case "taxable_income": taxBase = TaxBase.Income; return true;
                case "income_tax_collected": taxBase = TaxBase.IncomeTaxCollected; return true;
                case "taxable_profit": taxBase = TaxBase.BusinessProfit; return true;
                case "sale_price":
                    taxBase = id.Contains("transfer") || id.Contains("mutation") || id == "imt" ? TaxBase.PropertyTransfer : TaxBase.Sales;
                    return true;
                case "room_price": taxBase = TaxBase.RoomPrice; return true; // the tourist tax on hotel rooms (issue #307)
                default: return false;
            }
        }

        public static PropertyScope ScopeOf(string taxId)
        {
            string id = taxId ?? string.Empty;
            if (id.Contains("residential") || id.Contains("home")) return PropertyScope.Homes;
            if (id.Contains("business") || id.Contains("commercial") || id.Contains("industrial")) return PropertyScope.Business;
            if (id.Contains("rural")) return PropertyScope.Rural;
            if (id.Contains("urban")) return PropertyScope.Urban;
            return PropertyScope.All;
        }

        public string Id => m_Ruleset.FullId;
        public IReadOnlyList<TaxRate> Taxes => m_Taxes;
        public IReadOnlyList<FeeRule> Fees => m_Profile.Fees;
        public IReadOnlyList<TransferRule> Transfers => m_Profile.Transfers;
        public IReadOnlyList<GrantRule> Grants => m_Profile.Grants;
        public DebtRule Debt => m_Profile.Bank;
        public long MinimumWageMonthCents => m_Profile.MinimumWageMonthCents;
        // A scenario's own sum, else the ruleset's at the difficulty's percentage (#645).
        // Under "Tight budget" (#654) a scenario's sum is cut too; the ruleset's is by the percentage.
        public long StartingCashCents => (Scenarios.Current?.StartMoneyCents is long own ? Core.Goals.GoalModifiers.TightStart(own) : (long?)null)
            ?? Core.Setup.Difficulty.Scale(m_Profile.StartingCashCents, Core.Setup.GameSetup.Current.StartMoneyPercent);
        public int StateIncomeTaxBp => m_Profile.StateIncomeTaxBp;

        /// <summary>The state's recovery fund after a calamity (issue #360), from the fiscal profile.</summary>
        public OpenSquare.Core.Disasters.RecoveryRule Recovery => m_Profile.Recovery;

        public long DebtLimitCents(IReadOnlyList<long> yearlyRevenueCents) =>
            m_Ruleset.Debt == null ? long.MaxValue : m_Ruleset.Debt.LimitCents(yearlyRevenueCents);

        /// <summary>The clock the tax hook sees (seeded random numbers).</summary>
        public void SetClock(in SimClock clock) => m_Clock = clock;

        public long TaxDue(string taxId, long baseCents, int rateBp)
        {
            try
            {
                return m_Ruleset.TaxDue(taxId, baseCents, rateBp, m_Clock);
            }
            catch (ScriptException e)
            {
                // A broken hook must not stop the city: report it and charge the plain rate.
                UnityEngine.Debug.LogError(e.Message);
                return Math.Max(0, EconomyMath.ApplyBp(baseCents, rateBp));
            }
        }

        /// <summary>What details.use says of a home: the ruleset files' own words.</summary>
        static string UseOfHome(bool ownHome) => ownHome ? "own_home" : "home";

        /// <summary>
        /// A month's property tax on a home (issue #1781): the ruleset's tax_due
        /// hook sees the whole year's value, details.use ("own_home", or "home"
        /// for one that is let or empty), details.own_home and
        /// details.dependents, so an allowance a year comes off once, and a
        /// twelfth of what it returns is owed.
        /// </summary>
        public long HomeTaxDue(string taxId, long valueCents, int rateBp, bool ownHome, int dependants)
        {
            if (!m_Ruleset.HasTaxHook) return TaxDue(taxId, valueCents, rateBp) / 12;
            var details = new Dictionary<string, object> { ["use"] = UseOfHome(ownHome), ["own_home"] = ownHome, ["dependents"] = dependants };
            try
            {
                return m_Ruleset.TaxDue(taxId, valueCents, rateBp, m_Clock, details) / 12;
            }
            catch (ScriptException e)
            {
                UnityEngine.Debug.LogError(e.Message);
                return Math.Max(0, EconomyMath.ApplyBp(valueCents, rateBp)) / 12;
            }
        }

        /// <summary>
        /// The property transfer tax on a sale (issue #275): the ruleset's
        /// tax_due hook sees the price and details.use ("own_home" for a home
        /// bought to live in, "home" for one bought to let) and details.own_home.
        /// </summary>
        public long TransferTaxDue(string taxId, long priceCents, int rateBp, bool ownHome)
        {
            var details = new Dictionary<string, object> { ["use"] = UseOfHome(ownHome), ["own_home"] = ownHome };
            try
            {
                return m_Ruleset.TaxDue(taxId, priceCents, rateBp, m_Clock, details);
            }
            catch (ScriptException e)
            {
                UnityEngine.Debug.LogError(e.Message);
                return Math.Max(0, EconomyMath.ApplyBp(priceCents, rateBp));
            }
        }
    }
}
