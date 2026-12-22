using System;
using OpenSquare.Core.People;
using OpenSquare.Core.Regions;

namespace OpenSquare.Core.Naming
{
    /// <summary>
    /// The names the cards show for households, residents and firms (issue #758,
    /// docs/design/SEEING_WHY.md). Keyed by persistent ids, so a name is the same on every
    /// machine, after a reload and whichever card asks; never saved, never read by the
    /// simulation. The culture is the region kit's (<see cref="RegionKitCatalog.CultureFor"/>)
    /// for the home's country, and only that culture's names are used. Cost: a few hashes
    /// and list lookups per name; no memory.
    /// </summary>
    public static class ResidentNames
    {
        /// <summary>The world seed names are drawn with; set when a game starts (<see cref="Use"/>).</summary>
        public static uint Seed { get; private set; }

        /// <summary>
        /// The country code of a household's home, from the municipality it is in; null for the
        /// ruleset's country. The game sets it where it knows the municipalities; without it every
        /// home is in the ruleset's country (<see cref="CityNameCatalog.RulesetCountry"/>).
        /// </summary>
        public static Func<uint, string> CountryOfHousehold { get; set; }

        /// <summary>Sets the world seed names are drawn with; the game calls it when it starts or loads a city.</summary>
        public static void Use(uint worldSeed) => Seed = worldSeed;

        /// <summary>A household's family name ("Costa"), the one its children bear; empty when no names are loaded.</summary>
        public static string Household(uint householdId) =>
            ResidentNameBook.Household(CultureNameCatalog.Current, CultureOf(householdId), Seed, householdId);

        /// <summary>A resident's full name, given name and family name in the culture's order; empty when no names are loaded.</summary>
        public static string Person(uint householdId, ulong personId, Sex sex, HouseholdRole role) =>
            ResidentNameBook.Person(CultureNameCatalog.Current, CultureOf(householdId), Seed, householdId, personId, sex == Sex.Female, (int)role);

        /// <summary>A firm's name, in the ruleset's culture; empty when no names are loaded.</summary>
        public static string Firm(int firmId, string industryId) =>
            ResidentNameBook.Firm(CultureNameCatalog.Current, CultureOfCountry(null), Seed, firmId, industryId);

        static string CultureOf(uint householdId) => CultureOfCountry(CountryOfHousehold?.Invoke(householdId));

        static string CultureOfCountry(string country) =>
            RegionKitCatalog.Current.CultureFor(string.IsNullOrEmpty(country) ? CityNameCatalog.RulesetCountry : country);
    }
}
