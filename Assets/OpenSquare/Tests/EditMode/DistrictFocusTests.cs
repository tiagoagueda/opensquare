using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>District specialisations (issue #751): what each focus does to development, visitors, rents and opinion, and the policies that go with it.</summary>
    public class DistrictFocusTests
    {
        const byte Baixa = 3, Docas = 4;

        static PolicyCatalog Catalog => PolicyCatalog.WithDefaults();

        static PolicyBook With(byte district, DistrictFocusKind focus)
        {
            var book = new PolicyBook();
            book.Enact(PolicyDefaults.DistrictFocus, district, (int)focus, 0);
            return book;
        }

        [Test]
        public void ThePolicyIsADistrictsAndHasAChoiceForEachFocus()
        {
            PolicyDefinition d = DistrictFocus.Policy(Catalog);
            Assert.That(d, Is.Not.Null);
            Assert.That(d.Allows(0), Is.False);
            Assert.That(d.Allows(Baixa), Is.True);
            Assert.That(d.Value.Choices, Is.EqualTo(DistrictFocus.All.Select(DistrictFocus.NameOf)));
            Assert.That(d.Value.Min, Is.EqualTo((int)DistrictFocusKind.Tourism));
            Assert.That(d.Value.Max, Is.EqualTo((int)DistrictFocusKind.Farming));
            Assert.That(DistrictFocus.All.Select(DistrictFocus.Describe).All(t => t.Length > 0), Is.True);
            Assert.That(DistrictFocus.All.Select(DistrictFocus.GlyphOf), Is.Unique);
            Assert.That(DistrictFocus.GlyphOf(DistrictFocusKind.None), Is.Null);
        }

        [Test]
        public void ATownWithoutAFocusHasNoTable()
        {
            Assert.That(DistrictFocus.Table(new PolicyBook(), Catalog), Is.Null);
            Assert.That(DistrictFocus.Table(null, Catalog), Is.Null);
            Assert.That(DistrictFocus.Of(new PolicyBook(), Catalog, Baixa), Is.EqualTo(DistrictFocusKind.None));
        }

        [Test]
        public void AFocusHoldsInItsDistrictOnly()
        {
            PolicyBook book = With(Docas, DistrictFocusKind.Port);
            Assert.That(DistrictFocus.Of(book, Catalog, Docas), Is.EqualTo(DistrictFocusKind.Port));
            Assert.That(DistrictFocus.Of(book, Catalog, Baixa), Is.EqualTo(DistrictFocusKind.None));
            Assert.That(DistrictFocus.Of(book, Catalog, 0), Is.EqualTo(DistrictFocusKind.None));

            book.Enact(PolicyDefaults.DistrictFocus, Docas, (int)DistrictFocusKind.Farming, 1);
            Assert.That(DistrictFocus.Of(book, Catalog, Docas), Is.EqualTo(DistrictFocusKind.Farming), "a new focus takes the old one's place");
            book.Repeal(PolicyDefaults.DistrictFocus, Docas);
            Assert.That(DistrictFocus.Of(book, Catalog, Docas), Is.EqualTo(DistrictFocusKind.None));
        }

        [Test]
        public void DevelopersBuildMoreOfWhatTheFocusIsAbout()
        {
            long[] homes = { 100, 0, 0, 0, 0 }, shops = { 0, 100, 0, 0, 0 }, offices = { 0, 0, 100, 0, 0 }, industry = { 0, 0, 0, 100, 0 }, farms = { 0, 0, 0, 0, 100 };
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Tourism, shops), Is.EqualTo(1500));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Technology, offices), Is.EqualTo(1500));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Port, industry), Is.EqualTo(1500));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Farming, farms), Is.EqualTo(1500));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Farming, homes), Is.EqualTo(700));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Tourism, industry), Is.EqualTo(600));

            // Half homes over shops: halfway between the two.
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Tourism, new long[] { 50, 50, 0, 0, 0 }), Is.EqualTo(1200));
        }

        [Test]
        public void WithoutAFocusOrAnyUseNothingChanges()
        {
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.None, new long[] { 10, 20, 0, 0, 0 }), Is.EqualTo(1000));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Port, new long[5]), Is.EqualTo(1000));
            Assert.That(DistrictFocus.DevelopmentPermille(DistrictFocusKind.Port, null), Is.EqualTo(1000));
            Assert.That(DistrictFocus.DevelopmentPermille((DistrictFocusKind)99, new long[] { 1, 0, 0, 0, 0 }), Is.EqualTo(1000));
        }

        [Test]
        public void EachFocusHasItsOwnExtra()
        {
            foreach (DistrictFocusKind k in DistrictFocus.All)
            {
                Assert.That(DistrictFocus.AttractionPermille(k), Is.EqualTo(k == DistrictFocusKind.Tourism ? 1250 : 1000), k.ToString());
                Assert.That(DistrictFocus.HomeRentPermille(k), Is.EqualTo(k == DistrictFocusKind.Technology ? 1050 : 1000), k.ToString());
                Assert.That(DistrictFocus.KeepsFarms(k), Is.EqualTo(k == DistrictFocusKind.Farming), k.ToString());
                Assert.That(DistrictFocus.BroadbandSensitivity(k, 400), Is.EqualTo(k == DistrictFocusKind.Technology ? 600 : 400), k.ToString());
            }

            Assert.That(DistrictFocus.BroadbandSensitivity(DistrictFocusKind.Technology, 900), Is.EqualTo(1000), "never more than all of it");
        }

        [Test]
        public void AttractionsInATourismDistrictDrawMore()
        {
            Attraction Sight(int id, int x) => new Attraction { Source = AttractionSource.Service, Id = id, Position = new MapPoint(x, 0), Spec = new AttractionSpec { Points = 80 } };
            var sights = new[] { Sight(1, 100), Sight(2, 900) };
            int plain = Tourism.DrawPermille(sights);
            Assert.That(Tourism.DrawPermille(sights, _ => 1000), Is.EqualTo(plain));
            Assert.That(Tourism.DrawPermille(sights, p => p.X < 500 ? 1250 : 1000), Is.EqualTo(AttractionSpec.DrawPermille(180)));
        }

        [Test]
        public void CompanionsArePoliciesTheirDistrictMayHave()
        {
            PolicyCatalog catalog = Catalog;
            foreach (DistrictFocusKind k in DistrictFocus.All)
            {
                foreach (FocusCompanion c in DistrictFocus.Companions(k))
                {
                    PolicyDefinition d = catalog.Find(c.PolicyId);
                    Assert.That(d, Is.Not.Null, c.PolicyId);
                    Assert.That(d.Allows(Baixa), Is.True, c.PolicyId);
                    if (c.Value.HasValue) Assert.That(d.InRange(c.Value.Value), Is.True, c.PolicyId);
                }
            }
        }

        [Test]
        public void ACompanionKnowsWhetherItIsAlreadySo()
        {
            var book = new PolicyBook();
            FocusCompanion speed = DistrictFocus.Companions(DistrictFocusKind.Tourism).Single(c => c.PolicyId == PolicyDefaults.SpeedLimit);
            Assert.That(speed.IsSo(book, Baixa), Is.False);
            book.Enact(PolicyDefaults.SpeedLimit, Baixa, 40, 0);
            Assert.That(speed.IsSo(book, Baixa), Is.False, "40 km/h is not the 30 it wants");
            book.Enact(PolicyDefaults.SpeedLimit, Baixa, 30, 0);
            Assert.That(speed.IsSo(book, Baixa), Is.True);

            FocusCompanion lorries = DistrictFocus.Companions(DistrictFocusKind.Port).Single();
            Assert.That(lorries.IsSo(book, Docas), Is.True, "a port wants no lorry ban, and there is none");
            book.Enact(PolicyDefaults.LorryBan, Docas, 1, 0);
            Assert.That(lorries.IsSo(book, Docas), Is.False);
        }

        [Test]
        public void ResidentsFeelTheChoiceTheirDistrictMade()
        {
            PolicyBook port = With(Docas, DistrictFocusKind.Port), farming = With(Docas, DistrictFocusKind.Farming);
            Assert.That(PolicyEffects.TopicShiftBp(port, Catalog, Docas, Topic.Noise), Is.EqualTo(-500));
            Assert.That(PolicyEffects.TopicShiftBp(port, Catalog, Docas, Topic.Jobs), Is.EqualTo(700), "300 for any focus, 400 for the port's");
            Assert.That(PolicyEffects.TopicShiftBp(farming, Catalog, Docas, Topic.Noise), Is.Zero);
            Assert.That(PolicyEffects.TopicShiftBp(farming, Catalog, Docas, Topic.Pollution), Is.EqualTo(200));
            Assert.That(PolicyEffects.TopicShiftBp(port, Catalog, Baixa, Topic.Noise), Is.Zero, "the next district hears nothing");
        }

        [Test]
        public void AProposalIsJudgedByItsChoice()
        {
            PolicyDefinition d = DistrictFocus.Policy(Catalog);
            var place = new PolicyPlace { District = Docas, Name = "Docas", Centre = new MapPoint(500, 200), RadiusM = 400 };
            ProposalRequest enact = PolicyRequests.Enact(d, place, (int)DistrictFocusKind.Port, null, 0, payload: null);
            Assert.That(enact.LocalImpactBp[(int)Topic.Noise], Is.EqualTo(-500));
            Assert.That(enact.LocalImpactBp[(int)Topic.Jobs], Is.EqualTo(700));
            Assert.That(enact.CityImpactBp[(int)Topic.Jobs], Is.EqualTo(200));
            Assert.That(enact.CityImpactBp[(int)Topic.Noise], Is.Zero, "only its residents hear it");

            ProposalRequest change = PolicyRequests.Enact(d, place, (int)DistrictFocusKind.Farming, (int)DistrictFocusKind.Port, 0, payload: null);
            Assert.That(change.LocalImpactBp[(int)Topic.Noise], Is.EqualTo(500), "the port's noise goes");
            Assert.That(change.LocalImpactBp[(int)Topic.Jobs], Is.EqualTo(-400));
            Assert.That(change.LocalImpactBp[(int)Topic.Pollution], Is.EqualTo(700));

            ProposalRequest repeal = PolicyRequests.Repeal(d, place, (int)DistrictFocusKind.Port, 0, payload: null);
            for (int t = 0; t < Topics.Count; t++) Assert.That(repeal.LocalImpactBp[t], Is.EqualTo(-enact.LocalImpactBp[t]), ((Topic)t).ToString());
        }
    }
}
