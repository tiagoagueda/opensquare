using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// Who bears the property tax on a rented home (issue #1781), from the
    /// ruleset's <c>rented_home_payer</c>. A household that owns its home pays
    /// all of it, and an empty home's owner too.
    /// </summary>
    public enum HomeTaxPayer : byte
    {
        /// <summary>The home's owner, from the building's account.</summary>
        Owner = 0,

        /// <summary>Half the owner, half the household that lives in it.</summary>
        Shared,

        /// <summary>The household that lives in it.</summary>
        Resident,
    }

    /// <summary>
    /// Fiscal rules whose property tax on a home depends on who lives in it
    /// (Portugal's IMI familiar takes a sum a year off an own home with
    /// dependants). Rules without it charge <see cref="IFiscalRules.TaxDue"/> (issue #1781).
    /// </summary>
    public interface IHomeTaxRules
    {
        /// <summary>
        /// A month's property tax on a home worth <paramref name="valueCents"/>, cents: a
        /// twelfth of the year's, so a yearly allowance is spread over the months.
        /// </summary>
        long HomeTaxDue(string taxId, long valueCents, int rateBp, bool ownHome, int dependants);
    }

    /// <summary>The homes of one building that nobody living in them owns: let, or standing empty.</summary>
    public struct LetHomes
    {
        /// <summary>Which building, for <see cref="IHomeOwners.Charge"/>.</summary>
        public int Id;
        public MapPoint Position;
        public int Let;
        public int Empty;

        /// <summary>Assessed value of one home, cents.</summary>
        public long HomeValueCents;
    }

    /// <summary>
    /// The private owners of homes, kept by zoning and buildings: the economy
    /// takes their part of the property tax from their accounts. Public owners
    /// are left out: the municipality would pay itself.
    /// </summary>
    public interface IHomeOwners
    {
        /// <summary>Every building with homes let or empty, ordered by id.</summary>
        void GetLetHomes(List<LetHomes> into);

        /// <summary>Takes the tax from the building owner's account, which may go into debt; a negative sum gives back.</summary>
        void Charge(int id, long cents);
    }

    /// <summary>The property tax on homes, the same for the economy that charges it and the voters who judge it (issue #1781).</summary>
    public static class HomeTaxes
    {
        /// <summary>Leaves the property taxes that homes pay.</summary>
        public static void KeepThoseOnHomes(List<TaxRate> propertyTaxes) =>
            propertyTaxes.RemoveAll(t => t.Scope == PropertyScope.Business || t.Scope == PropertyScope.Rural);

        /// <summary>A month's tax on a home, whoever pays it, cents.</summary>
        public static long MonthlyDue(IFiscalRules rules, in TaxRate tax, long valueCents, bool ownHome, int dependants)
        {
            if (valueCents <= 0) return 0;
            return Math.Max(0, rules is IHomeTaxRules homes
                ? homes.HomeTaxDue(tax.Id, valueCents, tax.RateBp, ownHome, dependants)
                : rules.TaxDue(tax.Id, valueCents / 12, tax.RateBp));
        }

        /// <summary>The tenant's part of a month's tax on a rented home, cents; the owner pays the rest.</summary>
        public static long TenantPart(in TaxRate tax, long dueCents) => tax.RentedHomePayer switch
        {
            HomeTaxPayer.Resident => dueCents,
            HomeTaxPayer.Shared => dueCents / 2,
            _ => 0,
        };

        /// <summary>What the household living in a home pays of a month's tax on it, cents.</summary>
        public static long HouseholdDue(IFiscalRules rules, in TaxRate tax, long valueCents, bool ownHome, int dependants)
        {
            if (!ownHome && tax.RentedHomePayer == HomeTaxPayer.Owner) return 0;
            long due = MonthlyDue(rules, tax, valueCents, ownHome, ownHome ? dependants : 0);
            return ownHome ? due : TenantPart(tax, due);
        }

        /// <summary>What a building's owner pays of a month's tax on the homes it lets or keeps empty, cents.</summary>
        public static long OwnerDue(IFiscalRules rules, in TaxRate tax, in LetHomes homes)
        {
            long due = MonthlyDue(rules, tax, homes.HomeValueCents, false, 0);
            return (due - TenantPart(tax, due)) * homes.Let + due * homes.Empty;
        }
    }
}
