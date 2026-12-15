using NUnit.Framework;
using OpenSquare.Core.Naming;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>The Unity side of resident names (issue #758): the enums the book numbers its roles by.</summary>
    public class ResidentNamesFacadeTests
    {
        [Test]
        public void TheBooksRoleNumbersAreTheHouseholdRoles()
        {
            Assert.That(ResidentNameBook.RolePartner, Is.EqualTo((int)HouseholdRole.Partner));
            Assert.That(ResidentNameBook.RoleOther, Is.EqualTo((int)HouseholdRole.Other));
        }

        [Test]
        public void NamesAreEmptyWhenNoCultureIsLoaded()
        {
            CultureNameCatalog before = CultureNameCatalog.Current;
            try
            {
                CultureNameCatalog.Current = new CultureNameCatalog();
                Assert.That(ResidentNames.Household(1), Is.Empty);
                Assert.That(ResidentNames.Person(1, 1, Sex.Female, HouseholdRole.Head), Is.Empty);
                Assert.That(ResidentNames.Firm(1, "bakery"), Is.Empty);
            }
            finally
            {
                CultureNameCatalog.Current = before;
            }
        }
    }
}
