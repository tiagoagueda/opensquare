using NUnit.Framework;
using OpenSquare.Core.Politics.Policies;

namespace OpenSquare.Tests
{
    /// <summary>Proposing a policy from the Politics manager (issue #488): where it may apply and how its value steps.</summary>
    public class PolicyDraftTests
    {
        static PolicyDefinition Speed(PolicyScopes scopes) => new PolicyDefinition
        {
            Id = "speed_limit",
            Name = "Speed limit",
            Scopes = scopes,
            Value = new PolicyValue { Has = true, Default = 30, Min = 20, Max = 50, Step = 10, Unit = "km/h" },
        };

        [Test]
        public void ThePlacesAreTheTownThenTheDistrictsAsTheScopeAllows()
        {
            byte[] districts = { 4, 2 };
            Assert.That(PolicyDraft.Places(Speed(PolicyScopes.Both), districts), Is.EqualTo(new byte[] { 0, 2, 4 }));
            Assert.That(PolicyDraft.Places(Speed(PolicyScopes.City), districts), Is.EqualTo(new byte[] { 0 }));
            Assert.That(PolicyDraft.Places(Speed(PolicyScopes.District), districts), Is.EqualTo(new byte[] { 2, 4 }));
            Assert.That(PolicyDraft.Places(Speed(PolicyScopes.District), new byte[0]), Is.Empty, "a district policy needs a district");
        }

        [Test]
        public void TheValueStartsWhereItIsAndStepsWithinItsRange()
        {
            PolicyDefinition speed = Speed(PolicyScopes.Both);
            Assert.AreEqual(30, PolicyDraft.Start(speed, null));
            Assert.AreEqual(40, PolicyDraft.Start(speed, 40));
            Assert.AreEqual(40, PolicyDraft.Move(speed, 30, 1));
            Assert.AreEqual(50, PolicyDraft.Move(speed, 30, 9));
            Assert.AreEqual(20, PolicyDraft.Move(speed, 30, -9));

            var choice = new PolicyDefinition
            {
                Id = "permit", Name = "Permit", Scopes = PolicyScopes.Both,
                Value = new PolicyValue { Has = true, Default = 0, Min = 0, Max = 2, Step = 5, Choices = new[] { "None", "Residents", "All" } },
            };
            Assert.AreEqual(1, PolicyDraft.Move(choice, 0, 1), "a choice steps one at a time");

            var plain = new PolicyDefinition { Id = "ban", Name = "Ban", Scopes = PolicyScopes.Both };
            Assert.AreEqual(0, PolicyDraft.Move(plain, 0, 3), "a policy without a value is simply on");
        }
    }
}
